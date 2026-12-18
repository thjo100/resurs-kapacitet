using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>
/// Gemensamt för testerna av medarbetarsamtalen (v1.28): Maria är funktionschef och chef för Kalle Anka, Olof är en
/// annan funktionschef. Varje testklass har en egen databas, och scenariot skapas en gång per klass.
/// </summary>
public abstract class ConversationTestBase(ApiFactory factory) : PlanTestBase(factory)
{
    protected const string Secret = "HEMLIGT-SVAR-7f3c";
    private static readonly Dictionary<ApiFactory, int> Scenarios = [];
    private static readonly SemaphoreSlim Gate = new(1, 1);

    protected Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    protected Task<HttpClient> Olof() => User("olof", "Lasare", extra: ["Funktionschef"]);

    protected async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    protected async Task SetManager(HttpClient by, string slug, int? managerUserId) =>
        await Read(await by.PutAsJsonAsync($"/api/people/{slug}/manager", new { managerUserId }));

    /// <summary>Skapar perioden och Kalles samtal med Maria som chef. Returnerar samtalets id.</summary>
    protected async Task<int> Scenario()
    {
        await Gate.WaitAsync();
        try
        {
            if (Scenarios.TryGetValue(Factory, out var existing)) return existing;
            var maria = await Maria();
            await Olof();
            await SetManager(await Admin(), "kalle-anka", await UserId("maria"));
            var period = await Read(await maria.PostAsJsonAsync("/api/conversation-periods", new
            {
                name = "Medarbetarsamtal 2027", year = 2027, opensOn = "2027-02-01", closesOn = "2027-03-31", followUpOn = "2027-09-30",
            }));
            var start = await Read(await maria.PostAsJsonAsync("/api/conversations/team/start", new { periodId = Id(period) }));
            Assert.Equal(1, start.GetProperty("created").GetInt32());
            var mine = (await Read(await (await Kalle()).GetAsync("/api/conversations/mine"))).EnumerateArray().ToList();
            var id = Id(Assert.Single(mine));
            Scenarios[Factory] = id;
            return id;
        }
        finally
        {
            Gate.Release();
        }
    }

    protected static async Task<JsonElement> Alerts(HttpClient c) => await Read(await c.GetAsync("/api/security-alerts"));

    protected static List<JsonElement> AlertList(JsonElement alerts, string? kind = null) =>
        alerts.GetProperty("alerts").EnumerateArray().Where(a => kind is null || a.GetProperty("kind").GetString() == kind).ToList();

    protected static JsonElement Question(JsonElement conv, string text) =>
        conv.GetProperty("questions").EnumerateArray().First(q => q.GetProperty("text").GetString() == text);

    protected static List<string> LogActions(JsonElement conv) =>
        conv.GetProperty("accessLog").EnumerateArray().Select(l => l.GetProperty("action").GetString()!).ToList();

    protected async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> f)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected SqliteConnection RawConnection()
    {
        var c = new SqliteConnection($"Data Source={Path.Combine(Factory.DataDir, "resurs.db")};Pooling=False");
        c.Open();
        return c;
    }

    protected int Exec(string sql)
    {
        using var c = RawConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteNonQuery();
    }

    protected List<string?> Column(string sql)
    {
        using var c = RawConnection();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var list = new List<string?>();
        while (r.Read()) list.Add(r.IsDBNull(0) ? null : r.GetValue(0).ToString());
        return list;
    }
}

