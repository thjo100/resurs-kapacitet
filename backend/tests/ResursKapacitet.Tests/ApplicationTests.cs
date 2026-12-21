using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

public class TimeCodeRuleTests
{
    [Fact]
    public void Siffror_och_bokstäver_och_alla_tre_koderna()
    {
        Assert.Null(TimeCodes.Clean([new TimeCodeRequest("71420", "3120", "0418")]).Error);
        // Alla delar får ha bokstäver A–Z (v1.12.1) och sparas med versaler.
        var (letters, lettersError) = TimeCodes.Clean([new TimeCodeRequest("71420", " 31a0 ", "x1")]);
        Assert.Null(lettersError);
        Assert.Equal(("31A0", "X1"), (letters[0].VhtKod, letters[0].SpecKod));
        Assert.Contains("VHTKod får bara innehålla siffror och bokstäver", TimeCodes.Clean([new TimeCodeRequest("71420", "31-20", "0418")]).Error);
        Assert.Contains("SpecKod får bara innehålla siffror och bokstäver", TimeCodes.Clean([new TimeCodeRequest("71420", "3120", "04 18")]).Error);
        Assert.Contains("SpecKod får vara högst 12 tecken", TimeCodes.Clean([new TimeCodeRequest("71420", "3120", "1234567890ABC")]).Error);
        // ProjKod kan ha bokstäver och sparas med versaler.
        var (alpha, alphaError) = TimeCodes.Clean([new TimeCodeRequest(" 994144it ", "3120", "")]);
        Assert.Null(alphaError);
        Assert.Equal("994144IT", alpha[0].ProjKod);
        Assert.Contains("två gånger", TimeCodes.Clean([new("994144IT", "1", ""), new("994144it", "1", "")]).Error);
        Assert.Contains("siffror och bokstäver", TimeCodes.Clean([new TimeCodeRequest("9941-44", "3120", "")]).Error);
        Assert.Contains("högst 12 tecken", TimeCodes.Clean([new TimeCodeRequest("1234567890ABC", "3120", "")]).Error);
        Assert.Contains("VHTKod behövs", TimeCodes.Clean([new TimeCodeRequest("71420", "", "0418")]).Error);
        // SpecKod är valfri.
        var (two, twoError) = TimeCodes.Clean([new TimeCodeRequest("123456", "12300", " ")]);
        Assert.Null(twoError);
        Assert.Equal("", two[0].SpecKod);
        Assert.Equal("123456 12300", TimeCodes.Text(two[0]));
        Assert.Contains("två gånger", TimeCodes.Clean([new("1", "2", ""), new("1", "2", null)]).Error);
        Assert.Contains("två gånger", TimeCodes.Clean([new("1", "2", "3"), new("1", "2", "3")]).Error);
        // Tomma rader i formuläret hoppas över.
        Assert.Empty(TimeCodes.Clean([new TimeCodeRequest(" ", "", null)]).Codes);
    }

    [Fact]
    public void Exakt_en_standardkod_och_nollor_först_behålls()
    {
        var (codes, error) = TimeCodes.Clean([new("1", "2", "0003"), new("4", "5", "6", "Test", true), new("7", "8", "9", null, true)]);
        Assert.Null(error);
        Assert.Equal([false, true, false], codes.Select(c => c.IsDefault));
        Assert.Equal("1 2 0003", TimeCodes.Text(codes[0]));
        Assert.Equal("4 5 6 (Test), 1 2 0003, 7 8 9", TimeCodes.Describe(codes));
    }

    [Fact]
    public void Samma_tidkod_flera_gånger_med_olika_beskrivning()
    {
        // v1.14.1: samma kod kan finnas flera gånger på ett uppdrag om beskrivningen skiljer.
        var (codes, error) = TimeCodes.Clean([new("994169it", "990", "q103", "Del1"), new("994169IT", "990", "Q103", "Del2")]);
        Assert.Null(error);
        Assert.Equal(["Del1", "Del2"], codes.Select(c => c.Label));
        Assert.Equal("994169IT 990 Q103 (Del1), 994169IT 990 Q103 (Del2)", TimeCodes.Describe(codes));
        // Med en beskrivning och en utan går det också.
        Assert.Null(TimeCodes.Clean([new("1", "2", "3"), new("1", "2", "3", "Del2")]).Error);
        // Samma beskrivning, också med andra versaler, går inte.
        Assert.Equal("Tidkoden 1 2 3 finns två gånger med beskrivningen del1. Ge raderna olika beskrivning om koden ska finnas flera gånger.",
            TimeCodes.Clean([new("1", "2", "3", "Del1"), new("1", "2", "3", " del1 ")]).Error);
        Assert.Equal("Tidkoden 1 2 finns två gånger. Ge raderna olika beskrivning om koden ska finnas flera gånger.",
            TimeCodes.Clean([new("1", "2", ""), new("1", "2", "", " ")]).Error);
    }

    [Fact]
    public void Tidkod_kan_ha_en_beskrivning()
    {
        var (codes, error) = TimeCodes.Clean([new("1", "2", "", Description: "  Bara drift\r\noch fel  "), new("3", "4", "", Description: " ")]);
        Assert.Null(error);
        Assert.Equal("Bara drift\noch fel", codes[0].Description);
        Assert.Null(codes[1].Description);
        // En rad med bara en beskrivning är ingen tom rad: koderna saknas.
        Assert.Contains("VHTKod behövs", TimeCodes.Clean([new(null, null, null, Description: "Text")]).Error);
        Assert.Contains("högst 500 tecken", TimeCodes.Clean([new("1", "2", "", Description: new string('x', 501))]).Error);
    }

    [Fact]
    public void Flera_värden_sparas_ett_per_rad()
    {
        Assert.Equal([".NET 8", ".NET 10"], ApplicationViews.ValuesOf(" .NET 8 \n\n.NET 10"));
        Assert.Equal([".NET 8"], ApplicationViews.ValuesOf(".NET 8"));
        Assert.Empty(ApplicationViews.ValuesOf(null));
        Assert.True(ApplicationViews.HasValue(".NET 8\n.NET 10", ".net 10"));
        Assert.False(ApplicationViews.HasValue(".NET 8\n.NET 10", ".NET 1"));
        Assert.Equal([".NET 8", ".NET 9", "Vue"], ApplicationViews.SplitValues(" .NET 8 ;.NET 9\r\n.net 8; ; Vue"));
        Assert.Equal(".NET 10\n.NET 9", ApplicationViews.ReplaceValue(".NET 8\n.NET 9", ".net 8", ".NET 10"));
        // Finns det nya värdet redan blir det inte två.
        Assert.Equal(".NET 9", ApplicationViews.ReplaceValue(".NET 8\n.NET 9", ".NET 8", ".NET 9"));
        Assert.Equal(".NET 8; .NET 9", ApplicationViews.Display(".NET 8\n.NET 9", "; "));
        Assert.Null(ApplicationViews.Display(""));
        Assert.Equal([".NET 8", ".NET 9", ".NET 10"],
            new[] { ".NET 10", ".NET 8", ".NET 9" }.OrderBy(ApplicationViews.NaturalKey, ApplicationViews.Swedish));
    }

    [Fact]
    public void Applikationens_projektkod_följer_reglerna_för_ProjKod()
    {
        Assert.Null(TimeCodes.AppProjKodError(""));
        Assert.Null(TimeCodes.AppProjKodError(TimeCodes.CleanPart(" 994144it ")));
        Assert.Contains("siffror och bokstäver", TimeCodes.AppProjKodError("9941-44"));
        Assert.Contains("högst 12 tecken", TimeCodes.AppProjKodError("1234567890ABC"));
    }
}

