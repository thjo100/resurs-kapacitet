using System.Net;
using System.Text.Json;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Matchningen av önskemål mot ett uppdrag (v1.22). Samma fall finns i frontend/src/utils/wishes.test.js.</summary>
public class WishMatchTests
{
    private static readonly ApplicationField Ramverk = new() { Id = 1, Name = "Ramverk", SortOrder = 1 };
    private static readonly ApplicationField Js = new() { Id = 2, Name = "JS-ramverk", SortOrder = 2 };
    private static readonly ApplicationField Node = new() { Id = 3, Name = "Node-version", SortOrder = 3 };
    private static readonly ApplicationField Container = new() { Id = 4, Name = "Container", SortOrder = 4 };
    private static readonly ApplicationField Docs = new() { Id = 5, Name = "Dokumentation", Type = ApplicationFieldType.Lank, SortOrder = 5 };

    private static Application App(int id, string name, params (ApplicationField Field, string Value)[] values) => new()
    {
        Id = id, Name = name,
        FieldValues = values.Select(v => new ApplicationFieldValue { Field = v.Field, FieldId = v.Field.Id, Value = v.Value }).ToList(),
    };

    private static readonly Wishes.Target Target = Wishes.TargetFor(new Assignment { Name = "Byt CMS på webben" },
    [
        App(10, "Ärendehantering", (Ramverk, ".NET 10"), (Js, "Vue 3"), (Node, "22"), (Container, "Ja"),
            (Docs, "https://wiki/arende")),
        App(11, "Intranät", (Js, "React 18"), (Container, "Nej")),
    ]);

    private static readonly Wishes.Lookup Lookup = new(
        [
            new Skill { Id = 1, Name = "Vue", Aliases = [new SkillAlias { Name = "Vue.js" }] },
            new Skill { Id = 2, Name = "Kubernetes", Aliases = [new SkillAlias { Name = "Container" }] },
            new Skill { Id = 3, Name = "React" },
        ],
        new Dictionary<int, List<int>> { [100] = [3] },
        new Dictionary<int, string> { [100] = "Frontend/klient" });

    private static string? Match(string text, int? skillId = null, int? nodeId = null, int? appId = null,
        CompetencyWishKind kind = CompetencyWishKind.Mer) =>
        Wishes.Match(new CompetencyPlanWish { Kind = kind, Text = text, SkillId = skillId, NodeId = nodeId, ApplicationId = appId },
            Target, Lookup);

    [Theory]
    [InlineData("Vue", "Vue 3 i Ärendehantering")]
    [InlineData("vue", "Vue 3 i Ärendehantering")]
    [InlineData(".NET", ".NET 10 i Ärendehantering")]
    [InlineData("net 10", ".NET 10 i Ärendehantering")]
    [InlineData("Node", "Node-version 22 i Ärendehantering")]
    [InlineData("Container", "Container i Ärendehantering")]
    [InlineData("CMS", "uppdragets namn")]
    [InlineData("Ärendehantering", "Ärendehantering")]
    [InlineData("React", "React 18 i Intranät")]
    [InlineData("Java", null)]
    [InlineData("Vue 2", null)]
    [InlineData("Ja", null)]
    [InlineData("https", null)]
    public void Märket_matchar_applikationer_teknik_och_namnet(string text, string? expected) =>
        Assert.Equal(expected, Match(text));

    [Fact]
    public void Kompetenser_räknas_med_sina_andra_stavningar_och_områden_med_sina_kopplade_kompetenser()
    {
        // Vue.js är en annan stavning av Vue, som finns i Vue 3.
        Assert.Equal("Vue 3 i Ärendehantering", Match("Vue.js"));
        Assert.Equal("Vue 3 i Ärendehantering", Match("Något annat", skillId: 1));
        // Kubernetes har stavningen Container.
        Assert.Equal("Container i Ärendehantering", Match("Kubernetes"));
        // Området Frontend/klient är kopplat till React.
        Assert.Equal("React 18 i Intranät", Match("Frontend/klient", nodeId: 100));
    }

