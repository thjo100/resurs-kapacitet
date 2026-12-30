using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Svenska helgdagar och arbetsdagar (v1.32).</summary>
public class HolidayTests
{
    [Fact]
    public void Paskdagen_och_midsommar_ratt()
    {
        Assert.Equal(new DateOnly(2027, 3, 28), Holidays.Easter(2027));
        Assert.Equal(new DateOnly(2026, 4, 5), Holidays.Easter(2026));
        Assert.Equal("Midsommarafton", Holidays.ForYear(2027)[new DateOnly(2027, 6, 25)]);
        Assert.Equal("Kristi himmelsfärds dag", Holidays.ForYear(2027)[new DateOnly(2027, 5, 6)]);
    }

    [Fact]
    public void Arbetsdagar_utan_helger_och_helgdagar()
    {
        Assert.Equal(22, Holidays.WorkdaysInMonth(2027, 7));
        Assert.Equal(20, Absences.Workdays(new DateOnly(2027, 7, 5), new DateOnly(2027, 7, 30), false, false, WorkCalendar.Plain));
        // 21 dec 2026 – 8 jan 2027: julafton, juldagen, annandag jul (lördag), nyårsafton, nyårsdagen och trettondagen räknas bort.
        Assert.Equal(10, Absences.Workdays(new DateOnly(2026, 12, 21), new DateOnly(2027, 1, 8), false, false, WorkCalendar.Plain));
        Assert.Equal(1.5, Absences.Workdays(new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 2), true, false, WorkCalendar.Plain));
        Assert.Equal(0.5, Absences.Workdays(new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 1), true, true, WorkCalendar.Plain));
    }

    [Fact]
    public void Kand_franvaro_drar_inte_av_tva_ganger()
    {
        var settings = new AppSettings { StandardCapacity = 160, PlanningCeilingPercent = 100, MonthFactors = "1,1,1,1,1,1,0.25,1,1,1,1,1" };
        var r = new Resource { Id = 1, EmploymentPercent = 100 };
        var shares = new Dictionary<int, double> { [7] = 0.1, [8] = 0.5 };
        var cap = CapacityCalculator.ForYear(r, settings, 2027, [], [], shares);
        Assert.Equal(40, cap[6]); // juli: månadsfaktorn 0,25 är lägre än 0,9 på plats
        Assert.Equal(80, cap[7]); // augusti: halva månaden ledig
        Assert.Equal(160, cap[8]);
    }

    [Fact]
    public void Franvarotimmar_raknas_utan_manadsfaktorn()
    {
        var settings = new AppSettings { StandardCapacity = 160, PlanningCeilingPercent = 90, MonthFactors = "1,1,1,1,1,1,0.25,1,1,1,1,1" };
        var r = new Resource { Id = 1, EmploymentPercent = 100 };
        var hours = CapacityCalculator.AbsenceHours(r, settings, 2027, [], new Dictionary<int, double> { [7] = 20 / 22.0, [8] = 0.5 });
        Assert.Equal(131, hours[6]); // juli: 144 × 20/22, fast månadsfaktorn redan räknar med ledighet
        Assert.Equal(72, hours[7]);
        Assert.Equal(0, hours[0]);
    }

    [Fact]
    public void Perioden_skrivs_pa_svenska()
    {
        Assert.Equal("5–30 juli 2027", Absences.Period(new DateOnly(2027, 7, 5), new DateOnly(2027, 7, 30)));
        Assert.Equal("28 december 2026 – 8 januari 2027", Absences.Period(new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 8)));
    }
}

