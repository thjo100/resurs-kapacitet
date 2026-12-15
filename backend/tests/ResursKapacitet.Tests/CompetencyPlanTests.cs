using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Gemensamma hjälpmetoder för testerna av kompetensplanerna (v1.20).</summary>
public abstract class PlanTestBase(ApiFactory factory)
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    protected readonly ApiFactory Factory = factory;
    // Inloggningen är begränsad till tio försök i minuten, så klienterna delas mellan testerna i samma klass.
    private static readonly Dictionary<(ApiFactory, string), HttpClient> Clients = [];

    protected HttpClient Anon() => Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    protected async Task<HttpClient> Login(string user, string password)
    {
        lock (Clients)
            if (Clients.TryGetValue((Factory, user), out var cached)) return cached;
        var c = Anon();
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password })).EnsureSuccessStatusCode();
        lock (Clients) Clients[(Factory, user)] = c;
        return c;
    }

    protected Task<HttpClient> Admin() => Login("admin", "hemligt1");
    /// <summary>Demons planerare är också utbildningssamordnare.</summary>
    protected Task<HttpClient> Coordinator() => Login("planerare", "planerare");
    protected Task<HttpClient> Kalle() => Login("kalle", "kalle");

    protected static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return res.StatusCode == HttpStatusCode.NoContent ? default : await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    protected static async Task<string> Error(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString()!;
    }

    protected async Task<int> ResourceId(string slug) =>
        (await Read(await (await Admin()).GetAsync($"/api/people/{slug}"))).GetProperty("id").GetInt32();

    /// <summary>Skapar ett konto (en gång per test-klass) och loggar in.</summary>
    protected async Task<HttpClient> User(string userName, string role, string? resourceSlug = null, string[]? extra = null)
    {
        lock (Clients)
            if (Clients.TryGetValue((Factory, userName), out var cached)) return cached;
        int? resourceId = resourceSlug is null ? null : await ResourceId(resourceSlug);
        await Read(await (await Admin()).PostAsJsonAsync("/api/users", new
        {
            userName, displayName = userName, role, password = "hemligt", mustChangePassword = false, resourceId,
            extraRoles = extra ?? [],
        }));
        return await Login(userName, "hemligt");
    }

    protected static List<JsonElement> Rows(JsonElement plan) => plan.GetProperty("rows").EnumerateArray().ToList();

    protected static JsonElement Row(JsonElement plan, string title) =>
        Rows(plan).First(r => r.GetProperty("title").GetString() == title);

    protected static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    /// <summary>Raderna som PUT vill ha dem, med ändringar för några av dem.</summary>
    protected static List<object> RowRequests(JsonElement plan, Dictionary<string, (int? Now, int? Target, string? How)> changes,
        params string[] newOwn)
    {
        var list = new List<object>();
        foreach (var r in Rows(plan))
        {
            var title = r.GetProperty("title").GetString()!;
            int? Int(string p) => r.GetProperty(p).ValueKind == JsonValueKind.Number ? r.GetProperty(p).GetInt32() : null;
            var (now, target, how) = changes.TryGetValue(title, out var c) ? c : (Int("current"), Int("target"),
                r.GetProperty("howText").ValueKind == JsonValueKind.String ? r.GetProperty("howText").GetString() : null);
            string? Str(string p) => r.GetProperty(p).ValueKind == JsonValueKind.String ? r.GetProperty(p).GetString() : null;
            list.Add(new
            {
                id = Id(r), title, current = now, target, howText = how, followUpOn = Str("followUpOn"),
                moveStatus = Str("moveStatus"), hindrance = Str("hindrance"), hindranceText = Str("hindranceText"),
            });
        }
        foreach (var t in newOwn) list.Add(new { id = (int?)null, title = t, current = (int?)null, target = (int?)null });
        return list;
    }

    protected async Task<List<JsonElement>> Changes(HttpClient c, string query = "take=20") =>
        (await Read(await c.GetAsync($"/api/changes?{query}"))).EnumerateArray().ToList();

    protected static List<string> SheetNames(SpreadsheetDocument doc) =>
        doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().Select(s => s.Name!.Value!).ToList();

    protected static Dictionary<string, string> Cells(SpreadsheetDocument doc, string sheet)
    {
        var s = doc.WorkbookPart!.Workbook.Sheets!.Elements<Sheet>().First(x => x.Name == sheet);
        var part = (WorksheetPart)doc.WorkbookPart.GetPartById(s.Id!);
        return part.Worksheet.Descendants<Cell>().Where(c => c.InlineString is not null || c.CellValue is not null)
            .ToDictionary(c => c.CellReference!.Value!, c => c.InlineString?.InnerText ?? c.CellValue!.Text);
    }
}

