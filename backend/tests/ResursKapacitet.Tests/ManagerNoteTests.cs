using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>
/// Info från funktionschefen (v1.38): Maria är funktionschef och chef för Kalle Anka och Erik Lindqvist (Team 1).
/// Olof är en annan funktionschef utan medarbetare.
/// </summary>
public class ManagerNoteTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly HashSet<ApiFactory> Ready = [];
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Olof() => User("olof", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Erik() => User("erik", "Teammedlem", "erik-lindqvist");

    private static string Today => DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
    private static string Day(int offset) => DateOnly.FromDateTime(DateTime.Now).AddDays(offset).ToString("yyyy-MM-dd");

    private async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    private async Task<int> TeamId(string name) =>
        (await Read(await (await Admin()).GetAsync("/api/teams"))).EnumerateArray()
        .First(t => t.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();

    private async Task Setup()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready.Contains(Factory)) return;
            await Maria();
            await Olof();
            await Erik();
            var admin = await Admin();
            var maria = await UserId("maria");
            await Read(await admin.PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = maria }));
            await Read(await admin.PutAsJsonAsync("/api/people/erik-lindqvist/manager", new { managerUserId = maria }));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<int> Create(HttpClient c, string title, string level = "Info", string? start = null, string? end = null,
        bool requireAck = false, int[]? teamIds = null, string body = "<p>Text</p>") =>
        Id(await Read(await c.PostAsJsonAsync("/api/info", new
        {
            title, bodyHtml = body, level, startDate = start ?? Today, endDate = end ?? Day(7), teamIds = teamIds ?? [], requireAck,
        })));

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static async Task<JsonElement> Mine(HttpClient c) => await Read(await c.GetAsync("/api/info/mine"));

    private static List<string> Titles(JsonElement mine, string list) =>
        mine.GetProperty(list).EnumerateArray().Select(n => n.GetProperty("title").GetString()!).ToList();

    [Fact]
    public async Task Medarbetaren_ser_aktuell_och_tidigare_info_men_inte_schemalagd()
    {
        await Setup();
        var maria = await Maria();
        await Create(maria, "Aktuell A");
        await Create(maria, "Gammal A", start: Day(-20), end: Day(-10));
        await Create(maria, "Kommande A", start: Day(5), end: Day(9));

        var mine = await Mine(await Kalle());
        Assert.Equal("maria", mine.GetProperty("managerName").GetString());
        Assert.Contains("Aktuell A", Titles(mine, "current"));
        Assert.Contains("Gammal A", Titles(mine, "past"));
        Assert.DoesNotContain("Kommande A", Titles(mine, "current").Concat(Titles(mine, "past")));

        // Chefen ser den schemalagda.
        var authored = await Read(await maria.GetAsync("/api/info/authored"));
        var scheduled = authored.GetProperty("notes").EnumerateArray().First(n => n.GetProperty("title").GetString() == "Kommande A");
        Assert.Equal("Schemalagd", scheduled.GetProperty("state").GetString());
        Assert.Equal(2, authored.GetProperty("employeeCount").GetInt32());
    }

    [Fact]
    public async Task Kritiskt_star_forst()
    {
        await Setup();
        var maria = await Maria();
        await Create(maria, "Ordning info", "Info");
        await Create(maria, "Ordning kritiskt", "Kritiskt");
        await Create(maria, "Ordning viktigt", "Viktigt");
        var order = Titles(await Mine(await Kalle()), "current").Where(t => t.StartsWith("Ordning")).ToList();
        Assert.Equal(["Ordning kritiskt", "Ordning viktigt", "Ordning info"], order);
    }

    [Fact]
    public async Task Bara_chefens_medarbetare_ser_infon()
    {
        await Setup();
        await Create(await Olof(), "Från Olof");
        Assert.DoesNotContain("Från Olof", Titles(await Mine(await Kalle()), "current"));
        // Ett konto utan koppling till en person ser ingen info.
        var planner = await Mine(await Coordinator());
        Assert.Empty(planner.GetProperty("current").EnumerateArray());
    }

    [Fact]
    public async Task Bara_funktionschefen_far_skriva()
    {
        await Setup();
        var res = await (await Kalle()).PostAsJsonAsync("/api/info", new
        {
            title = "X", bodyHtml = "<p>x</p>", level = "Info", startDate = Today, endDate = Today, teamIds = Array.Empty<int>(), requireAck = false,
        });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Admin()).GetAsync("/api/info/authored")).StatusCode);
    }

    [Fact]
    public async Task Annan_chef_kan_inte_andra_eller_ta_bort()
    {
        await Setup();
        var id = await Create(await Maria(), "Marias egen");
        var olof = await Olof();
        Assert.Equal(HttpStatusCode.NotFound, (await olof.DeleteAsync($"/api/info/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await olof.PutAsJsonAsync($"/api/info/{id}", new
        {
            title = "Kapad", bodyHtml = "", level = "Info", startDate = Today, endDate = Today, teamIds = Array.Empty<int>(), requireAck = false,
        })).StatusCode);
    }

    [Fact]
    public async Task Bekraftelse_bara_nar_chefen_bett_om_det_och_chefen_ser_vem()
    {
        await Setup();
        var maria = await Maria();
        var withAck = await Create(maria, "Läs detta", "Kritiskt", requireAck: true);
        var noAck = await Create(maria, "Bara info");
        var kalle = await Kalle();

        Assert.Equal(HttpStatusCode.BadRequest, (await kalle.PostAsync($"/api/info/{noAck}/ack", null)).StatusCode);
        await Read(await kalle.PostAsync($"/api/info/{withAck}/ack", null));
        await Read(await kalle.PostAsync($"/api/info/{withAck}/ack", null)); // två gånger gör inget

        var note = (await Mine(kalle)).GetProperty("current").EnumerateArray().First(n => n.GetProperty("id").GetInt32() == withAck);
        Assert.Equal(JsonValueKind.String, note.GetProperty("ackAt").ValueKind);

        var authored = (await Read(await maria.GetAsync("/api/info/authored"))).GetProperty("notes").EnumerateArray()
            .First(n => n.GetProperty("id").GetInt32() == withAck);
        Assert.Equal(1, authored.GetProperty("ackCount").GetInt32());
        Assert.Equal(2, authored.GetProperty("recipientCount").GetInt32());
        var erik = authored.GetProperty("recipients").EnumerateArray().First(r => r.GetProperty("name").GetString() == "Erik Lindqvist");
        Assert.Equal(JsonValueKind.Null, erik.GetProperty("ackAt").ValueKind);

        // Den som inte får infon kan inte bekräfta, och bekräftelser loggas inte i ändringsloggen.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Coordinator()).PostAsync($"/api/info/{withAck}/ack", null)).StatusCode);
    }

    [Fact]
    public async Task Team_avgransar_mottagarna()
    {
        await Setup();
        var maria = await Maria();
        var team1 = await TeamId("Team 1");
        await Create(maria, "Till Team 1", teamIds: [team1]);
        Assert.Contains("Till Team 1", Titles(await Mine(await Erik()), "current"));

        // Ett team där Maria inte har medarbetare går inte att välja.
        var other = (await Read(await (await Admin()).GetAsync("/api/teams"))).EnumerateArray()
            .Select(t => t.GetProperty("id").GetInt32()).First(id => id != team1);
        var res = await maria.PostAsJsonAsync("/api/info", new
        {
            title = "Fel team", bodyHtml = "<p>x</p>", level = "Info", startDate = Today, endDate = Today, teamIds = new[] { other }, requireAck = false,
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Texten_saneras_och_bara_egna_bilder_behalls()
    {
        await Setup();
        var maria = await Maria();
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        var content = new ByteArrayContent(png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var image = await Read(await maria.PostAsync("/api/info/images", content));
        var url = image.GetProperty("url").GetString()!;

        var id = await Create(maria, "Med bild", body:
            $"<p onclick=\"x()\">Hej<script>alert(1)</script></p><img src=\"{url}\" alt=\"Julfika\"><img src=\"https://evil.example/x.png\">");
        var note = (await Mine(await Kalle())).GetProperty("current").EnumerateArray().First(n => n.GetProperty("id").GetInt32() == id);
        Assert.Equal($"<p>Hej</p><img src=\"{url}\" alt=\"Julfika\">", note.GetProperty("bodyHtml").GetString());

        // Kalle ser bilden eftersom han får infon, Olof (annan chef) ser den inte.
        Assert.Equal(HttpStatusCode.OK, (await (await Kalle()).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await Olof()).GetAsync(url)).StatusCode);

        // Olof kan inte använda Marias bild.
        var res = await (await Olof()).PostAsJsonAsync("/api/info", new
        {
            title = "Lånad bild", bodyHtml = $"<img src=\"{url}\">", level = "Info", startDate = Today, endDate = Today,
            teamIds = Array.Empty<int>(), requireAck = false,
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Skriva_andra_och_ta_bort_loggas()
    {
        await Setup();
        var maria = await Maria();
        var id = await Create(maria, "Loggad info");
        await maria.DeleteAsync($"/api/info/{id}");
        var log = await maria.GetStringAsync("/api/changes?take=20");
        Assert.Contains("skrev info till sina medarbetare: Loggad info", log);
        Assert.Contains("tog bort info till sina medarbetare: Loggad info", log);
        // Raderna syns bara för chefen som skrev infon, inte för admin eller andra (v1.39.4).
        Assert.DoesNotContain("Loggad info", await (await Admin()).GetStringAsync("/api/changes?take=20"));
    }

    [Fact]
    public async Task Konton_med_samma_namn_skiljs_at_och_mottagarna_listas()
    {
        // v1.39.1: ett adminkonto och ett chefskonto med samma namn gick inte att skilja åt i Chef-listan.
        await Setup();
        await Read(await (await Admin()).PostAsJsonAsync("/api/users", new
        {
            userName = "maria.admin", displayName = "maria", role = "Admin", password = "hemligt", mustChangePassword = false,
            extraRoles = new[] { "Funktionschef" },
        }));
        var manager = await Read(await (await Admin()).GetAsync("/api/people/kalle-anka/manager"));
        var names = manager.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ToList();
        Assert.Contains("maria (maria)", names);
        Assert.Contains("maria (maria.admin)", names);
        Assert.Equal("maria (maria)", manager.GetProperty("managerName").GetString());

        var authored = await Read(await (await Maria()).GetAsync("/api/info/authored"));
        var employees = authored.GetProperty("employees").EnumerateArray().Select(e => e.GetProperty("name").GetString()).ToList();
        Assert.Equal(["Erik Lindqvist", "Kalle Anka"], employees);
    }

    [Fact]
    public void Bilder_utan_uppladdad_adress_tas_bort()
    {
        Assert.Equal("<p>a</p>", RichText.Sanitize("<p>a</p><img src=\"/api/info/images/x\">", allowImages: true));
        Assert.Equal("<p>a</p>", RichText.Sanitize("<p>a</p><img src=\"/api/info/images/3\">"));
        Assert.Equal("<img src=\"/api/info/images/3\" alt=\"\">", RichText.Sanitize("<img src=\"https://puls.local/api/info/images/3\">", allowImages: true));
    }
}
