using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// En kontaktperson från formuläret. HasSubstitute är kryssrutan "Har ersättare": false tar bort ersättaren,
/// true kräver SubstituteId. Saknas HasSubstitute gäller SubstituteId som det skickas.
/// Roles är rollerna var för sig (v1.37.3). Skickas Roles används de i stället för Role.
/// </summary>
public record ContactRequest(string? Name, string? Role = null, string? Organization = null, string? Email = null,
    string? Phone = null, bool? HasSubstitute = null, int? SubstituteId = null, List<string>? Roles = null);

/// <summary>Lägg till flera namn på en gång (de som används i systemet men saknas i registret).</summary>
public record ContactBulkRequest(List<string>? Names);

/// <summary>Message: text till användaren, t.ex. att namnet ändrades där kontaktpersonen används.</summary>
public record ContactSavedDto(ContactDto Contact, int Renamed = 0, string? Message = null);

public record ContactBulkResultDto(int Added, List<string> Names);

/// <summary>Kontaktregistret: /api/contacts (v1.14). Läsning som övriga läs-API:er, ändringar för planerare och admin.</summary>
public static class ContactEndpoints
{
    public static void MapContactEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/contacts");

        g.MapGet("/", async (AppDbContext db) => await ListAsync(db));

        g.MapGet("/usage", async (AppDbContext db, CancellationToken ct) => await Contacts.UsageAsync(db, ct))
            .RequireAuthorization("Planner");

        g.MapPost("/", async (ContactRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var all = await db.Contacts.ToListAsync();
            var contact = new Contact();
            if (Apply(contact, req, all) is { } error) return error;
            db.Contacts.Add(contact);
            await db.SaveChangesAsync();
            var sub = all.FirstOrDefault(c => c.Id == contact.SubstituteId);
            db.Log(user, Contacts.EntityType, contact.Id, "Skapad",
                $"Kontaktpersonen {contact.Name} lades till" + (sub is null ? "" : $" med ersättaren {sub.Name}"));
            await db.SaveChangesAsync();
            return Results.Ok(new ContactSavedDto(ContactDto.From(contact)));
        }).RequireAuthorization("Planner");

