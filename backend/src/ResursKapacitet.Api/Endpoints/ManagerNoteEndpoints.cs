using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record ManagerNoteRequest(string? Title, string? BodyHtml, ManagerNoteLevel Level, DateOnly StartDate, DateOnly EndDate,
    List<int>? TeamIds, bool RequireAck);

/// <summary>En info som medarbetaren ser. AckAt = när kontot bekräftade, om infon ber om det.</summary>
public record ManagerNoteDto(int Id, string Title, string BodyHtml, ManagerNoteLevel Level, DateOnly StartDate, DateOnly EndDate,
    bool RequireAck, DateTime? AckAt, bool IsCurrent);

/// <summary>Infon som medarbetaren ser: chefens namn, aktuella och tidigare.</summary>
public record ManagerNotesMineDto(string? ManagerName, List<ManagerNoteDto> Current, List<ManagerNoteDto> Past);

/// <summary>En mottagare i chefens vy. HasAccount = personen har ett konto och kan alltså läsa och bekräfta.</summary>
public record ManagerNoteRecipientDto(int ResourceId, string Name, string Slug, long? PhotoVersion, bool HasAccount, DateTime? AckAt,
    DateOnly? AbsentUntil);

/// <summary>En info i chefens vy, med mottagarna och vilka som bekräftat.</summary>
public record ManagerNoteAuthoredDto(int Id, string Title, string BodyHtml, ManagerNoteLevel Level, DateOnly StartDate,
    DateOnly EndDate, List<int> TeamIds, bool RequireAck, string State, int AckCount, int RecipientCount,
    List<ManagerNoteRecipientDto> Recipients, DateTime? LastAckAt, string? LastAckName);

public record ManagerNoteTeamDto(int Id, string Name, int Count);

/// <summary>Chefens vy: egna infon (aktuella, schemalagda och tidigare) och medarbetarna per team.</summary>
/// <summary>Employees (v1.39.1): alla som infon kan gå till, så att Ny info kan visa vilka det är.</summary>
public record ManagerNotesAuthoredDto(List<ManagerNoteAuthoredDto> Notes, int EmployeeCount, List<ManagerNoteTeamDto> Teams,
    List<ManagerNoteEmployeeDto>? Employees = null);

public record ManagerNoteEmployeeDto(int ResourceId, string Name, string Slug, int? TeamId, bool HasAccount);

