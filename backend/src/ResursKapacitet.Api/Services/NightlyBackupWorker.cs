namespace ResursKapacitet.Api.Services;

/// <summary>
/// Tar en säkerhetskopia varje natt (BACKUP_TIME, standard 02:00 lokal tid) och gallrar gamla.
/// Har servern varit avstängd så att en natt missats tas en kopia strax efter start.
/// </summary>
public sealed class NightlyBackupWorker(BackupService backups, TimeProvider time, ILogger<NightlyBackupWorker> logger)
    : BackgroundService
{
    public static readonly TimeSpan Overdue = TimeSpan.FromHours(26);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var options = backups.Options;
        if (!options.Enabled)
        {
            logger.LogWarning("Nattliga säkerhetskopior är avstängda (BACKUP_ENABLED=false).");
            return;
        }
        logger.LogInformation("Nattlig säkerhetskopia kl {Time} till {Dir}.", options.Time.ToString("HH:mm"), options.BackupDir);

        try
        {
            var last = backups.List().FirstOrDefault(f => f.Type == BackupTypes.Nightly);
            if (last is null || time.GetLocalNow() - last.Created > Overdue)
            {
                await Task.Delay(TimeSpan.FromMinutes(2), time, ct);
                await RunOnceAsync(ct);
            }

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(DelayUntilNext(time.GetLocalNow(), options.Time), time, ct);
                await RunOnceAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Appen stängs.
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            await backups.CreateAsync(BackupTypes.Nightly, null, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            backups.ReportError(ex.Message);
            logger.LogError(ex, "Nattlig säkerhetskopia misslyckades.");
        }
    }

    /// <summary>Tid kvar till nästa gång klockan är <paramref name="at"/> (i morgon om den redan passerats i dag).</summary>
    public static TimeSpan DelayUntilNext(DateTimeOffset now, TimeOnly at)
    {
        var next = now.Date + at.ToTimeSpan();
        if (next <= now.DateTime) next = next.AddDays(1);
        return next - now.DateTime;
    }
}
