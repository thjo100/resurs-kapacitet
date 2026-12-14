using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

// ---------------- Uppföljning och översikt (v1.21) ----------------

/// <summary>En förflyttning att följa upp: uppföljningen har passerat eller infaller inom fönstret.</summary>
public record FollowUpItemDto(int RowId, int PlanId, int ResourceId, string Name, string Slug, string? TeamName, string Title,
    int? Current, int? Target, DateOnly FollowUpOn, CompetencyMoveStatus? MoveStatus, bool Overdue, string? HowText,
    DateOnly? LastFollowUp);

public record LevelPersonDto(int ResourceId, string Name, string Slug, int? Current, int? Target);

/// <summary>Flera vill samma: ett område där minst tröskeln vill höja sig, med de som vill hålla kurs och kommande kurser.</summary>
public record CourseCandidateDto(int NodeId, string Title, string Path, int TreeId, CompetencyPriority? Priority,
    List<LevelPersonDto> People, List<PersonRefDto> Teachers, int UpcomingCourses);

/// <summary>Personer som vill mot en annan roll (rader mot ett annat träd i planen).</summary>
public record OtherRoleDto(int TreeId, string Title, List<PersonRefDto> People);

/// <summary>
/// Sårbarhet: ett område med prioritet Hög eller Medel där högst en person har nivå 4 eller mer, nu (Now) eller efter de
/// planerade förflyttningarna (After). Leaving är de som har 4 eller mer nu men vill trappa ned under 4.
/// </summary>
public record VulnerabilityDto(int NodeId, string Title, string Path, CompetencyPriority Priority, int Answers,
    List<LevelPersonDto> Now, List<LevelPersonDto> After, List<LevelPersonDto> Leaving);

public record HindranceItemDto(int ResourceId, string Name, string Slug, string Title, string? Text);

public record HindranceDto(CompetencyHindrance Kind, string Label, int Count, List<HindranceItemDto> Items);

public record TeamStatusDto(int? TeamId, string Name, int Total, int NotStarted, int Draft, int Submitted, int Reviewed);

public record OverviewStatusDto(int Total, int NotStarted, int Draft, int Submitted, int Reviewed, int DaysLeft,
    List<TeamStatusDto> Teams);

public record CompetencyOverviewDto(PlanPeriodDto? Period, List<PlanPeriodDto> Periods, OverviewStatusDto? Status,
    List<FollowUpItemDto> FollowUps, int Overdue, List<CourseCandidateDto> Candidates, List<OtherRoleDto> OtherRoles,
    List<VulnerabilityDto> Vulnerabilities, List<HindranceDto> Hindrances, int Threshold, int WindowDays);

/// <summary>
/// Linsen Nivåer: fördelningen av Nu (antal på nivå 0–5) och hur många som vill höja sig. Counts och Raise är null när
/// färre än MinAnswers har svarat och den inloggade är planerare. People (vilka) får bara samordnare och admin.
/// </summary>
public record LevelNodeDto(int NodeId, string Title, int TreeId, string? CompetencyType, CompetencyPriority? Priority,
    string? ExpectedLevel, int Answers, List<int>? Counts, int? Raise, List<LevelPersonDto>? People);

public record CompetencyLevelsDto(PlanPeriodRefDto? Period, int MinAnswers, bool Names, List<LevelNodeDto> Nodes);

public record MatrixColumnDto(int NodeId, string Title, int TreeId, string Tree, string? CompetencyType,
    CompetencyPriority? Priority, string? ExpectedLevel, int AtLeast4, int Answers);

public record MatrixCellDto(int? Current, int? Target);

public record MatrixRowDto(int ResourceId, string Name, string Slug, int? TeamId, string? TeamName, string Status,
    Dictionary<int, MatrixCellDto> Cells);

public record CompetencyMatrixDto(PlanPeriodDto? Period, List<PlanPeriodDto> Periods, List<MatrixColumnDto> Columns,
    List<MatrixRowDto> Rows);

/// <summary>
/// Utbildningssamordnarens översikt (v1.21): status, Att följa upp, Flera vill samma, Sårbarheter, Hinder, matrisen
/// personer × nyckelkompetenser och linsen Nivåer i kompetensmatrisen. Allt räknas i minnet på en planperiod.
/// </summary>
public static class CompetencyInsights
{
    /// <summary>Planerare ser sammanställda nivåer först när så här många har svarat på nyckelkompetensen i urvalet (19a).</summary>
    public const int MinAnswers = 3;

