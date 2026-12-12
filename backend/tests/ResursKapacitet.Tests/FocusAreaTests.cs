using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResursKapacitet.Tests;

/// <summary>Fokusområden och områdesansvar (v1.17).</summary>
public class FocusAreaTests(ApiFactory factory) : IClassFixture<ApiFactory>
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
    private Task<HttpClient> Kalle() => Login("kalle", "kalle");

    private static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return res.StatusCode == HttpStatusCode.NoContent ? default : await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<JsonElement> Get(HttpClient c, string url) => await Read(await c.GetAsync(url));

    private static StringContent Body(string s) => new(s, System.Text.Encoding.UTF8, "application/json");

    private static List<string> Names(JsonElement array) => array.EnumerateArray().Select(x => x.GetString()!).ToList();

    private static JsonElement? Area(JsonElement list, string name) =>
        list.EnumerateArray().Where(a => a.GetProperty("name").GetString() == name).Cast<JsonElement?>().FirstOrDefault();

    private async Task<int> AreaId(string name) => Area(await Get(await Admin(), "/api/focus-areas"), name)!.Value.GetProperty("id").GetInt32();

    private async Task<int> ResourceId(string name) =>
        (await Get(await Admin(), "/api/resources")).EnumerateArray().First(r => r.GetProperty("name").GetString() == name)
            .GetProperty("id").GetInt32();

    /// <summary>Personens fokusområden på personsidan: "Arkitektur*" där * betyder områdesansvarig.</summary>
    private async Task<List<string>> FocusOf(string slug) =>
        Focus((await Get(Anon(), $"/api/people/{slug}")).GetProperty("focusAreas"));

    private static List<string> Focus(JsonElement array) => array.EnumerateArray()
        .Select(f => f.GetProperty("name").GetString() + (f.GetProperty("isResponsible").GetBoolean() ? "*" : "")).ToList();

    private async Task<string> LastLog() =>
        (await Get(await Admin(), "/api/changes?take=1"))[0].GetProperty("summary").GetString()!;

    private static Task<HttpResponseMessage> SetFocus(HttpClient c, int resourceId, params string[] focusAreas) =>
        c.PutAsJsonAsync($"/api/people/{resourceId}/profile", new { focusAreas });

    [Fact]
    public async Task Demodatan_har_fokusområden_och_områdesansvariga()
    {
        var list = await Get(Anon(), "/api/focus-areas");
        Assert.Equal("Frontend", list[0].GetProperty("name").GetString());
        var architecture = Area(list, "Arkitektur")!.Value;
        Assert.Equal("arkitektur", architecture.GetProperty("slug").GetString());
        Assert.Equal(["Anna Svensson"], architecture.GetProperty("responsible").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Equal("ux-och-tillganglighet", Area(list, "UX och tillgänglighet")!.Value.GetProperty("slug").GetString());

        // Områdesansvarig först, sedan personens ordning. Samma på personsidan, i Utvecklare och på teamsidan.
        Assert.Equal(["Arkitektur*", "Backend"], await FocusOf("anna-svensson"));
        var anna = (await Get(Anon(), "/api/people")).GetProperty("people").EnumerateArray()
            .First(p => p.GetProperty("name").GetString() == "Anna Svensson");
        Assert.Equal(["Arkitektur*", "Backend"], Focus(anna.GetProperty("focusAreas")));
        var teamId = anna.GetProperty("team").GetProperty("id").GetInt32();
        var member = (await Get(Anon(), $"/api/teams/page/{teamId}")).GetProperty("members").EnumerateArray()
            .First(m => m.GetProperty("name").GetString() == "Anna Svensson");
        Assert.Equal(["Arkitektur*", "Backend"], Focus(member.GetProperty("focusAreas")));
    }

    [Fact]
    public async Task Personen_väljer_högst_tre_och_kan_inte_göra_sig_själv_ansvarig()
    {
        var kalle = await Kalle();
        var id = await ResourceId("Kalle Anka");
        await Read(await SetFocus(kalle, id, "frontend", "Backend", "säkerhet"));
        Assert.Equal(["Frontend", "Backend", "Säkerhet"], await FocusOf("kalle-anka"));
        Assert.Contains("fokusområden: Frontend, Backend, Säkerhet", await LastLog());

        var tooMany = await SetFocus(kalle, id, "Frontend", "Backend", "Säkerhet", "Data");
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Contains("Högst 3 fokusområden", await tooMany.Content.ReadAsStringAsync());
        var unknown = await SetFocus(kalle, id, "Kvantdatorer");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("Fokusområdet Kvantdatorer finns inte", await unknown.Content.ReadAsStringAsync());
        // Utan focusAreas lämnas de orörda.
        await Read(await kalle.PutAsJsonAsync($"/api/people/{id}/profile", new { skills = new[] { ".NET", "C#" } }));
        Assert.Equal(["Frontend", "Backend", "Säkerhet"], await FocusOf("kalle-anka"));

        // Bara planerare och admin utser ansvariga och ändrar listan.
        var data = await AreaId("Data");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await kalle.PutAsJsonAsync($"/api/focus-areas/{data}/responsible", new { resourceIds = new[] { id } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PostAsJsonAsync("/api/focus-areas", new { name = "Mitt område" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsJsonAsync($"/api/focus-areas/{data}", new { name = "X" })).StatusCode);

        // Ett område personen är ansvarig för finns kvar när personen ändrar sina egna, och räknas inte bort ur tre.
        var planner = await Planner();
        await Read(await planner.PutAsJsonAsync($"/api/focus-areas/{data}/responsible", new { resourceIds = new[] { id } }));
        Assert.Equal(["Data*", "Frontend", "Backend", "Säkerhet"], await FocusOf("kalle-anka"));
        await Read(await SetFocus(kalle, id, "Frontend"));
        Assert.Equal(["Data*", "Frontend"], await FocusOf("kalle-anka"));
        Assert.Equal(HttpStatusCode.BadRequest, (await SetFocus(kalle, id, "Frontend", "Backend", "Säkerhet")).StatusCode);
        await Read(await SetFocus(kalle, id, "Data", "Frontend", "Backend"));
        Assert.Equal(["Data*", "Frontend", "Backend"], await FocusOf("kalle-anka"));

        // Den som inte längre är ansvarig behåller området som fokusområde.
        await Read(await planner.PutAsJsonAsync($"/api/focus-areas/{data}/responsible", new { resourceIds = Array.Empty<int>() }));
        Assert.Equal(["Data", "Frontend", "Backend"], await FocusOf("kalle-anka"));
    }

    [Fact]
    public async Task Planerare_utser_områdesansvariga_och_det_loggas()
    {
        var planner = await Planner();
        var security = await AreaId("Säkerhet");
        var joe = await ResourceId("Joe Doe");
        var mohammed = await ResourceId("Mohammed Ali");
        var res = await Read(await planner.PutAsJsonAsync($"/api/focus-areas/{security}/responsible",
            new { resourceIds = new[] { mohammed, joe } }));
        Assert.Equal(["Joe Doe", "Mohammed Ali"], res.GetProperty("responsible").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Equal("Områdesansvariga för Säkerhet: Joe Doe, Mohammed Ali", await LastLog());
        Assert.Equal("Säkerhet*", (await FocusOf("joe-doe"))[0]);

        await Read(await planner.PutAsJsonAsync($"/api/focus-areas/{security}/responsible", new { resourceIds = Array.Empty<int>() }));
        Assert.Equal("Områdesansvariga för Säkerhet: ingen (tidigare Joe Doe, Mohammed Ali)", await LastLog());
        Assert.Contains("Säkerhet", await FocusOf("joe-doe"));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await planner.PutAsJsonAsync($"/api/focus-areas/{security}/responsible", new { resourceIds = new[] { 99999 } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await planner.PutAsJsonAsync("/api/focus-areas/99999/responsible", new { resourceIds = new[] { joe } })).StatusCode);
    }

    [Fact]
    public async Task Admin_lägger_till_ändrar_sorterar_och_tar_bort_fokusområden()
    {
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).PostAsJsonAsync("/api/focus-areas", new { name = "Mobil" })).StatusCode);

        var created = await Read(await admin.PostAsJsonAsync("/api/focus-areas", new { name = "  Mobil  appar ", description = " Appar för iOS och Android. " }));
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("Mobil appar", created.GetProperty("name").GetString());
        Assert.Equal("mobil-appar", created.GetProperty("slug").GetString());
        Assert.Equal("Appar för iOS och Android.", created.GetProperty("description").GetString());
        Assert.Equal("Fokusområdet Mobil appar lades till", await LastLog());
        var list = await Get(admin, "/api/focus-areas");
        Assert.Equal("Mobil appar", list[list.GetArrayLength() - 1].GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/focus-areas", new { name = "frontend" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/focus-areas", new { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync("/api/focus-areas", new { name = "Lång", description = new string('x', 201) })).StatusCode);

        var renamed = await Read(await admin.PutAsJsonAsync($"/api/focus-areas/{id}", new { name = "Mobil" }));
        Assert.Equal("mobil", renamed.GetProperty("slug").GetString());
        Assert.Equal("Appar för iOS och Android.", renamed.GetProperty("description").GetString());
        Assert.Equal("Fokusområdet Mobil ändrades: Namn: Mobil appar → Mobil", await LastLog());

        // Ett inaktivt område visas bara för planerare och admin, och går inte att välja.
        await Read(await admin.PutAsJsonAsync($"/api/focus-areas/{id}", new { isActive = false }));
        Assert.Null(Area(await Get(Anon(), "/api/focus-areas"), "Mobil"));
        Assert.False(Area(await Get(await Planner(), "/api/focus-areas"), "Mobil")!.Value.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await SetFocus(await Kalle(), await ResourceId("Kalle Anka"), "Mobil")).StatusCode);

        // Ordningen: alla id:n i den nya ordningen.
        var ids = (await Get(admin, "/api/focus-areas")).EnumerateArray().Select(a => a.GetProperty("id").GetInt32()).ToList();
        var reversed = Enumerable.Reverse(ids).ToList();
        var sorted = await Read(await admin.PutAsJsonAsync("/api/focus-areas/order", new { ids = reversed }));
        Assert.Equal(reversed, sorted.EnumerateArray().Select(a => a.GetProperty("id").GetInt32()));
        Assert.StartsWith("Fokusområdena sorterades: Mobil, ", await LastLog());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/focus-areas/order", new { ids = ids.Skip(1) })).StatusCode);
        await Read(await admin.PutAsJsonAsync("/api/focus-areas/order", new { ids }));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/focus-areas/{id}")).StatusCode);
        Assert.Equal("Fokusområdet Mobil togs bort", await LastLog());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/focus-areas/{id}")).StatusCode);
    }

    [Fact]
    public async Task Söker_på_fokusområden_och_personernas_fokus()
    {
        var hits = await Get(Anon(), "/api/search?q=UX och tillgänglighet");
        var group = hits.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "fokus");
        var hit = group.GetProperty("items")[0];
        Assert.Equal("UX och tillgänglighet", hit.GetProperty("title").GetString());
        Assert.Equal("/utvecklare?fokus=ux-och-tillganglighet", hit.GetProperty("href").GetString());
        Assert.StartsWith("områdesansvarig Lisa Berg · ", hit.GetProperty("sub").GetString());

        // Personerna hittas på sina fokusområden.
        var people = hits.GetProperty("groups").EnumerateArray()
            .First(g => g.GetProperty("key").GetString() == "person").GetProperty("items");
        Assert.Contains(people.EnumerateArray(), p => p.GetProperty("title").GetString() == "Lisa Berg"
            && p.GetProperty("field").GetString() == "fokusområden");
    }

    [Fact]
    public async Task Exempelfilen_importeras_utan_fel()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "exempel", "verksamhet.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var doc = await File.ReadAllTextAsync(Path.Combine(dir.FullName, "exempel", "verksamhet.json"));
        var dry = await Read(await (await Admin()).PostAsync("/api/import/json?dryRun=true", Body(doc)));
        Assert.Empty(Names(dry.GetProperty("errors")));
    }

    [Fact]
    public async Task JSON_importerar_och_exporterar_fokusområden()
    {
        var admin = await Admin();
        var doc = """
        {
          "focusAreas": [
            { "name": "Molntjänster", "description": "Azure och AWS.", "responsible": ["Nils Ny"] },
            { "name": "test", "description": "Testautomation och testmiljöer." }
          ],
          "resources": [ { "name": "Nils Ny", "profile": { "focusAreas": ["Test", "molntjanster"] } } ]
        }
        """;
        await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(doc)));
        Assert.Equal(["Molntjänster*", "Test"], await FocusOf("nils-ny"));
        var list = await Get(admin, "/api/focus-areas");
        Assert.Equal("Testautomation och testmiljöer.", Area(list, "Test")!.Value.GetProperty("description").GetString());
        Assert.Equal("molntjanster", Area(list, "Molntjänster")!.Value.GetProperty("slug").GetString());
        Assert.Contains("2 fokusområden (1 nya)", await LastLog());

        var export = await Get(admin, "/api/export/dataset.json");
        var cloud = export.GetProperty("focusAreas").EnumerateArray().First(a => a.GetProperty("name").GetString() == "Molntjänster");
        Assert.Equal(["Nils Ny"], Names(cloud.GetProperty("responsible")));
        var nils = export.GetProperty("resources").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Nils Ny");
        // De egna fokusområdena. Det personen är ansvarig för står under focusAreas.responsible.
        Assert.Equal(["Test"], Names(nils.GetProperty("profile").GetProperty("focusAreas")));

        var bad = """
        {
          "focusAreas": [ { "name": "Molntjänster", "responsible": ["Ingen Alls"] } ],
          "resources": [ { "name": "Nils Ny", "profile": { "focusAreas": ["Test", "Frontend", "Backend", "Data"] } } ]
        }
        """;
        var failed = await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(bad)));
        Assert.False(failed.GetProperty("applied").GetBoolean());
        var errors = Names(failed.GetProperty("errors"));
        Assert.Contains(errors, e => e.Contains("resursen 'Ingen Alls' finns inte"));
        Assert.Contains(errors, e => e.Contains("Högst 3 fokusområden"));
    }
}

