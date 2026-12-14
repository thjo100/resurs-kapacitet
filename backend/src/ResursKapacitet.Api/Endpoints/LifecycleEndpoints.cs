using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>En applikation som använder tekniken. AssignmentIds: öppna uppgraderingsuppdrag som applikationen hör till.</summary>
public record LifecycleAppDto(int Id, string Name, string Slug, int? TeamId, int? ObjectId, List<int> AssignmentIds);

public record LifecycleAssignmentDto(
    int Id, string Name, AssignmentStatus Status, int? ObjectId, int EstimatedHours, List<int> ApplicationIds);

/// <summary>
/// Ett tekniskt val som behöver uppgraderas (v1.9). Assignments: öppna uppgraderingsuppdrag för värdet.
/// Targets: aktuella värden i samma fält att uppgradera till, SuggestedTarget det som föreslås.
/// </summary>
public record LifecycleRowDto(
    int OptionId, int FieldId, string FieldName, string Value, string Label, OptionLifecycle Lifecycle,
    DateOnly? SupportEndsOn, string Text, List<LifecycleAppDto> Applications, List<LifecycleAssignmentDto> Assignments,
    List<string> Targets, string? SuggestedTarget, string? EolRef = null);

public record LifecycleOverviewDto(List<LifecycleRowDto> Rows, int ActiveApplications);

public record UpgradeItemRequest(string? Name, List<int>? ApplicationIds, int? ObjectId, int? EstimatedHours);

/// <summary>
/// Skapa uppgraderingsuppdrag. Place: "top" (överst i backloggen) eller "bottom" (sist, standard).
/// LinkAssignmentId och LinkApplicationIds kopplar applikationer till ett uppdrag som redan finns i stället.
/// </summary>
public record UpgradeRequest(
    int OptionId, string? Target, string? Requester, string? Place, List<UpgradeItemRequest>? Items,
    int? LinkAssignmentId = null, List<int>? LinkApplicationIds = null);

public record UpgradeResultDto(List<AssignmentDto> Created, int? LinkedAssignmentId, List<int> LinkedApplicationIds);

public record UpgradeUndoRequest(List<int>? AssignmentIds, int? LinkAssignmentId = null, List<int>? LinkApplicationIds = null);

/// <summary>Livscykel och uppgraderingsuppdrag (v1.9): /api/applications/lifecycle och /api/applications/upgrades.</summary>
public static class LifecycleEndpoints
{
    public const int MaxItems = 50;

    public static void MapLifecycleEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications");

        // Teknik som behöver uppgraderas, för översikten, applikationssidan och dialogen. Bara aktiva applikationer.
        g.MapGet("/lifecycle", async (int? teamId, int? applicationId, AppDbContext db) =>
        {
            var uses = await LifecycleUses.FindAsync(db, teamId, applicationId);
            var optionIds = uses.Select(u => u.Option.Id).ToList();
            var assignments = await db.Assignments.AsNoTracking().Include(a => a.Applications)
                .Where(a => a.UpgradeOptionId != null && optionIds.Contains(a.UpgradeOptionId.Value) && a.Status != AssignmentStatus.Klar)
                .OrderBy(a => a.Priority).ToListAsync();
            var fieldIds = uses.Select(u => u.Option.FieldId).Distinct().ToList();
            var allOptions = await db.ApplicationFieldOptions.AsNoTracking().Where(o => fieldIds.Contains(o.FieldId)).ToListAsync();
            var today = Lifecycles.Today;

            var rows = uses.Select(u =>
            {
                var own = assignments.Where(a => a.UpgradeOptionId == u.Option.Id).ToList();
                var (targets, suggested) = LifecycleUses.Targets(u.Option, allOptions.Where(o => o.FieldId == u.Option.FieldId));
                return new LifecycleRowDto(u.Option.Id, u.Option.FieldId, u.Option.Field!.Name, u.Option.Value,
                    Lifecycles.Label(u.Option), u.Effective, u.Option.SupportEndsOn,
                    Lifecycles.Describe(u.Effective, u.Option.SupportEndsOn, today),
                    u.Apps.Select(a => new LifecycleAppDto(a.Id, a.Name, a.Slug ?? "", a.TeamId, a.ObjectId,
                        own.Where(x => x.Applications.Any(l => l.ApplicationId == a.Id)).Select(x => x.Id).ToList())).ToList(),
                    own.Select(a => new LifecycleAssignmentDto(a.Id, a.Name, a.Status, a.ObjectId, a.EstimatedHours,
                        a.Applications.Select(l => l.ApplicationId).ToList())).ToList(),
                    targets, suggested, u.Option.EolPaused ? null : EndOfLifeSync.RefOf(u.Option, u.Option.Field!));
            }).ToList();
            var active = await db.Applications.CountAsync(a => a.IsActive && (teamId == null || a.TeamId == teamId));
            return new LifecycleOverviewDto(rows, active);
        });

