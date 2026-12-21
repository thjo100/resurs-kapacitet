using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Kompetenskatalogen: /api/skills (v1.16). Läsning som övriga läs-API:er. Byta namn, sätta kategori och andra
/// stavningar, slå ihop, markera liknande namn som olika och ta bort kräver Planner. Nya kompetenser kommer från personsidorna (och JSON-importen).
/// </summary>
public static class SkillEndpoints
{
    public static void MapSkillEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/skills");

        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
            await SkillCatalog.ListAsync(db, PageEndpoints.IsPlanner(user), ct));

        g.MapPut("/{id:int}", async (int id, SkillRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var catalog = await SkillCatalog.Index.LoadAsync(db);
            if (catalog.ById(id) is not { } skill) return Results.NotFound();
            var (oldName, oldCategory, oldAliases) = (skill.Name, skill.Category, AliasText(skill));

            var (name, key) = (skill.Name, skill.Key);
            if (req.Name is not null)
            {
                if (SkillCatalog.CleanName(req.Name) is not { } n) return Bad("Kompetensen måste ha ett namn.");
                if (n.Length > SkillCatalog.NameMaxLength) return Bad($"Namnet får vara högst {SkillCatalog.NameMaxLength} tecken.");
                key = SkillCatalog.Key(n);
                if (catalog.Owner(key) is { } other && other != skill)
                    return Bad(other.Key == key
                        ? $"Det finns redan en kompetens som heter {other.Name}. Slå ihop dem i stället."
                        : $"{n} är en annan stavning av {other.Name}. Slå ihop dem i stället.", 409);
                name = n;
            }
            var category = skill.Category;
            if (req.Category is not null)
            {
                category = SkillCatalog.CleanCategory(req.Category, out var categoryError);
                if (categoryError is not null) return Bad(categoryError);
            }
            // Utan nya stavningar behålls de gamla, utom den som nu är namnet.
            var (aliasError, aliases) = SkillCatalog.CleanAliases(skill, key,
                req.Aliases ?? skill.Aliases.Select(a => a.Name).ToList(), catalog);
            if (aliasError is not null) return Bad(aliasError, 409);

            // Områdena i kompetensmatrisen (v1.25), samma koppling som under ✎ på ett område.
            var nodeLinks = await db.CompetencyNodeSkills.Where(l => l.SkillId == id).ToListAsync();
            var places = await SkillCatalog.MatrixPlacesAsync(db);
            string? NodeText(IEnumerable<int> ids) => ids.Any()
                ? string.Join(", ", ids.Select(i => places.GetValueOrDefault(i)).OfType<SkillNodeDto>().OrderBy(n => n.Order)
                    .Select(n => string.Join(" › ", n.Path)))
                : null;
            var oldNodes = NodeText(nodeLinks.Select(l => l.NodeId));
            if (req.NodeIds is not null)
            {
                var nodeIds = req.NodeIds.Distinct().ToList();
                if (nodeIds.Any(n => !places.ContainsKey(n))) return Bad("Området finns inte i kompetensmatrisen.");
                foreach (var l in nodeLinks.Where(l => !nodeIds.Contains(l.NodeId))) db.CompetencyNodeSkills.Remove(l);
                foreach (var n in nodeIds.Where(n => nodeLinks.All(l => l.NodeId != n)))
                    db.CompetencyNodeSkills.Add(new CompetencyNodeSkill { NodeId = n, SkillId = id });
            }
            var newNodes = req.NodeIds is null ? oldNodes : NodeText(req.NodeIds.Distinct());

            skill.Name = name;
            skill.Key = key;
            skill.Category = category;
            SkillCatalog.SetAliases(db, skill, aliases);

            var renamed = 0;
            if (name != oldName)
            {
                // Texten på personerna har katalogens namn.
                var resources = await WithSkillAsync(db, id);
                foreach (var r in resources) SkillCatalog.RewriteText(r);
                renamed = resources.Count;
            }
            var diff = ChangeLog.Diff(("Namn", oldName, name), ("Kategori", oldCategory, category),
                ("Andra stavningar", oldAliases, AliasText(skill)), ("Område i kompetensmatrisen", oldNodes, newNodes));
            if (diff.Length > 0)
                db.Log(user, SkillCatalog.EntityType, id, "Ändrad", $"Kompetensen {name} ändrades: {diff}" +
                    (renamed > 0 ? $" (namnet ändrades för {SkillCatalog.People(renamed)})" : ""));
            await db.SaveChangesAsync();
            await SkillCatalog.PruneAsync(db);
            var dto = (await SkillCatalog.ListAsync(db, true)).FirstOrDefault(s => s.Id == id);
            return Results.Ok(new SkillSavedDto(dto, renamed, renamed > 0
                ? $"Kompetensen sparades. Namnet ändrades för {SkillCatalog.People(renamed)}."
                : "Kompetensen sparades."));
        }).RequireAuthorization("Planner");

        // Slå ihop: personerna får kompetensen intoId, och namnet och stavningarna sparas som andra stavningar av den.
        g.MapPost("/{id:int}/merge", async (int id, SkillMergeRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (req.IntoId is not { } intoId || intoId == id) return Bad("Välj en annan kompetens att slå ihop med.");
            var catalog = await SkillCatalog.Index.LoadAsync(db);
            if (catalog.ById(id) is not { } from || catalog.ById(intoId) is not { } into) return Results.NotFound();

            var resources = await WithSkillAsync(db, id);
            foreach (var r in resources)
            {
                var link = r.SkillLinks.First(l => l.SkillId == id);
                r.SkillLinks.Remove(link);
                db.ResourceSkills.Remove(link);
                // Den som har båda får en, på den plats som kom först. Annars tar den nya kompetensen den gamlas plats.
                if (r.SkillLinks.FirstOrDefault(l => l.SkillId == intoId) is { } both)
                    both.SortOrder = Math.Min(both.SortOrder, link.SortOrder);
                else
                    r.SkillLinks.Add(new ResourceSkill { ResourceId = r.Id, SkillId = intoId, Skill = into, SortOrder = link.SortOrder });
                var order = 1;
                foreach (var l in r.SkillLinks.OrderBy(l => l.SortOrder)) l.SortOrder = order++;
                SkillCatalog.RewriteText(r);
            }

            foreach (var a in from.Aliases.ToList())
            {
                if (a.Key == into.Key || into.Aliases.Any(x => x.Key == a.Key)) db.SkillAliases.Remove(a);
                else
                {
                    a.SkillId = into.Id;
                    a.Skill = into;
                }
            }
            if (from.Key != into.Key && !into.Aliases.Any(a => a.Key == from.Key))
                into.Aliases.Add(new SkillAlias { Name = from.Name, Key = from.Key });
            into.Category ??= from.Category;
            // Kompetenser som markerats som olika från from är också olika från into.
            var pairs = await db.SkillDistinctPairs
                .Where(p => p.FirstId == id || p.SecondId == id || p.FirstId == intoId || p.SecondId == intoId).ToListAsync();
            var intoOthers = pairs.Where(p => p.FirstId == intoId || p.SecondId == intoId).Select(p => Other(p, intoId)).ToHashSet();
            foreach (var p in pairs.Where(p => p.FirstId == id || p.SecondId == id))
            {
                db.SkillDistinctPairs.Remove(p);
                var other = Other(p, id);
                if (other != intoId && intoOthers.Add(other)) db.SkillDistinctPairs.Add(Pair(intoId, other));
            }
            // Kopplingarna i kompetensmatrisen (v1.19) flyttas till into.
            var nodeLinks = await db.CompetencyNodeSkills.Where(l => l.SkillId == id || l.SkillId == intoId).ToListAsync();
            foreach (var l in nodeLinks.Where(l => l.SkillId == id))
            {
                db.CompetencyNodeSkills.Remove(l);
                if (!nodeLinks.Any(x => x.NodeId == l.NodeId && x.SkillId == intoId))
                    db.CompetencyNodeSkills.Add(new CompetencyNodeSkill { NodeId = l.NodeId, SkillId = intoId });
            }
            // Behoven på uppdragen (v1.37) flyttas till into. Har ett uppdrag båda blir det ett behov, och Måste vinner.
            var needs = await db.AssignmentSkills.Where(l => l.SkillId == id || l.SkillId == intoId).ToListAsync();
            foreach (var l in needs.Where(l => l.SkillId == id))
            {
                db.AssignmentSkills.Remove(l);
                if (needs.FirstOrDefault(x => x.AssignmentId == l.AssignmentId && x.SkillId == intoId) is { } kept)
                    kept.IsRequired |= l.IsRequired;
                else
                    db.AssignmentSkills.Add(new AssignmentSkill { AssignmentId = l.AssignmentId, SkillId = intoId,
                        IsRequired = l.IsRequired, SortOrder = l.SortOrder });
            }
            // Stavningarna har flyttats till into innan from tas bort, så att de inte tas bort med den.
            db.ChangeTracker.DetectChanges();
            db.Skills.Remove(from);

            db.Log(user, SkillCatalog.EntityType, intoId, "Ändrad",
                $"Kompetensen {from.Name} slogs ihop med {into.Name} ({SkillCatalog.People(resources.Count)})");
            await db.SaveChangesAsync();
            var dto = (await SkillCatalog.ListAsync(db, true)).FirstOrDefault(s => s.Id == intoId);
            return Results.Ok(new SkillSavedDto(dto, resources.Count,
                $"{from.Name} slogs ihop med {into.Name}. {Capitalize(SkillCatalog.People(resources.Count))} berördes, och {from.Name} sparades som en annan stavning."));
        }).RequireAuthorization("Planner");

        // Liknande namn som inte är samma, t.ex. Java och JavaScript: paret föreslås inte för sammanslagning (v1.16.1).
        g.MapPost("/{id:int}/distinct", async (int id, SkillDistinctRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (req.OtherId is not { } otherId || otherId == id) return Bad("Välj två olika kompetenser.");
            if (await db.Skills.FindAsync(id) is not { } a || await db.Skills.FindAsync(otherId) is not { } b)
                return Results.NotFound();
            var pair = Pair(id, otherId);
            if (await db.SkillDistinctPairs.FindAsync(pair.FirstId, pair.SecondId) is null)
            {
                db.SkillDistinctPairs.Add(pair);
                db.Log(user, SkillCatalog.EntityType, id, "Ändrad",
                    $"Kompetenserna {a.Name} och {b.Name} markerades som olika och föreslås inte för sammanslagning");
                await db.SaveChangesAsync();
            }
            var dto = (await SkillCatalog.ListAsync(db, true)).FirstOrDefault(s => s.Id == id);
            return Results.Ok(new SkillSavedDto(dto, 0, $"{a.Name} och {b.Name} föreslås inte längre för sammanslagning."));
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}/distinct/{otherId:int}", async (int id, int otherId, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await db.Skills.FindAsync(id) is not { } a || await db.Skills.FindAsync(otherId) is not { } b)
                return Results.NotFound();
            var key = Pair(id, otherId);
            if (await db.SkillDistinctPairs.FindAsync(key.FirstId, key.SecondId) is { } pair)
            {
                db.SkillDistinctPairs.Remove(pair);
                db.Log(user, SkillCatalog.EntityType, id, "Ändrad",
                    $"Kompetenserna {a.Name} och {b.Name} kan föreslås för sammanslagning igen");
                await db.SaveChangesAsync();
            }
            return Results.NoContent();
        }).RequireAuthorization("Planner");

        // Ta bort: kompetensen försvinner från alla personer som har den.
        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var skill = await db.Skills.FindAsync(id);
            if (skill is null) return Results.NotFound();
            var resources = await WithSkillAsync(db, id);
            foreach (var r in resources)
            {
                var link = r.SkillLinks.First(l => l.SkillId == id);
                r.SkillLinks.Remove(link);
                db.ResourceSkills.Remove(link);
                var order = 1;
                foreach (var l in r.SkillLinks.OrderBy(l => l.SortOrder)) l.SortOrder = order++;
                SkillCatalog.RewriteText(r);
            }
            db.Skills.Remove(skill);
            db.Log(user, SkillCatalog.EntityType, id, "Borttagen", $"Kompetensen {skill.Name} togs bort" +
                (resources.Count > 0 ? $" från {SkillCatalog.People(resources.Count)}" : ""));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");
    }

    private static IResult Bad(string message, int status = 400) => Results.Problem(message, statusCode: status);

    private static SkillDistinctPair Pair(int a, int b) => new() { FirstId = Math.Min(a, b), SecondId = Math.Max(a, b) };

    private static int Other(SkillDistinctPair p, int id) => p.FirstId == id ? p.SecondId : p.FirstId;

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string? AliasText(Skill s) =>
        s.Aliases.Count == 0 ? null : string.Join(", ", s.Aliases.Select(a => a.Name).Order(ApplicationViews.Swedish));

    /// <summary>Personerna som har kompetensen, med alla sina kopplingar och kompetenser inlästa.</summary>
    private static Task<List<Resource>> WithSkillAsync(AppDbContext db, int skillId) =>
        db.Resources.Include(r => r.SkillLinks).ThenInclude(l => l.Skill)
            .Where(r => r.SkillLinks.Any(l => l.SkillId == skillId)).ToListAsync();
}
