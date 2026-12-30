using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public static class CapacityCalculator
{
    /// <summary>
    /// Planeringsbar kapacitet per månad (JAN..DEC) för en resurs ett visst år.
    /// Kapacitet = (egen kapacitet ?? standard) × sysselsättning × planeringstak × månadsfaktor.
    /// Sysselsättningen är medelvärdet av graden över månadens vardagar: ordinarie grad, eller periodens grad där en
    /// period gäller (v1.15), och 0 utanför anställningen. En kapacitetsavvikelse ersätter det beräknade värdet, men
    /// bara en månad då resursen är anställd. Utan perioder och med hela månaden anställd blir det som före v1.15.
    /// </summary>
    /// <param name="overrides">Avvikelser. Null = resursens egna (CapacityOverrides).</param>
    /// <param name="periods">Sysselsättningsperioder för flera resurser. Null = resursens egna (EmploymentPeriods).</param>
    /// <param name="absentShare">
    /// Planerad frånvaro (v1.32): andelen av månadens arbetsdagar som personen har godkänd frånvaro, per månad 1–12.
    /// Med Arbetsdagar automatiskt (v1.47) multipliceras även arbetsdagsfaktorn (WorkdayFactor) in, och månadsfaktorn
    /// betyder bara semester och ledighet.
    /// Månadsfaktorn är ett antagande om frånvaron (t.ex. 0,25 i juli). När personens egen frånvaro är känd används
    /// det lägsta av månadsfaktorn och andelen på plats, så att samma semester inte dras av två gånger.
    /// </param>
    /// <param name="dayFactors">
    /// Avvikande arbetsdagar (v1.35): andelen av månadens normala timmar som återstår efter klämdagar och förkortade
    /// dagar, per månad (12 värden). Kända dagar och personens frånvaro multipliceras, och det lägsta av det och
    /// månadsfaktorn används, så att en ledighet som månadsfaktorn redan räknar med inte dras av två gånger.
    /// </param>
    public static int[] ForYear(Resource resource, AppSettings settings, int year,
        IEnumerable<CapacityOverride>? overrides = null, IEnumerable<EmploymentPeriod>? periods = null,
        IReadOnlyDictionary<int, double>? absentShare = null, IReadOnlyList<double>? dayFactors = null)
    {
        var factors = settings.GetMonthFactors();
        var full = (double)(resource.CapacityPerMonth ?? settings.StandardCapacity);
        var ceiling = settings.PlanningCeilingPercent / 100.0;
        var result = new int[12];
        var ovr = (overrides ?? resource.CapacityOverrides)
            .Where(o => o.ResourceId == resource.Id && o.Year == year)
            .ToDictionary(o => o.Month, o => o.Hours);
        var own = periods is null ? resource.EmploymentPeriods : periods.Where(p => p.ResourceId == resource.Id).ToList();

        for (var m = 1; m <= 12; m++)
        {
            if (!Employment.IsEmployedInMonth(resource, year, m))
            {
                result[m - 1] = 0;
                continue;
            }

            var factor = factors[m - 1];
            var workdays = settings.AutoWorkdays ? WorkdayFactor(year, m) : 1.0;
            var known = dayFactors is { Count: 12 } ? dayFactors[m - 1] : 1.0;
            if (absentShare is not null && absentShare.TryGetValue(m, out var share) && share > 0)
                known *= Math.Max(0, 1 - share);
            if (known < 1) factor = Math.Min(factor, Math.Max(0, known));
            result[m - 1] = ovr.TryGetValue(m, out var h)
                ? h
                : (int)Math.Round(full * Employment.MonthFactor(resource, own, year, m) * ceiling * workdays * factor,
                    MidpointRounding.AwayFromZero);
        }

        return result;
    }

    /// <summary>
    /// Arbetsdagar automatiskt (v1.47): månadens arbetsdagar (mån–fre utom helgdagar) delat med årets snitt per månad.
    /// Januari 2027 = 19 / (253 / 12) ≈ 0,90. Årets summa blir alltid 12, så årets timmar ändras inte, bara fördelningen.
    /// Klämdagar och förkortade dagar ingår inte här: de är dagfaktorn, som räknas mot samma arbetsdagar.
    /// Samma i frontend/src/utils/holidays.js (workdayFactor).
    /// </summary>
    public static double WorkdayFactor(int year, int month)
    {
        var total = 0;
        for (var m = 1; m <= 12; m++) total += Holidays.WorkdaysInMonth(year, m);
        return total == 0 ? 1 : Holidays.WorkdaysInMonth(year, month) * 12.0 / total;
    }

    /// <summary>
    /// Frånvarons planeringsbara timmar per månad (v1.46), för frånvaroraden på Planering: andelen av månadens
    /// arbetstid × (egen kapacitet ?? standard) × sysselsättning × planeringstak, utan månadsfaktorn. Det är hur mycket
    /// tid personen är borta, inte hur mycket kapaciteten minskar (månadsfaktorn kan redan räkna med ledigheten).
    /// </summary>
    public static int[] AbsenceHours(Resource resource, AppSettings settings, int year, IEnumerable<EmploymentPeriod>? periods,
        IReadOnlyDictionary<int, double>? share)
    {
        var result = new int[12];
        if (share is null || share.Count == 0) return result;
        var full = (double)(resource.CapacityPerMonth ?? settings.StandardCapacity);
        var ceiling = settings.PlanningCeilingPercent / 100.0;
        var own = periods is null ? resource.EmploymentPeriods : periods.Where(p => p.ResourceId == resource.Id).ToList();
        foreach (var (m, s) in share)
        {
            if (m < 1 || m > 12 || s <= 0 || !Employment.IsEmployedInMonth(resource, year, m)) continue;
            var workdays = settings.AutoWorkdays ? WorkdayFactor(year, m) : 1.0;
            result[m - 1] = (int)Math.Round(full * Employment.MonthFactor(resource, own, year, m) * ceiling * workdays * Math.Min(1, s),
                MidpointRounding.AwayFromZero);
        }
        return result;
    }

    public static int UtilizationPercent(int allocated, int capacity) =>
        capacity <= 0 ? (allocated > 0 ? 999 : 0) : (int)Math.Round(allocated * 100.0 / capacity);
}
