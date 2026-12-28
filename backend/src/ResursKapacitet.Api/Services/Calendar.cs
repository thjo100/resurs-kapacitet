using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

/// <summary>Annan ort eller tjänsteresa i kalendern.</summary>
public record WorkLocationDto(int Id, int ResourceId, string ResourceName, string? ResourceSlug, int? TeamId, string Place,
    DateOnly StartDate, DateOnly EndDate, string? Comment, string CreatedBy, bool CanEdit);

/// <summary>En händelse för gruppen.</summary>
public record CalendarEventDto(int Id, string Title, DateOnly StartDate, DateOnly EndDate, string? Place, string? Url,
    string? Description, string CreatedBy, DateTime CreatedAt, bool CanEdit);

/// <summary>
/// Den gemensamma kalendern (v1.43): annan ort eller tjänsteresa, och händelser för gruppen. Bara inloggade når den,
/// även när Kräv inloggning är av, eftersom den visar var personer befinner sig. Ingen av sorterna räknas som frånvaro
/// eller påverkar kapaciteten. Se docs/plan-kalender.md.
/// </summary>
public static class Calendar
{
    public const string LocationEntityType = "Annan ort";
    public const string EventEntityType = "Händelse";

    /// <summary>Dagar efter slutdatumet som en annan ort sparas.</summary>
    public const int RetentionDays = 90;

    /// <summary>Längsta period som går att hämta i ett anrop.</summary>
    public const int MaxRangeDays = 93;

    /// <summary>Längsta period för en post.</summary>
    public const int MaxLengthDays = 92;

    public const int MaxPlace = 80;
    public const int MaxComment = 200;
    public const int MaxTitle = 120;
    public const int MaxEventPlace = 120;
    public const int MaxUrl = 500;
    public const int MaxDescription = 1000;

    /// <summary>
    /// Får den inloggade lägga in, ändra eller ta bort annan ort för personen? Personen själv, chefen, teamledaren,
    /// planerare och admin (samma regel som Borta i dag).
    /// </summary>
    public static bool CanEditLocation(Absences.Viewer v, Resource r, int? teamLeadUserId) => DayAbsences.CanReport(v, r, teamLeadUserId);

