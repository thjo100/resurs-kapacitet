using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace ResursKapacitet.Api.Services;

/// <summary>Var appens data ligger.</summary>
public sealed record AppPaths(string DataDir, string ConnectionString, string DatabasePath)
{
    public static AppPaths Resolve(IConfiguration config, string contentRoot)
    {
        var dataDir = config["DATA_DIR"];
        if (string.IsNullOrWhiteSpace(dataDir)) dataDir = Path.Combine(contentRoot, "data");
        var connectionString = config.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
            connectionString = $"Data Source={Path.Combine(dataDir, "resurs.db")}";
        var dbPath = Path.GetFullPath(new SqliteConnectionStringBuilder(connectionString).DataSource);
        return new AppPaths(Path.GetFullPath(dataDir), connectionString, dbPath);
    }
}

/// <summary>Inställningar för säkerhetskopior (miljövariabler BACKUP_*).</summary>
public sealed record BackupOptions(
    string BackupDir, bool Enabled, TimeOnly Time, int KeepDaily, int KeepWeekly, int KeepMonthly, int KeepOther = 20)
{
    public static BackupOptions From(IConfiguration config, string dataDir)
    {
        var dir = config["BACKUP_DIR"];
        if (string.IsNullOrWhiteSpace(dir)) dir = Path.Combine(dataDir, "backups");
        var time = TimeOnly.TryParse(config["BACKUP_TIME"], CultureInfo.InvariantCulture, out var t) ? t : new TimeOnly(2, 0);
        return new BackupOptions(
            Path.GetFullPath(dir),
            config.GetValue("BACKUP_ENABLED", true),
            time,
            Math.Max(1, config.GetValue("BACKUP_KEEP_DAILY", 14)),
            Math.Max(0, config.GetValue("BACKUP_KEEP_WEEKLY", 8)),
            Math.Max(0, config.GetValue("BACKUP_KEEP_MONTHLY", 12)));
    }
}

/// <summary>Typer av säkerhetskopior. Typen står i filnamnet: resurs-ÅÅÅÅMMDD-TTMMSS-&lt;typ&gt;[-&lt;etikett&gt;].db</summary>
public static class BackupTypes
{
    public const string Nightly = "nattlig";
    public const string Manual = "manuell";
    public const string BeforeMigration = "fore-migrering";

    // Längsta först, så att "fore-migrering" inte tolkas som något kortare.
    public static readonly string[] All = [BeforeMigration, Nightly, Manual];
}

public sealed record BackupFile(string Name, string Type, string? Label, long Size, DateTimeOffset Created)
{
    [JsonIgnore] public string Path { get; init; } = "";
}

public sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Skapar, verifierar, listar och gallrar säkerhetskopior av SQLite-databasen.
/// Kopiorna görs med VACUUM INTO, som ger en konsistent ögonblicksbild även medan appen skriver.
/// </summary>
public sealed partial class BackupService(BackupOptions options, string databasePath, TimeProvider time, ILogger<BackupService>? log = null)
{
    private readonly ILogger logger = (ILogger?)log ?? NullLogger.Instance;
    private readonly SemaphoreSlim gate = new(1, 1);

    public BackupOptions Options => options;
    public string DatabasePath => databasePath;

    /// <summary>Senaste fel från en schemalagd backup (visas för admin). Nollställs när en backup lyckas.</summary>
    public (string Message, DateTimeOffset At)? LastError { get; private set; }

    [GeneratedRegex(@"^resurs-(\d{8})-(\d{6})-([A-Za-z0-9._-]+)\.db$")]
    private static partial Regex FileNamePattern();

    [GeneratedRegex(@"[^A-Za-z0-9._]+")]
    private static partial Regex UnsafeLabelChars();

    public static bool IsValidName(string name) => FileNamePattern().IsMatch(name) && Path.GetFileName(name) == name;

    /// <summary>Tar en säkerhetskopia, kontrollerar den och gallrar gamla kopior.</summary>
    public async Task<BackupFile> CreateAsync(string type, string? label = null, CancellationToken ct = default)
    {
        if (!BackupTypes.All.Contains(type)) throw new BackupException($"Okänd backuptyp '{type}'.");
        if (!File.Exists(databasePath)) throw new BackupException($"Databasen {databasePath} finns inte.");

        await gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(options.BackupDir);
            var now = time.GetLocalNow();
            var safeLabel = SanitizeLabel(label);
            var baseName = $"resurs-{now:yyyyMMdd-HHmmss}-{type}{(safeLabel is null ? "" : "-" + safeLabel)}";
            var name = baseName + ".db";
            for (var i = 2; File.Exists(System.IO.Path.Combine(options.BackupDir, name)); i++) name = $"{baseName}-{i}.db";

            var target = System.IO.Path.Combine(options.BackupDir, name);
            var tmp = target + ".tmp";
            try
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                await using (var conn = new SqliteConnection(ConnectionString(databasePath, SqliteOpenMode.ReadWrite)))
                {
                    await conn.OpenAsync(ct);
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "VACUUM INTO $file";
                    cmd.Parameters.AddWithValue("$file", tmp);
                    await cmd.ExecuteNonQueryAsync(ct);
                }

                if (await IntegrityErrorAsync(tmp, ct) is { } error)
                    throw new BackupException($"Kopian klarade inte integritetskontrollen: {error}");
                File.Move(tmp, target);
            }
            catch (Exception ex) when (ex is not BackupException)
            {
                throw new BackupException($"Kunde inte skapa säkerhetskopia i {options.BackupDir}: {ex.Message}", ex);
            }
            finally
            {
                TryDelete(tmp);
            }

