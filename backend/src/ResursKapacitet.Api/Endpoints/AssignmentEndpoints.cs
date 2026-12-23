using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// TimeCodes och ApplicationIds är valfria: saknas de lämnas uppdragets tidkoder och applikationer orörda.
/// </summary>
public record AssignmentRequest(
    string Name, int? ObjectId, int? EstimatedHours, AssignmentStatus? Status, DateOnly? StartDate,
    DateOnly? EndDate, string? Requester, string? Responsible, string? Description, int? Priority,
    List<TimeCodeRequest>? TimeCodes = null, List<int>? ApplicationIds = null);

/// <summary>
/// Objektet med grund-tidkoden (v1.12), som visas på uppdragssidan som applikationernas projektkod. Ansvarigt team
/// eller ansvarig resurs (v1.36), som gäller för alla objektets uppdrag.
/// </summary>
public record AsgObjectRefDto(int Id, string Name, ObjectType Type, string? Owner, string Color, BaseCodeDto? TimeCode = null,
    TeamRefDto? ResponsibleTeam = null, PersonRefDto? ResponsiblePerson = null);

/// <summary>En applikation som uppdraget gäller, med förvaltande team och applikationens projektkod (v1.12).</summary>
public record AsgAppRefDto(int Id, string Name, string Slug, bool IsActive, TeamRefDto? Team, string? ProjKod = null,
    string? ProjKodDescription = null);

/// <summary>En person på uppdraget: timmar per månad det valda året, summan det året och totalt alla år.</summary>
public record AsgPersonDto(
    int Id, string Name, string Slug, string? Role, bool IsActive, TeamRefDto? Team, long? PhotoVersion, string? Note,
    int[] Hours, int YearHours, int TotalHours);

/// <summary>
/// Uppdragssidan (/uppdrag/:id, v1.11): grunduppgifter, tidkoder, kopplingar (objekt, applikationer, team och personer)
/// och senaste ändringar. BacklogRank är platsen i backloggen när uppdraget har status Backlogg.
/// </summary>
public record AssignmentPageDto(
    int Id, string Name, AssignmentStatus Status, int Priority, int? BacklogRank, AsgObjectRefDto? Object,
    int EstimatedHours, int AllocatedTotal, int AllocatedYear, DateOnly? StartDate, DateOnly? EndDate,
    string? Requester, string? Responsible, string? Description, DateTime CreatedAt, List<TimeCodeDto> TimeCodes,
    List<AsgAppRefDto> Applications, List<AsgPersonDto> People, List<TeamRefDto> Teams, int Year, int[] MonthTotals,
    int? UpgradeOptionId, string? UpgradeFrom, List<ChangeDto> RecentChanges, bool CanEdit, LastEditDto? LastEdit,
    InheritedCodeDto? InheritedCode = null, List<AssignmentSkillDto>? Skills = null)
{
    public int Remaining => EstimatedHours - AllocatedTotal;
}

public static class AssignmentEndpoints
{
    public static readonly Dictionary<AssignmentStatus, string> StatusNames = new()
    {
        [AssignmentStatus.Backlogg] = "Backlogg",
        [AssignmentStatus.Planerad] = "Planerad",
        [AssignmentStatus.Pagaende] = "Pågående",
        [AssignmentStatus.Pausad] = "Pausad",
        [AssignmentStatus.Klar] = "Klar",
    };

    public static void MapAssignmentEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/assignments");

        g.MapGet("/", async (AppDbContext db) =>
        {
            var assignments = await db.Assignments.AsNoTracking().OrderBy(a => a.Priority).ThenBy(a => a.Name).ToListAsync();
            var totals = await Totals(db);
            var codes = await TimeCodes.ByAssignmentAsync(db);
            var apps = await ApplicationViews.AppIdsByAssignmentAsync(db);
            var upgrades = await Lifecycles.UpgradeNamesAsync(db);
            var needs = await SkillNeeds.ByAssignmentAsync(db);
            return assignments.Select(a => PlanningService.ToDto(a, totals.GetValueOrDefault(a.Id), 0,
                codes.GetValueOrDefault(a.Id), apps.GetValueOrDefault(a.Id),
                a.UpgradeOptionId is { } u ? upgrades.GetValueOrDefault(u) : null, needs.GetValueOrDefault(a.Id)));
        });

