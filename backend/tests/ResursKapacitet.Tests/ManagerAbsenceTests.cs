using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ResursKapacitet.Tests;

/// <summary>
/// Chefens godkännanden (v1.44): funktionschefen Maria lägger in frånvaro åt sin medarbetare Kalle och bestämmer med
/// Mina godkännanderegler vad som kräver hennes godkännande. Anna är teamledare för Team 1. Egen fabrik, så att
/// reglerna inte påverkar de andra frånvarotesterna.
/// </summary>
public class ManagerAbsenceTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<ApiFactory> Ready = [];

    private Task<HttpClient> Anna() => User("anna", "Teammedlem", "anna-svensson");
    private Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Erik() => User("erik", "Teammedlem", "erik-lindqvist");

    private async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    private async Task Setup()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready.Contains(Factory)) return;
            await Anna();
            await Maria();
            await Erik();
            var admin = await Admin();
            var team1 = (await Read(await admin.GetAsync("/api/teams"))).EnumerateArray()
                .First(t => t.GetProperty("name").GetString() == "Team 1").GetProperty("id").GetInt32();
            await Read(await admin.PutAsJsonAsync($"/api/teams/{team1}/lead-user", new { userId = await UserId("anna") }));
            await Read(await admin.PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = await UserId("maria") }));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<HttpResponseMessage> Post(HttpClient c, string slug, string kind, string start, string end, bool halfEnd = false) =>
        await c.PostAsJsonAsync("/api/absences", new { resourceId = await ResourceId(slug), kind, startDate = start, endDate = end, halfDayEnd = halfEnd });

    private static async Task<JsonElement> Inbox(HttpClient c) => await Read(await c.GetAsync("/api/absences/inbox"));

    private static bool Has(JsonElement inbox, int id) => inbox.GetProperty("toApprove").EnumerateArray().Any(x => Id(x) == id);

    [Fact]
    public async Task Chefen_lagger_in_for_sin_medarbetare_och_teamledaren_godkanner()
    {
        await Setup();
        var maria = await Maria();
        var people = (await Read(await maria.GetAsync("/api/absences/people"))).EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).ToList();
        Assert.Equal(["Kalle Anka"], people);

        var a = await Read(await Post(maria, "kalle-anka", "Semester", "2027-04-05", "2027-04-16"));
        var id = Id(a);
        Assert.Equal("Vantar", a.GetProperty("status").GetString());
        Assert.Contains(a.GetProperty("approvals").EnumerateArray(), x => x.GetProperty("role").GetString() == "Chef");

        var anna = await Anna();
        var forAnna = await Inbox(anna);
        Assert.True(Has(forAnna, id));
        Assert.Contains(forAnna.GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains("lade in semester 5–16 april 2027 (10 arbetsdagar) för Kalle Anka"));
        Assert.Contains((await Inbox(await Kalle())).GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains("åt dig"));
        Assert.False(Has(await Inbox(maria), id));

        var done = await Read(await anna.PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true }));
        Assert.Equal("Godkand", done.GetProperty("status").GetString());

        // Kort frånvaro som chefen lägger in godkänns direkt, och teamledaren får en notis.
        var kort = await Read(await Post(maria, "kalle-anka", "Annan frånvaro", "2027-04-26", "2027-04-26"));
        Assert.Equal("Godkand", kort.GetProperty("status").GetString());
        Assert.Contains((await Inbox(anna)).GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains("för Kalle Anka, godkänd direkt"));
    }

    [Fact]
    public async Task Andra_an_chefen_kan_inte_lagga_in_for_kalle()
    {
        await Setup();
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(await Erik(), "kalle-anka", "Semester", "2027-05-03", "2027-05-04")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post(await Maria(), "erik-lindqvist", "Semester", "2027-05-03", "2027-05-04")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).GetAsync("/api/absences/rules")).StatusCode);
    }

    [Fact]
    public async Task Chefens_regler_styr_chefens_steg_men_inte_teamledarens()
    {
        await Setup();
        var maria = await Maria();
        Assert.Equal(HttpStatusCode.NoContent, (await maria.PutAsJsonAsync("/api/absences/rules", new object[]
        {
            new { kind = "Semester", mode = "Grans", amount = 0, unit = "Dagar" },
            new { kind = "Föräldraledig", mode = "Automatiskt", amount = 0, unit = "Dagar" },
            new { kind = "Annan frånvaro", mode = "Grans", amount = 4, unit = "Timmar" },
        })).StatusCode);
        var rules = await Read(await maria.GetAsync("/api/absences/rules"));
        Assert.Equal("Grans", rules.GetProperty("rules")[0].GetProperty("mode").GetString());
        Assert.Equal(1, rules.GetProperty("employees").GetInt32());

        var kalle = await Kalle();
        var anna = await Anna();
        // Ändringen av regeln syns bara för chefen själv och admin (v1.44).
        Assert.Contains("godkännanderegel för semester", (await Read(await maria.GetAsync("/api/changes?take=20"))).GetRawText());
        Assert.DoesNotContain("godkännanderegel", (await Read(await kalle.GetAsync("/api/changes?take=20"))).GetRawText());
        Assert.DoesNotContain("godkännanderegel", (await Read(await (await Coordinator()).GetAsync("/api/changes?take=20"))).GetRawText());
        // Semester en dag: bara chefen godkänner, med regeln i Att hantera.
        var s = Id(await Read(await Post(kalle, "kalle-anka", "Semester", "2027-06-07", "2027-06-07")));
        Assert.False(Has(await Inbox(anna), s));
        var forMaria = (await Inbox(maria)).GetProperty("toApprove").EnumerateArray().First(x => Id(x) == s);
        Assert.Contains("din regel för semester är alltid ditt godkännande", forMaria.GetProperty("managerReason").GetString());

        // Föräldraledig 10 dagar: bara teamledaren, chefen får inte upp den.
        var f = Id(await Read(await Post(kalle, "kalle-anka", "Föräldraledig", "2027-08-02", "2027-08-13")));
        Assert.True(Has(await Inbox(anna), f));
        Assert.False(Has(await Inbox(maria), f));
        Assert.Equal("Godkand", (await Read(await anna.PostAsJsonAsync($"/api/absences/{f}/decision", new { approve = true })))
            .GetProperty("status").GetString());

        // Annan frånvaro: en halvdag (4 h) automatiskt, en hel dag (8 h) kräver chefen.
        Assert.Equal("Godkand", (await Read(await Post(kalle, "kalle-anka", "Annan frånvaro", "2027-09-06", "2027-09-06", halfEnd: true)))
            .GetProperty("status").GetString());
        var hel = await Read(await Post(kalle, "kalle-anka", "Annan frånvaro", "2027-09-08", "2027-09-08"));
        Assert.Equal("Vantar", hel.GetProperty("status").GetString());
        Assert.True(Has(await Inbox(maria), Id(hel)));

        Assert.Contains("hela eller halva dagar", await Error(await maria.PutAsJsonAsync("/api/absences/rules",
            new object[] { new { kind = "Semester", mode = "Grans", amount = 1.3, unit = "Dagar" } })));
    }
}
