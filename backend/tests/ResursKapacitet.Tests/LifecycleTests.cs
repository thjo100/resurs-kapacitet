using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

public class LifecycleRuleTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);

    [Fact]
    public void Supportslutet_gör_livscykeln_strängare()
    {
        // Utan datum gäller det som är satt.
        Assert.Equal(OptionLifecycle.Aktuell, Lifecycles.Effective(OptionLifecycle.Aktuell, null, Today));
        Assert.Equal(OptionLifecycle.Utgaende, Lifecycles.Effective(OptionLifecycle.Utgaende, null, Today));
        // Mer än ett år kvar: som satt. Inom ett år: utgående. Passerat: ej supporterad.
        Assert.Equal(OptionLifecycle.Aktuell, Lifecycles.Effective(OptionLifecycle.Aktuell, new DateOnly(2028, 11, 14), Today));
        Assert.Equal(OptionLifecycle.Utgaende, Lifecycles.Effective(OptionLifecycle.Aktuell, new DateOnly(2027, 4, 30), Today));
        Assert.Equal(OptionLifecycle.EjSupporterad, Lifecycles.Effective(OptionLifecycle.Aktuell, new DateOnly(2026, 11, 10), Today));
        Assert.Equal(OptionLifecycle.EjSupporterad, Lifecycles.Effective(OptionLifecycle.Utgaende, Today, Today));
        // Ett beslut om Ej supporterad gäller även om supporten finns kvar.
        Assert.Equal(OptionLifecycle.EjSupporterad, Lifecycles.Effective(OptionLifecycle.EjSupporterad, new DateOnly(2030, 1, 1), Today));
    }

    [Fact]
    public void Texterna_beskriver_livscykeln()
    {
        Assert.Equal("Ej supporterad sedan nov 2026",
            Lifecycles.Describe(OptionLifecycle.EjSupporterad, new DateOnly(2026, 11, 10), Today));
        Assert.Equal("Utgående, support upphör apr 2027",
            Lifecycles.Describe(OptionLifecycle.Utgaende, new DateOnly(2027, 4, 30), Today));
        Assert.Equal("Utgående enligt beslut", Lifecycles.Describe(OptionLifecycle.Utgaende, null, Today));
        Assert.Equal("Ej supporterad", Lifecycles.Describe(OptionLifecycle.EjSupporterad, new DateOnly(2030, 1, 1), Today));
        Assert.Equal("Aktuell, support till nov 2028", Lifecycles.Describe(OptionLifecycle.Aktuell, new DateOnly(2028, 11, 14), Today));
        Assert.Equal("Node-version 20", Lifecycles.Label("Node-version", "20"));
        Assert.Equal(".NET 8", Lifecycles.Label("Ramverk", ".NET 8"));
    }
}

