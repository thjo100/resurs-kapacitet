using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

public record SettingsDto(
    string OrganizationName,
    int StandardCapacity,
    int PlanningCeilingPercent,
    double[] MonthFactors,
    int ThresholdLow,
    int ThresholdHigh,
    int ThresholdCritical,
    bool RequireLoginToView,
    int ChangeLogRetentionMonths,
    bool AutoWorkdays = false)
{
    public static SettingsDto From(AppSettings s) => new(s.OrganizationName, s.StandardCapacity,
        s.PlanningCeilingPercent, s.GetMonthFactors(), s.ThresholdLow, s.ThresholdHigh, s.ThresholdCritical,
        s.RequireLoginToView, s.ChangeLogRetentionMonths, s.AutoWorkdays);
}

/// <summary>LeadUserId (v1.32): teamledarens konto, som godkänner frånvaro.</summary>
public record TeamDto(int Id, string Name, string? Lead, string? Description, string Color, int SortOrder, bool IsActive,
    string? Slug = null, int? LeadUserId = null)
{
    public static TeamDto From(Team t) => new(t.Id, t.Name, t.Lead, t.Description, t.Color, t.SortOrder, t.IsActive, t.Slug,
        t.LeadUserId);
}

public record AbsenceDto(int Month, int Hours, string? Reason);

/// <summary>
/// EmploymentPercent är den ordinarie graden. EmploymentPeriods (v1.15) är perioderna med annan grad, i tidsordning;
/// anteckningen finns bara med för planerare och admin.
/// </summary>
public record ResourceDto(
    int Id, string Name, int? TeamId, string? Role, ResourceType Type, int? CapacityPerMonth,
    int EmploymentPercent, DateOnly? StartDate, DateOnly? EndDate, bool IsActive, string? Notes, int SortOrder,
    int[] Capacity, List<AbsenceDto> Absences, string? Slug = null, List<EmploymentPeriodDto>? EmploymentPeriods = null,
    List<PlannedMonthDto>? PlannedAbsences = null)
{
    /// <param name="planned">Planerad frånvaro per månad (v1.32), bara för inloggade.</param>
    /// <param name="includeNotes">Kommentaren och anteckningarna på sysselsättningsperioderna. Kommentaren syns bara i
    /// Admin och lämnas bara ut till planerare och admin (v1.39.5).</param>
    public static ResourceDto From(Resource r, int[] capacity, List<AbsenceDto> absences,
        IEnumerable<EmploymentPeriod>? periods = null, bool includeNotes = false, List<PlannedMonthDto>? planned = null) => new(r.Id, r.Name,
        r.TeamId, r.Role, r.Type, r.CapacityPerMonth, r.EmploymentPercent, r.StartDate, r.EndDate, r.IsActive,
        includeNotes ? r.Notes : null, r.SortOrder, capacity, absences, r.Slug,
        Employment.Ordered(periods ?? r.EmploymentPeriods).Select(p => EmploymentPeriodDto.From(p, includeNotes)).ToList(),
        planned ?? []);
}

/// <summary>
/// TimeCode (v1.12): grund-tidkoden för objektets uppdrag som inte har en egen tidkod. ResponsibleTeamId eller
/// ResponsibleResourceId (v1.36): ansvarigt team eller ansvarig resurs, aldrig båda.
/// </summary>
public record ObjectDto(int Id, string Name, ObjectType Type, string? Owner, int? BudgetHoursPerYear,
    string? Description, string Color, bool IsActive, BaseCodeDto? TimeCode = null, int? ResponsibleTeamId = null,
    int? ResponsibleResourceId = null)
{
    public static ObjectDto From(WorkObject o) => new(o.Id, o.Name, o.Type, o.Owner, o.BudgetHoursPerYear,
        o.Description, o.Color, o.IsActive, BaseCodeDto.From(o), o.ResponsibleTeamId, o.ResponsibleResourceId);
}

public record AssignmentDto(
    int Id, string Name, int? ObjectId, int EstimatedHours, int Priority, AssignmentStatus Status,
    DateOnly? StartDate, DateOnly? EndDate, string? Requester, string? Responsible, string? Description,
    DateTime CreatedAt, int AllocatedTotal, int AllocatedYear, List<TimeCodeDto>? TimeCodes = null,
    List<int>? ApplicationIds = null, int? UpgradeOptionId = null, string? UpgradeFrom = null,
    List<AssignmentSkillDto>? Skills = null)
{
    public int Remaining => EstimatedHours - AllocatedTotal;
}

public record AllocationDto(int Id, int ResourceId, int AssignmentId, string? Note, int[] Hours, int OtherYearsHours);

