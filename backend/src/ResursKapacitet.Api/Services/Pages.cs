using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public record MonthRef(int Year, int Month);

/// <summary>Teamsidor: vilka delar som kan döljas.</summary>
public static class TeamPages
{
    public const string Occupancy = "belaggning";
    public const string Assignments = "uppdrag";
    public const string Skills = "kompetenser";
    // Fler delar som kan döljas (v1.40). Applikationer och teknik lämnas då inte ut av servern.
    public const string About = "om-oss";
    public const string Applications = "applikationer";
    public const string Tech = "teknik";
    public const string Wishes = "onskemal";
    public const string Links = "lankar";
    public const string Order = "bestall";
    public static readonly string[] Sections = [Occupancy, Assignments, Skills, About, Applications, Tech, Wishes, Links, Order];
    public const int MaxLinks = 20;
}

/// <summary>Personsidor: delar som kan döljas, mönster och vem som får redigera.</summary>
public static partial class PersonPages
{
    public const string Assignments = "uppdrag";
    public const string Occupancy = "belaggning";
    public const string Skills = "kompetenser";
    public const string Changes = "andringar";
    public static readonly string[] Sections = [Assignments, Occupancy, Skills, Changes];
    public static readonly string[] Patterns = ["none", "lines", "dots"];
    public const string DefaultPattern = "lines";
    public const int StatusMaxLength = 80;
    public const int MaxSkills = 30;
    public const int SkillMaxLength = 40;
    public const int MaxLinks = 10;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    public static partial Regex HexColor();