        // Uppdragssidan: allt om ett uppdrag på ett ställe. Läsbar för alla som får läsa.
        g.MapGet("/{id:int}/page", async (int id, int? year, AppDbContext db, ClaimsPrincipal user) =>
        {
            var a = await db.Assignments.AsNoTracking().Include(x => x.Object).Include(x => x.TimeCodes)
                .Include(x => x.Object!.ResponsibleResource)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var planner = PageEndpoints.IsPlanner(user);
            var y = year is >= 2000 and <= 2100 ? year.Value : DateTime.Now.Year;

            var teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id);
            TeamRefDto? TeamRef(int? teamId) =>
                teamId is { } tid && teams.GetValueOrDefault(tid) is { } t && (t.IsActive || planner)
                    ? new TeamRefDto(t.Id, t.Name, t.Slug ?? "", t.Color) : null;

            var apps = (await db.ApplicationAssignments.AsNoTracking().Where(x => x.AssignmentId == id)
                    .Select(x => x.Application!).ToListAsync())
                .Where(x => planner || x.IsActive)
                .OrderBy(x => x.Name, ApplicationViews.Swedish)
                .Select(x => new AsgAppRefDto(x.Id, x.Name, x.Slug ?? "", x.IsActive, TeamRef(x.TeamId), x.ProjKod,
                    x.ProjKodDescription)).ToList();

            var rows = await db.Allocations.AsNoTracking().Where(x => x.AssignmentId == id)
                .Select(x => new { x.Id, x.ResourceId, x.Note }).ToListAsync();
            var rowIds = rows.Select(r => r.Id).ToList();
            var months = await db.AllocationMonths.AsNoTracking().Where(m => rowIds.Contains(m.AllocationId))
                .Select(m => new { m.AllocationId, m.Year, m.Month, m.Hours }).ToListAsync();
            var resIds = rows.Select(r => r.ResourceId).ToList();
            var resources = await db.Resources.AsNoTracking().Where(r => resIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
            var photos = PageEndpoints.PhotoVersions(db);

            var people = rows
                .Select(r => (Row: r, Resource: resources.GetValueOrDefault(r.ResourceId)))
                .Where(x => x.Resource is not null && (x.Resource.IsActive || planner))
                .Select(x =>
                {
                    var own = months.Where(m => m.AllocationId == x.Row.Id).ToList();
                    var hours = new int[12];
                    foreach (var m in own.Where(m => m.Year == y)) hours[m.Month - 1] += m.Hours;
                    var r = x.Resource!;
                    return new AsgPersonDto(r.Id, r.Name, r.Slug ?? "", r.Role, r.IsActive, TeamRef(r.TeamId),
                        PageEndpoints.PhotoOf(photos, r.Id), x.Row.Note, hours, hours.Sum(), own.Sum(m => m.Hours));
                })
                .OrderByDescending(p => p.YearHours).ThenByDescending(p => p.TotalHours)
                .ThenBy(p => p.Name, ApplicationViews.Swedish)
                .ToList();

            var monthTotals = new int[12];
            foreach (var m in months.Where(m => m.Year == y)) monthTotals[m.Month - 1] += m.Hours;

            // Teamen som arbetar med uppdraget eller förvaltar applikationerna, flest personer först.
            var involved = people.Where(p => p.Team is not null).Select(p => p.Team!)
                .Concat(apps.Where(x => x.Team is not null).Select(x => x.Team!))
                .GroupBy(t => t.Id).OrderByDescending(g => g.Count()).ThenBy(g => g.First().Name, ApplicationViews.Swedish)
                .Select(g => g.First()).ToList();

            int? rank = null;
            if (a.Status == AssignmentStatus.Backlogg)
                rank = await db.Assignments.CountAsync(x => x.Status == AssignmentStatus.Backlogg &&
                    (x.Priority < a.Priority || (x.Priority == a.Priority && x.Id < a.Id))) + 1;

            List<ChangeDto> changes = !ChangeLog.CanRead(user) ? [] : await (await ChangeLogAccess.VisibleAsync(db.ChangeLog.AsNoTracking(), db, user))
                .Where(c => c.AssignmentId == id || (c.EntityType == "Uppdrag" && c.EntityId == id))
                .OrderByDescending(c => c.Id).Take(8)
                .Select(c => new ChangeDto(c.Id, c.Timestamp, c.User, c.EntityType, c.EntityId, c.Action, c.Summary,
                    c.ResourceId, c.AssignmentId)).ToListAsync();

            return Results.Ok(new AssignmentPageDto(a.Id, a.Name, a.Status, a.Priority, rank,
                a.Object is { } o ? new AsgObjectRefDto(o.Id, o.Name, o.Type, o.Owner, o.Color, BaseCodeDto.From(o),
                    TeamRef(o.ResponsibleTeamId),
                    o.ResponsibleResource is { } rr && (rr.IsActive || planner)
                        ? new PersonRefDto(rr.Id, rr.Name, rr.Slug ?? "", PageEndpoints.PhotoOf(photos, rr.Id)) : null) : null,
                a.EstimatedHours, months.Sum(m => m.Hours), monthTotals.Sum(), a.StartDate, a.EndDate, a.Requester,
                a.Responsible, a.Description, a.CreatedAt, TimeCodes.Dtos(a.TimeCodes), apps, people, involved, y,
                monthTotals, a.UpgradeOptionId, await Lifecycles.UpgradeNameAsync(db, a.UpgradeOptionId), changes, planner,
                await PageEndpoints.LastEditAsync(db, user, "Uppdrag", a.Id), TimeCodes.Inherited(a),
                await SkillNeeds.ForAssignmentAsync(db, a.Id)));
        });

