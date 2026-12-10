using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Fokusområden: /api/focus-areas (v1.17). Läsning som övriga läs-API:er. Admin lägger till, ändrar, sorterar och tar
/// bort områden. Planerare och admin utser områdesansvariga. Personerna väljer sina fokusområden på sin sida.
/// </summary>
public static class FocusAreaEndpoints
{
    public static void MapFocusAreaEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/focus-areas");

        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
            await FocusAreas.ListAsync(db, PageEndpoints.IsPlanner(user), ct));

        g.MapPost("/", async (FocusAreaRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var areas = await db.FocusAreas.ToListAsync();
            if (Validate(req.Name, req.Description, areas, null, out var name, out var description) is { } error) return error;
            var area = new FocusArea
            {
                Name = name!, Slug = FocusAreas.SlugFor(name!, areas), Description = description, IsActive = req.IsActive ?? true,
                SortOrder = areas.Count == 0 ? 1 : areas.Max(a => a.SortOrder) + 1,
            };
            db.FocusAreas.Add(area);
            await db.SaveChangesAsync();
            db.Log(user, FocusAreas.EntityType, area.Id, "Skapad", $"Fokusområdet {area.Name} lades till");
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, area.Id));
        }).RequireAuthorization("Admin");

        // Förslagen (FocusAreas.Suggested) som saknas läggs till sist i listan.
        g.MapPost("/suggested", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            var areas = await db.FocusAreas.ToListAsync();
            var order = areas.Count == 0 ? 0 : areas.Max(a => a.SortOrder);
            var added = new List<FocusArea>();
            foreach (var (name, description) in FocusAreas.Suggested.Where(s => !areas.Any(a => FocusAreas.SameName(a.Name, s.Name))))
            {
                var area = new FocusArea
                {
                    Name = name, Slug = FocusAreas.SlugFor(name, [.. areas, .. added]), Description = description, SortOrder = ++order,
                };
                added.Add(area);
            }
            if (added.Count > 0)
            {
                db.FocusAreas.AddRange(added);
                db.Log(user, FocusAreas.EntityType, null, "Skapad",
                    $"Fokusområdena lades till: {string.Join(", ", added.Select(a => a.Name))}");
                await db.SaveChangesAsync();
            }
            return Results.Ok(await FocusAreas.ListAsync(db, true));
        }).RequireAuthorization("Admin");

        g.MapPut("/{id:int}", async (int id, FocusAreaRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var areas = await db.FocusAreas.ToListAsync();
            if (areas.FirstOrDefault(a => a.Id == id) is not { } area) return Results.NotFound();
            if (Validate(req.Name ?? area.Name, req.Description ?? area.Description ?? "", areas, area, out var name,
                    out var description) is { } error) return error;
            var diff = ChangeLog.Diff(("Namn", area.Name, name), ("Beskrivning", area.Description, description),
                ("Aktivt", area.IsActive, req.IsActive ?? area.IsActive));
            if (name != area.Name) area.Slug = FocusAreas.SlugFor(name!, areas.Where(a => a != area));
            area.Name = name!;
            area.Description = description;
            area.IsActive = req.IsActive ?? area.IsActive;
            if (diff.Length > 0) db.Log(user, FocusAreas.EntityType, id, "Ändrad", $"Fokusområdet {area.Name} ändrades: {diff}");
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, id));
        }).RequireAuthorization("Admin");

        // Ordningen i listan, på personsidorna och i filtret.
        g.MapPut("/order", async (FocusAreaOrderRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var areas = await db.FocusAreas.ToListAsync();
            var ids = (req.Ids ?? []).Distinct().ToList();
            if (ids.Count != areas.Count || ids.Any(id => areas.All(a => a.Id != id)))
                return Bad("Skicka med alla fokusområden i den nya ordningen.");
            var changed = false;
            for (var i = 0; i < ids.Count; i++)
            {
                var area = areas.First(a => a.Id == ids[i]);
                if (area.SortOrder != i + 1) changed = true;
                area.SortOrder = i + 1;
            }
            if (changed)
                db.Log(user, FocusAreas.EntityType, null, "Ändrad",
                    $"Fokusområdena sorterades: {string.Join(", ", ids.Select(id => areas.First(a => a.Id == id).Name))}");
            await db.SaveChangesAsync();
            return Results.Ok(await FocusAreas.ListAsync(db, true));
        }).RequireAuthorization("Admin");

        // Områdesansvariga: ersätter listan. Den som inte längre är ansvarig behåller området som fokusområde.
        g.MapPut("/{id:int}/responsible", async (int id, FocusResponsibleRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var area = await db.FocusAreas.Include(a => a.Resources).ThenInclude(l => l.Resource)
                .FirstOrDefaultAsync(a => a.Id == id);
            if (area is null) return Results.NotFound();
            var ids = (req.ResourceIds ?? []).Distinct().ToList();
            var people = await db.Resources.Include(r => r.FocusLinks).Where(r => ids.Contains(r.Id)).ToListAsync();
            if (people.Count != ids.Count) return Bad("En av personerna finns inte.");
            var (before, after) = FocusAreas.SetResponsible(db, area, people);
            if (!before.SequenceEqual(after))
                db.Log(user, FocusAreas.EntityType, id, "Ändrad", $"Områdesansvariga för {area.Name}: " +
                    (after.Count == 0 ? "ingen" : string.Join(", ", after)) + (before.Count == 0 ? "" : $" (tidigare {string.Join(", ", before)})"),
                    resourceId: ids.Count == 1 ? ids[0] : null);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, id));
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var area = await db.FocusAreas.Include(a => a.Resources).FirstOrDefaultAsync(a => a.Id == id);
            if (area is null) return Results.NotFound();
            var n = area.Resources.Count;
            db.FocusAreas.Remove(area);
            db.Log(user, FocusAreas.EntityType, id, "Borttagen",
                $"Fokusområdet {area.Name} togs bort" + (n > 0 ? $" från {FocusAreas.People(n)}" : ""));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Admin");
    }

    private static IResult Bad(string message, int status = 400) => Results.Problem(message, statusCode: status);

    private static IResult? Validate(string? rawName, string? rawDescription, List<FocusArea> areas, FocusArea? self,
        out string? name, out string? description)
    {
        name = FocusAreas.CleanName(rawName);
        description = FocusAreas.CleanDescription(rawDescription);
        if (name is null) return Bad("Fokusområdet måste ha ett namn.");
        if (name.Length > FocusAreas.NameMaxLength) return Bad($"Namnet får vara högst {FocusAreas.NameMaxLength} tecken.");
        if (description?.Length > FocusAreas.DescriptionMaxLength)
            return Bad($"Beskrivningen får vara högst {FocusAreas.DescriptionMaxLength} tecken.");
        var n = name;
        if (areas.FirstOrDefault(a => a != self && FocusAreas.SameName(a.Name, n)) is { } other)
            return Bad($"Det finns redan ett fokusområde som heter {other.Name}.", 409);
        return null;
    }

    private static async Task<FocusAreaDto?> DtoAsync(AppDbContext db, int id) =>
        (await FocusAreas.ListAsync(db, true)).FirstOrDefault(a => a.Id == id);
}
