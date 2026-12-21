using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Förslagen på behov och perioden för ledig tid (v1.37).</summary>
public class SkillNeedUnitTests
{
    private static readonly ApplicationField Ramverk = new() { Id = 1, Name = "Ramverk", SortOrder = 1 };
    private static readonly ApplicationField Node = new() { Id = 3, Name = "Node-version", SortOrder = 3 };

    [Fact]
    public void Förslagen_kommer_från_applikationernas_teknik_och_hoppar_över_befintliga_behov()
    {
        var app = new Application
        {
            Id = 10, Name = "Ärendehantering",
            FieldValues = [new() { Field = Ramverk, FieldId = 1, Value = ".NET 10" }, new() { Field = Node, FieldId = 3, Value = "22" }],
        };
        var target = Wishes.TargetFor(new Assignment { Name = "Ny inloggning med OpenID Connect" }, [app]);
        Skill S(int id, string name, params string[] aliases) =>
            new() { Id = id, Name = name, Aliases = aliases.Select(a => new SkillAlias { Name = a }).ToList() };
        var skills = new[] { S(1, ".NET"), S(2, "Node"), S(3, "Java"), S(4, "OIDC", "OpenID Connect"), S(5, "Vue") };
        var list = SkillNeeds.Suggest(target, skills, new HashSet<int> { 2 });
        Assert.Equal([".NET", "OIDC"], list.Select(s => s.Name).ToList());
        Assert.Equal(".NET 10 i Ärendehantering", list[0].On);
        Assert.Equal("uppdragets namn", list[1].On);
    }

    [Theory]
    [InlineData(2027, null, null, 1, 12)]
    [InlineData(2027, "2027-02-15", "2027-06-30", 2, 6)]
    [InlineData(2026, "2026-02-01", null, 12, 12)] // i år: tidigast innevarande månad
    [InlineData(2027, "2026-05-01", "2028-01-31", 1, 12)]
    public void Perioden_för_ledig_tid(int year, string? start, string? end, int from, int to)
    {
        var a = new Assignment
        {
            StartDate = start is null ? null : DateOnly.Parse(start),
            EndDate = end is null ? null : DateOnly.Parse(end),
        };
        Assert.Equal((from, to), SkillNeeds.Period(a, year, new DateOnly(2026, 12, 21)));
    }

    [Fact]
    public void Beskrivningen_i_ändringsloggen() =>
        Assert.Equal("C# (Måste), Vue", SkillNeeds.Describe([new(1, "C#", true), new(2, "Vue", false)]));
}

