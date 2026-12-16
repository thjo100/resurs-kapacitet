using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Tilläggsroller och Utbildningssamordnare (v1.18).</summary>
public class RoleTests(ApiFactory factory) : IClassFixture<ApiFactory>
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

    private static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private static async Task<JsonElement> Get(HttpClient c, string url) => await Read(await c.GetAsync(url));

    private static string[] Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToArray();

    private static async Task<string> LastChange(HttpClient admin) =>
        (await Get(admin, "/api/changes?take=1"))[0].GetProperty("summary").GetString()!;

    private static async Task<string> Detail(HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("detail").GetString() ?? "";

    private static User Account(UserRole role, string? extra) =>
        new() { Id = 1, UserName = "x", DisplayName = "X", Role = role, ExtraRoles = extra };

    [Fact]
    public void Inloggningen_ger_en_claim_per_roll()
    {
        var p = Roles.Principal(Account(UserRole.Planerare, "Utbildningssamordnare"));
        Assert.True(p.IsInRole("Planerare"));
        Assert.True(p.IsInRole("Utbildningssamordnare"));
        Assert.False(p.IsInRole("Admin"));
        Assert.Equal(2, p.FindAll(ClaimTypes.Role).Count());

        // Roller som den här versionen inte känner till (t.ex. från en nyare version) ger ingen claim.
        var q = Roles.Principal(Account(UserRole.Lasare, "Framtidsroll, utbildningssamordnare"));
        Assert.Equal(["Lasare", "Utbildningssamordnare"], q.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray());
        // Funktionschef (v1.28) ger en claim.
        var f = Roles.Principal(Account(UserRole.Lasare, "Funktionschef"));
        Assert.Equal(["Lasare", "Funktionschef"], f.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray());
    }

    [Theory]
    [InlineData(UserRole.Lasare, null, false)]
    [InlineData(UserRole.Teammedlem, null, false)]
    [InlineData(UserRole.Planerare, null, false)]
    [InlineData(UserRole.Admin, null, true)]
    [InlineData(UserRole.Lasare, "Utbildningssamordnare", true)]
    [InlineData(UserRole.Teammedlem, "Utbildningssamordnare", true)]
    [InlineData(UserRole.Planerare, "Utbildningssamordnare", true)]
    public async Task Policyerna_galler_samordnare_och_admin(UserRole role, string? extra, bool allowed)
    {
        var auth = factory.Services.GetRequiredService<IAuthorizationService>();
        var p = Roles.Principal(Account(role, extra));
        foreach (var policy in new[] { "Utbildning", "Kompetensmodell" })
            Assert.Equal(allowed, (await auth.AuthorizeAsync(p, policy)).Succeeded);
        // Tilläggsrollen ger inte rätt att planera eller administrera.
        Assert.Equal(role is UserRole.Planerare or UserRole.Admin, (await auth.AuthorizeAsync(p, "Planner")).Succeeded);
        Assert.Equal(role is UserRole.Admin, (await auth.AuthorizeAsync(p, "Admin")).Succeeded);
    }

    [Fact]
    public void Okanda_roller_i_kolumnen_behalls_nar_rollerna_sparas()
    {
        Assert.Equal("Utbildningssamordnare,Framtidsroll", Roles.SerializeExtra(["Utbildningssamordnare"], "Framtidsroll"));
        Assert.Equal("Framtidsroll", Roles.SerializeExtra([], "Utbildningssamordnare,Framtidsroll"));
        Assert.Null(Roles.SerializeExtra([], "Utbildningssamordnare"));
        Assert.Equal(["Utbildningssamordnare"], Roles.ValidateExtra([" utbildningssamordnare ", "Utbildningssamordnare", ""]).Roles);
    }

    [Fact]
    public async Task Admin_ger_och_tar_bort_tillaggsrollen_och_det_loggas()
    {
        var admin = await Admin();
        var created = await Read(await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "anna.svensson", displayName = "Anna Svensson", role = "Planerare", password = "hemligt",
            mustChangePassword = false, extraRoles = new[] { "utbildningssamordnare" },
        }));
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal(["Utbildningssamordnare"], Strings(created.GetProperty("extraRoles")));
        Assert.Equal("Användare Anna Svensson (Planerare + Utbildningssamordnare) skapades", await LastChange(admin));

        var anna = await Login("anna.svensson", "hemligt");
        var me = await Get(anna, "/api/auth/me");
        Assert.Equal("Planerare", me.GetProperty("role").GetString());
        Assert.Equal(["Utbildningssamordnare"], Strings(me.GetProperty("extraRoles")));

        // Utan extraRoles lämnas tilläggsrollerna orörda.
        var renamed = await Read(await admin.PutAsJsonAsync($"/api/users/{id}", new { userName = "anna.svensson", displayName = "Anna S" }));
        Assert.Equal(["Utbildningssamordnare"], Strings(renamed.GetProperty("extraRoles")));

        // En tom lista tar bort rollen. Tillsammans med en annan ändring blir det en rad.
        var removed = await Read(await admin.PutAsJsonAsync($"/api/users/{id}",
            new { userName = "anna.svensson", displayName = "Anna Svensson", extraRoles = Array.Empty<string>() }));
        Assert.Empty(Strings(removed.GetProperty("extraRoles")));
        Assert.Equal("Användare Anna Svensson ändrades: Namn: Anna S → Anna Svensson, har inte längre tilläggsrollen Utbildningssamordnare",
            await LastChange(admin));
        Assert.Empty(Strings((await Get(anna, "/api/auth/me")).GetProperty("extraRoles")));

        // Bara tilläggsrollen: en kort rad.
        await Read(await admin.PutAsJsonAsync($"/api/users/{id}",
            new { userName = "anna.svensson", displayName = "Anna Svensson", extraRoles = new[] { "Utbildningssamordnare" } }));
        Assert.Equal("Anna Svensson fick tilläggsrollen Utbildningssamordnare", await LastChange(admin));
        var listed = (await Get(admin, "/api/users")).EnumerateArray().First(u => u.GetProperty("id").GetInt32() == id);
        Assert.Equal(["Utbildningssamordnare"], Strings(listed.GetProperty("extraRoles")));
    }

    [Fact]
    public async Task Okand_tillaggsroll_stoppas_med_ett_tydligt_fel()
    {
        var admin = await Admin();
        var res = await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "olle.funk", displayName = "Olle", role = "Lasare", password = "hemligt", extraRoles = new[] { "Framtidsroll" },
        });
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Equal("Okänd tilläggsroll: Framtidsroll. Det går att ge Utbildningssamordnare, Funktionschef.", await Detail(res));

        var planner = (await Get(admin, "/api/users")).EnumerateArray().First(u => u.GetProperty("userName").GetString() == "planerare");
        var put = await admin.PutAsJsonAsync($"/api/users/{planner.GetProperty("id").GetInt32()}",
            new { userName = "planerare", displayName = "Pia Planerare", extraRoles = new[] { "Superadmin" } });
        Assert.Equal(HttpStatusCode.BadRequest, put.StatusCode);
        var after = (await Get(admin, "/api/users")).EnumerateArray().First(u => u.GetProperty("userName").GetString() == "planerare");
        Assert.Equal(["Utbildningssamordnare"], Strings(after.GetProperty("extraRoles"))); // demokontot är samordnare
    }

    [Fact]
    public async Task En_andrad_roll_galler_fran_nasta_anrop()
    {
        var admin = await Admin();
        var created = await Read(await admin.PostAsJsonAsync("/api/users", new
        {
            userName = "sara.nilsson", displayName = "Sara Nilsson", role = "Lasare", password = "hemligt", mustChangePassword = false,
        }));
        var id = created.GetProperty("id").GetInt32();
        var sara = await Login("sara.nilsson", "hemligt");
        Assert.Equal(HttpStatusCode.Forbidden, (await sara.GetAsync("/api/users")).StatusCode);

        await Read(await admin.PutAsJsonAsync($"/api/users/{id}", new { userName = "sara.nilsson", displayName = "Sara Nilsson", role = "Admin" }));
        await Get(sara, "/api/users");

        // Ett inaktiverat konto loggas ut direkt.
        await Read(await admin.PutAsJsonAsync($"/api/users/{id}", new { userName = "sara.nilsson", displayName = "Sara Nilsson", isActive = false }));
        var me = await (await sara.GetAsync("/api/auth/me")).Content.ReadAsStringAsync();
        Assert.True(me is "" or "null", me); // ingen inloggad
        Assert.Equal(HttpStatusCode.Unauthorized, (await sara.GetAsync("/api/users")).StatusCode);
    }
}
