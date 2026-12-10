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
    public static int[] ForYear(Resource resource, AppSettings settings, int year,
        IEnumerable<CapacityOverride>? overrides = null, IEnumerable<EmploymentPeriod>? periods = null)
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

            result[m - 1] = ovr.TryGetValue(m, out var h)
                ? h
                : (int)Math.Round(full * Employment.MonthFactor(resource, own, year, m) * ceiling * factors[m - 1],
                    MidpointRounding.AwayFromZero);
        }

        return result;
    }

    public static int UtilizationPercent(int allocated, int capacity) =>
        capacity <= 0 ? (allocated > 0 ? 999 : 0) : (int)Math.Round(allocated * 100.0 / capacity);
}