/// <summary>Kompetensplanen (v1.20) i demons planperiod: behörigheter, beräkningar, anteckningar, logg och Excel.</summary>
public class CompetencyPlanTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private const string KallePlan = "/api/people/kalle-anka/competency-plan";

    [Theory]
    [InlineData(2, 2, "Ingen förändring")]
    [InlineData(2, 3, "Liten ökad kunskap")]
    [InlineData(1, 3, "Medel ökad kunskap")]
    [InlineData(0, 5, "Stor ökad kunskap")]
    [InlineData(4, 3, "Liten nedtrappning")]
    [InlineData(4, 2, "Medel nedtrappning")]
    [InlineData(5, 0, "Stor nedtrappning")]
    [InlineData(null, 3, null)]
    [InlineData(3, null, null)]
    public void Förändringen_räknas_från_Nu_och_Mål(int? now, int? target, string? expected)
    {
        Assert.Equal(expected, CompetencyPlans.Change(now, target));
        Assert.Equal(expected is not null && expected != "Ingen förändring", CompetencyPlans.IsMove(now, target));
    }

    [Theory]
    [InlineData(2, 4, 4, "Uppnått")]
    [InlineData(2, 4, 5, "Uppnått")]
    [InlineData(2, 4, 3, "Delvis")]
    [InlineData(2, 4, 2, "Inte uppnått")]
    [InlineData(2, 4, 1, "Inte uppnått")]
    [InlineData(4, 2, 2, "Uppnått")]
    [InlineData(4, 2, 3, "Delvis")]
    [InlineData(4, 2, 4, "Inte uppnått")]
    [InlineData(3, 3, 3, null)]
    [InlineData(null, 3, 3, "Uppnått")]
    [InlineData(null, 3, 2, "Inte uppnått")]
    [InlineData(2, null, 3, null)]
    [InlineData(2, 4, null, null)]
    public void Förra_målet_blir_Uppnått_Delvis_eller_Inte(int? prevNow, int? prevTarget, int? now, string? expected) =>
        Assert.Equal(expected, CompetencyPlans.Result(prevNow, prevTarget, now));

    [Fact]
    public void Förväntad_nivå_följer_prioriteten()
    {
        Assert.Equal("4–5", CompetencyPlans.ExpectedLevel(Api.Data.CompetencyPriority.Hog));
        Assert.Equal("3", CompetencyPlans.ExpectedLevel(Api.Data.CompetencyPriority.Medel));
        Assert.Equal("1–2", CompetencyPlans.ExpectedLevel(Api.Data.CompetencyPriority.Lag));
        Assert.Equal("0", CompetencyPlans.ExpectedLevel(Api.Data.CompetencyPriority.Ingen));
        Assert.Null(CompetencyPlans.ExpectedLevel(null));
    }

    [Fact]
    public async Task Personen_ser_sin_plan_från_demodatan_med_rader_från_nyckelkompetenserna()
    {
        var plan = await Read(await (await Kalle()).GetAsync(KallePlan));
        Assert.Equal("full", plan.GetProperty("access").GetString());
        Assert.True(plan.GetProperty("isSelf").GetBoolean());
        Assert.True(plan.GetProperty("canEdit").GetBoolean());
        Assert.False(plan.GetProperty("canReview").GetBoolean());
        Assert.StartsWith("Kompetensplan ", plan.GetProperty("period").GetProperty("name").GetString());
        Assert.Equal(["Grunder i C#", "Frontend/klient", "Backend/server", "Test", "Stödtjänster"],
            Rows(plan).Select(r => r.GetProperty("title").GetString()).ToList());
        Assert.Equal("Kärnkompetens", Row(plan, "Test").GetProperty("group").GetString());
        Assert.Equal("Breddkompetens", Row(plan, "Stödtjänster").GetProperty("group").GetString());
        var frontend = Row(plan, "Frontend/klient");
        Assert.Equal("Liten ökad kunskap", frontend.GetProperty("change").GetString());
        Assert.True(frontend.GetProperty("isMove").GetBoolean());
        Assert.Equal("Planerad", frontend.GetProperty("moveStatus").GetString());
        Assert.Equal(2, plan.GetProperty("moves").GetInt32());
        Assert.Equal(6, plan.GetProperty("levels").GetArrayLength());
        // Kalles kompetenser som hör till nyckelkompetensen eller områden under den (v1.25).
        Assert.Equal([".NET"], Row(plan, "Grunder i C#").GetProperty("skills").EnumerateArray().Select(x => x.GetString()).ToList());
        Assert.Equal(["Vue"], frontend.GetProperty("skills").EnumerateArray().Select(x => x.GetString()).ToList());
        Assert.Equal(["Azure DevOps"], Row(plan, "Stödtjänster").GetProperty("skills").EnumerateArray().Select(x => x.GetString()).ToList());
        Assert.Empty(Row(plan, "Test").GetProperty("skills").EnumerateArray());
        // Alla Kalles kompetenser följer med som underlag, även de som inte hör till någon rad (v1.25.1).
        Assert.Equal([".NET", "C#", "Entity Framework", "Vue", "SQL Server", "Azure DevOps"],
            plan.GetProperty("skills").EnumerateArray().Select(x => x.GetString()).ToList());
        Assert.Contains(plan.GetProperty("wishes").EnumerateArray(), w => w.GetProperty("text").GetString() == "Vue");
        // Första planperioden har inga förra mål.
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("previousPeriodName").ValueKind);
        Assert.All(Rows(plan), r => Assert.Equal(JsonValueKind.Null, r.GetProperty("previousTarget").ValueKind));
    }

    [Fact]
    public async Task Behörighetsmatrisen_för_planen()
    {
        var kalleId = await ResourceId("kalle-anka");
        // Samordnare och admin ser hela planen och får stämma av.
        foreach (var c in new[] { await Coordinator(), await Admin() })
        {
            var plan = await Read(await c.GetAsync($"/api/people/{kalleId}/competency-plan"));
            Assert.Equal("full", plan.GetProperty("access").GetString());
            Assert.True(plan.GetProperty("canReview").GetBoolean());
            Assert.False(plan.GetProperty("isSelf").GetBoolean());
            Assert.NotEmpty(Rows(plan));
        }

        // Planerare ser bara önskemålen.
        var planner = await User("pelle.planerare", "Planerare");
        var wishes = await Read(await planner.GetAsync(KallePlan));
        Assert.Equal("wishes", wishes.GetProperty("access").GetString());
        Assert.Empty(Rows(wishes));
        Assert.Equal(JsonValueKind.Null, wishes.GetProperty("status").ValueKind);
        Assert.Equal(JsonValueKind.Null, wishes.GetProperty("reviewNotesHtml").ValueKind);
        Assert.Equal(JsonValueKind.Null, wishes.GetProperty("moves").ValueKind);
        Assert.NotEmpty(wishes.GetProperty("wishes").EnumerateArray());
        Assert.Equal("Bli trygg i frontend så att jag kan ta fler uppgifter i UppdragY.", wishes.GetProperty("goalNow").GetString());
        // … men får inte ändra, lämna in, stämma av eller exportera.
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PutAsJsonAsync(KallePlan, new { goalNow = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PostAsync(KallePlan + "/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PostAsJsonAsync(KallePlan + "/review", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await planner.GetAsync(KallePlan + ".xlsx")).StatusCode);

        // Läsare och Teammedlem får 404 på andras planer, och utan inloggning är det 404.
        var reader = await User("lasse.lasare", "Lasare", "anna-svensson");
        var member = await User("tina.teammedlem", "Teammedlem", "joe-doe");
        foreach (var (who, c) in new[] { ("läsare", reader), ("teammedlem", member), ("anonym", Anon()) })
        {
            Assert.True((await c.GetAsync(KallePlan)).StatusCode == HttpStatusCode.NotFound, who);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(KallePlan)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(KallePlan + ".xlsx")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PutAsJsonAsync(KallePlan, new { goalNow = "x" })).StatusCode);
        }
        // En person som inte finns ger också 404.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Admin()).GetAsync("/api/people/finns-inte/competency-plan")).StatusCode);

        // Läsare med en resurs ser och ändrar sin egen plan.
        var own = await Read(await reader.GetAsync("/api/people/anna-svensson/competency-plan"));
        Assert.True(own.GetProperty("isSelf").GetBoolean());
        Assert.True(own.GetProperty("canEdit").GetBoolean());

        // Personen själv får inte stämma av sin egen plan.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Kalle()).PostAsJsonAsync(KallePlan + "/review", new { })).StatusCode);

        // Samordnarens lista och planperioderna kräver Utbildning.
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync("/api/competency/plans")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).GetAsync("/api/competency/periods")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await Coordinator()).GetAsync("/api/competency/plans")).StatusCode);
    }

    [Fact]
    public async Task Konsulter_ingår_inte_men_samordnaren_kan_starta_en_plan_åt_dem()
    {
        var erik = await User("erik.konsult", "Teammedlem", "erik-lindqvist");
        Assert.Equal(HttpStatusCode.NotFound, (await erik.GetAsync("/api/people/erik-lindqvist/competency-plan")).StatusCode);
        var list = await Read(await (await Coordinator()).GetAsync("/api/competency/plans"));
        Assert.DoesNotContain(list.GetProperty("plans").EnumerateArray(), p => p.GetProperty("name").GetString() == "Erik Lindqvist");
        Assert.Contains(list.GetProperty("plans").EnumerateArray(), p => p.GetProperty("name").GetString() == "Johan Ek"
            && p.GetProperty("status").GetString() == "EjPaborjad");

        var plan = await Read(await (await Coordinator()).GetAsync("/api/people/erik-lindqvist/competency-plan"));
        Assert.Equal("Utkast", plan.GetProperty("status").GetString());
        // Nu finns planen, så Erik ser den.
        Assert.Equal(HttpStatusCode.OK, (await erik.GetAsync("/api/people/erik-lindqvist/competency-plan")).StatusCode);
    }

    [Fact]
    public async Task Spara_lämna_in_och_stämma_av_loggas_neutralt_och_bara_för_rätt_personer()
    {
        var sara = await User("sara.n", "Teammedlem", "sara-nilsson");
        const string url = "/api/people/sara-nilsson/competency-plan";
        var plan = await Read(await sara.GetAsync(url));
        var saved = await Read(await sara.PutAsJsonAsync(url, new
        {
            rows = RowRequests(plan, new()
            {
                ["Test"] = (3, 5, "Certifiering i testautomation"),
                ["Grunder i C#"] = (2, 3, null),
                ["Backend/server"] = (2, 2, null),
            }, "Projektledning"),
            goalNow = "Mer testautomation",
            wishes = new object[] { new { kind = "Mer", text = "Playwright" }, new { kind = "VillInte", text = "Manuella tester" } },
            wishComments = new Dictionary<string, string> { ["Mer"] = "Helst i Team 2" },
        }));
        Assert.Equal(2, saved.GetProperty("moves").GetInt32());
        var test = Row(saved, "Test");
        Assert.Equal("Medel ökad kunskap", test.GetProperty("change").GetString());
        // En ny förflyttning får periodens uppföljningsdatum och status Planerad.
        Assert.Equal(saved.GetProperty("period").GetProperty("defaultFollowUpOn").GetString(), test.GetProperty("followUpOn").GetString());
        Assert.Equal("Planerad", test.GetProperty("moveStatus").GetString());
        Assert.Equal("Egna rader", Row(saved, "Projektledning").GetProperty("group").GetString());
        Assert.Equal("Projektledning", Rows(saved).Last().GetProperty("title").GetString());
        Assert.Equal("Helst i Team 2", saved.GetProperty("wishComments").GetProperty("Mer").GetString());
        Assert.Equal("sara.n", saved.GetProperty("updatedBy").GetString());

        // Två sparningar i rad blir en rad i loggen, utan innehåll.
        await Read(await sara.PutAsJsonAsync(url, new { goalNow = "Mer testautomation och CI" }));
        var adminLog = await Changes(await Admin(), "entityType=Kompetensplan&take=50");
        var saraLog = adminLog.Where(c => c.GetProperty("summary").GetString()!.Contains("Sara Nilsson")).ToList();
        Assert.Single(saraLog);
        Assert.Matches("^Kompetensplan \\d{4} för Sara Nilsson ändrades$", saraLog[0].GetProperty("summary").GetString());
        Assert.DoesNotContain(adminLog, c => c.GetProperty("summary").GetString()!.Contains("testautomation"));

        // Nu och Mål kontrolleras, och högst fem egna rader.
        Assert.Equal("Nu ska vara 0–5.", await Error(await sara.PutAsJsonAsync(url,
            new { rows = RowRequests(saved, new() { ["Test"] = (6, 5, null) }) })));
        Assert.Equal("Högst 5 egna rader.", await Error(await sara.PutAsJsonAsync(url,
            new { rows = RowRequests(saved, new(), "A", "B", "C", "D", "E") })));

        // Lämna in och stämma av.
        var submitted = await Read(await sara.PostAsync(url + "/submit", null));
        Assert.Equal("Inlamnad", submitted.GetProperty("status").GetString());
        var reviewed = await Read(await (await Coordinator()).PostAsJsonAsync(url + "/review",
            new { notesHtml = "<p>Bra plan. Boka kursen i <b>Playwright</b>.</p><script>x</script>" }));
        Assert.Equal("Avstamd", reviewed.GetProperty("status").GetString());
        Assert.Equal("Pia Planerare", reviewed.GetProperty("reviewedBy").GetString());
        Assert.DoesNotContain("script", reviewed.GetProperty("reviewNotesHtml").GetString());
        Assert.False(reviewed.GetProperty("changedAfterReview").GetBoolean());
        // Personen ser anteckningarna från avstämningen men kan inte ändra dem.
        var mine = await Read(await sara.PutAsJsonAsync(url, new { reviewNotesHtml = "<p>Ändrat</p>", goalFuture = "Testarkitekt" }));
        Assert.Contains("Playwright", mine.GetProperty("reviewNotesHtml").GetString());
        await Task.Delay(5100);
        mine = await Read(await sara.PutAsJsonAsync(url, new { goalFuture = "Testledare" }));
        Assert.True(mine.GetProperty("changedAfterReview").GetBoolean());

        var summaries = (await Changes(await Admin(), "entityType=Kompetensplan&take=50")).Select(c => c.GetProperty("summary").GetString()).ToList();
        Assert.Contains("Sara Nilsson lämnade in " + plan.GetProperty("period").GetProperty("name").GetString(), summaries);
        Assert.Contains(plan.GetProperty("period").GetProperty("name").GetString() + " för Sara Nilsson stämdes av", summaries);

        // Loggraderna syns för personen själv, samordnaren och admin, men inte för andra.
        Assert.Contains(await Changes(sara, "entityType=Kompetensplan&take=50"), c => c.GetProperty("summary").GetString()!.Contains("Sara Nilsson"));
        Assert.Contains(await Changes(await Coordinator(), "entityType=Kompetensplan&take=50"), c => c.GetProperty("summary").GetString()!.Contains("Sara Nilsson"));
        foreach (var c in new[] { await User("pelle.planerare", "Planerare"), Anon() })
            Assert.DoesNotContain(await Changes(c, "take=200"), x => x.GetProperty("entityType").GetString() == "Kompetensplan");
        // Kalle ser sina egna rader, men inte Saras.
        Assert.DoesNotContain(await Changes(await Kalle(), "take=200"), x => x.GetProperty("entityType").GetString() == "Kompetensplan"
            && x.GetProperty("summary").GetString()!.Contains("Sara"));
        var page = await Read(await Anon().GetAsync("/api/people/sara-nilsson"));
        if (page.TryGetProperty("changes", out var pageChanges) && pageChanges.ValueKind == JsonValueKind.Array)
            Assert.DoesNotContain(pageChanges.EnumerateArray(), x => x.GetProperty("entityType").GetString() == "Kompetensplan");
    }

    [Fact]
    public async Task Uppföljningsloggen_sätter_status()
    {
        var kalle = await Kalle();
        var plan = await Read(await kalle.GetAsync(KallePlan));
        var rowId = Id(Row(plan, "Backend/server"));
        var f = await Read(await kalle.PostAsJsonAsync($"/api/competency/rows/{rowId}/follow-ups",
            new { date = "2027-03-01", text = "Har parat med Anna två gånger.", statusAfter = "Pagar" }));
        Assert.Equal("Kalle Anka", f.GetProperty("authorName").GetString());
        plan = await Read(await kalle.GetAsync(KallePlan));
        Assert.Equal("Pagar", Row(plan, "Backend/server").GetProperty("moveStatus").GetString());
        Assert.Single(Row(plan, "Backend/server").GetProperty("followUps").EnumerateArray());
        // Andra kan inte skriva i loggen.
        var planner = await User("pelle.planerare", "Planerare");
        Assert.Equal(HttpStatusCode.NotFound, (await planner.PostAsJsonAsync($"/api/competency/rows/{rowId}/follow-ups",
            new { text = "x" })).StatusCode);
    }

    [Fact]
    public async Task Mina_anteckningar_syns_bara_för_personen_själv_och_loggas_inte()
    {
        var kalle = await User("johan.e", "Teammedlem", "johan-ek");
        var plan = await Read(await kalle.GetAsync("/api/people/johan-ek/competency-plan"));
        var rowId = Id(Row(plan, "Frontend/klient"));
        var before = (await Changes(await Admin(), "take=1"))[0].GetProperty("id").GetInt64();
        var note = await Read(await kalle.PostAsJsonAsync("/api/me/notes", new { text = "Fråga om Vue-kursen i mars", rowId }));
        Assert.Equal("Frontend/klient", note.GetProperty("rowTitle").GetString());
        await Read(await kalle.PutAsJsonAsync($"/api/me/notes/{Id(note)}", new { text = "Fråga om Vue-kursen i april", rowId }));
        Assert.Equal(before, (await Changes(await Admin(), "take=1"))[0].GetProperty("id").GetInt64());

        Assert.Single((await Read(await kalle.GetAsync("/api/me/notes"))).EnumerateArray());
        // Admin och samordnaren har ingen resurs och ser inga anteckningar.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Admin()).GetAsync("/api/me/notes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await Coordinator()).GetAsync("/api/me/notes")).StatusCode);
        // En annan person ser bara sina egna och kan inte ändra Johans.
        var joe = await User("tina.teammedlem", "Teammedlem", "joe-doe");
        Assert.Empty((await Read(await joe.GetAsync("/api/me/notes"))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await joe.PutAsJsonAsync($"/api/me/notes/{Id(note)}", new { text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await joe.DeleteAsync($"/api/me/notes/{Id(note)}")).StatusCode);
        Assert.Equal("Förflyttningen finns inte i din plan.", await Error(await joe.PostAsJsonAsync("/api/me/notes", new { text = "x", rowId })));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/me/notes")).StatusCode);
    }

    [Fact]
    public async Task Excel_exporten_är_en_giltig_fil_med_planens_innehåll()
    {
        const string KallePlan = "/api/people/mohammed-ali/competency-plan";
        var kalle = await User("mo.ali", "Teammedlem", "mohammed-ali");
        var plan = await Read(await kalle.GetAsync(KallePlan));
        var periodName = plan.GetProperty("period").GetProperty("name").GetString()!;
        await Read(await kalle.PutAsJsonAsync(KallePlan, new
        {
            rows = RowRequests(plan, new() { ["Test"] = (2, 3, "Läsa <boken> om TDD & öva på kata\nVarje vecka"), ["Frontend/klient"] = (2, 3, null) }),
            goalFuture = new string('å', 3000),
        }));
        await Read(await kalle.PostAsJsonAsync("/api/me/notes", new { text = "Hemlig anteckning" }));
        await Read(await (await Coordinator()).PutAsJsonAsync(KallePlan, new { reviewNotesHtml = "<p>Bra &amp; tydligt.</p><ul><li>Kurs</li></ul>" }));

        var res = await kalle.GetAsync(KallePlan + ".xlsx?notes=true");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", res.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"{periodName} – Mohammed Ali.xlsx", res.Content.Headers.ContentDisposition?.FileNameStar);
        var bytes = await res.Content.ReadAsByteArrayAsync();

        using (var doc = SpreadsheetDocument.Open(new MemoryStream(bytes), false))
        {
            var errors = new OpenXmlValidator().Validate(doc).Select(e => $"{e.Path?.XPath}: {e.Description}").ToList();
            Assert.True(errors.Count == 0, string.Join("\n", errors));
            Assert.Equal(["Kompetensplan", "Önskemål", "Uppföljning", "Avstämning", "Nivåskala", "Mina anteckningar"], SheetNames(doc));
            var cells = Cells(doc, "Kompetensplan");
            Assert.Equal($"{periodName} – Mohammed Ali", cells["A1"]);
            Assert.Equal("Bara för Mohammed Ali, utbildningssamordnare och admin.", cells["A3"]);
            Assert.Equal("Nyckelkompetens", cells["B5"]);
            var frontendRow = cells.First(c => c.Value == "Frontend/klient").Key[1..];
            Assert.Equal("2", cells["G" + frontendRow]);
            Assert.Equal("3", cells["H" + frontendRow]);
            Assert.Equal("Liten ökad kunskap", cells["I" + frontendRow]);
            var testRow = cells.First(c => c.Value == "Test").Key[1..];
            Assert.Equal("Läsa <boken> om TDD & öva på kata\nVarje vecka", cells["J" + testRow]);
            Assert.Contains(cells.Values, v => v.StartsWith("Förflyttningar: 2 · rekommenderat 1–3"));
            Assert.Contains(new string('å', 3000), Cells(doc, "Önskemål").Values);
            var review = Cells(doc, "Avstämning")["B6"];
            Assert.DoesNotContain("<", review);
            Assert.Contains("Bra & tydligt.", review);
            Assert.Contains("Hemlig anteckning", Cells(doc, "Mina anteckningar").Values);
        }

        // Samordnaren får aldrig med personens anteckningar.
        var coordinatorFile = await (await Coordinator()).GetByteArrayAsync(KallePlan + ".xlsx?notes=true");
        using (var doc = SpreadsheetDocument.Open(new MemoryStream(coordinatorFile), false))
            Assert.DoesNotContain("Mina anteckningar", SheetNames(doc));
        // Utan notes=true finns fliken inte heller för personen själv.
        using (var doc = SpreadsheetDocument.Open(new MemoryStream(await kalle.GetByteArrayAsync(KallePlan + ".xlsx")), false))
            Assert.DoesNotContain("Mina anteckningar", SheetNames(doc));
    }

}

/// <summary>Planperioder (v1.20): nästa planperiod tar med förra målet, önskemålen och raderna mot en annan roll.</summary>
public class CompetencyPeriodTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Ny_planperiod_tar_med_förra_målet_önskemålen_och_egna_rader()
    {
        var coordinator = await Coordinator();
        var kalle = await Kalle();
        const string url = "/api/people/kalle-anka/competency-plan";

        // Ett träd för en annan roll, med en nyckelkompetens.
        var created = await Read(await coordinator.PostAsJsonAsync("/api/competency/nodes/outline",
            new { parentId = (int?)null, text = "Testare\n  Testdesign\n  Testautomatisering" }));
        var testareId = Id(created[0]);
        var design = created.EnumerateArray().First(n => n.GetProperty("title").GetString() == "Testdesign");
        await Read(await coordinator.PutAsJsonAsync($"/api/competency/nodes/{Id(design)}", new
        {
            title = "Testdesign", priority = "Hög", isKeyCompetency = true, competencyType = "Kärnkompetens",
        }));

        // Kalle lägger till rader mot rollen Testare och en egen rad i den första planperioden.
        var plan = await Read(await kalle.GetAsync(url));
        var systemutvecklare = plan.GetProperty("tree").GetProperty("id").GetInt32();
        Assert.Equal("Välj ett annat träd än planens eget.",
            await Error(await kalle.PostAsJsonAsync(url + "/other-role", new { treeId = systemutvecklare })));
        plan = await Read(await kalle.PostAsJsonAsync(url + "/other-role", new { treeId = testareId }));
        var other = Row(plan, "Testdesign");
        Assert.Equal("Mot rollen Testare", other.GetProperty("group").GetString());
        Assert.Equal("4–5", other.GetProperty("expectedLevel").GetString());
        plan = await Read(await kalle.PutAsJsonAsync(url, new
        {
            rows = RowRequests(plan, new() { ["Testdesign"] = (1, 2, "Kurs"), ["Frontend/klient"] = (2, 4, "Vue-kursen") }, "Säkerhetsgranskning"),
        }));
        var own = Rows(plan).First(r => r.GetProperty("title").GetString() == "Säkerhetsgranskning");
        await Read(await kalle.PutAsJsonAsync(url, new
        {
            rows = RowRequests(plan, new() { ["Säkerhetsgranskning"] = (1, 3, null) }),
        }));
        var firstPeriod = plan.GetProperty("period").GetProperty("name").GetString();
        _ = own;

        // Samordnaren skapar nästa planperiod, som öppnar i dag.
        var today = DateOnly.FromDateTime(DateTime.Today);
        Assert.Equal("Sista dag kan inte vara före öppningsdagen.", await Error(await coordinator.PostAsJsonAsync("/api/competency/periods",
            new { name = "Kompetensplan nästa", opensOn = today, dueOn = today.AddDays(-1) })));
        var period = await Read(await coordinator.PostAsJsonAsync("/api/competency/periods", new
        {
            name = "Kompetensplan nästa", opensOn = today, dueOn = today.AddDays(20), recommendedMoves = 2,
            defaultFollowUpOn = today.AddMonths(4),
        }));
        Assert.True(period.GetProperty("isOpen").GetBoolean());
        Assert.Contains("Planperioden Kompetensplan nästa skapades", (await Changes(coordinator, "take=1"))[0].GetProperty("summary").GetString());

        var next = await Read(await kalle.GetAsync(url));
        Assert.Equal("Kompetensplan nästa", next.GetProperty("period").GetProperty("name").GetString());
        Assert.Equal(firstPeriod, next.GetProperty("previousPeriodName").GetString());
        Assert.Equal("Utkast", next.GetProperty("status").GetString());
        Assert.Equal(0, next.GetProperty("moves").GetInt32());
        // Nu och Mål är tomma. Förra årets Nu och Mål följer med.
        Assert.All(Rows(next), r => Assert.Equal(JsonValueKind.Null, r.GetProperty("current").ValueKind));
        var frontend = Row(next, "Frontend/klient");
        Assert.Equal(2, frontend.GetProperty("previousCurrent").GetInt32());
        Assert.Equal(4, frontend.GetProperty("previousTarget").GetInt32());
        // Raderna mot en annan roll och de egna raderna följer med.
        Assert.Equal("Testare", next.GetProperty("otherRoleTree").GetProperty("title").GetString());
        Assert.Equal(1, Row(next, "Testdesign").GetProperty("previousCurrent").GetInt32());
        Assert.Equal(3, Row(next, "Säkerhetsgranskning").GetProperty("previousTarget").GetInt32());
        // Önskemålen kopieras med Fortfarande aktuellt.
        Assert.All(next.GetProperty("wishes").EnumerateArray(), w => Assert.True(w.GetProperty("stillRelevant").GetBoolean()));
        Assert.Equal("Bli trygg i frontend så att jag kan ta fler uppgifter i UppdragY.", next.GetProperty("goalNow").GetString());

        // Resultatet räknas när Nu fylls i.
        var saved = await Read(await kalle.PutAsJsonAsync(url, new
        {
            rows = RowRequests(next, new() { ["Frontend/klient"] = (3, 4, null), ["Testdesign"] = (2, 2, null), ["Säkerhetsgranskning"] = (1, 1, null) }),
        }));
        Assert.Equal("Delvis", Row(saved, "Frontend/klient").GetProperty("result").GetString());
        Assert.Equal("Uppnått", Row(saved, "Testdesign").GetProperty("result").GetString());
        Assert.Equal("Inte uppnått", Row(saved, "Säkerhetsgranskning").GetProperty("result").GetString());

        // Raderna mot en annan roll tas bort tillsammans.
        var removed = await Read(await kalle.PostAsJsonAsync(url + "/other-role", new { treeId = (int?)null }));
        Assert.DoesNotContain(Rows(removed), r => r.GetProperty("kind").GetString() == "AnnanRoll");
        Assert.Equal(JsonValueKind.Null, removed.GetProperty("otherRoleTree").ValueKind);

        // Den förra planen går fortfarande att läsa.
        var periods = next.GetProperty("periods").EnumerateArray().ToList();
        Assert.Equal(2, periods.Count);
        var old = await Read(await kalle.GetAsync($"{url}?period={periods[1].GetProperty("id").GetInt32()}"));
        Assert.Equal(firstPeriod, old.GetProperty("period").GetProperty("name").GetString());

        // Gallring: innevarande och förra planperioden behålls.
        Assert.Equal("Innevarande och förra planperioden behålls. Äldre planperioder kan tas bort.",
            await Error(await coordinator.DeleteAsync($"/api/competency/periods/{Id(period)}")));

        // En stängd period kan läsas men inte ändras.
        await Read(await coordinator.PutAsJsonAsync($"/api/competency/periods/{Id(period)}", new
        {
            name = "Kompetensplan nästa", opensOn = today, dueOn = today.AddDays(20), closed = true,
        }));
        Assert.Equal("Planperioden Kompetensplan nästa stängdes", (await Changes(coordinator, "take=1"))[0].GetProperty("summary").GetString());
        var closed = await Read(await kalle.GetAsync($"{url}?period={Id(period)}"));
        Assert.False(closed.GetProperty("canEdit").GetBoolean());
        Assert.Equal("Planperioden är stängd.", await Error(await kalle.PutAsJsonAsync($"{url}?period={Id(period)}", new { goalNow = "x" })));
    }
}

