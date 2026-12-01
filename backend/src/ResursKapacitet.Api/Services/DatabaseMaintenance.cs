using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Databasen har migreringar som den här versionen inte känner till, dvs. den kommer från en nyare version.</summary>
public sealed class NewerSchemaException(IReadOnlyList<string> unknown) : Exception(
    $"Databasen kommer från en nyare version av Resurs & Kapacitet (okända migreringar: {string.Join(", ", unknown)}). " +
    "Den här versionen startar inte, för att inte skriva fel i data. Kör den nyare versionen igen, eller återställ " +
    "säkerhetskopian från före uppgraderingen: rk restore <fil> (se docs/drift.md). " +
    "ALLOW_NEWER_SCHEMA=true startar ändå på egen risk.")
{
    public IReadOnlyList<string> Unknown { get; } = unknown;
}

public static class DatabaseMaintenance
{
    /// <summary>
    /// Körs vid start: stoppar om databasen är nyare än appen, tar en säkerhetskopia före schemaändringar
    /// och kör sedan nya migreringar.
    /// </summary>
    public static async Task MigrateWithBackupAsync(AppDbContext db, BackupService backups, bool allowNewerSchema,
        ILogger logger, CancellationToken ct = default)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var unknown = applied.Where(m => !known.Contains(m)).ToList();
        if (unknown.Count > 0)
        {
            if (!allowNewerSchema) throw new NewerSchemaException(unknown);
            logger.LogWarning("ALLOW_NEWER_SCHEMA=true: startar mot en databas från en nyare version ({Migrations}).",
                string.Join(", ", unknown));
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count == 0) return;

        if (applied.Count > 0 && File.Exists(backups.DatabasePath))
        {
            var backup = await backups.CreateAsync(BackupTypes.BeforeMigration, pending[^1], ct);
            logger.LogInformation("Säkerhetskopia före uppgradering: {Backup}", backup.Path);
        }

        logger.LogInformation("Kör databasmigreringar: {Migrations}", string.Join(", ", pending));
        await db.Database.MigrateAsync(ct);
    }
}
