using System.Security.Claims;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record BackupStatusDto(
    bool NightlyEnabled, string NightlyTime, string BackupDir, bool SeparateFromData,
    int KeepDaily, int KeepWeekly, int KeepMonthly,
    BackupFile? LastNightly, string? LastError, DateTimeOffset? LastErrorAt,
    List<BackupFile> Backups, List<string> Warnings);

/// <summary>
/// Säkerhetskopior för admin: status och varningar, ta en kopia nu, ladda ner. Återställning görs medvetet inte
/// härifrån utan på servern (rk restore), eftersom appen måste vara stoppad.
/// </summary>
public static class BackupEndpoints
{
    public static void MapBackupEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/admin").RequireAuthorization("Admin");

        g.MapGet("/backups", async (BackupService backups, AppDbContext db, AppInfo info, TimeProvider time,
            AppPaths paths, CancellationToken ct) =>
        {
            var o = backups.Options;
            var files = backups.List().ToList();
            var lastNightly = files.FirstOrDefault(f => f.Type == BackupTypes.Nightly);
            var separate = !IsInside(o.BackupDir, paths.DataDir);
            var now = time.GetLocalNow();

            var warnings = new List<string>();
            if (!o.Enabled)
                warnings.Add("Nattliga säkerhetskopior är avstängda (BACKUP_ENABLED=false).");
            else if (lastNightly is not null ? now - lastNightly.Created > NightlyBackupWorker.Overdue
                     : DateTime.UtcNow - info.Version.StartedAt > NightlyBackupWorker.Overdue)
                warnings.Add("Ingen nattlig säkerhetskopia har tagits det senaste dygnet. Kontrollera serverns logg och att backupkatalogen går att skriva till.");
            if (backups.LastError is { } err)
                warnings.Add($"Senaste schemalagda säkerhetskopian misslyckades {err.At:yyyy-MM-dd HH:mm}: {err.Message}");
            if (!separate)
                warnings.Add("Säkerhetskopiorna ligger i samma volym som databasen och försvinner om volymen tas bort. " +
                             "Montera en katalog på servern som /backups och sätt BACKUP_DIR=/backups (se docs/drift.md).");
            foreach (var name in await SecurityCheck.AccountsWithDefaultPasswordAsync(db, ct))
                warnings.Add($"Kontot '{name}' har fortfarande standardlösenordet. Byt lösenord eller inaktivera kontot under Användare.");

            return new BackupStatusDto(o.Enabled, o.Time.ToString("HH:mm"), o.BackupDir, separate,
                o.KeepDaily, o.KeepWeekly, o.KeepMonthly, lastNightly, backups.LastError?.Message, backups.LastError?.At,
                files.Take(100).ToList(), warnings);
        });

        g.MapPost("/backups", async (BackupService backups, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            try
            {
                var file = await backups.CreateAsync(BackupTypes.Manual, user.Identity?.Name, ct);
                db.Log(user, "Databas", null, "Säkerhetskopia",
                    $"Säkerhetskopian {file.Name} skapades ({file.Size / 1024.0:0} kB)");
                await db.SaveChangesAsync(ct);
                return Results.Ok(file);
            }
            catch (BackupException ex)
            {
                return Results.Problem(ex.Message, statusCode: 500);
            }
        });

        g.MapGet("/backups/{name}", (string name, BackupService backups) =>
            backups.Find(name) is { } file
                ? Results.File(file.Path, "application/vnd.sqlite3", file.Name)
                : Results.NotFound());

        // Ladda ner en färsk kopia av databasen (som tidigare). Sparas inte i backupkatalogen.
        g.MapGet("/backup", async (BackupService backups, CancellationToken ct) =>
        {
            var file = Path.Combine(Path.GetTempPath(), $"resurs-nedladdning-{Guid.NewGuid():N}.db");
            try
            {
                await using (var conn = new Microsoft.Data.Sqlite.SqliteConnection(
                                 $"Data Source={backups.DatabasePath};Pooling=False"))
                {
                    await conn.OpenAsync(ct);
                    await using var cmd = conn.CreateCommand();
                    cmd.CommandText = "VACUUM INTO $file";
                    cmd.Parameters.AddWithValue("$file", file);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                var bytes = await File.ReadAllBytesAsync(file, ct);
                return Results.File(bytes, "application/vnd.sqlite3", $"resurs-kapacitet-{DateTime.Now:yyyy-MM-dd-HHmm}.db");
            }
            finally
            {
                File.Delete(file);
            }
        });
    }

    private static bool IsInside(string path, string dir)
    {
        var p = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return p.StartsWith(d, StringComparison.Ordinal);
    }
}
