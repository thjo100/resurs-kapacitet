using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Signalerna i samordnarens översikt (v1.21), räknade direkt på data utan databas.</summary>
public class CompetencyInsightSignalTests
{
    private static readonly DateOnly Today = CompetencyPlans.Today();

    private sealed class Builder
    {
        private int _id;
        public readonly CompetencyPeriod Period = new() { Id = 1, Name = "Kompetensplan 2027", OpensOn = Today.AddDays(-10), DueOn = Today.AddDays(20) };
        public readonly List<CompetencyNode> Nodes = [];
        public readonly List<CompetencyPlan> Plans = [];
        public readonly Dictionary<int, Resource> Resources = [];
        public readonly AppSettings Settings = new();
        public readonly CompetencyNode Root;

        public Builder()
        {
            Root = Node("Utvecklare", null);
        }

        public CompetencyNode Node(string title, CompetencyPriority? priority, bool key = true)
        {
            var n = new CompetencyNode
            {
                Id = ++_id, Title = title, Priority = priority, ParentId = Nodes.Count == 0 ? null : Root.Id,
                IsKeyCompetency = key && Nodes.Count > 0, SortOrder = _id, CompetencyType = "Kärnkompetens",
            };
            Nodes.Add(n);
            return n;
        }

        public CompetencyPlan Person(string name, int? teamId = null)
        {
            var r = new Resource { Id = ++_id, Name = name, Slug = name.ToLowerInvariant().Replace(' ', '-'), IsActive = true, TeamId = teamId };
            Resources[r.Id] = r;
            var plan = new CompetencyPlan { Id = ++_id, ResourceId = r.Id, PeriodId = Period.Id, TreeId = Root.Id };
            Plans.Add(plan);
            return plan;
        }

        public CompetencyPlanRow Row(CompetencyPlan plan, CompetencyNode node, int? current, int? target,
            DateOnly? followUp = null, CompetencyMoveStatus? status = null)
        {
            var row = new CompetencyPlanRow
            {
                Id = ++_id, Kind = CompetencyRowKind.Trad, NodeId = node.Id, Title = node.Title, Group = "Kärnkompetens",
                Current = current, Target = target, FollowUpOn = followUp,
                MoveStatus = status ?? (current != target && current is not null && target is not null ? CompetencyMoveStatus.Planerad : null),
            };
            plan.Rows.Add(row);
            return row;
        }

        public CompetencyInsights.Data Data() => new()
        {
            Today = Today, Periods = [Period], Period = Period, Plans = Plans, Resources = Resources, Nodes = Nodes,
            NodeById = Nodes.ToDictionary(n => n.Id), Courses = [], Settings = Settings,
        };
    }

    [Fact]
    public void Att_följa_upp_tar_med_passerade_och_de_inom_fönstret_men_inte_klara()
    {
        var b = new Builder();
        var node = b.Node("Säkerhet", CompetencyPriority.Hog);
        var p = b.Person("Anna");
        b.Row(p, node, 2, 3, Today.AddDays(-1));
        var q = b.Person("Bo");
        b.Row(q, node, 2, 3, Today.AddDays(14));
        var r = b.Person("Cecilia");
        b.Row(r, node, 2, 3, Today.AddDays(15));
        var s = b.Person("David");
        b.Row(s, node, 2, 3, Today.AddDays(-3), CompetencyMoveStatus.Klar);
        var t = b.Person("Eva");
        b.Row(t, node, 3, 3, Today.AddDays(-3));

        var overview = CompetencyInsights.Overview(b.Data());
        Assert.Equal(["Anna", "Bo"], overview.FollowUps.Select(f => f.Name).ToList());
        Assert.True(overview.FollowUps[0].Overdue);
        Assert.False(overview.FollowUps[1].Overdue);
        Assert.Equal(1, overview.Overdue);

        b.Settings.FollowUpWindowDays = 30;
        Assert.Equal(3, CompetencyInsights.Overview(b.Data()).FollowUps.Count);
    }

