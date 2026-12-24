using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

public class SlugAndRichTextTests
{
    [Theory]
    [InlineData("Kalle Anka", "kalle-anka")]
    [InlineData("  Åsa Östlund-Ärlig ", "asa-ostlund-arlig")]
    [InlineData("Team 1", "team-1")]
    [InlineData("René Müller", "rene-muller")]
    [InlineData("!!!", "")]
    public void Slugify_ger_läsbara_adresser(string name, string expected) => Assert.Equal(expected, Slugs.Slugify(name));

    [Fact]
    public void Unique_lägger_till_nummer()
    {
        var taken = new HashSet<string> { "kalle-anka", "kalle-anka-2" };
        Assert.Equal("kalle-anka-3", Slugs.Unique("kalle-anka", taken, "person"));
        Assert.Equal("person", Slugs.Unique("", taken, "person"));
        Assert.True(Slugs.IsValid("team-1"));
        Assert.False(Slugs.IsValid("Team 1"));
        Assert.False(Slugs.IsValid("-team"));
    }

    [Theory]
    [InlineData("<p>Hej <b>du</b></p>", "<p>Hej <b>du</b></p>")]
    [InlineData("<p onclick=\"alert(1)\">Hej</p>", "<p>Hej</p>")]
    [InlineData("<script>alert(1)</script><p>Text</p>", "<p>Text</p>")]
    [InlineData("<a href=\"javascript:alert(1)\">länk</a>", "länk")]
    [InlineData("<a href=\"https://wiki.exempel.se/a?b=1&amp;c=2\" style=\"x\">wiki</a>",
        "<a href=\"https://wiki.exempel.se/a?b=1&amp;c=2\" target=\"_blank\" rel=\"noopener noreferrer\">wiki</a>")]
    [InlineData("<h1>Rubrik</h1><div>rad</div><strong>f</strong><em>k</em>", "<h3>Rubrik</h3><p>rad</p><b>f</b><i>k</i>")]
    [InlineData("<ul><li>a<li>b</ul>", "<ul><li>a<li>b</li></li></ul>")]
    [InlineData("<b>öppen", "<b>öppen</b>")]
    [InlineData("1 < 2 & 3 > 2", "1 &lt; 2 &amp; 3 &gt; 2")]
    [InlineData("<img src=x onerror=alert(1)>bild", "bild")]
    [InlineData("<scr<script>ipt>alert(1)</script>", "ipt&gt;alert(1)")]
    [InlineData("<p><span style=\"color:red\">röd</span></p><!-- kommentar -->", "<p>röd</p>")]
    [InlineData("<svg><script>alert(1)</script></svg>ok", "ok")]
    [InlineData("<a href='mailto:kalle@exempel.se'>mejl</a>",
        "<a href=\"mailto:kalle@exempel.se\" target=\"_blank\" rel=\"noopener noreferrer\">mejl</a>")]
    public void Sanitize_behåller_bara_tillåten_formatering(string input, string expected) =>
        Assert.Equal(expected == "" ? null : expected, RichText.Sanitize(input) is { } s ? s.Replace("&#228;", "ä").Replace("&#246;", "ö") : null);

    [Fact]
    public void Sanitize_kodar_citattecken_i_länkar()
    {
        var html = RichText.Sanitize("<a href=\"https://x.se/?q=&quot;><script>\">x</a>");
        Assert.DoesNotContain("<script", html);
        Assert.Contains("&quot;", html);
    }

    [Fact]
    public void Tom_text_blir_null_och_ren_text_kan_tas_fram()
    {
        Assert.Null(RichText.Sanitize("<p> </p><br>"));
        Assert.Equal("Rubrik Text och fet", RichText.ToPlainText("<h3>Rubrik</h3><p>Text och <b>fet</b></p>"));
    }
}

