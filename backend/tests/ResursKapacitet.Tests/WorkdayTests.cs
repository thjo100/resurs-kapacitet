using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Avvikande arbetsdagar (v1.35): klämdagar och förkortade arbetsdagar.</summary>
public class WorkCalendarTests
{
    private static readonly WorkCalendar May2027 = new(
    [
        new WorkdayException { Date = new DateOnly(2027, 5, 7), Hours = 0, Name = "Klämdag" },
        new WorkdayException { Date = new DateOnly(2027, 5, 5), Hours = 4, Name = "Dagen före Kristi himmelsfärds dag" },
    ], 8);

    [Fact]
    public void Klamdag_ar_ingen_arbetsdag_och_forkortad_dag_vager_halften()
    {
        Assert.False(May2027.IsWorkday(new DateOnly(2027, 5, 7)));
        Assert.True(May2027.IsWorkday(new DateOnly(2027, 5, 5)));
        Assert.Equal(0.5, May2027.Weight(new DateOnly(2027, 5, 5)));
        // Maj 2027: 20 arbetsdagar utan avvikande dagar (1 maj lördag, Kristi himmelsfärd 6 maj).
        Assert.Equal(20, Holidays.WorkdaysInMonth(2027, 5));
        Assert.Equal(19, May2027.WorkdaysInMonth(2027, 5));
        Assert.Equal(148.0 / 160, May2027.DayFactor(2027, 5), 6);
        Assert.Equal(1, May2027.DayFactor(2027, 6));
    }

    [Fact]
    public void Semester_over_klamdagen_tar_en_dag_mindre()
    {
        // 3–7 maj 2027: torsdagen är helgdag och fredagen klämdag.
        Assert.Equal(4, Absences.Workdays(new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 7), false, false, WorkCalendar.Plain));
        Assert.Equal(3, Absences.Workdays(new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 7), false, false, May2027));
    }

    [Fact]
    public void Kapaciteten_drar_inte_av_tva_ganger()
    {
        var r = new Resource { Id = 1, EmploymentPercent = 100 };
        var days = May2027.DayFactors(2027);
        // Månadsfaktor 1 i maj: de kända dagarna drar ner till 148 h.
        var full = new AppSettings { StandardCapacity = 160, PlanningCeilingPercent = 100, MonthFactors = "1,1,1,1,1,1,1,1,1,1,1,1" };
        Assert.Equal(148, CapacityCalculator.ForYear(r, full, 2027, [], [], null, days)[4]);
        // Månadsfaktor 0,9 i maj räknar redan med klämdagen: det lägsta (0,9) gäller, inget dras av två gånger.
        var lowered = new AppSettings { StandardCapacity = 160, PlanningCeilingPercent = 100, MonthFactors = "1,1,1,1,0.9,1,1,1,1,1,1,1" };
        Assert.Equal(144, CapacityCalculator.ForYear(r, lowered, 2027, [], [], null, days)[4]);
        // Frånvaro och avvikande dagar multipliceras: halva maj ledig → 0,925 × 0,5.
        var half = new Dictionary<int, double> { [5] = 0.5 };
        Assert.Equal(74, CapacityCalculator.ForYear(r, full, 2027, [], [], half, days)[4]);
    }

    [Fact]
    public void Signalen_nar_manadsfaktorn_ocksa_drar_ner()
    {
        var months = May2027.Months(2027, [1, 1, 1, 1, 0.9, 1, 1, 1, 1, 1, 1, 1]);
        var may = Assert.Single(months);
        Assert.True(may.Overlap);
        Assert.Equal(1, may.Bridges);
        Assert.Equal(1, may.Shortened);
        Assert.Equal(12, may.LostHours);
        Assert.Contains("det lägsta", may.Text);
        Assert.False(Assert.Single(May2027.Months(2027, Enumerable.Repeat(1.0, 12).ToArray())).Overlap);
    }

    [Fact]
    public void Forslag_for_2027()
    {
        var s = WorkCalendar.Suggest(2027, 8);
        Assert.Equal(
            ["2027-01-05:4", "2027-03-25:4", "2027-04-30:4", "2027-05-05:4", "2027-05-07:0", "2027-11-05:4"],
            s.Select(d => $"{d.Date:yyyy-MM-dd}:{d.Hours}").ToArray());
        Assert.Equal("Klämdag efter Kristi himmelsfärds dag", s.Single(d => d.Hours == 0).Name);
        Assert.Contains(s, d => d.Name == "Skärtorsdagen");
    }

    [Fact]
    public void Arbetsdagsfaktorn_foljer_arbetsdagarna_och_summerar_till_tolv()
    {
        // 2027: 253 arbetsdagar, januari 19 och april 22.
        Assert.Equal(19 * 12.0 / 253, CapacityCalculator.WorkdayFactor(2027, 1), 6);
        Assert.Equal(22 * 12.0 / 253, CapacityCalculator.WorkdayFactor(2027, 4), 6);
        foreach (var y in new[] { 2026, 2027, 2028 })
            Assert.Equal(12, Enumerable.Range(1, 12).Sum(m => CapacityCalculator.WorkdayFactor(y, m)), 6);
    }

    [Fact]
    public void Arbetsdagar_automatiskt_raknar_in_roda_dagar_och_klamdagar_utan_att_dra_av_tva_ganger()
    {
        var r = new Resource { Id = 1, EmploymentPercent = 100 };
        var days = May2027.DayFactors(2027);
        var off = new AppSettings { StandardCapacity = 168, PlanningCeilingPercent = 90, MonthFactors = "1,1,1,1,1,1,1,1,1,1,1,1" };
        var on = new AppSettings { StandardCapacity = 168, PlanningCeilingPercent = 90, MonthFactors = "0.95,1,1,1,1,1,0,1,1,1,1,1", AutoWorkdays = true };
        // Av: samma timmar varje månad, som före v1.47.
        Assert.Equal(151, CapacityCalculator.ForYear(r, off, 2027)[0]);
        Assert.Equal(151, CapacityCalculator.ForYear(r, off, 2027)[3]);
        var cap = CapacityCalculator.ForYear(r, on, 2027, [], [], null, days);
        Assert.Equal(129, cap[0]); // 151,2 × 19/21,08 × 0,95
        Assert.Equal(158, cap[3]); // 151,2 × 22/21,08
        Assert.Equal(0, cap[6]);
        // Maj: 20 arbetsdagar (0,949) × klämdag och förkortad dag (0,925), båda räknas.
        Assert.Equal((int)Math.Round(151.2 * 20 * 12 / 253 * 0.925, MidpointRounding.AwayFromZero), cap[4]);
        // Frånvaroraden använder också arbetsdagarna: halva januari ledig.
        var half = new Dictionary<int, double> { [1] = 0.5 };
        Assert.Equal(68, CapacityCalculator.AbsenceHours(r, on, 2027, [], half)[0]); // 151,2 × 0,901 × 0,5
        Assert.Equal(76, CapacityCalculator.AbsenceHours(r, off, 2027, [], half)[0]);
    }

}

