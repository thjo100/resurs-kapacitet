using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;
using ResursKapacitet.Api.Services.Xlsx;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Kompetensplaner (v1.20): planperioder, personens plan, uppföljning, Mina anteckningar och samordnarens lista.
/// Planerna kräver alltid inloggning. Den som inte får se en plan får 404, så att det inte går att se om den finns.
/// </summary>
public static class CompetencyPlanEndpoints
{
    public static void MapCompetencyPlanEndpoints(this IEndpointRouteBuilder app)
    {
        MapPeriods(app);
        MapPlans(app);
        MapNotes(app);
    }

    private static Task<List<CompetencyNode>> NodesAsync(AppDbContext db) =>
        db.CompetencyNodes.AsNoTracking().ToListAsync();

    private static IResult Problem(string message) => Results.Problem(message, statusCode: 400);

    // ---------------- Planperioder ----------------
    private static void MapPeriods(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/competency/periods");

        g.MapGet("/", async (AppDbContext db) =>
        {
            var today = CompetencyPlans.Today();
            var counts = await db.CompetencyPlans.AsNoTracking().GroupBy(p => p.PeriodId)
                .Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
            var periods = await db.CompetencyPeriods.AsNoTracking().OrderByDescending(p => p.OpensOn).ThenByDescending(p => p.Id)
                .ToListAsync();
            return Results.Ok(periods.Select(p => CompetencyPlans.ToDto(p, today, counts.GetValueOrDefault(p.Id))).ToList());
        }).RequireAuthorization("Utbildning");

        // Planperioden som gäller nu, för den inloggade (t.ex. länken Min kompetensplan). 204 om ingen är öppen.
        g.MapGet("/current", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            var today = CompetencyPlans.Today();
            var period = await CompetencyPlans.CurrentPeriodAsync(db, today);
            if (period is null) return Results.NoContent();
            var own = await CompetencyPlans.OwnResourceIdAsync(db, user);
            var resource = own is { } rid ? await db.Resources.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid) : null;
            var plan = own is { } r2
                ? await db.CompetencyPlans.AsNoTracking().FirstOrDefaultAsync(p => p.ResourceId == r2 && p.PeriodId == period.Id)
                : null;
            return Results.Ok(new
            {
                period = CompetencyPlans.ToDto(period, today),
                inScope = resource is not null && CompetencyPlans.InScope(period, resource),
                status = plan?.Status,
            });
        }).RequireAuthorization();

        g.MapPost("/", async (PlanPeriodRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var p = new CompetencyPeriod();
            if (CompetencyPlans.Apply(p, req, db) is { } error) return Problem(error);
            db.CompetencyPeriods.Add(p);
            await db.SaveChangesAsync();
            db.Log(user, CompetencyPlans.PeriodEntityType, p.Id, "Skapad",
                $"Planperioden {p.Name} skapades ({p.OpensOn:yyyy-MM-dd} – {p.DueOn:yyyy-MM-dd})");
            await db.SaveChangesAsync();
            return Results.Ok(CompetencyPlans.ToDto(p, CompetencyPlans.Today(), 0));
        }).RequireAuthorization("Utbildning");

        g.MapPut("/{id:int}", async (int id, PlanPeriodRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var p = await db.CompetencyPeriods.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var before = new { p.Name, p.OpensOn, p.DueOn, p.RecommendedMoves, p.DefaultFollowUpOn, Closed = p.ClosedAt is not null };
            if (CompetencyPlans.Apply(p, req, db) is { } error) return Problem(error);
            var closed = p.ClosedAt is not null;
            var diff = ChangeLog.Diff(("Namn", before.Name, p.Name), ("Öppnar", before.OpensOn, p.OpensOn),
                ("Sista dag", before.DueOn, p.DueOn), ("Rekommenderat", before.RecommendedMoves, p.RecommendedMoves),
                ("Uppföljning", before.DefaultFollowUpOn, p.DefaultFollowUpOn));
            var summary = closed != before.Closed
                ? $"Planperioden {p.Name} {(closed ? "stängdes" : "öppnades igen")}"
                : $"Planperioden {p.Name} ändrades" + (diff.Length > 0 ? $": {diff}" : "");
            db.Log(user, CompetencyPlans.PeriodEntityType, p.Id, "Ändrad", summary);
            await db.SaveChangesAsync();
            var count = await db.CompetencyPlans.CountAsync(x => x.PeriodId == p.Id);
            return Results.Ok(CompetencyPlans.ToDto(p, CompetencyPlans.Today(), count));
        }).RequireAuthorization("Utbildning");

        // Gallring: innevarande och förra planperioden behålls. Äldre, och perioder utan planer, kan tas bort.
        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var p = await db.CompetencyPeriods.FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var plans = await db.CompetencyPlans.CountAsync(x => x.PeriodId == id);
            var latest = await db.CompetencyPeriods.AsNoTracking().OrderByDescending(x => x.OpensOn).ThenByDescending(x => x.Id)
                .Select(x => x.Id).Take(2).ToListAsync();
            if (plans > 0 && latest.Contains(id))
                return Problem("Innevarande och förra planperioden behålls. Äldre planperioder kan tas bort.");
            // Anteckningar som hör till periodens förflyttningar finns kvar, utan koppling.
            db.CompetencyPeriods.Remove(p);
            db.Log(user, CompetencyPlans.PeriodEntityType, p.Id, "Borttagen",
                $"Planperioden {p.Name} togs bort" + (plans > 0 ? $" med {plans} planer" : ""));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Utbildning");
    }

    // ---------------- Planer ----------------
    private static void MapPlans(IEndpointRouteBuilder app)
    {
        // Samordnarens lista: alla som ingår i planperioden och alla som har en plan i den.
        app.MapGet("/api/competency/plans", async (int? period, AppDbContext db) =>
        {
            var today = CompetencyPlans.Today();
            var periods = await db.CompetencyPeriods.AsNoTracking().OrderByDescending(p => p.OpensOn).ThenByDescending(p => p.Id)
                .ToListAsync();
            var current = period is { } pid ? periods.FirstOrDefault(p => p.Id == pid)
                : await CompetencyPlans.CurrentPeriodAsync(db, today) is { } cur ? periods.First(p => p.Id == cur.Id)
                : periods.FirstOrDefault();
            if (period is not null && current is null) return Results.NotFound();
            var periodDtos = periods.Select(p => CompetencyPlans.ToDto(p, today)).ToList();
            if (current is null) return Results.Ok(new PlanListDto(null, periodDtos, []));

            var plans = await db.CompetencyPlans.AsNoTracking().Include(p => p.Rows).Include(p => p.Wishes).Where(p => p.PeriodId == current.Id).ToListAsync();
            var byResource = plans.ToDictionary(p => p.ResourceId);
            var resources = await db.Resources.AsNoTracking().Include(r => r.Team).ToListAsync();
            var accounts = (await db.Users.AsNoTracking().Where(u => u.IsActive && u.ResourceId != null)
                .Select(u => u.ResourceId!.Value).ToListAsync()).ToHashSet();
            var items = resources.Where(r => CompetencyPlans.InScope(current, r) || byResource.ContainsKey(r.Id))
                .Select(r =>
                {
                    var plan = byResource.GetValueOrDefault(r.Id);
                    var filled = plan?.Rows.Count(CompetencyPlans.IsFilled) ?? 0;
                    var status = plan is null || (plan.Status == CompetencyPlanStatus.Utkast && filled == 0 && plan.Wishes.Count == 0
                                                  && plan.GoalNow is null)
                        ? "EjPaborjad" : plan.Status.ToString();
                    var next = plan?.Rows.Where(x => CompetencyPlans.IsMove(x.Current, x.Target) && x.FollowUpOn is not null
                                                     && x.MoveStatus is not (CompetencyMoveStatus.Klar or CompetencyMoveStatus.Struken))
                        .Min(x => x.FollowUpOn);
                    return new PlanListItemDto(r.Id, r.Name, r.Slug ?? "", r.Team?.Name, plan?.Id, status, filled,
                        plan?.Rows.Count ?? 0, plan is null ? 0 : CompetencyPlans.Moves(plan.Rows), next, plan?.SubmittedAt,
                        plan?.ReviewedAt, plan is not null && CompetencyPlans.ChangedAfterReview(plan), accounts.Contains(r.Id),
                        CompetencyPlans.InScope(current, r), plan is not null && CompetencyPlans.IsReopened(plan),
                        plan is null ? 0 : CompetencyPlans.NewRows(plan));
                })
                .OrderBy(i => i.TeamName ?? "￿", ApplicationViews.Swedish).ThenBy(i => i.Name, ApplicationViews.Swedish).ToList();
            return Results.Ok(new PlanListDto(CompetencyPlans.ToDto(current, today, plans.Count), periodDtos, items));
        }).RequireAuthorization("Utbildning");

        var g = app.MapGroup("/api/people/{key}/competency-plan");

        g.MapGet("/", async (string key, int? period, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: true);
            if (ctx.Result is { } result) return result;
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        g.MapPut("/", async (string key, int? period, CompetencyPlanRequest req, AppDbContext db, SettingsStore store,
            ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: true, write: true);
            if (ctx.Result is { } result) return result;
            var plan = ctx.Plan!;
            var skills = (await db.Skills.AsNoTracking().Select(s => s.Id).ToListAsync()).ToHashSet();
            var apps = (await db.Applications.AsNoTracking().Select(a => a.Id).ToListAsync()).ToHashSet();
            if (CompetencyPlans.Apply(plan, req, ctx.Nodes, db, skills, apps) is { } error) return Problem(error);
            var contentChanged = db.ChangeTracker.HasChanges();
            var reviewChanged = false;
            if (req.ReviewNotesHtml is not null && ctx.Coordinator)
            {
                string? notes;
                try { notes = RichText.Sanitize(req.ReviewNotesHtml); }
                catch (RichText.TooLongException e) { return Problem(e.Message); }
                reviewChanged = notes != plan.ReviewNotesHtml;
                plan.ReviewNotesHtml = notes;
            }
            if (contentChanged)
            {
                plan.UpdatedAt = DateTime.UtcNow;
                plan.UpdatedBy = user.DisplayName();
            }
            if (contentChanged || reviewChanged)
            {
                await db.SaveChangesAsync();
                if (reviewChanged && !contentChanged)
                    db.Log(user, CompetencyPlans.EntityType, plan.Id, "Ändrad",
                        $"Anteckningarna från avstämningen i {plan.Period!.Name} för {ctx.Resource!.Name} ändrades", resourceId: plan.ResourceId);
                else
                    await CompetencyPlans.LogChangeAsync(db, user, plan, ctx.Resource!.Name);
                await db.SaveChangesAsync();
            }
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        // Rader mot en annan roll: lägger till nyckelkompetenserna i ett annat träd, eller tar bort dem (TreeId null).
        g.MapPost("/other-role", async (string key, int? period, PlanOtherRoleRequest req, AppDbContext db, SettingsStore store,
            ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: true, write: true);
            if (ctx.Result is { } result) return result;
            var plan = ctx.Plan!;
            string summary;
            if (req.TreeId is { } treeId)
            {
                var tree = ctx.Nodes.FirstOrDefault(n => n.Id == treeId && n.ParentId is null);
                if (tree is null) return Problem("Trädet finns inte.");
                if (treeId == plan.TreeId) return Problem("Välj ett annat träd än planens eget.");
                if (CompetencyPlans.KeyCompetencies(ctx.Nodes, treeId).Count == 0)
                    return Problem($"Trädet {tree.Title} har inga nyckelkompetenser än.");
                foreach (var row in plan.Rows.Where(r => r.Kind == CompetencyRowKind.AnnanRoll).ToList())
                {
                    plan.Rows.Remove(row);
                    db.CompetencyPlanRows.Remove(row);
                }
                plan.OtherRoleTreeId = treeId;
                summary = $"Rader mot en annan roll lades till i {plan.Period!.Name} för {ctx.Resource!.Name}";
            }
            else
            {
                if (plan.OtherRoleTreeId is null) return Results.Ok(await DtoAsync(db, store, ctx));
                foreach (var row in plan.Rows.Where(r => r.Kind == CompetencyRowKind.AnnanRoll).ToList())
                {
                    plan.Rows.Remove(row);
                    db.CompetencyPlanRows.Remove(row);
                }
                plan.OtherRoleTreeId = null;
                summary = $"Raderna mot en annan roll togs bort i {plan.Period!.Name} för {ctx.Resource!.Name}";
            }
            CompetencyPlans.SyncRows(plan, ctx.Nodes, db);
            plan.UpdatedAt = DateTime.UtcNow;
            plan.UpdatedBy = user.DisplayName();
            db.Log(user, CompetencyPlans.EntityType, plan.Id, "Ändrad", summary, resourceId: plan.ResourceId);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        // Flytta in i trädet (v1.23): samordnaren gör en egen rad till ett område i kompetensmatrisen, eller kopplar den till
        // ett område som finns. Egna rader med samma namn i andra planer i perioder som inte är stängda kopplas också, så att
        // de inte får en rad till för samma område. Planens Senast ändrad rörs inte: det är trädet som ändras.
        g.MapPost("/rows/{rowId:int}/to-tree", async (string key, int rowId, int? period, PlanRowToTreeRequest req,
            AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: false, write: true);
            if (ctx.Result is { } result) return result;
            var plan = ctx.Plan!;
            if (plan.Rows.FirstOrDefault(r => r.Id == rowId) is not { } row) return Results.NotFound();
            if (row.Kind != CompetencyRowKind.Egen) return Problem("Bara egna rader kan flyttas in i trädet.");
            if (row.NodeId is not null && ctx.Nodes.Any(n => n.Id == row.NodeId))
                return Problem("Raden är redan kopplad till ett område i kompetensmatrisen.");

            var nodes = await db.CompetencyNodes.ToListAsync();
            var byId = nodes.ToDictionary(n => n.Id);
            CompetencyNode node;
            if (req.NodeId is { } nodeId)
            {
                if (!byId.TryGetValue(nodeId, out node!)) return Problem("Området finns inte.");
                if (node.ParentId is null) return Problem("Välj ett område, inte ett helt träd.");
            }
            else
            {
                if (req.ParentId is not { } parentId || !byId.TryGetValue(parentId, out var parent))
                    return Problem("Välj var i trädet området ska ligga.");
                var titleKey = SkillCatalog.Key(row.Title);
                if (Competency.Siblings(nodes, parentId).FirstOrDefault(n => SkillCatalog.Key(n.Title) == titleKey) is { } same)
                    return Problem($"Det finns redan ett område som heter {same.Title} under {parent.Title}. Koppla raden till det i stället.");
                if (!Competency.TryParsePriority(req.Priority, out var priority))
                    return Problem("Prioriteten måste vara Hög, Medel, Låg eller Ingen.");
                var isKey = req.IsKeyCompetency ?? false;
                string? type = null;
                if (isKey)
                {
                    var types = Competency.Types(await store.GetAsync());
                    type = Competency.Clean(req.CompetencyType);
                    if (type is null || !types.Contains(type)) return Problem($"Välj kompetenstyp: {string.Join(", ", types)}.");
                }
                node = new CompetencyNode
                {
                    ParentId = parentId, Title = row.Title, Priority = priority, IsKeyCompetency = isKey, CompetencyType = type,
                    SortOrder = Competency.Siblings(nodes, parentId).Select(n => n.SortOrder).DefaultIfEmpty(0).Max() + 1,
                };
                if (Competency.CheckKeyCompetencies([.. nodes, node]) is { } keyError) return Problem(keyError);
                db.CompetencyNodes.Add(node);
                await db.SaveChangesAsync();
                nodes.Add(node);
                byId[node.Id] = node;
                db.Log(user, Competency.EntityType, node.Id, "Skapad",
                    $"Området {Competency.Path(byId, node)} lades till i kompetensmatrisen från en egen rad i en kompetensplan");
            }

            var ownTitle = SkillCatalog.Key(row.Title);
            if (CompetencyPlans.LinkOwnRow(plan, row, node, nodes, db) is { } error) return Problem(error);
            var summary = $"En egen rad i {plan.Period!.Name} kopplades till {Competency.Path(byId, node)} i kompetensmatrisen";
            db.Log(user, CompetencyPlans.EntityType, plan.Id, "Ändrad", $"{summary} för {ctx.Resource!.Name}", resourceId: plan.ResourceId);

            var others = 0;
            var candidates = await db.CompetencyPlans.Include(p => p.Rows).ThenInclude(r => r.FollowUps).Include(p => p.Period).Include(p => p.Resource)
                .Where(p => p.Id != plan.Id && p.Period!.ClosedAt == null
                            && p.Rows.Any(r => r.Kind == CompetencyRowKind.Egen && r.NodeId == null))
                .ToListAsync();
            foreach (var other in candidates)
            {
                var match = other.Rows.FirstOrDefault(r => r.Kind == CompetencyRowKind.Egen && r.NodeId == null && SkillCatalog.Key(r.Title) == ownTitle);
                if (match is null || CompetencyPlans.LinkOwnRow(other, match, node, nodes, db) is not null) continue;
                others++;
                db.Log(user, CompetencyPlans.EntityType, other.Id, "Ändrad",
                    $"En egen rad i {other.Period!.Name} kopplades till {Competency.Path(byId, node)} i kompetensmatrisen för {other.Resource!.Name}",
                    resourceId: other.ResourceId);
            }
            await db.SaveChangesAsync();
            var dto = await CompetencyPlans.ToDtoAsync(db, plan, ctx.Resource, ctx.Access, ctx.IsSelf, ctx.Coordinator, nodes,
                await store.GetAsync());
            return Results.Ok(new PlanRowToTreeResult(dto, Competency.ToDto(node), others));
        }).RequireAuthorization("Kompetensmodell");

        g.MapPost("/submit", async (string key, int? period, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: true, write: true);
            if (ctx.Result is { } result) return result;
            var plan = ctx.Plan!;
            if (plan.Status != CompetencyPlanStatus.Utkast) return Problem("Planen är redan inlämnad.");
            var again = plan.SubmittedAt is not null;
            plan.Status = CompetencyPlanStatus.Inlamnad;
            plan.SubmittedAt = DateTime.UtcNow;
            db.Log(user, CompetencyPlans.EntityType, plan.Id, "Inlämnad",
                ctx.IsSelf ? $"{ctx.Resource!.Name} lämnade in {plan.Period!.Name}{(again ? " igen" : "")}"
                    : $"{plan.Period!.Name} för {ctx.Resource!.Name} lämnades in{(again ? " igen" : "")}", resourceId: plan.ResourceId);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        // Öppna igen (v1.32): en inlämnad plan går tillbaka till Utkast, så att personen kan fylla i det som är nytt och
        // lämna in igen. Inlämningsdatumet ligger kvar, så att rader som kommit in efter det märks som nya.
        // En avstämd plan öppnas inte här: samordnaren ångrar avstämningen först.
        g.MapPost("/reopen", async (string key, int? period, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: false, write: true);
            if (ctx.Result is { } result) return result;
            var plan = ctx.Plan!;
            if (plan.Status == CompetencyPlanStatus.Utkast) return Problem("Planen är inte inlämnad.");
            if (plan.Status == CompetencyPlanStatus.Avstamd) return Problem("Planen är avstämd. Ångra avstämningen först.");
            plan.Status = CompetencyPlanStatus.Utkast;
            plan.ReopenedAt = DateTime.UtcNow;
            db.Log(user, CompetencyPlans.EntityType, plan.Id, "Öppnad igen",
                ctx.IsSelf ? $"{ctx.Resource!.Name} öppnade {plan.Period!.Name} igen"
                    : $"{plan.Period!.Name} för {ctx.Resource!.Name} öppnades igen", resourceId: plan.ResourceId);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        // Samordnaren markerar planen som avstämd efter samtalet (Reviewed false ångrar).
        g.MapPost("/review", async (string key, int? period, PlanReviewRequest req, AppDbContext db, SettingsStore store,
            ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: true, write: true);
            if (ctx.Result is { } result) return result;
            if (!ctx.Coordinator) return Results.NotFound();
            var plan = ctx.Plan!;
            if (req.NotesHtml is not null)
            {
                try { plan.ReviewNotesHtml = RichText.Sanitize(req.NotesHtml); }
                catch (RichText.TooLongException e) { return Problem(e.Message); }
            }
            string summary;
            if (req.Reviewed != false)
            {
                plan.Status = CompetencyPlanStatus.Avstamd;
                plan.SubmittedAt ??= DateTime.UtcNow;
                plan.ReviewedAt = DateTime.UtcNow;
                plan.ReviewedBy = user.DisplayName();
                summary = $"{plan.Period!.Name} för {ctx.Resource!.Name} stämdes av";
            }
            else
            {
                // Var planen öppnad igen när den stämdes av, blir den ett utkast igen (v1.32).
                plan.Status = plan.SubmittedAt is null || plan.ReopenedAt > plan.SubmittedAt
                    ? CompetencyPlanStatus.Utkast : CompetencyPlanStatus.Inlamnad;
                plan.ReviewedAt = null;
                plan.ReviewedBy = null;
                summary = $"Avstämningen av {plan.Period!.Name} för {ctx.Resource!.Name} ångrades";
            }
            db.Log(user, CompetencyPlans.EntityType, plan.Id, "Avstämd", summary, resourceId: plan.ResourceId);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, ctx));
        });

        // Excel-exporten. notes=true tar med Mina anteckningar, men bara när personen själv exporterar.
        app.MapGet("/api/people/{key}/competency-plan.xlsx", async (string key, int? period, bool? notes, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var ctx = await LoadAsync(db, user, key, period, create: false);
            if (ctx.Result is { } result) return result;
            // Samma behörighet som hela planen: planerare (bara önskemålen) får 404.
            if (ctx.Plan is null || ctx.Access is not (PlanAccess.Full or PlanAccess.Read)) return Results.NotFound();
            var settings = await store.GetAsync();
            List<PrivateNote>? own = null;
            if (notes == true && ctx.IsSelf)
                own = await db.PrivateNotes.AsNoTracking().Include(n => n.Row).Where(n => n.ResourceId == ctx.Resource!.Id)
                    .OrderByDescending(n => n.CreatedAt).ToListAsync();
            var bytes = CompetencyPlanXlsx.Build(ctx.Plan, ctx.Resource!, ctx.Nodes, settings, own);
            var fileName = $"{ctx.Plan.Period!.Name} – {ctx.Resource!.Name}.xlsx";
            return Results.File(bytes, CompetencyPlanXlsx.ContentType, fileName);
        });

        // Uppföljningsloggen för en förflyttning (personen själv eller samordnaren).
        app.MapPost("/api/competency/rows/{id:int}/follow-ups", async (int id, PlanFollowUpRequest req, AppDbContext db,
            SettingsStore store, ClaimsPrincipal user) =>
        {
            var row = await db.CompetencyPlanRows.Include(r => r.Plan).ThenInclude(p => p!.Period)
                .Include(r => r.Plan).ThenInclude(p => p!.Resource).FirstOrDefaultAsync(r => r.Id == id);
            if (row is null) return Results.NotFound();
            var (access, _) = await CompetencyPlans.AccessAsync(db, user, row.Plan!.ResourceId);
            if (access != PlanAccess.Full) return Results.NotFound();
            if (row.Plan.Period!.ClosedAt is not null) return Problem("Planperioden är stängd.");
            var text = CompetencyPlans.CleanText(req.Text);
            if (text is null) return Problem("Skriv vad som har hänt.");
            if (text.Length > CompetencyPlans.TextMaxLength) return Problem($"Texten får vara högst {CompetencyPlans.TextMaxLength} tecken.");
            CompetencyMoveStatus? status = null;
            if (!string.IsNullOrWhiteSpace(req.StatusAfter))
            {
                if (!Enum.TryParse<CompetencyMoveStatus>(req.StatusAfter, true, out var s) || !Enum.IsDefined(s))
                    return Problem($"Okänd status: {req.StatusAfter}.");
                status = s;
            }
            var followUp = new CompetencyFollowUp
            {
                RowId = row.Id, Date = req.Date ?? CompetencyPlans.Today(), AuthorName = user.DisplayName(), Text = text,
                StatusAfter = status,
            };
            db.CompetencyFollowUps.Add(followUp);
            if (status is not null) row.MoveStatus = status;
            row.Plan.UpdatedAt = DateTime.UtcNow;
            row.Plan.UpdatedBy = user.DisplayName();
            db.Log(user, CompetencyPlans.EntityType, row.PlanId, "Uppföljning",
                $"Uppföljning i {row.Plan.Period.Name} för {row.Plan.Resource!.Name}", resourceId: row.Plan.ResourceId);
            await db.SaveChangesAsync();
            return Results.Ok(new PlanFollowUpDto(followUp.Id, followUp.Date, followUp.AuthorName, followUp.Text, followUp.StatusAfter));
        });
    }

    private record PlanContext(IResult? Result, Resource? Resource, CompetencyPlan? Plan, List<CompetencyNode> Nodes,
        bool IsSelf, bool Coordinator, PlanAccess Access);

    /// <summary>
    /// Hittar personen, planperioden och planen och kontrollerar behörigheten. Planen skapas när personen själv eller en
    /// samordnare öppnar den i en öppen planperiod. Raderna följer trädet så länge perioden är öppen.
    /// </summary>
    private static async Task<PlanContext> LoadAsync(AppDbContext db, ClaimsPrincipal user, string key, int? periodId,
        bool create, bool write = false)
    {
        var nodes = await NodesAsync(db);
        PlanContext Fail(IResult r) => new(r, null, null, nodes, false, false, PlanAccess.None);

        var resourceId = await Slugs.ResolveAsync(db, Slugs.PersonKind, key);
        if (resourceId is null) return Fail(Results.NotFound());
        var (access, isSelf) = await CompetencyPlans.AccessAsync(db, user, resourceId.Value);
        if (access == PlanAccess.None || (write && access != PlanAccess.Full)) return Fail(Results.NotFound());
        var resource = await db.Resources.AsNoTracking().Include(r => r.Team).FirstOrDefaultAsync(r => r.Id == resourceId);
        if (resource is null) return Fail(Results.NotFound());

        var today = CompetencyPlans.Today();
        CompetencyPeriod? period = periodId is { } pid
            ? await db.CompetencyPeriods.FirstOrDefaultAsync(p => p.Id == pid)
            : await CompetencyPlans.CurrentPeriodAsync(db, today) is { } cur ? await db.CompetencyPeriods.FirstAsync(p => p.Id == cur.Id)
            // Ingen öppen period: visa personens senaste plan, om det finns någon.
            : await db.CompetencyPlans.Where(p => p.ResourceId == resource.Id).OrderByDescending(p => p.Period!.OpensOn)
                .Select(p => p.Period).FirstOrDefaultAsync();
        if (period is null) return Fail(periodId is null ? Results.NoContent() : Results.NotFound());

        var plan = await db.CompetencyPlans.WithDetails().FirstOrDefaultAsync(p => p.ResourceId == resource.Id && p.PeriodId == period.Id);
        // Funktionschefen (v1.28) startar inga planer: utan plan i den öppna perioden visas personens senaste plan.
        if (plan is null && access == PlanAccess.Read && periodId is null &&
            await db.CompetencyPlans.Where(p => p.ResourceId == resource.Id).OrderByDescending(p => p.Period!.OpensOn)
                .Select(p => p.Period).FirstOrDefaultAsync() is { } latest)
        {
            period = await db.CompetencyPeriods.FirstAsync(p => p.Id == latest.Id);
            plan = await db.CompetencyPlans.WithDetails().FirstOrDefaultAsync(p => p.ResourceId == resource.Id && p.PeriodId == period.Id);
        }
        var coordinator = CompetencyPlans.IsCoordinator(user);
        if (plan is null)
        {
            if (access != PlanAccess.Full) return Fail(Results.NotFound());
            if (!create || !CompetencyPlans.IsOpen(period, today) && !(coordinator && period.ClosedAt is null))
                return Fail(Results.NotFound());
            // Personen själv startar planen bara om den ingår i perioden. Samordnaren kan starta en plan åt vem som helst.
            if (!coordinator && !CompetencyPlans.InScope(period, resource))
                return Fail(Results.NotFound());
            plan = await CompetencyPlans.CreateAsync(db, period, resource.Id, nodes, user.DisplayName());
            await db.SaveChangesAsync();
        }
        else if (period.ClosedAt is null && access == PlanAccess.Full)
        {
            CompetencyPlans.SyncRows(plan, nodes, db);
            if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync();
        }
        plan.Period = period;
        if (write && period.ClosedAt is not null) return Fail(Problem("Planperioden är stängd."));
        return new PlanContext(null, resource, plan, nodes, isSelf, coordinator, access);
    }

    private static async Task<CompetencyPlanDto> DtoAsync(AppDbContext db, SettingsStore store, PlanContext ctx) =>
        await CompetencyPlans.ToDtoAsync(db, ctx.Plan!, ctx.Resource!, ctx.Access, ctx.IsSelf, ctx.Coordinator, ctx.Nodes,
            await store.GetAsync());

    // ---------------- Mina anteckningar ----------------
    // Bara den egna resursen. Det finns ingen adress med någon annans id, och inget skrivs i ändringsloggen.
    private static void MapNotes(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/me/notes").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid) return Results.NotFound();
            var notes = await db.PrivateNotes.AsNoTracking().Include(n => n.Row).Where(n => n.ResourceId == rid)
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).ToListAsync();
            return Results.Ok(notes.Select(CompetencyPlans.ToDto).ToList());
        });

        g.MapPost("/", async (PrivateNoteRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid) return Results.NotFound();
            if (await CheckNoteAsync(db, req, rid) is { } error) return Problem(error);
            var note = new PrivateNote { ResourceId = rid, Text = CompetencyPlans.CleanText(req.Text)!, RowId = req.RowId };
            db.PrivateNotes.Add(note);
            await db.SaveChangesAsync();
            await db.Entry(note).Reference(n => n.Row).LoadAsync();
            return Results.Ok(CompetencyPlans.ToDto(note));
        });

        g.MapPut("/{id:int}", async (int id, PrivateNoteRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid) return Results.NotFound();
            var note = await db.PrivateNotes.Include(n => n.Row).FirstOrDefaultAsync(n => n.Id == id && n.ResourceId == rid);
            if (note is null) return Results.NotFound();
            if (await CheckNoteAsync(db, req, rid) is { } error) return Problem(error);
            note.Text = CompetencyPlans.CleanText(req.Text)!;
            note.RowId = req.RowId;
            note.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await db.Entry(note).Reference(n => n.Row).LoadAsync();
            return Results.Ok(CompetencyPlans.ToDto(note));
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid) return Results.NotFound();
            var deleted = await db.PrivateNotes.Where(n => n.Id == id && n.ResourceId == rid).ExecuteDeleteAsync();
            return deleted == 0 ? Results.NotFound() : Results.NoContent();
        });
    }

    private static async Task<string?> CheckNoteAsync(AppDbContext db, PrivateNoteRequest req, int resourceId)
    {
        var text = CompetencyPlans.CleanText(req.Text);
        if (text is null) return "Skriv något i anteckningen.";
        if (text.Length > CompetencyPlans.NoteMaxLength) return $"Anteckningen får vara högst {CompetencyPlans.NoteMaxLength} tecken.";
        if (req.RowId is { } rowId && !await db.CompetencyPlanRows.AnyAsync(r => r.Id == rowId && r.Plan!.ResourceId == resourceId))
            return "Förflyttningen finns inte i din plan.";
        return null;
    }
}