public class PageTests(ApiFactory factory) : IClassFixture<ApiFactory>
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

    private static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var res = await c.GetAsync(url);
        Assert.True(res.IsSuccessStatusCode, $"{url}: {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<int> ResourceId(HttpClient c, string name) =>
        (await Get(c, "/api/resources")).EnumerateArray().First(r => r.GetProperty("name").GetString() == name)
        .GetProperty("id").GetInt32();

    private static object Profile(string? status = null, string? about = null, string[]? skills = null, string[]? hidden = null) =>
        new { status, aboutHtml = about, skills = skills ?? [], coverColor = (string?)null, coverPattern = "lines", hiddenSections = hidden ?? [] };

    [Fact]
    public async Task Alla_team_har_adress_och_beläggning_för_tre_månader()
    {
        var teams = await Get(Anon(), "/api/teams/pages");
        var t1 = teams.EnumerateArray().First(t => t.GetProperty("name").GetString() == "Team 1");
        Assert.Equal("plattform", t1.GetProperty("slug").GetString());
        Assert.Equal(3, t1.GetProperty("months").GetArrayLength());
        Assert.Equal(3, t1.GetProperty("capacity").GetArrayLength());
        Assert.Equal(3, t1.GetProperty("people").GetInt32());
        Assert.Equal("anna-svensson", t1.GetProperty("leadPerson").GetProperty("slug").GetString());
        // Utan profilbild finns ingen bildversion (annars försöker sidan hämta en bild som inte finns).
        Assert.Equal(JsonValueKind.Null, t1.GetProperty("leadPerson").GetProperty("photoVersion").ValueKind);

        // Resurser och team i planeringen har också adresser.
        var p = await Get(Anon(), $"/api/planning?year={DateTime.Now.Year}");
        Assert.All(p.GetProperty("resources").EnumerateArray(), r => Assert.False(string.IsNullOrEmpty(r.GetProperty("slug").GetString())));
    }

    [Fact]
    public async Task Teamsidan_visar_medlemmar_länkar_och_uppdrag()
    {
        var page = await Get(Anon(), "/api/teams/page/plattform");
        Assert.Equal("Team 1", page.GetProperty("name").GetString());
        Assert.False(page.GetProperty("canEdit").GetBoolean());
        Assert.Equal(3, page.GetProperty("links").GetArrayLength());
        var kalle = page.GetProperty("members").EnumerateArray().First(m => m.GetProperty("name").GetString() == "Kalle Anka");
        Assert.Equal("kalle-anka", kalle.GetProperty("slug").GetString());
        Assert.Equal(JsonValueKind.Null, kalle.GetProperty("photoVersion").ValueKind);
        Assert.Contains(page.GetProperty("assignments").EnumerateArray(), a => a.GetProperty("name").GetString() == "UppdragX");
        Assert.Equal(HttpStatusCode.NotFound, (await Anon().GetAsync("/api/teams/page/finns-inte")).StatusCode);
    }

    [Fact]
    public async Task Planerare_redigerar_teamsidan_och_gamla_adressen_fungerar()
    {
        var planner = await Login("planerare", "planerare");
        var page = await Get(planner, "/api/teams/page/webb");
        var id = page.GetProperty("id").GetInt32();
        Assert.True(page.GetProperty("canEdit").GetBoolean());

        var req = new
        {
            name = "Team 3", lead = "Lisa Berg", description = "Webb och UX", color = "#c2410c", slug = "kundportal",
            about = "Vi gör kundportalen.\nRad två.", orderInfo = (string?)null,
            links = new[] { new { label = "Board", url = "https://dev.azure.com/x" } },
            hiddenSections = new[] { "belaggning" },
        };
        (await planner.PutAsJsonAsync($"/api/teams/{id}/page", req)).EnsureSuccessStatusCode();

        var viaOld = await Get(Anon(), "/api/teams/page/webb");
        Assert.Equal("kundportal", viaOld.GetProperty("slug").GetString());
        Assert.Equal(JsonValueKind.Null, viaOld.GetProperty("totalCapacity").ValueKind); // beläggningen är dold
        Assert.Equal(1, viaOld.GetProperty("links").GetArrayLength());

        var changes = await Get(planner, "/api/changes?entityType=Teamsida&take=1");
        Assert.Contains("kundportal", changes[0].GetProperty("summary").GetString());

        // Ogiltig länk och upptagen adress avvisas.
        var bad = await planner.PutAsJsonAsync($"/api/teams/{id}/page", req with { });
        bad.EnsureSuccessStatusCode();
        var badLink = await planner.PutAsJsonAsync($"/api/teams/{id}/page",
            new { name = "Team 3", slug = "kundportal", links = new[] { new { label = "x", url = "javascript:alert(1)" } } });
        Assert.Equal(HttpStatusCode.BadRequest, badLink.StatusCode);
        var taken = await planner.PutAsJsonAsync($"/api/teams/{id}/page", new { name = "Team 3", slug = "plattform" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
    }

    [Fact]
    public async Task Läsare_och_teammedlem_får_inte_redigera_teamsidan()
    {
        var page = await Get(Anon(), "/api/teams/page/integration");
        var id = page.GetProperty("id").GetInt32();
        var body = new { name = "Team 2" };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsJsonAsync($"/api/teams/{id}/page", body)).StatusCode);
        var kalle = await Login("kalle", "kalle");
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PutAsJsonAsync($"/api/teams/{id}/page", body)).StatusCode);
    }

    [Fact]
    public async Task Teamledaren_bestämmer_upplägget_på_teamsidan_för_alla()
    {
        // Sara leder Team 2. Hennes konto hittas via namnet, utan att något konto är valt på teamet.
        var admin = await Admin();
        var saraId = await ResourceId(admin, "Sara Nilsson");
        (await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "sara", displayName = "Sara Nilsson", role = "Teammedlem", password = "hemligt", mustChangePassword = false,
            resourceId = saraId,
        })).EnsureSuccessStatusCode();
        var sara = await Login("sara", "hemligt");

        var page = await Get(sara, "/api/teams/page/integration");
        var id = page.GetProperty("id").GetInt32();
        Assert.True(page.GetProperty("canEdit").GetBoolean());
        Assert.False(page.GetProperty("canEditBasics").GetBoolean());
        Assert.Equal(TeamLayout.DefaultMain, page.GetProperty("layout").GetProperty("main").EnumerateArray().Select(x => x.GetString()));

        // Namn, teamledare och adress ändras bara av planerare och admin: teamledarens värden används inte.
        var req = new
        {
            name = "Kapat namn", lead = "Någon annan", slug = "kapad", description = "Vi bygger e-tjänster", color = "#0f9d8a",
            about = "Om oss", orderInfo = (string?)null, links = Array.Empty<object>(),
            hiddenSections = new[] { "applikationer", "teknik" },
            layout = new
            {
                main = new[] { "egen-1", "kompetenser", "medlemmar" },
                side = new[] { "kontakt", "om-oss", "okänd" },
                boxes = new[] { new { id = "egen-1", title = "Veckans fokus", text = "Release fredag\nhttps://wiki.example.se/release" } },
            },
        };
        (await sara.PutAsJsonAsync($"/api/teams/{id}/page", req)).EnsureSuccessStatusCode();

        var after = await Get(Anon(), "/api/teams/page/integration");
        Assert.Equal("Team 2", after.GetProperty("name").GetString());
        Assert.Equal("Sara Nilsson", after.GetProperty("lead").GetString());
        Assert.Equal("Vi bygger e-tjänster", after.GetProperty("description").GetString());
        Assert.False(after.GetProperty("canEdit").GetBoolean());
        var layout = after.GetProperty("layout");
        var main = layout.GetProperty("main").EnumerateArray().Select(x => x.GetString()).ToList();
        var side = layout.GetProperty("side").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Equal(["egen-1", "kompetenser", "medlemmar", "uppdrag", "applikationer", "teknik"], main);
        Assert.Equal(["kontakt", "om-oss", "onskemal", "lankar", "bestall"], side);
        Assert.Equal("Veckans fokus", layout.GetProperty("boxes")[0].GetProperty("title").GetString());
        // Dolda applikationer och teknik lämnas inte ut.
        Assert.Equal(0, after.GetProperty("applications").GetArrayLength());
        Assert.Equal(0, after.GetProperty("tech").GetArrayLength());

        // Ändringen syns i ändringsloggen.
        var log = await Get(admin, "/api/changes?take=20");
        Assert.Contains(log.EnumerateArray(), c => c.GetProperty("summary").GetString()!.Contains("upplägg och egna rutor"));

        // För många eller tomma egna rutor går inte att spara.
        var many = Enumerable.Range(1, TeamLayout.MaxBoxes + 1).Select(i => new { id = $"egen-{i}", title = $"Ruta {i}", text = "" }).ToArray();
        Assert.Equal(HttpStatusCode.BadRequest, (await sara.PutAsJsonAsync($"/api/teams/{id}/page", new
        {
            req.name, req.description, req.color, req.links,
            layout = new { main = Array.Empty<string>(), side = Array.Empty<string>(), boxes = many },
        })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sara.PutAsJsonAsync($"/api/teams/{id}/page", new
        {
            req.name, req.description, req.color, req.links,
            layout = new { main = Array.Empty<string>(), side = Array.Empty<string>(), boxes = new[] { new { id = "egen-1", title = " ", text = "" } } },
        })).StatusCode);

        // Andra teams sidor är bara planerare och admin.
        var webb = (await Get(Anon(), "/api/teams/page/plattform")).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Forbidden, (await sara.PutAsJsonAsync($"/api/teams/{webb}/page", new { name = "Team 1" })).StatusCode);

        // Standard sparas inte: Återställ tar tillbaka nya rutor och ändrad standard.
        (await sara.PutAsJsonAsync($"/api/teams/{id}/page", new
        {
            name = "Team 2", description = "Integration och e-tjänster", color = "#0f9d8a", links = Array.Empty<object>(),
            hiddenSections = Array.Empty<string>(), layout = TeamLayout.Default,
        })).EnsureSuccessStatusCode();
        var reset = await Get(Anon(), "/api/teams/page/integration");
        Assert.Equal(0, reset.GetProperty("layout").GetProperty("boxes").GetArrayLength());
        Assert.NotEqual(0, reset.GetProperty("applications").GetArrayLength());
    }

    [Fact]
    public async Task Teammedlem_redigerar_sin_egen_sida_men_inte_andras()
    {
        var kalle = await Login("kalle", "kalle");
        var me = await Get(kalle, "/api/auth/me");
        Assert.Equal("Teammedlem", me.GetProperty("role").GetString());
        Assert.Equal("kalle-anka", me.GetProperty("resourceSlug").GetString());
        var kalleId = me.GetProperty("resourceId").GetInt32();

        var page = await Get(kalle, "/api/people/kalle-anka");
        Assert.True(page.GetProperty("canEdit").GetBoolean());
        Assert.True(page.GetProperty("isSelf").GetBoolean());
        Assert.Contains(".NET", page.GetProperty("skills").EnumerateArray().Select(s => s.GetString()));

        var res = await kalle.PutAsJsonAsync($"/api/people/{kalleId}/profile",
            Profile("Ledig 22 dec–2 jan", "<p>Hej <script>alert(1)</script><b>alla</b></p>", [".NET", "C#", ".net", " Vue "]));
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        var after = await Get(Anon(), "/api/people/kalle-anka");
        Assert.Equal("Ledig 22 dec–2 jan", after.GetProperty("status").GetString());
        Assert.Equal("<p>Hej <b>alla</b></p>", after.GetProperty("aboutHtml").GetString());
        Assert.Equal([".NET", "C#", "Vue"], after.GetProperty("skills").EnumerateArray().Select(s => s.GetString()!).ToArray());
        Assert.False(after.GetProperty("canEdit").GetBoolean());

        var changes = await Get(kalle, $"/api/changes?resourceId={kalleId}&take=1");
        // Standardmönstret räknas inte som ett ändrat omslag.
        Assert.Equal("Kalle Anka uppdaterade sin sida (Just nu, Om mig, kompetenser)", changes[0].GetProperty("summary").GetString());

        var annaId = await ResourceId(kalle, "Anna Svensson");
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PutAsJsonAsync($"/api/people/{annaId}/profile", Profile("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsJsonAsync($"/api/people/{annaId}/profile", Profile("x"))).StatusCode);
        // Planerare utan kopplad resurs får inte redigera andras sidor, admin får.
        var planner = await Login("planerare", "planerare");
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.PutAsJsonAsync($"/api/people/{annaId}/profile", Profile("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await (await Admin()).PutAsJsonAsync($"/api/people/{annaId}/profile", Profile("Admin satte"))).StatusCode);
    }

    [Fact]
    public async Task Dolda_delar_syns_inte_för_andra_och_söks_inte()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Joe Doe");
        Assert.Contains(await Get(Anon(), "/api/search?q=kafka") is var s1 ? s1.GetProperty("groups").EnumerateArray() : default,
            g => g.GetProperty("key").GetString() == "person");

        (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            Profile(skills: ["Java", "Kafka"], hidden: ["kompetenser", "belaggning"]))).EnsureSuccessStatusCode();

        var page = await Get(Anon(), "/api/people/joe-doe");
        Assert.Equal(0, page.GetProperty("skills").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("yearCapacity").ValueKind);
        var search = await Get(Anon(), "/api/search?q=kafka");
        Assert.Equal(0, search.GetProperty("total").GetInt32());

        // Admin (som får redigera sidan) ser fortfarande allt.
        var asAdmin = await Get(admin, "/api/people/joe-doe");
        Assert.Equal(2, asAdmin.GetProperty("skills").GetArrayLength());
    }

    [Fact]
    public async Task Ändringsloggen_syns_bara_för_inloggade()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Mohammed Ali");
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PutAsJsonAsync($"/api/people/{id}/profile", Profile("Ändringslogg-test"))).StatusCode);

        // Den som inte är inloggad ser varken Senaste ändringar, Ändringsloggen eller vem som ändrade senast.
        var anon = Anon();
        Assert.Empty((await Get(anon, "/api/changes?take=5")).EnumerateArray());
        var latest = await Get(anon, "/api/changes/latest");
        Assert.True(latest.GetProperty("id").GetInt64() > 0);
        Assert.False(latest.TryGetProperty("user", out _));
        Assert.False(latest.TryGetProperty("summary", out _));
        var page = await Get(anon, "/api/people/mohammed-ali");
        Assert.Equal(JsonValueKind.Null, page.GetProperty("recentChanges").ValueKind);
        Assert.Equal(JsonValueKind.Null, page.GetProperty("lastEdit").ValueKind);

        // Inloggade ser allt som förut.
        Assert.NotEmpty((await Get(admin, "/api/changes?take=5")).EnumerateArray());
        Assert.True((await Get(admin, "/api/changes/latest")).TryGetProperty("summary", out _));
        var asAdmin = await Get(admin, "/api/people/mohammed-ali");
        Assert.NotEmpty(asAdmin.GetProperty("recentChanges").EnumerateArray());
        Assert.False(string.IsNullOrEmpty(asAdmin.GetProperty("lastEdit").GetProperty("user").GetString()));
    }

    [Fact]
    public async Task Ändringsloggen_visar_bara_det_man_får_se()
    {
        var admin = await Admin();
        var planner = await Login("planerare", "planerare");
        var kalle = await Login("kalle", "kalle");
        async Task<List<string>> Summaries(HttpClient c, string query) =>
            (await Get(c, $"/api/changes?take=500&{query}")).EnumerateArray().Select(e => e.GetProperty("summary").GetString()!).ToList();

        // Konton och inställningar är bara för admin.
        var created = await admin.PostAsJsonAsync("/api/users",
            new { userName = "loggtest", displayName = "Logg Test", role = "Lasare", password = "hemligt", mustChangePassword = false });
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync());
        Assert.Contains(await Summaries(admin, "entityType=Användare"), s => s.Contains("Logg Test"));
        Assert.Empty(await Summaries(planner, "entityType=Användare"));
        Assert.Empty(await Summaries(kalle, "entityType=Användare"));

        // Frånvaro syns bara för personen, teamledaren, chefen, planerare och admin.
        var saraId = await ResourceId(admin, "Sara Nilsson");
        (await admin.PostAsJsonAsync("/api/absences", new { resourceId = saraId, kind = "Semester", startDate = "2028-03-06", endDate = "2028-03-07" }))
            .EnsureSuccessStatusCode();
        Assert.Contains(await Summaries(planner, $"entityType=Frånvaro&resourceId={saraId}"), s => s.Contains("2028") || s.Contains("mar"));
        Assert.Empty(await Summaries(kalle, $"entityType=Frånvaro&resourceId={saraId}"));

        // Har personen dolt Ändringar på sin sida syns raderna om personen inte för andra än personen, planerare och admin.
        var id = await ResourceId(admin, "Mohammed Ali");
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PutAsJsonAsync($"/api/people/{id}/profile", Profile("Dolda ändringar", hidden: ["andringar"]))).StatusCode);
        Assert.NotEmpty(await Summaries(admin, $"resourceId={id}"));
        Assert.NotEmpty(await Summaries(planner, $"resourceId={id}"));
        Assert.Empty(await Summaries(kalle, $"resourceId={id}"));
        Assert.Equal(JsonValueKind.Null, (await Get(kalle, "/api/people/mohammed-ali")).GetProperty("lastEdit").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.PutAsJsonAsync($"/api/people/{id}/profile", Profile("Synliga ändringar"))).StatusCode);
        Assert.NotEmpty(await Summaries(kalle, $"resourceId={id}"));
    }

    [Fact]
    public async Task Orsak_kommentar_och_chef_lämnas_bara_ut_till_den_som_får_se_dem()
    {
        var admin = await Admin();
        var planner = await Login("planerare", "planerare");
        var kalle = await Login("kalle", "kalle");
        var anon = Anon();
        var saraId = await ResourceId(admin, "Sara Nilsson");
        var kalleId = await ResourceId(admin, "Kalle Anka");

        // Avvikande kapacitet med orsak för Sara (annat team) och för Kalle själv.
        foreach (var id in new[] { saraId, kalleId })
            (await admin.PutAsJsonAsync($"/api/resources/{id}/absences", new { year = 2029, month = 4, hours = 20, reason = "Sjukdom" }))
                .EnsureSuccessStatusCode();

        // Kommentaren på Sara, som bara syns i Admin.
        var sara = (await Get(admin, "/api/resources")).EnumerateArray().First(r => r.GetProperty("id").GetInt32() == saraId);
        (await admin.PutAsJsonAsync($"/api/resources/{saraId}", new
        {
            name = sara.GetProperty("name").GetString(), teamId = sara.GetProperty("teamId").GetInt32(),
            role = sara.GetProperty("role").GetString(), type = sara.GetProperty("type").GetString(),
            capacityPerMonth = (int?)null, employmentPercent = sara.GetProperty("employmentPercent").GetInt32(),
            isActive = true, notes = "Intern kommentar", sortOrder = sara.GetProperty("sortOrder").GetInt32(),
        })).EnsureSuccessStatusCode();

        static JsonElement Of(JsonElement list, int id) => list.EnumerateArray().First(r => r.GetProperty("id").GetInt32() == id);
        static string? Reason(JsonElement r) =>
            r.GetProperty("absences").EnumerateArray().First(a => a.GetProperty("month").GetInt32() == 4).GetProperty("reason").GetString();

        foreach (var url in new[] { "/api/planning?year=2029", "/api/resources?year=2029" })
        {
            JsonElement Resources(JsonElement e) => url.StartsWith("/api/planning") ? e.GetProperty("resources") : e;
            var asAnon = Resources(await Get(anon, url));
            var asKalle = Resources(await Get(kalle, url));
            var asPlanner = Resources(await Get(planner, url));

            // Orsaken: bara personen, teamledaren, chefen, planerare och admin. Timmarna syns för alla.
            Assert.Null(Reason(Of(asAnon, saraId)));
            Assert.Null(Reason(Of(asKalle, saraId)));
            Assert.Equal("Sjukdom", Reason(Of(asKalle, kalleId)));
            Assert.Equal("Sjukdom", Reason(Of(asPlanner, saraId)));
            Assert.Equal(20, Of(asAnon, saraId).GetProperty("absences").EnumerateArray().First(a => a.GetProperty("month").GetInt32() == 4)
                .GetProperty("hours").GetInt32());

            // Kommentaren: bara planerare och admin.
            Assert.Equal(JsonValueKind.Null, Of(asAnon, saraId).GetProperty("notes").ValueKind);
            Assert.Equal(JsonValueKind.Null, Of(asKalle, saraId).GetProperty("notes").ValueKind);
            Assert.Equal("Intern kommentar", Of(asPlanner, saraId).GetProperty("notes").GetString());
        }

        // Ändringsloggen: raderna om avvikande kapacitet följer samma regel.
        async Task<List<string>> Summaries(HttpClient c, string query) =>
            (await Get(c, $"/api/changes?take=500&{query}")).EnumerateArray().Select(e => e.GetProperty("summary").GetString()!).ToList();
        Assert.Contains(await Summaries(planner, $"entityType=Kapacitet&resourceId={saraId}"), s => s.Contains("Sjukdom"));
        Assert.Empty(await Summaries(kalle, $"entityType=Kapacitet&resourceId={saraId}"));
        Assert.Contains(await Summaries(kalle, $"entityType=Kapacitet&resourceId={kalleId}"), s => s.Contains("Sjukdom"));

        // Byte av chef: bara planerare, admin, personen och chefen ser raden, som i API:et för chef.
        var chef = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "chefsynlig", displayName = "Chef Synlig", role = "Lasare", password = "hemligt", mustChangePassword = false,
            extraRoles = new[] { "Funktionschef" },
        });
        Assert.True(chef.IsSuccessStatusCode, await chef.Content.ReadAsStringAsync());
        var chefId = (await chef.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        (await admin.PutAsJsonAsync("/api/people/sara-nilsson/manager", new { managerUserId = chefId })).EnsureSuccessStatusCode();
        Assert.Contains(await Summaries(planner, $"entityType=Resurs&resourceId={saraId}"), s => s.StartsWith("Chef för"));
        Assert.DoesNotContain(await Summaries(kalle, $"entityType=Resurs&resourceId={saraId}"), s => s.StartsWith("Chef för"));
        var asChef = await Login("chefsynlig", "hemligt");
        Assert.Contains(await Summaries(asChef, $"entityType=Resurs&resourceId={saraId}"), s => s.StartsWith("Chef för"));

        // Senaste ändring utan inloggning: bara att något har ändrats, inte vilken sorts ändring.
        var latest = await Get(anon, "/api/changes/latest");
        Assert.True(latest.TryGetProperty("id", out _));
        Assert.False(latest.TryGetProperty("entityType", out _));

        // Säkerhetslarmens kvitto bara till funktionschefer och admin.
        Assert.Equal(JsonValueKind.Null, (await Get(kalle, "/api/security-alerts")).GetProperty("lastId").ValueKind);
    }

    [Fact]
    public async Task Egna_länkar_sparas_valideras_och_lämnas_orörda_när_de_saknas()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Mohammed Ali");
        object WithLinks(params object[] links) =>
            new { skills = new[] { "Angular" }, coverPattern = "lines", hiddenSections = Array.Empty<string>(), links };

        var res = await admin.PutAsJsonAsync($"/api/people/{id}/profile", WithLinks(
            new { label = " GitHub ", url = "https://github.com/erik" },
            new { label = "", url = "mailto:erik@example.se" },
            new { label = "", url = "" }));
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        var page = await Get(Anon(), "/api/people/mohammed-ali");
        var links = page.GetProperty("links").EnumerateArray().ToList();
        Assert.Equal(["GitHub", "mailto:erik@example.se"], links.Select(l => l.GetProperty("label").GetString()!).ToArray());
        Assert.Equal("https://github.com/erik", links[0].GetProperty("url").GetString());
        var change = (await Get(admin, $"/api/changes?resourceId={id}&take=1"))[0].GetProperty("summary").GetString();
        Assert.Contains("länkar (2)", change);

        // Utan links (äldre klienter) lämnas länkarna orörda.
        (await admin.PutAsJsonAsync($"/api/people/{id}/profile", Profile(skills: ["Angular"]))).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Get(Anon(), "/api/people/mohammed-ali")).GetProperty("links").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            WithLinks(new { label = "Skript", url = "javascript:alert(1)" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            WithLinks(Enumerable.Range(1, 11).Select(i => (object)new { label = $"L{i}", url = $"https://x.se/{i}" }).ToArray()))).StatusCode);
        Assert.Equal(2, (await Get(Anon(), "/api/people/mohammed-ali")).GetProperty("links").GetArrayLength());

        (await admin.PutAsJsonAsync($"/api/people/{id}/profile", WithLinks())).EnsureSuccessStatusCode();
        Assert.Equal(0, (await Get(Anon(), "/api/people/mohammed-ali")).GetProperty("links").GetArrayLength());
    }

    [Fact]
    public async Task Utvecklare_listar_alla_personer_utan_det_som_är_dolt()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Johan Ek");
        (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            Profile("Föräldraledig i december", skills: ["Vue", "React"], hidden: ["kompetenser", "belaggning"]))).EnsureSuccessStatusCode();

        var list = await Get(Anon(), "/api/people");
        Assert.Equal(3, list.GetProperty("months").GetArrayLength());
        var people = list.GetProperty("people").EnumerateArray().ToList();
        var names = people.Select(p => p.GetProperty("name").GetString()!).ToList();
        Assert.Equal(names.Order(StringComparer.Create(new System.Globalization.CultureInfo("sv-SE"), true)), names);

        var kalle = people.Single(p => p.GetProperty("name").GetString() == "Kalle Anka");
        Assert.Equal("kalle-anka", kalle.GetProperty("slug").GetString());
        Assert.Equal("Team 1", kalle.GetProperty("team").GetProperty("name").GetString());
        Assert.Contains(".NET", kalle.GetProperty("skills").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(3, kalle.GetProperty("capacity").GetArrayLength());
        Assert.True(people.Single(p => p.GetProperty("name").GetString() == "Anna Svensson").GetProperty("isTeamLead").GetBoolean());

        var johan = people.Single(p => p.GetProperty("id").GetInt32() == id);
        Assert.Equal("Föräldraledig i december", johan.GetProperty("status").GetString());
        Assert.Equal(0, johan.GetProperty("skills").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, johan.GetProperty("allocated").ValueKind);
    }

    [Fact]
    public async Task Ogiltig_profil_avvisas()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Mohammed Ali");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/people/{id}/profile", Profile(new string('x', 81)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            new { coverColor = "red" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/people/{id}/profile",
            new { hiddenSections = new[] { "hemligt" } })).StatusCode);
    }

    [Fact]
    public async Task Profilbild_kan_laddas_upp_hämtas_och_tas_bort()
    {
        var admin = await Admin();
        var id = await ResourceId(admin, "Sara Nilsson");
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
        var content = new ByteArrayContent(png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        (await admin.PutAsync($"/api/people/{id}/photo", content)).EnsureSuccessStatusCode();

        var get = await Anon().GetAsync($"/api/people/{id}/photo");
        get.EnsureSuccessStatusCode();
        Assert.Equal("image/png", get.Content.Headers.ContentType?.MediaType);
        Assert.True((await Get(Anon(), "/api/people/sara-nilsson")).GetProperty("photoVersion").GetInt64() > 0);

        var text = new StringContent("<svg onload=alert(1)>", System.Text.Encoding.UTF8, "image/svg+xml");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await admin.PutAsync($"/api/people/{id}/photo", text)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().PutAsync($"/api/people/{id}/photo", new ByteArrayContent(png))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/people/{id}/photo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Anon().GetAsync($"/api/people/{id}/photo")).StatusCode);
    }

    [Fact]
    public async Task Sök_rangordnar_namn_först_och_hittar_kontaktpersoner()
    {
        var c = Anon();
        var kalle = await Get(c, "/api/search?q=kalle");
        var first = kalle.GetProperty("groups")[0];
        Assert.Equal("person", first.GetProperty("key").GetString());
        Assert.Equal("Kalle Anka", first.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal(90, first.GetProperty("items")[0].GetProperty("score").GetInt32());
        Assert.Equal("/person/kalle-anka", first.GetProperty("items")[0].GetProperty("href").GetString());

        var karin = await Get(c, "/api/search?q=Karin");
        var contact = karin.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "person")
            .GetProperty("items")[0];
        Assert.Equal("Karin Holm", contact.GetProperty("title").GetString());
        Assert.Equal("Kontaktperson", contact.GetProperty("badge").GetString());

        var team = await Get(c, "/api/search?q=plattform");
        Assert.Contains(team.GetProperty("groups").EnumerateArray(), g => g.GetProperty("key").GetString() == "team");

        var obj = await Get(c, "/api/search?q=Område B");
        Assert.Equal("objekt", obj.GetProperty("groups")[0].GetProperty("key").GetString());

        // Kompetensen själv kommer först (v1.16) och leder till Utvecklare med filtret. Personen hittas på kompetensen.
        var fritext = await Get(c, "/api/search?q=Entity Framework");
        var skill = fritext.GetProperty("groups")[0];
        Assert.Equal("kompetens", skill.GetProperty("key").GetString());
        Assert.Equal("/utvecklare?kompetens=Entity%20Framework", skill.GetProperty("items")[0].GetProperty("href").GetString());
        var hit = fritext.GetProperty("groups").EnumerateArray().First(g => g.GetProperty("key").GetString() == "person")
            .GetProperty("items")[0];
        Assert.Equal("kompetenser", hit.GetProperty("field").GetString());

        Assert.Equal(0, (await Get(c, "/api/search?q=k")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Admin_skapar_konton_kopplade_till_resurser()
    {
        var admin = await Admin();
        var lisa = await ResourceId(admin, "Lisa Berg");
        var johan = await ResourceId(admin, "Johan Ek");

        var noRes = await admin.PostAsJsonAsync("/api/users", new { userName = "x.y", displayName = "X", role = "Teammedlem", password = "hemligt" });
        Assert.Equal(HttpStatusCode.BadRequest, noRes.StatusCode);

        var bulk = await admin.PostAsJsonAsync("/api/users/bulk", new { resourceIds = new[] { lisa, johan } });
        bulk.EnsureSuccessStatusCode();
        var created = await bulk.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(["lisa.berg", "johan.ek"], created.EnumerateArray().Select(u => u.GetProperty("userName").GetString()!).ToArray());
        var password = created[0].GetProperty("password").GetString()!;

        var again = await admin.PostAsJsonAsync("/api/users/bulk", new { resourceIds = new[] { lisa } });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var lisaClient = await Login("lisa.berg", password);
        var me = await Get(lisaClient, "/api/auth/me");
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(lisa, me.GetProperty("resourceId").GetInt32());

        var users = await Get(admin, "/api/users");
        var lisaUser = users.EnumerateArray().First(u => u.GetProperty("userName").GetString() == "lisa.berg");
        Assert.Equal("Teammedlem", lisaUser.GetProperty("role").GetString());

        // Ta bort kopplingen (0) är inte tillåtet för en teammedlem, men går när rollen blir Läsare.
        var uid = lisaUser.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/users/{uid}",
            new { userName = "lisa.berg", displayName = "Lisa Berg", resourceId = 0 })).StatusCode);
        (await admin.PutAsJsonAsync($"/api/users/{uid}",
            new { userName = "lisa.berg", displayName = "Lisa Berg", role = "Lasare", resourceId = 0 })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Namnbyte_flyttar_adressen_och_den_gamla_fungerar()
    {
        var admin = await Admin();
        var resources = await Get(admin, "/api/resources");
        var erik = resources.EnumerateArray().First(r => r.GetProperty("name").GetString() == "Erik Lindqvist");
        var id = erik.GetProperty("id").GetInt32();
        var body = JsonSerializer.Deserialize<Dictionary<string, object?>>(erik.GetRawText())!;
        body["name"] = "Erik Lindgren";
        (await admin.PutAsJsonAsync($"/api/resources/{id}", body)).EnsureSuccessStatusCode();

        var page = await Get(Anon(), "/api/people/erik-lindqvist");
        Assert.Equal("erik-lindgren", page.GetProperty("slug").GetString());
        Assert.Equal("Erik Lindgren", page.GetProperty("name").GetString());
    }

    [Fact]
    public async Task Json_export_har_teamsidor_och_profiler_och_kan_läsas_in_igen()
    {
        var admin = await Admin();
        var json = await admin.GetStringAsync("/api/export/dataset.json");
        Assert.Contains("\"page\"", json);
        Assert.Contains("\"slug\": \"plattform\"", json);
        Assert.Contains("\"profile\"", json);
        Assert.Contains("\"skills\"", json);

        var r = await (await admin.PostAsync("/api/import/json?dryRun=false",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(r.GetProperty("applied").GetBoolean(), r.ToString());

        var doc = """
        { "teams": [ { "name": "Team Ny", "page": { "slug": "nya-teamet", "about": "Hej", "links": [ { "label": "Wiki", "url": "https://w.se" } ] } } ],
          "resources": [ { "name": "Nina Ny", "team": "Team Ny", "profile": { "about": "<p>Hej<script>x</script></p>", "skills": ["Go"],
            "links": [ { "label": "Blogg", "url": "https://nina.se" } ] } } ] }
        """;
        var res = await (await admin.PostAsync("/api/import/json?dryRun=false",
            new StringContent(doc, System.Text.Encoding.UTF8, "application/json"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(res.GetProperty("applied").GetBoolean(), res.ToString());
        var team = await Get(Anon(), "/api/teams/page/nya-teamet");
        Assert.Equal(1, team.GetProperty("links").GetArrayLength());
        var nina = await Get(Anon(), "/api/people/nina-ny");
        Assert.Equal("<p>Hej</p>", nina.GetProperty("aboutHtml").GetString());
        Assert.Equal("Blogg", Assert.Single(nina.GetProperty("links").EnumerateArray()).GetProperty("label").GetString());
        Assert.Contains("\"url\": \"https://nina.se\"", await admin.GetStringAsync("/api/export/dataset.json"));

        // Ogiltiga länkar rapporteras som fel.
        var bad = """{ "resources": [ { "name": "Nina Ny", "profile": { "links": [ { "label": "Fel", "url": "ftp://nina.se" } ] } } ] }""";
        var dry = await (await admin.PostAsync("/api/import/json?dryRun=true",
            new StringContent(bad, System.Text.Encoding.UTF8, "application/json"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("ftp://nina.se", dry.GetProperty("errors")[0].GetString());
    }
}

public class TeamLayoutTests
{
    [Fact]
    public void Trasigt_eller_tomt_upplägg_ger_standard()
    {
        Assert.Equal(TeamLayout.DefaultMain, TeamLayout.Parse(null).Main);
        Assert.Equal(TeamLayout.DefaultSide, TeamLayout.Parse("{inte json").Side);
    }

    [Fact]
    public void Nya_rutor_hamnar_sist_i_sin_spalt_och_okända_försvinner()
    {
        var l = TeamLayout.Normalize(new TeamLayoutDto(["kontakt", "okänd", "kontakt"], ["medlemmar"],
            [new TeamBoxDto("egen-2", "Rutiner", ""), new TeamBoxDto("trasig", "X", "")]));
        Assert.Equal(["kontakt", "om-oss", "uppdrag", "applikationer", "teknik", "egen-2"], l.Main);
        Assert.Equal(["medlemmar", "kompetenser", "onskemal", "lankar", "bestall"], l.Side);
        Assert.Single(l.Boxes);
    }

    [Fact]
    public void Standard_sparas_inte()
    {
        Assert.Null(TeamLayout.Serialize(TeamLayout.Default));
        Assert.NotNull(TeamLayout.Serialize(TeamLayout.Default with { Boxes = [new TeamBoxDto("egen-1", "Fokus", "")] }));
    }
}
