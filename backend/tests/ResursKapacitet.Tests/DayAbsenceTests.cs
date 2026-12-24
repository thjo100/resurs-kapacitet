using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>
/// Borta i dag (v1.41): Anna är teamledare för Team 1 (Kalle, Anna, Erik), Maria är Kalles chef. Alla inloggade ser
/// vem som är borta i dag, men bara personen och chefen ser raderna i ändringsloggen. Ingen orsak sparas.
/// </summary>
public class DayAbsenceTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<ApiFactory> Ready = [];

    private Task<HttpClient> Anna() => User("anna", "Teammedlem", "anna-svensson");
    private Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Erik() => User("erik", "Teammedlem", "erik-lindqvist");
    private Task<HttpClient> Joe() => User("joe", "Teammedlem", "joe-doe");

    private async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    private async Task<int> TeamId(string name) =>
        (await Read(await (await Admin()).GetAsync("/api/teams"))).EnumerateArray()
        .First(t => t.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();

    private async Task Setup()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready.Contains(Factory)) return;
            await Anna();
            await Maria();
            var admin = await Admin();
            await Read(await admin.PutAsJsonAsync($"/api/teams/{await TeamId("Team 1")}/lead-user", new { userId = await UserId("anna") }));
            await Read(await admin.PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = await UserId("maria") }));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> f)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<HttpResponseMessage> Report(HttpClient c, string slug, string part = "HelaDagen", string? returnDate = null,
        string? message = null) =>
        await c.PostAsJsonAsync("/api/day-absences", new { resourceId = await ResourceId(slug), part, returnDate, message });

    private static async Task<List<JsonElement>> Items(HttpClient c) =>
        (await Read(await c.GetAsync("/api/day-absences"))).GetProperty("items").EnumerateArray().ToList();

    private static async Task<List<string>> Notices(HttpClient c) =>
        (await Read(await c.GetAsync("/api/absences/inbox"))).GetProperty("notices").EnumerateArray()
        .Select(n => n.GetProperty("text").GetString()!).ToList();

    private static string Tomorrow => DayAbsences.Today.AddDays(1).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Personen_anmaler_sig_och_alla_inloggade_ser_det_utan_orsak()
    {
        await Setup();
        var kalle = await Kalle();
        var d = await Read(await Report(kalle, "kalle-anka", returnDate: Tomorrow, message: "Stäm av\nreleasen med Erik"));
        Assert.Equal("Stäm av releasen med Erik", d.GetProperty("message").GetString());

        // Utloggade får ingenting, även när Kräv inloggning är av.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/day-absences")).StatusCode);

        // En kollega ser namnet och meddelandet, men inte vem som anmälde och kan inte ändra.
        var forErik = (await Items(await Erik())).Single(x => x.GetProperty("resourceName").GetString() == "Kalle Anka");
        Assert.Equal(JsonValueKind.Null, forErik.GetProperty("reportedBy").ValueKind);
        Assert.False(forErik.GetProperty("canEdit").GetBoolean());
        Assert.False(forErik.TryGetProperty("kind", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PostAsync($"/api/day-absences/{Id(d)}/back", null)).StatusCode);

        // Chefen ser vem som anmälde. Chefen och teamledaren får en rad i Att hantera, kollegan inte.
        var forMaria = (await Items(await Maria())).Single(x => Id(x) == Id(d));
        Assert.Equal("Kalle Anka", forMaria.GetProperty("reportedBy").GetString());
        Assert.Contains(await Notices(await Maria()), t => t.StartsWith("Kalle Anka är borta i dag, hela dagen, åter i morgon."));
        Assert.Contains(await Notices(await Anna()), t => t.StartsWith("Kalle Anka är borta i dag"));
        Assert.DoesNotContain(await Notices(await Erik()), t => t.Contains("borta i dag"));

        // En anmälan per dag och person.
        Assert.Equal(HttpStatusCode.Conflict, (await Report(kalle, "kalle-anka")).StatusCode);

        // Tillbaka: anmälan slutar gälla i dag och lämnas inte längre ut.
        Assert.Equal(HttpStatusCode.NoContent, (await kalle.PostAsync($"/api/day-absences/{Id(d)}/back", null)).StatusCode);
        Assert.DoesNotContain(await Items(await Erik()), x => Id(x) == Id(d));
        Assert.Equal(HttpStatusCode.NotFound, (await kalle.DeleteAsync($"/api/day-absences/{Id(d)}")).StatusCode);
    }

    [Fact]
    public async Task Teamledaren_och_chefen_anmaler_andra_men_inte_kollegor()
    {
        await Setup();
        // Erik är kollega till Anna men varken teamledare eller chef.
        Assert.Equal(HttpStatusCode.Forbidden, (await Report(await Erik(), "anna-svensson")).StatusCode);
        // Anna är teamledare för Team 1, inte för Team 2.
        Assert.Equal(HttpStatusCode.Forbidden, (await Report(await Anna(), "joe-doe")).StatusCode);

        var anna = await Anna();
        var d = await Read(await Report(anna, "erik-lindqvist", part: "Formiddag"));
        Assert.Equal("Formiddag", d.GetProperty("part").GetString());
        Assert.Equal(JsonValueKind.Null, d.GetProperty("returnDate").ValueKind);
        // Den som anmälde får ingen notis om sin egen anmälan.
        Assert.DoesNotContain(await Notices(anna), t => t.StartsWith("Erik Lindqvist är borta i dag"));

        var reportable = (await Read(await anna.GetAsync("/api/day-absences"))).GetProperty("reportable").EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).ToList();
        Assert.Equal("Anna Svensson", reportable[0]);
        Assert.Contains("Kalle Anka", reportable);
        Assert.DoesNotContain("Joe Doe", reportable);

        // Teamledaren kan ta bort en anmälan som blev fel.
        Assert.Equal(HttpStatusCode.NoContent, (await anna.DeleteAsync($"/api/day-absences/{Id(d)}")).StatusCode);
        Assert.DoesNotContain(await Items(anna), x => Id(x) == Id(d));
    }

    [Fact]
    public async Task Fel_aterdatum_och_okand_del_av_dagen_stoppas()
    {
        await Setup();
        var joe = await Joe();
        Assert.Contains("Återdatumet", await Error(await Report(joe, "joe-doe", returnDate: DayAbsences.Today.ToString("yyyy-MM-dd"))));
        Assert.Contains("Återdatumet", await Error(await Report(joe, "joe-doe", returnDate: DayAbsences.Today.AddDays(90).ToString("yyyy-MM-dd"))));
        Assert.Equal(HttpStatusCode.BadRequest, (await Report(joe, "joe-doe", part: "Sjuk")).StatusCode);
    }

    [Fact]
    public async Task Loggen_syns_bara_for_personen_och_chefen_och_gallras()
    {
        await Setup();
        var maria = await Maria();
        var d = await Read(await Report(maria, "kalle-anka"));
        static async Task<bool> SeesLog(HttpClient c, int id) =>
            (await Read(await c.GetAsync($"/api/changes?entityType={Uri.EscapeDataString(DayAbsences.EntityType)}&take=200")))
            .EnumerateArray().Any(x => x.GetProperty("entityId").ValueKind == JsonValueKind.Number && x.GetProperty("entityId").GetInt32() == id);

        Assert.True(await SeesLog(maria, Id(d)));
        Assert.True(await SeesLog(await Kalle(), Id(d)));
        Assert.True(await SeesLog(await Admin(), Id(d)));
        Assert.False(await SeesLog(await Anna(), Id(d)));
        Assert.False(await SeesLog(await Coordinator(), Id(d)));
        Assert.False(await SeesLog(await Erik(), Id(d)));

        // 31 dagar efter återkomsten är både anmälan och loggraderna borta.
        var later = DayAbsences.Today.AddDays(DayAbsences.RetentionDays + 2);
        await Db(async db =>
        {
            var row = await db.DayAbsences.FirstAsync(x => x.Id == Id(d));
            row.ReturnDate = DayAbsences.Today.AddDays(1);
            await db.SaveChangesAsync();
            foreach (var c in await db.ChangeLog.Where(c => c.EntityType == DayAbsences.EntityType && c.EntityId == row.Id).ToListAsync())
                c.Timestamp = DateTime.UtcNow.AddDays(-DayAbsences.RetentionDays - 5);
            await db.SaveChangesAsync();
            return await DayAbsences.PurgeAsync(db, later);
        });
        Assert.False(await Db(db => db.DayAbsences.AnyAsync(x => x.Id == Id(d))));
        Assert.False(await Db(db => db.ChangeLog.AnyAsync(c => c.EntityType == DayAbsences.EntityType && c.EntityId == Id(d))));
    }

    [Fact]
    public async Task Chefen_paminns_efter_fem_arbetsdagar_utan_aterdatum()
    {
        await Setup();
        var start = new DateOnly(2027, 3, 1); // måndag
        var id = await Db(async db =>
        {
            var r = await db.Resources.FirstAsync(x => x.Slug == "kalle-anka");
            var row = new DayAbsence { ResourceId = r.Id, StartDate = start, ReportedBy = "Kalle Anka" };
            db.DayAbsences.Add(row);
            await db.SaveChangesAsync();
            // Fem arbetsdagar räcker inte, den sjätte ger en påminnelse, och bara en gång.
            await DayAbsences.RemindAsync(db, start.AddDays(4));
            Assert.Null((await db.DayAbsences.AsNoTracking().FirstAsync(x => x.Id == row.Id)).RemindedAt);
            await DayAbsences.RemindAsync(db, start.AddDays(7));
            await DayAbsences.RemindAsync(db, start.AddDays(8));
            return row.Id;
        });
        Assert.Single(await Notices(await Maria()), t => t.StartsWith("Kalle Anka har varit borta sedan 1 mars utan återdatum"));
        await Db(async db => await db.DayAbsences.Where(x => x.Id == id).ExecuteDeleteAsync());
    }

    [Fact]
    public void Aterdatum_skrivs_pa_svenska()
    {
        var fri = new DateOnly(2027, 3, 5);
        Assert.Equal("åter i morgon", DayAbsences.ReturnText(new DateOnly(2027, 3, 8), fri, WorkCalendar.Plain)); // måndag efter helgen
        Assert.Equal("åter 10 mars", DayAbsences.ReturnText(new DateOnly(2027, 3, 10), fri, WorkCalendar.Plain));
        Assert.Equal("åter okänt", DayAbsences.ReturnText(null, fri, WorkCalendar.Plain));
        Assert.Null(DayAbsences.CleanMessage("   "));
        Assert.Equal(DayAbsences.MaxMessage, DayAbsences.CleanMessage(new string('x', 500))!.Length);
    }
}