/// <summary>Kompetensbehov och matchning mot demodatan (v1.37).</summary>
public class SkillNeedApiTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private async Task<int> AssignmentId(HttpClient c, string name) =>
        (await Read(await c.GetAsync("/api/assignments"))).EnumerateArray()
            .First(a => a.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();

    private static List<(string Name, bool Required)> Needs(JsonElement list) =>
        list.EnumerateArray().Select(n => (n.GetProperty("name").GetString()!, n.GetProperty("required").GetBoolean())).ToList();

    [Fact]
    public async Task Behoven_syns_i_planeringen_och_på_uppdragssidan()
    {
        var admin = await Admin();
        var id = await AssignmentId(admin, "Ny inloggningstjänst (e-legitimation)");
        var planning = await Read(await admin.GetAsync("/api/planning"));
        var asg = planning.GetProperty("assignments").EnumerateArray().First(a => a.GetProperty("id").GetInt32() == id);
        Assert.Equal([(".NET", true), ("OpenID Connect", true), ("Tillgänglighet", false)], Needs(asg.GetProperty("skills")));
        var page = await Read(await Anon().GetAsync($"/api/assignments/{id}/page"));
        Assert.Equal(3, page.GetProperty("skills").GetArrayLength());
    }

    [Fact]
    public async Task Planerare_ändrar_behoven_och_det_loggas()
    {
        var admin = await Admin();
        var id = await AssignmentId(admin, "Rapportmodul");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await Kalle()).PutAsJsonAsync($"/api/assignments/{id}/skills", new[] { new { name = "Vue", required = true } })).StatusCode);

        var vue = (await Read(await admin.GetAsync("/api/skills"))).EnumerateArray()
            .First(s => s.GetProperty("name").GetString() == "Vue").GetProperty("id").GetInt32();
        // VueJS är en annan stavning av Vue och blir samma behov. Måste vinner. Ett nytt namn läggs till i katalogen.
        var saved = await Read(await admin.PutAsJsonAsync($"/api/assignments/{id}/skills", new object[]
        {
            new { skillId = vue, required = false },
            new { name = "VueJS", required = true },
            new { name = "Power BI", required = false },
        }));
        Assert.Equal([("Vue", true), ("Power BI", false)], Needs(saved));

        var changes = await Read(await admin.GetAsync("/api/changes?take=50"));
        Assert.Contains(changes.EnumerateArray(), c =>
            c.GetProperty("summary").GetString() == "Kompetensbehov på Rapportmodul: Vue (Måste), Power BI");

        // Power BI har ingen person men finns kvar i katalogen så länge det är ett behov.
        Assert.Contains((await Read(await admin.GetAsync("/api/skills"))).EnumerateArray(),
            s => s.GetProperty("name").GetString() == "Power BI");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/assignments/{id}/skills",
            new[] { new { skillId = 999999, required = true } })).StatusCode);
        Assert.Empty((await Read(await admin.PutAsJsonAsync($"/api/assignments/{id}/skills", Array.Empty<object>()))).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/assignments/999999/skills", Array.Empty<object>())).StatusCode);
    }

    [Fact]
    public async Task Förslag_från_applikationen()
    {
        var admin = await Admin();
        var x = await AssignmentId(admin, "UppdragX");
        // UppdragX gäller Ärendehantering: .NET 10, Vue 3, Node 22. Vue är redan ett behov.
        var list = (await Read(await admin.GetAsync($"/api/assignments/{x}/skills/suggestions"))).EnumerateArray()
            .Select(s => (s.GetProperty("name").GetString(), s.GetProperty("on").GetString())).ToList();
        Assert.Contains((".NET", ".NET 10 i Ärendehantering"), list);
        Assert.Contains(("Node", "Node-version 22 i Ärendehantering"), list);
        Assert.DoesNotContain(list, s => s.Item1 == "Vue");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/assignments/999999/skills/suggestions")).StatusCode);
    }

    [Fact]
    public async Task Matchningen_ger_kompetenser_fokus_erfarenhet_och_ledig_tid()
    {
        var admin = await Admin();
        var id = await AssignmentId(admin, "Ny inloggningstjänst (e-legitimation)");
        var dto = await Read(await admin.GetAsync($"/api/assignments/{id}/matches?year=2027"));
        Assert.Equal(1, dto.GetProperty("fromMonth").GetInt32());
        Assert.Equal(12, dto.GetProperty("toMonth").GetInt32());
        var needs = dto.GetProperty("needs").EnumerateArray().ToDictionary(n => n.GetProperty("name").GetString()!, n => n.GetProperty("skillId").GetInt32());
        JsonElement P(string name) => dto.GetProperty("people").EnumerateArray().First(p => p.GetProperty("name").GetString() == name);

        var kalle = P("Kalle Anka");
        Assert.Equal([needs[".NET"]], kalle.GetProperty("skillIds").EnumerateArray().Select(e => e.GetInt32()).ToList());
        // Kalle har tid på UppdragY, som också gäller Inloggningstjänst.
        Assert.Equal("Inloggningstjänst", kalle.GetProperty("experience").GetProperty("application").GetString());
        Assert.True(kalle.GetProperty("experience").GetProperty("hours").GetInt32() > 0);
        Assert.True(kalle.GetProperty("free").GetInt32() != 0);

        var sara = P("Sara Nilsson");
        Assert.Equal([needs["Tillgänglighet"]], sara.GetProperty("skillIds").EnumerateArray().Select(e => e.GetInt32()).ToList());
        // Tillgänglighet hör till området Tillgänglighet under Frontend/klient, som har fokusområdet Frontend.
        Assert.Equal(JsonValueKind.Null, P("Erik Lindqvist").GetProperty("experience").ValueKind);
        Assert.Empty(P("Joe Doe").GetProperty("skillIds").EnumerateArray());

        // Utan inloggning finns inga önskemål.
        var anon = await Read(await Anon().GetAsync($"/api/assignments/{id}/matches?year=2027"));
        Assert.All(anon.GetProperty("people").EnumerateArray(), p => Assert.Empty(p.GetProperty("wishes").EnumerateArray()));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/assignments/999999/matches")).StatusCode);
    }

    [Fact]
    public async Task Sammanslagning_flyttar_behoven_och_exporten_tar_med_dem()
    {
        var admin = await Admin();
        var id = await AssignmentId(admin, "API för öppna data");
        await Read(await admin.PutAsJsonAsync($"/api/assignments/{id}/skills", new object[]
        {
            new { name = "Öppna data", required = false }, new { name = "Open data", required = true },
        }));
        var skills = (await Read(await admin.GetAsync("/api/skills"))).EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("id").GetInt32());
        await Read(await admin.PostAsJsonAsync($"/api/skills/{skills["Open data"]}/merge", new { intoId = skills["Öppna data"] }));
        var page = await Read(await admin.GetAsync($"/api/assignments/{id}/page"));
        Assert.Equal([("Öppna data", true)], Needs(page.GetProperty("skills")));

        var export = await Read(await admin.GetAsync("/api/export/dataset.json"));
        var asg = export.GetProperty("assignments").EnumerateArray().First(a => a.GetProperty("name").GetString() == "API för öppna data");
        var need = Assert.Single(asg.GetProperty("skills").EnumerateArray());
        Assert.Equal("Öppna data", need.GetProperty("name").GetString());
        Assert.True(need.GetProperty("required").GetBoolean());
    }
}