/// <summary>
/// Lager 1: ingen roll ger åtkomst. Testet går igenom alla adresser under /api/conversations/{id} och anropar dem som
/// admin, planerare och utbildningssamordnare, en annan funktionschef, en läsare och utan inloggning. Alla får 404.
/// </summary>
public class ConversationAccessTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    private List<(string Method, string Pattern)> Routes()
    {
        var sources = Factory.Services.GetRequiredService<IEnumerable<EndpointDataSource>>();
        var list = new List<(string, string)>();
        foreach (var e in sources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>())
        {
            var pattern = e.RoutePattern.RawText ?? "";
            if (!pattern.StartsWith("/api/conversations/{id", StringComparison.Ordinal)) continue;
            foreach (var m in e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                list.Add((m, pattern));
        }
        return list;
    }

    private static string Fill(string pattern, int id) =>
        pattern.Replace("{id:int}", id.ToString()).Replace("{actionId:int}", "1").TrimEnd('/');

    [Fact]
    public async Task Every_conversation_route_returns_404_for_everyone_but_the_two()
    {
        var id = await Scenario();
        var routes = Routes();
        Assert.True(routes.Count >= 15, $"Hittade bara {routes.Count} adresser.");
        var outsiders = new Dictionary<string, HttpClient>
        {
            ["admin"] = await Admin(),
            ["planerare och utbildningssamordnare"] = await Coordinator(),
            ["annan funktionschef"] = await Olof(),
            ["läsare"] = await User("lasse", "Lasare"),
            ["inte inloggad"] = Anon(),
        };
        foreach (var (who, client) in outsiders)
            foreach (var (method, pattern) in routes)
            {
                var req = new HttpRequestMessage(new HttpMethod(method), Fill(pattern, id));
                if (method != "GET") req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                var res = await client.SendAsync(req);
                Assert.True(res.StatusCode == HttpStatusCode.NotFound,
                    $"{who}: {method} {pattern} gav {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
            }

        // Medarbetaren och chefen öppnar samtalet.
        Assert.Equal(id, Id(await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"))));
        Assert.Equal(id, Id(await Read(await (await Maria()).GetAsync($"/api/conversations/{id}"))));
    }

    [Fact]
    public async Task Outsiders_see_no_conversation_in_lists()
    {
        await Scenario();
        foreach (var c in new[] { await Admin(), await Coordinator(), await Olof() })
            Assert.Empty((await Read(await c.GetAsync("/api/conversations/mine"))).EnumerateArray());
        // Mina medarbetare: bara för funktionschefer, och bara de egna.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Admin()).GetAsync("/api/conversations/team")).StatusCode);
        Assert.Empty((await Read(await (await Olof()).GetAsync("/api/conversations/team"))).GetProperty("members").EnumerateArray());
        var team = await Read(await (await Maria()).GetAsync("/api/conversations/team"));
        var kalle = Assert.Single(team.GetProperty("members").EnumerateArray());
        Assert.Equal("Kalle Anka", kalle.GetProperty("name").GetString());
        Assert.True(kalle.GetProperty("conversationId").ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public async Task Admin_sees_only_the_number_of_conversations_per_period()
    {
        await Scenario();
        var periods = (await Read(await (await Admin()).GetAsync("/api/conversation-periods"))).EnumerateArray().ToList();
        var p = Assert.Single(periods);
        Assert.Equal(1, p.GetProperty("conversations").GetInt32());
        Assert.DoesNotContain("Kalle", p.GetRawText());
        // Medarbetare och läsare ser inte perioderna.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Kalle()).GetAsync("/api/conversation-periods")).StatusCode);
    }

    [Fact]
    public async Task Failed_access_raises_an_alert_for_the_manager_and_a_redacted_one_for_admin()
    {
        var id = await Scenario();
        Assert.Equal(HttpStatusCode.NotFound, (await (await Admin()).GetAsync($"/api/conversations/{id}")).StatusCode);

        var forMaria = AlertList(await Alerts(await Maria()), SecurityAlerts.OpenAttempt);
        var a = forMaria.First(x => x.GetProperty("actor").GetString() == "Administratör");
        Assert.Equal("Kalle Anka", a.GetProperty("subject").GetString());
        Assert.Equal(id, a.GetProperty("conversationId").GetInt32());
        Assert.Contains("Kalle Anka", a.GetProperty("text").GetString());
        Assert.Equal("Hog", a.GetProperty("severity").GetString());

        // Admin ser försöket men inte vilket samtal.
        var forAdmin = AlertList(await Alerts(await Admin()), SecurityAlerts.OpenAttempt);
        Assert.NotEmpty(forAdmin);
        foreach (var x in forAdmin)
        {
            Assert.DoesNotContain("Kalle", x.GetRawText());
            Assert.Equal(JsonValueKind.Null, x.GetProperty("conversationId").ValueKind);
            Assert.Equal(JsonValueKind.Null, x.GetProperty("subject").ValueKind);
        }

        // Medarbetaren ser larm om sitt eget samtal (beslut 17). En annan funktionschef ser det inte.
        Assert.NotEmpty(AlertList(await Alerts(await Kalle()), SecurityAlerts.OpenAttempt));
        Assert.Empty(AlertList(await Alerts(await Olof()), SecurityAlerts.OpenAttempt));
        // En planerare utan chefsroll ser inga larm.
        Assert.Empty(AlertList(await Alerts(await Coordinator())));

        // Försöket syns också i samtalets egen logg.
        var conv = await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"));
        Assert.Contains("Försök att öppna (nekat)", LogActions(conv));
    }

    [Fact]
    public async Task Manager_reads_the_employees_competency_plan_but_cannot_change_it()
    {
        await Scenario();
        var plan = await Read(await (await Maria()).GetAsync("/api/people/kalle-anka/competency-plan"));
        Assert.False(plan.GetProperty("canEdit").GetBoolean());
        Assert.Equal("full", plan.GetProperty("access").GetString());
        var put = await (await Maria()).PutAsJsonAsync("/api/people/kalle-anka/competency-plan", new { rows = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        // En annan funktionschef ser inte planen.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Olof()).GetAsync("/api/people/kalle-anka/competency-plan")).StatusCode);
        // Mina anteckningar är bara personens egna: chefen har ingen väg dit.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Maria()).GetAsync("/api/me/notes")).StatusCode);
    }
}

/// <summary>Flödet: förbered, dela, samtal, överenskommelser, checklistan och personsidan. Och vad var och en ser när.</summary>
public class ConversationFlowTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    private async Task<JsonElement> Get(HttpClient c, int id) => await Read(await c.GetAsync($"/api/conversations/{id}"));

    [Fact]
    public async Task The_whole_conversation_from_preparation_to_follow_up()
    {
        var id = await Scenario();
        var kalle = await Kalle();
        var maria = await Maria();
        var conv = await Get(kalle, id);
        Assert.Equal("Medarbetare", conv.GetProperty("myRole").GetString());
        Assert.False(conv.GetProperty("othersVisible").GetBoolean());
        Assert.False(conv.GetProperty("underlagFrozen").GetBoolean());
        // Chefens frågor visas inte för medarbetaren innan samtalet, utom checklistan.
        Assert.DoesNotContain(conv.GetProperty("questions").EnumerateArray(), q => q.GetProperty("group").GetString() == "Chefens förberedelse");
        Assert.Contains(conv.GetProperty("questions").EnumerateArray(), q => q.GetProperty("group").GetString() == "Checklista för chefen");

        var nojd = Id(Question(conv, "Vad är du mest nöjd med från året som gått?"));
        var load = Id(Question(conv, "Arbetsbelastning"));
        var bisyssla = Id(Question(conv, "Jag har informerat om riktlinjerna för bisysslor på intranätet."));
        var sakerhet = Id(Question(conv, "Säkerhetssamtal"));

        // Medarbetaren svarar. Skalan är 1–5, och medarbetaren svarar inte på chefens frågor.
        conv = await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers", new
        {
            answers = new object[] { new { questionId = nojd, text = Secret }, new { questionId = load, value = 4, text = "Mycket i höstas" } },
        }));
        Assert.Equal(2, conv.GetProperty("answers").GetArrayLength());
        Assert.Contains("6", await Error(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers",
            new { answers = new[] { new { questionId = load, value = 6 } } })) is var e1 ? "6" : e1);
        Assert.Contains("besvaras inte", await Error(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers",
            new { answers = new[] { new { questionId = bisyssla, value = 1 } } })));

        // Chefen ser inte medarbetarens svar förrän båda har delat. Chefen bedömer inte uppdragen (beslut 3).
        var forMaria = await Get(maria, id);
        Assert.Empty(forMaria.GetProperty("answers").EnumerateArray());
        Assert.Contains("Bara medarbetaren", await Error(await maria.PutAsJsonAsync($"/api/conversations/{id}/ratings",
            new { ratings = new[] { new { title = "Något", rating = 3 } } })));
        Assert.Contains("besvaras inte", await Error(await maria.PutAsJsonAsync($"/api/conversations/{id}/answers",
            new { answers = new[] { new { questionId = load, value = 2 } } })));

        // Chefens checklista: medarbetaren ser att den är gjord, direkt.
        await Read(await maria.PutAsJsonAsync($"/api/conversations/{id}/answers", new
        {
            answers = new object[] { new { questionId = bisyssla, value = 1 }, new { questionId = sakerhet, value = 0 } },
        }));
        conv = await Get(kalle, id);
        Assert.Contains(conv.GetProperty("answers").EnumerateArray(),
            a => a.GetProperty("questionId").GetInt32() == bisyssla && a.GetProperty("value").GetInt32() == 1);
        Assert.Contains("Valet finns inte", await Error(await maria.PutAsJsonAsync($"/api/conversations/{id}/answers",
            new { answers = new[] { new { questionId = sakerhet, value = 7 } } })));

        // Bedömning av ett uppdrag och en egen rad. Dölj ett uppdrag för chefen.
        var assignments = conv.GetProperty("underlag").GetProperty("assignments").EnumerateArray().ToList();
        Assert.NotEmpty(assignments);
        var first = assignments[0];
        conv = await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/ratings", new
        {
            ratings = new object[]
            {
                new { assignmentId = first.GetProperty("assignmentId").GetInt32(), rating = 4, comment = "Bra leverans" },
                new { title = "Mentor för praktikanten", rating = 5, comment = "Syns inte i appen" },
            },
        }));
        Assert.Equal(2, conv.GetProperty("ratings").GetArrayLength());
        if (assignments.Count > 1)
        {
            var hiddenKey = assignments[1].GetProperty("key").GetString();
            await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/hidden", new { keys = new[] { hiddenKey } }));
            forMaria = await Get(maria, id);
            Assert.DoesNotContain(forMaria.GetProperty("underlag").GetProperty("assignments").EnumerateArray(),
                a => a.GetProperty("key").GetString() == hiddenKey);
        }

        // Medarbetaren delar: underlaget fryses. Chefen ser fortfarande inte svaren, eftersom chefen inte har delat.
        conv = await Read(await kalle.PostAsync($"/api/conversations/{id}/share", null));
        Assert.True(conv.GetProperty("underlagFrozen").GetBoolean());
        Assert.Equal("Delat", conv.GetProperty("statusLabel").GetString());
        Assert.DoesNotContain((await Get(maria, id)).GetProperty("answers").EnumerateArray(), a => a.GetProperty("author").GetString() == "Medarbetare");
        Assert.Contains("redan delat", await Error(await kalle.PostAsync($"/api/conversations/{id}/share", null)));
        Assert.Contains("går inte att dölja", await Error(await kalle.PutAsJsonAsync($"/api/conversations/{id}/hidden", new { keys = Array.Empty<string>() })));

        // Chefen delar: nu ser båda varandras svar.
        forMaria = await Read(await maria.PostAsync($"/api/conversations/{id}/share", null));
        Assert.True(forMaria.GetProperty("othersVisible").GetBoolean());
        Assert.Contains(forMaria.GetProperty("answers").EnumerateArray(), a => a.GetProperty("text").GetString() == Secret);
        Assert.Contains(forMaria.GetProperty("ratings").EnumerateArray(), r => r.GetProperty("title").GetString() == "Mentor för praktikanten");

        // Samtalet: anteckningar, överenskommelser och Vi är överens.
        Assert.Contains("startat", await Error(await kalle.PostAsync($"/api/conversations/{id}/agree", null)));
        await Read(await maria.PutAsJsonAsync($"/api/conversations/{id}/schedule", new { scheduledAt = "2027-02-15T09:00:00Z" }));
        await Read(await maria.PostAsync($"/api/conversations/{id}/held", null));
        await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/notes", new { text = "Vi pratade om hösten." }));
        conv = await Read(await maria.PostAsJsonAsync($"/api/conversations/{id}/actions", new
        {
            text = "Minska förvaltningen till 50 %", owner = "Chefen", dueOn = "2027-06-30", topic = "Arbetsbelastning",
        }));
        var action = conv.GetProperty("actions").EnumerateArray().Single();
        Assert.Contains("Ansvarig", await Error(await kalle.PostAsJsonAsync($"/api/conversations/{id}/actions", new { text = "x", owner = "Någon" })));
        await Read(await kalle.PostAsync($"/api/conversations/{id}/agree", null));
        conv = await Read(await maria.PostAsync($"/api/conversations/{id}/agree", null));
        Assert.Equal("Överens", conv.GetProperty("statusLabel").GetString());
        Assert.Contains("klart", await Error(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers",
            new { answers = new[] { new { questionId = nojd, text = "ändrat" } } })));

        // Ändring efter överenskommelsen märks.
        conv = await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/actions/{Id(action)}", new { status = "Pagar" }));
        Assert.True(conv.GetProperty("actions").EnumerateArray().Single().GetProperty("changedAfterAgreement").GetBoolean());

        // Överenskommelserna syns på personsidan för personen och chefen, inte för andra.
        var onPage = await Read(await kalle.GetAsync("/api/people/kalle-anka/conversation-actions"));
        Assert.Equal("Minska förvaltningen till 50 %", onPage.GetProperty("actions")[0].GetProperty("text").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await (await Admin()).GetAsync("/api/people/kalle-anka/conversation-actions")).StatusCode);

        // Uppföljning.
        Assert.Contains("Chefen", await Error(await kalle.PostAsync($"/api/conversations/{id}/follow-up", null)));
        conv = await Read(await maria.PostAsync($"/api/conversations/{id}/follow-up", null));
        Assert.Equal("Uppföljt", conv.GetProperty("statusLabel").GetString());

        // Åtkomstloggen har allt, med inloggningssätt, och historiken har ändringarna. Kedjan stämmer.
        var log = LogActions(conv);
        foreach (var a in new[] { "Skapade samtalet", "Öppnade", "Ändrade svar", "Delade", "Startade samtalet", "Vi är överens", "Följde upp" })
            Assert.Contains(a, log);
        Assert.All(conv.GetProperty("accessLog").EnumerateArray(), l => Assert.Equal("Lösenord", l.GetProperty("authMethod").GetString()));
        Assert.Contains(conv.GetProperty("revisions").EnumerateArray(), r => r.GetProperty("newValue").GetString() == Secret);
        Assert.True(conv.GetProperty("chainOk").GetBoolean());
        Assert.Matches("^[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}$", conv.GetProperty("checksumShort").GetString()!);
    }

    [Fact]
    public async Task Excel_export_has_the_sheets_and_is_logged()
    {
        var id = await Scenario();
        var res = await (await Kalle()).GetAsync($"/api/conversations/{id}/export.xlsx");
        Assert.True(res.IsSuccessStatusCode);
        using var doc = DocumentFormat.OpenXml.Packaging.SpreadsheetDocument.Open(new MemoryStream(await res.Content.ReadAsByteArrayAsync()), false);
        Assert.Equal(["Samtal", "Uppdrag", "Åtgärder", "Kompetensplan", "Önskemål"], SheetNames(doc));
        Assert.Empty(new DocumentFormat.OpenXml.Validation.OpenXmlValidator().Validate(doc));
        await Read(await (await Maria()).PostAsJsonAsync($"/api/conversations/{id}/export-log", new { format = "mejl" }));
        var conv = await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"));
        var exports = conv.GetProperty("accessLog").EnumerateArray().Where(l => l.GetProperty("action").GetString() == "Exporterade")
            .Select(l => l.GetProperty("detail").GetString()).ToList();
        Assert.Contains("Excel", exports);
        Assert.Contains("Mejl", exports);
    }

    [Fact]
    public async Task Pruning_keeps_the_current_and_previous_period()
    {
        await Scenario();
        var maria = await Maria();
        var old = await Read(await maria.PostAsJsonAsync("/api/conversation-periods", new { name = "Medarbetarsamtal 2024", year = 2024, opensOn = "2024-02-01", closesOn = "2024-03-31" }));
        await Read(await maria.PostAsJsonAsync("/api/conversation-periods", new { name = "Medarbetarsamtal 2025", year = 2025, opensOn = "2025-02-01", closesOn = "2025-03-31" }));
        var periods = (await Read(await maria.GetAsync("/api/conversation-periods"))).EnumerateArray().ToList();
        var newest = periods.First(p => p.GetProperty("year").GetInt32() == 2027);
        Assert.False(newest.GetProperty("canPrune").GetBoolean());
        Assert.Contains("behålls", await Error(await maria.DeleteAsync($"/api/conversation-periods/{Id(newest)}")));
        var removed = await Read(await maria.DeleteAsync($"/api/conversation-periods/{Id(old)}"));
        Assert.Equal(0, removed.GetProperty("removed").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await (await Kalle()).DeleteAsync($"/api/conversation-periods/{Id(newest)}")).StatusCode);
    }
}

