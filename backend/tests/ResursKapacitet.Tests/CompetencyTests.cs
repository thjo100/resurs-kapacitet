using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Kompetensmatrisen (v1.19): träd, Kod-vyn, kurser, inställningar, import och behörigheter.</summary>
public class CompetencyTests(ApiFactory factory) : IClassFixture<ApiFactory>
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
    // Demons planerare är också utbildningssamordnare (v1.18).
    private Task<HttpClient> Coordinator() => Login("planerare", "planerare");
    private Task<HttpClient> Kalle() => Login("kalle", "kalle");

    private static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return res.StatusCode == HttpStatusCode.NoContent ? default : await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<string> Error(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
    }

    private async Task<JsonElement> Model() => await Read(await Anon().GetAsync("/api/competency/model"));

    private static List<JsonElement> Nodes(JsonElement model) => model.GetProperty("nodes").EnumerateArray().ToList();

    private static JsonElement Node(JsonElement model, string title) =>
        Nodes(model).First(n => n.GetProperty("title").GetString() == title);

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static List<string> Children(JsonElement model, int parentId) => Nodes(model)
        .Where(n => n.GetProperty("parentId").ValueKind == JsonValueKind.Number && n.GetProperty("parentId").GetInt32() == parentId)
        .OrderBy(n => n.GetProperty("sortOrder").GetInt32()).Select(n => n.GetProperty("title").GetString()!).ToList();

    private async Task<string> LastLog() =>
        (await Read(await (await Admin()).GetAsync("/api/changes?take=1")))[0].GetProperty("summary").GetString()!;

    private async Task<int> NewTree(string title, string outline)
    {
        var c = await Coordinator();
        var created = await Read(await c.PostAsJsonAsync("/api/competency/nodes/outline", new { parentId = (int?)null, text = title + "\n" + outline }));
        return Id(created[0]);
    }

    [Fact]
    public async Task Demodatan_har_ett_träd_med_nyckelkompetenser_kopplingar_och_kurser()
    {
        var m = await Model();
        var root = Node(m, "Systemutvecklare");
        Assert.Equal(JsonValueKind.Null, root.GetProperty("parentId").ValueKind);
        Assert.Contains("Grunder i C#", Children(m, Id(root)));
        var csharp = Node(m, "Grunder i C#");
        Assert.True(csharp.GetProperty("isKeyCompetency").GetBoolean());
        Assert.Equal("Kärnkompetens", csharp.GetProperty("competencyType").GetString());
        Assert.Equal("Hog", Node(m, "Async/await").GetProperty("priority").GetString());
        Assert.Equal(6, m.GetProperty("levels").GetArrayLength());
        Assert.Equal(["Kärnkompetens", "Breddkompetens"], m.GetProperty("types").EnumerateArray().Select(t => t.GetString()));
        // Kopplade kompetenser med antal och fokusområden med områdesansvariga.
        var skills = m.GetProperty("skills").EnumerateArray().ToList();
        Assert.Contains(skills, s => s.GetProperty("name").GetString() == ".NET" && s.GetProperty("people").GetInt32() >= 2);
        Assert.Contains(m.GetProperty("focusAreas").EnumerateArray(), f => f.GetProperty("name").GetString() == "Frontend");
        var course = m.GetProperty("courses").EnumerateArray().First(c => c.GetProperty("title").GetString() == "Async/await i praktiken");
        Assert.Equal("Kalle Anka", course.GetProperty("teacherResource").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Bara_utbildningssamordnare_och_admin_får_ändra()
    {
        var body = new { parentId = (int?)null, title = "Testare" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PostAsJsonAsync("/api/competency/nodes", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PostAsJsonAsync("/api/competency/nodes", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PutAsJsonAsync("/api/competency/settings", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await Coordinator()).PostAsJsonAsync("/api/competency/import/preview", new { data = new { } })).StatusCode);
        var created = await Read(await (await Admin()).PostAsJsonAsync("/api/competency/nodes", new { parentId = (int?)null, title = "Admins träd" }));
        Assert.Equal("Trädet Admins träd skapades i kompetensmatrisen", await LastLog());
        await Read(await (await Admin()).DeleteAsync($"/api/competency/nodes/{Id(created)}"));
    }

    [Fact]
    public async Task Område_kan_ändras_med_alla_fält_och_loggas()
    {
        var c = await Coordinator();
        var root = await NewTree("Ändra", "  Frontend\n    Vue");
        var m = await Model();
        var vue = Id(Node(m, "Vue"));
        var skillId = m.GetProperty("skills").EnumerateArray().First(s => s.GetProperty("name").GetString() == ".NET").GetProperty("id").GetInt32();
        var focus = (await Read(await Anon().GetAsync("/api/focus-areas"))).EnumerateArray().First().GetProperty("id").GetInt32();
        var saved = await Read(await c.PutAsJsonAsync($"/api/competency/nodes/{vue}", new
        {
            title = "Vue 3", priority = "Hög", descriptionHtml = "<p>Ramverket <script>alert(1)</script>vi använder.</p>",
            links = new[] { new { title = "Docs", url = "https://vuejs.org" } }, isKeyCompetency = true, competencyType = "Breddkompetens",
            skillIds = new[] { skillId }, focusAreaId = focus,
        }));
        Assert.Equal("Vue 3", saved.GetProperty("title").GetString());
        Assert.Equal("Hog", saved.GetProperty("priority").GetString());
        Assert.DoesNotContain("script", saved.GetProperty("descriptionHtml").GetString());
        Assert.Equal([skillId], saved.GetProperty("skillIds").EnumerateArray().Select(x => x.GetInt32()));
        var log = await LastLog();
        Assert.StartsWith("Området Ändra › Frontend › Vue 3 ändrades:", log);
        Assert.Contains("Prioritet: – → Hög", log.Replace("(tom)", "–"));

        Assert.Contains("Länken", await Error(await c.PutAsJsonAsync($"/api/competency/nodes/{vue}",
            new { title = "Vue", links = new[] { new { title = "x", url = "javascript:alert(1)" } } })));
        Assert.Contains("kompetenstyp", await Error(await c.PutAsJsonAsync($"/api/competency/nodes/{vue}",
            new { title = "Vue", isKeyCompetency = true, competencyType = "Okänd" })));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Ingen_nyckelkompetens_under_en_annan()
    {
        var c = await Coordinator();
        var root = await NewTree("Nyckel", "  Server\n    Tjänster\n  Klient");
        var m = await Model();
        int backend = Id(Node(m, "Server")), apis = Id(Node(m, "Tjänster")), frontend = Id(Node(m, "Klient"));
        await Read(await c.PutAsJsonAsync($"/api/competency/nodes/{backend}", new { title = "Server", isKeyCompetency = true, competencyType = "Kärnkompetens" }));
        Assert.Contains("ligger under nyckelkompetensen Server", await Error(await c.PutAsJsonAsync($"/api/competency/nodes/{apis}",
            new { title = "Tjänster", isKeyCompetency = true, competencyType = "Kärnkompetens" })));
        // Att flytta en nyckelkompetens in under en annan stoppas också.
        await Read(await c.PutAsJsonAsync($"/api/competency/nodes/{frontend}", new { title = "Klient", isKeyCompetency = true, competencyType = "Kärnkompetens" }));
        Assert.Contains("nyckelkompetens", await Error(await c.PostAsJsonAsync($"/api/competency/nodes/{frontend}/move", new { parentId = backend, index = 0 })));
        // Och samma sak i Kod-vyn.
        Assert.Contains("nyckelkompetens", await Error(await c.PutAsJsonAsync($"/api/competency/trees/{root}", new
        {
            nodes = new object[]
            {
                new { key = root.ToString(), parentKey = (string?)null, title = "Nyckel" },
                new { key = backend.ToString(), parentKey = root.ToString(), title = "Server" },
                new { key = frontend.ToString(), parentKey = backend.ToString(), title = "Klient" },
                new { key = apis.ToString(), parentKey = backend.ToString(), title = "Tjänster" },
            },
        })));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Flytta_byter_ordning_och_förälder_men_inte_in_under_sig_självt()
    {
        var c = await Coordinator();
        var root = await NewTree("Flytt", "  A\n    A1\n  B\n  C");
        var m = await Model();
        int a = Id(Node(m, "A")), b = Id(Node(m, "B")), c1 = Id(Node(m, "C")), a1 = Id(Node(m, "A1"));
        await Read(await c.PostAsJsonAsync($"/api/competency/nodes/{c1}/move", new { parentId = root, index = 0 }));
        Assert.Equal(["C", "A", "B"], Children(await Model(), root));
        Assert.Equal("Området Flytt › C fick plats 1 av 3", await LastLog());
        await Read(await c.PostAsJsonAsync($"/api/competency/nodes/{b}/move", new { parentId = a, index = 0 }));
        m = await Model();
        Assert.Equal(["B", "A1"], Children(m, a));
        Assert.Equal(["C", "A"], Children(m, root));
        Assert.Contains("sig självt", await Error(await c.PostAsJsonAsync($"/api/competency/nodes/{a}/move", new { parentId = a1, index = 0 })));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Kod_vyn_behåller_id_beskrivning_och_kurser_vid_namnbyte_och_flytt()
    {
        var c = await Coordinator();
        var root = await NewTree("Kod", "  Webb\n    Märkspråk\n    Stilmallar\n  Bakände\n    Lagring\n  Gammalt\n    Bort");
        var m = await Model();
        int frontend = Id(Node(m, "Webb")), html = Id(Node(m, "Märkspråk")), css = Id(Node(m, "Stilmallar")), backend = Id(Node(m, "Bakände")),
            db = Id(Node(m, "Lagring")), old = Id(Node(m, "Gammalt")), gone = Id(Node(m, "Bort"));
        await Read(await c.PutAsJsonAsync($"/api/competency/nodes/{db}", new { title = "Lagring", descriptionHtml = "<p>SQL och EF</p>" }));
        var course = await Read(await c.PostAsJsonAsync("/api/competency/courses",
            new { nodeId = db, title = "SQL-kurs", start = DateTime.UtcNow.AddDays(3) }));
        var goneCourse = await Read(await c.PostAsJsonAsync("/api/competency/courses",
            new { nodeId = gone, title = "Kurs som försvinner", start = DateTime.UtcNow.AddDays(3) }));

        // Databas byter namn och flyttas till Webb, Stilmallar får prioritet, Gammalt och Bort tas bort och ett nytt område läggs till.
        // Bort ligger under Gammalt men flyttas först till Bakände, så den tas inte bort med Gammalt.
        var model = await Read(await c.PutAsJsonAsync($"/api/competency/trees/{root}", new
        {
            nodes = new object[]
            {
                new { key = root.ToString(), parentKey = (string?)null, title = "Kod", priority = (string?)null },
                new { key = frontend.ToString(), parentKey = root.ToString(), title = "Webb", priority = (string?)null },
                new { key = html.ToString(), parentKey = frontend.ToString(), title = "Märkspråk", priority = (string?)null },
                new { key = css.ToString(), parentKey = frontend.ToString(), title = "Stilmallar", priority = "Hog" },
                new { key = db.ToString(), parentKey = frontend.ToString(), title = "Lagringar", priority = (string?)null },
                new { key = backend.ToString(), parentKey = root.ToString(), title = "Bakände", priority = (string?)null },
                new { key = gone.ToString(), parentKey = backend.ToString(), title = "Bort", priority = (string?)null },
                new { key = "n1", parentKey = backend.ToString(), title = "Gränssnitt", priority = "Medel" },
            },
        }));
        Assert.Equal(["Märkspråk", "Stilmallar", "Lagringar"], Children(model, frontend));
        Assert.Equal(["Bort", "Gränssnitt"], Children(model, backend));
        Assert.DoesNotContain(Nodes(model), n => Id(n) == old);
        var renamed = Node(model, "Lagringar");
        Assert.Equal(db, Id(renamed));
        Assert.Equal("<p>SQL och EF</p>", renamed.GetProperty("descriptionHtml").GetString());
        Assert.Equal("Hog", Node(model, "Stilmallar").GetProperty("priority").GetString());
        Assert.Equal("Medel", Node(model, "Gränssnitt").GetProperty("priority").GetString());
        var courses = model.GetProperty("courses").EnumerateArray().ToList();
        Assert.Contains(courses, x => Id(x) == Id(course) && x.GetProperty("nodeId").GetInt32() == db);
        Assert.Contains(courses, x => Id(x) == Id(goneCourse));
        Assert.Equal("Trädet Kod ändrades i Kod-vyn: 1 nytt område, 1 nytt namn, 2 flyttade, 1 ny prioritet, 1 borttaget", await LastLog());

        // Nu tas Bort bort, med sin kurs.
        model = await Read(await c.PutAsJsonAsync($"/api/competency/trees/{root}", new
        {
            nodes = new object[] { new { key = root.ToString(), parentKey = (string?)null, title = "Kod" } },
        }));
        Assert.Single(Nodes(model), n => Id(n) == root);
        Assert.DoesNotContain(model.GetProperty("courses").EnumerateArray(), x => Id(x) == Id(goneCourse) || Id(x) == Id(course));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Kod_vyn_tar_inte_områden_från_ett_annat_träd()
    {
        var c = await Coordinator();
        var root = await NewTree("Eget", "  X");
        var other = Id(Node(await Model(), "Async/await"));
        Assert.Contains("annat träd", await Error(await c.PutAsJsonAsync($"/api/competency/trees/{root}", new
        {
            nodes = new object[]
            {
                new { key = root.ToString(), parentKey = (string?)null, title = "Eget" },
                new { key = other.ToString(), parentKey = root.ToString(), title = "Stulen" },
            },
        })));
        Assert.Contains("Första raden", await Error(await c.PutAsJsonAsync($"/api/competency/trees/{root}",
            new { nodes = new object[] { new { key = "n1", parentKey = (string?)null, title = "Ny rot" } } })));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Klistra_in_tolkar_prioriteter_och_indrag()
    {
        var items = Competency.ParseOutline("Rot\n  - [Hög] A\n    [2] A1\n  * (låg) B\n  [Ingen] C\n", out var error);
        Assert.Null(error);
        var root = Assert.Single(items);
        Assert.Equal(["A", "B", "C"], root.Children.Select(i => i.Title));
        Assert.Equal(ResursKapacitet.Api.Data.CompetencyPriority.Hog, root.Children[0].Priority);
        Assert.Equal(ResursKapacitet.Api.Data.CompetencyPriority.Medel, root.Children[0].Children[0].Priority);
        Assert.Equal(ResursKapacitet.Api.Data.CompetencyPriority.Lag, root.Children[1].Priority);
        Assert.Equal(ResursKapacitet.Api.Data.CompetencyPriority.Ingen, root.Children[2].Priority);
    }

    [Fact]
    public async Task Ta_bort_tar_med_underområden_och_kurser()
    {
        var c = await Coordinator();
        var root = await NewTree("Radera", "  A\n    A1\n    A2");
        var a = Id(Node(await Model(), "A"));
        await Read(await c.PostAsJsonAsync("/api/competency/courses", new { nodeId = Id(Node(await Model(), "A1")), title = "K", start = DateTime.UtcNow }));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{a}"));
        Assert.Equal("Området Radera › A togs bort med 2 underområden och 1 kurs", await LastLog());
        var m = await Model();
        Assert.DoesNotContain(Nodes(m), n => n.GetProperty("title").GetString() == "A1");
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Kurser_kan_läggas_till_ändras_och_hämtas_som_kalenderfil()
    {
        var c = await Coordinator();
        var node = Id(Node(await Model(), "Generics"));
        var start = new DateTime(2027, 2, 3, 12, 0, 0, DateTimeKind.Utc);
        Assert.Contains("Sluttiden", await Error(await c.PostAsJsonAsync("/api/competency/courses",
            new { nodeId = node, title = "Fel", start, end = start.AddHours(-1) })));
        var kalle = (await Read(await (await Admin()).GetAsync("/api/resources"))).EnumerateArray()
            .First(r => r.GetProperty("name").GetString() == "Anna Svensson").GetProperty("id").GetInt32();
        var course = await Read(await c.PostAsJsonAsync("/api/competency/courses", new
        {
            nodeId = node, title = "Generics, del 1", start, end = start.AddHours(2), url = "https://teams.microsoft.com/l/x",
            teacherResourceId = kalle, description = "Rad ett\nRad två; med, tecken",
        }));
        Assert.Equal("Anna Svensson", course.GetProperty("teacherResource").GetProperty("name").GetString());
        Assert.StartsWith("Kursen Generics, del 1 lades till", await LastLog());
        await Read(await c.PutAsJsonAsync($"/api/competency/courses/{Id(course)}", new
        {
            nodeId = node, title = "Generics, del 1", start, end = start.AddHours(3), teacherName = "Extern",
        }));
        Assert.StartsWith("Kursen Generics, del 1 ändrades:", await LastLog());

        var res = await Anon().GetAsync($"/api/competency/courses/{Id(course)}.ics");
        Assert.Equal("text/calendar", res.Content.Headers.ContentType!.MediaType);
        var ics = await res.Content.ReadAsStringAsync();
        Assert.Contains("DTSTART:20270203T120000Z", ics);
        Assert.Contains("DTEND:20270203T150000Z", ics);
        Assert.Contains("SUMMARY:Generics\\, del 1", ics);
        Assert.Contains("Kursledare: Extern", ics.Replace("\r\n ", ""));

        await Read(await c.DeleteAsync($"/api/competency/courses/{Id(course)}"));
        Assert.StartsWith("Kursen Generics, del 1", await LastLog());
        Assert.Equal(HttpStatusCode.NotFound, (await Anon().GetAsync($"/api/competency/courses/{Id(course)}.ics")).StatusCode);
    }

    [Fact]
    public async Task Inställningar_byter_namn_på_typer_och_skyddar_använda()
    {
        var c = await Coordinator();
        var levels = (await Model()).GetProperty("levels").EnumerateArray().Select(l => l.GetString()!).ToList();
        levels[5] = "Expert som lär ut";
        await Read(await c.PutAsJsonAsync("/api/competency/settings", new
        {
            levels, types = new[] { new { name = "Kärna", previous = "Kärnkompetens" }, new { name = "Breddkompetens", previous = "Breddkompetens" },
                new { name = "Spetskompetens", previous = (string?)null } },
        }));
        var m = await Model();
        Assert.Equal("Expert som lär ut", m.GetProperty("levels")[5].GetString());
        Assert.Equal(["Kärna", "Breddkompetens", "Spetskompetens"], m.GetProperty("types").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal("Kärna", Node(m, "Grunder i C#").GetProperty("competencyType").GetString());
        Assert.Contains("används av", await Error(await c.PutAsJsonAsync("/api/competency/settings",
            new { types = new[] { new { name = "Breddkompetens", previous = "Breddkompetens" } } })));
        // Tillbaka till standard.
        levels[5] = Competency.DefaultLevels[5];
        await Read(await c.PutAsJsonAsync("/api/competency/settings", new
        {
            levels, types = new[] { new { name = "Kärnkompetens", previous = "Kärna" }, new { name = "Breddkompetens", previous = "Breddkompetens" } },
        }));
        Assert.Equal("Kärnkompetens", Node(await Model(), "Grunder i C#").GetProperty("competencyType").GetString());
    }

    private const string OldApp = """
        {
          "nodes": [
            { "id": "r1", "title": "Testare" },
            { "id": "c1", "parentId": "r1", "title": "Testautomation", "priority": 1, "description": "Rad ett\n\nRad <två>",
              "links": [ { "title": "Playwright", "url": "https://playwright.dev" }, { "title": "Trasig", "url": "ftp://x" } ] },
            { "id": "c2", "parentId": "r1", "title": "Säkerhet", "priority": 2 },
            { "id": "c3", "parentId": "c2", "title": "Områdesansvarig", "description": "Sara" },
            { "id": "c4", "parentId": "c2", "title": "Utforskande test", "priority": 3 },
            { "id": "c5", "parentId": "r1", "title": "Okänt område" },
            { "id": "c6", "parentId": "c5", "title": "Områdesansvarig" }
          ],
          "courses": [
            { "id": "k1", "nodeId": "c1", "title": "Playwright-kurs", "start": "2027-01-20T13:00:00+01:00", "end": "2027-01-20T15:00:00+01:00",
              "url": "https://teams.microsoft.com/", "teacher": "Sara Berg" },
            { "id": "k2", "nodeId": "c3", "title": "Möt områdesansvarig", "start": "2027-01-21T09:00:00+01:00" }
          ]
        }
        """;

    [Fact]
    public async Task Import_från_gamla_appen_översätter_prioriteter_och_områdesansvariga_utan_dubbletter()
    {
        var c = await Admin();
        var data = JsonDocument.Parse(OldApp).RootElement;
        var preview = await Read(await c.PostAsJsonAsync("/api/competency/import/preview", new { data }));
        Assert.False(preview.GetProperty("applied").GetBoolean());
        Assert.Equal(6, preview.GetProperty("nodes").GetInt32()); // Områdesansvarig under Test blir en koppling
        Assert.Equal(6, preview.GetProperty("newNodes").GetInt32());
        Assert.Equal(1, preview.GetProperty("high").GetInt32());
        Assert.Equal(1, preview.GetProperty("medium").GetInt32());
        Assert.Equal(1, preview.GetProperty("low").GetInt32());
        var responsible = preview.GetProperty("responsible").EnumerateArray().ToList();
        Assert.Equal(2, responsible.Count);
        Assert.Equal("Testare › Säkerhet", responsible[0].GetProperty("path").GetString());
        Assert.Equal(JsonValueKind.Number, responsible[0].GetProperty("suggestedFocusAreaId").ValueKind);
        Assert.Equal(JsonValueKind.Null, responsible[1].GetProperty("suggestedFocusAreaId").ValueKind);
        Assert.Contains(preview.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("ftp://x"));
        Assert.DoesNotContain(Nodes(await Model()), n => n.GetProperty("title").GetString() == "Testare");

        var result = await Read(await c.PostAsJsonAsync("/api/competency/import", new { data }));
        Assert.True(result.GetProperty("applied").GetBoolean());
        Assert.StartsWith("Kompetensmatrisen importerades från den gamla appen: 6 områden (6 nya), 2 kurser (2 nya)", await LastLog());
        var m = await Model();
        var root = Id(Node(m, "Testare"));
        Assert.Equal(["Testautomation", "Säkerhet", "Okänt område"], Children(m, root));
        var auto = Node(m, "Testautomation");
        Assert.Equal("Hog", auto.GetProperty("priority").GetString());
        var html = auto.GetProperty("descriptionHtml").GetString()!;
        Assert.StartsWith("<p>Rad ett</p><p>Rad &lt;tv", html);
        Assert.Single(auto.GetProperty("links").EnumerateArray());
        var test = Node(m, "Säkerhet");
        Assert.Equal("Medel", test.GetProperty("priority").GetString());
        Assert.Equal(JsonValueKind.Number, test.GetProperty("focusAreaId").ValueKind);
        Assert.Equal(["Utforskande test"], Children(m, Id(test)));
        Assert.Equal("Lag", Node(m, "Utforskande test").GetProperty("priority").GetString());
        Assert.Equal(["Områdesansvarig"], Children(m, Id(Node(m, "Okänt område")))); // inget förslag: blir ett vanligt område
        var meet = m.GetProperty("courses").EnumerateArray().First(x => x.GetProperty("title").GetString() == "Möt områdesansvarig");
        Assert.Equal(Id(test), meet.GetProperty("nodeId").GetInt32());

        // En andra körning ger inga dubbletter.
        var again = await Read(await c.PostAsJsonAsync("/api/competency/import", new { data }));
        Assert.Equal(0, again.GetProperty("newNodes").GetInt32());
        Assert.Equal(0, again.GetProperty("newCourses").GetInt32());
        Assert.Single(Nodes(await Model()), n => n.GetProperty("title").GetString() == "Testare");

        Assert.Contains("inga områden", await Error(await c.PostAsJsonAsync("/api/competency/import/preview", new { data = new { nodes = Array.Empty<object>() } })));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Sammanslagning_i_katalogen_flyttar_kopplingarna()
    {
        var c = await Coordinator();
        var root = await NewTree("Slå ihop", "  Ramverk2");
        var node = Id(Node(await Model(), "Ramverk2"));
        var skills = await Read(await (await Admin()).GetAsync("/api/skills"));
        int Skill(string name) => skills.EnumerateArray().First(s => s.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();
        int react = Skill("React"), vue = Skill("Vue");
        await Read(await c.PutAsJsonAsync($"/api/competency/nodes/{node}", new { title = "Ramverk2", skillIds = new[] { react } }));
        await Read(await (await Admin()).PostAsJsonAsync($"/api/skills/{react}/merge", new { intoId = vue }));
        Assert.Equal([vue], Node(await Model(), "Ramverk2").GetProperty("skillIds").EnumerateArray().Select(x => x.GetInt32()));
        await Read(await c.DeleteAsync($"/api/competency/nodes/{root}"));
    }

    [Fact]
    public async Task Verksamhetsdatan_tar_med_kompetensmatrisen_fram_och_tillbaka()
    {
        var c = await Admin();
        var json = await c.GetStringAsync("/api/export/dataset.json");
        var doc = JsonDocument.Parse(json).RootElement;
        var nodes = doc.GetProperty("competencyModel").GetProperty("nodes").EnumerateArray().ToList();
        var csharp = nodes.First(n => n.GetProperty("title").GetString() == "Grunder i C#");
        Assert.True(csharp.GetProperty("keyCompetency").GetBoolean());
        Assert.Equal([".NET"], csharp.GetProperty("skills").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal("Frontend", nodes.First(n => n.GetProperty("title").GetString() == "Frontend/klient").GetProperty("focusArea").GetString());
        Assert.Contains(doc.GetProperty("competencyModel").GetProperty("courses").EnumerateArray(),
            x => x.TryGetProperty("teacherResource", out var t) && t.ValueKind == JsonValueKind.String);

        var before = Nodes(await Model()).Count;
        var r = await Read(await c.PostAsync("/api/import/json?dryRun=false", new StringContent(json, System.Text.Encoding.UTF8, "application/json")));
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());
        var after = await Model();
        Assert.Equal(before, Nodes(after).Count);
        Assert.Equal("Kärnkompetens", Node(after, "Grunder i C#").GetProperty("competencyType").GetString());
        Assert.Equal(["Generell utvecklarkunskap", "Grunder i C#", "Frontend/klient", "Backend/server", "Test", "Stödtjänster"],
            Children(after, Id(Node(after, "Systemutvecklare"))));
    }
}
