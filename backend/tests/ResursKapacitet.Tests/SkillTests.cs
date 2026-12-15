using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Kompetenskatalogen (v1.16): nyckeln, kopplingen till katalogen och synkroniseringen vid start.</summary>
public class SkillCatalogTests
{
    [Theory]
    [InlineData("Vue.js", "vuejs")]
    [InlineData("VueJS", "vuejs")]
    [InlineData("vue js", "vuejs")]
    [InlineData("  Spring_Boot ", "springboot")]
    [InlineData(".NET", "net")]
    [InlineData("C#", "c#")]
    [InlineData("Tillgänglighet", "tillgänglighet")]
    public void Key_ignores_case_spaces_dots_dashes_and_underscores(string name, string key) =>
        Assert.Equal(key, SkillCatalog.Key(name));

    [Fact]
    public void CleanSkills_removes_duplicates_by_key_and_names_without_letters()
    {
        Assert.Equal(["Vue.js", "React", "C#"], PersonPages.CleanSkills(["Vue.js", " vuejs ", "React", "...", "", "C#", "c #"]));
        Assert.Equal("Spring Boot", SkillCatalog.CleanName("  Spring   Boot "));
        Assert.Null(SkillCatalog.CleanName(" - . "));
    }

    private static (AppDbContext Db, SqliteConnection Conn) NewDb()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        return (db, conn);
    }

    private static List<string> LinkedNames(AppDbContext db, string person) =>
        db.Resources.AsNoTracking().Include(r => r.SkillLinks).ThenInclude(l => l.Skill).Single(r => r.Name == person)
            .SkillLinks.OrderBy(l => l.SortOrder).Select(l => l.Skill!.Name).ToList();

    [Fact]
    public async Task Sync_creates_the_catalog_with_the_most_common_spelling_and_is_idempotent()
    {
        var (db, conn) = NewDb();
        await using var _ = conn;
        db.Resources.AddRange(
            new Resource { Name = "A", Skills = "Vue.js\nReact" },
            new Resource { Name = "B", Skills = "vuejs\nC#" },
            new Resource { Name = "C", Skills = "Vue.js" },
            new Resource { Name = "D" });
        await db.SaveChangesAsync();

        await SkillCatalog.SyncAsync(db, NullLogger.Instance);
        db.ChangeTracker.Clear();

        Assert.Equal(["C#", "React", "Vue.js"], db.Skills.Select(s => s.Name).AsEnumerable().Order(StringComparer.Ordinal));
        Assert.Equal("Vue.js\nC#", db.Resources.Single(r => r.Name == "B").Skills);
        Assert.Equal(["Vue.js", "C#"], LinkedNames(db, "B"));
        Assert.Equal(["Vue.js", "React"], LinkedNames(db, "A"));
        Assert.Equal("Kompetenskatalogen skapades: 3 kompetenser från 3 personer", db.ChangeLog.Single().Summary);

        await SkillCatalog.SyncAsync(db, NullLogger.Instance);
        Assert.Single(db.ChangeLog);
    }

    [Fact]
    public async Task Sync_rebuilds_links_after_a_change_in_an_older_version_and_prunes_unused_skills()
    {
        var (db, conn) = NewDb();
        await using var _ = conn;
        db.Skills.AddRange(
            new Skill { Name = "Vue", Key = "vue", Category = "Ramverk", Aliases = [new SkillAlias { Name = "VueJS", Key = "vuejs" }] },
            new Skill { Name = "Figma", Key = "figma", Category = "Övrigt" });
        db.Resources.AddRange(new Resource { Name = "A", Skills = "Vue\nKafka" }, new Resource { Name = "B", Skills = "Kafka" });
        await db.SaveChangesAsync();
        await SkillCatalog.SyncAsync(db, NullLogger.Instance);
        // Kompetenser som fanns i förväg räknas med.
        Assert.Equal("Kompetenskatalogen skapades: 3 kompetenser från 2 personer", db.ChangeLog.Single().Summary);
        Assert.Equal(["Vue", "Kafka"], LinkedNames(db, "A"));

        // En äldre version ändrar bara texten: A skriver "vuejs" och "Angular" och tar bort Kafka. B tar bort allt.
        await db.Database.ExecuteSqlRawAsync("UPDATE Resources SET Skills = 'Angular\nvuejs' WHERE Name = 'A'");
        await db.Database.ExecuteSqlRawAsync("UPDATE Resources SET Skills = NULL WHERE Name = 'B'");
        db.ChangeTracker.Clear();
        await SkillCatalog.SyncAsync(db, NullLogger.Instance);
        db.ChangeTracker.Clear();

        Assert.Equal(["Angular", "Vue"], LinkedNames(db, "A"));
        Assert.Equal("Angular\nVue", db.Resources.Single(r => r.Name == "A").Skills);
        Assert.Empty(LinkedNames(db, "B"));
        // Kafka har ingen kvar och saknar kategori: borta. Figma har ingen men har en kategori: kvar.
        Assert.Equal(["Angular", "Figma", "Vue"], db.Skills.Select(s => s.Name).AsEnumerable().Order(StringComparer.Ordinal));
        Assert.Equal("Kompetenserna kopplades till katalogen igen för 2 personer", db.ChangeLog.OrderBy(c => c.Id).Last().Summary);
    }
}