/// <summary>Livscykel på listvärden, varningar och uppgraderingsuppdrag (v1.9).</summary>
public class LifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient Anon() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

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

    private static JsonElement ByName(JsonElement list, string name, string prop = "name") =>
        list.EnumerateArray().First(x => x.GetProperty(prop).GetString() == name);

    private static List<string> Names(JsonElement list, string prop = "name") =>
        list.EnumerateArray().Select(x => x.GetProperty(prop).GetString()!).ToList();

    private async Task<JsonElement> Row(string label) =>
        ByName((await Get(Anon(), "/api/applications/lifecycle")).GetProperty("rows"), label, "label");

    [Fact]
    public async Task Översikten_visar_teknik_som_ska_uppgraderas_i_aktiva_applikationer()
    {
        var overview = await Get(Anon(), "/api/applications/lifecycle");
        Assert.Equal(9, overview.GetProperty("activeApplications").GetInt32());
        var rows = overview.GetProperty("rows");

        var net8 = ByName(rows, ".NET 8", "label");
        Assert.Equal("EjSupporterad", net8.GetProperty("lifecycle").GetString());
        Assert.Equal("Ej supporterad sedan nov 2026", net8.GetProperty("text").GetString());
        // Bokning är inaktiv och räknas inte.
        Assert.Equal(["Integrationsplattform", "Rapporttjänst"], Names(net8.GetProperty("applications")));
        Assert.Equal(["Migrering till .NET 10"], Names(net8.GetProperty("assignments")));
        Assert.Equal(".NET 10", net8.GetProperty("suggestedTarget").GetString());

        var fw = ByName(rows, ".NET Framework 4.8", "label");
        Assert.Equal("Utgående enligt beslut", fw.GetProperty("text").GetString());
        Assert.Contains("Node-version 20", Names(rows, "label"));
        Assert.Contains("AngularJS", Names(rows, "label"));
        // Vue 2 och Node 18 används bara av den inaktiva Bokning.
        Assert.DoesNotContain("Vue 2", Names(rows, "label"));
        Assert.DoesNotContain("Node-version 18", Names(rows, "label"));
        // Ej supporterade först.
        var order = rows.EnumerateArray().Select(r => r.GetProperty("lifecycle").GetString()).ToList();
        Assert.True(order.IndexOf("Utgaende") > order.LastIndexOf("EjSupporterad"));

        // Per team.
        var team1 = (await Get(Anon(), "/api/teams/page/plattform")).GetProperty("tech");
        Assert.Contains(".NET 8", Names(team1, "label"));
        Assert.Equal(["Rapporttjänst"], ByName(team1, ".NET 8", "label").GetProperty("applications").EnumerateArray().Select(e => e.GetString()));
        Assert.DoesNotContain("Integrationsplattform", team1.EnumerateArray().SelectMany(t => t.GetProperty("applications").EnumerateArray()).Select(e => e.GetString()));
    }

    [Fact]
    public async Task Applikationssidan_och_fälten_visar_livscykeln()
    {
        var page = await Get(Anon(), "/api/applications/page/dokumentarkiv");
        var ramverk = ByName(page.GetProperty("fields"), "Ramverk");
        Assert.Equal("Utgaende", ramverk.GetProperty("lifecycle").GetString());
        Assert.Equal("Utgående enligt beslut", ramverk.GetProperty("lifecycleText").GetString());
        Assert.Equal("EjSupporterad", ByName(page.GetProperty("fields"), "JS-ramverk (Frontend)").GetProperty("lifecycle").GetString());
        // Fält utan värde har ingen livscykel.
        Assert.Equal(JsonValueKind.Null, ByName(page.GetProperty("fields"), "Node-version").GetProperty("lifecycle").ValueKind);

        var fields = await Get(Anon(), "/api/applications/fields");
        var net8 = ByName(ByName(fields, "Ramverk").GetProperty("options"), ".NET 8", "value");
        Assert.Equal("Aktuell", net8.GetProperty("lifecycle").GetString());
        Assert.Equal("2026-11-10", net8.GetProperty("supportEndsOn").GetString());
        Assert.Equal("EjSupporterad", net8.GetProperty("effective").GetString());
    }

    [Fact]
    public async Task Admin_sätter_livscykeln_och_den_loggas()
    {
        var admin = await Admin();
        var container = ByName(await Get(admin, "/api/applications/fields"), "Container");
        var id = container.GetProperty("id").GetInt32();
        var options = container.GetProperty("options").EnumerateArray().Select(o => new
        {
            id = o.GetProperty("id").GetInt32(),
            value = o.GetProperty("value").GetString(),
            lifecycle = o.GetProperty("value").GetString() == "Nej" ? "EjSupporterad" : "Aktuell",
            supportEndsOn = (string?)null,
        }).ToList();

        // Planerare får inte ändra fälten.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await Planner()).PutAsJsonAsync($"/api/applications/fields/{id}", new { options })).StatusCode);

        var saved = await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { options });
        var nej = ByName(saved.GetProperty("options"), "Nej", "value");
        Assert.Equal("EjSupporterad", nej.GetProperty("effective").GetString());
        Assert.Equal("Ej supporterad", nej.GetProperty("text").GetString());
        var log = await Get(admin, "/api/changes?take=5");
        Assert.Contains(log.EnumerateArray(), e => e.GetProperty("summary").GetString()!.Contains("Nej: Aktuell → Ej supporterad"));
        Assert.Contains("Dokumentarkiv", Names((await Row("Nej")).GetProperty("applications")));

        // En äldre klient som bara skickar värdena ändrar inte livscykeln.
        var plain = options.Select(o => new { o.id, o.value }).ToList();
        var again = await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}", new { options = plain });
        Assert.Equal("EjSupporterad", ByName(again.GetProperty("options"), "Nej", "value").GetProperty("lifecycle").GetString());

        // Tillbaka till Aktuell, och ett orimligt datum stoppas.
        var bad = options.Select(o => new { o.id, o.value, lifecycle = "Aktuell", supportEndsOn = (string?)"1900-01-01" }).ToList();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/applications/fields/{id}", new { options = bad })).StatusCode);
        await Send(admin, HttpMethod.Put, $"/api/applications/fields/{id}",
            new { options = options.Select(o => new { o.id, o.value, lifecycle = "Aktuell" }) });
        Assert.DoesNotContain("Nej", Names((await Get(Anon(), "/api/applications/lifecycle")).GetProperty("rows"), "label"));
    }

    [Fact]
    public async Task Uppgraderingsuppdrag_skapas_kopplas_och_kan_ångras()
    {
        var c = await Planner();
        var net8 = await Row(".NET 8");
        var optionId = net8.GetProperty("optionId").GetInt32();
        var rapport = ByName(net8.GetProperty("applications"), "Rapporttjänst");
        var integration = ByName(net8.GetProperty("applications"), "Integrationsplattform").GetProperty("id").GetInt32();
        var migration = ByName(net8.GetProperty("assignments"), "Migrering till .NET 10").GetProperty("id").GetInt32();

        // Läsare och teammedlemmar får inte skapa uppdrag.
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Member()).PostAsJsonAsync("/api/applications/upgrades",
            new { optionId, items = new[] { new { name = "X", applicationIds = new[] { integration } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/applications/upgrades",
            new { optionId, items = new[] { new { name = " ", applicationIds = new[] { integration } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/applications/upgrades",
            new { optionId = 99999, items = new[] { new { name = "X" } } })).StatusCode);

        var result = await Send(c, HttpMethod.Post, "/api/applications/upgrades", new
        {
            optionId, target = ".NET 10", requester = "Karin Holm", place = "top",
            items = new[]
            {
                new
                {
                    name = "Uppgradera Rapporttjänst till .NET 10", applicationIds = new[] { rapport.GetProperty("id").GetInt32() },
                    objectId = rapport.GetProperty("objectId").GetInt32(), estimatedHours = 80,
                },
            },
            linkAssignmentId = migration, linkApplicationIds = new[] { integration },
        });
        var created = result.GetProperty("created")[0];
        var createdId = created.GetProperty("id").GetInt32();
        Assert.Equal("Backlogg", created.GetProperty("status").GetString());
        Assert.Equal(".NET 8", created.GetProperty("upgradeFrom").GetString());
        Assert.Equal([integration], result.GetProperty("linkedApplicationIds").EnumerateArray().Select(e => e.GetInt32()));

        // Överst i backloggen, kopplad till applikationen, och båda applikationerna har nu ett uppdrag.
        var planning = await Get(c, $"/api/planning?year={DateTime.Now.Year}");
        var asg = planning.GetProperty("assignments").EnumerateArray().First(a => a.GetProperty("id").GetInt32() == createdId);
        Assert.Equal(1, asg.GetProperty("priority").GetInt32());
        Assert.Equal(optionId, asg.GetProperty("upgradeOptionId").GetInt32());
        Assert.Equal("Karin Holm", asg.GetProperty("requester").GetString());
        Assert.Contains("till .NET 10", asg.GetProperty("description").GetString());
        var after = await Row(".NET 8");
        Assert.All(after.GetProperty("applications").EnumerateArray(), a => Assert.NotEqual(0, a.GetProperty("assignmentIds").GetArrayLength()));
        Assert.Equal(2, after.GetProperty("assignments").GetArrayLength());
        var page = await Get(c, "/api/applications/page/rapporttjanst");
        Assert.Contains(page.GetProperty("assignments").EnumerateArray(), a => a.GetProperty("upgradeOptionId").ValueKind == JsonValueKind.Number);

        var log = (await Get(c, "/api/changes?take=10")).EnumerateArray().Select(e => e.GetProperty("summary").GetString()!).ToList();
        Assert.Contains(log, s => s.StartsWith("Uppgraderingsuppdrag Uppgradera Rapporttjänst till .NET 10 skapades (80 h, Backlogg, Rapporttjänst): .NET 8 till .NET 10"));
        Assert.Contains(log, s => s == "Integrationsplattform kopplades till uppdrag Migrering till .NET 10 (uppgradering av .NET 8)");

        // Ångra: uppdraget tas bort och kopplingen försvinner.
        var undo = await Send(c, HttpMethod.Post, "/api/applications/upgrades/undo",
            new { assignmentIds = new[] { createdId }, linkAssignmentId = migration, linkApplicationIds = new[] { integration } });
        Assert.Equal(1, undo.GetProperty("removed").GetInt32());
        Assert.Equal(1, undo.GetProperty("unlinked").GetInt32());
        var restored = await Row(".NET 8");
        Assert.All(restored.GetProperty("applications").EnumerateArray(), a => Assert.Equal(0, a.GetProperty("assignmentIds").GetArrayLength()));
        Assert.Equal(["Migrering till .NET 10"], Names(restored.GetProperty("assignments")));

        // Ångra tar inte bort vanliga uppdrag.
        var x = ByName(planning.GetProperty("assignments"), "UppdragX").GetProperty("id").GetInt32();
        Assert.Equal(0, (await Send(c, HttpMethod.Post, "/api/applications/upgrades/undo", new { assignmentIds = new[] { x } }))
            .GetProperty("removed").GetInt32());
    }

    [Fact]
    public async Task Målet_skrivs_med_fältnamnet_när_värdet_är_ett_versionsnummer()
    {
        var c = await Admin();
        var optionId = (await Row("Node-version 20")).GetProperty("optionId").GetInt32();
        var result = await Send(c, HttpMethod.Post, "/api/applications/upgrades",
            new { optionId, target = "24", items = new[] { new { name = "Uppgradera Node", applicationIds = Array.Empty<int>() } } });
        var created = result.GetProperty("created")[0];
        Assert.Equal("Uppgradering från Node-version 20 till Node-version 24.", created.GetProperty("description").GetString());
        var log = (await Get(c, "/api/changes?take=5")).EnumerateArray().Select(e => e.GetProperty("summary").GetString()!).ToList();
        Assert.Contains(log, s => s == "Uppgraderingsuppdrag Uppgradera Node skapades (0 h, Backlogg): Node-version 20 till Node-version 24");
        await Send(c, HttpMethod.Post, "/api/applications/upgrades/undo", new { assignmentIds = new[] { created.GetProperty("id").GetInt32() } });
    }

    [Fact]
    public async Task Json_har_livscykel_på_fältvärden_och_uppgradering_på_uppdrag()
    {
        var c = await Admin();
        var json = await c.GetStringAsync("/api/export/dataset.json");
        var doc = JsonDocument.Parse(json).RootElement;
        var ramverk = ByName(doc.GetProperty("applicationFields"), "Ramverk");
        var net8 = ByName(ramverk.GetProperty("lifecycle"), ".NET 8", "value");
        Assert.Equal("Aktuell", net8.GetProperty("status").GetString());
        Assert.Equal("2026-11-10", net8.GetProperty("supportEndsOn").GetString());
        // Container har inga livscykler och ingen lista i filen.
        Assert.False(ByName(doc.GetProperty("applicationFields"), "Container").TryGetProperty("lifecycle", out _));
        var upgrade = ByName(doc.GetProperty("assignments"), "Migrering till .NET 10").GetProperty("upgrade");
        Assert.Equal("Ramverk", upgrade.GetProperty("field").GetString());
        Assert.Equal(".NET 8", upgrade.GetProperty("value").GetString());

        // Samma fil igen ändrar inget och ger inga fel.
        var again = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(json, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(again.GetProperty("applied").GetBoolean(), again.ToString());

        const string doc2 = """
        {
          "applicationFields": [ { "name": "Ramverk", "lifecycle": [
            { "value": "Java 21 (Spring Boot)", "status": "Ej supporterad" },
            { "value": "Java 25", "supportEndsOn": "2033-09-30" } ] } ],
          "assignments": [ { "name": "Javauppgradering", "upgrade": { "field": "Ramverk", "value": "Java 21 (Spring Boot)" } } ]
        }
        """;
        var r = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(doc2, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());
        var java = await Row("Java 21 (Spring Boot)");
        Assert.Equal("EjSupporterad", java.GetProperty("lifecycle").GetString());
        Assert.Equal(["E-tjänster"], Names(java.GetProperty("applications")));
        Assert.Equal(["Javauppgradering"], Names(java.GetProperty("assignments")));
        Assert.Contains("Java 25", java.GetProperty("targets").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Java 25", java.GetProperty("suggestedTarget").GetString());

        // Okänt värde ger fel och inget sparas.
        const string bad = """{ "assignments": [ { "name": "Y", "upgrade": { "field": "Ramverk", "value": "Cobol" } } ] }""";
        var badResult = await (await c.PostAsync("/api/import/json?dryRun=false", new StringContent(bad, System.Text.Encoding.UTF8, "application/json")))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(badResult.GetProperty("applied").GetBoolean());
        Assert.Contains("Cobol", badResult.GetProperty("errors")[0].GetString());
    }
}
