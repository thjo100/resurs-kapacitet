using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record WorkLocationRequest(int ResourceId, string? Place, DateOnly StartDate, DateOnly EndDate, string? Comment);

public record CalendarEventRequest(string? Title, DateOnly StartDate, DateOnly EndDate, string? Place, string? Url, string? Description);

public record CalendarDto(DateOnly Today, DateOnly From, DateOnly To, List<WorkLocationDto> Locations, List<CalendarEventDto> Events,
    List<DayAbsencePersonDto> People, bool CanAddEvent, List<string> Places);

/// <summary>
/// Kalendern (v1.43): annan ort eller tjänsteresa, och händelser för gruppen. Bara inloggade, även när Kräv inloggning
/// är av. Se Services/Calendar.cs och docs/plan-kalender.md.
/// </summary>
public static class CalendarEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    public static void MapCalendarEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/calendar").RequireAuthorization();

        // Allt som berör perioden, högst 93 dagar. Utan datum: den här veckan.
        g.MapGet("/", async (DateOnly? from, DateOnly? to, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var today = DayAbsences.Today;
            var f = from ?? today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var t = to ?? f.AddDays(6);
            if (t < f) return Problem("Till kan inte vara före Från.");
            if (t.DayNumber - f.DayNumber + 1 > Calendar.MaxRangeDays) return Problem($"Högst {Calendar.MaxRangeDays} dagar per anrop.");
            var (locations, events) = await Calendar.RangeAsync(db, user, f, t, ct);
            var v = await Absences.ViewerAsync(db, user);
            // Förslag på orter: de som används just nu eller har använts (inom gallringstiden), vanligast först.
            var places = await db.WorkLocations.AsNoTracking().GroupBy(l => l.Place)
                .OrderByDescending(x => x.Count()).Select(x => x.Key).Take(12).ToListAsync(ct);
            return Results.Ok(new CalendarDto(today, f, t, locations, events, await Calendar.EditablePeopleAsync(db, v, ct),
                Calendar.CanAddEvent(user), places));
        });

        // ---------- Annan ort / tjänsteresa ----------

        g.MapPost("/locations", async (WorkLocationRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var r = await db.Resources.FirstOrDefaultAsync(x => x.Id == req.ResourceId && x.IsActive, ct);
            if (r is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            if (!Calendar.CanEditLocation(v, r, await Absences.LeadUserAsync(db, r.TeamId, ct))) return Results.Forbid();
            var (place, comment, err) = await ValidateLocation(db, req, r, null, ct);
            if (err is not null) return err;

            var l = new WorkLocation
            {
                ResourceId = r.Id, Place = place!, StartDate = req.StartDate, EndDate = req.EndDate, Comment = comment,
                CreatedByUserId = v.UserId, CreatedBy = v.Name,
            };
            db.WorkLocations.Add(l);
            await db.SaveChangesAsync(ct);
            db.Log(user, Calendar.LocationEntityType, l.Id, "Skapad",
                $"{r.Name}: {place} {Calendar.PeriodText(l.StartDate, l.EndDate)}", resourceId: r.Id);
            await db.SaveChangesAsync(ct);
            l.Resource = r;
            return Results.Ok(Calendar.ToDto(l, true));
        });

        g.MapPut("/locations/{id:int}", async (int id, WorkLocationRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (l, e) = await LoadLocation(db, user, id, ct);
            if (e is not null) return e;
            // Personen går inte att byta. Lägg in en ny post för någon annan.
            if (req.ResourceId != l!.ResourceId) return Problem("Personen går inte att byta.");
            var (place, comment, err) = await ValidateLocation(db, req, l.Resource!, l.Id, ct);
            if (err is not null) return err;
            l.Place = place!;
            l.StartDate = req.StartDate;
            l.EndDate = req.EndDate;
            l.Comment = comment;
            db.Log(user, Calendar.LocationEntityType, l.Id, "Ändrad",
                $"{l.Resource!.Name}: {place} {Calendar.PeriodText(l.StartDate, l.EndDate)}", resourceId: l.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.Ok(Calendar.ToDto(l, true));
        });

        g.MapDelete("/locations/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (l, e) = await LoadLocation(db, user, id, ct);
            if (e is not null) return e;
            db.WorkLocations.Remove(l!);
            db.Log(user, Calendar.LocationEntityType, l!.Id, "Borttagen",
                $"{l.Resource!.Name}: {l.Place} {Calendar.PeriodText(l.StartDate, l.EndDate)} togs bort", resourceId: l.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---------- Händelser ----------

        g.MapPost("/events", async (CalendarEventRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (!Calendar.CanAddEvent(user)) return Results.Forbid();
            var (clean, err) = ValidateEvent(req);
            if (err is not null) return err;
            var e = clean!;
            e.CreatedByUserId = user.UserId();
            e.CreatedBy = user.DisplayName();
            db.CalendarEvents.Add(e);
            await db.SaveChangesAsync(ct);
            db.Log(user, Calendar.EventEntityType, e.Id, "Skapad", $"{e.Title} {Calendar.PeriodText(e.StartDate, e.EndDate)}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(Calendar.ToDto(e, true));
        });

        g.MapPut("/events/{id:int}", async (int id, CalendarEventRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var e = await db.CalendarEvents.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (e is null) return Results.NotFound();
            if (!Calendar.CanEditEvent(user, e)) return Results.Forbid();
            var (clean, err) = ValidateEvent(req);
            if (err is not null) return err;
            e.Title = clean!.Title;
            e.StartDate = clean.StartDate;
            e.EndDate = clean.EndDate;
            e.Place = clean.Place;
            e.Url = clean.Url;
            e.Description = clean.Description;
            db.Log(user, Calendar.EventEntityType, e.Id, "Ändrad", $"{e.Title} {Calendar.PeriodText(e.StartDate, e.EndDate)}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(Calendar.ToDto(e, true));
        });

        g.MapDelete("/events/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var e = await db.CalendarEvents.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (e is null) return Results.NotFound();
            if (!Calendar.CanEditEvent(user, e)) return Results.Forbid();
            db.CalendarEvents.Remove(e);
            db.Log(user, Calendar.EventEntityType, e.Id, "Borttagen", $"{e.Title} {Calendar.PeriodText(e.StartDate, e.EndDate)} togs bort");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static async Task<(WorkLocation?, IResult?)> LoadLocation(AppDbContext db, ClaimsPrincipal user, int id, CancellationToken ct)
    {
        var l = await db.WorkLocations.Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l is null) return (null, Results.NotFound());
        var v = await Absences.ViewerAsync(db, user);
        if (!Calendar.CanEditLocation(v, l.Resource!, await Absences.LeadUserAsync(db, l.Resource!.TeamId, ct)))
            return (null, Results.Forbid());
        return (l, null);
    }

    private static async Task<(string?, string?, IResult?)> ValidateLocation(AppDbContext db, WorkLocationRequest req, Resource r,
        int? exceptId, CancellationToken ct)
    {
        var place = Calendar.Line(req.Place, Calendar.MaxPlace);
        if (place is null) return (null, null, Problem("Skriv orten."));
        if (Calendar.PeriodError(req.StartDate, req.EndDate) is { } pe) return (null, null, Problem(pe));
        if (await db.WorkLocations.AnyAsync(l => l.ResourceId == r.Id && l.Id != exceptId &&
                l.StartDate <= req.EndDate && l.EndDate >= req.StartDate, ct))
            return (null, null, Problem($"{r.Name} har redan en annan ort eller tjänsteresa de dagarna.", 409));
        return (place, Calendar.Line(req.Comment, Calendar.MaxComment), null);
    }

    private static (CalendarEvent?, IResult?) ValidateEvent(CalendarEventRequest req)
    {
        var title = Calendar.Line(req.Title, Calendar.MaxTitle);
        if (title is null) return (null, Problem("Skriv en rubrik."));
        if (Calendar.PeriodError(req.StartDate, req.EndDate) is { } pe) return (null, Problem(pe));
        var url = Calendar.Line(req.Url, Calendar.MaxUrl);
        if (url is not null && !(url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                                 url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            return (null, Problem("Länken behöver börja med https:// eller http://."));
        if (url is not null && !Uri.TryCreate(url, UriKind.Absolute, out _)) return (null, Problem("Länken är inte en giltig adress."));
        return (new CalendarEvent
        {
            Title = title, StartDate = req.StartDate, EndDate = req.EndDate, Place = Calendar.Line(req.Place, Calendar.MaxEventPlace),
            Url = url, Description = Calendar.Text(req.Description, Calendar.MaxDescription),
        }, null);
    }
}
