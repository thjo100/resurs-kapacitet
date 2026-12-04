using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Livscykel för tekniska val (v1.9). Admin sätter Aktuell, Utgående eller Ej supporterad och, om det är känt,
/// när supporten upphör. Datumet gör livscykeln strängare: ett år innan supporten upphör blir värdet Utgående och
/// när datumet passerats Ej supporterad. Samma regler finns i frontend (utils/lifecycle.js).
/// </summary>
public static class Lifecycles
{
    /// <summary>Så många månader före supportslutet räknas värdet som utgående.</summary>
    public const int WarnMonths = 12;

    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "maj", "jun", "jul", "aug", "sep", "okt", "nov", "dec"];

    public static readonly Dictionary<OptionLifecycle, string> Names = new()
    {
        [OptionLifecycle.Aktuell] = "Aktuell",
        [OptionLifecycle.Utgaende] = "Utgående",
        [OptionLifecycle.EjSupporterad] = "Ej supporterad",
    };

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Livscykeln som gäller i dag: den som är satt, eller strängare om supportslutet är nära eller passerat.</summary>
    public static OptionLifecycle Effective(OptionLifecycle set, DateOnly? endsOn, DateOnly today)
    {
        if (endsOn is { } d)
        {
            if (d <= today) return OptionLifecycle.EjSupporterad;
            if (d <= today.AddMonths(WarnMonths) && set == OptionLifecycle.Aktuell) return OptionLifecycle.Utgaende;
        }
        return set;
    }

    public static OptionLifecycle Effective(ApplicationFieldOption o, DateOnly today) => Effective(o.Lifecycle, o.SupportEndsOn, today);

    public static string Month(DateOnly d) => $"{Months[d.Month - 1]} {d.Year}";

    /// <summary>Kort text: "Ej supporterad sedan nov 2026", "Utgående, support upphör apr 2027", "Utgående enligt beslut".</summary>
    public static string Describe(OptionLifecycle effective, DateOnly? endsOn, DateOnly today) => effective switch
    {
        OptionLifecycle.EjSupporterad when endsOn is { } d && d <= today => $"Ej supporterad sedan {Month(d)}",
        OptionLifecycle.EjSupporterad => "Ej supporterad",
        OptionLifecycle.Utgaende when endsOn is { } d => $"Utgående, support upphör {Month(d)}",
        OptionLifecycle.Utgaende => "Utgående enligt beslut",
        _ when endsOn is { } d => $"Aktuell, support till {Month(d)}",
        _ => "Aktuell",
    };

    /// <summary>Text för ändringsloggen: "Utgående, support upphör 2027-04-30".</summary>
    public static string LogText(OptionLifecycle set, DateOnly? endsOn) =>
        Names[set] + (endsOn is { } d ? $", support upphör {d:yyyy-MM-dd}" : "");

    /// <summary>
    /// Namnet på ett tekniskt val som det visas i varningar: värdet, med fältets namn först när värdet bara är
    /// ett versionsnummer ("Node-version 20" i stället för "20").
    /// </summary>
    public static string Label(string fieldName, string value) =>
        value.Length > 0 && char.IsDigit(value[0]) ? $"{fieldName} {value}" : value;

    public static string Label(ApplicationFieldOption o) => Label(o.Field?.Name ?? "", o.Value);

    /// <summary>Uppgraderingsuppdragens värden som text, t.ex. ".NET 8" eller "Node-version 20", per värdets id.</summary>
    public static async Task<Dictionary<int, string>> UpgradeNamesAsync(AppDbContext db, CancellationToken ct = default) =>
        (await db.ApplicationFieldOptions.AsNoTracking()
            .Where(o => db.Assignments.Any(a => a.UpgradeOptionId == o.Id))
            .Select(o => new { o.Id, o.Value, Field = o.Field!.Name })
            .ToListAsync(ct))
        .ToDictionary(o => o.Id, o => Label(o.Field, o.Value));

    public static async Task<string?> UpgradeNameAsync(AppDbContext db, int? optionId)
    {
        if (optionId is not { } id) return null;
        var o = await db.ApplicationFieldOptions.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Value, Field = x.Field!.Name }).FirstOrDefaultAsync();
        return o is null ? null : Label(o.Field, o.Value);
    }
}

/// <summary>Ett tekniskt val som behöver uppgraderas och de aktiva applikationer som använder det.</summary>
public record LifecycleUse(ApplicationFieldOption Option, OptionLifecycle Effective, List<Application> Apps);

public static class LifecycleUses
{
    /// <summary>
    /// Listvärden som i dag är Utgående eller Ej supporterade och som används av minst en aktiv applikation
    /// (eventuellt bara teamets). Ej supporterade först, sedan flest applikationer.
    /// </summary>
    public static async Task<List<LifecycleUse>> FindAsync(AppDbContext db, int? teamId = null, int? applicationId = null)
    {
        var today = Lifecycles.Today;
        var options = (await db.ApplicationFieldOptions.AsNoTracking().Include(o => o.Field)
                .Where(o => o.Field!.Type == ApplicationFieldType.Lista).ToListAsync())
            .Where(o => Lifecycles.Effective(o, today) != OptionLifecycle.Aktuell).ToList();
        if (options.Count == 0) return [];
        var fieldIds = options.Select(o => o.FieldId).Distinct().ToList();
        var apps = await db.Applications.AsNoTracking()
            .Where(a => a.IsActive && (teamId == null || a.TeamId == teamId) && (applicationId == null || a.Id == applicationId))
            .Include(a => a.FieldValues.Where(v => fieldIds.Contains(v.FieldId)))
            .ToListAsync();
        return options
            .Select(o => new LifecycleUse(o, Lifecycles.Effective(o, today),
                apps.Where(a => a.FieldValues.Any(v => v.FieldId == o.FieldId &&
                        string.Equals(v.Value, o.Value, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(a => a.Name, ApplicationViews.Swedish).ToList()))
            .Where(u => u.Apps.Count > 0)
            .OrderByDescending(u => u.Effective).ThenByDescending(u => u.Apps.Count)
            .ThenBy(u => Lifecycles.Label(u.Option), ApplicationViews.Swedish)
            .ToList();
    }

    /// <summary>"Vue" för "Vue 2", ".NET" för ".NET Framework 4.8", tomt för "20": värden i samma familj föreslås först.</summary>
    private static string Family(string value)
    {
        var first = value.Split(' ', 2)[0];
        var end = 0;
        while (end < first.Length && !char.IsDigit(first[end])) end++;
        return first[..end].ToLowerInvariant();
    }

    /// <summary>
    /// Värden i samma fält som är aktuella, i den ordning de föreslås som mål för en uppgradering: samma familj
    /// först, sedan längst support. Förslaget är det första i samma familj, om det finns något.
    /// </summary>
    public static (List<string> Targets, string? Suggested) Targets(ApplicationFieldOption option, IEnumerable<ApplicationFieldOption> fieldOptions)
    {
        var today = Lifecycles.Today;
        var family = Family(option.Value);
        var list = fieldOptions
            .Where(o => o.Id != option.Id && Lifecycles.Effective(o, today) == OptionLifecycle.Aktuell)
            .OrderByDescending(o => Family(o.Value) == family)
            .ThenByDescending(o => o.SupportEndsOn ?? DateOnly.MinValue)
            .ThenByDescending(o => o.SortOrder)
            .ToList();
        var suggested = list.FirstOrDefault(o => Family(o.Value) == family)?.Value;
        return (list.Select(o => o.Value).ToList(), suggested);
    }
}