/// <summary>Applikationsregistret, fälten, tidkoder på uppdrag, uppdragsmatrisen, Excel, JSON och sök (v1.8).</summary>
public class ApplicationTests(ApiFactory factory) : IClassFixture<ApiFactory>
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

    private static string Detail(JsonElement e) => e.GetProperty("detail").GetString() ?? "";

    private static JsonElement ByName(JsonElement list, string name) =>
        list.EnumerateArray().First(x => x.GetProperty("name").GetString() == name);

    private static async Task<int> AssignmentId(HttpClient c, string name) =>
        ByName(await Get(c, "/api/assignments"), name).GetProperty("id").GetInt32();

    private static async Task<int> FieldId(HttpClient c, string name) =>
        ByName(await Get(c, "/api/applications/fields"), name).GetProperty("id").GetInt32();

    [Fact]
    public async Task Registret_har_standardfält_och_inaktiva_syns_bara_för_planerare()
    {
        var fields = await Get(Anon(), "/api/applications/fields");
        // Andra tester i klassen lägger till fält, så bara de fyra första jämförs.
        Assert.Equal(["Ramverk", "JS-ramverk (Frontend)", "Node-version", "Container"],
            fields.EnumerateArray().Select(f => f.GetProperty("name").GetString()).Take(4));
        var ramverk = ByName(fields, "Ramverk");
        Assert.Equal("Lista", ramverk.GetProperty("type").GetString());
        Assert.Contains(ramverk.GetProperty("options").EnumerateArray(), o => o.GetProperty("value").GetString() == ".NET 10" && o.GetProperty("used").GetInt32() >= 3);

        var anon = await Get(Anon(), "/api/applications");
        var all = await Get(await Planner(), "/api/applications");
        // Bokning är inaktiv i demodatan (andra tester i klassen kan ha lagt till fler aktiva).
        Assert.Equal(all.GetArrayLength() - 1, anon.GetArrayLength());
        Assert.Contains(all.EnumerateArray(), a => a.GetProperty("name").GetString() == "Bokning");
        Assert.DoesNotContain(anon.EnumerateArray(), a => a.GetProperty("name").GetString() == "Bokning");
        var arende = ByName(anon, "Ärendehantering");
        Assert.Equal("arendehantering", arende.GetProperty("slug").GetString());
        Assert.Equal(["Kalle Anka", "Anna Svensson"], arende.GetProperty("contactsIt").EnumerateArray().Select(x => x.GetString()));
        var x = ByName(arende.GetProperty("assignments"), "UppdragX");
        Assert.Equal("71420 3120 0418", x.GetProperty("timeCodes")[0].GetProperty("text").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await Anon().GetAsync("/api/applications/page/bokning")).StatusCode);
        Assert.Equal("Bokning", (await Get(await Planner(), "/api/applications/page/bokning")).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Applikationssidan_visar_uppdrag_tidkoder_och_kontaktpersoner()
    {
        var page = await Get(Anon(), "/api/applications/page/arendehantering");
        Assert.Equal("Ärendehantering", page.GetProperty("name").GetString());
        Assert.Equal("plattform", page.GetProperty("team").GetProperty("slug").GetString());
        Assert.Equal("Område A", page.GetProperty("object").GetProperty("name").GetString());
        Assert.False(page.GetProperty("canEdit").GetBoolean());
        Assert.Equal(".NET 10", ByName(page.GetProperty("fields"), "Ramverk").GetProperty("value").GetString());
        var x = ByName(page.GetProperty("assignments"), "UppdragX");
        Assert.Equal(2, x.GetProperty("timeCodes").GetArrayLength());
        Assert.True(x.GetProperty("timeCodes")[0].GetProperty("isDefault").GetBoolean());
        Assert.Contains(x.GetProperty("people").EnumerateArray(), p => p.GetProperty("slug").GetString() == "kalle-anka");
        Assert.True(x.GetProperty("plannedYear").GetInt32() > 0);
        Assert.Contains(page.GetProperty("contacts").EnumerateArray(), c => c.GetProperty("name").GetString() == "Karin Holm" && c.GetProperty("kind").GetString() == "Verksamhet");

        // Teamsidan visar teamets applikationer med standardtidkod.
        var team = await Get(Anon(), "/api/teams/page/plattform");
        var app = ByName(team.GetProperty("applications"), "Ärendehantering");
        Assert.Equal("71420 3120 0418", app.GetProperty("timeCode").GetProperty("text").GetString());
        Assert.DoesNotContain(team.GetProperty("applications").EnumerateArray(), a => a.GetProperty("name").GetString() == "Bokning");

        // Personsidan visar tidkoder på uppdragen.
        var kalle = await Get(Anon(), "/api/people/kalle-anka");
        Assert.Contains(kalle.GetProperty("assignments").EnumerateArray(),
            a => a.GetProperty("timeCodes").EnumerateArray().Any(t => t.GetProperty("text").GetString() == "71420 3120 0418"));
    }

    [Fact]
    public async Task Planerare_skapar_ändrar_och_tar_bort_applikation()
    {
        var c = await Planner();
        var ramverk = await FieldId(c, "Ramverk");
        var x = await AssignmentId(c, "UppdragX");
        var created = await Send(c, HttpMethod.Post, "/api/applications", new
        {
            name = "Lönesystem", teamId = (int?)null, devOpsUrl = "https://dev.azure.com/exempel/lon",
            fields = new Dictionary<int, string> { [ramverk] = "Python 3.12" },
            contacts = new[] { new { kind = "It", name = "Kalle Anka", role = "Utvecklare", email = "kalle@exempel.se" } },
            assignmentIds = new[] { x },
        });
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("lonesystem", created.GetProperty("slug").GetString());
        // Nytt värde i ett listfält läggs till i listan.
        Assert.Contains((await Get(c, "/api/applications/fields")).EnumerateArray().First(f => f.GetProperty("id").GetInt32() == ramverk)
            .GetProperty("options").EnumerateArray(), o => o.GetProperty("value").GetString() == "Python 3.12");

        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/applications", new { name = "lönesystem" })).StatusCode);
        Assert.Contains("https://", Detail(await Send(c, HttpMethod.Post, "/api/applications", new { name = "Y", devOpsUrl = "javascript:alert(1)" }, HttpStatusCode.BadRequest)));

        await Send(c, HttpMethod.Put, $"/api/applications/{id}", new
        {
            name = "Lön och HR", fields = new Dictionary<int, string?> { [ramverk] = ".NET 10" },
            contacts = new object[] { new { kind = "It", name = "Kalle Anka", role = "Utvecklare", email = "" }, new { kind = "Verksamhet", name = "Per Ström" } },
            assignmentIds = new[] { x },
        });
        var page = await Get(c, "/api/applications/page/lonesystem");   // gamla adressen fungerar
        Assert.Equal("lon-och-hr", page.GetProperty("slug").GetString());
        // Formuläret skickar hela kontaktpersonen: en tömd e-postadress tas bort.
        var kalle = ByName(page.GetProperty("contacts"), "Kalle Anka");
        Assert.Equal("Utvecklare", kalle.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, kalle.GetProperty("email").ValueKind);
        var log = page.GetProperty("recentChanges")[0].GetProperty("summary").GetString();
        Assert.Contains("Namn: Lönesystem → Lön och HR", log);
        Assert.Contains("Ramverk: Python 3.12 → .NET 10", log);

        // Uppdraget visar applikationen.
        var asg = (await Get(c, "/api/assignments")).EnumerateArray().First(a => a.GetProperty("id").GetInt32() == x);
        Assert.Contains(id, asg.GetProperty("applicationIds").EnumerateArray().Select(e => e.GetInt32()));

        Assert.Equal(HttpStatusCode.Forbidden, (await (await Member()).DeleteAsync($"/api/applications/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/applications/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/applications/page/lonesystem")).StatusCode);
    }

    [Fact]
    public async Task Tidkoder_på_uppdrag_kontrolleras_och_loggas()
    {
        var c = await Planner();
        object Req(params object[] codes) => new { name = "Uppdrag med kod", estimatedHours = 10, timeCodes = codes };

        var bad = await Send(c, HttpMethod.Post, "/api/assignments", Req(new { projKod = "71420", vhtKod = "31.0", specKod = "1" }), HttpStatusCode.BadRequest);
        Assert.Contains("bara innehålla siffror och bokstäver", Detail(bad));
        // Samma tidkod får finnas på flera uppdrag (v1.33.1), även utan SpecKod.
        var shared = await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "Delar kod med UppdragX", estimatedHours = 10, timeCodes = new[] { new { projKod = "71420", vhtKod = "3120", specKod = "0418" } },
        });
        Assert.Equal("71420 3120 0418", shared.GetProperty("timeCodes")[0].GetProperty("text").GetString());
        foreach (var name in new[] { "LCM Nuget paket", "Beställningsportalen" })
        {
            var noSpec = await Send(c, HttpMethod.Post, "/api/assignments", new
            {
                name, estimatedHours = 10, timeCodes = new[] { new { projKod = "9997202", vhtKod = "990115" } },
            });
            Assert.Equal("9997202 990115", noSpec.GetProperty("timeCodes")[0].GetProperty("text").GetString());
        }

        var created = await Send(c, HttpMethod.Post, "/api/assignments", Req(
            new { projKod = "55500", vhtKod = "1000", specKod = "0001", label = "Drift" },
            new { projKod = "55500", vhtKod = "1000", specKod = "0002", isDefault = true }));
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("55500 1000 0002", created.GetProperty("timeCodes")[0].GetProperty("text").GetString());

        // Utan timeCodes i anropet lämnas koderna orörda.
        await Send(c, HttpMethod.Put, $"/api/assignments/{id}", new { name = "Uppdrag med kod", estimatedHours = 20 });
        var asg = (await Get(c, "/api/assignments")).EnumerateArray().First(a => a.GetProperty("id").GetInt32() == id);
        Assert.Equal(2, asg.GetProperty("timeCodes").GetArrayLength());

        // ProjKod med bokstäver sparas med versaler och hittas i sökningen.
        var alpha = await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "Uppdrag med bokstäver", estimatedHours = 10, timeCodes = new[] { new { projKod = "994144it", vhtKod = "3120" } },
        });
        Assert.Equal("994144IT 3120", alpha.GetProperty("timeCodes")[0].GetProperty("text").GetString());
        var found = await Get(c, "/api/search?q=" + Uri.EscapeDataString("994144IT · 3120"));
        var hit = found.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "uppdrag").GetProperty("items")[0];
        Assert.Equal("Uppdrag med bokstäver", hit.GetProperty("title").GetString());
        Assert.Equal("994144IT 3120", hit.GetProperty("timeCode").GetString());

        // Samma kod kan sparas om på samma uppdrag (uppdateras på plats).
        await Send(c, HttpMethod.Put, $"/api/assignments/{id}", new
        {
            name = "Uppdrag med kod", estimatedHours = 20,
            timeCodes = new[] { new { projKod = "55500", vhtKod = "1000", specKod = "0001", label = "Drift och stöd" } },
        });
        var changes = await Get(c, "/api/changes?take=5");
        Assert.Contains(changes.EnumerateArray(), e =>
            e.GetProperty("summary").GetString()!.Contains("Tidkoder: 55500 1000 0002, 55500 1000 0001 (Drift) → 55500 1000 0001 (Drift och stöd)"));
    }

    [Fact]
    public async Task Samma_tidkod_kan_finnas_flera_gånger_på_ett_uppdrag_med_olika_beskrivning()
    {
        var c = await Planner();
        object Req(params object[] codes) => new { name = "Husbehovsfiske", estimatedHours = 0, timeCodes = codes };

        var created = await Send(c, HttpMethod.Post, "/api/assignments", Req(
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del1", isDefault = true },
            new { projKod = "994169it", vhtKod = "990", specKod = "q103", label = "Del2" }));
        var id = created.GetProperty("id").GetInt32();
        var codes = created.GetProperty("timeCodes");
        Assert.Equal(2, codes.GetArrayLength());
        Assert.Equal(["Del1", "Del2"], codes.EnumerateArray().Select(x => x.GetProperty("label").GetString()));
        Assert.All(codes.EnumerateArray(), x => Assert.Equal("994169IT 990 Q103", x.GetProperty("text").GetString()));
        var del2 = codes[1].GetProperty("id").GetInt32();

        // Samma beskrivning två gånger går inte.
        var same = await Send(c, HttpMethod.Put, $"/api/assignments/{id}", Req(
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del1" },
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "del1" }), HttpStatusCode.BadRequest);
        Assert.Contains("finns två gånger med beskrivningen del1", Detail(same));

        // Koden får finnas på ett annat uppdrag också (v1.33.1).
        await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "Annat uppdrag", estimatedHours = 0,
            timeCodes = new[] { new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del3" } },
        });

        // Ny beskrivning på en av raderna uppdaterar raden på plats, den andra rör sig inte.
        var renamed = await Send(c, HttpMethod.Put, $"/api/assignments/{id}", Req(
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del3", isDefault = true },
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del2" }));
        codes = renamed.GetProperty("timeCodes");
        Assert.Equal(["Del3", "Del2"], codes.EnumerateArray().Select(x => x.GetProperty("label").GetString()));
        Assert.Equal(del2, codes[1].GetProperty("id").GetInt32());

        // Sökningen hittar uppdraget en gång.
        var found = await Get(c, "/api/search?q=" + Uri.EscapeDataString("994169IT 990 Q103"));
        var hits = found.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "uppdrag").GetProperty("items");
        Assert.Single(hits.EnumerateArray(), h => h.GetProperty("title").GetString() == "Husbehovsfiske");

        // Tar man bort en av raderna finns den andra kvar.
        var one = await Send(c, HttpMethod.Put, $"/api/assignments/{id}", Req(
            new { projKod = "994169IT", vhtKod = "990", specKod = "Q103", label = "Del2" }));
        Assert.Equal(del2, Assert.Single(one.GetProperty("timeCodes").EnumerateArray()).GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Applikationens_projektkod_visas_på_uppdraget_och_tidkoder_kan_ha_beskrivning()
    {
        var c = await Planner();
        var asg = await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "Uppdrag med beskrivning", estimatedHours = 10,
            timeCodes = new[] { new { projKod = "55600", vhtKod = "1000", description = "Bara fel och driftstöd." } },
        });
        var asgId = asg.GetProperty("id").GetInt32();
        Assert.Equal("Bara fel och driftstöd.", asg.GetProperty("timeCodes")[0].GetProperty("description").GetString());
        var tooLong = await Send(c, HttpMethod.Put, $"/api/assignments/{asgId}", new
        {
            name = "Uppdrag med beskrivning", estimatedHours = 10,
            timeCodes = new[] { new { projKod = "55600", vhtKod = "1000", description = new string('x', 501) } },
        }, HttpStatusCode.BadRequest);
        Assert.Contains("högst 500 tecken", Detail(tooLong));

        // Applikationens projektkod: bokstäver sparas med versaler, beskrivningen är valfri.
        Assert.Contains("siffror och bokstäver", Detail(await Send(c, HttpMethod.Post, "/api/applications",
            new { name = "Fel kod", projKod = "99-41" }, HttpStatusCode.BadRequest)));
        Assert.Contains("Ange projektkoden", Detail(await Send(c, HttpMethod.Post, "/api/applications",
            new { name = "Bara beskrivning", projKodDescription = "Text utan kod" }, HttpStatusCode.BadRequest)));
        var team2 = ByName(await Get(c, "/api/teams"), "Team 2").GetProperty("id").GetInt32();
        var created = await Send(c, HttpMethod.Post, "/api/applications", new
        {
            name = "Ekonomisystem", teamId = team2, projKod = " 994144it ", projKodDescription = "Förvaltning\r\nav ekonomin",
            assignmentIds = new[] { asgId },
        });
        var appId = created.GetProperty("id").GetInt32();

        var page = await Get(c, "/api/applications/page/ekonomisystem");
        Assert.Equal("994144IT", page.GetProperty("projKod").GetString());
        Assert.Equal("Förvaltning\nav ekonomin", page.GetProperty("projKodDescription").GetString());
        Assert.Equal("994144IT", ByName(await Get(c, "/api/applications"), "Ekonomisystem").GetProperty("projKod").GetString());

        // Uppdragssidan visar applikationens team och projektkod, och tidkodens beskrivning.
        var asgPage = await Get(Anon(), $"/api/assignments/{asgId}/page");
        var app = ByName(asgPage.GetProperty("applications"), "Ekonomisystem");
        Assert.Equal("Team 2", app.GetProperty("team").GetProperty("name").GetString());
        Assert.Equal("994144IT", app.GetProperty("projKod").GetString());
        Assert.Equal("Förvaltning\nav ekonomin", app.GetProperty("projKodDescription").GetString());
        Assert.Equal("Bara fel och driftstöd.", asgPage.GetProperty("timeCodes")[0].GetProperty("description").GetString());

        // Sökningen hittar applikationen på projektkoden.
        var search = await Get(Anon(), "/api/search?q=994144it");
        var hit = search.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "applikation")
            .GetProperty("items").EnumerateArray().First(h => h.GetProperty("title").GetString() == "Ekonomisystem");
        Assert.Equal("projektkod", hit.GetProperty("field").GetString());

        // Utan projKod i anropet lämnas den orörd. Tom text tar bort den.
        await Send(c, HttpMethod.Put, $"/api/applications/{appId}", new { name = "Ekonomisystem", teamId = team2, assignmentIds = new[] { asgId } });
        Assert.Equal("994144IT", (await Get(c, "/api/applications/page/ekonomisystem")).GetProperty("projKod").GetString());
        await Send(c, HttpMethod.Put, $"/api/applications/{appId}", new
        {
            name = "Ekonomisystem", teamId = team2, projKod = "", projKodDescription = "", assignmentIds = new[] { asgId },
        });
        page = await Get(c, "/api/applications/page/ekonomisystem");
        Assert.Equal(JsonValueKind.Null, page.GetProperty("projKod").ValueKind);
        var log = page.GetProperty("recentChanges")[0].GetProperty("summary").GetString();
        Assert.Contains("Projektkod: 994144IT → –", log);
        Assert.Contains("beskrivningen av projektkoden ändrades", log);

        // Ändrad beskrivning på tidkoden syns i ändringsloggen.
        await Send(c, HttpMethod.Put, $"/api/assignments/{asgId}", new
        {
            name = "Uppdrag med beskrivning", estimatedHours = 10,
            timeCodes = new[] { new { projKod = "55600", vhtKod = "1000", description = "Fel, drift och stöd." } },
        });
        var changes = await Get(c, "/api/changes?take=5");
        Assert.Contains(changes.EnumerateArray(), e =>
            e.GetProperty("summary").GetString()!.Contains("Uppdrag med beskrivning ändrades: anteckningen om en tidkod ändrades"));
    }

    [Fact]
    public async Task VHTKod_och_SpecKod_kan_ha_bokstäver()
    {
        var c = await Planner();
        var created = await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "Bokstavskod", estimatedHours = 10, timeCodes = new[] { new { projKod = "994144it", vhtKod = " it20 ", specKod = "a1" } },
        });
        Assert.Equal("994144IT IT20 A1", created.GetProperty("timeCodes")[0].GetProperty("text").GetString());
        // Sökningen hittar koden i visningsformatet, även med gemener.
        var search = await Get(Anon(), "/api/search?q=" + Uri.EscapeDataString("994144it · it20"));
        var hit = search.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "uppdrag").GetProperty("items")[0];
        Assert.Equal("Bokstavskod", hit.GetProperty("title").GetString());
        Assert.Equal("994144IT IT20 A1", hit.GetProperty("timeCode").GetString());
    }

    [Fact]
    public async Task Objektet_har_ett_ansvarigt_team_eller_en_ansvarig_resurs()
    {
        var admin = await Admin();
        var teamId = (await Get(admin, "/api/teams")).EnumerateArray().First().GetProperty("id").GetInt32();
        var teamName = (await Get(admin, "/api/teams")).EnumerateArray().First().GetProperty("name").GetString();
        var person = (await Get(admin, "/api/resources")).EnumerateArray().First(r => r.GetProperty("isActive").GetBoolean());
        var personId = person.GetProperty("id").GetInt32();

        // Antingen ett team eller en resurs, aldrig båda, och de ska finnas.
        Assert.Contains("inte båda", Detail(await Send(admin, HttpMethod.Post, "/api/objects",
            new { name = "Ansvar fel", responsibleTeamId = teamId, responsibleResourceId = personId }, HttpStatusCode.BadRequest)));
        Assert.Contains("teamet finns inte", Detail(await Send(admin, HttpMethod.Post, "/api/objects",
            new { name = "Ansvar fel", responsibleTeamId = 99999 }, HttpStatusCode.BadRequest)));

        var obj = await Send(admin, HttpMethod.Post, "/api/objects", new { name = "Ansvarsobjekt", responsibleTeamId = teamId });
        var objId = obj.GetProperty("id").GetInt32();
        Assert.Equal(teamId, obj.GetProperty("responsibleTeamId").GetInt32());
        Assert.Contains($"ansvarig team {teamName}", (await Get(admin, "/api/changes?take=1"))[0].GetProperty("summary").GetString());

        // Uppdragen i objektet visar det ansvariga teamet.
        var c = await Planner();
        var asg = await Send(c, HttpMethod.Post, "/api/assignments", new { name = "Ansvarsuppdrag", objectId = objId, estimatedHours = 5 });
        var asgId = asg.GetProperty("id").GetInt32();
        var page = await Get(Anon(), $"/api/assignments/{asgId}/page");
        Assert.Equal(teamName, page.GetProperty("object").GetProperty("responsibleTeam").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("object").GetProperty("responsiblePerson").ValueKind);

        // Byt till en resurs: teamet försvinner och ändringen loggas.
        var changed = await Send(admin, HttpMethod.Put, $"/api/objects/{objId}", new { name = "Ansvarsobjekt", responsibleResourceId = personId });
        Assert.Equal(JsonValueKind.Null, changed.GetProperty("responsibleTeamId").ValueKind);
        Assert.Equal(personId, changed.GetProperty("responsibleResourceId").GetInt32());
        Assert.Contains($"Ansvarig: team {teamName} → {person.GetProperty("name").GetString()}",
            (await Get(admin, "/api/changes?take=1"))[0].GetProperty("summary").GetString());
        page = await Get(Anon(), $"/api/assignments/{asgId}/page");
        Assert.Equal(JsonValueKind.Null, page.GetProperty("object").GetProperty("responsibleTeam").ValueKind);
        Assert.Equal(person.GetProperty("name").GetString(),
            page.GetProperty("object").GetProperty("responsiblePerson").GetProperty("name").GetString());

        // Utan ansvarig.
        var cleared = await Send(admin, HttpMethod.Put, $"/api/objects/{objId}", new { name = "Ansvarsobjekt" });
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("responsibleResourceId").ValueKind);
    }

    [Fact]
    public async Task Objektets_grundtidkod_gäller_för_uppdrag_utan_egen_tidkod()
    {
        var admin = await Admin();
        // Samma regler som en tidkod: ProjKod och VHTKod behövs, bara siffror och bokstäver, beskrivningen kräver en kod.
        Assert.Contains("ProjKod och VHTKod behövs", Detail(await Send(admin, HttpMethod.Post, "/api/objects",
            new { name = "Fel objekt", type = "Projekt", timeCode = new { projKod = "551" } }, HttpStatusCode.BadRequest)));
        Assert.Contains("VHTKod får bara innehålla siffror och bokstäver", Detail(await Send(admin, HttpMethod.Post, "/api/objects",
            new { name = "Fel objekt", type = "Projekt", timeCode = new { projKod = "551", vhtKod = "31-0" } }, HttpStatusCode.BadRequest)));
        Assert.Contains("Ange grund-tidkoden", Detail(await Send(admin, HttpMethod.Post, "/api/objects",
            new { name = "Fel objekt", type = "Projekt", timeCode = new { description = "Bara text" } }, HttpStatusCode.BadRequest)));
        var obj = await Send(admin, HttpMethod.Post, "/api/objects", new
        {
            name = "AI-studio", type = "Projekt", owner = "Tobias",
            timeCode = new { projKod = " 551ab ", vhtKod = "3120", specKod = "07", description = "AI-projektet" },
        });
        var objId = obj.GetProperty("id").GetInt32();
        var code = obj.GetProperty("timeCode");
        Assert.Equal("551AB", code.GetProperty("projKod").GetString());
        Assert.Equal("551AB 3120 07", code.GetProperty("text").GetString());
        Assert.Contains("(grund-tidkod 551AB 3120 07)", (await Get(admin, "/api/changes?take=1"))[0].GetProperty("summary").GetString());

        var c = await Planner();
        var without = await Send(c, HttpMethod.Post, "/api/assignments", new { name = "AI utan kod", objectId = objId, estimatedHours = 10 });
        var withOwn = await Send(c, HttpMethod.Post, "/api/assignments", new
        {
            name = "AI med kod", objectId = objId, estimatedHours = 10, timeCodes = new[] { new { projKod = "77700", vhtKod = "1" } },
        });

        // Uppdraget utan egen tidkod får objektets grund-tidkod, märkt med objektet.
        var page = await Get(Anon(), $"/api/assignments/{without.GetProperty("id").GetInt32()}/page");
        var inherited = page.GetProperty("inheritedCode");
        Assert.Equal("551AB", inherited.GetProperty("projKod").GetString());
        Assert.Equal("3120", inherited.GetProperty("vhtKod").GetString());
        Assert.Equal("07", inherited.GetProperty("specKod").GetString());
        Assert.Equal("AI-projektet", inherited.GetProperty("description").GetString());
        Assert.Equal("AI-studio", inherited.GetProperty("objectName").GetString());
        Assert.Equal("Projekt", inherited.GetProperty("objectType").GetString());
        Assert.Equal("551AB 3120 07", page.GetProperty("object").GetProperty("timeCode").GetProperty("text").GetString());
        // Har uppdraget en egen tidkod gäller den. Objektets kod syns ändå under kopplingarna.
        var own = await Get(Anon(), $"/api/assignments/{withOwn.GetProperty("id").GetInt32()}/page");
        Assert.Equal(JsonValueKind.Null, own.GetProperty("inheritedCode").ValueKind);
        Assert.Equal("551AB", own.GetProperty("object").GetProperty("timeCode").GetProperty("projKod").GetString());
        // Samma sak i applikationens lista över uppdrag.
        await Send(c, HttpMethod.Post, "/api/applications", new
        {
            name = "AI-portalen", assignmentIds = new[] { without.GetProperty("id").GetInt32(), withOwn.GetProperty("id").GetInt32() },
        });
        var appAsgs = (await Get(Anon(), "/api/applications/page/ai-portalen")).GetProperty("assignments");
        Assert.Equal("3120", ByName(appAsgs, "AI utan kod").GetProperty("inheritedCode").GetProperty("vhtKod").GetString());
        Assert.Equal(JsonValueKind.Null, ByName(appAsgs, "AI med kod").GetProperty("inheritedCode").ValueKind);

        // Sökningen hittar objektet och uppdraget som använder koden, även i visningsformatet.
        var search = await Get(Anon(), "/api/search?q=" + Uri.EscapeDataString("551ab · 3120"));
        var groups = search.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!);
        var objHit = groups["objekt"].GetProperty("items")[0];
        Assert.Equal("tidkod", objHit.GetProperty("field").GetString());
        Assert.Equal("551AB 3120 07", objHit.GetProperty("timeCode").GetString());
        var hits = groups["uppdrag"].GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["AI utan kod"], hits.Select(h => h.GetProperty("title").GetString()));
        Assert.Equal("tidkod från projektet", hits[0].GetProperty("field").GetString());
        Assert.Equal("551AB 3120 07", hits[0].GetProperty("timeCode").GetString());
        Assert.Equal("AI-portalen", groups["applikation"].GetProperty("items")[0].GetProperty("title").GetString());

        // Utan timeCode i anropet lämnas den orörd, en helt tom kod tar bort den (och beskrivningen).
        await Send(admin, HttpMethod.Put, $"/api/objects/{objId}", new { name = "AI-studio", type = "Projekt", owner = "Tobias" });
        Assert.Equal("551AB 3120 07", ByName(await Get(admin, "/api/objects"), "AI-studio").GetProperty("timeCode").GetProperty("text").GetString());
        await Send(admin, HttpMethod.Put, $"/api/objects/{objId}", new
        {
            name = "AI-studio", type = "Projekt", owner = "Tobias", timeCode = new { projKod = "", vhtKod = "", specKod = "", description = "" },
        });
        Assert.Equal(JsonValueKind.Null, ByName(await Get(admin, "/api/objects"), "AI-studio").GetProperty("timeCode").ValueKind);
        var log = (await Get(admin, "/api/changes?take=1"))[0].GetProperty("summary").GetString();
        Assert.Contains("Grund-tidkod: 551AB 3120 07 → –", log);
        Assert.Contains("anteckningen om grund-tidkoden ändrades", log);
        page = await Get(Anon(), $"/api/assignments/{without.GetProperty("id").GetInt32()}/page");
        Assert.Equal(JsonValueKind.Null, page.GetProperty("inheritedCode").ValueKind);

        // JSON tar med grund-tidkoden. Fel i den stoppar importen.
        const string bad = """{ "objects": [ { "name": "AI-studio", "timeCode": { "projKod": "551cd" } } ] }""";
        var rb = await (await admin.PostAsync("/api/import/json?dryRun=false", new StringContent(bad, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(rb.GetProperty("applied").GetBoolean(), rb.ToString());
        Assert.Contains("timeCode", rb.ToString());
        const string doc = """{ "objects": [ { "name": "AI-studio", "timeCode": { "projKod": "551cd", "vhtKod": "0420", "description": "Från filen" } } ] }""";
        var r = await (await admin.PostAsync("/api/import/json?dryRun=false", new StringContent(doc, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());
        var exported = JsonDocument.Parse(await admin.GetStringAsync("/api/export/dataset.json")).RootElement;
        var ai = ByName(exported.GetProperty("objects"), "AI-studio").GetProperty("timeCode");
        Assert.Equal("551CD", ai.GetProperty("projKod").GetString());
        Assert.Equal("0420", ai.GetProperty("vhtKod").GetString());
        Assert.Equal("", ai.GetProperty("specKod").GetString());
        Assert.Equal("Från filen", ai.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Admin_styr_fälten_och_värden_som_används_kan_inte_tas_bort()
    {
        var planner = await Planner();
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.PostAsJsonAsync("/api/applications/fields", new { name = "Databas" })).StatusCode);

        var c = await Admin();
        var field = await Send(c, HttpMethod.Post, "/api/applications/fields", new
        {
            name = "Databas", type = "Lista", options = new[] { new { value = "SQL Server" }, new { value = "PostgreSQL" } },
        });
        var fid = field.GetProperty("id").GetInt32();
        var sql = field.GetProperty("options")[0].GetProperty("id").GetInt32();
        var pg = field.GetProperty("options")[1].GetProperty("id").GetInt32();

        var app = ByName(await Get(c, "/api/applications"), "Rapporttjänst").GetProperty("id").GetInt32();
        await Send(c, HttpMethod.Put, $"/api/applications/{app}", new { name = "Rapporttjänst", fields = new Dictionary<int, string> { [fid] = "SQL Server" } });

        // Byta namn på ett värde ändrar applikationernas värden.
        await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new
        {
            options = new object[] { new { id = sql, value = "Microsoft SQL Server" }, new { id = pg, value = "PostgreSQL" } },
        });
        var page = await Get(c, "/api/applications/page/rapporttjanst");
        Assert.Equal("Microsoft SQL Server", ByName(page.GetProperty("fields"), "Databas").GetProperty("value").GetString());

        var used = await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new { options = new[] { new { id = pg, value = "PostgreSQL" } } }, HttpStatusCode.Conflict);
        Assert.Equal("Värdet Microsoft SQL Server används av 1 applikation och kan inte tas bort. Byt värde på dem först.", Detail(used));

        // Oanvänt värde kan tas bort.
        await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new { options = new[] { new { id = sql, value = "Microsoft SQL Server" } } });
        Assert.Equal(1, ByName(await Get(c, "/api/applications/fields"), "Databas").GetProperty("options").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/applications/fields/{fid}")).StatusCode);
        Assert.DoesNotContain((await Get(c, "/api/applications/page/rapporttjanst")).GetProperty("fields").EnumerateArray(),
            f => f.GetProperty("name").GetString() == "Databas");
    }

    [Fact]
    public async Task Ett_fält_kan_ha_flera_värden_och_larmet_utgår_från_det_som_först_når_slutdatum()
    {
        var c = await Admin();
        // Ramverk har flera värden från början (v1.31).
        Assert.True(ByName(await Get(c, "/api/applications/fields"), "Ramverk").GetProperty("multiple").GetBoolean());

        var field = await Send(c, HttpMethod.Post, "/api/applications/fields", new
        {
            name = "Målramverk", type = "Lista", multiple = true,
            options = new object[]
            {
                new { value = "Plattform 10", lifecycle = "Aktuell", supportEndsOn = "2099-11-01" },
                new { value = "Plattform 8", lifecycle = "Aktuell", supportEndsOn = "2098-11-01" },
                new { value = "Plattform 6", lifecycle = "Utgaende" },
            },
        });
        Assert.True(field.GetProperty("multiple").GetBoolean());
        var fid = field.GetProperty("id").GetInt32();
        var opts = field.GetProperty("options").EnumerateArray().ToDictionary(o => o.GetProperty("value").GetString()!, o => o.GetProperty("id").GetInt32());

        var created = await Send(c, HttpMethod.Post, "/api/applications", new
        {
            name = "NuGet-paketet", fields = new Dictionary<int, string> { [fid] = "plattform 10; Plattform 6\nPlattform 8; Plattform 10" },
        });
        var slug = created.GetProperty("slug").GetString();

        // Värdena står i versionsordning, en gång var och med listans stavning.
        var list = ByName(await Get(c, "/api/applications"), "NuGet-paketet");
        Assert.Equal("Plattform 6\nPlattform 8\nPlattform 10", list.GetProperty("fields").GetProperty(fid.ToString()).GetString());
        var view = ByName((await Get(c, $"/api/applications/page/{slug}")).GetProperty("fields"), "Målramverk");
        Assert.Equal(["Plattform 6", "Plattform 8", "Plattform 10"],
            view.GetProperty("values").EnumerateArray().Select(v => v.GetProperty("value").GetString()));
        // Det strängaste värdet styr larmet.
        Assert.Equal(opts["Plattform 6"], view.GetProperty("optionId").GetInt32());
        Assert.Equal("Utgaende", view.GetProperty("lifecycle").GetString());
        // Varje värde räknas som använt.
        var fieldDto = ByName(await Get(c, "/api/applications/fields"), "Målramverk");
        Assert.All(fieldDto.GetProperty("options").EnumerateArray(), o => Assert.Equal(1, o.GetProperty("used").GetInt32()));

        // Utan det utgående värdet styr det som först når slutdatum.
        var id = list.GetProperty("id").GetInt32();
        await Send(c, HttpMethod.Put, $"/api/applications/{id}", new { name = "NuGet-paketet", fields = new Dictionary<int, string> { [fid] = "Plattform 8\nPlattform 10" } });
        view = ByName((await Get(c, $"/api/applications/page/{slug}")).GetProperty("fields"), "Målramverk");
        Assert.Equal(opts["Plattform 8"], view.GetProperty("optionId").GetInt32());
        Assert.Equal("2098-11-01", view.GetProperty("supportEndsOn").GetString());
        Assert.Equal("Plattform 8, Plattform 10", view.GetProperty("value").GetString());

        // Ett nytt namn på ett värde ändras bara i det värdet.
        await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new
        {
            options = new object[]
            {
                new { id = opts["Plattform 10"], value = "Plattform 10" },
                new { id = opts["Plattform 8"], value = "Plattform 8 LTS" },
                new { id = opts["Plattform 6"], value = "Plattform 6" },
            },
        });
        list = ByName(await Get(c, "/api/applications"), "NuGet-paketet");
        Assert.Equal("Plattform 8 LTS\nPlattform 10", list.GetProperty("fields").GetProperty(fid.ToString()).GetString());
        var log = await Get(c, "/api/changes?take=10");
        Assert.Contains(log.EnumerateArray(), x => x.GetProperty("summary").GetString()!
            .Contains("Målramverk: Plattform 6, Plattform 8, Plattform 10 → Plattform 8, Plattform 10"));

        // Flera värden går inte att stänga av så länge en applikation har mer än ett.
        var refused = await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new { multiple = false }, HttpStatusCode.Conflict);
        Assert.Equal("1 applikation har flera värden i Målramverk. Välj ett värde på dem först.", Detail(refused));
        await Send(c, HttpMethod.Put, $"/api/applications/{id}", new { name = "NuGet-paketet", fields = new Dictionary<int, string> { [fid] = "Plattform 10" } });
        var off = await Send(c, HttpMethod.Put, $"/api/applications/fields/{fid}", new { multiple = false });
        Assert.False(off.GetProperty("multiple").GetBoolean());
        // Utan flera värden är semikolon en del av värdet, som förut.
        await Send(c, HttpMethod.Put, $"/api/applications/{id}", new { name = "NuGet-paketet", fields = new Dictionary<int, string> { [fid] = "A; B" } });
        Assert.Equal("A; B", ByName(await Get(c, "/api/applications"), "NuGet-paketet").GetProperty("fields").GetProperty(fid.ToString()).GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/applications/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/applications/fields/{fid}")).StatusCode);
    }

    [Fact]
    public async Task Uppdragsmatrisen_provkörs_och_kopplar_på_tidkod()
    {
        var c = await Planner();
        var team3 = ByName(await Get(c, "/api/teams"), "Team 3").GetProperty("id").GetInt32();
        string[] columns = ["name", "field:" + await FieldId(c, "Ramverk"), "contactsIt", "projKod", "vhtKod", "specKod", "skip"];
        List<string>[] rows =
        [
            // Redan kopplad till UppdragX.
            ["Ärendehantering", ".NET 10", "Kalle Anka; Anna Svensson", "71420", "3120", "0418", "x"],
            // UppdragX har två tidkoder, det räcker att en stämmer.
            ["Dokumentarkiv", ".NET Framework 4.8", "Erik Lindqvist", "71420", "3120", "0419", ""],
            ["Ny portal", "Vue 3", "Lisa Berg", "60000", "1000", "0001", ""],
            ["Statistik", "", "", "60000", "1000", "0002", ""],
            ["", "Saknar namn", "", "", "", "", ""],
            // VHTKod får bara ha siffror och bokstäver, inte bindestreck.
            ["Mina sidor", "Svelte", "", "71420", "312-0", "0418", ""],
        ];
        var req = new
        {
            columns, rows, teamId = team3, dryRun = true,
            rowOptions = new Dictionary<int, object> { [5] = new { assignment = "none" } },
        };

        var dry = await Send(c, HttpMethod.Post, "/api/import/applications", req);
        Assert.False(dry.GetProperty("applied").GetBoolean());
        var items = dry.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal("Oförändrad", items[0].GetProperty("status").GetString());
        Assert.Equal("linked", items[0].GetProperty("assignmentState").GetString());
        Assert.Equal("Uppdateras", items[1].GetProperty("status").GetString());
        Assert.Equal("link", items[1].GetProperty("assignmentState").GetString());
        Assert.Equal("UppdragX", items[1].GetProperty("assignmentName").GetString());
        Assert.Equal(["kopplas till UppdragX"], items[1].GetProperty("changes").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Ny", items[2].GetProperty("status").GetString());
        Assert.Equal("create", items[2].GetProperty("assignmentState").GetString());
        Assert.Equal("none", items[3].GetProperty("assignmentState").GetString());
        Assert.Equal("Fel", items[4].GetProperty("status").GetString());
        Assert.Contains(items[5].GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("Tidkoden hoppas över"));
        Assert.Contains(items[5].GetProperty("changes").EnumerateArray(), w => w.GetString() == "Ramverk: .NET 10 → Svelte");
        Assert.Equal(2, dry.GetProperty("new").GetInt32());
        Assert.Equal(["Ny portal (60000 1000 0001)"], dry.GetProperty("newAssignments").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("Ramverk: Svelte", dry.GetProperty("newValues").EnumerateArray().Select(e => e.GetString()));
        // Provkörningen ändrar inget.
        Assert.DoesNotContain((await Get(c, "/api/applications")).EnumerateArray(), a => a.GetProperty("name").GetString() == "Ny portal");

        var applied = await Send(c, HttpMethod.Post, "/api/import/applications", new { columns, rows, teamId = team3, dryRun = false, req.rowOptions });
        Assert.True(applied.GetProperty("applied").GetBoolean());
        var apps = await Get(c, "/api/applications");
        var portal = ByName(apps, "Ny portal");
        Assert.Equal(team3, portal.GetProperty("teamId").GetInt32());
        Assert.Equal("Ny portal", portal.GetProperty("assignments")[0].GetProperty("name").GetString());
        Assert.Equal(0, ByName(apps, "Statistik").GetProperty("assignments").GetArrayLength());
        var arende = ByName(apps, "Ärendehantering");
        Assert.Contains(arende.GetProperty("assignments").EnumerateArray(), a => a.GetProperty("name").GetString() == "UppdragX");
        var backlog = ByName(await Get(c, "/api/assignments"), "Ny portal");
        Assert.Equal("Backlogg", backlog.GetProperty("status").GetString());
        Assert.Equal("60000 1000 0001", backlog.GetProperty("timeCodes")[0].GetProperty("text").GetString());

        // Andra gången: inget nytt uppdrag, raden kopplas till uppdraget som skapades.
        var again = await Send(c, HttpMethod.Post, "/api/import/applications", new { columns, rows = rows[..3], dryRun = true });
        Assert.All(again.GetProperty("items").EnumerateArray(), i => Assert.Equal("linked", i.GetProperty("assignmentState").GetString()));
        Assert.Equal(0, again.GetProperty("newAssignments").GetArrayLength());

        var changes = await Get(c, "/api/changes?take=20");
        Assert.Contains(changes.EnumerateArray(), e => e.GetProperty("summary").GetString()!.StartsWith("Uppdragsmatrisen importerades: 2 nya"));
    }

    [Fact]
    public async Task Matrisen_kontrollerar_kolumner_och_behörighet()
    {
        var c = await Planner();
        async Task<string> Error(object body) => Detail(await Send(c, HttpMethod.Post, "/api/import/applications", body, HttpStatusCode.BadRequest));
        List<string>[] rows = [["A", "1"]];
        Assert.Contains("exakt en kolumn till Namn", await Error(new { columns = new[] { "skip", "skip" }, rows }));
        Assert.Contains("ProjKod och VHTKod", await Error(new { columns = new[] { "name", "projKod" }, rows }));
        // SpecKod är valfri: ProjKod och VHTKod räcker.
        var twoCols = await Send(c, HttpMethod.Post, "/api/import/applications", new
        {
            columns = new[] { "name", "projKod", "vhtKod" }, rows = new List<string>[] { ["Nytt system", "55555", "6666"] }, dryRun = true,
        });
        Assert.Equal("55555 6666", twoCols.GetProperty("items")[0].GetProperty("timeCode").GetString());
        // ProjKod kan ha bokstäver och läses in med versaler.
        var alpha = await Send(c, HttpMethod.Post, "/api/import/applications", new
        {
            columns = new[] { "name", "projKod", "vhtKod" }, rows = new List<string>[] { ["Nytt system", "994144it", "6666"] }, dryRun = true,
        });
        Assert.Equal("994144IT 6666", alpha.GetProperty("items")[0].GetProperty("timeCode").GetString());
        Assert.Empty(alpha.GetProperty("items")[0].GetProperty("warnings").EnumerateArray());
        Assert.Contains("Bara admin", await Error(new { columns = new[] { "name", "newField:Databas" }, rows }));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Member()).PostAsJsonAsync("/api/import/applications", new { columns = new[] { "name" }, rows })).StatusCode);

        // Admin får lägga till ett nytt fält direkt från en kolumn.
        var admin = await Admin();
        var r = await Send(admin, HttpMethod.Post, "/api/import/applications", new
        {
            columns = new[] { "name", "newField:Molntjänst" }, rows = new[] { new[] { "Rapporttjänst", "Azure" } }, dryRun = false,
        });
        Assert.Equal(["Molntjänst"], r.GetProperty("newFields").EnumerateArray().Select(e => e.GetString()));
        var page = await Get(admin, "/api/applications/page/rapporttjanst");
        Assert.Equal("Azure", ByName(page.GetProperty("fields"), "Molntjänst").GetProperty("value").GetString());
    }

    private static string[] Lines(string csv) => csv.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n');

    [Fact]
    public async Task Excel_för_uppdrag_och_applikationer()
    {
        var c = Anon();
        var asg = await c.GetStringAsync($"/api/export/assignments.csv?year={DateTime.Now.Year}");
        var lines = Lines(asg);
        Assert.EndsWith(";Beställare;Ansvarig;Tidkod;Applikationer", lines[0]);
        var x = lines.First(l => l.Contains(";UppdragX;"));
        Assert.EndsWith(";\"71420 3120 0418; 71420 3120 0419\";Ärendehantering", x);

        var apps = Lines(await c.GetStringAsync("/api/export/applications.csv"));
        Assert.Equal("Applikation (Namn);Team;Förvaltningsobjekt;Ramverk;JS-ramverk (Frontend);Node-version;Container;Länk till DevOps;" +
                     "Kontaktpersoner IT;Kontaktpersoner Verksamheten;ProjKod;VHTKod;SpecKod;Uppdrag;Beskrivning;Aktiv", apps[0]);
        // En rad per uppdrag som applikationen hör till.
        Assert.Equal(2, apps.Count(l => l.StartsWith("Ärendehantering;")));
        Assert.Contains(apps, l => l.StartsWith("Ärendehantering;Team 1;Område A;.NET 10;Vue 3;22;Ja;") && l.Contains(";71420;3120;0418;UppdragX;"));
    }

    [Fact]
    public async Task Json_med_applikationer_och_tidkoder_går_att_exportera_och_importera()
    {
        var c = await Admin();
        var json = await c.GetStringAsync("/api/export/dataset.json");
        var doc = JsonDocument.Parse(json).RootElement;
        Assert.Contains(doc.GetProperty("applicationFields").EnumerateArray(), f => f.GetProperty("name").GetString() == "Ramverk");
        var arende = ByName(doc.GetProperty("applications"), "Ärendehantering");
        Assert.Equal(".NET 10", arende.GetProperty("fields").GetProperty("Ramverk").GetString());
        var x = ByName(doc.GetProperty("assignments"), "UppdragX");
        Assert.Equal("0418", x.GetProperty("timeCodes")[0].GetProperty("specKod").GetString());
        Assert.Contains("Ärendehantering", x.GetProperty("applications").EnumerateArray().Select(e => e.GetString()));

        var again = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(json, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(again.GetProperty("applied").GetBoolean(), again.ToString());
        Assert.Equal(0, again.GetProperty("newApplications").GetInt32());
        Assert.Equal(10, again.GetProperty("applications").GetInt32());

        const string doc2 = """
        {
          "applicationFields": [ { "name": "Databas", "type": "Lista", "options": ["SQL Server"] } ],
          "applications": [ { "name": "Arkiv 2", "team": "Team 2", "fields": { "Databas": "PostgreSQL" },
                              "contactsIt": [ { "name": "Joe Doe", "email": "joe@exempel.se" } ],
                              "projKod": "77100ark", "projKodDescription": "Arkivprojektet" } ],
          "assignments": [ { "name": "Arkivflytt", "timeCodes": [ { "projKod": "12345", "vhtKod": "0001", "specKod": "0099", "description": "Flytten av arkivet" } ], "applications": ["Arkiv 2"] } ]
        }
        """;
        var r = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(doc2, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());
        var page = await Get(c, "/api/applications/page/arkiv-2");
        Assert.Equal("PostgreSQL", ByName(page.GetProperty("fields"), "Databas").GetProperty("value").GetString());
        Assert.Equal("12345 0001 0099", page.GetProperty("assignments")[0].GetProperty("timeCodes")[0].GetProperty("text").GetString());
        Assert.Equal("Flytten av arkivet", page.GetProperty("assignments")[0].GetProperty("timeCodes")[0].GetProperty("description").GetString());
        Assert.Equal("77100ARK", page.GetProperty("projKod").GetString());
        // Exporten tar med projektkoden och beskrivningarna.
        var exported = JsonDocument.Parse(await c.GetStringAsync("/api/export/dataset.json")).RootElement;
        var arkiv = ByName(exported.GetProperty("applications"), "Arkiv 2");
        Assert.Equal("77100ARK", arkiv.GetProperty("projKod").GetString());
        Assert.Equal("Arkivprojektet", arkiv.GetProperty("projKodDescription").GetString());
        Assert.Equal("Flytten av arkivet", ByName(exported.GetProperty("assignments"), "Arkivflytt").GetProperty("timeCodes")[0].GetProperty("description").GetString());
        // Fel projektkod i filen ger fel.
        const string badCode = """{ "applications": [ { "name": "Arkiv 2", "projKod": "77-100" } ] }""";
        var badApp = await (await c.PostAsync("/api/import/json?dryRun=true", new StringContent(badCode, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains(badApp.GetProperty("errors").EnumerateArray(), e => e.GetString()!.Contains("projKod: Projektkoden får bara"));

        // Samma tidkod på ett annat uppdrag går bra (v1.33.1).
        const string shared = """{ "assignments": [ { "name": "UppdragZ", "timeCodes": [ { "projKod": "12345", "vhtKod": "0001", "specKod": "0099" } ] } ] }""";
        var ok = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(shared, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(ok.GetProperty("applied").GetBoolean());
        Assert.Equal(0, ok.GetProperty("errors").GetArrayLength());
    }

    [Fact]
    public async Task Sök_hittar_tidkoder_teknik_och_kontaktpersoner()
    {
        var c = Anon();
        var byCode = await Get(c, "/api/search?q=" + Uri.EscapeDataString("71420 · 3120 · 0418"));
        var groups = byCode.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!);
        var x = groups["uppdrag"].GetProperty("items").EnumerateArray().First(h => h.GetProperty("title").GetString() == "UppdragX");
        Assert.Equal("tidkod", x.GetProperty("field").GetString());
        Assert.Equal("71420 3120 0418", x.GetProperty("timeCode").GetString());
        Assert.Contains(groups["applikation"].GetProperty("items").EnumerateArray(), h => h.GetProperty("title").GetString() == "Ärendehantering");
        // Träffen visar koden som matchade, inte standardkoden.
        var second = await Get(c, "/api/search?q=0419");
        var x2 = second.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "uppdrag").GetProperty("items")[0];
        Assert.Equal("71420 3120 0419", x2.GetProperty("timeCode").GetString());

        var tech = await Get(c, "/api/search?q=AngularJS");
        var hit = tech.GetProperty("groups")[0].GetProperty("items")[0];
        Assert.Equal("Dokumentarkiv", hit.GetProperty("title").GetString());
        Assert.Equal("teknik", hit.GetProperty("field").GetString());
        Assert.Equal("/applikationer/dokumentarkiv", hit.GetProperty("href").GetString());

        // Inaktiva applikationer syns inte för läsare.
        var bokning = await Get(c, "/api/search?q=Bokning");
        Assert.DoesNotContain(bokning.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() == "applikation");

        var kalle = await Get(c, "/api/search?q=Kalle");
        var person = kalle.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "person").GetProperty("items")[0];
        Assert.Equal("Kalle Anka", person.GetProperty("title").GetString());
    }
}
