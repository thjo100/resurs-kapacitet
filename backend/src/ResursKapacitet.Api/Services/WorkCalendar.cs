using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>En avvikande arbetsdag som den visas och sparas. Hours 0 = klämdag.</summary>
public record WorkdayExceptionDto(DateOnly Date, int Hours, string Name);

/// <summary>
/// Avvikande arbetsdagar en månad, för Planering och Admin › Inställningar (v1.35). DayFactor = månadens timmar efter
/// de avvikande dagarna / timmarna utan dem. Overlap = månadsfaktorn är under 1 samtidigt, så att samma ledighet kan
/// vara inräknad två gånger. Appen använder då det lägsta, men visar en signal.
/// </summary>
public record WorkdayMonthDto(int Month, double DayFactor, int Bridges, int Shortened, int LostHours, int NormalHours,
    string Text, bool Overlap);

/// <summary>
/// Arbetskalendern (v1.35): svenska helgdagar (Holidays) plus organisationens avvikande arbetsdagar. En klämdag är
/// ingen arbetsdag. En förkortad dag är en arbetsdag som väger timmar / normal arbetsdag. Samma regler finns i
/// frontend/src/utils/holidays.js. Se docs/plan-klamdagar.md.
/// </summary>
public sealed class WorkCalendar
{
    /// <summary>Bara helgdagar, inga avvikande dagar.</summary>
    public static readonly WorkCalendar Plain = new([], 8);

    private readonly Dictionary<DateOnly, WorkdayException> _days;

    public WorkCalendar(IEnumerable<WorkdayException> days, int normalHours)
    {
        _days = days.GroupBy(d => d.Date).ToDictionary(g => g.Key, g => g.First());
        NormalHours = Math.Clamp(normalHours, 1, 24);
    }

    public int NormalHours { get; }

    public static async Task<WorkCalendar> LoadAsync(AppDbContext db, CancellationToken ct = default)
    {
        var days = await db.WorkdayExceptions.AsNoTracking().ToListAsync(ct);
        var normal = await db.Settings.AsNoTracking().Select(s => (int?)s.NormalWorkdayHours).FirstOrDefaultAsync(ct) ?? 8;
        return new WorkCalendar(days, normal);
    }

    public WorkdayException? Exception(DateOnly d) => _days.GetValueOrDefault(d);

    public bool IsBridgeDay(DateOnly d) => Holidays.IsWorkday(d) && _days.TryGetValue(d, out var e) && e.Hours <= 0;

    /// <summary>Mån–fre som inte är helgdag eller klämdag.</summary>
    public bool IsWorkday(DateOnly d) => Holidays.IsWorkday(d) && !IsBridgeDay(d);

    /// <summary>Hur mycket dagen väger: 0 för ledig dag, timmar / normal arbetsdag för förkortad dag, annars 1.</summary>
    public double Weight(DateOnly d)
    {
        if (!IsWorkday(d)) return 0;
        return _days.TryGetValue(d, out var e) ? Math.Min(1, (double)e.Hours / NormalHours) : 1;
    }

    public int WorkdaysInMonth(int year, int month)
    {
        var n = 0;
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
            if (IsWorkday(d)) n++;
        return n;
    }