    /// <summary>Får den inloggade lägga till händelser? Teammedlem och högre, inte Läsare.</summary>
    public static bool CanAddEvent(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true &&
        (user.IsInRole(nameof(UserRole.Teammedlem)) || user.IsInRole(nameof(UserRole.Planerare)) || user.IsInRole(nameof(UserRole.Admin)));

    /// <summary>Får den inloggade ändra och ta bort händelsen? Den som skapade den (om hen fortfarande får lägga till), planerare och admin.</summary>
    public static bool CanEditEvent(ClaimsPrincipal user, CalendarEvent e) =>
        PageEndpoints.IsPlanner(user) || (CanAddEvent(user) && e.CreatedByUserId is { } c && c == user.UserId());

    /// <summary>Ren text på en rad: utan styrtecken och dubbla mellanslag, kapad till max. Tomt blir null.</summary>
    public static string? Line(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var text = new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        while (text.Contains("  ")) text = text.Replace("  ", " ");
        if (text.Length == 0) return null;
        return text.Length > max ? text[..max].TrimEnd() : text;
    }

    /// <summary>Ren text med radbrytningar kvar (beskrivningen), utan andra styrtecken.</summary>
    public static string? Text(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var text = new string(s.Replace("\r\n", "\n").Select(c => c == '\n' || !char.IsControl(c) ? c : ' ').ToArray()).Trim();
        while (text.Contains("\n\n\n")) text = text.Replace("\n\n\n", "\n\n");
        if (text.Length == 0) return null;
        return text.Length > max ? text[..max].TrimEnd() : text;
    }

    /// <summary>Fel i perioden, eller null.</summary>
    public static string? PeriodError(DateOnly start, DateOnly end)
    {
        if (end < start) return "Till och med kan inte vara före Från.";
        if (end.DayNumber - start.DayNumber + 1 > MaxLengthDays) return $"En period får vara högst {MaxLengthDays} dagar.";
        return null;
    }

    /// <summary>"11–12 januari 2027", "30 januari–2 februari 2027" eller "13 januari 2027".</summary>
    public static string PeriodText(DateOnly start, DateOnly end)
    {
        string Day(DateOnly d) => $"{d.Day} {DayAbsences.Month(d.Month)}";
        if (start == end) return $"{Day(start)} {start.Year}";
        if (start.Year != end.Year) return $"{Day(start)} {start.Year}–{Day(end)} {end.Year}";
        if (start.Month == end.Month) return $"{start.Day}–{Day(end)} {end.Year}";
        return $"{Day(start)}–{Day(end)} {end.Year}";
    }

    /// <summary>Personerna den inloggade får lägga in annan ort för, den egna personen först.</summary>
    public static Task<List<DayAbsencePersonDto>> EditablePeopleAsync(AppDbContext db, Absences.Viewer v, CancellationToken ct = default) =>
        DayAbsences.ReportableAsync(db, v, ct);

    /// <summary>Annan ort och händelser som berör perioden from–to.</summary>
    public static async Task<(List<WorkLocationDto> Locations, List<CalendarEventDto> Events)> RangeAsync(AppDbContext db,
        ClaimsPrincipal user, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var v = await Absences.ViewerAsync(db, user);
        var leads = await Absences.LeadUsersAsync(db, null, ct);
        var locations = await db.WorkLocations.AsNoTracking().Include(l => l.Resource)
            .Where(l => l.StartDate <= to && l.EndDate >= from && l.Resource!.IsActive)
            .ToListAsync(ct);
        var events = await db.CalendarEvents.AsNoTracking()
            .Where(e => e.StartDate <= to && e.EndDate >= from)
            .ToListAsync(ct);
        return (
            locations
                .OrderBy(l => l.StartDate).ThenBy(l => l.Resource!.Name, ApplicationViews.Swedish)
                .Select(l => ToDto(l, CanEditLocation(v, l.Resource!, l.Resource!.TeamId is { } t ? leads.GetValueOrDefault(t) : null)))
                .ToList(),
            events
                .OrderBy(e => e.StartDate).ThenBy(e => e.Title, ApplicationViews.Swedish)
                .Select(e => ToDto(e, CanEditEvent(user, e)))
                .ToList());
    }

    public static WorkLocationDto ToDto(WorkLocation l, bool canEdit) => new(
        l.Id, l.ResourceId, l.Resource!.Name, l.Resource.Slug, l.Resource.TeamId, l.Place, l.StartDate, l.EndDate, l.Comment,
        l.CreatedBy, canEdit);

    public static CalendarEventDto ToDto(CalendarEvent e, bool canEdit) => new(
        e.Id, e.Title, e.StartDate, e.EndDate, e.Place, e.Url, e.Description, e.CreatedBy, e.CreatedAt, canEdit);

    /// <summary>
    /// Gallring: annan ort som slutade för mer än <see cref="RetentionDays"/> dagar sedan tas bort, och raderna om dem i
    /// ändringsloggen. Det är uppgifter om var en person har varit, och de behövs inte efteråt. Händelser sparas.
    /// Körs varje timme av <see cref="DayAbsenceMonitor"/>.
    /// </summary>
    public static async Task<int> PurgeAsync(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var cutoff = today.AddDays(-RetentionDays);
        var removed = await db.WorkLocations.Where(l => l.EndDate < cutoff).ExecuteDeleteAsync(ct);
        var existing = await db.WorkLocations.AsNoTracking().Select(l => l.Id).ToListAsync(ct);
        var logCutoff = cutoff.ToDateTime(TimeOnly.MinValue).ToUniversalTime();
        await db.ChangeLog
            .Where(c => c.EntityType == LocationEntityType && c.Timestamp < logCutoff &&
                (c.EntityId == null || !existing.Contains(c.EntityId.Value)))
            .ExecuteDeleteAsync(ct);
        return removed;
    }
}
