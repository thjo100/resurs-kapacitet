using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResursKapacitet.Tests;

/// <summary>Sysselsättning i perioder (v1.15) genom API:t.</summary>
public class EmploymentApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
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

    private static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<JsonElement> Get(HttpClient c, string url) => await Read(await c.GetAsync(url));

    private static StringContent Body(string s) => new(s, System.Text.Encoding.UTF8, "application/json");

    private async Task<int> NewResource(string name)
    {
        var admin = await Admin();
        return (await Read(await admin.PostAsJsonAsync("/api/resources", new { name, employmentPercent = 100 })))
            .GetProperty("id").GetInt32();
    }

    private static JsonElement ResourceIn(JsonElement planning, int id) =>
        planning.GetProperty("resources").EnumerateArray().First(r => r.GetProperty("id").GetInt32() == id);

    private static int[] Capacity(JsonElement resource) =>
        resource.GetProperty("capacity").EnumerateArray().Select(x => x.GetInt32()).ToArray();

    private static object Period(string start, string? end, int percent, string? note = null) =>
        new { startDate = start, endDate = end, percent, note };

    [Fact]
    public async Task Planerare_lägger_in_perioder_och_kapaciteten_räknas_om()
    {
        var id = await NewResource("Petra Period");
        var planner = await Planner();

        var res = await Read(await planner.PutAsJsonAsync($"/api/resources/{id}/employment?year=2027",
            new { periods = new[] { Period("2027-03-15", null, 75, "Föräldraledig") } }));
        var cap = Capacity(res);
        Assert.Equal(144, cap[1]); // feb: 100 %
        Assert.Equal(124, cap[2]); // mars: 75 % från den 15:e, viktat på vardagar
        Assert.Equal(108, cap[3]); // april: 75 %
        Assert.Equal("Föräldraledig", res.GetProperty("employmentPeriods")[0].GetProperty("note").GetString());

        // Alla ser perioden och kapaciteten, men bara planerare och admin ser anteckningen.
        var anon = ResourceIn(await Get(Anon(), "/api/planning?year=2027"), id);
        Assert.Equal(124, Capacity(anon)[2]);
        Assert.Equal(100, anon.GetProperty("employmentPercent").GetInt32());
        var period = anon.GetProperty("employmentPeriods")[0];
        Assert.Equal("2027-03-15", period.GetProperty("startDate").GetString());
        Assert.Equal(JsonValueKind.Null, period.GetProperty("endDate").ValueKind);
        Assert.Equal(75, period.GetProperty("percent").GetInt32());
        Assert.Equal(JsonValueKind.Null, period.GetProperty("note").ValueKind);
        var asPlanner = ResourceIn(await Get(planner, "/api/planning?year=2027"), id);
        Assert.Equal("Föräldraledig", asPlanner.GetProperty("employmentPeriods")[0].GetProperty("note").GetString());

        // Ändringen loggas, utan anteckningen.
        var log = (await Get(planner, $"/api/changes?resourceId={id}")).EnumerateArray().First().GetProperty("summary").GetString();
        Assert.Equal("Petra Period: sysselsättning 75 % 2027-03-15 – tills vidare lades till", log);

        // Samma lista igen ändrar inget och loggas inte.
        await Read(await planner.PutAsJsonAsync($"/api/resources/{id}/employment",
            new { periods = new[] { Period("2027-03-15", null, 75, "Föräldraledig") } }));
        Assert.Equal(log, (await Get(planner, $"/api/changes?resourceId={id}")).EnumerateArray().First().GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Fel_och_behörighet_kontrolleras()
    {
        var id = await NewResource("Olle Överlapp");
        var planner = await Planner();
        var overlap = await planner.PutAsJsonAsync($"/api/resources/{id}/employment",
            new { periods = new[] { Period("2027-01-01", null, 80), Period("2027-06-01", "2027-06-30", 50) } });
        Assert.Equal(HttpStatusCode.BadRequest, overlap.StatusCode);
        Assert.Contains("överlappar", await overlap.Content.ReadAsStringAsync());
        var percent = await planner.PutAsJsonAsync($"/api/resources/{id}/employment", new { periods = new[] { Period("2027-01-01", null, 120) } });
        Assert.Equal(HttpStatusCode.BadRequest, percent.StatusCode);

        var body = new { periods = new[] { Period("2027-01-01", null, 50) } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsJsonAsync($"/api/resources/{id}/employment", body)).StatusCode);
        var kalle = await Login("kalle", "kalle");
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PutAsJsonAsync($"/api/resources/{id}/employment", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PutAsJsonAsync("/api/resources/99999/employment", body)).StatusCode);
    }

    [Fact]
    public async Task Adminformuläret_sparar_perioderna_och_utelämnade_perioder_lämnas_orörda()
    {
        var admin = await Admin();
        var created = await Read(await admin.PostAsJsonAsync("/api/resources",
            new { name = "Ada Admin", employmentPercent = 80, employmentPeriods = new[] { Period("2027-09-01", null, 100) } }));
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal(1, created.GetProperty("employmentPeriods").GetArrayLength());

        // En äldre klient skickar inte med perioderna: de finns kvar.
        var updated = await Read(await admin.PutAsJsonAsync($"/api/resources/{id}", new { name = "Ada Admin", employmentPercent = 60 }));
        Assert.Equal(1, updated.GetProperty("employmentPeriods").GetArrayLength());
        var cap = Capacity(ResourceIn(await Get(admin, "/api/planning?year=2027"), id));
        Assert.Equal(86, cap[0]);  // jan: ordinarie 60 % (160 × 0,6 × 0,9)
        Assert.Equal(144, cap[8]); // sep: 100 %

        var cleared = await Read(await admin.PutAsJsonAsync($"/api/resources/{id}",
            new { name = "Ada Admin", employmentPercent = 60, employmentPeriods = Array.Empty<object>() }));
        Assert.Equal(0, cleared.GetProperty("employmentPeriods").GetArrayLength());
        var log = (await Get(admin, $"/api/changes?resourceId={id}")).EnumerateArray().First().GetProperty("summary").GetString();
        Assert.Contains("sysselsättning: 100 % 2027-09-01 – tills vidare togs bort", log);
    }

    [Fact]
    public async Task Person_och_teamsidan_visar_graden_i_dag_och_anteckningen_bara_för_personen_själv()
    {
        var planner = await Planner();
        var kalle = await Login("kalle", "kalle");
        var me = await Get(kalle, "/api/auth/me");
        var kalleId = me.GetProperty("resourceId").GetInt32();
        var today = DateOnly.FromDateTime(DateTime.Now);
        await Read(await planner.PutAsJsonAsync($"/api/resources/{kalleId}/employment", new
        {
            periods = new[] { Period(today.AddDays(-10).ToString("yyyy-MM-dd"), today.AddDays(60).ToString("yyyy-MM-dd"), 60, "Studier") },
        }));

        var anon = await Get(Anon(), "/api/people/kalle-anka");
        Assert.Equal(100, anon.GetProperty("employmentPercent").GetInt32());
        Assert.Equal(60, anon.GetProperty("employmentNow").GetInt32());
        Assert.Equal(JsonValueKind.Null, anon.GetProperty("employmentPeriods")[0].GetProperty("note").ValueKind);

        var self = await Get(kalle, "/api/people/kalle-anka");
        Assert.Equal("Studier", self.GetProperty("employmentPeriods")[0].GetProperty("note").GetString());

        var team = await Get(Anon(), "/api/teams/page/plattform");
        var member = team.GetProperty("members").EnumerateArray().First(m => m.GetProperty("id").GetInt32() == kalleId);
        Assert.Equal(60, member.GetProperty("employmentNow").GetInt32());
    }

    [Fact]
    public async Task Json_import_och_export_tar_med_perioderna()
    {
        var admin = await Admin();
        const string doc = """
        { "year": 2034, "resources": [ { "name": "Ingrid Import", "employmentPercent": 100,
          "employmentPeriods": [ { "startDate": "2034-04-01", "endDate": "2034-06-30", "percent": 50, "note": "Tjänstledig 50 %" } ] } ] }
        """;
        var r = await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(doc)));
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());
        var ingrid = (await Get(admin, "/api/planning?year=2034")).GetProperty("resources").EnumerateArray()
            .First(x => x.GetProperty("name").GetString() == "Ingrid Import");
        Assert.Equal(72, Capacity(ingrid)[3]); // april: 50 %

        var export = await Get(admin, "/api/export/dataset.json?year=2034");
        var exported = export.GetProperty("resources").EnumerateArray().First(x => x.GetProperty("name").GetString() == "Ingrid Import");
        var p = exported.GetProperty("employmentPeriods")[0];
        Assert.Equal("2034-04-01", p.GetProperty("startDate").GetString());
        Assert.Equal("2034-06-30", p.GetProperty("endDate").GetString());
        Assert.Equal("Tjänstledig 50 %", p.GetProperty("note").GetString());

        // Utan employmentPeriods lämnas perioderna orörda.
        await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body("""{ "resources": [ { "name": "Ingrid Import", "role": "Testare" } ] }""")));
        var again = (await Get(admin, "/api/planning?year=2034")).GetProperty("resources").EnumerateArray()
            .First(x => x.GetProperty("name").GetString() == "Ingrid Import");
        Assert.Equal(1, again.GetProperty("employmentPeriods").GetArrayLength());

        // Överlapp ger fel och ingenting sparas.
        const string bad = """
        { "resources": [ { "name": "Ingrid Import", "employmentPeriods": [
          { "startDate": "2034-01-01", "percent": 80 }, { "startDate": "2034-03-01", "endDate": "2034-03-31", "percent": 0 } ] } ] }
        """;
        var failed = await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(bad)));
        Assert.False(failed.GetProperty("applied").GetBoolean());
        Assert.Contains("överlappar", failed.GetProperty("errors").ToString());
    }
}