        // Kompetensbehov (v1.37): Måste och Bra att ha ur katalogen. Planerare och admin ändrar, alla som får läsa ser.
        g.MapPut("/{id:int}/skills", async (int id, List<AssignmentSkillRequest> req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var a = await db.Assignments.Include(x => x.Skills).ThenInclude(x => x.Skill).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var before = await SkillNeeds.ForAssignmentAsync(db, id);
            if (await SkillNeeds.ReplaceAsync(db, a, req ?? []) is { } error) return Results.Problem(error, statusCode: 400);
            var after = a.Skills.OrderByDescending(x => x.IsRequired).ThenBy(x => x.SortOrder)
                .Select(x => new AssignmentSkillDto(x.Skill?.Id ?? x.SkillId, x.Skill?.Name ?? "", x.IsRequired)).ToList();
            var (was, now) = (SkillNeeds.Describe(before), SkillNeeds.Describe(after));
            if (was != now)
                db.Log(user, SkillNeeds.EntityType, a.Id, "Ändrad",
                    $"Kompetensbehov på {a.Name}: " + (now.Length > 0 ? now : "inga") + (was.Length > 0 ? $" (förut {was})" : ""),
                    assignmentId: a.Id);
            await db.SaveChangesAsync();
            return Results.Ok(await SkillNeeds.ForAssignmentAsync(db, id));
        }).RequireAuthorization("Planner");

        // Förslag på behov från kopplade applikationer, värdet uppdraget uppgraderar från och uppdragets namn.
        g.MapGet("/{id:int}/skills/suggestions", async (int id, AppDbContext db) =>
            await SkillNeeds.SuggestAsync(db, id) is { } list ? Results.Ok(list) : Results.NotFound());

        // Underlaget för Förslag på personer och Tilldela. Önskemålen följer bara med för planerare och admin.
        g.MapGet("/{id:int}/matches", async (int id, int? year, AppDbContext db, PlanningService planning, ClaimsPrincipal user) =>
        {
            var y = year is >= 2000 and <= 2100 ? year.Value : DateTime.Now.Year;
            return await SkillNeeds.MatchesAsync(db, planning, id, y, PageEndpoints.IsPlanner(user)) is { } dto
                ? Results.Ok(dto) : Results.NotFound();
        });

