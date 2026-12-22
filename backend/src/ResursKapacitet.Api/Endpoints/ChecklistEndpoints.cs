using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Starta en checklista. ResourceId = en person som finns, annars NewName för en ny person (bara admin). Team, roll, typ och
/// chef används bara när de saknas på personen: det som redan är angivet skrivs aldrig över.
/// </summary>
public record ChecklistStartRequest(ChecklistKind Kind, DateOnly Date, int TemplateId, int? ResourceId = null, string? NewName = null,
    int? TeamId = null, string? Role = null, ResourceType? Type = null, int? ManagerUserId = null);

public record ChecklistDateRequest(DateOnly Date);

public record ChecklistNewTaskRequest(string? Title, ChecklistRole Role, DateOnly DueOn, string? Link, string? Description = null);

/// <summary>Done och NotNeeded: null = oförändrad.</summary>
public record ChecklistTaskRequest(bool? Done = null, bool? NotNeeded = null);

public record ChecklistBuddyRequest(int? ResourceId);

/// <summary>ToResourceId null = lägg tillbaka timmarna i Att fördela. ToUserId används för ny chef.</summary>
public record HandoverRequest(string Kind, int Id, int? ToResourceId = null, int? ToUserId = null);

public record ChecklistTemplateTaskDto(int? Id, string Title, string? Description, ChecklistRole Role, int OffsetDays, string? Link, string? CheckKey);

public record ChecklistTemplateDto(int Id, ChecklistKind Kind, ResourceType? ResourceType, string Name, bool IsActive,
    List<ChecklistTemplateTaskDto> Tasks);

public record ChecklistTemplateRequest(ChecklistKind Kind, ResourceType? ResourceType, string? Name, bool? IsActive,
    List<ChecklistTemplateTaskDto>? Tasks);

/// <summary>En person att välja i Starta checklista. Suggested = börjar framåt eller saknar konto, och har ingen checklista.</summary>
public record ChecklistPersonOptionDto(int Id, string Name, string Slug, int? TeamId, string? TeamName, string? Role, ResourceType Type,
    int EmploymentPercent, DateOnly? StartDate, DateOnly? EndDate, int? ManagerUserId, string? ManagerName, bool HasAccount, bool HasOpen,
    bool Suggested);

public record ChecklistOptionsDto(List<ChecklistPersonOptionDto> People, List<ChecklistTemplateDto> Templates,
    List<ManagerCandidateDto> Managers, List<TeamRefDto> Teams, bool CanCreatePerson);

public record PersonChecklistsDto(bool CanStartBorjar, bool CanStartSlutar, List<ChecklistDto> Checklists);

