using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

public record AbsenceApprovalDto(string Role, string UserName, DateTime At);

/// <summary>Ett uppdrag som har timmar under frånvaron, med om personen har stämt av det.</summary>
public record AbsenceCheckDto(int AssignmentId, string Name, string? Responsible, int Hours, string Months, bool Done, string? Note);

/// <summary>Vilka som godkänner. Required = deras godkännande behövs (de är inte själva lediga i dag).</summary>
public record AbsenceApproversDto(string? Lead, bool LeadRequired, string? Manager, bool ManagerRequired, bool PlannerFallback,
    string? LeadMissing = null);

/// <summary>
/// Planerad frånvaro (v1.32). Details = den inloggade ser typen, benämningen och avstämningarna (personen själv,
/// godkännarna, planerare och admin). Alla andra ser bara att personen är ledig.
/// </summary>
public record PlannedAbsenceDto(
    int Id, int ResourceId, string ResourceName, string? ResourceSlug, int? TeamId,
    DateOnly StartDate, DateOnly EndDate, bool HalfDayStart, bool HalfDayEnd, double Workdays, string Period,
    AbsenceStatus Status, bool AutoApproved, bool Details, string? Kind, string? Label,
    string? DecidedBy, string? DecisionComment, DateTime CreatedAt,
    List<AbsenceApprovalDto>? Approvals = null, List<AbsenceCheckDto>? Checks = null, AbsenceApproversDto? Approvers = null,
    bool CanEdit = false, string? CanApproveAs = null, bool CanReplan = false, string? ManagerReason = null,
    string? CreatedBy = null);

/// <summary>
/// Frånvaron i en månad på Planering: godkända och väntande arbetsdagar, andelen och texten för verktygstipset.
/// Frånvaroraden (v1.46): Hours och PendingHours är frånvarons planeringsbara timmar (godkänd och väntande, se
/// CapacityCalculator.AbsenceHours). Deducted är hur mycket den godkända frånvaron faktiskt drar ner kapaciteten, vilket
/// kan vara mindre när månadsfaktorn redan räknar med ledighet eller en manuell kapacitet gäller. Kinds: frånvarotyperna,
/// bara för dem som får se detaljerna.
/// </summary>
public record PlannedMonthDto(int Month, double Days, double PendingDays, double Share, string? Text, double PendingShare = 0,
    int Hours = 0, int PendingHours = 0, int Deducted = 0, List<string>? Kinds = null);

public static class Absences
{
    public const string EntityType = "Frånvaro";

    /// <summary>Typerna. Ingen typ för sjukdom: sjukfrånvaro är hälsouppgifter och planeras inte här.</summary>
    public static readonly string[] Kinds =
        ["Semester", "Föräldraledig", "Annan frånvaro"];

    /// <summary>Längsta period som går att lägga in på en gång.</summary>
    public const int MaxDays = 366;

    private static readonly string[] MonthNames =
        ["januari", "februari", "mars", "april", "maj", "juni", "juli", "augusti", "september", "oktober", "november", "december"];

    /// <summary>"5–30 juli 2027", "30 juni – 2 juli 2027" eller "28 december 2026 – 8 januari 2027".</summary>
    public static string Period(DateOnly start, DateOnly end)
    {
        if (start == end) return $"{start.Day} {MonthNames[start.Month - 1]} {start.Year}";
        if (start.Year != end.Year)
            return $"{start.Day} {MonthNames[start.Month - 1]} {start.Year} – {end.Day} {MonthNames[end.Month - 1]} {end.Year}";
        if (start.Month != end.Month)
            return $"{start.Day} {MonthNames[start.Month - 1]} – {end.Day} {MonthNames[end.Month - 1]} {end.Year}";
        return $"{start.Day}–{end.Day} {MonthNames[start.Month - 1]} {start.Year}";
    }

    public static string Days(double d) => d == 1 ? "1 arbetsdag" : $"{d.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("sv-SE"))} arbetsdagar";