    /// <summary>Nivån som räknas som "kan området" i Sårbarheter och matrisens summering.</summary>
    public const int Strong = 4;

    /// <summary>Allt som räknas på en planperiod: perioderna, planerna, personerna och trädet.</summary>
    public sealed class Data
    {
        public required DateOnly Today { get; init; }
        public required List<CompetencyPeriod> Periods { get; init; }
        public CompetencyPeriod? Period { get; init; }
        public required List<CompetencyPlan> Plans { get; init; }
        public required Dictionary<int, Resource> Resources { get; init; }
        public required List<CompetencyNode> Nodes { get; init; }
        public required Dictionary<int, CompetencyNode> NodeById { get; init; }
        public required List<Course> Courses { get; init; }
        public required AppSettings Settings { get; init; }

        public PlanPeriodDto? PeriodDto => Period is null ? null : CompetencyPlans.ToDto(Period, Today, Plans.Count);
        public List<PlanPeriodDto> PeriodDtos => Periods.Select(p => CompetencyPlans.ToDto(p, Today)).ToList();
    }

    /// <summary>
    /// Läser in planperioden: den angivna, annars innevarande, annars den senaste. Bara aktiva personer, och med team bara
    /// personerna i teamet. Null när en angiven planperiod inte finns.
    /// </summary>
    public static async Task<Data?> LoadAsync(AppDbContext db, AppSettings settings, int? periodId, int? teamId,
        CancellationToken ct = default)
    {
        var today = CompetencyPlans.Today();
        var periods = await db.CompetencyPeriods.AsNoTracking().OrderByDescending(p => p.OpensOn).ThenByDescending(p => p.Id)
            .ToListAsync(ct);
        CompetencyPeriod? period;
        if (periodId is { } pid)
        {
            period = periods.FirstOrDefault(p => p.Id == pid);
            if (period is null) return null;
        }
        else
        {
            var current = await CompetencyPlans.CurrentPeriodAsync(db, today);
            period = current is null ? periods.FirstOrDefault() : periods.First(p => p.Id == current.Id);
        }

        var resources = (await db.Resources.AsNoTracking().Include(r => r.Team).Where(r => r.IsActive).ToListAsync(ct))
            .Where(r => teamId is null || r.TeamId == teamId).ToDictionary(r => r.Id);
        var plans = period is null ? [] : await db.CompetencyPlans.AsNoTracking()
            .Include(p => p.Rows).ThenInclude(r => r.FollowUps).Include(p => p.Wishes).AsSplitQuery()
            .Where(p => p.PeriodId == period.Id).ToListAsync(ct);
        plans = plans.Where(p => resources.ContainsKey(p.ResourceId)).ToList();
        var nodes = await db.CompetencyNodes.AsNoTracking().OrderBy(n => n.ParentId).ThenBy(n => n.SortOrder).ThenBy(n => n.Id)
            .ToListAsync(ct);
        var courses = await db.Courses.AsNoTracking().ToListAsync(ct);
        return new Data
        {
            Today = today, Periods = periods, Period = period, Plans = plans, Resources = resources, Nodes = nodes,
            NodeById = nodes.ToDictionary(n => n.Id), Courses = courses, Settings = settings,
        };
    }

    // ---------------- Hjälp ----------------

    private static string Slug(Resource r) => r.Slug ?? r.Id.ToString();

    private static LevelPersonDto Person(Resource r, CompetencyPlanRow row) => new(r.Id, r.Name, Slug(r), row.Current, row.Target);

    /// <summary>Raderna mot ett område i trädet, en per person (planens eget träd eller en annan roll).</summary>
    private static IEnumerable<(Resource Resource, CompetencyPlan Plan, CompetencyPlanRow Row)> NodeRows(Data d) =>
        d.Plans.SelectMany(p => p.Rows.Where(r => r.Kind != CompetencyRowKind.Egen && r.NodeId is not null)
            .Select(r => (d.Resources[p.ResourceId], p, r)));

