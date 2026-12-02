using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public static class DatabaseMaintenance
{
    /// <summary>
    /// Kontrollerar att appen får skriva i datakatalogen och databasfilen. Returnerar ett felmeddelande, annars null.
    /// Vanlig orsak: filen har kopierats in som root eller skapats av en container som kört som en annan användare.
    /// </summary>
    public static string? CheckWritable(string dataDir, string databasePath)
    {
        try
        {
            var probe = Path.Combine(dataDir, $".skrivtest-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            if (File.Exists(databasePath))
            {
                using var _ = File.Open(databasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return $"Appen (användare '{Environment.UserName}') får inte skriva i {databasePath}. Ingen data har ändrats. " +
                   "Filen ägs troligen av fel användare. Ge datan till appens användare, se README (Felsökning), t.ex.: " +
                   "sudo podman run --rm --user 0 --entrypoint chown -v <volym>:/data " +
                   "ghcr.io/thjo100/resurs-kapacitet:latest -R 1654:1654 /data";
        }
    }

    /// <summary>Körs vid start: tar en säkerhetskopia före schemaändringar och kör sedan nya migreringar.</summary>
    public static async Task MigrateWithBackupAsync(AppDbContext db, BackupService backups, ILogger logger,
        CancellationToken ct = default)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count == 0) return;

        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        if (applied.Count > 0 && File.Exists(backups.DatabasePath))
        {
            var backup = await backups.CreateAsync(BackupTypes.BeforeMigration, pending[^1], ct);
            logger.LogInformation("Säkerhetskopia före uppgradering: {Backup}", backup.Path);
        }

        logger.LogInformation("Kör databasmigreringar: {Migrations}", string.Join(", ", pending));
        await db.Database.MigrateAsync(ct);
    }
}