    [Fact]
    public void Flera_vill_samma_kräver_tröskeln_och_visar_vem_som_vill_hålla_kurs()
    {
        var b = new Builder();
        var security = b.Node("Säkerhet", CompetencyPriority.Hog);
        foreach (var name in new[] { "Anna", "Bo" }) b.Row(b.Person(name), security, 1, 3);
        var c = b.Person("Cecilia");
        b.Row(c, security, 2, 3, status: CompetencyMoveStatus.Struken);
        var d = b.Person("David");
        b.Row(d, security, 4, 4);
        d.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.HallaKurs, Text = "säkerhet" });

        Assert.Empty(CompetencyInsights.Overview(b.Data()).Candidates);

        b.Settings.CourseCandidateThreshold = 2;
        var candidate = Assert.Single(CompetencyInsights.Overview(b.Data()).Candidates);
        Assert.Equal("Säkerhet", candidate.Title);
        Assert.Equal(["Anna", "Bo"], candidate.People.Select(p => p.Name).ToList());
        Assert.Equal("David", Assert.Single(candidate.Teachers).Name);
    }

    [Fact]
    public void Sårbarheter_räknas_nu_och_efter_de_planerade_förflyttningarna()
    {
        var b = new Builder();
        var gis = b.Node("GIS", CompetencyPriority.Hog);
        var api = b.Node("API:er", CompetencyPriority.Medel);
        var ai = b.Node("AI", CompetencyPriority.Lag);
        var erik = b.Person("Erik");
        b.Row(erik, gis, 4, 3);
        b.Row(erik, api, 4, 4);
        b.Row(erik, ai, 1, 1);
        var anna = b.Person("Anna");
        b.Row(anna, gis, 2, 3);
        b.Row(anna, api, 5, 5);

        var list = CompetencyInsights.Overview(b.Data()).Vulnerabilities;
        // API:er har två på 4 eller mer, och AI har låg prioritet.
        var v = Assert.Single(list);
        Assert.Equal("GIS", v.Title);
        Assert.Equal("Erik", Assert.Single(v.Now).Name);
        Assert.Empty(v.After);
        Assert.Equal("Erik", Assert.Single(v.Leaving).Name);
        Assert.Equal("Bara Erik på 4 eller mer, och Erik vill trappa ned",
            ResursKapacitet.Api.Services.Xlsx.CompetencyMatrixXlsx.VulnerabilityText(v));

        // Två som vill upp till 4 räcker efter förflyttningarna, men nu är det fortfarande bara Erik.
        anna.Rows.First(r => r.NodeId == gis.Id).Target = 4;
        var bo = b.Person("Bo");
        b.Row(bo, gis, 3, 4);
        var after = Assert.Single(CompetencyInsights.Overview(b.Data()).Vulnerabilities);
        Assert.Equal(2, after.After.Count);
        Assert.Single(after.Now);
    }

    [Fact]
    public void Nivåer_ger_planerare_siffror_först_vid_tre_svar_och_aldrig_namn()
    {
        var b = new Builder();
        var test = b.Node("Test", CompetencyPriority.Medel);
        var ux = b.Node("UX", CompetencyPriority.Lag);
        foreach (var (name, level, target) in new[] { ("Anna", 1, 2), ("Bo", 2, 2), ("Cecilia", 2, 4) })
        {
            var p = b.Person(name);
            b.Row(p, test, level, target);
            if (name != "Cecilia") b.Row(p, ux, 3, 3);
        }
        b.Row(b.Plans[2], ux, null, null);

        var planner = CompetencyInsights.Levels(b.Data(), names: false);
        var t = planner.Nodes.Single(n => n.Title == "Test");
        Assert.Equal(3, t.Answers);
        Assert.Equal([0, 1, 2, 0, 0, 0], t.Counts);
        Assert.Equal(2, t.Raise);
        Assert.Null(t.People);
        var u = planner.Nodes.Single(n => n.Title == "UX");
        Assert.Equal(2, u.Answers);
        Assert.Null(u.Counts);
        Assert.Null(u.Raise);

        var coordinator = CompetencyInsights.Levels(b.Data(), names: true);
        var u2 = coordinator.Nodes.Single(n => n.Title == "UX");
        Assert.Equal([0, 0, 0, 2, 0, 0], u2.Counts);
        Assert.Equal(["Anna", "Bo"], u2.People!.Select(p => p.Name).ToList());
    }
}

