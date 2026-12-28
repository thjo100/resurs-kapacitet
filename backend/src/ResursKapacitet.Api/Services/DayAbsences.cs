using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>En anmälan om Borta i dag. ReportedBy bara för den som ser frånvarodetaljer om personen.</summary>
public record DayAbsenceDto(int Id, int ResourceId, string ResourceName, string? ResourceSlug, int? TeamId,
    DateOnly StartDate, DateOnly? ReturnDate, DayPart Part, string? Message, string? ReportedBy, bool CanEdit);

/// <summary>En person den inloggade får anmäla som borta.</summary>
public record DayAbsencePersonDto(int Id, string Name, bool Self);

/// <summary>
/// Borta i dag (v1.41): frånvaro som anmäls samma dag, utan typ och utan orsak. Alla inloggade ser vem som är borta
/// i dag, som mejlet till funktionen gjorde förut. Tidigare anmälningar lämnas aldrig ut och gallras efter
/// <see cref="RetentionDays"/> dagar. Se docs/plan-franvaro-idag.md.
/// </summary>
public static class DayAbsences
{
    public const string EntityType = "Borta i dag";

    /// <summary>Dagar efter återkomsten som en anmälan sparas.</summary>
    public const int RetentionDays = 30;

    /// <summary>Arbetsdagar utan återdatum innan chefen påminns.</summary>
    public const int RemindAfterWorkdays = 5;

    public const int MaxMessage = 200;

    /// <summary>Längsta tid framåt som ett återdatum får ligga.</summary>
    public const int MaxDaysAhead = 60;

    private static readonly string[] MonthNames =
        ["januari", "februari", "mars", "april", "maj", "juni", "juli", "augusti", "september", "oktober", "november", "december"];

    /// <summary>Månadens namn, t.ex. mars.</summary>
    public static string Month(int month) => MonthNames[month - 1];

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Gäller anmälan den dagen?</summary>
    public static bool IsActive(DayAbsence d, DateOnly day) => d.StartDate <= day && (d.ReturnDate is null || d.ReturnDate > day);

    /// <summary>
    /// Får den inloggade anmäla personen som borta, ändra eller ta bort anmälan? Personen själv, chefen,
    /// teamledaren, planerare och admin.
    /// </summary>
    public static bool CanReport(Absences.Viewer v, Resource r, int? teamLeadUserId) =>
        v.Planner || (v.ResourceId is { } rid && rid == r.Id) ||
        (v.UserId is { } uid && (uid == r.ManagerUserId || uid == teamLeadUserId));

    /// <summary>Meddelandet i ren text: en rad, utan styrtecken, högst <see cref="MaxMessage"/> tecken.</summary>
    public static string? CleanMessage(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var text = new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        if (text.Length == 0) return null;
        return text.Length > MaxMessage ? text[..MaxMessage] : text;
    }

    public static string PartText(DayPart p) => p switch
    {
        DayPart.Formiddag => "förmiddag",
        DayPart.Eftermiddag => "eftermiddag",
        _ => "hela dagen",
    };

    /// <summary>"åter i morgon", "åter 7 januari" eller "åter okänt".</summary>
    public static string ReturnText(DateOnly? ret, DateOnly today, WorkCalendar cal)
    {
        if (ret is not { } r) return "åter okänt";
        var next = today.AddDays(1);
        while (!cal.IsWorkday(next) && next < r) next = next.AddDays(1);
        if (r <= next) return "åter i morgon";
        return $"åter {r.Day} {Month(r.Month)}{(r.Year != today.Year ? $" {r.Year}" : "")}";
    }

    /// <summary>Personerna den inloggade får anmäla, den egna personen först.</summary>
    public static async Task<List<DayAbsencePersonDto>> ReportableAsync(AppDbContext db, Absences.Viewer v, CancellationToken ct = default)
    {
        if (v.UserId is null) return [];
        var leads = await Absences.LeadUsersAsync(db, null, ct);
        var people = await db.Resources.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        return people
            .Where(r => CanReport(v, r, r.TeamId is { } t ? leads.GetValueOrDefault(t) : null))
            .Select(r => new DayAbsencePersonDto(r.Id, r.Name, r.Id == v.ResourceId))
            .OrderByDescending(p => p.Self).ThenBy(p => p.Name, ApplicationViews.Swedish).ToList();
    }