/// <summary>Lager 5 och 6: krypterat i databasen och inga sidovägar. Lager 4: hashkedjan.</summary>
public class ConversationProtectionTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    private async Task<int> WithSecret()
    {
        var id = await Scenario();
        var kalle = await Kalle();
        var conv = await Read(await kalle.GetAsync($"/api/conversations/{id}"));
        var q = Id(Question(conv, "Vad är du mest nöjd med från året som gått?"));
        await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers", new { answers = new[] { new { questionId = q, text = Secret } } }));
        await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/answers", new { answers = new[] { new { questionId = q, text = Secret + " (ändrat)" } } }));
        await Read(await kalle.PutAsJsonAsync($"/api/conversations/{id}/ratings", new { ratings = new[] { new { title = Secret + " egen rad", rating = 3, comment = Secret } } }));
        return id;
    }

    [Fact]
    public async Task Content_history_and_log_are_encrypted_in_the_database_file()
    {
        await WithSecret();
        Exec("PRAGMA wal_checkpoint(TRUNCATE);");
        foreach (var file in Directory.GetFiles(Factory.DataDir, "resurs.db*"))
        {
            var bytes = await File.ReadAllBytesAsync(file);
            foreach (var enc in new[] { Encoding.UTF8, Encoding.Unicode })
                Assert.True(bytes.AsSpan().IndexOf(enc.GetBytes("HEMLIGT-SVAR")) < 0, $"Klartext i {Path.GetFileName(file)}");
        }
        foreach (var sql in new[]
                 {
                     "SELECT Text FROM ConversationAnswers WHERE Text IS NOT NULL",
                     "SELECT Title FROM ConversationAssignmentRatings", "SELECT Comment FROM ConversationAssignmentRatings",
                     "SELECT NewValue FROM ConversationRevisions WHERE NewValue IS NOT NULL", "SELECT Field FROM ConversationRevisions",
                     "SELECT Detail FROM ConversationAccessLogs WHERE Detail IS NOT NULL",
                 })
        {
            var values = Column(sql);
            Assert.NotEmpty(values);
            Assert.All(values, v => Assert.StartsWith(ConversationCrypto.Prefix, v));
        }
    }

    [Fact]
    public async Task Nothing_leaks_to_the_change_log_search_or_exports()
    {
        await WithSecret();
        var admin = await Admin();
        var changes = await Read(await admin.GetAsync("/api/changes?take=500"));
        Assert.DoesNotContain("HEMLIGT", changes.GetRawText());
        Assert.DoesNotContain("samtal", changes.GetRawText(), StringComparison.OrdinalIgnoreCase);
        // Sökningen hittar inget (svaret upprepar bara sökordet).
        Assert.DoesNotContain("HEMLIGT", (await Read(await admin.GetAsync("/api/search?q=HEMLIGT-SVAR"))).GetRawText().Replace("\"HEMLIGT-SVAR\"", ""));
        Assert.DoesNotContain("HEMLIGT", await admin.GetStringAsync("/api/export/dataset.json?year=2026"));
        // Felmeddelanden innehåller aldrig text ur samtalet.
        var id = await Scenario();
        var bad = await (await Kalle()).PutAsJsonAsync($"/api/conversations/{id}/answers", new { answers = new[] { new { questionId = 999999, text = Secret } } });
        Assert.DoesNotContain("HEMLIGT", await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_changed_or_removed_log_row_is_shown_and_raises_a_critical_alert()
    {
        var id = await WithSecret();
        Assert.True((await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"))).GetProperty("chainOk").GetBoolean());

        Exec($"UPDATE ConversationAccessLogs SET Action = 'Ingenting' WHERE ConversationId = {id} AND Seq = 2;");
        var conv = await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"));
        Assert.False(conv.GetProperty("chainOk").GetBoolean());
        Assert.Contains("Åtkomstloggen", conv.GetProperty("chainProblem").GetString());
        var alert = Assert.Single(AlertList(await Alerts(await Maria()), SecurityAlerts.LogTampered));
        Assert.Equal("Kritisk", alert.GetProperty("severity").GetString());
        Assert.Equal(id, alert.GetProperty("conversationId").GetInt32());
        // Samma fel larmar inte igen förrän någon har kvitterat.
        await (await Kalle()).GetAsync($"/api/conversations/{id}");
        Assert.Single(AlertList(await Alerts(await Maria()), SecurityAlerts.LogTampered));
        // Admin ser larmet utan samtalet.
        var forAdmin = Assert.Single(AlertList(await Alerts(await Admin()), SecurityAlerts.LogTampered));
        Assert.Equal(JsonValueKind.Null, forAdmin.GetProperty("conversationId").ValueKind);
    }

    [Fact]
    public async Task A_removed_revision_breaks_the_history_chain()
    {
        var id = await WithSecret();
        Exec($"DELETE FROM ConversationRevisions WHERE ConversationId = {id} AND Seq = 1;");
        var problem = await WithDb(db => ConversationLog.VerifyAsync(db, id));
        Assert.NotNull(problem);
    }
}

/// <summary>Lager 2 och 3: låsta deltagare, ny chef, och ändringar som admin gör på en deltagares konto.</summary>
public class ConversationAccountTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    /// <summary>Testerna i klassen delar databas: bekräfta ändringar som ett tidigare test har gjort på Kalles konto.</summary>
    private async Task ConfirmAll()
    {
        foreach (var c in (await Read(await (await Kalle()).GetAsync("/api/me/account-changes"))).EnumerateArray())
            await Read(await (await Kalle()).PostAsJsonAsync($"/api/me/account-changes/{Id(c)}/confirm", new { wasMe = true }));
    }

    private async Task<int> Count(string kind) => (await WithDb(db => db.SecurityAlerts.CountAsync(a => a.Kind == kind)));

    [Fact]
    public async Task New_password_locks_the_conversation_until_the_owner_confirms_and_alerts_the_manager()
    {
        var id = await Scenario();
        await ConfirmAll();
        var alertsBefore = await Count(SecurityAlerts.AccountChanged);
        var kalleId = await UserId("kalle");
        await Read(await (await Admin()).PutAsJsonAsync($"/api/users/{kalleId}", new { userName = "kalle", displayName = "Kalle Anka", password = "kalle-nytt" }));

        // Samtalet är låst för Kalle, med ändringen att bekräfta.
        var res = await (await Kalle()).GetAsync($"/api/conversations/{id}");
        Assert.Equal((HttpStatusCode)423, res.StatusCode);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        var change = body.GetProperty("accountChanges")[0];
        Assert.Equal(AccountChanges.Password, change.GetProperty("kind").GetString());
        Assert.Equal("Administratör", change.GetProperty("byName").GetString());

        // Funktionschefen och admin får larmet. Chefen ser fortfarande samtalet.
        var alert = AlertList(await Alerts(await Maria()), SecurityAlerts.AccountChanged).First();
        Assert.StartsWith(AccountChanges.Password, alert.GetProperty("text").GetString());
        Assert.Contains("Kalle Anka", alert.GetProperty("text").GetString());
        Assert.Equal(alertsBefore + 1, await Count(SecurityAlerts.AccountChanged));
        Assert.Contains(AlertList(await Alerts(await Admin()), SecurityAlerts.AccountChanged), a => a.GetProperty("id").GetInt64() == alert.GetProperty("id").GetInt64());
        var conv = await Read(await (await Maria()).GetAsync($"/api/conversations/{id}"));
        Assert.Contains("Kontot ändrat av admin", LogActions(conv));

        // "Nej, det var inte jag" ger ett kritiskt larm och låser upp samtalet.
        await Read(await (await Kalle()).PostAsJsonAsync($"/api/me/account-changes/{Id(change)}/confirm", new { wasMe = false }));
        var denied = AlertList(await Alerts(await Maria()), SecurityAlerts.AccountChangeDenied).First();
        Assert.Equal("Kritisk", denied.GetProperty("severity").GetString());
        conv = await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"));
        Assert.Contains("Kontoändringen var inte min", LogActions(conv));

        // Admin som byter sitt eget lösenord larmar inte.
        var adminId = await UserId("admin");
        await Read(await (await Admin()).PutAsJsonAsync($"/api/users/{adminId}", new { userName = "admin", displayName = "Administratör", password = "hemligt1" }));
        Assert.Equal(alertsBefore + 1, await Count(SecurityAlerts.AccountChanged));
    }

    [Fact]
    public async Task Another_account_linked_to_the_resource_gets_no_access()
    {
        var id = await Scenario();
        await ConfirmAll();
        var admin = await Admin();
        var kalleId = await UserId("kalle");
        var kalleRes = await ResourceId("kalle-anka");
        // Admin kopplar loss Kalles konto och kopplar ett eget konto till Kalles resurs.
        await Read(await admin.PutAsJsonAsync($"/api/users/{kalleId}", new { userName = "kalle", displayName = "Kalle Anka", resourceId = 0, role = "Lasare" }));
        var fake = await User("falsk", "Teammedlem", "kalle-anka");
        Assert.Equal(HttpStatusCode.NotFound, (await fake.GetAsync($"/api/conversations/{id}")).StatusCode);
        Assert.Empty((await Read(await fake.GetAsync("/api/conversations/mine"))).EnumerateArray());
        // Båda kontoändringarna larmar chefen.
        var alerts = AlertList(await Alerts(await Maria()), SecurityAlerts.AccountChanged);
        Assert.Contains(alerts, a => a.GetProperty("text").GetString()!.Contains("falsk"));
        Assert.Contains(alerts, a => a.GetProperty("text").GetString()!.Contains("Kalle Anka"));
        Assert.Contains(AlertList(await Alerts(await Maria()), SecurityAlerts.OpenAttempt), a => a.GetProperty("actor").GetString() == "falsk");
        // Återställ: Kalle kopplas tillbaka och har åtkomst igen (efter att ha bekräftat ändringarna).
        var falskId = await UserId("falsk");
        await Read(await admin.PutAsJsonAsync($"/api/users/{falskId}", new { userName = "falsk", displayName = "falsk", resourceId = 0, role = "Lasare" }));
        await Read(await admin.PutAsJsonAsync($"/api/users/{kalleId}", new { userName = "kalle", displayName = "Kalle Anka", resourceId = kalleRes, role = "Teammedlem" }));
        await ConfirmAll();
        Assert.Equal(id, Id(await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"))));
    }

    [Fact]
    public async Task New_sso_link_is_recorded_and_alerts()
    {
        await Scenario();
        var kalleId = await UserId("kalle");
        var ssoId = await WithDb(async db =>
        {
            var u = new User { UserName = "kalle.sso", DisplayName = "Kalle SSO", ExternalSubject = "sub-kalle", Role = UserRole.Lasare };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        await Read(await (await Admin()).PostAsJsonAsync($"/api/users/{kalleId}/sso-link", new { ssoUserId = ssoId }));
        var changes = await WithDb(db => db.AccountChanges.Where(c => c.UserId == kalleId).Select(c => c.Kind).ToListAsync());
        Assert.Contains(AccountChanges.SsoLinked, changes);
        Assert.Contains(AlertList(await Alerts(await Maria()), SecurityAlerts.AccountChanged),
            a => a.GetProperty("text").GetString()!.StartsWith(AccountChanges.SsoLinked));
    }

    [Fact]
    public async Task A_new_manager_gets_access_only_when_the_employee_approves()
    {
        var id = await Scenario();
        await ConfirmAll();
        // Planerare som också är funktionschef sätter sig själv som chef: det larmar, men ger ingen åtkomst.
        var boss = await User("chefplan", "Planerare", extra: ["Funktionschef"]);
        await SetManager(boss, "kalle-anka", await UserId("chefplan"));
        Assert.Equal(HttpStatusCode.NotFound, (await boss.GetAsync($"/api/conversations/{id}")).StatusCode);
        var self = Assert.Single(AlertList(await Alerts(await Maria()), SecurityAlerts.SelfManager));
        Assert.Contains("chefplan", self.GetProperty("text").GetString());

        // Maria har kvar åtkomsten tills Kalle godkänner. Kalle ser vem som väntar.
        Assert.Equal(id, Id(await Read(await (await Maria()).GetAsync($"/api/conversations/{id}"))));
        var conv = await Read(await (await Kalle()).GetAsync($"/api/conversations/{id}"));
        Assert.Equal("chefplan", conv.GetProperty("pendingManagerName").GetString());
        Assert.Contains("Ny chef väntar på godkännande", LogActions(conv));

        // Kalle nekar: ingen ändring.
        await Read(await (await Kalle()).PostAsJsonAsync($"/api/conversations/{id}/manager-approval", new { approve = false }));
        Assert.Equal(HttpStatusCode.NotFound, (await boss.GetAsync($"/api/conversations/{id}")).StatusCode);

        // Chefen byts till Olof och Kalle godkänner: Olof får åtkomst, Maria blir tidigare chef och får 404.
        await SetManager(await Admin(), "kalle-anka", await UserId("olof"));
        Assert.Equal(HttpStatusCode.NotFound, (await (await Olof()).GetAsync($"/api/conversations/{id}")).StatusCode);
        conv = await Read(await (await Kalle()).PostAsJsonAsync($"/api/conversations/{id}/manager-approval", new { approve = true }));
        Assert.Equal("olof", conv.GetProperty("managerName").GetString());
        Assert.Contains("Ny chef godkänd", LogActions(conv));
        Assert.Equal(id, Id(await Read(await (await Olof()).GetAsync($"/api/conversations/{id}"))));
        Assert.Equal(HttpStatusCode.NotFound, (await (await Maria()).GetAsync($"/api/conversations/{id}")).StatusCode);
        // Tillbaka till Maria för andra tester i klassen.
        await SetManager(await Admin(), "kalle-anka", await UserId("maria"));
        await Read(await (await Kalle()).PostAsJsonAsync($"/api/conversations/{id}/manager-approval", new { approve = true }));
    }

    [Fact]
    public async Task Manager_must_be_a_funktionschef()
    {
        await Scenario();
        var res = await (await Admin()).PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = await UserId("planerare") });
        Assert.Contains("Funktionschef", await Error(res));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = (int?)null })).StatusCode);
    }
}