    /// <summary>Månadens arbetsdagar viktade efter timmar (en förkortad dag på 4 av 8 h = 0,5).</summary>
    public double WeightedDaysInMonth(int year, int month)
    {
        var n = 0.0;
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1)) n += Weight(d);
        return n;
    }

    /// <summary>Andelen av månadens normala timmar som återstår efter de avvikande dagarna. 1 = inga avvikande dagar.</summary>
    public double DayFactor(int year, int month)
    {
        var plain = Holidays.WorkdaysInMonth(year, month);
        return plain == 0 ? 1 : WeightedDaysInMonth(year, month) / plain;
    }

    public double[] DayFactors(int year) => Enumerable.Range(1, 12).Select(m => DayFactor(year, m)).ToArray();

    /// <summary>Årets avvikande dagar som infaller på en arbetsdag (en klämdag på en helgdag gör ingen skillnad).</summary>
    public List<WorkdayException> InMonth(int year, int month) =>
        _days.Values.Where(e => e.Date.Year == year && e.Date.Month == month && Holidays.IsWorkday(e.Date))
            .OrderBy(e => e.Date).ToList();

    /// <summary>Månaderna med avvikande dagar, med texten till verktygstipset och signalen för dubbel neddragning.</summary>
    public List<WorkdayMonthDto> Months(int year, double[] monthFactors)
    {
        var result = new List<WorkdayMonthDto>();
        for (var m = 1; m <= 12; m++)
        {
            var list = InMonth(year, m);
            if (list.Count == 0) continue;
            var bridges = list.Count(e => e.Hours <= 0);
            var shortened = list.Count - bridges;
            var lost = list.Sum(e => Math.Max(0, NormalHours - Math.Min(e.Hours, NormalHours)));
            var normal = Holidays.WorkdaysInMonth(year, m) * NormalHours;
            var factor = DayFactor(year, m);
            var parts = list.Select(e => e.Hours <= 0
                ? $"{e.Name} {e.Date.Day}/{e.Date.Month} (ledig)"
                : $"{e.Name} {e.Date.Day}/{e.Date.Month} ({e.Hours} h)");
            var mf = m - 1 < monthFactors.Length ? monthFactors[m - 1] : 1;
            var overlap = mf < 1 && factor < 1;
            var text = $"Avvikande arbetsdagar: {string.Join(", ", parts)}. {normal - lost} av {normal} h för heltid, faktor {Fmt(factor)}.";
            if (overlap)
                text += $" Månadsfaktorn är också {Fmt(mf)}. Appen räknar bara med det lägsta, så inget dras av två gånger.";
            result.Add(new WorkdayMonthDto(m, factor, bridges, shortened, lost, normal, text, overlap));
        }
        return result;
    }

    private static string Fmt(double v) => v.ToString("0.###", CultureInfo.GetCultureInfo("sv-SE"));

    public static WorkdayExceptionDto ToDto(WorkdayException e) => new(e.Date, e.Hours, e.Name);

    /// <summary>
    /// Förslag på avvikande dagar för ett år, som admin behåller eller tar bort. Klämdag = en vardag mellan en helgdag
    /// och helgen. Förkortad (halv dag) = vardagen före en helgdag. Avtalen skiljer sig, så det är bara ett förslag.
    /// </summary>
    public static List<WorkdayExceptionDto> Suggest(int year, int normalHours)
    {
        var holidays = Holidays.ForYear(year);
        var result = new Dictionary<DateOnly, WorkdayExceptionDto>();
        var shortHours = Math.Max(1, normalHours / 2);
        // Lediga aftnar (midsommar, jul, nyår) räknas redan som helgdagar och behöver ingen förkortad dag före.
        foreach (var (date, name) in holidays.OrderBy(h => h.Key))
        {
            var isWeekday = date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            if (!isWeekday) continue;
            // Klämdag: torsdag-helgdag → fredag, tisdag-helgdag → måndag.
            var bridge = date.DayOfWeek switch
            {
                DayOfWeek.Thursday => date.AddDays(1),
                DayOfWeek.Tuesday => date.AddDays(-1),
                _ => (DateOnly?)null,
            };
            if (bridge is { } b && b.Year == year && Holidays.IsWorkday(b))
                result[b] = new WorkdayExceptionDto(b, 0, $"Klämdag {(b > date ? "efter" : "före")} {Lower(name)}");
        }
        foreach (var (date, name) in holidays.OrderBy(h => h.Key))
        {
            if (name is "Midsommarafton" or "Julafton" or "Nyårsafton" or "Midsommardagen" or "Juldagen" or "Annandag jul"
                or "Påskdagen" or "Annandag påsk") continue;
            var before = date.AddDays(-1);
            // Dagen före en helgdag på lördag (alla helgons dag) är fredagen.
            if (before.Year != year || !Holidays.IsWorkday(before) || result.ContainsKey(before)) continue;
            var label = name switch
            {
                "Trettondedag jul" => "Trettondagsafton",
                "Långfredagen" => "Skärtorsdagen",
                "Första maj" => "Valborgsmässoafton",
                "Alla helgons dag" => "Allhelgonaafton",
                _ => $"Dagen före {Lower(name)}",
            };
            result[before] = new WorkdayExceptionDto(before, shortHours, label);
        }
        return result.Values.OrderBy(x => x.Date).ToList();
    }

    private static string Lower(string s) => s.StartsWith("Sveriges") || s.StartsWith("Kristi") ? s : char.ToLower(s[0]) + s[1..];
}