        g.MapPut("/{id:int}", async (int id, ContactRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var all = await db.Contacts.ToListAsync();
            var contact = all.FirstOrDefault(c => c.Id == id);
            if (contact is null) return Results.NotFound();
            string? NameOf(int? cid) => cid is { } x ? all.FirstOrDefault(c => c.Id == x)?.Name : null;
            var (oldName, oldSub) = (contact.Name, NameOf(contact.SubstituteId));
            var before = (contact.Role, contact.Organization, contact.Email, contact.Phone);
            if (Apply(contact, req, all) is { } error) return error;

            var renamed = oldName != contact.Name ? await Contacts.RenameUsesAsync(db, oldName, contact.Name) : 0;
            var diff = ChangeLog.Diff(("Namn", oldName, contact.Name), ("Roller", before.Role, contact.Role),
                ("Organisation", before.Organization, contact.Organization), ("E-post", before.Email, contact.Email),
                ("Telefon", before.Phone, contact.Phone), ("Ersättare", oldSub, NameOf(contact.SubstituteId)));
            if (renamed > 0) diff += $" (namnet ändrades på {Contacts.Places(renamed)} där kontaktpersonen används)";
            if (diff.Length > 0)
                db.Log(user, Contacts.EntityType, contact.Id, "Ändrad", $"Kontaktpersonen {contact.Name} ändrades: {diff}");
            await db.SaveChangesAsync();
            return Results.Ok(new ContactSavedDto(ContactDto.From(contact), renamed,
                renamed > 0 ? $"Kontaktpersonen sparades. Namnet ändrades också på {Contacts.Places(renamed)} där den används." : null));
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var all = await db.Contacts.ToListAsync();
            var contact = all.FirstOrDefault(c => c.Id == id);
            if (contact is null) return Results.NotFound();
            // De som hade personen som ersättare får ingen ersättare.
            var replaced = all.Where(c => c.SubstituteId == id).ToList();
            foreach (var c in replaced) c.SubstituteId = null;
            db.Contacts.Remove(contact);
            db.Log(user, Contacts.EntityType, id, "Borttagen", $"Kontaktpersonen {contact.Name} togs bort" +
                (replaced.Count == 0 ? "" : $". {Contacts.ListText(replaced.Select(c => c.Name))} har inte längre någon ersättare"));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");

        // Lägg till namn som används i systemet men saknas i registret. Namn som redan finns hoppas över.
        g.MapPost("/bulk", async (ContactBulkRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var names = (req.Names ?? []).Select(ApplicationViews.Clean).OfType<string>()
                .DistinctBy(Contacts.Key).ToList();
            if (names.Count > Contacts.MaxBulk) return Results.Problem($"Högst {Contacts.MaxBulk} namn på en gång.", statusCode: 400);
            if (names.FirstOrDefault(n => n.Length > Contacts.NameMaxLength) is { } tooLong)
                return Results.Problem($"Namnet {tooLong[..20]}… är för långt (högst {Contacts.NameMaxLength} tecken).", statusCode: 400);
            var existing = (await db.Contacts.Select(c => c.Name).ToListAsync()).Select(Contacts.Key).ToHashSet();
            var added = names.Where(n => !existing.Contains(Contacts.Key(n))).Order(ApplicationViews.Swedish).ToList();
            foreach (var n in added) db.Contacts.Add(new Contact { Name = n });
            if (added.Count > 0)
                db.Log(user, Contacts.EntityType, null, "Skapad", added.Count == 1
                    ? $"Kontaktpersonen {added[0]} lades till"
                    : $"{added.Count} kontaktpersoner lades till: {string.Join(", ", added)}");
            await db.SaveChangesAsync();
            return Results.Ok(new ContactBulkResultDto(added.Count, added));
        }).RequireAuthorization("Planner");
    }

    public static async Task<List<ContactDto>> ListAsync(AppDbContext db, CancellationToken ct = default) =>
        (await db.Contacts.AsNoTracking().ToListAsync(ct))
        .OrderBy(c => c.Name, ApplicationViews.Swedish).Select(ContactDto.From).ToList();

    /// <summary>Kontrollerar formulärets värden och sätter dem på kontaktpersonen. Returnerar ett fel eller null.</summary>
    private static IResult? Apply(Contact contact, ContactRequest req, List<Contact> all)
    {
        static IResult Bad(string msg, int status = 400) => Results.Problem(msg, statusCode: status);

        var role = req.Roles is null ? req.Role : Contacts.JoinRoles(req.Roles);
        var (error, v) = Contacts.Clean(req.Name, role, req.Organization, req.Email, req.Phone);
        if (error is not null) return Bad(error);
        if (all.Any(c => c.Id != contact.Id && Contacts.Key(c.Name) == Contacts.Key(v!.Name)))
            return Bad($"Det finns redan en kontaktperson som heter {v!.Name}.", 409);

        int? substituteId = req.HasSubstitute switch
        {
            false => null,
            true when req.SubstituteId is null or 0 => -1,
            _ => req.SubstituteId is 0 ? null : req.SubstituteId,
        };
        if (substituteId == -1) return Bad("Välj ersättaren, eller ta bort kryssrutan Har ersättare.");
        // Namnet behövs i felmeddelandet om ersättarna går i ring.
        var self = new Contact { Id = contact.Id, Name = v!.Name, SubstituteId = substituteId };
        var byId = all.Where(c => c.Id != contact.Id).Append(self).ToDictionary(c => c.Id);
        if (Contacts.SubstituteError(self, substituteId, byId) is { } subError) return Bad(subError);

        contact.Name = v.Name;
        contact.Role = v.Role;
        contact.Organization = v.Organization;
        contact.Email = v.Email;
        contact.Phone = v.Phone;
        contact.SubstituteId = substituteId;
        return null;
    }
}
