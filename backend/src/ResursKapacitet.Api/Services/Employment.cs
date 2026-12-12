using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>Period i ett anrop eller en import (v1.15). Null-fält kontrolleras i Employment.Parse.</summary>
public record EmploymentPeriodRequest(DateOnly? StartDate, DateOnly? EndDate, int? Percent, string? Note);

public record EmploymentPeriodDto(int Id, DateOnly StartDate, DateOnly? EndDate, int Percent, string? Note)
{
    /// <summary>Anteckningen tas bara med för den som får se den (planerare, admin och personen själv).</summary>
    public static EmploymentPeriodDto From(EmploymentPeriod p, bool includeNote) =>
        new(p.Id, p.StartDate, p.EndDate, p.Percent, includeNote ? p.Note : null);
}

/// <summary>
/// Sysselsättning i perioder (v1.15). Resursens ordinarie grad (EmploymentPercent) gäller utanför perioderna.
/// En månads grad är medelvärdet över månadens vardagar (måndag–fredag), så en period kan börja och sluta mitt i en
/// månad. Dagar utanför anställningen (StartDate–EndDate) räknas som 0 %. Samma regel finns i
/// frontend/src/utils/employment.js.
/// </summary>
public static class Employment
{
    public const int NoteMaxLength = 100;
    public const int MaxPeriods = 20;

    /// <summary>Perioderna i tidsordning.</summary>
    public static List<EmploymentPeriod> Ordered(IEnumerable<EmploymentPeriod> periods) =>
        periods.OrderBy(p => p.StartDate).ThenBy(p => p.Id).ToList();

    /// <summary>Graden som gäller en viss dag (ordinarie om ingen period täcker dagen).</summary>
    public static int PercentOn(int ordinary, IEnumerable<EmploymentPeriod> periods, DateOnly day) =>
        periods.FirstOrDefault(p => Covers(p, day))?.Percent ?? ordinary;

    public static bool Covers(EmploymentPeriod p, DateOnly day) => p.StartDate <= day && (p.EndDate is null || day <= p.EndDate);

    public static bool IsEmployedOn(Resource r, DateOnly day) =>
        (r.StartDate is null || r.StartDate <= day) && (r.EndDate is null || day <= r.EndDate);

    public static bool IsWeekday(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>
    /// Andelen (0–1) av en heltidsmånad som resursen arbetar: medelvärdet av graden över månadens vardagar, där dagar
    /// utanför anställningen räknas som 0. Utan perioder och med hela månaden anställd blir det EmploymentPercent / 100.
    /// </summary>
    public static double MonthFactor(Resource r, IReadOnlyCollection<EmploymentPeriod> periods, int year, int month)
    {
        var (sum, days) = (0, 0);
        foreach (var d in Weekdays(year, month))
        {
            days++;
            if (IsEmployedOn(r, d)) sum += PercentOn(r.EmploymentPercent, periods, d);
        }
        return days == 0 ? 0 : (double)sum / (days * 100);
    }

    /// <summary>Om resursen är anställd någon vardag i månaden.</summary>
    public static bool IsEmployedInMonth(Resource r, int year, int month) => Weekdays(year, month).Any(d => IsEmployedOn(r, d));

    public static IEnumerable<DateOnly> Weekdays(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        for (var d = first; d.Month == month; d = d.AddDays(1))
            if (IsWeekday(d)) yield return d;
    }

    /// <summary>
    /// Kontrollerar och rensar perioderna: datum och grad måste finnas, slutet får inte vara före början och perioderna
    /// får inte överlappa. Anteckningen trimmas. Returnerar ett felmeddelande, eller null om allt är rätt.
    /// </summary>
    public static string? Parse(IEnumerable<EmploymentPeriodRequest>? input, out List<EmploymentPeriod> periods)
    {
        periods = [];
        var list = (input ?? []).ToList();
        if (list.Count > MaxPeriods) return $"Högst {MaxPeriods} perioder.";
        foreach (var p in list)
        {
            if (p.StartDate is not { } start) return "Varje period måste ha ett från-datum.";
            if (p.Percent is not { } percent) return "Varje period måste ha en sysselsättningsgrad.";
            if (percent is < 0 or > 100) return "Sysselsättningsgraden måste vara 0–100 %.";
            if (p.EndDate is { } end && end < start)
                return $"Perioden som börjar {Date(start)} slutar före den börjar.";
            var note = string.IsNullOrWhiteSpace(p.Note) ? null : string.Join(' ', p.Note.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (note?.Length > NoteMaxLength) return $"Anteckningen får vara högst {NoteMaxLength} tecken.";
            periods.Add(new EmploymentPeriod { StartDate = start, EndDate = p.EndDate, Percent = percent, Note = note });
        }

        periods = Ordered(periods);
        for (var i = 1; i < periods.Count; i++)
        {
            var (prev, cur) = (periods[i - 1], periods[i]);
            if (prev.EndDate is null || prev.EndDate >= cur.StartDate)
                return $"Perioderna {Text(prev)} och {Text(cur)} överlappar.";
        }
        return null;
    }

    /// <summary>Ersätter resursens perioder. Returnerar en text för ändringsloggen, eller null om inget ändrats.</summary>
    public static string? Replace(AppDbContext db, Resource r, List<EmploymentPeriod> next)
    {
        var old = Ordered(r.EmploymentPeriods);
        var change = Describe(old, next);
        if (change is null) return null;
        db.EmploymentPeriods.RemoveRange(r.EmploymentPeriods);
        r.EmploymentPeriods = next.Select(p => new EmploymentPeriod
            { StartDate = p.StartDate, EndDate = p.EndDate, Percent = p.Percent, Note = p.Note }).ToList();
        return change;
    }

    /// <summary>
    /// Beskriver skillnaden mellan två listor för ändringsloggen. Perioder med samma från-datum räknas som samma
    /// period. Anteckningen står inte i loggen eftersom den kan vara känslig, bara att den ändrats.
    /// </summary>
    public static string? Describe(IReadOnlyList<EmploymentPeriod> old, IReadOnlyList<EmploymentPeriod> next)
    {
        var parts = new List<string>();
        foreach (var n in next)
        {
            var o = old.FirstOrDefault(x => x.StartDate == n.StartDate);
            if (o is null) parts.Add($"{Text(n)} lades till");
            else if (o.EndDate != n.EndDate || o.Percent != n.Percent) parts.Add($"{Text(o)} → {Text(n)}");
            else if (o.Note != n.Note) parts.Add($"anteckningen för {Text(n)} ändrades");
        }
        foreach (var o in old.Where(o => next.All(n => n.StartDate != o.StartDate)))
            parts.Add($"{Text(o)} togs bort");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>T.ex. "75 % 2027-03-15 – tills vidare".</summary>
    public static string Text(EmploymentPeriod p) =>
        $"{p.Percent} % {Date(p.StartDate)} – {(p.EndDate is { } e ? Date(e) : "tills vidare")}";

    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd");
}
