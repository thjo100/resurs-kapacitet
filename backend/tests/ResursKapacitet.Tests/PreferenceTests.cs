using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Visningsval (sortering, gruppering m.m.) som sparas på kontot (v1.13).</summary>
public class PreferenceTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private async Task<HttpClient> Login(string user, string password)
    {
        var c = Client();
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = user, password })).EnsureSuccessStatusCode();
        return c;
    }

    private static async Task<JsonElement> Me(HttpClient c) => await c.GetFromJsonAsync<JsonElement>("/api/auth/me");

    [Fact]
    public async Task Valen_sparas_på_kontot_och_följer_med_till_en_annan_webbläsare()
    {
        var c = await Login("kalle", "kalle");
        Assert.Equal(0, (await Me(c)).GetProperty("preferences").EnumerateObject().Count());

        var res = await c.PutAsJsonAsync("/api/auth/preferences", new Dictionary<string, object>
        {
            ["uppdrag.sortering"] = "namn",
            ["applikationer.kolumner"] = new { hidden = new[] { "devops" }, shown = Array.Empty<string>() },
        });
        res.EnsureSuccessStatusCode();
        Assert.Equal("namn", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("uppdrag.sortering").GetString());

        // En annan webbläsare: samma konto, ny inloggning.
        var other = await Login("kalle", "kalle");
        var prefs = (await Me(other)).GetProperty("preferences");
        Assert.Equal("namn", prefs.GetProperty("uppdrag.sortering").GetString());
        Assert.Equal("devops", prefs.GetProperty("applikationer.kolumner").GetProperty("hidden")[0].GetString());

        // Bara valen som skickas ändras. null tar bort ett val.
        (await other.PutAsJsonAsync("/api/auth/preferences", new Dictionary<string, object?>
        {
            ["uppdrag.sortering"] = null,
            ["utvecklare.sortering"] = "ledig",
        })).EnsureSuccessStatusCode();
        prefs = (await Me(c)).GetProperty("preferences");
        Assert.False(prefs.TryGetProperty("uppdrag.sortering", out _));
        Assert.Equal("ledig", prefs.GetProperty("utvecklare.sortering").GetString());
        Assert.True(prefs.TryGetProperty("applikationer.kolumner", out _));

        // Valen är personliga: andra konton påverkas inte.
        var planner = await Login("planerare", "planerare");
        Assert.False((await Me(planner)).GetProperty("preferences").TryGetProperty("utvecklare.sortering", out _));
    }

    [Fact]
    public async Task Kräver_inloggning()
    {
        var anon = Client();
        var res = await anon.PutAsJsonAsync("/api/auth/preferences", new Dictionary<string, string> { ["uppdrag.sortering"] = "namn" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Ogiltiga_val_avvisas()
    {
        var c = await Login("planerare", "planerare");
        var badKey = await c.PutAsJsonAsync("/api/auth/preferences", new Dictionary<string, string> { ["Fel Nyckel!"] = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, badKey.StatusCode);

        var many = Enumerable.Range(0, UserPreferences.MaxKeys + 1).ToDictionary(i => $"val.{i}", i => "x");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/auth/preferences", many)).StatusCode);

        var big = new Dictionary<string, string> { ["stort.val"] = new string('x', UserPreferences.MaxLength) };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/auth/preferences", big)).StatusCode);

        // Inget av det sparades.
        Assert.Equal(0, (await Me(c)).GetProperty("preferences").EnumerateObject().Count());
    }

    [Fact]
    public async Task Ändringsloggen_påverkas_inte()
    {
        var c = await Login("admin", "hemligt1");
        var before = await c.GetFromJsonAsync<JsonElement>("/api/changes/latest");
        (await c.PutAsJsonAsync("/api/auth/preferences", new Dictionary<string, string> { ["planering.visa"] = "percent" }))
            .EnsureSuccessStatusCode();
        var after = await c.GetFromJsonAsync<JsonElement>("/api/changes/latest");
        Assert.Equal(before.GetProperty("id").GetInt32(), after.GetProperty("id").GetInt32());
    }

    [Fact]
    public void Trasig_json_ger_inga_val()
    {
        Assert.Empty(UserPreferences.Parse("inte json"));
        Assert.Empty(UserPreferences.Parse(null));
        var (merged, error) = UserPreferences.Merge("[1,2]", new Dictionary<string, JsonElement>
        {
            ["a"] = JsonDocument.Parse("\"b\"").RootElement,
        });
        Assert.Null(error);
        Assert.Equal("b", merged!["a"].GetString());
    }
}