        g.MapPost("/", async (AssignmentRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (Validate(req) is { } err) return err;
            var a = new Assignment();
            if (await LinksAsync(db, a, req) is { } linkError) return linkError;
            Apply(a, req);
            a.Status = req.Status ?? AssignmentStatus.Backlogg;
            // Nya backloggposter hamnar sist i prioritetsordningen.
            a.Priority = req.Priority ?? (await db.Assignments.MaxAsync(x => (int?)x.Priority) ?? 0) + 1;
            db.Assignments.Add(a);
            await db.SaveChangesAsync();
            var extra = a.TimeCodes.Count > 0 ? $", tidkod {TimeCodes.Describe(a.TimeCodes)}" : "";
            db.Log(user, "Uppdrag", a.Id, "Skapad",
                $"Uppdrag {a.Name} skapades ({a.EstimatedHours} h, {StatusNames[a.Status]}{extra})", assignmentId: a.Id);
            await db.SaveChangesAsync();
            return Results.Ok(PlanningService.ToDto(a, 0, 0, TimeCodes.Dtos(a.TimeCodes), a.Applications.Select(x => x.ApplicationId).ToList()));
        }).RequireAuthorization("Planner");

        g.MapPut("/{id:int}", async (int id, AssignmentRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (Validate(req) is { } err) return err;
            var a = await db.Assignments.Include(x => x.TimeCodes).Include(x => x.Applications).FirstOrDefaultAsync(x => x.Id == id);
            if (a is null) return Results.NotFound();
            var objectNames = await db.Objects.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Name);
            var appNames = await db.Applications.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name);
            string AppList() => string.Join(", ", a.Applications.Select(x => appNames.GetValueOrDefault(x.ApplicationId)).OfType<string>()
                .Order(ApplicationViews.Swedish));
            var oldCodes = TimeCodes.Describe(a.TimeCodes);
            var oldNotes = TimeCodes.Descriptions(a.TimeCodes);
            var oldApps = AppList();
            if (await LinksAsync(db, a, req) is { } linkError) return linkError;
            var newStatus = req.Status ?? a.Status;
            var diff = ChangeLog.Diff(
                ("Namn", a.Name, req.Name.Trim()),
                ("Objekt", a.ObjectId is { } o1 ? objectNames.GetValueOrDefault(o1) : null,
                    req.ObjectId is { } o2 ? objectNames.GetValueOrDefault(o2) : null),
                ("Estimat", a.EstimatedHours, req.EstimatedHours ?? a.EstimatedHours),
                ("Status", StatusNames[a.Status], StatusNames[newStatus]),
                ("Start", a.StartDate, req.StartDate),
                ("Slut", a.EndDate, req.EndDate),
                ("Beställare", a.Requester, req.Requester),
                ("Ansvarig", a.Responsible, req.Responsible),
                ("Tidkoder", oldCodes, TimeCodes.Describe(a.TimeCodes)),
                ("Applikationer", oldApps, AppList()));
            // Anteckningarna kan vara långa, så loggen säger bara att de ändrats.
            if (oldNotes != TimeCodes.Descriptions(a.TimeCodes))
                diff += (diff.Length > 0 ? ", " : "") + "anteckningen om en tidkod ändrades";
            Apply(a, req);
            a.Status = newStatus;
            a.Priority = req.Priority ?? a.Priority;
            db.Log(user, "Uppdrag", a.Id, "Ändrad", $"Uppdrag {a.Name} ändrades" + (diff.Length > 0 ? $": {diff}" : ""),
                assignmentId: a.Id);
            await db.SaveChangesAsync();
            var totals = await Totals(db, a.Id);
            return Results.Ok(PlanningService.ToDto(a, totals.GetValueOrDefault(a.Id), 0, TimeCodes.Dtos(a.TimeCodes),
                a.Applications.Select(x => x.ApplicationId).ToList(), await Lifecycles.UpgradeNameAsync(db, a.UpgradeOptionId),
                await SkillNeeds.ForAssignmentAsync(db, a.Id)));
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var a = await db.Assignments.FindAsync(id);
            if (a is null) return Results.NotFound();
            var rows = await db.Allocations.CountAsync(x => x.AssignmentId == id);
            db.Assignments.Remove(a);
            db.Log(user, "Uppdrag", id, "Borttagen",
                $"Uppdrag {a.Name} togs bort" + (rows > 0 ? $" ({rows} resursrader togs också bort)" : ""),
                assignmentId: id);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");