    /// <summary>Status som i samordnarens lista: Ej påbörjad när planen saknas eller är tom.</summary>
    public static string Status(CompetencyPlan? plan) =>
        plan is null || (plan.Status == CompetencyPlanStatus.Utkast && !plan.Rows.Any(CompetencyPlans.IsFilled)
                         && plan.Wishes.Count == 0 && plan.GoalNow is null)
            ? "EjPaborjad" : plan.Status.ToString();

    /// <summary>Nivån efter de planerade förflyttningarna: Mål när det finns, annars Nu.</summary>
    public static int? After(CompetencyPlanRow r) => r.MoveStatus == CompetencyMoveStatus.Struken ? r.Current : r.Target ?? r.Current;

    /// <summary>Vill höja sig: Mål är högre än Nu.</summary>
    public static bool Raises(CompetencyPlanRow r) => r.Current is { } c && r.Target is { } t && t > c
                                                       && r.MoveStatus != CompetencyMoveStatus.Struken;

    // ---------------- Översikten ----------------

    public static CompetencyOverviewDto Overview(Data d)
    {
        var threshold = d.Settings.CourseCandidateThreshold;
        var window = d.Settings.FollowUpWindowDays;
        if (d.Period is not { } period)
            return new CompetencyOverviewDto(null, d.PeriodDtos, null, [], 0, [], [], [], [], threshold, window);

        // Status per person och team. Personer utanför urvalet räknas när de har en plan.
        var byResource = d.Plans.ToDictionary(p => p.ResourceId);
        var people = d.Resources.Values.Where(r => CompetencyPlans.InScope(period, r) || byResource.ContainsKey(r.Id))
            .Select(r => (Resource: r, Status: Status(byResource.GetValueOrDefault(r.Id)))).ToList();
        TeamStatusDto Count(int? teamId, string name, IReadOnlyCollection<(Resource Resource, string Status)> list) => new(teamId,
            name, list.Count, list.Count(x => x.Status == "EjPaborjad"), list.Count(x => x.Status == "Utkast"),
            list.Count(x => x.Status == "Inlamnad"), list.Count(x => x.Status == "Avstamd"));
        var teams = people.GroupBy(x => (x.Resource.TeamId, Name: x.Resource.Team?.Name ?? "Utan team"))
            .Select(g => Count(g.Key.TeamId, g.Key.Name, g.ToList()))
            .OrderBy(t => t.TeamId is null).ThenBy(t => t.Name, ApplicationViews.Swedish).ToList();
        var all = Count(null, "Alla", people);
        var status = new OverviewStatusDto(all.Total, all.NotStarted, all.Draft, all.Submitted, all.Reviewed,
            period.DueOn.DayNumber - d.Today.DayNumber, teams);

        // Att följa upp: passerat eller inom fönstret, och inte klar eller struken.
        var until = d.Today.AddDays(window);
        var followUps = d.Plans.SelectMany(p => p.Rows.Select(r => (Plan: p, Row: r)))
            .Where(x => CompetencyPlans.IsMove(x.Row.Current, x.Row.Target) && x.Row.FollowUpOn is { } f && f <= until
                        && x.Row.MoveStatus is not (CompetencyMoveStatus.Klar or CompetencyMoveStatus.Struken))
            .Select(x =>
            {
                var r = d.Resources[x.Plan.ResourceId];
                var on = x.Row.FollowUpOn!.Value;
                return new FollowUpItemDto(x.Row.Id, x.Plan.Id, r.Id, r.Name, Slug(r), r.Team?.Name, x.Row.Title, x.Row.Current,
                    x.Row.Target, on, x.Row.MoveStatus, on < d.Today, x.Row.HowText,
                    x.Row.FollowUps.Count == 0 ? null : x.Row.FollowUps.Max(f => f.Date));
            })
            .OrderBy(f => f.FollowUpOn).ThenBy(f => f.Name, ApplicationViews.Swedish).ToList();

        // Flera vill samma, Sårbarheter och Hinder räknas på raderna mot trädet.
        var rows = NodeRows(d).ToList();
        var now = DateTime.UtcNow;
        var teachWishes = d.Plans.SelectMany(p => p.Wishes.Where(w => w.Kind == CompetencyWishKind.HallaKurs)
            .Select(w => (Resource: d.Resources[p.ResourceId], Wish: w))).ToList();
        var candidates = rows.Where(x => Raises(x.Row)).GroupBy(x => x.Row.NodeId!.Value)
            .Where(g => g.Count() >= threshold && d.NodeById.ContainsKey(g.Key))
            .Select(g =>
            {
                var node = d.NodeById[g.Key];
                var teachers = teachWishes
                    .Where(t => t.Wish.NodeId == node.Id || string.Equals(t.Wish.Text, node.Title, StringComparison.CurrentCultureIgnoreCase))
                    .Select(t => new PersonRefDto(t.Resource.Id, t.Resource.Name, Slug(t.Resource))).DistinctBy(p => p.Id).ToList();
                return new CourseCandidateDto(node.Id, node.Title, Competency.Path(d.NodeById, node),
                    Competency.RootOf(d.NodeById, node.Id), node.Priority,
                    g.Select(x => Person(x.Resource, x.Row)).OrderBy(p => p.Name, ApplicationViews.Swedish).ToList(), teachers,
                    d.Courses.Count(c => c.NodeId == node.Id && (c.End ?? c.Start) >= now));
            })
            .OrderByDescending(c => c.People.Count).ThenBy(c => c.Title, ApplicationViews.Swedish).ToList();

        var otherRoles = d.Plans.Where(p => p.OtherRoleTreeId is { } t && d.NodeById.ContainsKey(t))
            .GroupBy(p => p.OtherRoleTreeId!.Value)
            .Select(g => new OtherRoleDto(g.Key, d.NodeById[g.Key].Title,
                g.Select(p => d.Resources[p.ResourceId]).Select(r => new PersonRefDto(r.Id, r.Name, Slug(r)))
                    .OrderBy(p => p.Name, ApplicationViews.Swedish).ToList()))
            .OrderByDescending(o => o.People.Count).ThenBy(o => o.Title, ApplicationViews.Swedish).ToList();

        var vulnerabilities = rows.Where(x => x.Row.Current is not null).GroupBy(x => x.Row.NodeId!.Value)
            .Where(g => d.NodeById.TryGetValue(g.Key, out var n) && n.IsKeyCompetency
                        && n.Priority is CompetencyPriority.Hog or CompetencyPriority.Medel)
            .Select(g =>
            {
                var node = d.NodeById[g.Key];
                var list = g.ToList();
                var strongNow = list.Where(x => x.Row.Current >= Strong).Select(x => Person(x.Resource, x.Row))
                    .OrderBy(p => p.Name, ApplicationViews.Swedish).ToList();
                var strongAfter = list.Where(x => After(x.Row) >= Strong).Select(x => Person(x.Resource, x.Row))
                    .OrderBy(p => p.Name, ApplicationViews.Swedish).ToList();
                var leaving = list.Where(x => x.Row.Current >= Strong && After(x.Row) < Strong).Select(x => Person(x.Resource, x.Row))
                    .OrderBy(p => p.Name, ApplicationViews.Swedish).ToList();
                return new VulnerabilityDto(node.Id, node.Title, Competency.Path(d.NodeById, node), node.Priority!.Value, list.Count,
                    strongNow, strongAfter, leaving);
            })
            .Where(v => v.Now.Count <= 1 || v.After.Count <= 1)
            .OrderBy(v => v.Priority == CompetencyPriority.Hog ? 0 : 1).ThenBy(v => Math.Min(v.Now.Count, v.After.Count))
            .ThenBy(v => v.Title, ApplicationViews.Swedish).ToList();

        var hindrances = d.Plans.SelectMany(p => p.Rows.Where(r => r.Hindrance is not null)
                .Select(r => (Resource: d.Resources[p.ResourceId], Row: r)))
            .GroupBy(x => x.Row.Hindrance!.Value)
            .Select(g => new HindranceDto(g.Key, CompetencyPlans.HindranceLabel(g.Key), g.Count(),
                g.Select(x => new HindranceItemDto(x.Resource.Id, x.Resource.Name, Slug(x.Resource), x.Row.Title, x.Row.HindranceText))
                    .OrderBy(i => i.Name, ApplicationViews.Swedish).ToList()))
            .OrderByDescending(h => h.Count).ThenBy(h => h.Kind).ToList();

        return new CompetencyOverviewDto(d.PeriodDto, d.PeriodDtos, status, followUps, followUps.Count(f => f.Overdue), candidates,
            otherRoles, vulnerabilities, hindrances, threshold, window);
    }

