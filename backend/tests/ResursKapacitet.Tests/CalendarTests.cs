using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>
/// Kalendern (v1.43): annan ort eller tjänsteresa, och händelser för gruppen. Bara inloggade ser kalendern. Annan ort
/// läggs in av personen, chefen, teamledaren, planerare och admin. Händelser läggs till av Teammedlem och högre och
/// ändras av den som skapade dem, planerare och admin.
/// </summary>
public class CalendarTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private Task<HttpClient> Erik() => User("erik", "Teammedlem", "erik-lindqvist");
    private Task<HttpClient> Joe() => User("joe", "Teammedlem", "joe-doe");
    private Task<HttpClient> Lasare() => User("lasare", "Lasare");

    private static string D(int days) => DayAbsences.Today.AddDays(days).ToString("yyyy-MM-dd");

    private async Task<HttpResponseMessage> AddLocation(HttpClient c, string slug, int from, int to, string place = "Göteborg",
        string? comment = null) =>
        await c.PostAsJsonAsync("/api/calendar/locations",
            new { resourceId = await ResourceId(slug), place, startDate = D(from), endDate = D(to), comment });

    private static Task<HttpResponseMessage> AddEvent(HttpClient c, string title, int from, int to, string? url = null) =>
        c.PostAsJsonAsync("/api/calendar/events", new { title, startDate = D(from), endDate = D(to), place = "Göteborg", url });

    private static async Task<JsonElement> Range(HttpClient c, int from, int to) =>
        await Read(await c.GetAsync($"/api/calendar?from={D(from)}&to={D(to)}"));

    [Fact]
    public async Task Utloggade_får_ingenting()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/calendar")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PostAsJsonAsync("/api/calendar/events",
            new { title = "X", startDate = D(1), endDate = D(1) })).StatusCode);
    }

    [Fact]
    public async Task Personen_lägger_in_annan_ort_och_alla_inloggade_ser_den()
    {
        var kalle = await Kalle();
        var l = await Read(await AddLocation(kalle, "kalle-anka", 40, 41, "  Göteborg ", "Kontoret\npå Lindholmen"));
        Assert.Equal("Göteborg", l.GetProperty("place").GetString());
        Assert.Equal("Kontoret på Lindholmen", l.GetProperty("comment").GetString());

        // En läsare utan person ser posten men får inte ändra den.
        var seen = (await Range(await Lasare(), 35, 45)).GetProperty("locations").EnumerateArray()
            .Single(x => x.GetProperty("id").GetInt32() == Id(l));
        Assert.False(seen.GetProperty("canEdit").GetBoolean());

        // Samma dagar en gång till går inte.
        Assert.Equal(HttpStatusCode.Conflict, (await AddLocation(kalle, "kalle-anka", 41, 42)).StatusCode);

        // Raden i ändringsloggen har ort och period.
        Assert.Contains(await Changes(await Joe()), c => c.GetProperty("summary").GetString()!.StartsWith("Kalle Anka: Göteborg"));
    }

    [Fact]
    public async Task Bara_personen_chefen_teamledaren_planerare_och_admin_lägger_in_annan_ort_åt_någon()
    {
        // Joe är inte Eriks chef eller teamledare.
        Assert.Equal(HttpStatusCode.Forbidden, (await AddLocation(await Joe(), "erik-lindqvist", 50, 50)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AddLocation(await Lasare(), "erik-lindqvist", 50, 50)).StatusCode);

        // Planeraren får, men Joe får varken ändra eller ta bort posten.
        var l = await Read(await AddLocation(await Coordinator(), "erik-lindqvist", 50, 51, "Luleå"));
        var joe = await Joe();
        Assert.Equal(HttpStatusCode.Forbidden, (await joe.PutAsJsonAsync($"/api/calendar/locations/{Id(l)}",
            new { resourceId = await ResourceId("erik-lindqvist"), place = "Malmö", startDate = D(50), endDate = D(51) })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await joe.DeleteAsync($"/api/calendar/locations/{Id(l)}")).StatusCode);

        // Erik själv får.
        var erik = await Erik();
        var changed = await Read(await erik.PutAsJsonAsync($"/api/calendar/locations/{Id(l)}",
            new { resourceId = await ResourceId("erik-lindqvist"), place = "Malmö", startDate = D(50), endDate = D(52) }));
        Assert.Equal("Malmö", changed.GetProperty("place").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await erik.DeleteAsync($"/api/calendar/locations/{Id(l)}")).StatusCode);
    }

    [Fact]
    public async Task Teammedlem_lägger_till_händelser_men_inte_läsare()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await AddEvent(await Lasare(), "Konferens", 20, 21)).StatusCode);
        Assert.False((await Range(await Lasare(), 0, 6)).GetProperty("canAddEvent").GetBoolean());

        var joe = await Joe();
        Assert.True((await Range(joe, 0, 6)).GetProperty("canAddEvent").GetBoolean());
        var e = await Read(await AddEvent(joe, "DevDagarna", 20, 21, "https://devdagarna.example"));
        Assert.True(e.GetProperty("canEdit").GetBoolean());

        // Alla inloggade ser den, men bara Joe, planerare och admin får ändra den.
        var asErik = (await Range(await Erik(), 15, 25)).GetProperty("events").EnumerateArray().Single(x => Id(x) == Id(e));
        Assert.False(asErik.GetProperty("canEdit").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).DeleteAsync($"/api/calendar/events/{Id(e)}")).StatusCode);
        var asPlanner = (await Range(await Coordinator(), 15, 25)).GetProperty("events").EnumerateArray().Single(x => Id(x) == Id(e));
        Assert.True(asPlanner.GetProperty("canEdit").GetBoolean());

        var changed = await Read(await joe.PutAsJsonAsync($"/api/calendar/events/{Id(e)}",
            new { title = "DevDagarna 2027", startDate = D(20), endDate = D(22), description = "Två dagar\r\nom .NET" }));
        Assert.Equal("Två dagar\nom .NET", changed.GetProperty("description").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await joe.DeleteAsync($"/api/calendar/events/{Id(e)}")).StatusCode);
    }

    [Fact]
    public async Task Felaktiga_värden_avvisas()
    {
        var joe = await Joe();
        Assert.Equal(HttpStatusCode.BadRequest, (await AddEvent(joe, " ", 1, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddEvent(joe, "Bakåt", 5, 4)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddEvent(joe, "För lång", 1, 200)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddEvent(joe, "Skript", 1, 1, "javascript:alert(1)")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddLocation(joe, "joe-doe", 1, 1, " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await joe.GetAsync($"/api/calendar?from={D(0)}&to={D(200)}")).StatusCode);
    }

    [Fact]
    public async Task Annan_ort_gallras_90_dagar_efter_slutdatumet_men_händelser_sparas()
    {
        var joe = await Joe();
        var l = await Read(await AddLocation(joe, "joe-doe", 70, 70, "Umeå"));
        var e = await Read(await AddEvent(joe, "Gammal händelse", 70, 70));

        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // 89 dagar efter: kvar. 91 dagar efter: borta, och raden i loggen med den.
        await Calendar.PurgeAsync(db, DayAbsences.Today.AddDays(70 + 89));
        Assert.True(await db.WorkLocations.AnyAsync(x => x.Id == Id(l)));
        await db.ChangeLog.Where(c => c.EntityType == Calendar.LocationEntityType && c.EntityId == Id(l))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Timestamp, DateTime.UtcNow.AddDays(-200)));
        await Calendar.PurgeAsync(db, DayAbsences.Today.AddDays(70 + 91));
        Assert.False(await db.WorkLocations.AnyAsync(x => x.Id == Id(l)));
        Assert.False(await db.ChangeLog.AnyAsync(c => c.EntityType == Calendar.LocationEntityType && c.EntityId == Id(l)));
        Assert.True(await db.CalendarEvents.AnyAsync(x => x.Id == Id(e)));
    }

    [Theory]
    [InlineData("2027-01-11", "2027-01-12", "11–12 januari 2027")]
    [InlineData("2027-01-30", "2027-02-02", "30 januari–2 februari 2027")]
    [InlineData("2026-12-30", "2027-01-02", "30 december 2026–2 januari 2027")]
    [InlineData("2027-01-13", "2027-01-13", "13 januari 2027")]
    public void Perioden_skrivs_läsbart(string from, string to, string expected) =>
        Assert.Equal(expected, Calendar.PeriodText(DateOnly.Parse(from), DateOnly.Parse(to)));
}
