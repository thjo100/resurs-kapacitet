using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>ReturnDate = första dagen tillbaka, null = vet inte än.</summary>
public record DayAbsenceRequest(int ResourceId, DayPart Part, DateOnly? ReturnDate, string? Message);

public record DayAbsenceListDto(DateOnly Today, List<DayAbsenceDto> Items, List<DayAbsencePersonDto> Reportable);

/// <summary>
/// Borta i dag (v1.41). Bara inloggade når listan, även när Kräv inloggning är av. Ingen typ och ingen orsak.
/// Se Services/DayAbsences.cs och docs/plan-franvaro-idag.md.
/// </summary>
public static class DayAbsenceEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    public static void MapDayAbsenceEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/day-absences").RequireAuthorization();

        // Vilka som är borta i dag. Bara dagens anmälningar lämnas ut, aldrig tidigare.
        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var today = DayAbsences.Today;
            var v = await Absences.ViewerAsync(db, user);
            return Results.Ok(new DayAbsenceListDto(today, await DayAbsences.ActiveAsync(db, user, today, ct),
                await DayAbsences.ReportableAsync(db, v, ct)));
        });

        g.MapPost("/", async (DayAbsenceRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var today = DayAbsences.Today;
            var r = await db.Resources.FirstOrDefaultAsync(x => x.Id == req.ResourceId && x.IsActive, ct);
            if (r is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            var lead = await Absences.LeadUserAsync(db, r.TeamId, ct);
            if (!DayAbsences.CanReport(v, r, lead)) return Results.Forbid();
            if (!Enum.IsDefined(req.Part)) return Problem("Välj hela dagen, förmiddag eller eftermiddag.");
            if (req.ReturnDate is { } ret && (ret <= today || ret > today.AddDays(DayAbsences.MaxDaysAhead)))
                return Problem($"Återdatumet ska vara efter i dag och högst {DayAbsences.MaxDaysAhead} dagar fram.");
            if (await db.DayAbsences.AnyAsync(d => d.ResourceId == r.Id && d.StartDate <= today &&
                    (d.ReturnDate == null || d.ReturnDate > today), ct))
                return Problem($"{r.Name} är redan anmäld som borta i dag.", 409);

            var d = new DayAbsence
            {
                ResourceId = r.Id, StartDate = today, ReturnDate = req.ReturnDate, Part = req.Part,
                Message = DayAbsences.CleanMessage(req.Message), ReportedByUserId = v.UserId, ReportedBy = v.Name,
            };
            db.DayAbsences.Add(d);
            await db.SaveChangesAsync(ct);

            // Chefen och teamledaren får en rad i Att hantera, i stället för mejlet. Inte den som själv anmälde.
            var cal = await WorkCalendar.LoadAsync(db, ct);
            var assignments = await Absences.AffectedAsync(db, r.Id, today, today, null, ct);
            var text = $"{r.Name} är borta i dag, {DayAbsences.PartText(d.Part)}, {DayAbsences.ReturnText(d.ReturnDate, today, cal)}." +
                       (v.ResourceId == r.Id ? "" : $" Anmäld av {v.Name}.") +
                       (assignments.Count > 0
                           ? $" Uppdrag i {DayAbsences.Month(today.Month)}: {string.Join(", ", assignments.Take(3).Select(a => $"{a.Name} {a.Hours} h"))}" +
                             (assignments.Count > 3 ? $" och {assignments.Count - 3} till." : ".")
                           : "");
            foreach (var to in new[] { r.ManagerUserId, lead }.Where(x => x is not null && x != v.UserId).Distinct())
                db.AbsenceNotices.Add(new AbsenceNotice { UserId = to!.Value, Text = text.Length > 400 ? text[..400] : text });

            // Loggen har varken orsak eller meddelande. Raderna syns bara för personen, chefen och admin (ChangeLogAccess).
            db.Log(user, DayAbsences.EntityType, d.Id, "Skapad", $"{r.Name}: borta i dag", resourceId: r.Id);
            await db.SaveChangesAsync(ct);
            d.Resource = r;
            return Results.Ok(DayAbsences.ToDto(d, true, true));
        });

        // Tillbaka: anmälan slutar gälla i dag.
        g.MapPost("/{id:int}/back", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (d, err) = await LoadEditable(db, user, id, ct);
            if (err is not null) return err;
            d!.ReturnDate = DayAbsences.Today;
            db.Log(user, DayAbsences.EntityType, d.Id, "Ändrad", $"{d.Resource!.Name}: tillbaka", resourceId: d.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Ta bort en anmälan som blev fel.
        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var (d, err) = await LoadEditable(db, user, id, ct);
            if (err is not null) return err;
            db.DayAbsences.Remove(d!);
            db.Log(user, DayAbsences.EntityType, d!.Id, "Borttagen", $"{d.Resource!.Name}: anmälan om borta i dag togs bort",
                resourceId: d.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>Anmälan, om den inloggade får ändra den. Annars 404 (finns inte eller gäller inte i dag) eller 403.</summary>
    private static async Task<(DayAbsence?, IResult?)> LoadEditable(AppDbContext db, ClaimsPrincipal user, int id, CancellationToken ct)
    {
        var d = await db.DayAbsences.Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null || !DayAbsences.IsActive(d, DayAbsences.Today)) return (null, Results.NotFound());
        var v = await Absences.ViewerAsync(db, user);
        if (!DayAbsences.CanReport(v, d.Resource!, await Absences.LeadUserAsync(db, d.Resource!.TeamId, ct)))
            return (null, Results.Forbid());
        return (d, null);
    }
}