    // ---------------- Linsen Nivåer ----------------

    /// <summary>
    /// Fördelningen av Nu per nyckelkompetens, i alla träd. Planerare (names = false) får siffrorna först vid MinAnswers
    /// svar, och aldrig namnen.
    /// </summary>
    public static CompetencyLevelsDto Levels(Data d, bool names)
    {
        var period = d.Period is { } p ? new PlanPeriodRefDto(p.Id, p.Name, CompetencyPlans.IsOpen(p, d.Today)) : null;
        var rows = NodeRows(d).Where(x => x.Row.Current is not null).ToLookup(x => x.Row.NodeId!.Value);
        var result = new List<LevelNodeDto>();
        foreach (var root in CompetencyPlans.Roots(d.Nodes))
            foreach (var node in CompetencyPlans.KeyCompetencies(d.Nodes, root.Id))
            {
                var list = rows[node.Id].ToList();
                var visible = names || list.Count >= MinAnswers;
                result.Add(new LevelNodeDto(node.Id, node.Title, root.Id, node.CompetencyType, node.Priority,
                    CompetencyPlans.ExpectedLevel(node.Priority), list.Count,
                    visible ? Enumerable.Range(0, 6).Select(l => list.Count(x => x.Row.Current == l)).ToList() : null,
                    visible ? list.Count(x => Raises(x.Row)) : null,
                    names ? list.Select(x => Person(x.Resource, x.Row)).OrderByDescending(x => x.Current)
                        .ThenBy(x => x.Name, ApplicationViews.Swedish).ToList() : null));
            }
        return new CompetencyLevelsDto(period, MinAnswers, names, result);
    }

