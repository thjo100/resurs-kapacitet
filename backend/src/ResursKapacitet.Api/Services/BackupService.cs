using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace ResursKapacitet.Api.Services;

/// <summary>Var appens data ligger. Samma regler i webbappen och i kommandoraden (--backup, --restore …).</summary>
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
    public const string BeforeUpgrade = "fore-uppgradering";
    public const string Replaced = "ersatt";
    public const string Failed = "misslyckad";

    // Längsta först, så att "fore-migrering" inte tolkas som något kortare.
    public static readonly string[] All = [BeforeMigration, BeforeUpgrade, Nightly, Manual, Replaced, Failed];
}

public sealed record BackupFile(string Name, string Type, string? Label, long Size, DateTimeOffset Created)
{
    [JsonIgnore] public string Path { get; init; } = "";
}

public sealed record BackupVerification(bool Ok, string Message, string? LastMigration);

public sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Skapar, verifierar, listar, gallrar och återställer säkerhetskopior av SQLite-databasen.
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

                var check = await VerifyAsync(tmp, ct);
                if (!check.Ok) throw new BackupException($"Kopian klarade inte integritetskontrollen: {check.Message}");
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

    /// <summary>Kör PRAGMA integrity_check och läser vilken migrering (schemaversion) filen har.</summary>
    public static async Task<BackupVerification> VerifyAsync(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) return new(false, $"Filen {path} finns inte.", null);
        try
        {
            await using var conn = new SqliteConnection(ConnectionString(path, SqliteOpenMode.ReadOnly));
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check";
            var result = (await cmd.ExecuteScalarAsync(ct))?.ToString();
            if (result != "ok") return new(false, $"integrity_check: {result}", null);

            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsHistory'";
            if (await cmd.ExecuteScalarAsync(ct) is null) return new(false, "Filen är ingen databas från Resurs & Kapacitet.", null);
            cmd.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1";
            var migration = (await cmd.ExecuteScalarAsync(ct))?.ToString();
            return new(true, "ok", migration);
        }
        catch (SqliteException ex)
        {
            return new(false, ex.Message, null);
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

    /// <summary>
    /// Ersätter databasen med en säkerhetskopia. Får bara köras när appen är stoppad.
    /// Den nuvarande databasen sparas först som en kopia av typen <paramref name="replacedType"/>, så inget går förlorat.
    /// </summary>
    public async Task<(BackupVerification Source, string? SavedCurrent)> RestoreAsync(
        string source, string replacedType = BackupTypes.Replaced, CancellationToken ct = default)
    {
        var src = ResolveSource(source);
        var check = await VerifyAsync(src, ct);
        if (!check.Ok) throw new BackupException($"{System.IO.Path.GetFileName(src)} går inte att återställa: {check.Message}");

        string? saved = null;
        if (File.Exists(databasePath))
        {
            try
            {
                saved = (await CreateAsync(replacedType, "fore-aterstallning", ct)).Path;
            }
            catch (BackupException ex)
            {
                // Databasen kan vara trasig – spara då filerna som de är.
                logger.LogWarning("Kunde inte göra en vanlig kopia av nuvarande databas ({Error}), sparar filerna som de är.", ex.Message);
                saved = CopyRaw(replacedType);
            }
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(databasePath)!);
        var tmp = databasePath + ".aterstall.tmp";
        File.Copy(src, tmp, overwrite: true);
        foreach (var suffix in new[] { "-wal", "-shm", "-journal" }) TryDelete(databasePath + suffix);
        File.Move(tmp, databasePath, overwrite: true);

        await LogRestoreAsync(System.IO.Path.GetFileName(src), ct);
        logger.LogInformation("Databasen återställd från {Source}. Tidigare databas sparad som {Saved}.", src, saved);
        return (check, saved);
    }

    private string ResolveSource(string source)
    {
        if (File.Exists(source)) return System.IO.Path.GetFullPath(source);
        var inBackupDir = System.IO.Path.Combine(options.BackupDir, System.IO.Path.GetFileName(source));
        if (File.Exists(inBackupDir)) return inBackupDir;
        throw new BackupException($"Hittar varken {source} eller {inBackupDir}.");
    }

    private string CopyRaw(string type)
    {
        Directory.CreateDirectory(options.BackupDir);
        var target = System.IO.Path.Combine(options.BackupDir, $"resurs-{time.GetLocalNow():yyyyMMdd-HHmmss}-{type}-ra-kopia.db");
        File.Copy(databasePath, target, overwrite: false);
        if (File.Exists(databasePath + "-wal")) File.Copy(databasePath + "-wal", target + "-wal", overwrite: false);
        return target;
    }

    // Skrivs med SQL (inte EF) eftersom den återställda databasen kan ha ett äldre schema än den här versionen.
    private async Task LogRestoreAsync(string sourceName, CancellationToken ct)
    {
        try
        {
            await using var conn = new SqliteConnection(ConnectionString(databasePath, SqliteOpenMode.ReadWrite));
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO "ChangeLog" ("Timestamp", "User", "EntityType", "Action", "Summary")
                VALUES ($ts, 'system', 'Databas', 'Återställd', $summary)
                """;
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$summary", $"Databasen återställdes från säkerhetskopian {sourceName}");
            await cmd.ExecuteNonQueryAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Kunde inte skriva återställningen i ändringsloggen: {Error}", ex.Message);
        }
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