    /// <summary>
    /// Frånvarons arbetsdagar per månad. En halvdag på en arbetsdag räknas som 0,5. Klämdagar räknas inte (v1.35).
    /// weighted = en förkortad dag väger timmar / normal arbetsdag, för andelen av kapaciteten.
    /// </summary>
    public static Dictionary<(int Year, int Month), double> DaysByMonth(DateOnly start, DateOnly end, bool halfStart, bool halfEnd,
        WorkCalendar cal, bool weighted = false)
    {
        var result = new Dictionary<(int, int), double>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (!cal.IsWorkday(d)) continue;
            var v = (d == start && halfStart) || (d == end && halfEnd) ? 0.5 : 1.0;
            if (weighted) v *= cal.Weight(d);
            result[(d.Year, d.Month)] = result.GetValueOrDefault((d.Year, d.Month)) + v;
        }
        return result;
    }

    public static double Workdays(DateOnly start, DateOnly end, bool halfStart, bool halfEnd, WorkCalendar cal) =>
        DaysByMonth(start, end, halfStart, halfEnd, cal).Values.Sum();

    public static double Workdays(Absence a, WorkCalendar cal) => Workdays(a.StartDate, a.EndDate, a.HalfDayStart, a.HalfDayEnd, cal);

    /// <summary>
    /// Andelen av månadens arbetsdagar med godkänd frånvaro, per resurs, år och månad. Används av
    /// CapacityCalculator.ForYear.
    /// </summary>
    /// <param name="pending">Väntande frånvaro i stället för godkänd (v1.46), för att visa vad den skulle dra av.</param>
    public static async Task<Dictionary<(int ResourceId, int Year), Dictionary<int, double>>> SharesAsync(AppDbContext db,
        IReadOnlyCollection<int> years, IReadOnlyCollection<int>? resourceIds = null, CancellationToken ct = default,
        bool pending = false)
    {
        var status = pending ? AbsenceStatus.Vantar : AbsenceStatus.Godkand;
        var result = new Dictionary<(int, int), Dictionary<int, double>>();
        if (years.Count == 0) return result;
        var from = new DateOnly(years.Min(), 1, 1);
        var to = new DateOnly(years.Max(), 12, 31);
        var q = db.Absences.AsNoTracking().Where(a => a.Status == status && a.StartDate <= to && a.EndDate >= from);
        if (resourceIds is not null) q = q.Where(a => resourceIds.Contains(a.ResourceId));
        var cal = await WorkCalendar.LoadAsync(db, ct);
        // Viktat efter timmar (v1.35): en förkortad dag väger mindre både i frånvaron och i månadens totala tid.
        foreach (var a in await q.ToListAsync(ct))
        foreach (var ((y, m), days) in DaysByMonth(a.StartDate, a.EndDate, a.HalfDayStart, a.HalfDayEnd, cal, weighted: true))
        {
            if (!years.Contains(y)) continue;
            if (!result.TryGetValue((a.ResourceId, y), out var months)) result[(a.ResourceId, y)] = months = [];
            var total = cal.WeightedDaysInMonth(y, m);
            months[m] = Math.Min(1, months.GetValueOrDefault(m) + (total == 0 ? 0 : days / total));
        }
        return result;
    }

    /// <summary>
    /// Frånvaron per resurs och månad ett år, för Planering. Typen och väntande frånvaro bara för dem som får se
    /// detaljerna om personen (v1.46, <see cref="DetailResourceIdsAsync"/>, null = alla). Andra får bara godkänd
    /// frånvaro, som Ledig.
    /// </summary>
    public static async Task<Dictionary<int, List<PlannedMonthDto>>> PlannedForYearAsync(AppDbContext db, int year,
        HashSet<int>? detailsFor, CancellationToken ct = default)
    {
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        var list = await db.Absences.AsNoTracking()
            .Where(a => a.Status != AbsenceStatus.InteGodkand && a.StartDate <= to && a.EndDate >= from)
            .OrderBy(a => a.StartDate).ToListAsync(ct);
        var cal = await WorkCalendar.LoadAsync(db, ct);
        var result = new Dictionary<int, List<PlannedMonthDto>>();
        foreach (var group in list.GroupBy(a => a.ResourceId))
        {
            var details = SeesDetails(detailsFor, group.Key);
            var months = new SortedDictionary<int, (double Days, double Pending, List<string> Texts, List<string> Kinds)>();
            foreach (var a in group)
            {
                if (!details && a.Status != AbsenceStatus.Godkand) continue;
                foreach (var ((y, m), days) in DaysByMonth(a.StartDate, a.EndDate, a.HalfDayStart, a.HalfDayEnd, cal))
                {
                    if (y != year) continue;
                    var cur = months.GetValueOrDefault(m, (0, 0, new List<string>(), new List<string>()));
                    if (a.Status == AbsenceStatus.Godkand) cur.Days += days;
                    else cur.Pending += days;
                    var text = $"{(details ? a.Kind : "Ledig")} {Period(a.StartDate, a.EndDate)} · {(a.Status == AbsenceStatus.Godkand ? "godkänd" : "väntar på godkännande")}";
                    if (!cur.Texts.Contains(text)) cur.Texts.Add(text);
                    if (details && !cur.Kinds.Contains(a.Kind)) cur.Kinds.Add(a.Kind);
                    months[m] = cur;
                }
            }
            if (months.Count == 0) continue;
            result[group.Key] = months.Select(kv =>
            {
                var total = cal.WorkdaysInMonth(year, kv.Key);
                return new PlannedMonthDto(kv.Key, kv.Value.Days, kv.Value.Pending,
                    total == 0 ? 0 : Math.Min(1, kv.Value.Days / total), string.Join("\n", kv.Value.Texts),
                    total == 0 ? 0 : Math.Min(1, kv.Value.Pending / total), Kinds: details ? kv.Value.Kinds : null);
            }).ToList();
        }
        return result;
    }

    // ---------------- Vem ser och vem godkänner ----------------

    /// <summary>Den inloggade: kontot, personen kontot hör till och om kontot är planerare eller admin.</summary>
    /// <summary>Reports (v1.44): personerna där den inloggade är chef, om kontot har tilläggsrollen Funktionschef.</summary>
    /// <summary>Ändringsloggens typ för chefens godkännanderegler (v1.44), syns bara för chefen och admin.</summary>
    public const string RuleEntityType = "Godkännanderegel";

    public record Viewer(int? UserId, int? ResourceId, bool Planner, string Name, bool Manager = false, IReadOnlySet<int>? Reports = null);

    public static async Task<Viewer> ViewerAsync(AppDbContext db, ClaimsPrincipal user)
    {
        var uid = user.UserId();
        var rid = uid is { } id ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.ResourceId).FirstOrDefaultAsync() : null;
        var manager = uid is not null && user.IsInRole(Roles.Funktionschef);
        var reports = manager
            ? (await db.Resources.AsNoTracking().Where(r => r.ManagerUserId == uid && r.IsActive).Select(r => r.Id).ToListAsync()).ToHashSet()
            : null;
        if (reports is not null && rid is { } own) reports.Remove(own);
        return new Viewer(uid, rid, PageEndpoints.IsPlanner(user), user.DisplayName(), manager, reports);
    }

    /// <summary>
    /// Teamledarens konto per team (v1.37.2): kontot som valts på teamsidan, annars kontot som hör till personen
    /// med teamledarens namn (eller ett konto med samma visningsnamn). Bara en träff räknas, annars inget konto.
    /// </summary>
    public static async Task<Dictionary<int, int?>> LeadUsersAsync(AppDbContext db, int? teamId = null, CancellationToken ct = default)
    {
        var tq = db.Teams.AsNoTracking();
        if (teamId is { } only) tq = tq.Where(t => t.Id == only);
        var teams = await tq.Select(t => new { t.Id, t.Lead, t.LeadUserId }).ToListAsync(ct);
        if (teams.All(t => t.LeadUserId is not null || string.IsNullOrWhiteSpace(t.Lead)))
            return teams.ToDictionary(t => t.Id, t => t.LeadUserId);
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive && u.MergedIntoUserId == null)
            .Select(u => new LeadCandidate(u.Id, u.DisplayName, u.Resource != null ? u.Resource.Name : null)).ToListAsync(ct);
        return teams.ToDictionary(t => t.Id, t => t.LeadUserId ?? MatchLead(t.Lead, users));
    }

    /// <summary>
    /// Personerna vars frånvarodetaljer den inloggade får se: frånvarotypen och orsaken till avvikande kapacitet
    /// (v1.39.5). Det är personen själv, teamledaren och chefen. Null betyder alla (planerare och admin), en tom
    /// mängd ingen (t.ex. utan inloggning). Samma regel som <see cref="SeesDetails"/>.
    /// </summary>
    public static async Task<HashSet<int>?> DetailResourceIdsAsync(AppDbContext db, ClaimsPrincipal user,
        CancellationToken ct = default)
    {
        if (PageEndpoints.IsPlanner(user)) return null;
        if (user.UserId() is not { } uid) return [];
        var own = await db.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.ResourceId).FirstOrDefaultAsync(ct);
        var leads = await LeadUsersAsync(db, null, ct);
        return (await db.Resources.AsNoTracking().Select(r => new { r.Id, r.TeamId, r.ManagerUserId }).ToListAsync(ct))
            .Where(r => r.Id == own || r.ManagerUserId == uid || (r.TeamId is { } tid && leads.GetValueOrDefault(tid) == uid))
            .Select(r => r.Id).ToHashSet();
    }

    /// <summary>Får den inloggade se detaljerna för personen? Se <see cref="DetailResourceIdsAsync"/>.</summary>
    public static bool SeesDetails(HashSet<int>? detailsFor, int resourceId) => detailsFor is null || detailsFor.Contains(resourceId);

    public static async Task<int?> LeadUserAsync(AppDbContext db, int? teamId, CancellationToken ct = default) =>
        teamId is { } tid ? (await LeadUsersAsync(db, tid, ct)).GetValueOrDefault(tid) : null;

    public record LeadCandidate(int Id, string DisplayName, string? ResourceName);

    /// <summary>Kontot vars person (eller visningsnamn) heter som teamledaren. Null om ingen eller flera träffar.</summary>
    public static int? MatchLead(string? lead, IReadOnlyList<LeadCandidate> users)
    {
        if (string.IsNullOrWhiteSpace(lead)) return null;
        var name = lead.Trim();
        bool Same(string? x) => x is not null && string.Equals(x.Trim(), name, StringComparison.OrdinalIgnoreCase);
        var byResource = users.Where(u => Same(u.ResourceName)).Select(u => u.Id).Distinct().ToList();
        if (byResource.Count > 0) return byResource.Count == 1 ? byResource[0] : null;
        var byName = users.Where(u => Same(u.DisplayName)).Select(u => u.Id).Distinct().ToList();
        return byName.Count == 1 ? byName[0] : null;
    }

    /// <summary>
    /// Godkännarna för en person: teamledarens konto och chefen. LeadMissing = teamet har en teamledare
    /// men inget konto hittades, så bara chefen godkänner.
    /// </summary>
    public record ApproverSet(int? LeadUserId, string? LeadName, bool LeadRequired, int? ManagerUserId, string? ManagerName,
        bool ManagerRequired, string? LeadMissing = null)
    {
        /// <summary>Ingen godkännare behövs: då godkänner planerare eller admin.</summary>
        public bool PlannerFallback => !LeadRequired && !ManagerRequired;

        public AbsenceApproversDto ToDto() => new(LeadName, LeadRequired, ManagerName, ManagerRequired, PlannerFallback, LeadMissing);
    }

    /// <summary>Teamledaren godkänner först (v1.37.2). Chefen väntar tills teamledaren har godkänt.</summary>
    public static bool WaitsForLead(Absence a, ApproverSet ap) =>
        ap.LeadRequired && ap.ManagerRequired && !a.Approvals.Any(x => x.Role == "Teamledare");

    /// <summary>
    /// Teamledaren och chefen godkänner, men aldrig sin egen frånvaro. Är en av dem själv ledig i dag räcker den
    /// andras godkännande (ersättare). Saknas båda, eller är båda lediga, godkänner planerare eller admin.
    /// </summary>
    public static Task<ApproverSet> ApproversAsync(AppDbContext db, Resource r, Absence a, CancellationToken ct = default) =>
        ApproversAsync(db, r, ct, a.NeedsLead ?? true, a.NeedsManager ?? true);

    /// <summary>
    /// needsLead och needsManager (v1.44) säger vilka steg frånvaron behöver. Saknas den som behövs, eller är hen ledig
    /// i dag, tar den andra över steget. Finns ingen av dem godkänner planerare eller admin.
    /// </summary>
    public static async Task<ApproverSet> ApproversAsync(AppDbContext db, Resource r, CancellationToken ct = default,
        bool needsLead = true, bool needsManager = true)
    {
        var lead = await LeadUserAsync(db, r.TeamId, ct);
        var leadName = r.TeamId is { } tid ? await db.Teams.AsNoTracking().Where(t => t.Id == tid).Select(t => t.Lead).FirstOrDefaultAsync(ct) : null;
        var ids = new[] { lead, r.ManagerUserId }.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.IsActive).ToDictionaryAsync(u => u.Id, ct);
        User? Valid(int? id) => id is { } i && users.TryGetValue(i, out var u) && u.ResourceId != r.Id ? u : null;
        var leadUser = Valid(lead);
        var managerUser = Valid(r.ManagerUserId);
        if (leadUser is not null && managerUser is not null && leadUser.Id == managerUser.Id) leadUser = null;

        var today = DateOnly.FromDateTime(DateTime.Now);
        async Task<bool> AwayToday(User? u) => u?.ResourceId is { } rid && await db.Absences.AsNoTracking()
            .AnyAsync(a => a.ResourceId == rid && a.Status == AbsenceStatus.Godkand && a.StartDate <= today && a.EndDate >= today, ct);
        var leadAway = await AwayToday(leadUser);
        var managerAway = await AwayToday(managerUser);
        var leadHere = leadUser is not null && !leadAway;
        var managerHere = managerUser is not null && !managerAway;
        var leadRequired = needsLead && leadHere;
        var managerRequired = needsManager && managerHere;
        // Ersättare: saknas den som behövs, eller är hen ledig i dag, tar den andra över steget.
        if (needsLead && !leadHere && managerHere) managerRequired = true;
        if (needsManager && !managerHere && leadHere) leadRequired = true;

        // Varning när teamledaren finns som namn men saknar konto (och inte är personen själv).
        var missing = lead is null && !string.IsNullOrWhiteSpace(leadName)
                      && !string.Equals(leadName.Trim(), r.Name.Trim(), StringComparison.OrdinalIgnoreCase) ? leadName.Trim() : null;
        return new ApproverSet(leadUser?.Id, leadUser?.DisplayName, leadRequired, managerUser?.Id, managerUser?.DisplayName, managerRequired,
            missing);
    }

    // ---------------- Chefens regler (v1.44) ----------------

    /// <summary>Vilka steg frånvaron behöver: teamledaren enligt grundregeln, chefen enligt chefens regel för typen.</summary>
    public record StepNeeds(bool Lead, bool Manager)
    {
        public bool Any => Lead || Manager;
    }

    /// <summary>Behöver chefen godkänna, enligt chefens regel? Utan regel gäller grundregeln.</summary>
    public static bool ManagerNeeds(AbsenceApprovalRule? rule, double workdays, double hoursPerDay, int approvalDays) =>
        rule?.Mode switch
        {
            AbsenceRuleMode.Automatiskt => false,
            AbsenceRuleMode.Grans when rule.Unit == AbsenceRuleUnit.Timmar => workdays * hoursPerDay > rule.Amount,
            AbsenceRuleMode.Grans => workdays > rule.Amount,
            _ => workdays > approvalDays,
        };

    /// <summary>Regeln i ord, t.ex. "automatiskt upp till 5 dagar".</summary>
    public static string RuleText(AbsenceApprovalRule? rule, int approvalDays) => rule?.Mode switch
    {
        AbsenceRuleMode.Automatiskt => "bara notis",
        AbsenceRuleMode.Grans when rule.Amount <= 0 => "alltid ditt godkännande",
        AbsenceRuleMode.Grans => $"automatiskt upp till {Num(rule.Amount)} {(rule.Unit == AbsenceRuleUnit.Timmar ? "timmar" : rule.Amount == 1 ? "dag" : "dagar")}",
        _ => $"som grundregeln ({approvalDays} arbetsdagar)",
    };

    private static string Num(double d) => d.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("sv-SE"));

    /// <summary>Personens arbetsdag i timmar första dagen: 8 h på heltid, 6,4 h på 80 %.</summary>
    public static async Task<double> HoursPerDayAsync(AppDbContext db, Resource r, DateOnly day, CancellationToken ct = default)
    {
        var periods = await db.EmploymentPeriods.AsNoTracking().Where(p => p.ResourceId == r.Id).ToListAsync(ct);
        return 8.0 * Employment.PercentOn(r.EmploymentPercent, periods, day) / 100.0;
    }

    public static async Task<AbsenceApprovalRule?> RuleAsync(AppDbContext db, Resource r, string kind, CancellationToken ct = default) =>
        r.ManagerUserId is { } m
            ? await db.AbsenceApprovalRules.AsNoTracking().FirstOrDefaultAsync(x => x.ManagerUserId == m && x.Kind == kind, ct)
            : null;

    public static async Task<StepNeeds> NeedsAsync(AppDbContext db, Resource r, string kind, double workdays, DateOnly start,
        int approvalDays, CancellationToken ct = default)
    {
        var rule = await RuleAsync(db, r, kind, ct);
        var hours = rule is { Mode: AbsenceRuleMode.Grans, Unit: AbsenceRuleUnit.Timmar } ? await HoursPerDayAsync(db, r, start, ct) : 8;
        return new StepNeeds(workdays > approvalDays, ManagerNeeds(rule, workdays, hours, approvalDays));
    }

    /// <summary>Kontot som hör till personen, för notiser till hen.</summary>
    public static Task<int?> PersonUserAsync(AppDbContext db, int resourceId, CancellationToken ct = default) =>
        db.Users.AsNoTracking().Where(u => u.ResourceId == resourceId && u.IsActive).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);

    /// <summary>Den inloggade är personens chef (tilläggsrollen Funktionschef och satt som chef på personsidan).</summary>
    public static bool IsManagerOf(Viewer v, Resource r) =>
        v.Manager && v.UserId is { } uid && r.ManagerUserId == uid && v.ResourceId != r.Id;

    /// <summary>Rollen som den inloggade godkänner i, eller null.</summary>
    public static string? ApproveRole(Viewer v, ApproverSet ap, Absence a)
    {
        if (v.UserId is null || v.ResourceId == a.ResourceId) return null;
        // Bara steg som behövs (v1.44): säger chefens regel bara notis får chefen inte upp den att godkänna.
        if (v.UserId == ap.LeadUserId && ap.LeadRequired) return "Teamledare";
        if (v.UserId == ap.ManagerUserId && ap.ManagerRequired) return "Chef";
        return ap.PlannerFallback && v.Planner ? "Planerare" : null;
    }

    /// <summary>Alla som behövs har godkänt.</summary>
    public static bool FullyApproved(Absence a, ApproverSet ap)
    {
        var roles = a.Approvals.Select(x => x.Role).ToHashSet();
        if (ap.PlannerFallback) return roles.Count > 0;
        return (!ap.LeadRequired || roles.Contains("Teamledare")) && (!ap.ManagerRequired || roles.Contains("Chef"));
    }

    /// <summary>Ser typen, benämningen och avstämningarna.</summary>
    public static bool SeesDetails(Viewer v, Resource r, int? teamLeadUserId) =>
        v.Planner || (v.ResourceId is { } rid && rid == r.Id) ||
        (v.UserId is { } uid && (uid == teamLeadUserId || uid == r.ManagerUserId));

    /// <summary>Personen själv, planerare och admin, och chefen för sina medarbetare (v1.44).</summary>
    public static bool CanEdit(Viewer v, int resourceId) =>
        v.Planner || (v.ResourceId is { } rid && rid == resourceId) || (v.Reports?.Contains(resourceId) ?? false);

    /// <summary>Planera om: planerare, admin och teamledaren för personens team.</summary>
    public static bool CanReplan(Viewer v, int? teamLeadUserId) =>
        v.Planner || (v.UserId is { } uid && uid == teamLeadUserId);

    // ---------------- Uppdrag under frånvaron ----------------

    /// <summary>Personens uppdrag med timmar de månader frånvaron berör, med avstämningarna.</summary>
    public static async Task<List<AbsenceCheckDto>> AffectedAsync(AppDbContext db, int resourceId, DateOnly start, DateOnly end,
        IReadOnlyCollection<AbsenceCheck>? checks = null, CancellationToken ct = default)
    {
        var months = DaysByMonth(start, end, false, false, WorkCalendar.Plain).Keys.ToHashSet();
        if (months.Count == 0) return [];
        var years = months.Select(m => m.Year).Distinct().ToList();
        var rows = await db.AllocationMonths.AsNoTracking()
            .Where(m => m.Allocation!.ResourceId == resourceId && years.Contains(m.Year) && m.Hours > 0)
            .Select(m => new { m.Allocation!.AssignmentId, m.Year, m.Month, m.Hours, m.Allocation.Assignment!.Name, m.Allocation.Assignment.Responsible })
            .ToListAsync(ct);
        return rows.Where(r => months.Contains((r.Year, r.Month)))
            .GroupBy(r => r.AssignmentId)
            .Select(g =>
            {
                var c = checks?.FirstOrDefault(x => x.AssignmentId == g.Key);
                var monthText = string.Join(", ", g.OrderBy(x => x.Year).ThenBy(x => x.Month)
                    .Select(x => $"{ChangeLog.MonthNames[x.Month - 1]} {x.Hours} h"));
                return new AbsenceCheckDto(g.Key, g.First().Name, g.First().Responsible, g.Sum(x => x.Hours), monthText,
                    c?.Done ?? false, c?.Note);
            })
            .OrderByDescending(x => x.Hours).ThenBy(x => x.Name, ApplicationViews.Swedish).ToList();
    }

    // ---------------- DTO ----------------

    public static async Task<PlannedAbsenceDto> ToDtoAsync(AppDbContext db, Absence a, Viewer v, bool full,
        CancellationToken ct = default)
    {
        var r = a.Resource ?? await db.Resources.AsNoTracking().FirstAsync(x => x.Id == a.ResourceId, ct);
        var lead = await LeadUserAsync(db, r.TeamId, ct);
        var details = SeesDetails(v, r, lead);
        var workdays = Workdays(a, await WorkCalendar.LoadAsync(db, ct));
        if (!details || !full)
            return Basic(a, r, workdays, details);

        var ap = await ApproversAsync(db, r, a, ct);
        var checks = await AffectedAsync(db, r.Id, a.StartDate, a.EndDate, a.Checks, ct);
        var role = a.Status == AbsenceStatus.Vantar ? ApproveRole(v, ap, a) : null;
        if (role == "Chef" && WaitsForLead(a, ap)) role = null;
        // Varför chefen behöver godkänna (v1.44), med chefens regel för typen.
        string? reason = null;
        if (role == "Chef")
        {
            var days = await db.Settings.AsNoTracking().Select(s => (int?)s.AbsenceApprovalDays).FirstOrDefaultAsync(ct) ?? 3;
            var rule = await RuleAsync(db, r, a.Kind, ct);
            reason = $"Kräver ditt godkännande: din regel för {a.Kind.ToLowerInvariant()} är {RuleText(rule, days)}.";
        }
        return Basic(a, r, workdays, true) with
        {
            ManagerReason = reason,
            CreatedBy = a.CreatedBy,
            Approvals = a.Approvals.OrderBy(x => x.At).Select(x => new AbsenceApprovalDto(x.Role, x.UserName, x.At)).ToList(),
            Checks = checks,
            Approvers = ap.ToDto(),
            CanEdit = CanEdit(v, r.Id),
            CanApproveAs = role,
            CanReplan = CanReplan(v, lead),
        };
    }

    public static PlannedAbsenceDto Basic(Absence a, Resource r, double workdays, bool details) => new(
        a.Id, r.Id, r.Name, r.Slug, r.TeamId, a.StartDate, a.EndDate, a.HalfDayStart, a.HalfDayEnd, workdays,
        Period(a.StartDate, a.EndDate), a.Status, a.AutoApproved, details,
        details ? a.Kind : null, details ? a.Label : null,
        details ? a.DecidedBy : null, details ? a.DecisionComment : null, a.CreatedAt);

    /// <summary>Notis till ett konto (sparas vid nästa SaveChanges). Inget om kontot saknas.</summary>
    public static void Notify(AppDbContext db, int? userId, Absence a, string text, int? exceptUserId = null)
    {
        if (userId is not { } uid || uid == exceptUserId) return;
        db.AbsenceNotices.Add(new AbsenceNotice { UserId = uid, AbsenceId = a.Id == 0 ? null : a.Id, Text = text.Length > 400 ? text[..400] : text });
    }
}