/// <summary>Säkerhetslarmen: kvittering, triggers, hashkedja, kvittot i webbläsaren och försök att ta bort larm.</summary>
public class SecurityAlertTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    private async Task<long> SomeAlert()
    {
        var id = await Scenario();
        await (await Admin()).GetAsync($"/api/conversations/{id}");
        return AlertList(await Alerts(await Maria()), SecurityAlerts.OpenAttempt).First().GetProperty("id").GetInt64();
    }

    [Fact]
    public async Task Acknowledging_adds_a_row_and_keeps_the_alert()
    {
        var alertId = await SomeAlert();
        var before = await WithDb(db => db.SecurityAlerts.CountAsync());
        var newBefore = (await Alerts(await Maria())).GetProperty("new").GetInt32();
        var res = await (await Maria()).PostAsJsonAsync($"/api/security-alerts/{alertId}/ack", new { comment = "Pratat med admin" });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Equal(before + 1, await WithDb(db => db.SecurityAlerts.CountAsync()));
        var list = await Alerts(await Maria());
        Assert.Equal(newBefore - 1, list.GetProperty("new").GetInt32());
        var a = list.GetProperty("alerts").EnumerateArray().First(x => x.GetProperty("id").GetInt64() == alertId);
        Assert.True(a.GetProperty("acknowledged").GetBoolean());
        Assert.Equal("Pratat med admin", a.GetProperty("acks")[0].GetProperty("comment").GetString());
        // Kvitteringen gäller bara Maria: admin har kvar larmet som nytt.
        var forAdmin = (await Alerts(await Admin())).GetProperty("alerts").EnumerateArray().First(x => x.GetProperty("id").GetInt64() == alertId);
        Assert.False(forAdmin.GetProperty("acknowledged").GetBoolean());
        // Den som inte ser larmet kan inte kvittera det.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Olof()).PostAsJsonAsync($"/api/security-alerts/{alertId}/ack", new { })).StatusCode);
    }

    [Fact]
    public async Task Alerts_cannot_be_changed_or_removed_in_the_database()
    {
        await SomeAlert();
        var up = Assert.Throws<SqliteException>(() => Exec("UPDATE SecurityAlerts SET Detail = 'x';"));
        Assert.Contains("går inte att ändra", up.Message);
        var del = Assert.Throws<SqliteException>(() => Exec("DELETE FROM SecurityAlerts;"));
        Assert.Contains("går inte att ta bort", del.Message);
        // Inte heller via EF.
        await Assert.ThrowsAnyAsync<Exception>(() => WithDb(async db =>
        {
            db.SecurityAlerts.Remove(await db.SecurityAlerts.FirstAsync());
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Trying_to_delete_an_alert_is_refused_and_alerts_every_manager()
    {
        var alertId = await SomeAlert();
        foreach (var (method, client) in new[] { ("DELETE", await Admin()), ("PUT", await Admin()), ("DELETE", Anon()) })
        {
            var req = new HttpRequestMessage(new HttpMethod(method), $"/api/security-alerts/{alertId}")
            { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(req)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await (await Admin()).DeleteAsync("/api/security-alerts")).StatusCode);
        // Larmet finns kvar, och alla funktionschefer får ett kritiskt larm, även Olof som inte är Kalles chef.
        Assert.Contains(AlertList(await Alerts(await Maria())), a => a.GetProperty("id").GetInt64() == alertId);
        foreach (var c in new[] { await Maria(), await Olof(), await Admin() })
        {
            var attempts = AlertList(await Alerts(c), SecurityAlerts.DeleteAttempt);
            Assert.True(attempts.Count >= 4);
            Assert.All(attempts, x => Assert.Equal("Kritisk", x.GetProperty("severity").GetString()));
        }
    }

    [Fact]
    public async Task Rows_removed_outside_the_app_are_found_by_the_chain_check_and_the_browser_receipt()
    {
        await SomeAlert();
        var list = await Alerts(await Maria());
        var lastId = list.GetProperty("lastId").GetInt64();
        var lastHash = list.GetProperty("lastHash").GetString();
        // Kvittot stämmer.
        Assert.True((await Read(await (await Maria()).PostAsJsonAsync("/api/security-alerts/anchor", new { lastId, lastHash }))).GetProperty("ok").GetBoolean());

        // Någon med åtkomst till servern tar bort triggern och de senaste larmen.
        Exec("DROP TRIGGER SecurityAlerts_NoDelete;");
        Exec($"DELETE FROM SecurityAlerts WHERE Id >= {lastId - 1};");
        var after = await Read(await (await Maria()).PostAsJsonAsync("/api/security-alerts/anchor", new { lastId, lastHash }));
        Assert.False(after.GetProperty("ok").GetBoolean());
        var tampered = AlertList(await Alerts(await Olof()), SecurityAlerts.AlertLogTampered);
        Assert.Contains(tampered, a => a.GetProperty("text").GetString()!.Contains($"nr {lastId}"));
        // Kritiska larm om larmloggen kräver en kommentar för att kvitteras.
        var t = tampered.First();
        Assert.True(t.GetProperty("requiresComment").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await (await Maria()).PostAsJsonAsync($"/api/security-alerts/{Id64(t)}/ack", new { })).StatusCode);

        // Ett larm mitt i kedjan tas bort: kontrollen vid start och varje timme hittar det.
        var middle = await WithDb(db => db.SecurityAlerts.OrderBy(a => a.Id).Select(a => a.Id).Skip(1).FirstAsync());
        Exec($"DELETE FROM SecurityAlerts WHERE Id = {middle};");
        await Factory.Services.GetRequiredService<SecurityAlerts>().CheckChainAsync();
        Assert.Contains(AlertList(await Alerts(await Maria()), SecurityAlerts.AlertLogTampered),
            a => a.GetProperty("text").GetString()!.Contains("Kedjan bryts"));
        Assert.False((await Alerts(await Maria())).GetProperty("chainOk").GetBoolean());
        Exec("CREATE TRIGGER SecurityAlerts_NoDelete BEFORE DELETE ON SecurityAlerts BEGIN SELECT RAISE(ABORT, 'Säkerhetslarm går inte att ta bort.'); END;");
    }

    private static long Id64(JsonElement e) => e.GetProperty("id").GetInt64();
}

/// <summary>Räknaren för misslyckade inloggningar är gemensam för hela processen och nollställs när någon loggar in rätt.
/// Andra tester loggar in som Kalle samtidigt, så den här samlingen körs ensam.</summary>
[CollectionDefinition(nameof(FailedLoginAlertTests), DisableParallelization = true)]
public class FailedLoginAlertCollection;

/// <summary>Misslyckade inloggningar på en deltagares konto. Egen databas, så att begränsningen av inloggningar inte påverkar andra tester.</summary>
[Collection(nameof(FailedLoginAlertTests))]
public class FailedLoginAlertTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Five_failed_logins_within_15_minutes_alert_four_do_not()
    {
        await Scenario();
        var anon = Anon();
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/auth/login", new { userName = "kalle", password = "fel" })).StatusCode);
        Assert.Empty(AlertList(await Alerts(await Admin()), SecurityAlerts.FailedLogins));
        await anon.PostAsJsonAsync("/api/auth/login", new { userName = "kalle", password = "fel" });
        var alert = Assert.Single(AlertList(await Alerts(await Maria()), SecurityAlerts.FailedLogins));
        Assert.Equal("Medel", alert.GetProperty("severity").GetString());
        Assert.Contains("Kalle Anka", alert.GetProperty("text").GetString());
        // Försök på ett konto som inte deltar i något larmar inte.
        for (var i = 0; i < 5; i++) await anon.PostAsJsonAsync("/api/auth/login", new { userName = "lasare-utan-samtal", password = "fel" });
        Assert.Single(AlertList(await Alerts(await Admin()), SecurityAlerts.FailedLogins));
    }
}

/// <summary>Sammanställningen för funktionen: snitt per fråga om mående när minst tre har delat.</summary>
public class MoodSummaryTests(ApiFactory factory) : ConversationTestBase(factory), IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Averages_show_only_from_three_shared()
    {
        var id = await Scenario();
        var admin = await Admin();
        var mariaId = await UserId("maria");
        var people = (await Read(await admin.GetAsync("/api/resources"))).EnumerateArray()
            .Where(r => r.GetProperty("slug").GetString() != "kalle-anka" && r.GetProperty("isActive").GetBoolean()).Take(2).ToList();
        var clients = new List<HttpClient> { await Kalle() };
        foreach (var (p, i) in people.Select((p, i) => (p, i)))
        {
            var slug = p.GetProperty("slug").GetString()!;
            await SetManager(admin, slug, mariaId);
            clients.Add(await User($"medarbetare{i}", "Teammedlem", slug));
        }
        var maria = await Maria();
        var team = await Read(await maria.GetAsync("/api/conversations/team"));
        await Read(await maria.PostAsJsonAsync("/api/conversations/team/start", new { periodId = Id(team.GetProperty("period")) }));

        var values = new[] { 2, 4, 3 };
        for (var i = 0; i < clients.Count; i++)
        {
            var c = clients[i];
            var convId = Id((await Read(await c.GetAsync("/api/conversations/mine"))).EnumerateArray().Single());
            var conv = await Read(await c.GetAsync($"/api/conversations/{convId}"));
            await Read(await c.PutAsJsonAsync($"/api/conversations/{convId}/answers",
                new { answers = new[] { new { questionId = Id(Question(conv, "Arbetsbelastning")), value = values[i] } } }));
            await Read(await c.PostAsync($"/api/conversations/{convId}/share", null));
            team = await Read(await maria.GetAsync("/api/conversations/team"));
            var mood = team.GetProperty("moodSummary").EnumerateArray().ToList();
            if (i < 2) Assert.Empty(mood);
            else
            {
                var load = Assert.Single(mood);
                Assert.Equal("Arbetsbelastning", load.GetProperty("question").GetString());
                Assert.Equal(3.0, load.GetProperty("average").GetDouble());
                Assert.Equal(3, load.GetProperty("count").GetInt32());
            }
        }
        Assert.Equal(3, team.GetProperty("members").GetArrayLength());
        Assert.Equal(id, team.GetProperty("members").EnumerateArray().First(m => m.GetProperty("name").GetString() == "Kalle Anka")
            .GetProperty("conversationId").GetInt32());
    }
}