public record PlanningDto(
    int Year,
    SettingsDto Settings,
    List<TeamDto> Teams,
    List<ResourceDto> Resources,
    List<ObjectDto> Objects,
    List<AssignmentDto> Assignments,
    List<AllocationDto> Allocations,
    long LastChangeId,
    List<ApplicationRefDto>? Applications = null,
    List<ContactDto>? Contacts = null,
    List<WorkdayMonthDto>? WorkdayMonths = null);

public class PlanningService(AppDbContext db, SettingsStore settingsStore)
{
    /// <param name="includeNotes">Ta med anteckningarna på sysselsättningsperioderna (bara för planerare och admin).</param>
    /// <param name="includeAbsences">Ta med planerad frånvaro per månad (v1.32, bara för inloggade).</param>
    /// <param name="detailsFor">Personerna där orsaken till avvikande kapacitet tas med (v1.39.5), se
    /// Absences.DetailResourceIdsAsync. Null tillsammans med includeNotes betyder alla.</param>
    public async Task<PlanningDto> BuildAsync(int year, CancellationToken ct = default, bool includeNotes = false,
        bool includeAbsences = false, HashSet<int>? detailsFor = null)
    {
        var settings = await settingsStore.GetAsync(ct);

        var teams = await db.Teams.AsNoTracking().OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(ct);
        var leads = await Absences.LeadUsersAsync(db, null, ct);
        var resources = await db.Resources.AsNoTracking().OrderBy(r => r.SortOrder).ThenBy(r => r.Name)
            .ToListAsync(ct);
        var overrides = await db.CapacityOverrides.AsNoTracking().Where(o => o.Year == year).ToListAsync(ct);
        var periods = await db.EmploymentPeriods.AsNoTracking().ToListAsync(ct);
        var periodsBy = periods.ToLookup(p => p.ResourceId);
        var shares = await Absences.SharesAsync(db, [year], null, ct);
        var cal = await WorkCalendar.LoadAsync(db, ct);
        var dayFactors = cal.DayFactors(year);
        var planned = includeAbsences ? await Absences.PlannedForYearAsync(db, year, includeNotes ? null : detailsFor ?? [], ct) : [];
        var pendingShares = includeAbsences ? await Absences.SharesAsync(db, [year], null, ct, pending: true) : [];
        var objects = await db.Objects.AsNoTracking().OrderBy(o => o.Name).ToListAsync(ct);
        var assignments = await db.Assignments.AsNoTracking().OrderBy(a => a.Priority).ThenBy(a => a.Name)
            .ToListAsync(ct);
        var allocations = await db.Allocations.AsNoTracking().ToListAsync(ct);
        var months = await db.AllocationMonths.AsNoTracking()
            .Select(m => new { m.AllocationId, m.Year, m.Month, m.Hours })
            .ToListAsync(ct);

        var allocationAssignment = allocations.ToDictionary(a => a.Id, a => a.AssignmentId);
        var totalByAssignment = months
            .GroupBy(m => allocationAssignment.GetValueOrDefault(m.AllocationId))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Hours));
        var yearByAssignment = months.Where(m => m.Year == year)
            .GroupBy(m => allocationAssignment.GetValueOrDefault(m.AllocationId))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Hours));

        var assignmentById = assignments.ToDictionary(a => a.Id);
        var monthsByAllocation = months.GroupBy(m => m.AllocationId).ToDictionary(g => g.Key, g => g.ToList());

        var allocationDtos = new List<AllocationDto>();
        foreach (var a in allocations)
        {
            var hours = new int[12];
            var other = 0;
            if (monthsByAllocation.TryGetValue(a.Id, out var list))
            {
                foreach (var m in list)
                {
                    if (m.Year == year) hours[m.Month - 1] = m.Hours;
                    else other += m.Hours;
                }
            }

            var hasYearHours = hours.Any(h => h != 0);
            if (!hasYearHours && assignmentById.TryGetValue(a.AssignmentId, out var asg) && !IsRelevantForYear(asg, year, other))
                continue;

            allocationDtos.Add(new AllocationDto(a.Id, a.ResourceId, a.AssignmentId, a.Note, hours, other));
        }

        var codes = await TimeCodes.ByAssignmentAsync(db, ct);
        var appIds = await ApplicationViews.AppIdsByAssignmentAsync(db, ct);
        var upgrades = await Lifecycles.UpgradeNamesAsync(db, ct);
        var needs = await SkillNeeds.ByAssignmentAsync(db, ct);
        var apps = (await db.Applications.AsNoTracking().ToListAsync(ct))
            .OrderBy(a => a.Name, ApplicationViews.Swedish)
            .Select(a => new ApplicationRefDto(a.Id, a.Name, a.Slug ?? "", a.TeamId, a.ObjectId, a.IsActive)).ToList();

        var lastChangeId = await db.ChangeLog.AsNoTracking().OrderByDescending(c => c.Id).Select(c => c.Id)
            .FirstOrDefaultAsync(ct);

        return new PlanningDto(
            year,
            SettingsDto.From(settings),
            teams.Select(t => TeamDto.From(t) with { LeadUserId = leads.GetValueOrDefault(t.Id) }).ToList(),
            resources.Select(r =>
            {
                var capacity = CapacityCalculator.ForYear(r, settings, year, overrides, periodsBy[r.Id],
                    shares.GetValueOrDefault((r.Id, year)), dayFactors);
                return ResourceDto.From(r, capacity,
                overrides.Where(o => o.ResourceId == r.Id)
                    .OrderBy(o => o.Month)
                    .Select(o => new AbsenceDto(o.Month, o.Hours,
                        includeNotes || detailsFor?.Contains(r.Id) == true ? o.Reason : null)).ToList(),
                periodsBy[r.Id], includeNotes,
                WithHours(planned.GetValueOrDefault(r.Id), r, settings, year, overrides, periodsBy[r.Id], capacity,
                    shares.GetValueOrDefault((r.Id, year)), pendingShares.GetValueOrDefault((r.Id, year)), dayFactors));
            }).ToList(),
            objects.Select(ObjectDto.From).ToList(),
            assignments.Select(a => ToDto(a, totalByAssignment.GetValueOrDefault(a.Id),
                yearByAssignment.GetValueOrDefault(a.Id), codes.GetValueOrDefault(a.Id) ?? [], appIds.GetValueOrDefault(a.Id) ?? [],
                a.UpgradeOptionId is { } u ? upgrades.GetValueOrDefault(u) : null, needs.GetValueOrDefault(a.Id))).ToList(),
            allocationDtos,
            lastChangeId,
            apps,
            await ContactEndpoints.ListAsync(db, ct),
            cal.Months(year, settings.GetMonthFactors()));
    }

    /// <summary>
    /// Frånvaroraden på Planering (v1.46): frånvarons timmar per månad (godkänd och väntande) och hur mycket den godkända
    /// faktiskt drar ner kapaciteten (skillnaden mellan kapaciteten utan och med frånvaron, samma beräkning som
    /// kapaciteten). Väntande timmar räknas bara när de finns med i listan, alltså för dem som får se dem.
    /// </summary>
    private static List<PlannedMonthDto>? WithHours(List<PlannedMonthDto>? planned, Resource r, AppSettings settings, int year,
        List<CapacityOverride> overrides, IEnumerable<EmploymentPeriod> periods, int[] capacity,
        Dictionary<int, double>? approved, Dictionary<int, double>? pending, IReadOnlyList<double> dayFactors)
    {
        if (planned is null || planned.Count == 0) return planned;
        var without = CapacityCalculator.ForYear(r, settings, year, overrides, periods, null, dayFactors);
        var hours = CapacityCalculator.AbsenceHours(r, settings, year, periods, approved);
        var pendingHours = CapacityCalculator.AbsenceHours(r, settings, year, periods, pending);
        return planned.Select(p => p with
        {
            Hours = p.Days > 0 ? hours[p.Month - 1] : 0,
            PendingHours = p.PendingDays > 0 ? pendingHours[p.Month - 1] : 0,
            Deducted = p.Days > 0 ? Math.Max(0, without[p.Month - 1] - capacity[p.Month - 1]) : 0,
        }).ToList();
    }

    /// <summary>En rad utan timmar visas för ett år om uppdraget är aktivt och dess period omfattar året.</summary>
    private static bool IsRelevantForYear(Assignment a, int year, int otherYearsHours)
    {
        if (a.Status == AssignmentStatus.Klar) return false;
        if (a.StartDate is { } s && s.Year > year) return false;
        if (a.EndDate is { } e && e.Year < year) return false;
        // Rader som bara har timmar andra år och saknar period visas inte.
        if (otherYearsHours > 0 && a.StartDate is null && a.EndDate is null) return false;
        return true;
    }

    public static AssignmentDto ToDto(Assignment a, int allocatedTotal, int allocatedYear,
        List<TimeCodeDto>? timeCodes = null, List<int>? applicationIds = null, string? upgradeFrom = null,
        List<AssignmentSkillDto>? skills = null) => new(a.Id, a.Name,
        a.ObjectId, a.EstimatedHours, a.Priority, a.Status, a.StartDate, a.EndDate, a.Requester, a.Responsible,
        a.Description, a.CreatedAt, allocatedTotal, allocatedYear, timeCodes ?? [], applicationIds ?? [],
        a.UpgradeOptionId, upgradeFrom, skills ?? []);
}