        g.MapPost("/upgrades", async (UpgradeRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            static IResult Bad(string msg, int status = 400) => Results.Problem(msg, statusCode: status);

            var option = await db.ApplicationFieldOptions.Include(o => o.Field).FirstOrDefaultAsync(o => o.Id == req.OptionId);
            if (option is null) return Bad("Värdet finns inte längre. Ladda om sidan.", 404);
            var label = Lifecycles.Label(option);
            var target = ApplicationViews.Clean(req.Target);
            if (target is { Length: > ApplicationViews.OptionMaxLength }) return Bad("Värdet att uppgradera till är för långt.");
            // "24" i fältet Node-version blir "Node-version 24", som värdet det uppgraderas från.
            var targetLabel = target is null ? null : Lifecycles.Label(option.Field!.Name, target);
            var requester = ApplicationViews.Clean(req.Requester);
            if (requester is { Length: > 120 }) return Bad("Beställaren får vara högst 120 tecken.");
            var items = req.Items ?? [];
            var linkApps = req.LinkApplicationIds?.Distinct().ToList() ?? [];
            if (items.Count == 0 && linkApps.Count == 0) return Bad("Välj minst ett uppdrag att skapa.");
            if (items.Count > MaxItems) return Bad($"Högst {MaxItems} uppdrag åt gången.");

            var apps = await db.Applications.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
            var objects = await db.Objects.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Name);
            var created = new List<(Assignment Asg, List<int> AppIds)>();
            foreach (var item in items)
            {
                var name = ApplicationViews.Clean(item.Name);
                if (name is null) return Bad("Varje uppdrag behöver ett namn.");
                if (name.Length > 160) return Bad($"Namnet {name[..40]}… är för långt (högst 160 tecken).");
                if (item.EstimatedHours is < 0 or > 1_000_000) return Bad($"{name}: ogiltigt estimat.");
                var ids = item.ApplicationIds?.Distinct().ToList() ?? [];
                if (ids.Any(id => !apps.ContainsKey(id))) return Bad("En av applikationerna finns inte längre. Ladda om sidan.");
                var objectId = item.ObjectId is 0 ? null : item.ObjectId;
                if (objectId is { } oid && !objects.ContainsKey(oid)) return Bad("Objektet finns inte.");
                created.Add((new Assignment
                {
                    Name = name, ObjectId = objectId, EstimatedHours = item.EstimatedHours ?? 0,
                    Status = AssignmentStatus.Backlogg, Requester = requester, UpgradeOptionId = option.Id,
                    Description = target is null ? $"Uppgradering från {label}." : $"Uppgradering från {label} till {targetLabel}.",
                    Applications = ids.Select(id => new ApplicationAssignment { ApplicationId = id }).ToList(),
                }, ids));
            }

            Assignment? linkTo = null;
            if (linkApps.Count > 0)
            {
                if (req.LinkAssignmentId is not { } linkId) return Bad("Ange uppdraget som applikationerna ska kopplas till.");
                linkTo = await db.Assignments.Include(a => a.Applications).FirstOrDefaultAsync(a => a.Id == linkId);
                if (linkTo is null) return Bad("Uppdraget finns inte längre. Ladda om sidan.", 404);
                if (linkTo.Status == AssignmentStatus.Klar) return Bad($"{linkTo.Name} är klart och kan inte få fler applikationer.");
                if (linkApps.Any(id => !apps.ContainsKey(id))) return Bad("En av applikationerna finns inte längre. Ladda om sidan.");
                linkApps = linkApps.Where(id => linkTo.Applications.All(l => l.ApplicationId != id)).ToList();
                foreach (var id in linkApps) linkTo.Applications.Add(new ApplicationAssignment { ApplicationId = id });
            }

            // Överst: de nya får prioritet 1, 2 … och resten flyttas ner. Sist: efter det som finns.
            var top = string.Equals(req.Place, "top", StringComparison.OrdinalIgnoreCase);
            if (top)
            {
                foreach (var a in await db.Assignments.ToListAsync()) a.Priority += created.Count;
                for (var i = 0; i < created.Count; i++) created[i].Asg.Priority = i + 1;
            }
            else
            {
                var max = await db.Assignments.MaxAsync(x => (int?)x.Priority) ?? 0;
                for (var i = 0; i < created.Count; i++) created[i].Asg.Priority = max + i + 1;
            }
            db.Assignments.AddRange(created.Select(c => c.Asg));
            await db.SaveChangesAsync();

            var to = targetLabel is null ? "" : $" till {targetLabel}";
            foreach (var (a, ids) in created)
            {
                var appText = ids.Count == 0 ? "" : ", " + string.Join(", ", ids.Select(id => apps[id]).Order(ApplicationViews.Swedish));
                db.Log(user, "Uppdrag", a.Id, "Skapad",
                    $"Uppgraderingsuppdrag {a.Name} skapades ({a.EstimatedHours} h, Backlogg{appText}): {label}{to}",
                    assignmentId: a.Id);
            }
            if (linkTo is not null && linkApps.Count > 0)
                db.Log(user, "Uppdrag", linkTo.Id, "Ändrad",
                    $"{string.Join(", ", linkApps.Select(id => apps[id]).Order(ApplicationViews.Swedish))} kopplades till uppdrag {linkTo.Name} (uppgradering av {label})",
                    assignmentId: linkTo.Id);
            await db.SaveChangesAsync();

            return Results.Ok(new UpgradeResultDto(
                created.Select(c => PlanningService.ToDto(c.Asg, 0, 0, [], c.AppIds, label)).ToList(),
                linkTo?.Id, linkApps));
        }).RequireAuthorization("Planner");

        // Ångra direkt efter att uppdragen skapades: tar bort dem och kopplingarna som lades till.
        g.MapPost("/upgrades/undo", async (UpgradeUndoRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var ids = req.AssignmentIds ?? [];
            var remove = await db.Assignments.Where(a => ids.Contains(a.Id) && a.UpgradeOptionId != null).ToListAsync();
            foreach (var a in remove)
            {
                db.Assignments.Remove(a);
                db.Log(user, "Uppdrag", a.Id, "Borttagen", $"Uppgraderingsuppdrag {a.Name} togs bort (ångrat)", assignmentId: a.Id);
            }
            var unlinked = 0;
            if (req.LinkAssignmentId is { } linkId && req.LinkApplicationIds is { Count: > 0 } appIds)
            {
                var links = await db.ApplicationAssignments.Include(l => l.Application)
                    .Where(l => l.AssignmentId == linkId && appIds.Contains(l.ApplicationId)).ToListAsync();
                var asg = await db.Assignments.FindAsync(linkId);
                if (links.Count > 0 && asg is not null)
                {
                    db.ApplicationAssignments.RemoveRange(links);
                    db.Log(user, "Uppdrag", linkId, "Ändrad",
                        $"{string.Join(", ", links.Select(l => l.Application!.Name).Order(ApplicationViews.Swedish))} kopplades bort från uppdrag {asg.Name} (ångrat)",
                        assignmentId: linkId);
                    unlinked = links.Count;
                }
            }
            await db.SaveChangesAsync();
            return Results.Ok(new { Removed = remove.Count, Unlinked = unlinked });
        }).RequireAuthorization("Planner");
    }
}