            var file = ToBackupFile(new FileInfo(target))!;
            logger.LogInformation("Säkerhetskopia skapad: {Backup} ({Size} byte)", target, file.Size);
            if (type == BackupTypes.Nightly) LastError = null;
            Prune();
            return file;
        }
        finally
        {
            gate.Release();
        }
    }

    public void ReportError(string message) => LastError = (message, time.GetLocalNow());

    /// <summary>Kör PRAGMA integrity_check på en databasfil. Returnerar felet, eller null om filen är hel.</summary>
    public static async Task<string?> IntegrityErrorAsync(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) return $"Filen {path} finns inte.";
        try
        {
            await using var conn = new SqliteConnection(ConnectionString(path, SqliteOpenMode.ReadOnly));
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check";
            var result = (await cmd.ExecuteScalarAsync(ct))?.ToString();
            return result == "ok" ? null : $"integrity_check: {result}";
        }
        catch (SqliteException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Alla säkerhetskopior, nyast först.</summary>
    public IReadOnlyList<BackupFile> List()
    {
        if (!Directory.Exists(options.BackupDir)) return [];
        return new DirectoryInfo(options.BackupDir).GetFiles("resurs-*.db")
            .Select(ToBackupFile)
            .OfType<BackupFile>()
            .OrderByDescending(f => f.Created)
            .ThenByDescending(f => f.Name, StringComparer.Ordinal)
            .ToList();
    }

    public BackupFile? Find(string name) =>
        IsValidName(name) ? List().FirstOrDefault(f => f.Name == name) : null;

    /// <summary>
    /// Gallring. Nattliga kopior: den senaste per dag, vecka och månad behålls enligt BACKUP_KEEP_*.
    /// Övriga typer: de <see cref="BackupOptions.KeepOther"/> senaste per typ. Okända filer rörs aldrig.
    /// </summary>
    public IReadOnlyList<string> Prune()
    {
        var files = List();
        var delete = new List<BackupFile>();

        var nightly = files.Where(f => f.Type == BackupTypes.Nightly).ToList(); // nyast först
        var keep = new HashSet<string>();
        void KeepNewestPer(Func<DateTimeOffset, string> bucket, int count)
        {
            foreach (var g in nightly.GroupBy(f => bucket(f.Created)).Take(count)) keep.Add(g.First().Name);
        }
        KeepNewestPer(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), options.KeepDaily);
        KeepNewestPer(d => $"{ISOWeek.GetYear(d.DateTime)}-{ISOWeek.GetWeekOfYear(d.DateTime)}", options.KeepWeekly);
        KeepNewestPer(d => d.ToString("yyyy-MM", CultureInfo.InvariantCulture), options.KeepMonthly);
        delete.AddRange(nightly.Where(f => !keep.Contains(f.Name)));

        foreach (var type in BackupTypes.All.Where(t => t != BackupTypes.Nightly))
            delete.AddRange(files.Where(f => f.Type == type).Skip(options.KeepOther));

        var deleted = new List<string>();
        foreach (var f in delete)
        {
            try
            {
                File.Delete(f.Path);
                deleted.Add(f.Name);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Kunde inte gallra {Backup}: {Error}", f.Name, ex.Message);
            }
        }
        if (deleted.Count > 0) logger.LogInformation("Gallrade {Count} gamla säkerhetskopior.", deleted.Count);
        return deleted;
    }

    private BackupFile? ToBackupFile(FileInfo file)
    {
        var m = FileNamePattern().Match(file.Name);
        if (!m.Success) return null;
        if (!DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local)) return null;

        var rest = m.Groups[3].Value;
        var type = BackupTypes.All.FirstOrDefault(t => rest == t || rest.StartsWith(t + "-", StringComparison.Ordinal));
        string? label = type is null || rest.Length == type.Length ? null : rest[(type.Length + 1)..];
        if (type is null && rest.StartsWith("fore-", StringComparison.Ordinal))
        {
            // Äldre namn (före 1.5.0): resurs-<tid>-fore-<migrering>.db
            type = BackupTypes.BeforeMigration;
            label = rest["fore-".Length..];
        }
        var created = new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local));
        return new BackupFile(file.Name, type ?? "okänd", label, file.Length, created) { Path = file.FullName };
    }

    private static string? SanitizeLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        var s = UnsafeLabelChars().Replace(label.Trim(), "-").Trim('-', '.');
        if (s.Length > 60) s = s[..60];
        return s.Length == 0 ? null : s;
    }

    private static string ConnectionString(string path, SqliteOpenMode mode) =>
        new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // ignoreras
        }
    }
}
