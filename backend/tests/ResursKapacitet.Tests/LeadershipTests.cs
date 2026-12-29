using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ResursKapacitet.Tests;

/// <summary>
/// Ledningsgruppens veckomöte (v1.45). Maria är funktionschef och skapar gruppen. Erik och Johan är med, Kalle, planeraren och
/// admin är inte med och ska inte nå något, inte heller i ändringsloggen.
/// </summary>
public class LeadershipTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly HashSet<ApiFactory> Ready = [];
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private Task<HttpClient> Maria() => User("lg-maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Erik() => User("lg-erik", "Teammedlem", "erik-lindqvist");
    private Task<HttpClient> Thomas() => User("lg-thomas", "Admin", extra: ["Funktionschef"]);
    private Task<HttpClient> Johan() => User("lg-johan", "Lasare");

    private async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    private static object Settings(params int[] members) => new
    {
        name = "Ledningsgrupp", meetingWeekday = 2, startTime = "09:00", endTime = "10:00", meetingUrl = (string?)null, skipHolidays = true,
        deadlineDaysBefore = 1, deadlineTime = "16:00", reminderEnabled = true, reminderDaysBefore = 1, reminderTime = "09:00",
        reminderOnlyMissing = true, reminderOpenActions = true, reminderText = "Veckomötet i morgon.", suggestOverPercent = 105,
        suggestMissingHours = true, suggestAbsencePercent = 34, suggestEolMonths = 9, memberIds = members,
    };

    private async Task Setup()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready.Contains(Factory)) return;
            var maria = await Maria();
            await Erik();
            await Johan();
            // Innan gruppen finns får chefen skapa den, ingen annan.
            var me = await Read(await maria.GetAsync("/api/leadership/me"));
            Assert.True(me.GetProperty("canCreate").GetBoolean());
            Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PostAsync("/api/leadership", null)).StatusCode);
            await Read(await maria.PostAsync("/api/leadership", null));
            Assert.Equal(HttpStatusCode.Conflict, (await maria.PostAsync("/api/leadership", null)).StatusCode);
            await Read(await maria.PutAsJsonAsync("/api/leadership/settings", Settings(await UserId("lg-erik"), await UserId("lg-johan"))));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task<int> Submit(HttpClient c, string title, bool priv = false, string kind = "Diskussion", string? suggestion = null) =>
        (await Read(await c.PostAsJsonAsync("/api/leadership/items", new
        {
            title, kind, background = "Bakgrund", minutes = 10, linkType = (string?)null, linkId = (int?)null, @private = priv, suggestionKey = suggestion,
        }))).GetProperty("id").GetInt32();

    private static async Task<JsonElement> State(HttpClient c) => await Read(await c.GetAsync("/api/leadership"));

    private static List<string> Titles(JsonElement state, string list = "items") =>
        state.GetProperty(list).EnumerateArray().Select(i => i.GetProperty("title").GetString()!).ToList();

    [Fact]
    public async Task Bara_medlemmarna_nar_ledningsgruppen_inte_admin_eller_planerare()
    {
        await Setup();
        await Submit(await Erik(), "Hemlig prioritering");
        foreach (var c in new[] { await Kalle(), await Admin(), await Coordinator() })
        {
            foreach (var url in new[] { "/api/leadership", "/api/leadership/decisions", "/api/leadership/actions", "/api/leadership/meetings" })
                Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/leadership/items", new { title = "x", kind = "Info" })).StatusCode);
            var me = await Read(await c.GetAsync("/api/leadership/me"));
            Assert.False(me.GetProperty("isMember").GetBoolean());
            Assert.False(me.TryGetProperty("meeting", out _));
        }
        Assert.Contains("Hemlig prioritering", Titles(await State(await Johan())));
    }

    [Fact]
    public async Task Punkt_till_bara_chefen_syns_inte_for_andra_medlemmar()
    {
        await Setup();
        var id = await Submit(await Erik(), "Personärende Erik", priv: true);
        Assert.Contains("Personärende Erik", Titles(await State(await Maria()), "privateItems"));
        Assert.Contains("Personärende Erik", Titles(await State(await Erik()), "privateItems"));
        var johan = await State(await Johan());
        Assert.DoesNotContain("Personärende Erik", Titles(johan).Concat(Titles(johan, "privateItems")));
        Assert.Equal(HttpStatusCode.NotFound, (await (await Johan()).PutAsJsonAsync($"/api/leadership/items/{id}/notes", new { notes = "x" })).StatusCode);
        // Johan ser inte att Erik har skickat in något till bara chefen.
        var erikId = await UserId("lg-erik");
        var before = johan.GetProperty("submitted").EnumerateArray().First(s => s.GetProperty("userId").GetInt32() == erikId).GetProperty("count").GetInt32();

        // Chefen tar upp punkten i gruppen: då ser alla den.
        var maria = await Maria();
        await Read(await maria.PutAsJsonAsync($"/api/leadership/items/{id}", new { title = "Personärende Erik", kind = "Diskussion", @private = false }));
        Assert.Contains("Personärende Erik", Titles(await State(await Johan())));
        var after = (await State(await Johan())).GetProperty("submitted").EnumerateArray()
            .First(s => s.GetProperty("userId").GetInt32() == erikId).GetProperty("count").GetInt32();
        Assert.Equal(before + 1, after);
    }

    [Fact]
    public async Task Bara_chefen_ordnar_agendan_och_andrar_installningarna()
    {
        await Setup();
        var a = await Submit(await Johan(), "Ordning A");
        var b = await Submit(await Johan(), "Ordning B");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PutAsJsonAsync("/api/leadership/items/order", new { ids = new[] { b, a } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PutAsJsonAsync("/api/leadership/settings", Settings())).StatusCode);
        await Read(await (await Maria()).PutAsJsonAsync("/api/leadership/items/order", new { ids = new[] { b, a } }));
        var titles = Titles(await State(await Erik()));
        Assert.True(titles.IndexOf("Ordning B") < titles.IndexOf("Ordning A"));
        // Erik får inte ändra Johans punkt, men skriva anteckningar på den.
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PutAsJsonAsync($"/api/leadership/items/{a}", new { title = "Ändrad", kind = "Info" })).StatusCode);
        await Read(await (await Erik()).PutAsJsonAsync($"/api/leadership/items/{a}/notes", new { notes = "Erik antecknar" }));
        var item = (await State(await Maria())).GetProperty("items").EnumerateArray().First(i => i.GetProperty("id").GetInt32() == a);
        Assert.Equal("Erik antecknar", item.GetProperty("notes").GetString());
    }

    [Fact]
    public async Task Mötet_ger_beslut_och_åtgärder_och_det_som_inte_hanns_följer_med()
    {
        await Setup();
        var maria = await Maria();
        var done = await Submit(maria, "Möte: Nova", kind: "Beslut");
        var left = await Submit(await Johan(), "Möte: hinns inte");
        var state = await State(maria);
        var meetingId = state.GetProperty("meeting").GetProperty("id").GetInt32();
        await Read(await maria.PostAsJsonAsync($"/api/leadership/meetings/{meetingId}/start", new { snapshot = new { util = 94 } }));

        var erik = await Erik();
        var erikId = await UserId("lg-erik");
        // En fri punkt mitt i mötet: bara rubrik krävs, och den hamnar sist på det pågående mötet.
        await Read(await erik.PostAsJsonAsync("/api/leadership/items", new { title = "Möte: ad hoc", kind = "Diskussion" }));
        var during = await State(maria);
        Assert.Equal(meetingId, during.GetProperty("meeting").GetProperty("id").GetInt32());
        Assert.Equal("Möte: ad hoc", Titles(during).Last());
        await Read(await erik.PostAsJsonAsync("/api/leadership/decisions", new { itemId = done, text = "Maja går in i Nova 50 %." }));
        await Read(await erik.PostAsJsonAsync("/api/leadership/actions", new { itemId = done, title = "Planera in Maja", assigneeUserId = erikId, dueDate = "2027-01-08" }));
        // Ansvarig måste vara med i gruppen.
        Assert.Equal(HttpStatusCode.BadRequest, (await erik.PostAsJsonAsync("/api/leadership/actions",
            new { itemId = done, title = "x", assigneeUserId = await UserId("admin") })).StatusCode);
        await Read(await erik.PutAsJsonAsync($"/api/leadership/items/{done}/status", new { status = "Behandlad" }));
        var end = await Read(await maria.PostAsync($"/api/leadership/meetings/{meetingId}/end", null));
        Assert.NotEqual(meetingId, end.GetProperty("nextMeetingId").GetInt32());

        // Punkten som inte hanns med ligger på nästa möte och visar att den har följt med.
        var next = await State(maria);
        var carried = next.GetProperty("items").EnumerateArray().First(i => i.GetProperty("id").GetInt32() == left);
        Assert.Equal(1, carried.GetProperty("carryCount").GetInt32());
        Assert.DoesNotContain("Möte: Nova", Titles(next));
        // Åtgärden följs upp och syns hos Erik.
        Assert.Contains(next.GetProperty("followUp").EnumerateArray(), a => a.GetProperty("title").GetString() == "Planera in Maja");
        var me = await Read(await erik.GetAsync("/api/leadership/me"));
        Assert.Contains(me.GetProperty("actions").EnumerateArray(), a => a.GetProperty("title").GetString() == "Planera in Maja");
        // Beslutet finns i beslutsloggen och protokollet har läget från när mötet startade.
        var decisions = await Read(await (await Johan()).GetAsync("/api/leadership/decisions"));
        Assert.Contains(decisions.EnumerateArray(), d => d.GetProperty("text").GetString() == "Maja går in i Nova 50 %.");
        var protocol = await Read(await maria.GetAsync($"/api/leadership/meetings/{meetingId}"));
        Assert.Equal(94, protocol.GetProperty("meeting").GetProperty("snapshot").GetProperty("util").GetInt32());
        Assert.Contains("Möte: Nova", Titles(protocol));
    }

    [Fact]
    public async Task Ändringsloggen_visar_aldrig_innehållet_och_bara_för_medlemmar_och_admin()
    {
        await Setup();
        await Submit(await Johan(), "Logg: känslig rubrik");
        static async Task<List<JsonElement>> Rows(HttpClient c) =>
            (await Read(await c.GetAsync("/api/changes?take=200"))).EnumerateArray()
            .Where(r => r.GetProperty("entityType").GetString() == "Ledningsgrupp").ToList();
        Assert.Empty(await Rows(await Kalle()));
        Assert.Empty(await Rows(await Coordinator()));
        var member = await Rows(await Erik());
        Assert.NotEmpty(member);
        Assert.NotEmpty(await Rows(await Admin()));
        Assert.DoesNotContain(member, r => r.GetProperty("summary").GetString()!.Contains("känslig"));
    }

    [Fact]
    public async Task Förslag_från_appen_kan_bara_tas_upp_en_gång_och_Inte_nu_sparas()
    {
        await Setup();
        var maria = await Maria();
        await Submit(maria, "Team 1 överbelagt", suggestion: "over:1:2027-02");
        var res = await maria.PostAsJsonAsync("/api/leadership/items", new { title = "Igen", kind = "Info", suggestionKey = "over:1:2027-02" });
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        await Read(await (await Johan()).PostAsJsonAsync("/api/leadership/dismissals", new { key = "eol:java-17", fingerprint = "2027-09" }));
        var state = await State(maria);
        Assert.Contains(state.GetProperty("dismissals").EnumerateArray(), d => d.GetProperty("key").GetString() == "eol:java-17");
    }

    [Fact]
    public async Task Realtid_bara_for_medlemmar_och_utan_innehall()
    {
        await Setup();
        // Den som inte är med får ingen kanal.
        Assert.Equal(HttpStatusCode.NotFound, (await (await Kalle()).GetAsync("/api/leadership/events")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await (await Admin()).GetAsync("/api/leadership/events")).StatusCode);

        var johan = await Johan();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var res = await johan.GetAsync("/api/leadership/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);
        Assert.Equal("text/event-stream", res.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(cts.Token));
        async Task<string> NextEvent()
        {
            var lines = new List<string>();
            while (await reader.ReadLineAsync(cts.Token) is { } line)
            {
                if (line.Length == 0) { if (lines.Count > 0) break; continue; }
                lines.Add(line);
            }
            return string.Join("\n", lines);
        }
        Assert.Contains("event: hello", await NextEvent());

        // En punkt bara till chefen ger en signal, men signalen bär bara ett nummer och aldrig rubriken.
        await Submit(await Erik(), "Realtid: hemlig", priv: true);
        var changed = await NextEvent();
        Assert.Contains("event: changed", changed);
        Assert.DoesNotContain("hemlig", changed);
        Assert.DoesNotContain("Realtid: hemlig", Titles(await State(johan)));
    }

    [Fact]
    public async Task Funktionschef_fran_annat_konto_far_veta_vem_som_leder_och_kan_fa_gruppen()
    {
        await Setup();
        var maria = await Maria();
        var thomas = await Thomas();
        // En funktionschef som inte är med får bara veta vem som leder gruppen, inget innehåll.
        var me = await Read(await thomas.GetAsync("/api/leadership/me"));
        Assert.False(me.GetProperty("isMember").GetBoolean());
        Assert.False(me.GetProperty("canCreate").GetBoolean());
        Assert.False(string.IsNullOrEmpty(me.GetProperty("ownerName").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await thomas.GetAsync("/api/leadership")).StatusCode);
        // Andra roller får inte ens veta att gruppen finns.
        Assert.Equal(JsonValueKind.Null, (await Read(await (await Kalle()).GetAsync("/api/leadership/me"))).GetProperty("ownerName").ValueKind);

        await Submit(await Erik(), "Överlämning: bara till chefen", priv: true);
        var thomasId = await UserId("lg-thomas");
        var mariaId = await UserId("lg-maria");
        // Bara till en funktionschef, och bara chefen lämnar över.
        Assert.Equal(HttpStatusCode.BadRequest, (await maria.PostAsJsonAsync("/api/leadership/owner", new { userId = await UserId("kalle") })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PostAsJsonAsync("/api/leadership/owner", new { userId = thomasId })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await maria.PostAsJsonAsync("/api/leadership/owner", new { userId = thomasId })).StatusCode);
        var asThomas = await State(thomas);
        Assert.True(asThomas.GetProperty("isOwner").GetBoolean());
        Assert.Contains("Överlämning: bara till chefen", Titles(asThomas, "privateItems"));
        // Den förra chefen är kvar som medlem men ser inte längre punkterna till chefen.
        var asMaria = await State(maria);
        Assert.False(asMaria.GetProperty("isOwner").GetBoolean());
        Assert.DoesNotContain("Överlämning: bara till chefen", Titles(asMaria, "privateItems"));

        // Tillbaka, så att de andra testerna har Maria som chef.
        Assert.Equal(HttpStatusCode.NoContent, (await thomas.PostAsJsonAsync("/api/leadership/owner", new { userId = mariaId })).StatusCode);
        Assert.True((await State(maria)).GetProperty("isOwner").GetBoolean());
    }
}