    // ---------------- Matrisen ----------------

    /// <summary>Personer × nyckelkompetenser. Kolumnerna är nyckelkompetenserna i de träd som planerna använder.</summary>
    public static CompetencyMatrixDto Matrix(Data d)
    {
        var used = d.Plans.SelectMany(p => new[] { p.TreeId, p.OtherRoleTreeId }).OfType<int>().ToHashSet();
        var roots = CompetencyPlans.Roots(d.Nodes).Where(r => used.Contains(r.Id) || used.Count == 0).ToList();
        var rows = NodeRows(d).ToList();
        var types = Competency.Types(d.Settings);
        var columns = roots.SelectMany(root => CompetencyPlans.KeyCompetencies(d.Nodes, root.Id)
                .Select((n, i) => (Root: root, Node: n, Index: i))
                .OrderBy(x => types.IndexOf(x.Node.CompetencyType ?? "") is var t and >= 0 ? t : int.MaxValue).ThenBy(x => x.Index))
            .Select(x =>
            {
                var list = rows.Where(r => r.Row.NodeId == x.Node.Id && r.Row.Current is not null).ToList();
                return new MatrixColumnDto(x.Node.Id, x.Node.Title, x.Root.Id, x.Root.Title, x.Node.CompetencyType, x.Node.Priority,
                    CompetencyPlans.ExpectedLevel(x.Node.Priority), list.Count(r => r.Row.Current >= Strong), list.Count);
            }).ToList();
        var byResource = d.Plans.ToDictionary(p => p.ResourceId);
        var people = d.Period is { } period
            ? d.Resources.Values.Where(r => CompetencyPlans.InScope(period, r) || byResource.ContainsKey(r.Id)).ToList()
            : [];
        var matrixRows = people
            .Select(r =>
            {
                var plan = byResource.GetValueOrDefault(r.Id);
                var cells = plan?.Rows.Where(x => x.Kind != CompetencyRowKind.Egen && x.NodeId is not null
                                                  && (x.Current is not null || x.Target is not null))
                    .GroupBy(x => x.NodeId!.Value).ToDictionary(g => g.Key, g => new MatrixCellDto(g.First().Current, g.First().Target))
                    ?? [];
                return new MatrixRowDto(r.Id, r.Name, Slug(r), r.TeamId, r.Team?.Name, Status(plan), cells);
            })
            .OrderBy(r => r.TeamName ?? "￿", ApplicationViews.Swedish).ThenBy(r => r.Name, ApplicationViews.Swedish).ToList();
        return new CompetencyMatrixDto(d.PeriodDto, d.PeriodDtos, columns, matrixRows);
    }
}