/// <summary>Info från funktionschefen överst på Översikt (v1.38). Se docs/plan-info-fran-chefen.md.</summary>
public static class ManagerNoteEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    public static void MapManagerNoteEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/info").RequireAuthorization();

        // Medarbetarens info: från chefen på personsidan, som når personens team. Schemalagd info syns inte.
        g.MapGet("/mine", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var viewer = await ManagerNotes.ViewerAsync(db, user.UserId(), ct);
            if (viewer?.Resource is not { ManagerUserId: { } managerId } r) return Results.Ok(new ManagerNotesMineDto(null, [], []));
            var today = ManagerNotes.Today;
            var notes = (await db.ManagerNotes.AsNoTracking()
                    .Where(n => n.AuthorUserId == managerId && n.StartDate <= today).ToListAsync(ct))
                .Where(n => ManagerNotes.Reaches(n, r)).ToList();
            var ids = notes.Select(n => n.Id).ToList();
            var acks = await db.ManagerNoteAcks.AsNoTracking().Where(a => a.UserId == viewer.Value.User.Id && ids.Contains(a.NoteId))
                .ToDictionaryAsync(a => a.NoteId, a => a.AckAt, ct);
            var managerName = await db.Users.AsNoTracking().Where(u => u.Id == managerId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
            ManagerNoteDto Dto(ManagerNote n) => new(n.Id, n.Title, n.BodyHtml, n.Level, n.StartDate, n.EndDate, n.RequireAck,
                acks.TryGetValue(n.Id, out var at) ? at : null, n.EndDate >= today);
            return Results.Ok(new ManagerNotesMineDto(managerName,
                ManagerNotes.Ordered(notes.Where(n => n.EndDate >= today)).Select(Dto).ToList(),
                notes.Where(n => n.EndDate < today).OrderByDescending(n => n.EndDate).ThenByDescending(n => n.Id).Select(Dto).ToList()));
        });

        // Chefens egen info med vilka som bekräftat. Bara chefen som skrev infon ser bekräftelserna.
        g.MapGet("/authored", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var uid = user.UserId()!.Value;
            var employees = await ManagerNotes.EmployeesAsync(db, uid, ct);
            var notes = await db.ManagerNotes.AsNoTracking().Where(n => n.AuthorUserId == uid).ToListAsync(ct);
            var ids = notes.Select(n => n.Id).ToList();
            var acks = await db.ManagerNoteAcks.AsNoTracking().Where(a => ids.Contains(a.NoteId)).ToListAsync(ct);
            var resIds = employees.Select(e => e.Id).ToList();
            var accounts = await db.Users.AsNoTracking().Where(u => u.IsActive && u.ResourceId != null && resIds.Contains(u.ResourceId.Value))
                .Select(u => new { u.Id, ResourceId = u.ResourceId!.Value }).ToListAsync(ct);
            var accountOf = accounts.GroupBy(a => a.ResourceId).ToDictionary(x => x.Key, x => x.Select(a => a.Id).ToList());
            var today = ManagerNotes.Today;
            // Bara Ledig och till vilken dag, aldrig typen (samma regel som frånvaron i övrigt).
            var away = await db.Absences.AsNoTracking()
                .Where(a => resIds.Contains(a.ResourceId) && a.Status == AbsenceStatus.Godkand && a.StartDate <= today && a.EndDate >= today)
                .GroupBy(a => a.ResourceId).Select(x => new { x.Key, Until = x.Max(a => a.EndDate) }).ToDictionaryAsync(x => x.Key, x => x.Until, ct);
            var photos = PageEndpoints.PhotoVersions(db);

            ManagerNoteAuthoredDto Dto(ManagerNote n)
            {
                var noteAcks = acks.Where(a => a.NoteId == n.Id).ToList();
                var recipients = employees.Where(e => ManagerNotes.Reaches(n, e)).Select(e =>
                {
                    var userIds = accountOf.GetValueOrDefault(e.Id) ?? [];
                    var ack = noteAcks.Where(a => userIds.Contains(a.UserId)).OrderBy(a => a.AckAt).FirstOrDefault();
                    return new ManagerNoteRecipientDto(e.Id, e.Name, e.Slug ?? "", PageEndpoints.PhotoOf(photos, e.Id), userIds.Count > 0,
                        ack?.AckAt, away.TryGetValue(e.Id, out var until) ? until : null);
                }).ToList();
                var last = recipients.Where(x => x.AckAt != null).MaxBy(x => x.AckAt);
                var state = n.StartDate > today ? "Schemalagd" : n.EndDate < today ? "Tidigare" : "Aktuell";
                return new ManagerNoteAuthoredDto(n.Id, n.Title, n.BodyHtml, n.Level, n.StartDate, n.EndDate,
                    ManagerNotes.ParseTeams(n.TeamIds), n.RequireAck, state, recipients.Count(x => x.AckAt != null),
                    recipients.Count, recipients, last?.AckAt, last?.Name);
            }

            var ordered = ManagerNotes.Ordered(notes.Where(n => n.EndDate >= today))
                .Concat(notes.Where(n => n.EndDate < today).OrderByDescending(n => n.EndDate).ThenByDescending(n => n.Id));
            var teams = employees.Where(e => e.TeamId != null).GroupBy(e => e.TeamId!.Value)
                .Select(x => new ManagerNoteTeamDto(x.Key, x.First().Team?.Name ?? "", x.Count())).OrderBy(t => t.Name).ToList();
            var list = employees.Select(e => new ManagerNoteEmployeeDto(e.Id, e.Name, e.Slug ?? "", e.TeamId, accountOf.ContainsKey(e.Id))).ToList();
            return Results.Ok(new ManagerNotesAuthoredDto(ordered.Select(Dto).ToList(), employees.Count, teams, list));
        }).RequireAuthorization("Funktionschef");

        g.MapPost("/", async (ManagerNoteRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var uid = user.UserId()!.Value;
            var note = new ManagerNote { AuthorUserId = uid };
            if (await ApplyAsync(note, req, db, uid, ct) is { } error) return Problem(error);
            db.ManagerNotes.Add(note);
            await db.SaveChangesAsync(ct);
            db.Log(user, ManagerNotes.EntityType, note.Id, "Skapad",
                $"{user.DisplayName()} skrev info till sina medarbetare: {note.Title} ({ManagerNotes.LevelText(note.Level)}, " +
                $"{ManagerNotes.Period(note.StartDate, note.EndDate)}{(note.RequireAck ? ", ber om bekräftelse" : "")})");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = note.Id });
        }).RequireAuthorization("Funktionschef");

        g.MapPut("/{id:int}", async (int id, ManagerNoteRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var uid = user.UserId()!.Value;
            var note = await db.ManagerNotes.FirstOrDefaultAsync(n => n.Id == id && n.AuthorUserId == uid, ct);
            if (note is null) return Results.NotFound();
            if (await ApplyAsync(note, req, db, uid, ct) is { } error) return Problem(error);
            note.UpdatedAt = DateTime.UtcNow;
            db.Log(user, ManagerNotes.EntityType, note.Id, "Ändrad",
                $"{user.DisplayName()} ändrade info till sina medarbetare: {note.Title} ({ManagerNotes.LevelText(note.Level)}, " +
                $"{ManagerNotes.Period(note.StartDate, note.EndDate)})");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization("Funktionschef");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var uid = user.UserId()!.Value;
            var note = await db.ManagerNotes.FirstOrDefaultAsync(n => n.Id == id && n.AuthorUserId == uid, ct);
            if (note is null) return Results.NotFound();
            db.ManagerNoteAcks.RemoveRange(db.ManagerNoteAcks.Where(a => a.NoteId == id));
            db.ManagerNotes.Remove(note);
            db.Log(user, ManagerNotes.EntityType, id, "Borttagen", $"{user.DisplayName()} tog bort info till sina medarbetare: {note.Title}");
            await db.SaveChangesAsync(ct);
            // Bilder som ingen info använder längre tas bort.
            await PruneImagesAsync(db, uid, ct);
            return Results.NoContent();
        }).RequireAuthorization("Funktionschef");

        // Jag har läst: bara för mottagare, och bara när chefen bett om bekräftelse. Loggas inte i ändringsloggen.
        g.MapPost("/{id:int}/ack", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var viewer = await ManagerNotes.ViewerAsync(db, user.UserId(), ct);
            var note = await db.ManagerNotes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
            if (note is null || viewer?.Resource is not { } r || !ManagerNotes.Reaches(note, r) || note.StartDate > ManagerNotes.Today)
                return Results.NotFound();
            if (!note.RequireAck) return Problem("Infon ber inte om bekräftelse.");
            var uid = viewer.Value.User.Id;
            var ack = await db.ManagerNoteAcks.AsNoTracking().FirstOrDefaultAsync(a => a.NoteId == id && a.UserId == uid, ct);
            if (ack is null)
            {
                ack = new ManagerNoteAck { NoteId = id, UserId = uid };
                db.ManagerNoteAcks.Add(ack);
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(new { ackAt = ack.AckAt });
        });

        // Bild i texten: JPG, PNG, WebP eller GIF, högst 3 MB, som bildfil i anropets kropp.
        g.MapPost("/images", async (HttpRequest request, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (request.ContentLength > ManagerNotes.MaxImageBytes) return Problem("Bilden är för stor (högst 3 MB).", 413);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await request.Body.ReadAsync(buffer, ct)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > ManagerNotes.MaxImageBytes) return Problem("Bilden är för stor (högst 3 MB).", 413);
            }
            var data = ms.ToArray();
            var type = PageEndpoints.ImageType(data) ?? (IsGif(data) ? "image/gif" : null);
            if (type is null) return Problem("Bilden måste vara JPG, PNG, WebP eller GIF.", 415);
            var image = db.ManagerNoteImages.Add(new ManagerNoteImage { AuthorUserId = user.UserId()!.Value, ContentType = type, Data = data }).Entity;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = image.Id, url = RichText.NoteImagePrefix + image.Id });
        }).RequireAuthorization("Funktionschef");

        // Bilden syns för chefen som laddade upp den och för dem som ser en info med bilden.
        g.MapGet("/images/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, CancellationToken ct) =>
        {
            var image = await db.ManagerNoteImages.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id, ct);
            if (image is null) return Results.NotFound();
            var uid = user.UserId();
            if (image.AuthorUserId != uid)
            {
                var viewer = await ManagerNotes.ViewerAsync(db, uid, ct);
                if (viewer?.Resource is not { } r || r.ManagerUserId != image.AuthorUserId) return Results.NotFound();
                var src = $"src=\"{RichText.NoteImagePrefix}{id}\"";
                var today = ManagerNotes.Today;
                var notes = await db.ManagerNotes.AsNoTracking()
                    .Where(n => n.AuthorUserId == image.AuthorUserId && n.StartDate <= today && n.BodyHtml.Contains(src)).ToListAsync(ct);
                if (!notes.Any(n => ManagerNotes.Reaches(n, r))) return Results.NotFound();
            }
            http.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(image.Data, image.ContentType);
        });
    }

    private static bool IsGif(byte[] d) => d.Length >= 6 && d[0] == 'G' && d[1] == 'I' && d[2] == 'F' && d[3] == '8';

    /// <summary>Kontrollerar och sätter fälten. Ger ett felmeddelande, eller null om allt är rätt.</summary>
    private static async Task<string?> ApplyAsync(ManagerNote note, ManagerNoteRequest req, AppDbContext db, int uid, CancellationToken ct)
    {
        var title = (req.Title ?? "").Trim();
        if (title.Length == 0) return "Skriv en rubrik.";
        if (title.Length > ManagerNotes.MaxTitle) return $"Rubriken får vara högst {ManagerNotes.MaxTitle} tecken.";
        if (!Enum.IsDefined(req.Level)) return "Okänd nivå.";
        if (req.EndDate < req.StartDate) return "Visas till kan inte vara före Visas från.";
        if (req.EndDate.DayNumber - req.StartDate.DayNumber > 366) return "Infon kan visas högst ett år.";
        string? body;
        try { body = RichText.Sanitize(req.BodyHtml, allowImages: true); }
        catch (RichText.TooLongException e) { return e.Message; }
        // Bara egna uppladdade bilder får vara med.
        var imageIds = RichText.NoteImageIds(body);
        if (imageIds.Count > 0)
        {
            var own = await db.ManagerNoteImages.AsNoTracking().Where(i => imageIds.Contains(i.Id) && i.AuthorUserId == uid)
                .Select(i => i.Id).ToListAsync(ct);
            if (imageIds.Except(own).Any()) return "En bild i texten finns inte längre. Ladda upp den igen.";
        }
        var teams = req.TeamIds?.Where(id => id > 0).Distinct().ToList() ?? [];
        if (teams.Count > 0)
        {
            var employeeTeams = await db.Resources.AsNoTracking().Where(r => r.ManagerUserId == uid && r.IsActive && r.TeamId != null)
                .Select(r => r.TeamId!.Value).Distinct().ToListAsync(ct);
            if (teams.Except(employeeTeams).Any()) return "Du kan bara välja team där du har medarbetare.";
        }
        note.Title = title;
        note.BodyHtml = body ?? "";
        note.Level = req.Level;
        note.StartDate = req.StartDate;
        note.EndDate = req.EndDate;
        note.TeamIds = ManagerNotes.JoinTeams(teams);
        note.RequireAck = req.RequireAck;
        return null;
    }

    private static async Task PruneImagesAsync(AppDbContext db, int uid, CancellationToken ct)
    {
        var bodies = await db.ManagerNotes.AsNoTracking().Where(n => n.AuthorUserId == uid).Select(n => n.BodyHtml).ToListAsync(ct);
        var used = bodies.SelectMany(RichText.NoteImageIds).ToHashSet();
        // Bilder som just laddats upp (i en info som inte sparats än) får vara kvar ett dygn.
        var cutoff = DateTime.UtcNow.AddDays(-1);
        var unused = await db.ManagerNoteImages.Where(i => i.AuthorUserId == uid && i.CreatedAt < cutoff).ToListAsync(ct);
        db.ManagerNoteImages.RemoveRange(unused.Where(i => !used.Contains(i.Id)));
        await db.SaveChangesAsync(ct);
    }
}