/// <summary>Checklistor när någon börjar eller slutar (v1.39). Reglerna finns i Services/Onboarding.cs, planen i docs/plan-onboarding.md.</summary>
public static class ChecklistEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd");

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static void MapChecklistEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/checklists").RequireAuthorization();
        MapRead(g);
        MapStart(g);
        MapChange(g);
        MapHandover(g);
        MapTemplates(app);
    }

    // ---------------- Hjälp ----------------

    /// <summary>
    /// Läser en checklista som den inloggade får se. Alla andra får 404, så att det inte går att se om den finns.
    /// </summary>
    private static async Task<(Checklist List, Onboarding.Access Access, Onboarding.Viewer Viewer, Onboarding.Context Context)?> LoadAsync(
        AppDbContext db, ClaimsPrincipal user, int id, CancellationToken ct)
    {
        var c = await Onboarding.Query(db).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return null;
        var v = await Onboarding.ViewerAsync(db, user);
        var ctx = await Onboarding.ContextAsync(db, null, ct);
        var a = Onboarding.AccessTo(v, c, c.Resource!, ctx);
        return a.See ? (c, a, v, ctx) : null;
    }

    private static async Task<IResult> OkAsync(AppDbContext db, Checklist c, Onboarding.Viewer v, CancellationToken ct)
    {
        var ctx = await Onboarding.ContextAsync(db, null, ct);
        await Onboarding.SyncAsync(db, [c], ctx, ct);
        return Results.Ok(Onboarding.ToDto(v, c, ctx, Onboarding.BuddyOf(c, await Onboarding.BuddiesAsync(db, [c], ct))));
    }

    private static void Log(AppDbContext db, ClaimsPrincipal user, Checklist c, string action, string summary) =>
        db.Log(user, Onboarding.EntityType, c.Id, action, summary, resourceId: c.ResourceId);

    /// <summary>Planerare ser inte raden om kompetensplanen, så loggen nämner den inte vid namn.</summary>
    private static string TitleForLog(ChecklistTask t) => t.CheckKey == Onboarding.CheckPlan ? "En uppgift" : t.Title;

    // ---------------- Läsa ----------------

    private static void MapRead(IEndpointRouteBuilder g)
    {
        // Personens checklistor på personsidan. Den som inte får se dem får en tom lista.
        g.MapGet("/person/{key}", async (string key, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var rid = await Slugs.ResolveAsync(db, Slugs.PersonKind, key);
            var r = rid is null ? null : await db.Resources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid, ct);
            if (r is null) return Results.NotFound();
            var v = await Onboarding.ViewerAsync(db, user);
            var ctx = await Onboarding.ContextAsync(db, null, ct);
            var all = await Onboarding.Query(db).Where(c => c.ResourceId == rid).ToListAsync(ct);
            var lists = all.Where(c => Onboarding.AccessTo(v, c, c.Resource!, ctx).See).ToList();
            await Onboarding.SyncAsync(db, lists, ctx, ct);
            var buddies = await Onboarding.BuddiesAsync(db, lists, ct);
            bool Open(ChecklistKind k) => all.Any(c => c.Kind == k && c.ClosedAt is null);
            return Results.Ok(new PersonChecklistsDto(
                v.Planner && r.IsActive && !Onboarding.HasLeft(r, ctx.Today) && !Open(ChecklistKind.Borjar),
                (v.Admin || Onboarding.IsChef(v, r)) && r.IsActive && !Onboarding.HasLeft(r, ctx.Today) && !Open(ChecklistKind.Slutar),
                lists.OrderBy(c => c.ClosedAt is not null).ThenByDescending(c => c.Date)
                    .Select(c => Onboarding.ToDto(v, c, ctx, Onboarding.BuddyOf(c, buddies))).ToList()));
        });

        g.MapGet("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
            await LoadAsync(db, user, id, ct) is { } x ? await OkAsync(db, x.List, x.Viewer, ct) : Results.NotFound());

        // Översikt: Dina uppgifter (mine), andras uppgifter under Att hantera (tasks) och påminnelser.
        g.MapGet("/inbox", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Onboarding.ViewerAsync(db, user);
            var ctx = await Onboarding.ContextAsync(db, null, ct);
            // Egna listor som blev klara visas en dag till, med ett tack.
            var since = DateTime.UtcNow.AddDays(-1);
            var lists = await Onboarding.Query(db).Where(c => c.ClosedAt == null || c.ClosedAt > since).ToListAsync(ct);
            await Onboarding.SyncAsync(db, lists, ctx, ct);
            var own = lists.Where(c => v.ResourceId != null && c.ResourceId == v.ResourceId)
                .Where(c =>
                {
                    var mine = c.Tasks.Where(t => t.Role == ChecklistRole.Personen).ToList();
                    if (mine.Count == 0) return false;
                    if (mine.Any(t => !Onboarding.IsFinished(t) && !Onboarding.Waits(t, c.Resource!, ctx))) return true;
                    return mine.Max(t => t.DoneAt) is { } last && last > since;
                }).OrderBy(c => c.Date).ToList();
            var buddies = await Onboarding.BuddiesAsync(db, own, ct);

            var until = ctx.Today.AddDays(Onboarding.InboxDays);
            var tasks = new List<ChecklistInboxTaskDto>();
            var reminders = new List<ChecklistReminderDto>();
            foreach (var c in lists.Where(c => c.ClosedAt is null))
            {
                var r = c.Resource!;
                var a = Onboarding.AccessTo(v, c, r, ctx);
                foreach (var t in c.Tasks.Where(t => t.Role != ChecklistRole.Personen && t.CheckKey != Onboarding.CheckAccountClosed
                                                     && !Onboarding.IsFinished(t) && t.DueOn <= until))
                {
                    // Teamledarens och samordnarens uppgifter väntar tills det är berättat för teamet.
                    if (!Onboarding.IsPublic(c) && (t.Role is ChecklistRole.Teamledare or ChecklistRole.Utbildningssamordnare)) continue;
                    if (!Onboarding.SeesTask(v, a, t) || Onboarding.Waits(t, r, ctx)) continue;
                    if (v.UserId is not { } uid || !Onboarding.AssigneeOf(t.Role, r, ctx).UserIds.Contains(uid)) continue;
                    tasks.Add(new ChecklistInboxTaskDto(c.Id, c.Kind, r.Name, r.Slug ?? "", c.Date, a.See, Onboarding.TaskDto(v, a, c, r, t, ctx)));
                }
                if (c.Kind != ChecklistKind.Slutar) continue;
                // Inte berättat och två veckor kvar: chefen påminns, eller admin om chefen saknas.
                if (c.AnnouncedAt is null && c.Date <= until && (a.Chef || (v.Admin && ctx.Get(r.ManagerUserId) is null)))
                    reminders.Add(new ChecklistReminderDto("berätta", c.Id, r.Name, r.Slug ?? "", "Berätta för teamet",
                        c.Date.AddDays(-Onboarding.InboxDays), c.Date < ctx.Today.AddDays(7)));
                if (v.Admin && c.Date <= until && c.AccountClosedAt is null && Onboarding.IsLastAdmin(r, ctx))
                    reminders.Add(new ChecklistReminderDto("admin", c.Id, r.Name, r.Slug ?? "",
                        "Den enda aktiva adminen slutar. Kontot stängs inte av förrän någon annan är admin", c.Date, c.Date < ctx.Today));
            }
            return Results.Ok(new ChecklistInboxDto(
                own.Select(c => Onboarding.ToDto(v, c, ctx, Onboarding.BuddyOf(c, buddies))).ToList(),
                tasks.OrderBy(t => t.Task.DueOn).ThenBy(t => t.PersonName).ToList(), reminders));
        });

        // Börjar och slutar på Översikt: öppna checklistor och datum på personer de närmaste 60 dagarna.
        g.MapGet("/upcoming", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Onboarding.ViewerAsync(db, user);
            var ctx = await Onboarding.ContextAsync(db, null, ct);
            var until = ctx.Today.AddDays(Onboarding.UpcomingDays);
            var open = await Onboarding.Query(db).Where(c => c.ClosedAt == null).ToListAsync(ct);
            var lists = open.Where(c => c.Date <= until && Onboarding.AccessTo(v, c, c.Resource!, ctx) is { AddTask: true }).ToList();
            await Onboarding.SyncAsync(db, lists, ctx, ct);
            var rows = new List<ChecklistUpcomingDto>();
            foreach (var c in lists)
            {
                var dto = Onboarding.ToDto(v, c, ctx, null);
                var handovers = c.Kind == ChecklistKind.Slutar ? (await Handovers.FindAsync(db, c, c.Resource!, ctx, ct)).Count(h => h.Blocking) : 0;
                rows.Add(new ChecklistUpcomingDto(c.Id, c.Kind, c.ResourceId, dto.Name, dto.Slug, dto.TeamName, c.Date, dto.Announced, dto.Done,
                    dto.Total, dto.Overdue, handovers, false));
            }
            // Datum som finns på personsidan men saknar checklista.
            var dated = await db.Resources.AsNoTracking().Include(r => r.Team).Where(r => r.IsActive &&
                ((r.StartDate >= ctx.Today && r.StartDate <= until) || (r.EndDate >= ctx.Today && r.EndDate <= until))).ToListAsync(ct);
            foreach (var r in dated)
            {
                var chef = Onboarding.IsChef(v, r);
                if (!v.Planner && !chef && !(v.UserId is { } uid && ctx.LeadOf(r) == uid)) continue;
                foreach (var (kind, date, can) in new[] { (ChecklistKind.Borjar, r.StartDate, v.Planner), (ChecklistKind.Slutar, r.EndDate, v.Admin || chef) })
                    if (date is { } d && d >= ctx.Today && d <= until && !open.Any(c => c.ResourceId == r.Id && c.Kind == kind))
                        rows.Add(new ChecklistUpcomingDto(null, kind, r.Id, r.Name, r.Slug ?? "", r.Team?.Name, d, true, 0, 0, 0, 0, can));
            }
            return Results.Ok(rows.OrderBy(x => x.Date).ThenBy(x => x.Name, ApplicationViews.Swedish).ToList());
        });
    }

    // ---------------- Starta ----------------

    private static void MapStart(IEndpointRouteBuilder g)
    {
        // Personerna, mallarna, cheferna och teamen till dialogen Starta checklista.
        g.MapGet("/options", async (ChecklistKind kind, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Onboarding.ViewerAsync(db, user);
            if (kind == ChecklistKind.Borjar ? !v.Planner : !v.Admin && !v.Manager) return Results.Forbid();
            var ctx = await Onboarding.ContextAsync(db, null, ct);
            var people = (await db.Resources.AsNoTracking().Include(r => r.Team).Where(r => r.IsActive).ToListAsync(ct))
                .Where(r => !Onboarding.HasLeft(r, ctx.Today) && (kind == ChecklistKind.Borjar || v.Admin || Onboarding.IsChef(v, r)))
                .OrderBy(r => r.Name, ApplicationViews.Swedish).ToList();
            var lists = await db.Checklists.AsNoTracking().Where(c => c.CancelledAt == null && c.Kind == kind)
                .Select(c => new { c.ResourceId, Open = c.ClosedAt == null }).ToListAsync(ct);
            var options = people.Select(r =>
            {
                var account = ctx.Accounts.Any(a => a.ResourceId == r.Id);
                var suggested = kind == ChecklistKind.Borjar
                    ? lists.All(l => l.ResourceId != r.Id) && (r.StartDate > ctx.Today || !account)
                    : r.EndDate is not null && lists.All(l => l.ResourceId != r.Id);
                return new ChecklistPersonOptionDto(r.Id, r.Name, r.Slug ?? "", r.TeamId, r.Team?.Name, r.Role, r.Type, r.EmploymentPercent,
                    r.StartDate, r.EndDate, r.ManagerUserId, ctx.Get(r.ManagerUserId)?.Name, account,
                    lists.Any(l => l.ResourceId == r.Id && l.Open), suggested);
            }).ToList();
            var templates = await db.ChecklistTemplates.AsNoTracking().Include(t => t.Tasks).Where(t => t.Kind == kind && t.IsActive)
                .OrderBy(t => t.SortOrder).ToListAsync(ct);
            var managers = kind == ChecklistKind.Slutar ? [] : ctx.Accounts.Where(a => a.Extra.Contains(Roles.Funktionschef))
                .OrderBy(a => a.Name, ApplicationViews.Swedish).Select(a => new ManagerCandidateDto(a.Id, a.Name)).ToList();
            var teams = await db.Teams.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ThenBy(t => t.Name)
                .Select(t => new TeamRefDto(t.Id, t.Name, t.Slug ?? "", t.Color)).ToListAsync(ct);
            return Results.Ok(new ChecklistOptionsDto(options, templates.Select(ToDto).ToList(), managers, teams,
                kind == ChecklistKind.Borjar && v.Admin));
        });

        g.MapPost("/", async (ChecklistStartRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            CancellationToken ct) =>
        {
            var v = await Onboarding.ViewerAsync(db, user);
            var slutar = req.Kind == ChecklistKind.Slutar;
            Resource? r = null;
            if (req.ResourceId is { } rid)
            {
                r = await db.Resources.Include(x => x.Team).FirstOrDefaultAsync(x => x.Id == rid, ct);
                if (r is null) return Results.NotFound();
                if (slutar ? !v.Admin && !Onboarding.IsChef(v, r) : !v.Planner) return Results.Forbid();
            }
            else if (slutar || !v.Admin) return Results.Forbid();

            if (req.Date.Year is < 2000 or > 2100) return Problem("Ogiltigt datum.");
            if (slutar && req.Date < Onboarding.Today) return Problem("Sista dagen kan inte vara före i dag.");
            var template = await db.ChecklistTemplates.AsNoTracking().Include(t => t.Tasks)
                .FirstOrDefaultAsync(t => t.Id == req.TemplateId && t.Kind == req.Kind && t.IsActive, ct);
            if (template is null) return Problem("Välj en checklista.");
            if (template.Tasks.Count == 0) return Problem($"{template.Name} har inga uppgifter.");
            if (r is not null)
            {
                if (!r.IsActive || Onboarding.HasLeft(r, Onboarding.Today)) return Problem($"{r.Name} är inte aktiv.");
                if (await db.Checklists.AnyAsync(c => c.ResourceId == r.Id && c.Kind == req.Kind && c.CancelledAt == null && c.ClosedAt == null, ct))
                    return Problem($"{r.Name} har redan en öppen checklista av den typen.", 409);
                if (slutar && r.StartDate is { } s && req.Date < s) return Problem("Sista dagen kan inte vara före startdatumet.");
                if (!slutar && r.StartDate is null && r.EndDate is { } e && req.Date > e) return Problem("Startdatumet kan inte vara efter slutdatumet.");
            }
            if (!slutar && req.TeamId is { } team && !await db.Teams.AnyAsync(t => t.Id == team && t.IsActive, ct)) return Problem("Teamet finns inte.");
            if (req.Role?.Trim().Length > 100) return Problem("Rollen får vara högst 100 tecken.");
            // Kontrolleras före allt annat sparas, så att det inte blir en halv person.
            var setManager = !slutar && r?.ManagerUserId is null && req.ManagerUserId is > 0;
            if (setManager && await ConversationEndpoints.ManagerErrorAsync(db, req.ManagerUserId!.Value, r?.Id ?? 0) is { } managerError)
                return Problem(managerError);

            if (r is null)
            {
                var name = Clean(req.NewName);
                if (name is null) return Problem("Personen måste ha ett namn.");
                if (name.Length > 100) return Problem("Namnet får vara högst 100 tecken.");
                if ((await db.Resources.AsNoTracking().Where(x => x.IsActive).Select(x => x.Name).ToListAsync(ct))
                    .Any(n => string.Equals(n.Trim(), name, StringComparison.OrdinalIgnoreCase)))
                    return Problem($"{name} finns redan. Välj Person som finns.", 409);
                r = new Resource
                {
                    Name = name, TeamId = req.TeamId, Role = Clean(req.Role), Type = req.Type ?? ResourceType.Intern, StartDate = req.Date,
                    SortOrder = (await db.Resources.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1,
                };
                db.Resources.Add(r);
                await db.SaveChangesAsync(ct);
                db.Log(user, "Resurs", r.Id, "Skapad", $"Resurs {r.Name} skapades (start {Day(req.Date)})", resourceId: r.Id);
            }
            else if (!slutar && v.Admin)
            {
                // Bara tomma fält fylls i. Typen är alltid angiven på personen.
                var teamName = r.TeamId is null && req.TeamId is { } t ? await db.Teams.Where(x => x.Id == t).Select(x => x.Name).FirstAsync(ct) : null;
                var role = string.IsNullOrWhiteSpace(r.Role) ? Clean(req.Role) : null;
                var diff = ChangeLog.Diff(("Team", null, teamName), ("Roll", null, role), ("Start", null, r.StartDate is null ? req.Date : null));
                if (teamName is not null) r.TeamId = req.TeamId;
                if (role is not null) r.Role = role;
                r.StartDate ??= req.Date;
                if (diff.Length > 0) db.Log(user, "Resurs", r.Id, "Ändrad", $"Resurs {r.Name} ändrades: {diff}", resourceId: r.Id);
            }
            if (setManager && await ConversationEndpoints.SetManagerAsync(r, req.ManagerUserId, db, user, http, alerts) is { } failed)
                return Problem(failed);

            // Startdatumet på personen gäller alltid för Börjar.
            var date = !slutar && r.StartDate is { } start ? start : req.Date;
            var c = new Checklist
            {
                Resource = r, Kind = req.Kind, Date = date, TemplateId = template.Id, StartedBy = user.DisplayName(),
                // Datumet står redan på personsidan, så alla kan se det.
                AnnouncedAt = slutar && r.EndDate == date ? DateTime.UtcNow : null,
                Tasks = template.Tasks.OrderBy(t => t.SortOrder).Select((t, i) => new ChecklistTask
                {
                    Title = t.Title, Description = t.Description, Role = t.Role, OffsetDays = t.OffsetDays, DueOn = date.AddDays(t.OffsetDays),
                    Link = t.Link, CheckKey = t.CheckKey, SortOrder = i + 1,
                }).ToList(),
            };
            db.Checklists.Add(c);
            await db.SaveChangesAsync(ct);
            Log(db, user, c, "Startad", $"Checklistan {Onboarding.KindText(c.Kind)} för {r.Name} startades " +
                (slutar ? $"(sista dagen {Day(date)})" : $"(första dagen {Day(date)})"));
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, await Onboarding.Query(db).FirstAsync(x => x.Id == c.Id, ct), v, ct);
        });
    }

    // ---------------- Ändra ----------------

    private static void MapChange(IEndpointRouteBuilder g)
    {
        g.MapPut("/{id:int}/date", async (int id, ChecklistDateRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x) return Results.NotFound();
            var (c, a, v, ctx) = x;
            var r = c.Resource!;
            if (!Onboarding.Rights(a, c, r).ChangeDate) return Results.Forbid();
            if (req.Date.Year is < 2000 or > 2100) return Problem("Ogiltigt datum.");
            var slutar = c.Kind == ChecklistKind.Slutar;
            if (slutar && req.Date < ctx.Today) return Problem("Sista dagen kan inte vara före i dag.");
            if (slutar && r.StartDate is { } s && req.Date < s) return Problem("Sista dagen kan inte vara före startdatumet.");
            if (!slutar && r.EndDate is { } e && req.Date > e) return Problem("Startdatumet kan inte vara efter slutdatumet.");
            if (req.Date == c.Date) return await OkAsync(db, c, v, ct);
            var before = c.Date;
            if (slutar && c.AnnouncedAt is not null) SetEndDate(db, user, r, req.Date);
            if (!slutar && v.Admin && r.StartDate != req.Date)
            {
                db.Log(user, "Resurs", r.Id, "Ändrad", $"Resurs {r.Name} ändrades: {ChangeLog.Diff(("Start", r.StartDate, req.Date))}", resourceId: r.Id);
                r.StartDate = req.Date;
            }
            c.ClosedAt = null;
            Onboarding.MoveDate(c, req.Date, ctx.Today);
            Log(db, user, c, "Ändrad", $"Checklistan {Onboarding.KindText(c.Kind)} för {r.Name}: datumet flyttades {Day(before)} → {Day(req.Date)}");
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, c, v, ct);
        });

        // Berätta för teamet: slutdatumet skrivs på personen. Då ser alla det och teamledaren får sina uppgifter.
        g.MapPost("/{id:int}/announce", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x) return Results.NotFound();
            var (c, a, v, _) = x;
            if (c.Kind != ChecklistKind.Slutar) return Problem("Det gäller bara checklistan Slutar.");
            if (!a.Chef && !a.Admin) return Results.Forbid();
            if (c.AnnouncedAt is not null) return await OkAsync(db, c, v, ct);
            SetEndDate(db, user, c.Resource!, c.Date);
            c.AnnouncedAt = DateTime.UtcNow;
            Log(db, user, c, "Berättad", $"Det är berättat för teamet att {c.Resource!.Name} slutar {Day(c.Date)}");
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, c, v, ct);
        });

        g.MapPost("/{id:int}/cancel", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x) return Results.NotFound();
            if (!Onboarding.Rights(x.Access, x.List, x.List.Resource!).Cancel) return Results.Forbid();
            Onboarding.Cancel(db, x.List);
            Log(db, user, x.List, "Avbruten", $"Checklistan {Onboarding.KindText(x.List.Kind)} för {x.List.Resource!.Name} avbröts");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/{id:int}/buddy", async (int id, ChecklistBuddyRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x) return Results.NotFound();
            var c = x.List;
            if (!Onboarding.Rights(x.Access, c, c.Resource!).SetBuddy) return Results.Forbid();
            string? name = null;
            if (req.ResourceId is { } b)
            {
                var buddy = await db.Resources.AsNoTracking().FirstOrDefaultAsync(r => r.Id == b && r.IsActive, ct);
                if (buddy is null || b == c.ResourceId) return Problem("Välj en annan aktiv person som fadder.");
                name = buddy.Name;
            }
            if (c.BuddyResourceId != req.ResourceId)
            {
                c.BuddyResourceId = req.ResourceId;
                Log(db, user, c, "Ändrad", $"Fadder för {c.Resource!.Name}: {name ?? "–"}");
                await db.SaveChangesAsync(ct);
            }
            return await OkAsync(db, c, x.Viewer, ct);
        });

        // En egen kryssruta bara i den här checklistan. PULS skickar inget till andra system.
        g.MapPost("/{id:int}/tasks", async (int id, ChecklistNewTaskRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x) return Results.NotFound();
            var c = x.List;
            if (!Onboarding.Rights(x.Access, c, c.Resource!).AddTask) return Results.Forbid();
            if (TaskError(req.Title, req.Description, req.Link, req.DueOn.DayNumber - c.Date.DayNumber) is { } error) return Problem(error);
            if (c.Tasks.Count >= 100) return Problem("Högst 100 uppgifter i en checklista.");
            c.Tasks.Add(new ChecklistTask
            {
                Title = req.Title!.Trim(), Description = Clean(req.Description), Role = req.Role, DueOn = req.DueOn,
                OffsetDays = req.DueOn.DayNumber - c.Date.DayNumber, Link = Clean(req.Link), IsCustom = true,
                SortOrder = c.Tasks.Count == 0 ? 1 : c.Tasks.Max(t => t.SortOrder) + 1,
            });
            Log(db, user, c, "Ändrad", $"{c.Resource!.Name}: uppgiften {req.Title!.Trim()} lades till ({Onboarding.RoleNames[req.Role]}, {Day(req.DueOn)})");
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, c, x.Viewer, ct);
        });

        g.MapPut("/tasks/{taskId:int}", async (int taskId, ChecklistTaskRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var c = await Onboarding.Query(db).FirstOrDefaultAsync(x => x.Tasks.Any(t => t.Id == taskId), ct);
            if (c is null) return Results.NotFound();
            var r = c.Resource!;
            var v = await Onboarding.ViewerAsync(db, user);
            var ctx = await Onboarding.ContextAsync(db, null, ct);
            var a = Onboarding.AccessTo(v, c, r, ctx);
            var t = c.Tasks.First(x => x.Id == taskId);
            var can = Onboarding.CanTick(v, a, c, t, Onboarding.AssigneeOf(t.Role, r, ctx));
            // Samordnaren kan ansvara för en uppgift utan att se hela checklistan.
            if (!can && (!a.See || !Onboarding.SeesTask(v, a, t))) return Results.NotFound();
            if (!can) return Results.Forbid();

            if (req.NotNeeded is { } not && not != t.NotNeeded)
            {
                t.NotNeeded = not;
                if (not) (t.DoneAt, t.DoneBy) = (null, null);
                Log(db, user, c, "Ändrad", $"{r.Name}: {TitleForLog(t)} " + (not ? "behövs inte" : "behövs igen"));
            }
            if (req.Done is { } done && done != (t.DoneAt is not null))
            {
                if (t.CheckKey is not null) return Problem("Uppgiften bockas av automatiskt när den är klar. Markera den som Behövs inte om den inte gäller.");
                t.NotNeeded = false;
                t.DoneAt = done ? DateTime.UtcNow : null;
                t.DoneBy = done ? user.DisplayName() : null;
                Log(db, user, c, done ? "Klar" : "Ångrad", $"{r.Name}: {t.Title} " + (done ? "är klar" : "är inte klar längre"));
            }
            Onboarding.CloseIfDone(c, ctx);
            await db.SaveChangesAsync(ct);
            if (a.See) return await OkAsync(db, c, v, ct);
            return Results.NoContent();
        });

        // Bara egna kryssrutor går att ta bort. Mallens uppgifter markeras som Behövs inte.
        g.MapDelete("/tasks/{taskId:int}", async (int taskId, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var id = await db.ChecklistTasks.AsNoTracking().Where(t => t.Id == taskId).Select(t => (int?)t.ChecklistId).FirstOrDefaultAsync(ct);
            if (id is null || await LoadAsync(db, user, id.Value, ct) is not { } x) return Results.NotFound();
            var t = x.List.Tasks.First(y => y.Id == taskId);
            if (!Onboarding.Rights(x.Access, x.List, x.List.Resource!).AddTask) return Results.Forbid();
            if (!t.IsCustom) return Problem("Uppgifter från mallen går inte att ta bort. Markera den som Behövs inte.");
            x.List.Tasks.Remove(t);
            db.ChecklistTasks.Remove(t);
            Log(db, user, x.List, "Ändrad", $"{x.List.Resource!.Name}: uppgiften {t.Title} togs bort");
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, x.List, x.Viewer, ct);
        });

        // Gallring: avslutade och avbrutna checklistor sparas ett år efter datumet.
        g.MapGet("/old", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(new { count = await Old(db).CountAsync(ct) })).RequireAuthorization("Admin");

        g.MapDelete("/old", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var old = await Old(db).ToListAsync(ct);
            db.Checklists.RemoveRange(old);
            if (old.Count > 0) db.Log(user, Onboarding.TemplateEntityType, null, "Gallrad", $"{old.Count} avslutade checklistor togs bort");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { removed = old.Count });
        }).RequireAuthorization("Admin");
    }

    private static IQueryable<Checklist> Old(AppDbContext db)
    {
        var limit = Onboarding.Today.AddYears(-1);
        return db.Checklists.Where(c => c.Date < limit && (c.ClosedAt != null || c.CancelledAt != null));
    }

    private static void SetEndDate(AppDbContext db, ClaimsPrincipal user, Resource r, DateOnly date)
    {
        if (r.EndDate == date) return;
        db.Log(user, "Resurs", r.Id, "Ändrad", $"Resurs {r.Name} ändrades: {ChangeLog.Diff(("Slut", r.EndDate, date))}", resourceId: r.Id);
        r.EndDate = date;
    }

    private static string? TaskError(string? title, string? description, string? link, int offset)
    {
        if (Clean(title) is not { } t) return "Varje uppgift behöver en text.";
        if (t.Length > 200) return "En uppgift får vara högst 200 tecken.";
        if (Clean(description)?.Length > 500) return $"{t}: beskrivningen får vara högst 500 tecken.";
        if (Clean(link) is { } l && !Onboarding.IsLink(l)) return $"{t}: länken ska börja med https:// eller vara en adress i PULS, t.ex. /team.";
        return Math.Abs(offset) > 366 ? $"{t}: dagen får vara högst ett år från datumet." : null;
    }

    // ---------------- Lämna över ----------------

    private static void MapHandover(IEndpointRouteBuilder g)
    {
        g.MapGet("/{id:int}/handovers", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x || x.List.Kind != ChecklistKind.Slutar) return Results.NotFound();
            var list = await Handovers.FindAsync(db, x.List, x.List.Resource!, x.Context, ct);
            // Knapparna följer dagens rättigheter: planerare och admin lämnar över, och bara admin ändrar objekt.
            return Results.Ok(list.Select(h => !x.Access.Planner || (h.Kind == Handovers.Object && !x.Access.Admin) ? h with { Action = null } : h).ToList());
        });

        // Loggraderna nämner aldrig att personen slutar, eftersom alla ser dem.
        g.MapPost("/{id:int}/handovers", async (int id, HandoverRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, CancellationToken ct) =>
        {
            if (await LoadAsync(db, user, id, ct) is not { } x || x.List.Kind != ChecklistKind.Slutar) return Results.NotFound();
            var r = x.List.Resource!;
            if (!x.Access.Planner || (req.Kind == Handovers.Object && !x.Access.Admin)) return Results.Forbid();
            // Bara det som faktiskt är personens går att lämna över.
            var item = (await Handovers.FindAsync(db, x.List, r, x.Context, ct)).FirstOrDefault(h => h.Kind == req.Kind && h.Id == req.Id);
            if (item?.Action is null) return Problem("Det är redan överlämnat.");

            if (item.Action == "Chef")
            {
                if (req.ToUserId is not > 0) return Problem("Välj en ny chef.");
                if (x.Context.Get(req.ToUserId)?.ResourceId == r.Id) return Problem("Välj någon annan än den som slutar.");
                var employee = await db.Resources.FirstAsync(e => e.Id == req.Id, ct);
                if (await ConversationEndpoints.SetManagerAsync(employee, req.ToUserId, db, user, http, alerts) is { } managerError) return Problem(managerError);
                return await OkAsync(db, x.List, x.Viewer, ct);
            }

            Resource? to = null;
            if (req.ToResourceId is { } toId)
            {
                to = await db.Resources.Include(p => p.FocusLinks).FirstOrDefaultAsync(p => p.Id == toId && p.IsActive, ct);
                if (to is null || to.Id == r.Id || Onboarding.HasLeft(to, x.Context.Today)) return Problem("Välj en annan aktiv person.");
            }
            if (to is null && item.Action != "PersonEllerTom") return Problem("Välj vem som tar över.");

            switch (req.Kind)
            {
                case Handovers.Hours:
                    await MoveHoursAsync(db, user, x.List, r, req.Id, to, ct);
                    break;
                case Handovers.Object:
                    var o = await db.Objects.FirstAsync(y => y.Id == req.Id, ct);
                    o.ResponsibleResourceId = to!.Id;
                    db.Log(user, "Objekt", o.Id, "Ändrad", $"{MasterDataEndpoints.TypeName(o.Type)} {o.Name} ändrades: ansvarig: {r.Name} → {to.Name}");
                    break;
                case Handovers.Focus:
                    var area = await db.FocusAreas.Include(f => f.Resources).ThenInclude(l => l.Resource).FirstAsync(f => f.Id == req.Id, ct);
                    var keep = area.Resources.Where(l => l.IsResponsible && l.ResourceId != r.Id && l.ResourceId != to!.Id).Select(l => l.ResourceId).ToList();
                    var people = await db.Resources.Include(p => p.FocusLinks).Where(p => keep.Contains(p.Id)).ToListAsync(ct);
                    var (before, after) = FocusAreas.SetResponsible(db, area, [.. people, to!]);
                    db.Log(user, FocusAreas.EntityType, area.Id, "Ändrad",
                        $"Områdesansvariga för {area.Name}: {string.Join(", ", after)} (tidigare {string.Join(", ", before)})", resourceId: to!.Id);
                    break;
                case Handovers.Assignment:
                    var asg = await db.Assignments.FirstAsync(y => y.Id == req.Id, ct);
                    asg.Responsible = to!.Name;
                    db.Log(user, "Uppdrag", asg.Id, "Ändrad", $"Uppdrag {asg.Name} ändrades: ansvarig: {r.Name} → {to.Name}", assignmentId: asg.Id);
                    break;
                case Handovers.Contact:
                    var contact = await db.ApplicationContacts.Include(y => y.Application).FirstAsync(y => y.Id == req.Id, ct);
                    var toKey = Contacts.Key(to!.Name);
                    // Står den nya personen redan som kontaktperson av samma slag räcker den raden.
                    if ((await db.ApplicationContacts.AsNoTracking().Where(y => y.ApplicationId == contact.ApplicationId && y.Kind == contact.Kind).ToListAsync(ct))
                        .Any(y => Contacts.Key(y.Name) == toKey)) db.ApplicationContacts.Remove(contact);
                    else
                    {
                        contact.Name = to.Name;
                        contact.Email = (await db.Contacts.AsNoTracking().ToListAsync(ct)).FirstOrDefault(y => Contacts.Key(y.Name) == toKey)?.Email;
                    }
                    db.Log(user, "Applikation", contact.ApplicationId, "Ändrad", $"{contact.Application!.Name}: kontaktperson {r.Name} → {to.Name}");
                    break;
                case Handovers.Team:
                    var team = await db.Teams.FirstAsync(y => y.Id == req.Id, ct);
                    team.Lead = to!.Name;
                    // Utan konto hittas teamledaren via namnet när kontot skapas.
                    team.LeadUserId = x.Context.Accounts.Where(y => y.ResourceId == to.Id).Select(y => (int?)y.Id).FirstOrDefault();
                    db.Log(user, "Team", team.Id, "Ändrad", $"Team {team.Name}: teamledare {r.Name} → {to.Name}");
                    break;
            }
            await db.SaveChangesAsync(ct);
            return await OkAsync(db, x.List, x.Viewer, ct);
        });
    }

    /// <summary>Flyttar timmarna efter sista dagen till en kollega på samma uppdrag, eller tillbaka till Att fördela.</summary>
    private static async Task MoveHoursAsync(AppDbContext db, ClaimsPrincipal user, Checklist c, Resource r, int allocationId, Resource? to,
        CancellationToken ct)
    {
        var src = await db.Allocations.Include(a => a.Months).Include(a => a.Assignment).FirstAsync(a => a.Id == allocationId, ct);
        Allocation? target = null;
        if (to is not null)
        {
            target = await db.Allocations.Include(a => a.Months).FirstOrDefaultAsync(a => a.ResourceId == to.Id && a.AssignmentId == src.AssignmentId, ct);
            if (target is null)
            {
                target = new Allocation { ResourceId = to.Id, AssignmentId = src.AssignmentId };
                db.Allocations.Add(target);
            }
        }
        var total = 0;
        var months = new List<string>();
        foreach (var m in src.Months.Where(m => m.Hours > 0 && Handovers.IsAfter(m.Year, m.Month, c.Date)).OrderBy(m => m.Year).ThenBy(m => m.Month))
        {
            if (target is not null)
            {
                var cell = target.Months.FirstOrDefault(y => y.Year == m.Year && y.Month == m.Month);
                if (cell is null) target.Months.Add(cell = new AllocationMonth { Year = m.Year, Month = m.Month });
                cell.Hours += m.Hours;
                cell.UpdatedAt = DateTime.UtcNow;
                cell.UpdatedBy = user.DisplayName();
            }
            total += m.Hours;
            months.Add($"{ChangeLog.MonthNames[m.Month - 1]} {m.Year}");
            m.Hours = 0;
            m.UpdatedAt = DateTime.UtcNow;
            m.UpdatedBy = user.DisplayName();
        }
        db.Log(user, "Allokering", src.Id, "Omplanerad", $"{r.Name}: {src.Assignment!.Name} {total} h ({string.Join(", ", months)}) " +
            (to is null ? "lades tillbaka i Att fördela" : $"flyttades till {to.Name}"), resourceId: r.Id, assignmentId: src.AssignmentId);
    }

    // ---------------- Mallar ----------------

    private static ChecklistTemplateDto ToDto(ChecklistTemplate t) => new(t.Id, t.Kind, t.ResourceType, t.Name, t.IsActive,
        t.Tasks.OrderBy(x => x.SortOrder).ThenBy(x => x.Id)
            .Select(x => new ChecklistTemplateTaskDto(x.Id, x.Title, x.Description, x.Role, x.OffsetDays, x.Link, x.CheckKey)).ToList());

    private static void MapTemplates(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/checklist-templates").RequireAuthorization("Admin");

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) => Results.Ok(new
        {
            templates = (await db.ChecklistTemplates.AsNoTracking().Include(t => t.Tasks).OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToListAsync(ct))
                .Select(ToDto).ToList(),
            checks = Onboarding.Checks.Select(c => new { key = c.Key, kind = c.Kind, title = c.Title, role = c.Role, offsetDays = c.Offset }).ToList(),
        }));

        g.MapPost("/", async (ChecklistTemplateRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var t = new ChecklistTemplate { SortOrder = (await db.ChecklistTemplates.MaxAsync(x => (int?)x.SortOrder, ct) ?? 0) + 1 };
            if (await ApplyAsync(db, t, req, ct) is { } error) return Problem(error);
            db.ChecklistTemplates.Add(t);
            db.Log(user, Onboarding.TemplateEntityType, null, "Skapad", $"Checklistmallen {t.Name} skapades ({t.Tasks.Count} uppgifter)");
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(t));
        });

        // Ändrar bara nya checklistor: uppgifterna kopieras när en checklista startas.
        g.MapPut("/{id:int}", async (int id, ChecklistTemplateRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var t = await db.ChecklistTemplates.Include(x => x.Tasks).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (t is null) return Results.NotFound();
            if (await ApplyAsync(db, t, req, ct) is { } error) return Problem(error);
            db.Log(user, Onboarding.TemplateEntityType, t.Id, "Ändrad", $"Checklistmallen {t.Name} ändrades ({t.Tasks.Count} uppgifter)");
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(t));
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var t = await db.ChecklistTemplates.FindAsync([id], ct);
            if (t is null) return Results.NotFound();
            if (await db.ChecklistTemplates.CountAsync(x => x.Kind == t.Kind, ct) <= 1)
                return Problem($"Det måste finnas minst en mall för {Onboarding.KindText(t.Kind)}.");
            db.ChecklistTemplates.Remove(t);
            db.Log(user, Onboarding.TemplateEntityType, id, "Borttagen", $"Checklistmallen {t.Name} togs bort");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static async Task<string?> ApplyAsync(AppDbContext db, ChecklistTemplate t, ChecklistTemplateRequest req, CancellationToken ct)
    {
        if (Clean(req.Name) is not { } name || name.Length > 80) return "Mallen behöver ett namn (högst 80 tecken).";
        if (await db.ChecklistTemplates.AnyAsync(x => x.Name == name && x.Id != t.Id, ct)) return $"Det finns redan en mall som heter {name}.";
        if (t.Id != 0 && req.Kind != t.Kind) return "Typen går inte att byta. Skapa en ny mall i stället.";
        var tasks = req.Tasks ?? [];
        if (tasks.Count > 60) return "Högst 60 uppgifter i en mall.";
        foreach (var x in tasks)
        {
            if (TaskError(x.Title, x.Description, x.Link, x.OffsetDays) is { } error) return error;
            if (x.CheckKey is { } key && !Onboarding.Checks.Any(c => c.Key == key && c.Kind == req.Kind)) return $"{x.Title}: kontrollen finns inte för den här typen.";
        }
        if (tasks.Where(x => x.CheckKey != null).GroupBy(x => x.CheckKey).Any(x => x.Count() > 1)) return "Samma kontroll kan bara vara med en gång.";
        t.Kind = req.Kind;
        t.ResourceType = req.ResourceType;
        t.Name = name;
        t.IsActive = req.IsActive ?? t.IsActive;
        var keep = tasks.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
        foreach (var gone in t.Tasks.Where(x => !keep.Contains(x.Id)).ToList()) t.Tasks.Remove(gone);
        for (var i = 0; i < tasks.Count; i++)
        {
            var x = tasks[i];
            var entity = x.Id is { } id ? t.Tasks.FirstOrDefault(y => y.Id == id) : null;
            if (entity is null) t.Tasks.Add(entity = new ChecklistTemplateTask());
            entity.Title = x.Title.Trim();
            entity.Description = Clean(x.Description);
            entity.Role = x.Role;
            entity.OffsetDays = x.OffsetDays;
            entity.Link = Clean(x.Link);
            entity.CheckKey = x.CheckKey;
            entity.SortOrder = i + 1;
        }
        return null;
    }
}