    [Fact]
    public void Applikationen_matchar_på_id_och_Hålla_kurs_räknas_inte()
    {
        Assert.Equal("Intranät", Match("Gamla namnet", appId: 11));
        Assert.Null(Match("Gamla namnet", appId: 99));
        var wishes = new[]
        {
            new CompetencyPlanWish { Kind = CompetencyWishKind.Mer, Text = "Vue" },
            new CompetencyPlanWish { Kind = CompetencyWishKind.ByggaUpp, Text = "React" },
            new CompetencyPlanWish { Kind = CompetencyWishKind.VillInte, Text = "CMS" },
            new CompetencyPlanWish { Kind = CompetencyWishKind.HallaKurs, Text = "Vue" },
            new CompetencyPlanWish { Kind = CompetencyWishKind.Mindre, Text = "Java" },
        };
        var matches = Wishes.Matches(wishes, Target, Lookup);
        Assert.Equal(["Vue", "React", "CMS"], matches.Select(m => m.Text).ToList());
        Assert.Equal(1, Wishes.Score(matches));
    }
}

/// <summary>GET /api/people/wishes med demodatan: behörighet, team och matchningen mot ett uppdrag.</summary>
public class WishApiTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static JsonElement Person(JsonElement dto, string name) =>
        dto.GetProperty("people").EnumerateArray().First(p => p.GetProperty("name").GetString() == name);

    private async Task<int> AssignmentId(HttpClient c, string name) =>
        (await Read(await c.GetAsync("/api/assignments"))).EnumerateArray()
            .First(a => a.GetProperty("name").GetString() == name).GetProperty("id").GetInt32();

    [Fact]
    public async Task Bara_planerare_och_admin_ser_önskemålen()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Anon().GetAsync("/api/people/wishes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Kalle()).GetAsync("/api/people/wishes")).StatusCode);
        var reader = await User("lars.lasare", "Lasare");
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/people/wishes")).StatusCode);
        // En samordnare utan grundrollen Planerare ser önskemålen i planerna, inte här.
        var coordinator = await User("sara.samordnare", "Lasare", extra: [Roles.Utbildningssamordnare]);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.GetAsync("/api/people/wishes")).StatusCode);

        var dto = await Read(await (await User("pelle.planerare", "Planerare")).GetAsync("/api/people/wishes"));
        var kalle = Person(dto, "Kalle Anka");
        Assert.StartsWith("Kompetensplan ", kalle.GetProperty("periodName").GetString());
        Assert.Contains(kalle.GetProperty("wishes").EnumerateArray(),
            w => w.GetProperty("kind").GetString() == "VillInte" && w.GetProperty("text").GetString() == "CMS");
        Assert.Empty(kalle.GetProperty("matches").EnumerateArray());
        // Admin ser också önskemålen, och personer utan plan är inte med.
        var admin = await Read(await (await Admin()).GetAsync("/api/people/wishes"));
        Assert.Equal(["Anna Svensson", "Kalle Anka", "Lisa Berg"],
            admin.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList());
    }

    [Fact]
    public async Task Teamet_och_matchningen_mot_ett_uppdrag()
    {
        var admin = await Admin();
        var team1 = (await Read(await admin.GetAsync("/api/teams"))).EnumerateArray()
            .First(t => t.GetProperty("name").GetString() == "Team 1").GetProperty("id").GetInt32();
        var inTeam = await Read(await admin.GetAsync($"/api/people/wishes?team={team1}"));
        Assert.Equal(["Anna Svensson", "Kalle Anka"],
            inTeam.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ToList());

        // UppdragX gäller Ärendehantering, som har .NET 10 och Vue 3.
        var x = await AssignmentId(admin, "UppdragX");
        var dto = await Read(await admin.GetAsync($"/api/people/wishes?assignment={x}"));
        Assert.Equal(x, dto.GetProperty("assignmentId").GetInt32());
        // Kalle vill göra mer Vue och mer i området Ramverk, som är kopplat till Vue i katalogen.
        var kalle = Person(dto, "Kalle Anka").GetProperty("matches").EnumerateArray().ToList();
        Assert.Equal(["Vue", "Ramverk"], kalle.Select(m => m.GetProperty("text").GetString()).ToList());
        Assert.All(kalle, m => Assert.Equal("Mer", m.GetProperty("kind").GetString()));
        Assert.Equal("Vue 3 i Ärendehantering", kalle[0].GetProperty("on").GetString());
        var anna = Assert.Single(Person(dto, "Anna Svensson").GetProperty("matches").EnumerateArray());
        Assert.Equal("Mindre", anna.GetProperty("kind").GetString());
        Assert.Equal(".NET 10 i Ärendehantering", anna.GetProperty("on").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/people/wishes?assignment=999999")).StatusCode);
    }
}