        // Ny prioritetsordning i backloggen (drag-n-drop). Skickar alla id:n i önskad ordning.
        g.MapPut("/order", async (int[] ids, AppDbContext db, ClaimsPrincipal user) =>
        {
            var all = await db.Assignments.ToDictionaryAsync(a => a.Id);
            var moved = new List<string>();
            for (var i = 0; i < ids.Length; i++)
            {
                if (!all.TryGetValue(ids[i], out var a)) continue;
                if (a.Priority != i + 1) moved.Add(a.Name);
                a.Priority = i + 1;
            }
            // Uppdrag som inte skickades med hamnar efter, i befintlig ordning.
            var rest = all.Values.Where(a => !ids.Contains(a.Id)).OrderBy(a => a.Priority).ToList();
            for (var i = 0; i < rest.Count; i++) rest[i].Priority = ids.Length + i + 1;

            if (moved.Count > 0)
            {
                var top = ids.Select(id => all.GetValueOrDefault(id)?.Name).Where(n => n is not null).Take(3);
                db.Log(user, "Backlogg", null, "Omprioriterad",
                    $"Backloggen omprioriterades. Topp 3: {string.Join(", ", top)}");
            }
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");
    }

    private static IResult? Validate(AssignmentRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return Results.Problem("Uppdraget måste ha ett namn.", statusCode: 400);
        if (req.EstimatedHours is < 0 or > 1_000_000) return Results.Problem("Ogiltigt estimat.", statusCode: 400);
        if (req.StartDate is { } s && req.EndDate is { } e && e < s)
            return Results.Problem("Slutdatum kan inte vara före startdatum.", statusCode: 400);
        return null;
    }

    /// <summary>
    /// Tidkoder och applikationer från formuläret. Siffror och bokstäver A–Z, ProjKod och VHTKod (SpecKod valfri). Samma tidkod får finnas
    /// på flera uppdrag (v1.33.1). Null i requesten = lämna orört.
    /// </summary>
    private static async Task<IResult?> LinksAsync(AppDbContext db, Assignment a, AssignmentRequest req)
    {
        if (req.TimeCodes is not null)
        {
            var (codes, error) = TimeCodes.Clean(req.TimeCodes);
            if (error is not null) return Results.Problem(error, statusCode: 400);
            TimeCodes.Replace(db, a, codes);
        }
        if (req.ApplicationIds is not null)
        {
            var ids = req.ApplicationIds.Distinct().ToList();
            var existing = await db.Applications.Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToListAsync();
            if (existing.Count != ids.Count) return Results.Problem("En av applikationerna finns inte.", statusCode: 400);
            foreach (var link in a.Applications.Where(x => !ids.Contains(x.ApplicationId)).ToList())
            {
                a.Applications.Remove(link);
                db.ApplicationAssignments.Remove(link);
            }
            foreach (var id in ids.Where(x => a.Applications.All(l => l.ApplicationId != x)))
                a.Applications.Add(new ApplicationAssignment { ApplicationId = id });
        }
        return null;
    }

    private static void Apply(Assignment a, AssignmentRequest req)
    {
        a.Name = req.Name.Trim();
        a.ObjectId = req.ObjectId;
        a.EstimatedHours = req.EstimatedHours ?? a.EstimatedHours;
        a.StartDate = req.StartDate;
        a.EndDate = req.EndDate;
        a.Requester = Clean(req.Requester);
        a.Responsible = Clean(req.Responsible);
        a.Description = Clean(req.Description);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    internal static async Task<Dictionary<int, int>> Totals(AppDbContext db, int? assignmentId = null)
    {
        var q = db.AllocationMonths.AsNoTracking().Select(m => new { m.Allocation!.AssignmentId, m.Hours });
        if (assignmentId is { } id) q = q.Where(x => x.AssignmentId == id);
        var rows = await q.ToListAsync();
        return rows.GroupBy(x => x.AssignmentId).ToDictionary(g => g.Key, g => g.Sum(x => x.Hours));
    }
}