/// <summary>Översikten, nivåerna, matrisen och Excel-exporten över API:et med demodatan (v1.21).</summary>
public class CompetencyInsightTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Översikten_visar_demodatans_signaler()
    {
        var o = await Read(await (await Coordinator()).GetAsync("/api/competency/overview"));
        var status = o.GetProperty("status");
        Assert.Equal(1, status.GetProperty("submitted").GetInt32());
        Assert.Equal(1, status.GetProperty("reviewed").GetInt32());
        Assert.True(status.GetProperty("daysLeft").GetInt32() > 0);

        var follow = o.GetProperty("followUps").EnumerateArray().ToList();
        Assert.Equal("Lisa Berg", follow[0].GetProperty("name").GetString());
        Assert.True(follow[0].GetProperty("overdue").GetBoolean());
        Assert.Equal(1, o.GetProperty("overdue").GetInt32());

        var candidate = Assert.Single(o.GetProperty("candidates").EnumerateArray());
        Assert.Equal("Frontend/klient", candidate.GetProperty("title").GetString());
        Assert.Equal(3, candidate.GetProperty("people").GetArrayLength());

        var backend = o.GetProperty("vulnerabilities").EnumerateArray().First(v => v.GetProperty("title").GetString() == "Backend/server");
        Assert.Equal("Anna Svensson", Assert.Single(backend.GetProperty("leaving").EnumerateArray()).GetProperty("name").GetString());

        var hindrance = Assert.Single(o.GetProperty("hindrances").EnumerateArray());
        Assert.Equal("Tiden", hindrance.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Planerare_får_bara_nivåer_utan_namn_och_aldrig_översikten_eller_matrisen()
    {
        var planner = await User("pelle.planerare", "Planerare");
        foreach (var url in new[] { "/api/competency/overview", "/api/competency/matrix", "/api/competency/matrix.xlsx" })
            Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync(url)).StatusCode);

        var levels = await Read(await planner.GetAsync("/api/competency/levels"));
        Assert.False(levels.GetProperty("names").GetBoolean());
        var frontend = levels.GetProperty("nodes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Frontend/klient");
        Assert.Equal(3, frontend.GetProperty("answers").GetInt32());
        Assert.Equal(3, frontend.GetProperty("raise").GetInt32());
        Assert.Equal(JsonValueKind.Null, frontend.GetProperty("people").ValueKind);
        // Stödtjänster har bara två svar.
        var support = levels.GetProperty("nodes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Stödtjänster");
        Assert.Equal(JsonValueKind.Null, support.GetProperty("counts").ValueKind);

        // Team 1 har bara två personer med planer: inga siffror alls för planeraren.
        var team1 = (await Read(await planner.GetAsync("/api/teams"))).EnumerateArray()
            .First(t => t.GetProperty("name").GetString() == "Team 1").GetProperty("id").GetInt32();
        var filtered = await Read(await planner.GetAsync($"/api/competency/levels?team={team1}"));
        Assert.All(filtered.GetProperty("nodes").EnumerateArray(), n => Assert.Equal(JsonValueKind.Null, n.GetProperty("counts").ValueKind));

        // Samordnaren ser siffrorna och vilka det är.
        var all = await Read(await (await Coordinator()).GetAsync($"/api/competency/levels?team={team1}"));
        Assert.True(all.GetProperty("names").GetBoolean());
        var f = all.GetProperty("nodes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Frontend/klient");
        Assert.Equal(2, f.GetProperty("people").GetArrayLength());

        // Teammedlem och anonym får inget.
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).GetAsync("/api/competency/levels")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/competency/levels")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/competency/overview")).StatusCode);
    }

    [Fact]
    public async Task Matrisen_och_Excel_exporten()
    {
        var coordinator = await Coordinator();
        var m = await Read(await coordinator.GetAsync("/api/competency/matrix"));
        Assert.Equal(["Grunder i C#", "Frontend/klient", "Backend/server", "Test", "Stödtjänster"],
            m.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("title").GetString()).ToList());
        var lisa = m.GetProperty("rows").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Lisa Berg");
        Assert.Equal("Avstamd", lisa.GetProperty("status").GetString());
        var cs = m.GetProperty("columns").EnumerateArray().First(c => c.GetProperty("title").GetString() == "Grunder i C#");
        Assert.Equal(2, cs.GetProperty("atLeast4").GetInt32());
        Assert.Equal("4–5", cs.GetProperty("expectedLevel").GetString());

        var res = await coordinator.GetAsync("/api/competency/matrix.xlsx");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.StartsWith("Kompetensmatris Kompetensplan ", res.Content.Headers.ContentDisposition?.FileNameStar);
        using var doc = SpreadsheetDocument.Open(new MemoryStream(await res.Content.ReadAsByteArrayAsync()), false);
        var errors = new OpenXmlValidator().Validate(doc).Select(e => $"{e.Path?.XPath}: {e.Description}").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        Assert.Equal(["Sammanfattning", "Matris", "Planer", "Uppföljningar"], SheetNames(doc));
        var matrix = Cells(doc, "Matris");
        Assert.Equal("Person", matrix["A4"]);
        var annaRow = matrix.First(c => c.Value == "Anna Svensson").Key[1..];
        Assert.Equal("5 → 3", matrix["F" + annaRow]);
        Assert.Contains("Bara Anna Svensson på 4 eller mer, och Anna Svensson vill trappa ned", Cells(doc, "Sammanfattning").Values);
        // Planer har filter, så att fliken går att använda i en pivottabell.
        var planer = doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().First(s => s.Name == "Planer");
        var part = (WorksheetPart)doc.WorkbookPart.GetPartById(planer.Id!);
        Assert.NotNull(part.Worksheet.GetFirstChild<AutoFilter>());
        Assert.Contains("Lisa Berg", Cells(doc, "Uppföljningar")["B2"]);
    }

    [Fact]
    public async Task Sökningen_hittar_områden_och_kurser()
    {
        var hits = await Read(await Anon().GetAsync("/api/search?q=async"));
        var groups = hits.GetProperty("groups").EnumerateArray().ToDictionary(g => g.GetProperty("key").GetString()!);
        var area = groups["omrade"].GetProperty("items")[0];
        Assert.Equal("Async/await", area.GetProperty("title").GetString());
        Assert.Matches(@"^/kompetensmatris\?trad=\d+&omrade=\d+$", area.GetProperty("href").GetString());
        var course = groups["kurs"].GetProperty("items")[0];
        Assert.Equal("Async/await i praktiken", course.GetProperty("title").GetString());
        Assert.Contains("kursledare Kalle Anka", course.GetProperty("sub").GetString());
    }
}

