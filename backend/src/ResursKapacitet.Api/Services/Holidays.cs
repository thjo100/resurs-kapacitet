namespace ResursKapacitet.Api.Services;

/// <summary>
/// Svenska helgdagar och arbetsdagar (v1.32), för planerad frånvaro. Midsommarafton, julafton och nyårsafton räknas
/// som lediga dagar, som hos de flesta arbetsgivare. Samma regler finns i frontend/src/utils/holidays.js.
/// </summary>
public static class Holidays
{
    private static readonly Dictionary<int, Dictionary<DateOnly, string>> Cache = [];

    /// <summary>Påskdagen (gregoriansk, Meeus/Jones/Butcher).</summary>
    public static DateOnly Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451;
        int month = (h + l - 7 * m + 114) / 31, day = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(year, month, day);
    }

    /// <summary>Årets helgdagar och lediga aftnar som infaller på vardagar eller helger, med namn.</summary>
    public static IReadOnlyDictionary<DateOnly, string> ForYear(int year)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(year, out var cached)) return cached;
            var easter = Easter(year);
            // Midsommarafton: fredagen mellan 19 och 25 juni. Alla helgons dag: lördagen 31 okt–6 nov.
            var midsummerEve = Enumerable.Range(19, 7).Select(d => new DateOnly(year, 6, d)).First(d => d.DayOfWeek == DayOfWeek.Friday);
            var allSaints = Enumerable.Range(0, 7).Select(d => new DateOnly(year, 10, 31).AddDays(d)).First(d => d.DayOfWeek == DayOfWeek.Saturday);
            var list = new Dictionary<DateOnly, string>
            {
                [new DateOnly(year, 1, 1)] = "Nyårsdagen",
                [new DateOnly(year, 1, 6)] = "Trettondedag jul",
                [easter.AddDays(-2)] = "Långfredagen",
                [easter] = "Påskdagen",
                [easter.AddDays(1)] = "Annandag påsk",
                [new DateOnly(year, 5, 1)] = "Första maj",
                [easter.AddDays(39)] = "Kristi himmelsfärds dag",
                [new DateOnly(year, 6, 6)] = "Sveriges nationaldag",
                [midsummerEve] = "Midsommarafton",
                [midsummerEve.AddDays(1)] = "Midsommardagen",
                [allSaints] = "Alla helgons dag",
                [new DateOnly(year, 12, 24)] = "Julafton",
                [new DateOnly(year, 12, 25)] = "Juldagen",
                [new DateOnly(year, 12, 26)] = "Annandag jul",
                [new DateOnly(year, 12, 31)] = "Nyårsafton",
            };
            Cache[year] = list;
            return list;
        }
    }

    public static bool IsHoliday(DateOnly d) => ForYear(d.Year).ContainsKey(d);

    /// <summary>Måndag–fredag som inte är en helgdag eller ledig afton.</summary>
    public static bool IsWorkday(DateOnly d) =>
        d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !IsHoliday(d);

    /// <summary>Antal arbetsdagar i en månad.</summary>
    public static int WorkdaysInMonth(int year, int month)
    {
        var n = 0;
        for (var d = new DateOnly(year, month, 1); d.Month == month; d = d.AddDays(1))
            if (IsWorkday(d)) n++;
        return n;
    }
}
