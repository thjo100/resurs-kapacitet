using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>Ett nytt förslag. Name används bara när man inte är inloggad.</summary>
public record FeedbackRequest(FeedbackKind? Kind, string? Title, string? Description, string? Page = null, string? Name = null);

/// <summary>Admin hanterar ett förslag. Fält som är null lämnas orörda. Tom text tar bort svaret eller versionen.</summary>
public record FeedbackUpdateRequest(
    FeedbackStatus? Status = null, string? Reply = null, string? DoneInVersion = null, FeedbackKind? Kind = null,
    string? Title = null, string? Description = null);

public record FeedbackDto(
    int Id, FeedbackKind Kind, string Title, string? Description, string? Page, string? AppVersion, string? SubmittedBy,
    DateTime CreatedAt, FeedbackStatus Status, string? Reply, string? DoneInVersion, DateTime? UpdatedAt)
{
    public static FeedbackDto From(Feedback f) => new(f.Id, f.Kind, f.Title, f.Description, f.Page, f.AppVersion,
        f.SubmittedBy, f.CreatedAt, f.Status, f.Reply, f.DoneInVersion, f.UpdatedAt);
}

/// <summary>Antal nya och öppna förslag (markeringen vid Admin i menyn).</summary>
public record FeedbackSummaryDto(int New, int Open);

/// <summary>
/// Förslag (v1.11): alla som kan se appen lämnar förslag med knappen Ge förslag. Inloggade ser sina egna förslag
/// med status och svar. Admin hanterar alla under Admin › Förslag.
/// </summary>
public static class FeedbackEndpoints
{
    public static void MapFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/feedback");

        g.MapPost("/", async (FeedbackRequest req, AppDbContext db, ClaimsPrincipal user, AppInfo info) =>
        {
            var title = FeedbackRules.CleanLine(req.Title);
            var description = FeedbackRules.CleanText(req.Description);
            if (title is null) return Results.Problem("Skriv en kort rubrik för förslaget.", statusCode: 400);
            if (title.Length > FeedbackRules.TitleMaxLength)
                return Results.Problem($"Rubriken får vara högst {FeedbackRules.TitleMaxLength} tecken.", statusCode: 400);
            if (description?.Length > FeedbackRules.DescriptionMaxLength)
                return Results.Problem($"Beskrivningen får vara högst {FeedbackRules.DescriptionMaxLength} tecken.", statusCode: 400);

            var signedIn = user.Identity?.IsAuthenticated == true;
            var name = signedIn ? user.DisplayName() : FeedbackRules.CleanLine(req.Name);
            if (name?.Length > FeedbackRules.NameMaxLength) name = name[..FeedbackRules.NameMaxLength];
            var f = new Feedback
            {
                Kind = req.Kind ?? FeedbackKind.Funktion,
                Title = title,
                Description = description,
                Page = FeedbackRules.CleanPage(req.Page),
                AppVersion = info.Version.Version,
                UserId = signedIn ? user.UserId() : null,
                SubmittedBy = name,
            };
            db.Feedback.Add(f);
            await db.SaveChangesAsync();
            db.Log(name ?? "Anonym", "Förslag", f.Id, "Skapad", $"Nytt förslag ({FeedbackRules.KindNames[f.Kind]}): {f.Title}");
            await db.SaveChangesAsync();
            return Results.Ok(FeedbackDto.From(f));
        }).RequireRateLimiting("feedback");