/// <summary>Kompetenskatalogen genom API:t (v1.16).</summary>
public class SkillApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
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

    private static JsonElement? Skill(JsonElement list, string name) =>
        list.EnumerateArray().Where(s => s.GetProperty("name").GetString() == name).Cast<JsonElement?>().FirstOrDefault();

    private static List<string> Names(JsonElement array) => array.EnumerateArray().Select(x => x.GetString()!).ToList();

    private async Task<List<string>> SkillsOf(string slug) => Names((await Get(await Admin(), $"/api/people/{slug}")).GetProperty("skills"));

    private async Task<int> SkillId(string name) => Skill(await Get(await Admin(), "/api/skills"), name)!.Value.GetProperty("id").GetInt32();

    private async Task<int> ResourceId(string name) =>
        (await Get(await Admin(), "/api/resources")).EnumerateArray().First(r => r.GetProperty("name").GetString() == name)
            .GetProperty("id").GetInt32();

    private async Task<string> LastLog() =>
        (await Get(await Admin(), "/api/changes?take=1"))[0].GetProperty("summary").GetString()!;

    private async Task SetSkills(HttpClient c, string person, params string[] skills) =>
        await Read(await c.PutAsJsonAsync($"/api/people/{await ResourceId(person)}/profile", new { skills }));

    [Fact]
    public async Task Demodatan_kopplas_till_katalogen_vid_start()
    {
        var list = await Get(Anon(), "/api/skills");
        var vue = Skill(list, "Vue")!.Value;
        Assert.Equal("Ramverk", vue.GetProperty("category").GetString());
        Assert.Contains("Vue.js", Names(vue.GetProperty("aliases")));
        Assert.Equal(JsonValueKind.Null, vue.GetProperty("total").ValueKind);   // bara för planerare
        // Johans "VueJS" och "Node.js" blev Vue och Node.
        Assert.Equal(["Vue", "React", "Node"], await SkillsOf("johan-ek"));
        Assert.Null(Skill(list, "VueJS"));
    }

    [Fact]
    public async Task Katalogen_visar_och_sparar_områdena_i_kompetensmatrisen()
    {
        // Demodatan kopplar Ramverk till Vue. Området visas med vägen från roten och närmaste nyckelkompetens.
        var vue = Skill(await Get(Anon(), "/api/skills"), "Vue")!.Value;
        var place = Assert.Single(vue.GetProperty("nodes").EnumerateArray());
        Assert.Equal(["Systemutvecklare", "Frontend/klient", "Ramverk"], Names(place.GetProperty("path")));
        Assert.Equal("Frontend/klient", place.GetProperty("key").GetString());
        // Grunder i C# är själv nyckelkompetens.
        var net = Skill(await Get(Anon(), "/api/skills"), ".NET")!.Value;
        Assert.Equal("Grunder i C#", net.GetProperty("nodes")[0].GetProperty("key").GetString());

        var model = await Get(Anon(), "/api/competency/model");
        int Node(string title) => model.GetProperty("nodes").EnumerateArray()
            .First(n => n.GetProperty("title").GetString() == title).GetProperty("id").GetInt32();
        var planner = await Planner();
        var sql = await SkillId("SQL Server");
        Assert.Empty(Skill(await Get(Anon(), "/api/skills"), "SQL Server")!.Value.GetProperty("nodes").EnumerateArray());

        await Read(await planner.PutAsJsonAsync($"/api/skills/{sql}", new { nodeIds = new[] { Node("Databas") } }));
        var saved = Skill(await Get(Anon(), "/api/skills"), "SQL Server")!.Value;
        Assert.Equal("Databas", saved.GetProperty("nodes")[0].GetProperty("title").GetString());
        Assert.Equal("Backend/server", saved.GetProperty("nodes")[0].GetProperty("key").GetString());
        Assert.Contains("Område i kompetensmatrisen: – → Systemutvecklare › Backend/server › Databas", await LastLog());
        // Samma koppling som under ✎ på området.
        model = await Get(Anon(), "/api/competency/model");
        Assert.Contains(sql, model.GetProperty("nodes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Databas")
            .GetProperty("skillIds").EnumerateArray().Select(x => x.GetInt32()));

        // Utan nodeIds lämnas områdena orörda, och en tom lista tar bort dem.
        await Read(await planner.PutAsJsonAsync($"/api/skills/{sql}", new { category = "Data" }));
        Assert.Single(Skill(await Get(Anon(), "/api/skills"), "SQL Server")!.Value.GetProperty("nodes").EnumerateArray());
        await Read(await planner.PutAsJsonAsync($"/api/skills/{sql}", new { nodeIds = Array.Empty<int>() }));
        Assert.Empty(Skill(await Get(Anon(), "/api/skills"), "SQL Server")!.Value.GetProperty("nodes").EnumerateArray());

        var bad = await planner.PutAsJsonAsync($"/api/skills/{sql}", new { nodeIds = new[] { 999999 } });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PutAsJsonAsync($"/api/skills/{sql}", new { nodeIds = Array.Empty<int>() })).StatusCode);
    }

    [Fact]
    public async Task Profilen_kopplar_andra_stavningar_till_katalogen_och_lägger_till_nya()
    {
        var kalle = await Kalle();
        await SetSkills(kalle, "Kalle Anka", "vuejs", "Blazor", "c#", "VUE");
        Assert.Equal(["Vue", "Blazor", "C#"], await SkillsOf("kalle-anka"));
        Assert.Contains("ny i katalogen: Blazor", await LastLog());

        var blazor = Skill(await Get(Anon(), "/api/skills"), "Blazor")!.Value;
        Assert.Equal(1, blazor.GetProperty("people").GetInt32());
        Assert.Equal(JsonValueKind.Null, blazor.GetProperty("category").ValueKind);

        // Tar Kalle bort Blazor, som ingen annan har och som saknar kategori, försvinner den ur katalogen.
        await SetSkills(kalle, "Kalle Anka", "Vue", "C#");
        Assert.Null(Skill(await Get(await Planner(), "/api/skills"), "Blazor"));
    }

    [Fact]
    public async Task Dolda_kompetenser_räknas_inte_för_andra()
    {
        var admin = await Admin();
        var sara = await ResourceId("Sara Nilsson");
        await Read(await admin.PutAsJsonAsync($"/api/people/{sara}/profile",
            new { skills = new[] { "Testautomation", "Playwright" }, hiddenSections = new[] { "kompetenser" } }));

        // Kompetensen har en kategori och finns kvar i katalogen, men ingen räknas för andra.
        Assert.Equal(0, Skill(await Get(Anon(), "/api/skills"), "Playwright")!.Value.GetProperty("people").GetInt32());
        var forPlanner = Skill(await Get(await Planner(), "/api/skills"), "Playwright")!.Value;
        Assert.Equal(0, forPlanner.GetProperty("people").GetInt32());
        Assert.Equal(1, forPlanner.GetProperty("total").GetInt32());
        // Sökningen hittar inte heller kompetensen.
        var search = await Get(Anon(), "/api/search?q=Playwright");
        Assert.DoesNotContain(search.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() == "kompetens");
    }

    [Fact]
    public async Task Planerare_slår_ihop_kompetenser_och_ordningen_behålls()
    {
        var admin = await Admin();
        // Lisa har både React 18 och React, Erik bara React 18.
        await Read(await admin.PutAsJsonAsync($"/api/people/{await ResourceId("Lisa Berg")}/profile",
            new { skills = new[] { "UX", "React 18", "Tillgänglighet", "React" } }));
        await Read(await admin.PutAsJsonAsync($"/api/people/{await ResourceId("Erik Lindqvist")}/profile",
            new { skills = new[] { "Angular", "React 18" } }));
        var from = await SkillId("React 18");
        var into = await SkillId("React");

        var planner = await Planner();
        var merged = await Read(await planner.PostAsJsonAsync($"/api/skills/{from}/merge", new { intoId = into }));
        Assert.Equal(2, merged.GetProperty("people").GetInt32());
        Assert.Contains("React 18", Names(merged.GetProperty("skill").GetProperty("aliases")));
        Assert.Equal("Kompetensen React 18 slogs ihop med React (2 personer)", await LastLog());

        Assert.Equal(["UX", "React", "Tillgänglighet"], await SkillsOf("lisa-berg"));
        Assert.Equal(["Angular", "React"], await SkillsOf("erik-lindqvist"));
        // Den gamla stavningen leder nu till React.
        await SetSkills(admin, "Erik Lindqvist", "react 18");
        Assert.Equal(["React"], await SkillsOf("erik-lindqvist"));

        Assert.Equal(HttpStatusCode.BadRequest, (await planner.PostAsJsonAsync($"/api/skills/{into}/merge", new { intoId = into })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PostAsJsonAsync($"/api/skills/{from}/merge", new { intoId = into })).StatusCode);
    }

    [Fact]
    public async Task Planerare_byter_namn_sätter_kategori_och_stavningar()
    {
        var planner = await Planner();
        var id = await SkillId("Figma");
        var res = await Read(await planner.PutAsJsonAsync($"/api/skills/{id}",
            new { name = "Figma Design", category = "Metod", aliases = new[] { "Figma", "figmadesign" } }));
        Assert.Equal("Figma Design", res.GetProperty("skill").GetProperty("name").GetString());
        // Det gamla namnet sparas som stavning. En stavning med samma nyckel som namnet hoppas över.
        Assert.Equal(["Figma"], Names(res.GetProperty("skill").GetProperty("aliases")));
        Assert.Contains("Figma Design", await SkillsOf("lisa-berg"));
        var log = await LastLog();
        Assert.StartsWith("Kompetensen Figma Design ändrades: Namn: Figma → Figma Design, Kategori: Övrigt → Metod", log);
        Assert.EndsWith("(namnet ändrades för 1 person)", log);

        // Namnet eller stavningen får inte redan finnas på en annan kompetens.
        var taken = await planner.PutAsJsonAsync($"/api/skills/{id}", new { name = "react" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Contains("Slå ihop dem i stället", await taken.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,
            (await planner.PutAsJsonAsync($"/api/skills/{id}", new { aliases = new[] { "Vue.js" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await planner.PutAsJsonAsync($"/api/skills/{id}", new { name = " . " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await planner.PutAsJsonAsync($"/api/skills/{id}", new { category = new string('x', 41) })).StatusCode);
    }

    [Fact]
    public async Task Planerare_tar_bort_en_kompetens_från_alla()
    {
        var planner = await Planner();
        var id = await SkillId("Kafka");
        Assert.Equal(HttpStatusCode.NoContent, (await planner.DeleteAsync($"/api/skills/{id}")).StatusCode);
        Assert.DoesNotContain("Kafka", await SkillsOf("joe-doe"));
        Assert.Equal("Kompetensen Kafka togs bort från 1 person", await LastLog());
        Assert.Equal(HttpStatusCode.NotFound, (await planner.DeleteAsync($"/api/skills/{id}")).StatusCode);
    }

    [Fact]
    public async Task Bara_planerare_och_admin_ändrar_katalogen()
    {
        var id = await SkillId("Scrum");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsJsonAsync($"/api/skills/{id}", new { category = "X" })).StatusCode);
        var kalle = await Kalle();
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PutAsJsonAsync($"/api/skills/{id}", new { category = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PostAsJsonAsync($"/api/skills/{id}/merge", new { intoId = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.DeleteAsync($"/api/skills/{id}")).StatusCode);
    }

    [Fact]
    public async Task Söker_på_andra_stavningar()
    {
        var hits = await Get(Anon(), "/api/search?q=MSSQL");
        var group = hits.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "kompetens");
        var hit = group.GetProperty("items")[0];
        Assert.Equal("SQL Server", hit.GetProperty("title").GetString());
        Assert.Equal("andra stavningar", hit.GetProperty("field").GetString());
        Assert.StartsWith("1 person", hit.GetProperty("sub").GetString());
    }

    [Fact]
    public async Task JSON_importerar_och_exporterar_katalogen()
    {
        var admin = await Admin();
        var doc = """
        {
          "skills": [
            { "name": "Blazor WebAssembly", "category": "Ramverk", "aliases": ["Blazor WASM"] },
            { "name": "typescript", "aliases": ["TS"] }
          ],
          "resources": [ { "name": "Ingrid Import", "profile": { "skills": ["blazor wasm", "TS", "Ny Teknik"] } } ]
        }
        """;
        await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(doc)));
        Assert.Equal(["Blazor WebAssembly", "typescript", "Ny Teknik"], await SkillsOf("ingrid-import"));
        // Samma nyckel som TypeScript: kompetensen får filens stavning och stavningen TS.
        var list = await Get(admin, "/api/skills");
        Assert.Null(Skill(list, "TypeScript"));
        Assert.Equal(["TS"], Names(Skill(list, "typescript")!.Value.GetProperty("aliases")));

        var export = await Get(admin, "/api/export/dataset.json");
        var blazor = export.GetProperty("skills").EnumerateArray().First(s => s.GetProperty("name").GetString() == "Blazor WebAssembly");
        Assert.Equal("Ramverk", blazor.GetProperty("category").GetString());
        Assert.Equal(["Blazor WASM"], Names(blazor.GetProperty("aliases")));
        var ingrid = export.GetProperty("resources").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Ingrid Import");
        Assert.Equal(["Blazor WebAssembly", "typescript", "Ny Teknik"], Names(ingrid.GetProperty("profile").GetProperty("skills")));

        // En stavning som en annan kompetens redan har stoppar importen.
        var bad = """{ "skills": [ { "name": "Angular", "aliases": ["Vue.js"] } ] }""";
        var failed = await Read(await admin.PostAsync("/api/import/json?dryRun=false", Body(bad)));
        Assert.False(failed.GetProperty("applied").GetBoolean());
        Assert.Contains(Names(failed.GetProperty("errors")), e => e.Contains("Vue.js används redan av kompetensen Vue"));
    }

    private static List<int> Ids(JsonElement array) => array.EnumerateArray().Select(x => x.GetInt32()).ToList();

    [Fact]
    public async Task Teamsidan_visar_kompetenserna_i_teamet()
    {
        var admin = await Admin();
        var teamId = (await Get(admin, "/api/teams")).EnumerateArray()
            .First(t => t.GetProperty("name").GetString() == "Team 2").GetProperty("id").GetInt32();
        // Sara döljer sina kompetenser och räknas inte.
        var sara = await ResourceId("Sara Nilsson");
        await Read(await admin.PutAsJsonAsync($"/api/people/{sara}/profile",
            new { skills = new[] { "Testautomation", "Playwright" }, hiddenSections = new[] { "kompetenser" } }));

        var page = await Get(Anon(), $"/api/teams/page/{teamId}");
        var names = page.GetProperty("members").EnumerateArray()
            .ToDictionary(m => m.GetProperty("id").GetInt32(), m => m.GetProperty("name").GetString()!);
        var skills = page.GetProperty("skills").EnumerateArray().ToList();
        Assert.NotEmpty(skills);
        Assert.DoesNotContain(skills, s => Ids(s.GetProperty("members")).Contains(sara));
        Assert.DoesNotContain(skills, s => s.GetProperty("name").GetString() == "Playwright");
        // Vanligast först.
        var counts = skills.Select(s => s.GetProperty("members").GetArrayLength()).ToList();
        Assert.Equal(counts.OrderByDescending(c => c), counts);

        // Samma som Utvecklare visar för teamets personer.
        var expected = (await Get(Anon(), "/api/people")).GetProperty("people").EnumerateArray()
            .Where(p => p.GetProperty("team").ValueKind == JsonValueKind.Object && p.GetProperty("team").GetProperty("id").GetInt32() == teamId)
            .SelectMany(p => Names(p.GetProperty("skills")).Select(skill => (skill, name: p.GetProperty("name").GetString()!)))
            .GroupBy(x => x.skill).ToDictionary(g => g.Key, g => g.Select(x => x.name).Order().ToList());
        Assert.Equal(expected.Keys.Order(), skills.Select(s => s.GetProperty("name").GetString()!).Order());
        foreach (var s in skills)
            Assert.Equal(expected[s.GetProperty("name").GetString()!], Ids(s.GetProperty("members")).Select(id => names[id]).Order());

        // Teamet kan dölja kortet.
        var planner = await Planner();
        object Request(string[] hidden) => new
        {
            name = page.GetProperty("name").GetString(), lead = page.GetProperty("lead").GetString(),
            description = page.GetProperty("description").GetString(), color = page.GetProperty("color").GetString(),
            slug = page.GetProperty("slug").GetString(), about = page.GetProperty("about").GetString(),
            orderInfo = page.GetProperty("orderInfo").GetString(),
            links = page.GetProperty("links").EnumerateArray()
                .Select(l => new { label = l.GetProperty("label").GetString(), url = l.GetProperty("url").GetString() }).ToList(),
            hiddenSections = hidden,
        };
        await Read(await planner.PutAsJsonAsync($"/api/teams/{teamId}/page", Request(["kompetenser"])));
        Assert.Equal(JsonValueKind.Null, (await Get(Anon(), $"/api/teams/page/{teamId}")).GetProperty("skills").ValueKind);
        await Read(await planner.PutAsJsonAsync($"/api/teams/{teamId}/page", Request([])));
        Assert.Equal(skills.Count, (await Get(Anon(), $"/api/teams/page/{teamId}")).GetProperty("skills").GetArrayLength());
    }

    [Fact]
    public async Task Planerare_markerar_liknande_namn_som_olika()
    {
        var planner = await Planner();
        var azure = await SkillId("Azure");
        var bus = await SkillId("Azure Service Bus");

        var res = await Read(await planner.PostAsJsonAsync($"/api/skills/{azure}/distinct", new { otherId = bus }));
        Assert.Equal("Azure och Azure Service Bus föreslås inte längre för sammanslagning.", res.GetProperty("message").GetString());
        Assert.Equal([bus], Ids(res.GetProperty("skill").GetProperty("distinct")));
        Assert.Equal("Kompetenserna Azure och Azure Service Bus markerades som olika och föreslås inte för sammanslagning", await LastLog());
        // Paret gäller åt båda hållen, och en gång till ändrar inget.
        await Read(await planner.PostAsJsonAsync($"/api/skills/{bus}/distinct", new { otherId = azure }));
        var list = await Get(planner, "/api/skills");
        Assert.Equal([azure], Ids(Skill(list, "Azure Service Bus")!.Value.GetProperty("distinct")));
        Assert.Equal([bus], Ids(Skill(list, "Azure")!.Value.GetProperty("distinct")));
        // Bara planerare ser paren.
        Assert.Equal(JsonValueKind.Null, Skill(await Get(Anon(), "/api/skills"), "Azure")!.Value.GetProperty("distinct").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await planner.PostAsJsonAsync($"/api/skills/{azure}/distinct", new { otherId = azure })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PostAsJsonAsync($"/api/skills/{azure}/distinct", new { otherId = 99999 })).StatusCode);
        var kalle = await Kalle();
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PostAsJsonAsync($"/api/skills/{azure}/distinct", new { otherId = bus })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.DeleteAsync($"/api/skills/{azure}/distinct/{bus}")).StatusCode);

        // Slås en kompetens ihop följer paren med.
        var admin = await Admin();
        await SetSkills(admin, "Mohammed Ali", ".NET", "Integrationer", "Azure Service Bus", "Azure Functions", "Functions");
        var functions = await SkillId("Functions");
        var azureFunctions = await SkillId("Azure Functions");
        await Read(await planner.PostAsJsonAsync($"/api/skills/{functions}/distinct", new { otherId = bus }));
        await Read(await planner.PostAsJsonAsync($"/api/skills/{functions}/merge", new { intoId = azureFunctions }));
        list = await Get(planner, "/api/skills");
        Assert.Equal([bus], Ids(Skill(list, "Azure Functions")!.Value.GetProperty("distinct")));
        Assert.Equal(new[] { azure, azureFunctions }.Order(), Ids(Skill(list, "Azure Service Bus")!.Value.GetProperty("distinct")));

        // Ångra: paret kan föreslås igen.
        Assert.Equal(HttpStatusCode.NoContent, (await planner.DeleteAsync($"/api/skills/{bus}/distinct/{azureFunctions}")).StatusCode);
        Assert.Equal("Kompetenserna Azure Service Bus och Azure Functions kan föreslås för sammanslagning igen", await LastLog());
        Assert.Equal([azure], Ids(Skill(await Get(planner, "/api/skills"), "Azure Service Bus")!.Value.GetProperty("distinct")));

        // En kompetens som tas bort tar sina par med sig.
        await Read(await planner.PostAsJsonAsync($"/api/skills/{azureFunctions}/distinct", new { otherId = azure }));
        Assert.Equal(HttpStatusCode.NoContent, (await planner.DeleteAsync($"/api/skills/{azureFunctions}")).StatusCode);
        list = await Get(planner, "/api/skills");
        Assert.Null(Skill(list, "Azure Functions"));
        Assert.Equal([bus], Ids(Skill(list, "Azure")!.Value.GetProperty("distinct")));
    }
}