/// <summary>Planerad frånvaro (v1.32): Kalle planerar, Anna är teamledare för Team 1 och Maria är Kalles chef.</summary>
public class AbsenceTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<ApiFactory> Ready = [];

    private Task<HttpClient> Anna() => User("anna", "Teammedlem", "anna-svensson");
    private Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Erik() => User("erik", "Teammedlem", "erik-lindqvist");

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
            await Anna();
            await Maria();
            var admin = await Admin();
            await Read(await admin.PutAsJsonAsync($"/api/teams/{await TeamId("Team 1")}/lead-user", new { userId = await UserId("anna") }));
            await Read(await admin.PutAsJsonAsync("/api/people/kalle-anka/manager", new { managerUserId = await UserId("maria") }));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<JsonElement> Create(HttpClient c, string kind, string start, string end, string? slug = "kalle-anka") =>
        await Read(await c.PostAsJsonAsync("/api/absences", new { resourceId = await ResourceId(slug!), kind, startDate = start, endDate = end }));

    private static async Task<JsonElement> Inbox(HttpClient c) => await Read(await c.GetAsync("/api/absences/inbox"));

    [Fact]
    public async Task Kort_franvaro_godkanns_direkt_och_teamledaren_far_en_notis()
    {
        await Setup();
        var a = await Create(await Kalle(), "Annan frånvaro", "2027-02-11", "2027-02-12");
        Assert.Equal("Godkand", a.GetProperty("status").GetString());
        Assert.True(a.GetProperty("autoApproved").GetBoolean());
        var notices = (await Inbox(await Anna())).GetProperty("notices").EnumerateArray().Select(n => n.GetProperty("text").GetString()!).ToList();
        Assert.Contains(notices, t => t.Contains("Kalle Anka lade in annan frånvaro 11–12 februari 2027") && t.Contains("godkänd direkt"));
    }

    [Fact]
    public async Task Lang_franvaro_kraver_teamledaren_och_chefen_och_drar_ner_kapaciteten()
    {
        await Setup();
        var kalle = await Kalle();
        var before = Capacity(await Read(await kalle.GetAsync("/api/planning?year=2027")), "Kalle Anka");
        var a = await Create(kalle, "Semester", "2027-07-05", "2027-07-30");
        var id = Id(a);
        Assert.Equal("Vantar", a.GetProperty("status").GetString());
        Assert.Equal(20, a.GetProperty("workdays").GetDouble());

        // Väntande frånvaro drar inte av något.
        Assert.Equal(before[6], Capacity(await Read(await kalle.GetAsync("/api/planning?year=2027")), "Kalle Anka")[6]);

        var anna = await Anna();
        Assert.Contains((await Inbox(anna)).GetProperty("toApprove").EnumerateArray(), x => Id(x) == id);
        // Teamledaren godkänner först (v1.37.2): chefen ser den inte än och kan inte godkänna.
        var maria = await Maria();
        Assert.DoesNotContain((await Inbox(maria)).GetProperty("toApprove").EnumerateArray(), x => Id(x) == id);
        Assert.Equal(HttpStatusCode.Conflict, (await maria.PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true })).StatusCode);
        var afterAnna = await Read(await anna.PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true }));
        Assert.Equal("Vantar", afterAnna.GetProperty("status").GetString());
        Assert.DoesNotContain((await Inbox(anna)).GetProperty("toApprove").EnumerateArray(), x => Id(x) == id);

        // Erik är varken teamledare eller chef.
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true })).StatusCode);

        var forMaria = await Inbox(maria);
        Assert.Contains(forMaria.GetProperty("toApprove").EnumerateArray(), x => Id(x) == id);
        Assert.Contains(forMaria.GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains("godkänd av teamledaren och väntar på ditt godkännande"));
        var done = await Read(await maria.PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true }));
        Assert.Equal("Godkand", done.GetProperty("status").GetString());
        Assert.Contains((await Inbox(kalle)).GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains("5–30 juli 2027 är godkänd"));

        var after = Capacity(await Read(await kalle.GetAsync("/api/planning?year=2027")), "Kalle Anka");
        Assert.True(after[6] < before[6], $"{after[6]} < {before[6]}");
        Assert.Equal(before[5], after[5]);
    }

    [Fact]
    public async Task Franvaroraden_far_timmar_och_bara_behoriga_ser_typen_och_vantande()
    {
        await Setup();
        var kalle = await Kalle();
        var a = await Create(kalle, "Semester", "2027-09-06", "2027-09-24");
        Assert.Equal("Vantar", a.GetProperty("status").GetString());
        var anna = await Anna();
        var erik = await Erik();

        // Väntande: teamledaren ser den och vad den skulle dra av, en kollega ser ingenting.
        var forAnna = Planned(await Read(await anna.GetAsync("/api/planning?year=2027")), "Kalle Anka", 9);
        Assert.Equal(15, forAnna!.Value.GetProperty("pendingDays").GetDouble());
        Assert.True(forAnna.Value.GetProperty("pendingHours").GetInt32() > 0);
        Assert.Null(Planned(await Read(await erik.GetAsync("/api/planning?year=2027")), "Kalle Anka", 9));

        await Read(await anna.PostAsJsonAsync($"/api/absences/{Id(a)}/decision", new { approve = true }));
        await Read(await (await Maria()).PostAsJsonAsync($"/api/absences/{Id(a)}/decision", new { approve = true }));

        // Godkänd: timmarna går ihop med kapaciteten, och bara de som får se detaljerna ser typen.
        var admin = await Read(await (await Admin()).GetAsync("/api/planning?year=2027"));
        var month = Planned(admin, "Kalle Anka", 9)!.Value;
        var hours = month.GetProperty("hours").GetInt32();
        Assert.True(hours > 0);
        // Avdraget är skillnaden mot kapaciteten utan frånvaron och aldrig mer än frånvarons timmar.
        var deducted = month.GetProperty("deducted").GetInt32();
        Assert.InRange(deducted, 1, hours);
        Assert.Equal(0, month.GetProperty("pendingHours").GetInt32());
        Assert.Contains("Semester", month.GetProperty("kinds").EnumerateArray().Select(k => k.GetString()));

        var forErik = Planned(await Read(await erik.GetAsync("/api/planning?year=2027")), "Kalle Anka", 9)!.Value;
        Assert.Equal(hours, forErik.GetProperty("hours").GetInt32());
        Assert.StartsWith("Ledig 6–24 september 2027", forErik.GetProperty("text").GetString());
        Assert.DoesNotContain("Semester", forErik.GetRawText());
        Assert.True(!forErik.TryGetProperty("kinds", out var k) || k.ValueKind == JsonValueKind.Null);

        var annaMonth = Planned(await Read(await anna.GetAsync("/api/planning?year=2027")), "Kalle Anka", 9)!.Value;
        Assert.StartsWith("Semester 6–24 september 2027", annaMonth.GetProperty("text").GetString());
    }

    private static JsonElement? Planned(JsonElement planning, string name, int month)
    {
        var r = planning.GetProperty("resources").EnumerateArray().First(x => x.GetProperty("name").GetString() == name);
        foreach (var p in r.GetProperty("plannedAbsences").EnumerateArray())
            if (p.GetProperty("month").GetInt32() == month) return p;
        return null;
    }

    [Fact]
    public async Task Teamledaren_hittas_via_namnet_aven_for_vantande_franvaro()
    {
        await Setup();
        // Team 2 har Sara Nilsson som teamledare i text, men inget konto är valt och Sara har inget konto än.
        var joe = await User("joe", "Teammedlem", "joe-doe");
        var a = await Create(joe, "Semester", "2027-08-02", "2027-08-13", "joe-doe");
        var id = Id(a);
        Assert.Equal("Sara Nilsson", a.GetProperty("approvers").GetProperty("leadMissing").GetString());
        Assert.True(a.GetProperty("approvers").GetProperty("plannerFallback").GetBoolean());

        // Saras konto kopplas till hennes person: då är hon teamledare utan något mer steg, även för det som redan väntar.
        var sara = await User("sara", "Teammedlem", "sara-nilsson");
        var item = (await Inbox(sara)).GetProperty("toApprove").EnumerateArray().First(x => Id(x) == id);
        Assert.Equal("Teamledare", item.GetProperty("canApproveAs").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("approvers").GetProperty("leadMissing").ValueKind);
        var done = await Read(await sara.PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = true }));
        Assert.Equal("Godkand", done.GetProperty("status").GetString());
        var lu = await Read(await (await Admin()).GetAsync($"/api/teams/{await TeamId("Team 2")}/lead-user"));
        Assert.Equal(JsonValueKind.Null, lu.GetProperty("userId").ValueKind);
        Assert.Equal(await UserId("sara"), lu.GetProperty("autoUserId").GetInt32());
    }

    [Fact]
    public void Teamledarens_namn_matchas_mot_ett_enda_konto()
    {
        var users = new List<Absences.LeadCandidate> { new(1, "jimmy", "Jimmy Larsson"), new(2, "Anna S", null), new(3, "E1", "Erik"), new(4, "E2", "Erik") };
        Assert.Equal(1, Absences.MatchLead(" jimmy larsson", users));
        Assert.Equal(2, Absences.MatchLead("anna s", users));
        Assert.Null(Absences.MatchLead("Erik", users));
        Assert.Null(Absences.MatchLead(null, users));
    }

    [Fact]
    public async Task Andra_ser_bara_att_personen_ar_ledig()
    {
        await Setup();
        await Create(await Kalle(), "Föräldraledig", "2027-10-04", "2027-10-08");
        var seenByErik = (await Read(await (await Erik()).GetAsync("/api/absences?from=2027-10-01&to=2027-10-31"))).EnumerateArray()
            .First(x => x.GetProperty("resourceName").GetString() == "Kalle Anka");
        Assert.False(seenByErik.GetProperty("details").GetBoolean());
        Assert.Equal(JsonValueKind.Null, seenByErik.GetProperty("kind").ValueKind);
        var seenByAnna = (await Read(await (await Anna()).GetAsync("/api/absences?from=2027-10-01&to=2027-10-31"))).EnumerateArray()
            .First(x => x.GetProperty("resourceName").GetString() == "Kalle Anka");
        Assert.Equal("Föräldraledig", seenByAnna.GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/absences")).StatusCode);
    }

    [Fact]
    public async Task Overlappande_franvaro_och_andras_franvaro_stoppas()
    {
        await Setup();
        var kalle = await Kalle();
        await Create(kalle, "Annan frånvaro", "2027-11-15", "2027-11-16");
        var res = await kalle.PostAsJsonAsync("/api/absences", new { resourceId = await ResourceId("kalle-anka"), kind = "Semester", startDate = "2027-11-16", endDate = "2027-11-17" });
        Assert.Contains("Det finns redan frånvaro", await Error(res));
        var other = await kalle.PostAsJsonAsync("/api/absences", new { resourceId = await ResourceId("erik-lindqvist"), kind = "Semester", startDate = "2027-11-16", endDate = "2027-11-17" });
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        var sick = await kalle.PostAsJsonAsync("/api/absences", new { resourceId = await ResourceId("kalle-anka"), kind = "Sjukdom", startDate = "2027-11-22", endDate = "2027-11-22" });
        Assert.Contains("Välj typ", await Error(sick));
    }

    [Fact]
    public async Task Inte_godkand_och_andrad_vantar_igen()
    {
        await Setup();
        var kalle = await Kalle();
        var a = await Create(kalle, "Annan frånvaro", "2027-09-06", "2027-09-17");
        var id = Id(a);
        var no = await Read(await (await Anna()).PostAsJsonAsync($"/api/absences/{id}/decision", new { approve = false, comment = "Releasen är då." }));
        Assert.Equal("InteGodkand", no.GetProperty("status").GetString());
        Assert.Equal("Releasen är då.", no.GetProperty("decisionComment").GetString());
        var again = await Read(await kalle.PutAsJsonAsync($"/api/absences/{id}", new
        {
            resourceId = await ResourceId("kalle-anka"), kind = "Annan frånvaro", startDate = "2027-09-20", endDate = "2027-10-01",
        }));
        Assert.Equal("Vantar", again.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, again.GetProperty("decisionComment").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, (await kalle.DeleteAsync($"/api/absences/{id}")).StatusCode);
    }

    [Fact]
    public async Task Franvarovyer_skapas_av_planerare()
    {
        await Setup();
        var body = new { name = "Julledigt 2026", startDate = "2026-12-21", endDate = "2027-01-08", teamIds = Array.Empty<int>(), minPresent = 2 };
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PostAsJsonAsync("/api/absence-views", body)).StatusCode);
        var view = await Read(await (await Coordinator()).PostAsJsonAsync("/api/absence-views", body));
        Assert.Equal("Julledigt 2026", view.GetProperty("name").GetString());
        var list = await Read(await (await Kalle()).GetAsync("/api/absence-views"));
        Assert.Contains(list.EnumerateArray(), v => v.GetProperty("name").GetString() == "Julledigt 2026");
    }

    [Fact]
    public async Task Paminnelse_om_kommande_period_gar_till_dem_som_inte_planerat()
    {
        await Setup();
        var y = DateTime.Now.Year + 3;
        var erik = await Erik();
        var view = await Read(await (await Coordinator()).PostAsJsonAsync("/api/absence-views",
            new { name = $"Sommar {y}", startDate = $"{y}-06-14", endDate = $"{y}-08-20", teamIds = Array.Empty<int>() }));
        var url = $"/api/absence-views/{Id(view)}/remind";
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PostAsync(url, null)).StatusCode);
        // Kalle har planerat och får ingen påminnelse.
        await Create(await Kalle(), "Semester", $"{y}-07-05", $"{y}-07-23");
        var res = await Read(await (await Coordinator()).PostAsync(url, null));
        Assert.True(res.GetProperty("sent").GetInt32() > 0);
        Assert.DoesNotContain((await Inbox(await Kalle())).GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains($"Sommar {y}"));
        Assert.Contains((await Inbox(erik)).GetProperty("notices").EnumerateArray(),
            n => n.GetProperty("text").GetString()!.Contains($"Sommar {y}"));
        // En andra påminnelse skickas inte till den som inte har läst den första.
        var again = await Read(await (await Coordinator()).PostAsync(url, null));
        Assert.Equal(0, again.GetProperty("sent").GetInt32());
    }

    [Fact]
    public async Task Teamledaren_planerar_om_timmar_till_en_kollega()
    {
        await Setup();
        var kalle = await Kalle();
        var year = DateTime.Now.Year;
        var planning = await Read(await (await Admin()).GetAsync($"/api/planning?year={year}"));
        var kalleId = await ResourceId("kalle-anka");
        var alloc = planning.GetProperty("allocations").EnumerateArray()
            .First(x => x.GetProperty("resourceId").GetInt32() == kalleId && x.GetProperty("hours")[0].GetInt32() >= 10);
        var a = await Create(kalle, "Semester", $"{year}-01-04", $"{year}-01-05");
        var res = await Read(await (await Anna()).PostAsJsonAsync($"/api/absences/{Id(a)}/replan", new
        {
            moves = new[] { new { allocationId = Id(alloc), year, month = 1, hours = 10, toResourceId = await ResourceId("erik-lindqvist"), toYear = year, toMonth = 1 } },
        }));
        Assert.Equal(10, res.GetProperty("moved").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Erik()).PostAsJsonAsync($"/api/absences/{Id(a)}/replan", new { moves = Array.Empty<object>() })).StatusCode);
    }

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();

    private static int[] Capacity(JsonElement planning, string name) =>
        planning.GetProperty("resources").EnumerateArray().First(r => r.GetProperty("name").GetString() == name)
            .GetProperty("capacity").EnumerateArray().Select(x => x.GetInt32()).ToArray();
}