        // Mina förslag: den inloggades egna, med status och svar.
        g.MapGet("/mine", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            var id = user.UserId();
            var list = await db.Feedback.AsNoTracking().Where(f => f.UserId == id).ToListAsync();
            return list.OrderByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id).Select(FeedbackDto.From);
        }).RequireAuthorization();

        // Admin: alla förslag, nya först, sedan planerade och pågående. Klara och avvisade sist.
        g.MapGet("/", async (AppDbContext db) =>
        {
            var list = await db.Feedback.AsNoTracking().ToListAsync();
            return list.OrderBy(f => f.Status).ThenByDescending(f => f.CreatedAt).ThenByDescending(f => f.Id).Select(FeedbackDto.From);
        }).RequireAuthorization("Admin");

        g.MapGet("/summary", async (AppDbContext db) =>
        {
            var counts = await db.Feedback.AsNoTracking().GroupBy(f => f.Status)
                .Select(x => new { x.Key, Count = x.Count() }).ToListAsync();
            return new FeedbackSummaryDto(
                counts.Where(c => c.Key == FeedbackStatus.Ny).Sum(c => c.Count),
                counts.Where(c => FeedbackRules.IsOpen(c.Key)).Sum(c => c.Count));
        }).RequireAuthorization("Admin");

        g.MapPut("/{id:int}", async (int id, FeedbackUpdateRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var f = await db.Feedback.FindAsync(id);
            if (f is null) return Results.NotFound();
            var title = req.Title is null ? f.Title : FeedbackRules.CleanLine(req.Title);
            if (title is null) return Results.Problem("Förslaget måste ha en rubrik.", statusCode: 400);
            if (title.Length > FeedbackRules.TitleMaxLength)
                return Results.Problem($"Rubriken får vara högst {FeedbackRules.TitleMaxLength} tecken.", statusCode: 400);
            var description = req.Description is null ? f.Description : FeedbackRules.CleanText(req.Description);
            if (description?.Length > FeedbackRules.DescriptionMaxLength)
                return Results.Problem($"Beskrivningen får vara högst {FeedbackRules.DescriptionMaxLength} tecken.", statusCode: 400);
            var reply = req.Reply is null ? f.Reply : FeedbackRules.CleanText(req.Reply);
            if (reply?.Length > FeedbackRules.ReplyMaxLength)
                return Results.Problem($"Svaret får vara högst {FeedbackRules.ReplyMaxLength} tecken.", statusCode: 400);
            var version = req.DoneInVersion is null ? f.DoneInVersion : FeedbackRules.CleanLine(req.DoneInVersion);
            if (version?.Length > 40) return Results.Problem("Versionen får vara högst 40 tecken.", statusCode: 400);
            var status = req.Status ?? f.Status;
            var kind = req.Kind ?? f.Kind;

            var diff = ChangeLog.Diff(
                ("Status", FeedbackRules.StatusNames[f.Status], FeedbackRules.StatusNames[status]),
                ("Typ", FeedbackRules.KindNames[f.Kind], FeedbackRules.KindNames[kind]),
                ("Rubrik", f.Title, title),
                ("Klar i version", f.DoneInVersion, version));
            if (!Equals(f.Description, description)) diff += (diff.Length > 0 ? ", " : "") + "beskrivningen ändrades";
            if (!Equals(f.Reply, reply)) diff += (diff.Length > 0 ? ", " : "") + (reply is null ? "svaret togs bort" : "svar: " + Short(reply));
            if (diff.Length == 0) return Results.Ok(FeedbackDto.From(f));

            f.Status = status;
            f.Kind = kind;
            f.Title = title;
            f.Description = description;
            f.Reply = reply;
            f.DoneInVersion = version;
            f.UpdatedAt = DateTime.UtcNow;
            db.Log(user, "Förslag", f.Id, "Ändrad", $"Förslaget {f.Title} ändrades: {diff}");
            await db.SaveChangesAsync();
            return Results.Ok(FeedbackDto.From(f));
        }).RequireAuthorization("Admin");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var f = await db.Feedback.FindAsync(id);
            if (f is null) return Results.NotFound();
            db.Feedback.Remove(f);
            db.Log(user, "Förslag", id, "Borttagen", $"Förslaget {f.Title} togs bort");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Admin");
    }

    private static string Short(string s)
    {
        var line = s.Split('\n')[0];
        return line.Length > 80 ? line[..80] + "…" : line;
    }
}