/// <summary>Förslagen läggs till med ett klick (egen databas, eftersom ett område tas bort).</summary>
public class FocusAreaSuggestionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Förslagen_som_saknas_läggs_till_sist()
    {
        var admin = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await admin.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "hemligt1" })).EnsureSuccessStatusCode();
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/focus-areas");
        var data = list.EnumerateArray().First(a => a.GetProperty("name").GetString() == "Data").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/focus-areas/{data}")).StatusCode);

        var res = await admin.PostAsync("/api/focus-areas/suggested", null);
        res.EnsureSuccessStatusCode();
        var after = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(9, after.GetArrayLength());
        Assert.Equal("Data", after[8].GetProperty("name").GetString());
        Assert.Equal("Rapporter, dataflöden och databaser.", after[8].GetProperty("description").GetString());
        var log = await admin.GetFromJsonAsync<JsonElement>("/api/changes?take=1");
        Assert.Equal("Fokusområdena lades till: Data", log[0].GetProperty("summary").GetString());

        // Inget att lägga till: listan är oförändrad och inget loggas.
        (await admin.PostAsync("/api/focus-areas/suggested", null)).EnsureSuccessStatusCode();
        log = await admin.GetFromJsonAsync<JsonElement>("/api/changes?take=1");
        Assert.Equal("Fokusområdena lades till: Data", log[0].GetProperty("summary").GetString());
        var planner = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await planner.PostAsJsonAsync("/api/auth/login", new { userName = "planerare", password = "planerare" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.PostAsync("/api/focus-areas/suggested", null)).StatusCode);
    }
}