public class WorkdayApiTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private const int Year = 2031;

    [Fact]
    public async Task Admin_lagger_in_avvikande_dagar_som_syns_pa_planering_och_i_loggen()
    {
        var admin = await Admin();
        var before = Capacity(await Read(await admin.GetAsync($"/api/planning?year={Year}")), "Kalle Anka");
        // 2031: Kristi himmelsfärd torsdag 22 maj, klämdag fredag 23 maj.
        var saved = await Read(await admin.PutAsJsonAsync($"/api/workdays/{Year}", new
        {
            normalHours = 8,
            days = new object[]
            {
                new { date = "2031-05-23", hours = 0, name = "Klämdag efter Kristi himmelsfärd" },
                new { date = "2031-05-21", hours = 4, name = "" },
            },
        }));
        var days = saved.GetProperty("days").EnumerateArray().Where(d => d.GetProperty("date").GetString()!.StartsWith("2031")).ToList();
        Assert.Equal(2, days.Count);
        Assert.Equal("Förkortad arbetsdag", days[0].GetProperty("name").GetString());

        var planning = await Read(await admin.GetAsync($"/api/planning?year={Year}"));
        var after = Capacity(planning, "Kalle Anka");
        Assert.True(after[4] < before[4] || before[4] == 0, $"{after[4]} < {before[4]}");
        Assert.Equal(before[3], after[3]);
        var may = planning.GetProperty("workdayMonths").EnumerateArray().Single();
        Assert.Equal(5, may.GetProperty("month").GetInt32());
        Assert.Equal(12, may.GetProperty("lostHours").GetInt32());

        var log = await (await admin.GetAsync("/api/changes?entityType=Avvikande%20arbetsdagar")).Content.ReadAsStringAsync();
        Assert.Contains("lade till 23 maj 2031", log);

        // Öppen läsning.
        var list = await Read(await Anon().GetAsync("/api/workdays"));
        Assert.Contains(list.GetProperty("days").EnumerateArray(), d => d.GetProperty("date").GetString() == "2031-05-23");
    }

    [Fact]
    public async Task Ogiltiga_dagar_stoppas_och_bara_admin_far_spara()
    {
        var admin = await Admin();
        Assert.Contains("redan ledig", await Error(await admin.PutAsJsonAsync($"/api/workdays/{Year + 1}",
            new { days = new[] { new { date = $"{Year + 1}-12-24", hours = 0, name = "x" } } })));
        Assert.Contains("lördag eller söndag", await Error(await admin.PutAsJsonAsync("/api/workdays/2032",
            new { days = new[] { new { date = "2032-05-01", hours = 0, name = "x" } } })));
        Assert.Contains("timmarna", await Error(await admin.PutAsJsonAsync("/api/workdays/2032",
            new { days = new[] { new { date = "2032-05-03", hours = 8, name = "x" } } })));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).PutAsJsonAsync("/api/workdays/2032", new { days = Array.Empty<object>() })).StatusCode);
        var suggest = await Read(await admin.GetAsync("/api/workdays/2027/suggest"));
        Assert.Equal(6, suggest.GetArrayLength());
    }

    private static int[] Capacity(JsonElement planning, string name) =>
        planning.GetProperty("resources").EnumerateArray().First(r => r.GetProperty("name").GetString() == name)
            .GetProperty("capacity").EnumerateArray().Select(x => x.GetInt32()).ToArray();
}
