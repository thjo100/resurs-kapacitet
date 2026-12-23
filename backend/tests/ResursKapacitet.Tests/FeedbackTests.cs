using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResursKapacitet.Tests;

/// <summary>Förslag (knappen Ge förslag och Admin › Förslag) och uppdragssidan (/uppdrag/:id), v1.11.</summary>
public class FeedbackTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient Anon() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    // Inloggningen är begränsad till tio försök i minuten, så inloggade klienter återanvänds.
    private static readonly Dictionary<(ApiFactory, string), HttpClient> Clients = [];

    private async Task<HttpClient> Login(string user, string password)
    {
        lock (Clients)
            if (Clients.TryGetValue((factory, user), out var cached)) return cached;
        var c = Anon();
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password })).EnsureSuccessStatusCode();
        lock (Clients) Clients[(factory, user)] = c;
        return c;
    }

    private Task<HttpClient> Admin() => Login("admin", "hemligt1");
    private Task<HttpClient> Planner() => Login("planerare", "planerare");
    private Task<HttpClient> Member() => Login("kalle", "kalle");

    private static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var res = await c.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<JsonElement> Send(HttpClient c, HttpMethod method, string url, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var res = await c.SendAsync(new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) });
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == expected, $"{method} {url}: {(int)res.StatusCode} {text}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private static JsonElement ByName(JsonElement list, string name) =>
        list.EnumerateArray().First(x => x.GetProperty("name").GetString() == name);

    private static string Str(JsonElement e, string prop) => e.GetProperty(prop).GetString() ?? "";

    [Fact]
    public async Task Alla_kan_lämna_förslag_och_ser_sina_egna()
    {
        var member = await Member();
        var mine = await Send(member, HttpMethod.Post, "/api/feedback",
            new { kind = "Funktion", title = "  Exportera   till PDF ", description = "Vore bra\r\nför möten.", page = "/uppdrag/3" });
        Assert.Equal("Exportera till PDF", Str(mine, "title"));
        Assert.Equal("Vore bra\nför möten.", Str(mine, "description"));
        Assert.Equal("Kalle Anka", Str(mine, "submittedBy"));
        Assert.Equal("/uppdrag/3", Str(mine, "page"));
        Assert.Equal("Ny", Str(mine, "status"));
        Assert.False(string.IsNullOrEmpty(Str(mine, "appVersion")));

        // Utan inloggning går det också, med ett valfritt namn. Adresser utanför appen sparas inte.
        var anon = await Send(Anon(), HttpMethod.Post, "/api/feedback",
            new { kind = "Fel", title = "Knappen syns inte", name = "Besökare", page = "https://example.com" });
        Assert.Equal("Besökare", Str(anon, "submittedBy"));
        Assert.Equal(JsonValueKind.Null, anon.GetProperty("page").ValueKind);

        await Send(Anon(), HttpMethod.Post, "/api/feedback", new { title = "  " }, HttpStatusCode.BadRequest);
        await Send(Anon(), HttpMethod.Post, "/api/feedback", new { title = new string('x', 121) }, HttpStatusCode.BadRequest);

        // Mina förslag kräver inloggning och visar bara de egna.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/feedback/mine")).StatusCode);
        var list = await Get(member, "/api/feedback/mine");
        Assert.Contains(list.EnumerateArray(), f => f.GetProperty("id").GetInt32() == mine.GetProperty("id").GetInt32());
        Assert.DoesNotContain(list.EnumerateArray(), f => f.GetProperty("id").GetInt32() == anon.GetProperty("id").GetInt32());

        // Ändringsloggen visar vem som lämnade förslaget: admin ser alla, andra bara sina egna (v1.39.4), utloggade inga.
        Assert.Empty((await Get(Anon(), "/api/changes?entityType=Förslag")).EnumerateArray());
        var changes = await Get(await Admin(), "/api/changes?entityType=Förslag");
        Assert.Contains(changes.EnumerateArray(), c => Str(c, "summary") == "Nytt förslag (Fel): Knappen syns inte" && Str(c, "user") == "Besökare");
        Assert.Contains(changes.EnumerateArray(), c => Str(c, "summary") == "Nytt förslag (Ny funktion): Exportera till PDF" && Str(c, "user") == "Kalle Anka");
        var own = await Get(member, "/api/changes?entityType=Förslag");
        Assert.Contains(own.EnumerateArray(), c => Str(c, "summary") == "Nytt förslag (Ny funktion): Exportera till PDF");
        Assert.DoesNotContain(own.EnumerateArray(), c => Str(c, "user") == "Besökare");
    }

    [Fact]
    public async Task Bara_admin_hanterar_förslagen()
    {
        var planner = await Planner();
        var f = await Send(planner, HttpMethod.Post, "/api/feedback", new { kind = "Forbattring", title = "Snabbare backlogg" });
        var id = f.GetProperty("id").GetInt32();

        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync("/api/feedback")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/feedback")).StatusCode);
        await Send(planner, HttpMethod.Put, $"/api/feedback/{id}", new { status = "Klar" }, HttpStatusCode.Forbidden);

        var admin = await Admin();
        var summary = await Get(admin, "/api/feedback/summary");
        Assert.True(summary.GetProperty("new").GetInt32() >= 1);
        var all = await Get(admin, "/api/feedback");
        Assert.Contains(all.EnumerateArray(), x => x.GetProperty("id").GetInt32() == id);

        var updated = await Send(admin, HttpMethod.Put, $"/api/feedback/{id}",
            new { status = "Klar", reply = "Fixat, tack!", doneInVersion = "1.11.0" });
        Assert.Equal("Klar", Str(updated, "status"));
        Assert.Equal("Fixat, tack!", Str(updated, "reply"));
        Assert.Equal("1.11.0", Str(updated, "doneInVersion"));
        // Fält som inte skickas lämnas orörda.
        Assert.Equal("Snabbare backlogg", Str(updated, "title"));
        Assert.Equal("Forbattring", Str(updated, "kind"));

        // Den som lämnade förslaget ser status och svar.
        var mine = (await Get(planner, "/api/feedback/mine")).EnumerateArray().First(x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal("Fixat, tack!", Str(mine, "reply"));

        // Klara och avvisade kommer sist i adminlistan.
        var after = await Get(admin, "/api/feedback");
        var statuses = after.EnumerateArray().Select(x => Str(x, "status")).ToList();
        Assert.True(statuses.FindLastIndex(s => s == "Ny") < statuses.FindIndex(s => s == "Klar"));

        var changes = await Get(admin, "/api/changes?entityType=Förslag");
        Assert.Contains(changes.EnumerateArray(), c => Str(c, "summary").StartsWith("Förslaget Snabbare backlogg ändrades: Status: Ny → Klar"));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/feedback/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/feedback/{id}")).StatusCode);
    }

    [Fact]
    public async Task Uppdragssidan_visar_detaljer_kopplingar_och_tidkoder()
    {
        var year = DateTime.Now.Year;
        var id = ByName(await Get(Anon(), "/api/assignments"), "UppdragX").GetProperty("id").GetInt32();
        var page = await Get(Anon(), $"/api/assignments/{id}/page?year={year}");
        Assert.Equal("UppdragX", Str(page, "name"));
        Assert.Equal(year, page.GetProperty("year").GetInt32());
        Assert.False(page.GetProperty("canEdit").GetBoolean());
        Assert.Equal("Område A", Str(page.GetProperty("object"), "name"));

        // Alla tidkoder, standardkoden först.
        var codes = page.GetProperty("timeCodes");
        Assert.Equal(2, codes.GetArrayLength());
        Assert.True(codes[0].GetProperty("isDefault").GetBoolean());
        Assert.Equal("71420 3120 0418", Str(codes[0], "text"));

        // Kopplingar: applikationer med team, personer med timmar per månad, och teamen som berörs.
        var app = ByName(page.GetProperty("applications"), "Ärendehantering");
        Assert.Equal("plattform", Str(app.GetProperty("team"), "slug"));
        var kalle = ByName(page.GetProperty("people"), "Kalle Anka");
        Assert.Equal(12, kalle.GetProperty("hours").GetArrayLength());
        Assert.Equal(kalle.GetProperty("hours").EnumerateArray().Sum(h => h.GetInt32()), kalle.GetProperty("yearHours").GetInt32());
        Assert.Contains(page.GetProperty("teams").EnumerateArray(), t => Str(t, "slug") == "plattform");

        // Summorna stämmer med personernas timmar.
        var people = page.GetProperty("people").EnumerateArray().ToList();
        Assert.Equal(people.Sum(p => p.GetProperty("yearHours").GetInt32()), page.GetProperty("allocatedYear").GetInt32());
        Assert.Equal(page.GetProperty("monthTotals").EnumerateArray().Sum(h => h.GetInt32()), page.GetProperty("allocatedYear").GetInt32());
        Assert.Equal(page.GetProperty("estimatedHours").GetInt32() - page.GetProperty("allocatedTotal").GetInt32(),
            page.GetProperty("remaining").GetInt32());

        // Planerare får redigera, och ändringar på uppdraget syns under Senaste ändringar.
        var planner = await Planner();
        var asg = ByName(await Get(planner, "/api/assignments"), "UppdragX");
        await Send(planner, HttpMethod.Put, $"/api/assignments/{id}", new
        {
            name = "UppdragX", objectId = asg.GetProperty("objectId").GetInt32(), estimatedHours = asg.GetProperty("estimatedHours").GetInt32(),
            status = Str(asg, "status"), requester = "Ny beställare",
        });
        var mine = await Get(planner, $"/api/assignments/{id}/page");
        Assert.True(mine.GetProperty("canEdit").GetBoolean());
        Assert.Equal("Ny beställare", Str(mine, "requester"));
        Assert.Contains(mine.GetProperty("recentChanges").EnumerateArray(), c => Str(c, "summary").Contains("Beställare"));
        Assert.Equal("Pia Planerare", Str(mine.GetProperty("lastEdit"), "user"));

        Assert.Equal(HttpStatusCode.NotFound, (await Anon().GetAsync("/api/assignments/999999/page")).StatusCode);

        // Sökträffen på ett uppdrag leder till uppdragssidan.
        var search = await Get(Anon(), "/api/search?q=UppdragX");
        var hit = search.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("items").EnumerateArray())
            .First(h => Str(h, "type") == "uppdrag" && Str(h, "title") == "UppdragX");
        Assert.Equal($"/uppdrag/{id}", Str(hit, "href"));
    }

    [Fact]
    public async Task Backloggposter_visar_platsen_i_backloggen()
    {
        var planner = await Planner();
        var created = await Send(planner, HttpMethod.Post, "/api/assignments", new { name = "Nytt i backloggen", estimatedHours = 40 });
        var id = created.GetProperty("id").GetInt32();
        var page = await Get(Anon(), $"/api/assignments/{id}/page");
        var backlog = (await Get(Anon(), "/api/assignments")).EnumerateArray().Count(a => Str(a, "status") == "Backlogg");
        Assert.Equal(backlog, page.GetProperty("backlogRank").GetInt32());
        Assert.Empty(page.GetProperty("people").EnumerateArray());
        Assert.Equal(40, page.GetProperty("remaining").GetInt32());
    }
}