/// <summary>Kursintresse och inställningarna för signalerna (v1.21). Egen databas, eftersom testerna ändrar demodatan.</summary>
public class CourseInterestTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static JsonElement Course(JsonElement model, string title) =>
        model.GetProperty("courses").EnumerateArray().First(c => c.GetProperty("title").GetString() == title);

    [Fact]
    public async Task Jag_är_intresserad_syns_som_antal_och_bara_samordnaren_ser_vilka()
    {
        var kalle = await Kalle();
        var model = await Read(await kalle.GetAsync("/api/competency/model"));
        Assert.True(model.GetProperty("hasResource").GetBoolean());
        var course = Course(model, "Async/await i praktiken");
        var id = course.GetProperty("id").GetInt32();
        Assert.Equal(1, course.GetProperty("interested").GetInt32()); // Lisa i demodatan
        Assert.False(course.GetProperty("interest").GetBoolean());
        Assert.Equal(JsonValueKind.Null, course.GetProperty("interestedPeople").ValueKind);

        var r = await Read(await kalle.PostAsync($"/api/competency/courses/{id}/interest", null));
        Assert.Equal(2, r.GetProperty("interested").GetInt32());
        // Två gånger ger ingen dubblett.
        await Read(await kalle.PostAsync($"/api/competency/courses/{id}/interest", null));
        Assert.True(Course(await Read(await kalle.GetAsync("/api/competency/model")), "Async/await i praktiken").GetProperty("interest").GetBoolean());

        var people = Course(await Read(await (await Coordinator()).GetAsync("/api/competency/model")), "Async/await i praktiken")
            .GetProperty("interestedPeople").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList();
        Assert.Equal(["Kalle Anka", "Lisa Berg"], people);
        Assert.Contains(await Changes(await Admin()), c => c.GetProperty("summary").GetString() == "Kalle Anka är intresserad av kursen Async/await i praktiken");

        // Utan resurs går det inte, och en kurs som har varit går inte heller.
        var noResource = await User("utan.resurs", "Lasare");
        Assert.Equal("Ditt konto är inte kopplat till en person. Be admin koppla det under Admin › Användare.",
            await Error(await noResource.PostAsync($"/api/competency/courses/{id}/interest", null)));
        var past = Course(model, "Introduktion till enhetstester").GetProperty("id").GetInt32();
        Assert.Equal("Kursen har redan varit.", await Error(await kalle.PostAsync($"/api/competency/courses/{past}/interest", null)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PostAsync($"/api/competency/courses/{id}/interest", null)).StatusCode);

        var removed = await Read(await kalle.DeleteAsync($"/api/competency/courses/{id}/interest"));
        Assert.Equal(1, removed.GetProperty("interested").GetInt32());
        Assert.False(removed.GetProperty("interest").GetBoolean());
    }

    [Fact]
    public async Task Tröskeln_och_fönstret_ändras_i_inställningarna()
    {
        var coordinator = await Coordinator();
        Assert.Equal("Flera vill samma ska vara 1–50 personer.",
            await Error(await coordinator.PutAsJsonAsync("/api/competency/settings", new { courseCandidateThreshold = 0 })));
        Assert.Equal("Att följa upp ska vara 0–365 dagar.",
            await Error(await coordinator.PutAsJsonAsync("/api/competency/settings", new { followUpWindowDays = 400 })));
        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await Kalle()).PutAsJsonAsync("/api/competency/settings", new { courseCandidateThreshold = 2 })).StatusCode);

        await Read(await coordinator.PutAsJsonAsync("/api/competency/settings", new { courseCandidateThreshold = 2, followUpWindowDays = 0 }));
        var o = await Read(await coordinator.GetAsync("/api/competency/overview"));
        Assert.Equal(2, o.GetProperty("threshold").GetInt32());
        // Backend/server: Kalle och Lisa vill höja sig.
        Assert.Contains(o.GetProperty("candidates").EnumerateArray(), c => c.GetProperty("title").GetString() == "Backend/server");
        // Med fönstret 0 dagar är det bara den som har passerat kvar.
        Assert.Single(o.GetProperty("followUps").EnumerateArray());
        var model = await Read(await coordinator.GetAsync("/api/competency/model"));
        Assert.Equal(2, model.GetProperty("courseCandidateThreshold").GetInt32());
        Assert.Contains(await Changes(await Admin()), c => c.GetProperty("summary").GetString()!.Contains("flera vill samma från 2 personer"));
    }
}
