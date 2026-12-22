using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Info från funktionschefen (v1.38): vem som får infon, vem som ser den och vilka som bekräftat.
/// Mottagarna är de aktiva personerna där chefens konto är satt som chef (Resource.ManagerUserId),
/// eventuellt bara i vissa team, och som har ett eget konto. Se docs/plan-info-fran-chefen.md.
/// </summary>
public static class ManagerNotes
{
    public const string EntityType = "Info från chefen";
    public const int MaxTitle = 160;
    public const int MaxImageBytes = 3 * 1024 * 1024;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public static List<int> ParseTeams(string? stored) =>
        (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();

    public static string? JoinTeams(IEnumerable<int>? ids)
    {
        var list = (ids ?? []).Where(id => id > 0).Distinct().Order().ToList();
        return list.Count == 0 ? null : string.Join(",", list);
    }

    /// <summary>Infon når personen: rätt chef, och personens team finns med om infon gäller vissa team.</summary>
    public static bool Reaches(ManagerNote n, Resource r) =>
        r.ManagerUserId == n.AuthorUserId && (n.TeamIds is null || (r.TeamId is { } t && ParseTeams(n.TeamIds).Contains(t)));

    /// <summary>Chefens aktiva medarbetare (personerna där kontot är satt som chef).</summary>
    public static Task<List<Resource>> EmployeesAsync(AppDbContext db, int managerUserId, CancellationToken ct = default)
    {
        // Den som har slutat räknas bort från dagen efter sista dagen (v1.39), men är kvar som aktiv till årsskiftet.
        var today = Today;
        return db.Resources.AsNoTracking().Include(r => r.Team)
            .Where(r => r.ManagerUserId == managerUserId && r.IsActive && (r.EndDate == null || r.EndDate >= today))
            .OrderBy(r => r.Name).ToListAsync(ct);
    }

    /// <summary>Kontot som läser och personen kontot hör till, om kontot är kopplat.</summary>
    public static async Task<(User User, Resource? Resource)?> ViewerAsync(AppDbContext db, int? userId, CancellationToken ct = default)
    {
        if (userId is null) return null;
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId && x.IsActive, ct);
        if (u is null) return null;
        var r = u.ResourceId is { } rid ? await db.Resources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid, ct) : null;
        return (u, r);
    }

    /// <summary>Ordning på Översikt: Kritiskt först, sedan Viktigt, sedan Info. Inom samma nivå senast startad först.</summary>
    public static IEnumerable<ManagerNote> Ordered(IEnumerable<ManagerNote> notes) =>
        notes.OrderByDescending(n => n.Level).ThenByDescending(n => n.StartDate).ThenByDescending(n => n.Id);

    public static string LevelText(ManagerNoteLevel l) => l switch
    {
        ManagerNoteLevel.Kritiskt => "Kritiskt",
        ManagerNoteLevel.Viktigt => "Viktigt",
        _ => "Info",
    };

    public static string Period(DateOnly start, DateOnly end) => $"{start:yyyy-MM-dd} – {end:yyyy-MM-dd}";
}