/// <summary>Flytta in i trädet (v1.23): en egen rad blir ett område i kompetensmatrisen.</summary>
public class CompetencyRowToTreeTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private const string KallePlan = "/api/people/kalle-anka/competency-plan";
    private const string AnnaPlan = "/api/people/anna-svensson/competency-plan";

    private static List<JsonElement> Titled(JsonElement plan, string title) =>
        Rows(plan).Where(r => r.GetProperty("title").GetString() == title).ToList();

    [Fact]
    public async Task En_egen_rad_blir_en_nyckelkompetens_och_samma_rad_i_andra_planer_följer_med()
    {
        var coordinator = await Coordinator();
        var kalle = await Kalle();

        // Kalle och Anna har var sin egen rad med samma namn, stavat lite olika.
        var plan = await Read(await kalle.GetAsync(KallePlan));
        plan = await Read(await kalle.PutAsJsonAsync(KallePlan, new { rows = RowRequests(plan, new(), "Säkerhetsgranskning") }));
        plan = await Read(await kalle.PutAsJsonAsync(KallePlan, new
        {
            rows = RowRequests(plan, new() { ["Säkerhetsgranskning"] = (1, 3, "OWASP-kursen") }),
        }));
        var own = Row(plan, "Säkerhetsgranskning");
        Assert.Equal("Egen", own.GetProperty("kind").GetString());
        var anna = await Read(await coordinator.GetAsync(AnnaPlan));
        await Read(await coordinator.PutAsJsonAsync(AnnaPlan, new { rows = RowRequests(anna, new(), "säkerhets-granskning") }));

        var root = plan.GetProperty("tree").GetProperty("id").GetInt32();
        var url = $"{KallePlan}/rows/{Id(own)}/to-tree";

        // Bara utbildningssamordnare och admin.
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PostAsJsonAsync(url, new { parentId = root })).StatusCode);
        Assert.Equal("Välj var i trädet området ska ligga.", await Error(await coordinator.PostAsJsonAsync(url, new { })));
        Assert.Equal("Välj kompetenstyp: Kärnkompetens, Breddkompetens.",
            await Error(await coordinator.PostAsJsonAsync(url, new { parentId = root, isKeyCompetency = true })));
        // En nyckelkompetens får inte ligga under en annan.
        var model = await Read(await coordinator.GetAsync("/api/competency/model"));
        var stod = model.GetProperty("nodes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Stödtjänster");
        Assert.Contains("ligger under nyckelkompetensen Stödtjänster", await Error(await coordinator.PostAsJsonAsync(url,
            new { parentId = Id(stod), isKeyCompetency = true, competencyType = "Kärnkompetens" })));

        var res = await Read(await coordinator.PostAsJsonAsync(url, new
        {
            parentId = root, isKeyCompetency = true, competencyType = "Kärnkompetens", priority = "Hög",
        }));
        Assert.Equal(1, res.GetProperty("otherPlans").GetInt32());
        Assert.Equal("Säkerhetsgranskning", res.GetProperty("node").GetProperty("title").GetString());
        var row = Assert.Single(Titled(res.GetProperty("plan"), "Säkerhetsgranskning"));
        Assert.Equal("Trad", row.GetProperty("kind").GetString());
        Assert.Equal("Kärnkompetens", row.GetProperty("group").GetString());
        Assert.Equal("Hog", row.GetProperty("priority").GetString());
        Assert.Equal("4–5", row.GetProperty("expectedLevel").GetString());
        Assert.Equal(3, row.GetProperty("target").GetInt32());
        Assert.Equal("OWASP-kursen", row.GetProperty("howText").GetString());
        Assert.Equal(Id(own), Id(row));
        // Området hamnar sist i trädet, men kompetenstypen delas inte i två grupper.
        var groups = Rows(res.GetProperty("plan")).Select(r => r.GetProperty("group").GetString()).ToList();
        var runs = groups.Where((g, i) => i == 0 || groups[i - 1] != g).ToList();
        Assert.Equal(runs.Distinct().Count(), runs.Count);

        // Kalle ser samma rad, en gång. Annas egna rad har också blivit raden från trädet.
        Assert.Single(Titled(await Read(await kalle.GetAsync(KallePlan)), "Säkerhetsgranskning"));
        anna = await Read(await coordinator.GetAsync(AnnaPlan));
        Assert.Equal("Trad", Assert.Single(Titled(anna, "Säkerhetsgranskning")).GetProperty("kind").GetString());
        Assert.DoesNotContain(Rows(anna), r => r.GetProperty("title").GetString() == "säkerhets-granskning");

        // Loggen: området i kompetensmatrisen, och en neutral rad i planen som Kalle ser.
        var changes = await Changes(coordinator);
        Assert.Contains(changes, c => c.GetProperty("summary").GetString()!.Contains("lades till i kompetensmatrisen från en egen rad i en kompetensplan"));
        Assert.Contains(await Changes(kalle), c => c.GetProperty("summary").GetString()!.StartsWith("En egen rad i ")
            && c.GetProperty("summary").GetString()!.EndsWith("för Kalle Anka"));

        // Namnet finns redan i trädet, och raden går inte att flytta igen.
        Assert.Equal("Bara egna rader kan flyttas in i trädet.", await Error(await coordinator.PostAsJsonAsync(url, new { parentId = root })));
        plan = await Read(await kalle.PutAsJsonAsync(KallePlan, new { rows = RowRequests(await Read(await kalle.GetAsync(KallePlan)), new(), "Säkerhetsgranskning") }));
        var again = Titled(plan, "Säkerhetsgranskning").First(r => r.GetProperty("kind").GetString() == "Egen");
        var againUrl = $"{KallePlan}/rows/{Id(again)}/to-tree";
        Assert.StartsWith("Det finns redan ett område som heter Säkerhetsgranskning",
            await Error(await coordinator.PostAsJsonAsync(againUrl, new { parentId = root })));
        Assert.Equal("Planen har redan en rad för Säkerhetsgranskning.",
            await Error(await coordinator.PostAsJsonAsync(againUrl, new { nodeId = Id(res.GetProperty("node")) })));
    }

    [Fact]
    public async Task Ett_område_som_inte_är_nyckelkompetens_lämnar_raden_bland_de_egna_tills_det_blir_det()
    {
        var coordinator = await Coordinator();
        var kalle = await Kalle();
        var plan = await Read(await kalle.GetAsync(KallePlan));
        plan = await Read(await kalle.PutAsJsonAsync(KallePlan, new { rows = RowRequests(plan, new(), "Kubernetes") }));
        plan = await Read(await kalle.PutAsJsonAsync(KallePlan, new { rows = RowRequests(plan, new() { ["Kubernetes"] = (0, 2, "Labb") }) }));
        var own = Row(plan, "Kubernetes");
        var root = plan.GetProperty("tree").GetProperty("id").GetInt32();

        var res = await Read(await coordinator.PostAsJsonAsync($"{KallePlan}/rows/{Id(own)}/to-tree", new { parentId = root, priority = "Medel" }));
        var row = Row(res.GetProperty("plan"), "Kubernetes");
        Assert.Equal("Egen", row.GetProperty("kind").GetString());
        Assert.Equal("Egna rader", row.GetProperty("group").GetString());
        Assert.Equal("Medel", row.GetProperty("priority").GetString());
        var nodeId = Id(res.GetProperty("node"));
        Assert.Equal(nodeId, row.GetProperty("nodeId").GetInt32());
        // Den kopplade raden har områdets namn, även om planen sparas med ett annat.
        var renamed = RowRequests(res.GetProperty("plan"), new()).Select(r =>
            JsonSerializer.SerializeToElement(r, Json)).Select(e => e.GetProperty("title").GetString() == "Kubernetes"
                ? (object)new { id = Id(e), title = "K8s", current = 0, target = 2, howText = "Labb" } : e).ToList();
        Assert.Equal("Kubernetes", Row(await Read(await kalle.PutAsJsonAsync(KallePlan, new { rows = renamed })), "Kubernetes")
            .GetProperty("title").GetString());

        // Samordnaren gör området till nyckelkompetens: raden flyttar upp, med det som är ifyllt, och blir inte dubbel.
        await Read(await coordinator.PutAsJsonAsync($"/api/competency/nodes/{nodeId}", new
        {
            title = "Kubernetes", priority = "Medel", isKeyCompetency = true, competencyType = "Breddkompetens",
        }));
        var after = await Read(await kalle.GetAsync(KallePlan));
        var moved = Assert.Single(Titled(after, "Kubernetes"));
        Assert.Equal("Trad", moved.GetProperty("kind").GetString());
        Assert.Equal("Breddkompetens", moved.GetProperty("group").GetString());
        Assert.Equal(2, moved.GetProperty("target").GetInt32());
        Assert.Equal("Labb", moved.GetProperty("howText").GetString());
    }
}
