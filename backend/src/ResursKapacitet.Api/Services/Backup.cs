using System.Formats.Tar;
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Säkerhetskopian som "docker-compose run --rm backup" tar (v1.39.3): resurs.db och nycklarna packade till
/// resurs-&lt;datum&gt;.tgz, med samma innehåll som den tidigare tar-raden i compose.yaml, så att återställningen
/// (tar xzf … -C /data) är densamma för gamla och nya kopior.
///
/// Databasen kopieras med VACUUM INTO och inte filvis. Då blir kopian hel även om appen kör och skriver samtidigt
/// (databasen kör i WAL-läge, och en filkopia kan annars få databasen och WAL-filen från olika ögonblick).
/// Kopian kontrolleras med integrity_check innan den packas. Kopiorna före migrering (/data/backups) tas inte med.
/// </summary>
public static class DatabaseBackup
{
    public const string DatabaseFile = "resurs.db";

    public record Result(string File, long Bytes);

    public static async Task<Result> CreateAsync(string dataDir, string targetDir, DateTime now)
    {
        var dbPath = Path.Combine(dataDir, DatabaseFile);
        if (!File.Exists(dbPath))
            throw new InvalidOperationException($"Det finns ingen databas i {dataDir}. Ingen säkerhetskopia togs.");
        Directory.CreateDirectory(targetDir);

        var work = Path.Combine(Path.GetTempPath(), $"resurs-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        var target = Path.Combine(targetDir, $"resurs-{now:yyyyMMdd-HHmmss}.tgz");
        var partial = target + ".tmp";
        try
        {
            var snapshot = Path.Combine(work, DatabaseFile);
            // Pooling=False: anslutningen stängs på riktigt efteråt. Var den ensam om databasen tar SQLite då bort
            // WAL-filerna den själv skapade, så att inga filer ägda av root blir kvar i /data.
            await using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder
                         { DataSource = dbPath, Pooling = false, DefaultTimeout = 60 }.ToString()))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "VACUUM INTO $file";
                cmd.Parameters.AddWithValue("$file", snapshot);
                await cmd.ExecuteNonQueryAsync();
            }
            await CheckAsync(snapshot);

            // Ägaren på filerna i arkivet blir ägaren av datakatalogen, så att appen får skriva efter en återställning
            // även när kopian tas som root.
            var owner = OwnerOf(dataDir);
            await using (var file = File.Create(partial))
            await using (var gz = new GZipStream(file, CompressionLevel.Optimal))
            await using (var tar = new TarWriter(gz, TarEntryFormat.Pax))
            {
                await tar.WriteEntryAsync(dataDir, "./");
                await using (var data = File.OpenRead(snapshot))
                {
                    await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, "./" + DatabaseFile)
                    {
                        DataStream = data,
                        Uid = owner.Uid, Gid = owner.Gid, UserName = owner.UserName, GroupName = owner.GroupName,
                        Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
                        ModificationTime = now,
                    });
                }
                var keys = Path.Combine(dataDir, "keys");
                if (Directory.Exists(keys))
                {
                    await tar.WriteEntryAsync(keys, "./keys/");
                    foreach (var f in Directory.GetFiles(keys, "*", SearchOption.AllDirectories).Order())
                        await tar.WriteEntryAsync(f, "./keys/" + Path.GetRelativePath(keys, f).Replace('\\', '/'));
                }
            }
            File.Move(partial, target, overwrite: true);
            return new Result(target, new FileInfo(target).Length);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>Kör PRAGMA integrity_check på en databasfil. Kastar om filen inte är hel.</summary>
    public static async Task CheckAsync(string dbPath)
    {
        await using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = dbPath, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString());
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check";
        var result = (string?)await cmd.ExecuteScalarAsync();
        if (result != "ok")
            throw new InvalidOperationException($"Kopian av databasen är inte hel ({result}). Ingen säkerhetskopia sparades.");
    }

    /// <summary>Kommandot "--backup [katalog]" som tjänsten backup i compose.yaml kör. Returnerar processens slutkod.</summary>
    public static async Task<int> RunCommandAsync(string[] args)
    {
        var i = Array.IndexOf(args, "--backup");
        var targetDir = i + 1 < args.Length ? args[i + 1] : "/backups";
        var dataDir = Environment.GetEnvironmentVariable("DATA_DIR");
        if (string.IsNullOrWhiteSpace(dataDir)) dataDir = "/data";
        try
        {
            var r = await CreateAsync(dataDir, targetDir, DateTime.Now);
            Console.WriteLine($"Säkerhetskopia sparad: {r.File} ({r.Bytes / 1024} kB). Databasen är kontrollerad och hel.");
            return 0;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or SqliteException)
        {
            Console.Error.WriteLine($"FEL: {ex.Message}");
            return 1;
        }
    }

    private record Owner(int Uid, int Gid, string UserName, string GroupName);

    // .NET har inget eget anrop för filens ägare, men TarWriter läser den. Skriv katalogens post och läs tillbaka den.
    private static Owner OwnerOf(string path)
    {
        using var ms = new MemoryStream();
        using (var w = new TarWriter(ms, TarEntryFormat.Pax, leaveOpen: true))
            w.WriteEntry(path, "x");
        ms.Position = 0;
        using var r = new TarReader(ms);
        var e = (PosixTarEntry)r.GetNextEntry()!;
        return new Owner(e.Uid, e.Gid, e.UserName, e.GroupName);
    }
}