    /// <summary>
    /// Får inloggad användare redigera personsidan? Admin får redigera alla. Teammedlem och Planerare får
    /// redigera sidan för resursen som kontot är kopplat till. Läsare får inte redigera.
    /// </summary>
    public static async Task<bool> CanEditAsync(AppDbContext db, ClaimsPrincipal principal, int resourceId)
    {
        if (principal.UserId() is not { } uid) return false;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uid && u.IsActive);
        if (user is null) return false;
        if (user.Role == UserRole.Admin) return true;
        return user.ResourceId == resourceId && user.Role is UserRole.Teammedlem or UserRole.Planerare;
    }

    public static List<string> SplitSkills(string? skills) =>
        (skills ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>
    /// Rensar kompetenser: trimmar, tar bort tomma och dubbletter. Dubbletter jämförs på katalogens nyckel (v1.16),
    /// så "Vue.js" och "vuejs" räknas som samma.
    /// </summary>
    public static List<string> CleanSkills(IEnumerable<string>? skills) =>
        (skills ?? [])
            .Select(SkillCatalog.CleanName).OfType<string>()
            .DistinctBy(SkillCatalog.Key)
            .ToList();

    /// <summary>Version för profilbilden (millisekunder), används för att ladda om bilden när den byts.</summary>
    public static long PhotoVersion(DateTime updatedAt) =>
        new DateTimeOffset(DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    /// <summary>Statusen om den fortfarande ska visas.</summary>
    public static string? CurrentStatus(Resource r, DateTime nowUtc) =>
        string.IsNullOrWhiteSpace(r.Status) || (r.StatusUntil is { } until && until <= nowUtc) ? null : r.Status;
}

public static class Sections
{
    public static List<string> Parse(string? stored, string[] known) =>
        (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(known.Contains).Distinct().ToList();

    /// <summary>Sparas som kommaseparerad text, null om inget är dolt.</summary>
    public static string? Join(IEnumerable<string>? hidden, string[] known)
    {
        var list = (hidden ?? []).Select(h => h.Trim().ToLowerInvariant()).Where(known.Contains).Distinct().ToList();
        return list.Count == 0 ? null : string.Join(',', list);
    }

    public static string? Unknown(IEnumerable<string>? hidden, string[] known) =>
        (hidden ?? []).FirstOrDefault(h => !known.Contains(h.Trim().ToLowerInvariant()));
}

/// <summary>Beläggning för en grupp resurser under några månader, även över ett årsskifte.</summary>
public class LoadWindow
{
    public required List<MonthRef> Months { get; init; }
    /// <summary>Kapacitet per resurs och månad i fönstret.</summary>
    public required Dictionary<int, int[]> Capacity { get; init; }
    /// <summary>Planerade timmar per resurs och månad i fönstret.</summary>
    public required Dictionary<int, int[]> Allocated { get; init; }
    /// <summary>Planerade timmar per (resurs, uppdrag) och månad i fönstret.</summary>
    public required Dictionary<(int ResourceId, int AssignmentId), int[]> ByAssignment { get; init; }

    public int[] CapacityOf(int resourceId) => Capacity.GetValueOrDefault(resourceId) ?? new int[Months.Count];
    public int[] AllocatedOf(int resourceId) => Allocated.GetValueOrDefault(resourceId) ?? new int[Months.Count];

    /// <summary>Innevarande månad och de följande (count st).</summary>
    public static List<MonthRef> Upcoming(DateTime now, int count = 3)
    {
        var first = new DateTime(now.Year, now.Month, 1);
        return Enumerable.Range(0, count).Select(i => first.AddMonths(i)).Select(d => new MonthRef(d.Year, d.Month)).ToList();
    }

    /// <summary>Ett helt år, JAN–DEC.</summary>
    public static List<MonthRef> Year(int year) => Enumerable.Range(1, 12).Select(m => new MonthRef(year, m)).ToList();

    public static async Task<LoadWindow> BuildAsync(AppDbContext db, AppSettings settings, IReadOnlyCollection<Resource> resources,
        List<MonthRef> months, CancellationToken ct = default)
    {
        var ids = resources.Select(r => r.Id).ToList();
        var years = months.Select(m => m.Year).Distinct().ToList();
        var index = months.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i);

        var overrides = await db.CapacityOverrides.AsNoTracking()
            .Where(o => years.Contains(o.Year) && ids.Contains(o.ResourceId)).ToListAsync(ct);
        var periods = await db.EmploymentPeriods.AsNoTracking().Where(p => ids.Contains(p.ResourceId)).ToListAsync(ct);
        var shares = await Absences.SharesAsync(db, years, ids, ct);
        var cal = await WorkCalendar.LoadAsync(db, ct);
        var dayFactors = years.ToDictionary(y => y, cal.DayFactors);
        var capacity = new Dictionary<int, int[]>();
        foreach (var r in resources)
        {
            var perYear = years.ToDictionary(y => y, y => CapacityCalculator.ForYear(r, settings, y, overrides, periods,
                shares.GetValueOrDefault((r.Id, y)), dayFactors[y]));
            capacity[r.Id] = months.Select(m => perYear[m.Year][m.Month - 1]).ToArray();
        }

        var rows = await db.AllocationMonths.AsNoTracking()
            .Where(m => years.Contains(m.Year) && ids.Contains(m.Allocation!.ResourceId) && m.Hours != 0)
            .Select(m => new { m.Allocation!.ResourceId, m.Allocation.AssignmentId, m.Year, m.Month, m.Hours })
            .ToListAsync(ct);

        var allocated = new Dictionary<int, int[]>();
        var byAssignment = new Dictionary<(int, int), int[]>();
        foreach (var row in rows)
        {
            if (!index.TryGetValue(new MonthRef(row.Year, row.Month), out var i)) continue;
            if (!allocated.TryGetValue(row.ResourceId, out var a)) allocated[row.ResourceId] = a = new int[months.Count];
            a[i] += row.Hours;
            var key = (row.ResourceId, row.AssignmentId);
            if (!byAssignment.TryGetValue(key, out var b)) byAssignment[key] = b = new int[months.Count];
            b[i] += row.Hours;
        }

        return new LoadWindow { Months = months, Capacity = capacity, Allocated = allocated, ByAssignment = byAssignment };
    }
}
