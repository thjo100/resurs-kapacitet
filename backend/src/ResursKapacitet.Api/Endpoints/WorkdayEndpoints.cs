using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record WorkdayYearRequest(int? NormalHours, List<WorkdayExceptionDto>? Days);

/// <summary>
/// Avvikande arbetsdagar (v1.35): klämdagar och förkortade arbetsdagar som admin lägger in år för år under
/// Admin › Inställningar. Läsningen är öppen som övriga läs-API:er. Se docs/plan-klamdagar.md.
/// </summary>
public static class WorkdayEndpoints
{
    public const string EntityType = "Avvikande arbetsdagar";
    public const int MaxPerYear = 60;

    public static void MapWorkdayEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/workdays");

        // Alla avvikande dagar (tabellen är liten), så att kalendrar kan visa dem för vilket år som helst.
        g.MapGet("/", async (AppDbContext db, CancellationToken ct) => Results.Ok(await ListAsync(db, ct)));

        // Förslag för ett år. Inget sparas: admin behåller eller tar bort raderna och sparar själv.
        g.MapGet("/{year:int}/suggest", async (int year, AppDbContext db, CancellationToken ct) =>
        {
            if (year is < 2000 or > 2100) return Problem("Ogiltigt år.");
            var cal = await WorkCalendar.LoadAsync(db, ct);
            return Results.Ok(WorkCalendar.Suggest(year, cal.NormalHours));
        }).RequireAuthorization("Admin");

        // Ersätter årets avvikande dagar med listan, och sparar normal arbetsdag.
        g.MapPut("/{year:int}", async (int year, WorkdayYearRequest req, AppDbContext db, SettingsStore store,
            ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (year is < 2000 or > 2100) return Problem("Ogiltigt år.");
            var s = await db.Settings.FirstOrDefaultAsync(ct) ?? db.Settings.Add(new AppSettings()).Entity;
            var normal = req.NormalHours ?? s.NormalWorkdayHours;
            if (normal is < 1 or > 12) return Problem("En normal arbetsdag ska vara 1–12 timmar.");
            var days = req.Days ?? [];
            if (days.Count > MaxPerYear) return Problem($"Högst {MaxPerYear} avvikande dagar per år.");
            var clean = new List<WorkdayException>();
            foreach (var d in days.OrderBy(d => d.Date))
            {
                var when = Absences.Period(d.Date, d.Date);
                if (d.Date.Year != year) return Problem($"{when} hör inte till {year}.");
                if (d.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return Problem($"{when} är en lördag eller söndag.");
                if (Holidays.ForYear(year).TryGetValue(d.Date, out var hol)) return Problem($"{when} är redan ledig ({hol}).");
                if (clean.Any(c => c.Date == d.Date)) return Problem($"{when} finns två gånger.");
                if (d.Hours < 0 || d.Hours >= normal)
                    return Problem($"{when}: timmarna ska vara 0 (klämdag) eller 1–{normal - 1} (förkortad dag).");
                var name = (d.Name ?? "").Trim();
                if (name.Length == 0) name = d.Hours == 0 ? "Klämdag" : "Förkortad arbetsdag";
                if (name.Length > 80) return Problem($"{when}: benämningen får vara högst 80 tecken.");
                clean.Add(new WorkdayException { Date = d.Date, Hours = d.Hours, Name = name });
            }

            var from = new DateOnly(year, 1, 1);
            var to = new DateOnly(year, 12, 31);
            var existing = await db.WorkdayExceptions.Where(e => e.Date >= from && e.Date <= to).ToListAsync(ct);
            var changes = new List<string>();
            foreach (var e in existing)
            {
                var n = clean.FirstOrDefault(c => c.Date == e.Date);
                if (n is null)
                {
                    db.WorkdayExceptions.Remove(e);
                    changes.Add($"tog bort {Describe(e)}");
                }
                else if (n.Hours != e.Hours || n.Name != e.Name)
                {
                    var before = Describe(e);
                    e.Hours = n.Hours;
                    e.Name = n.Name;
                    changes.Add($"ändrade {before} till {Describe(e)}");
                }
            }
            foreach (var n in clean.Where(c => existing.All(e => e.Date != c.Date)))
            {
                db.WorkdayExceptions.Add(n);
                changes.Add($"lade till {Describe(n)}");
            }
            if (s.NormalWorkdayHours != normal)
            {
                changes.Add($"normal arbetsdag {normal} h (förut {s.NormalWorkdayHours} h)");
                s.NormalWorkdayHours = normal;
            }
            if (changes.Count > 0)
            {
                db.Log(user, EntityType, year, "Ändrad", $"Avvikande arbetsdagar {year}: {string.Join(", ", changes)}");
                await db.SaveChangesAsync(ct);
                store.Invalidate();
            }
            return Results.Ok(await ListAsync(db, ct));
        }).RequireAuthorization("Admin");
    }

    public static async Task<object> ListAsync(AppDbContext db, CancellationToken ct)
    {
        var cal = await WorkCalendar.LoadAsync(db, ct);
        var days = await db.WorkdayExceptions.AsNoTracking().OrderBy(e => e.Date).ToListAsync(ct);
        return new { normalHours = cal.NormalHours, days = days.Select(WorkCalendar.ToDto).ToList() };
    }

    private static string Describe(WorkdayException e) =>
        $"{Absences.Period(e.Date, e.Date)} {e.Name} ({(e.Hours == 0 ? "klämdag" : $"{e.Hours} h")})";

    private static IResult Problem(string detail) => Results.Problem(detail, statusCode: 400);
}