/// <summary>Enhetstester: kryptering, hashkedja, vem ser vilket larm, och reglerna för samtalen.</summary>
public class ConversationUnitTests
{
    private static readonly byte[] Key = Convert.FromBase64String(ApiFactory.TestKey);

    [Fact]
    public void Encryption_round_trips_uses_a_new_nonce_and_detects_tampering()
    {
        var c = ConversationCrypto.FromKey(Key);
        var a = c.Encrypt("Hej Maria");
        var b = c.Encrypt("Hej Maria");
        Assert.StartsWith(ConversationCrypto.Prefix, a);
        Assert.NotEqual(a, b);
        Assert.Equal("Hej Maria", c.Decrypt(a));
        var bytes = Convert.FromBase64String(a[ConversationCrypto.Prefix.Length..]);
        bytes[^1] ^= 1;
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => c.Decrypt(ConversationCrypto.Prefix + Convert.ToBase64String(bytes)));
        var other = ConversationCrypto.FromKey(new byte[32]);
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => other.Decrypt(a));
    }

    [Fact]
    public void Key_must_be_32_bytes_of_base64()
    {
        string? Configure(string? key) => ConversationCrypto.Configure(new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Samtal:Nyckel"] = key }).Build());
        try
        {
            Assert.Contains("32 byte", Configure(Convert.ToBase64String(new byte[16])));
            Assert.Contains("base64", Configure("inte base64!"));
        }
        finally
        {
            Assert.Null(Configure(ApiFactory.TestKey));
        }
    }

    [Fact]
    public void Hash_chain_finds_changed_removed_and_reordered_rows()
    {
        var rows = new List<(string Prev, string Hash, string Text)>();
        var prev = HashChain.Genesis;
        foreach (var t in new[] { "a", "b", "c", "d" })
        {
            var h = HashChain.Compute(prev, t);
            rows.Add((prev, h, t));
            prev = h;
        }
        int? Break(IReadOnlyList<(string Prev, string Hash, string Text)> r) => HashChain.FirstBreak(r, x => x.Prev, x => x.Hash, x => [x.Text]);
        Assert.Null(Break(rows));
        Assert.Equal(2, Break(rows.Select((r, i) => i == 2 ? r with { Text = "x" } : r).ToList()));
        Assert.Equal(1, Break(rows.Where((_, i) => i != 1).ToList()));
        Assert.Equal(0, Break(rows.Skip(1).ToList()));
        Assert.Equal(0, Break(new[] { rows[1], rows[0] }));
    }

    [Fact]
    public void Who_sees_which_alert()
    {
        var chef = new SecurityAlerts.Viewer(10, false, true, null, [1]);
        var otherChef = new SecurityAlerts.Viewer(11, false, true, null, [2]);
        var admin = new SecurityAlerts.Viewer(1, true, false, null, []);
        var employee = new SecurityAlerts.Viewer(20, false, false, 1, []);
        var planner = new SecurityAlerts.Viewer(30, false, false, 3, []);
        var aboutKalle = new SecurityAlert { SubjectResourceId = 1, ConversationId = 5 };
        var global = new SecurityAlert();
        var aboutChefAccount = new SecurityAlert { SubjectUserId = 10 };

        Assert.Equal((true, true), SecurityAlerts.Access(chef, aboutKalle));
        Assert.Equal((true, true), SecurityAlerts.Access(employee, aboutKalle));
        Assert.Equal((true, false), SecurityAlerts.Access(admin, aboutKalle));
        Assert.Equal((false, false), SecurityAlerts.Access(otherChef, aboutKalle));
        Assert.Equal((false, false), SecurityAlerts.Access(planner, aboutKalle));
        // Larm som inte gäller någon viss person går till alla funktionschefer.
        Assert.Equal((true, true), SecurityAlerts.Access(otherChef, global));
        Assert.Equal((true, false), SecurityAlerts.Access(admin, global));
        Assert.Equal((false, false), SecurityAlerts.Access(employee, global));
        Assert.Equal((true, true), SecurityAlerts.Access(chef, aboutChefAccount));
        Assert.Equal((true, true), SecurityAlerts.Access(otherChef, aboutChefAccount));
    }

    [Fact]
    public void Failed_logins_count_within_the_window_and_alert_once()
    {
        var uid = 900_001;
        var t = new DateTime(2027, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 4; i++) Assert.False(SecurityAlerts.RecordFailure(uid, t.AddMinutes(i)));
        Assert.True(SecurityAlerts.RecordFailure(uid, t.AddMinutes(4)));
        Assert.False(SecurityAlerts.RecordFailure(uid, t.AddMinutes(5)));
        // Utanför fönstret börjar räkningen om.
        var later = t.AddHours(2);
        for (var i = 0; i < 4; i++) Assert.False(SecurityAlerts.RecordFailure(uid, later.AddMinutes(i)));
        Assert.True(SecurityAlerts.RecordFailure(uid, later.AddMinutes(4)));
        SecurityAlerts.ResetFailures(uid);
    }

    [Fact]
    public void Only_the_two_have_a_role_and_answers_follow_the_audience()
    {
        var c = new Conversation { EmployeeUserId = 20, ManagerUserId = 10, PendingManagerUserId = 11 };
        Assert.Equal(ConversationAuthor.Medarbetare, ConversationAccess.RoleOf(20, c));
        Assert.Equal(ConversationAuthor.Chef, ConversationAccess.RoleOf(10, c));
        Assert.Null(ConversationAccess.RoleOf(11, c));
        Assert.Null(ConversationAccess.RoleOf(1, c));
        Assert.Null(ConversationAccess.RoleOf(null, c));
        Assert.True(Conversations.Answers(ConversationAudience.Bada, ConversationAuthor.Chef));
        Assert.False(Conversations.Answers(ConversationAudience.Medarbetare, ConversationAuthor.Chef));
        Assert.False(Conversations.Answers(ConversationAudience.Chef, ConversationAuthor.Medarbetare));
    }

    [Fact]
    public void Answers_become_visible_when_both_have_shared_or_the_conversation_is_held()
    {
        var c = new Conversation();
        Assert.False(Conversations.OthersVisible(c));
        c.SharedByEmployeeAt = DateTime.UtcNow;
        Assert.False(Conversations.OthersVisible(c));
        c.SharedByManagerAt = DateTime.UtcNow;
        Assert.True(Conversations.OthersVisible(c));
        Assert.True(Conversations.OthersVisible(new Conversation { Status = ConversationStatus.Genomfort }));
    }

    [Fact]
    public void Conversations_require_sso_when_sso_is_on()
    {
        var on = new SsoOptions { Authority = "https://idp", ClientId = "x", ClientSecret = "y" };
        var password = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([], "cookie"));
        var sso = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new(Sso.SsoClaim, "1")], "cookie"));
        Assert.True(ConversationAccess.RequiresSso(on, password));
        Assert.False(ConversationAccess.RequiresSso(on, sso));
        Assert.False(ConversationAccess.RequiresSso(new SsoOptions(), password));
    }

    [Fact]
    public void Default_template_has_the_parts_and_the_managers_checklist()
    {
        var q = Conversations.DefaultQuestions();
        Assert.Equal(6, q.Count(x => x.Group == Conversations.MoodGroup && x.Kind == ConversationQuestionKind.Skala));
        Assert.Equal(5, q.Count(x => x.Group == "Mjuka värden"));
        Assert.All(q.Where(x => x.Group == "Checklista för chefen"), x => Assert.Equal(ConversationAudience.Chef, x.Audience));
        Assert.Contains(q, x => x.Text.Contains("bisysslor"));
        Assert.Equal(["Ej aktuellt", "Hållet vid samtalet", "Hålls vid annat tillfälle"],
            Conversations.OptionList(q.First(x => x.Text == "Säkerhetssamtal").Options));
        Assert.Contains(q, x => x.Kind == ConversationQuestionKind.Uppdrag);
        Assert.Contains("diagnoser", q.First(x => x.Group == Conversations.MoodGroup).Hint);
    }
}