    /// <summary>Anmälningarna som gäller i dag, med namnen. Bara dagens, aldrig tidigare.</summary>
    public static async Task<List<DayAbsenceDto>> ActiveAsync(AppDbContext db, ClaimsPrincipal user, DateOnly today,
        CancellationToken ct = default)
    {
        var v = await Absences.ViewerAsync(db, user);
        var details = await Absences.DetailResourceIdsAsync(db, user, ct);
        var leads = await Absences.LeadUsersAsync(db, null, ct);
        var list = await db.DayAbsences.AsNoTracking().Include(d => d.Resource)
            .Where(d => d.StartDate <= today && (d.ReturnDate == null || d.ReturnDate > today))
            .ToListAsync(ct);
        return list
            .OrderBy(d => d.Resource!.Name, ApplicationViews.Swedish)
            .Select(d => ToDto(d, Absences.SeesDetails(details, d.ResourceId),
                CanReport(v, d.Resource!, d.Resource!.TeamId is { } t ? leads.GetValueOrDefault(t) : null)))
            .ToList();
    }

    public static DayAbsenceDto ToDto(DayAbsence d, bool details, bool canEdit) => new(
        d.Id, d.ResourceId, d.Resource!.Name, d.Resource.Slug, d.Resource.TeamId, d.StartDate, d.ReturnDate, d.Part, d.Message,
        details ? d.ReportedBy : null, canEdit);

    /// <summary>
    /// Gallring: anmälningar där personen kom tillbaka för mer än <see cref="RetentionDays"/> dagar sedan tas bort,
    /// och raderna om dem i ändringsloggen. Körs varje timme av <see cref="DayAbsenceMonitor"/>.
    /// </summary>
    public static async Task<int> PurgeAsync(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var cutoff = today.AddDays(-RetentionDays);
        var removed = await db.DayAbsences.Where(d => d.ReturnDate != null && d.ReturnDate < cutoff).ExecuteDeleteAsync(ct);
        var existing = await db.DayAbsences.AsNoTracking().Select(d => d.Id).ToListAsync(ct);
        var logCutoff = today.ToDateTime(TimeOnly.MinValue).AddDays(-RetentionDays).ToUniversalTime();
        await db.ChangeLog
            .Where(c => c.EntityType == EntityType && c.Timestamp < logCutoff && (c.EntityId == null || !existing.Contains(c.EntityId.Value)))
            .ExecuteDeleteAsync(ct);
        return removed;
    }

    /// <summary>
    /// Påminnelse till chefen (eller teamledaren om chef saknas) när någon har varit borta i
    /// <see cref="RemindAfterWorkdays"/> arbetsdagar utan återdatum.
    /// </summary>
    public static async Task RemindAsync(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var open = await db.DayAbsences.Include(d => d.Resource)
            .Where(d => d.ReturnDate == null && d.RemindedAt == null && d.StartDate < today).ToListAsync(ct);
        if (open.Count == 0) return;
        var cal = await WorkCalendar.LoadAsync(db, ct);
        foreach (var d in open)
        {
            var days = 0;
            for (var x = d.StartDate; x <= today; x = x.AddDays(1)) if (cal.IsWorkday(x)) days++;
            if (days <= RemindAfterWorkdays) continue;
            var r = d.Resource!;
            var to = r.ManagerUserId ?? await Absences.LeadUserAsync(db, r.TeamId, ct);
            if (to is { } uid)
                db.AbsenceNotices.Add(new AbsenceNotice
                {
                    UserId = uid,
                    Text = $"{r.Name} har varit borta sedan {d.StartDate.Day} {Month(d.StartDate.Month)} utan återdatum. " +
                           "Lägg in planerad frånvaro eller en avvikelse på Planering om det blir längre.",
                });
            d.RemindedAt = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Gallring och påminnelser för Borta i dag, och gallring av annan ort i kalendern, vid start och varje timme.</summary>
public class DayAbsenceMonitor(IServiceScopeFactory scopes, ILogger<DayAbsenceMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await DayAbsences.PurgeAsync(db, DayAbsences.Today, stoppingToken);
                await DayAbsences.RemindAsync(db, DayAbsences.Today, stoppingToken);
                // Kalendern (v1.43): annan ort och tjänsteresor gallras 90 dagar efter slutdatumet.
                await Calendar.PurgeAsync(db, DayAbsences.Today, stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Kunde inte gallra Borta i dag"); }
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
