using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResursKapacitet.Tests;

/// <summary>Demon med frånvaro, chef och teamledare (v1.41.1), som de andra testerna stänger av.</summary>
public class ExtraDemoFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("SEED_DEMO_EXTRA", "true");
    }
}

public class DemoSeedTests(ExtraDemoFactory factory) : IClassFixture<ExtraDemoFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<HttpClient> Login(string userName, string password)
    {
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await c.PostAsJsonAsync("/api/auth/login", new { userName, password })).EnsureSuccessStatusCode();
        return c;
    }

    private static async Task<JsonElement> Get(HttpClient c, string url)
    {
        var res = await c.GetAsync(url);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static List<string> Names(JsonElement list) =>
        list.EnumerateArray().Select(a => a.GetProperty("resourceName").GetString()!).ToList();

    [Fact]
    public async Task Alla_frånvarotyper_och_statusar_finns()
    {
        var admin = await Login("admin", "hemligt1");
        var today = DateOnly.FromDateTime(DateTime.Today);
        var all = await Get(admin, $"/api/absences?from={today.AddDays(-400):yyyy-MM-dd}&to={today.AddDays(390):yyyy-MM-dd}");
        var kinds = all.EnumerateArray().Select(a => a.GetProperty("kind").GetString()).ToHashSet();
        foreach (var kind in new[] { "Semester", "Föräldraledig", "Tjänstledig", "Utbildning / kurs", "Annan frånvaro" })
            Assert.Contains(kind, kinds);
        var statuses = all.EnumerateArray().Select(a => a.GetProperty("status").GetString()).ToHashSet();
        Assert.Contains("Godkand", statuses);
        Assert.Contains("Vantar", statuses);

        // Kalles avslag (Annan frånvaro) syns för honom själv.
        var kalle = await Login("kalle", "kalle");
        var inbox = await Get(kalle, "/api/absences/inbox");
        Assert.Contains(inbox.GetProperty("mine").EnumerateArray(),
            a => a.GetProperty("status").GetString() == "InteGodkand" && a.GetProperty("kind").GetString() == "Annan frånvaro");
    }

    [Fact]
    public async Task Teamledaren_och_chefen_har_något_att_godkänna()
    {
        var anna = await Get(await Login("anna", "anna"), "/api/absences/inbox");
        Assert.Equal(["Erik Lindqvist"], Names(anna.GetProperty("toApprove")));

        var chef = await Get(await Login("chef", "chef"), "/api/absences/inbox");
        var names = Names(chef.GetProperty("toApprove"));
        Assert.Contains("Sara Nilsson", names);
        Assert.Contains("Joe Doe", names);
        Assert.Contains("Johan Ek", names);
        // Eriks kurs väntar på teamledaren först.
        Assert.DoesNotContain("Erik Lindqvist", names);
        Assert.NotEmpty(chef.GetProperty("notices").EnumerateArray());
    }

    [Fact]
    public async Task En_kollega_ser_bara_Ledig_och_inte_en_Slutar_som_inte_är_berättad()
    {
        var kalle = await Login("kalle", "kalle");
        var today = DateOnly.FromDateTime(DateTime.Today);
        var list = await Get(kalle, $"/api/absences?from={today.AddDays(-400):yyyy-MM-dd}&to={today.AddDays(390):yyyy-MM-dd}");
        foreach (var a in list.EnumerateArray())
        {
            var own = a.GetProperty("resourceName").GetString() == "Kalle Anka";
            Assert.Equal(own, a.GetProperty("details").GetBoolean());
            if (!own) Assert.Equal(JsonValueKind.Null, a.GetProperty("kind").ValueKind);
        }

        var day = await Get(kalle, "/api/day-absences");
        Assert.Equal(2, day.GetProperty("items").GetArrayLength());

        Assert.Empty((await Get(kalle, "/api/checklists/person/erik-lindqvist")).GetProperty("checklists").EnumerateArray());
        var chef = await Get(await Login("chef", "chef"), "/api/checklists/person/erik-lindqvist");
        Assert.Single(chef.GetProperty("checklists").EnumerateArray());
    }
}
