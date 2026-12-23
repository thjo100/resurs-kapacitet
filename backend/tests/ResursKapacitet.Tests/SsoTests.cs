using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>Appen med SSO påslaget. Hemligheten läses från en fil, som på servern (/run/secrets).</summary>
public class SsoApiFactory : ApiFactory
{
    public const string Secret = "superhemlig-klienthemlighet";
    public string SecretsDir { get; } = Path.Combine(Path.GetTempPath(), "rk-secrets-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        Directory.CreateDirectory(SecretsDir);
        File.WriteAllText(Path.Combine(SecretsDir, "Oidc__ClientSecret"), Secret);
        builder.UseSetting("SECRETS_DIR", SecretsDir);
        builder.UseSetting("Oidc:Authority", "https://idp.example.test/api/oidc");
        builder.UseSetting("Oidc:ClientId", "resurs-kapacitet");
        builder.UseSetting("Oidc:ButtonText", "Logga in med jobbkontot");
        builder.UseSetting("Oidc:Groups:Admin", "resurs-admin");
        builder.UseSetting("Oidc:Groups:Planerare", "resurs-planerare");
        builder.ConfigureServices(s => s.PostConfigure<OpenIdConnectOptions>(Sso.Scheme, o =>
        {
            // Ingen riktig leverantör i testerna: discovery-dokumentet sätts direkt.
            o.Configuration = new OpenIdConnectConfiguration
            {
                Issuer = "https://idp.example.test/api/oidc",
                AuthorizationEndpoint = "https://idp.example.test/api/oidc/authorize",
                TokenEndpoint = "https://idp.example.test/api/oidc/token",
            };
            o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(o.Configuration);
        }));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(SecretsDir, true); } catch { /* ignoreras */ }
    }
}

/// <summary>Inloggning med SSO via OpenID Connect (v1.26).</summary>
public class SsoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly SsoGroups Groups = new()
    {
        Admin = "resurs-admin", Planerare = "resurs-planerare", Teammedlem = "resurs-team", Lasare = "resurs-lasare",
        Utbildningssamordnare = "resurs-utbildning",
    };

    private static HttpClient? admin;

    private async Task<HttpClient> Admin()
    {
        if (admin is not null) return admin;
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "hemligt1" })).EnsureSuccessStatusCode();
        return admin = c;
    }

    private static async Task<JsonElement> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> f)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static SsoIdentity Person(string email, bool verified = true, params string[] groups) =>
        new("sub-" + Guid.NewGuid().ToString("N"), email, verified, null, "Anna Andersson", groups);

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "resurs-lasare" }, UserRole.Lasare)]
    [InlineData(new[] { "resurs-team" }, UserRole.Teammedlem)]
    [InlineData(new[] { "resurs-team", "RESURS-ADMIN", "resurs-planerare" }, UserRole.Admin)]
    [InlineData(new[] { "resurs-planerare", "annat" }, UserRole.Planerare)]
    [InlineData(new[] { "resurs-utbildning" }, null)]
    public void Hogsta_gruppen_ger_rollen(string[] groups, UserRole? expected)
    {
        var (role, group, _) = Sso.RoleFromGroups(groups, Groups);
        Assert.Equal(expected, role);
        Assert.Equal(expected is null, group is null);
    }

    [Fact]
    public void Utan_grupp_for_lasare_far_alla_lasare_och_tillaggsrollen_kommer_fran_gruppen()
    {
        var g = new SsoGroups { Admin = "resurs-admin", Utbildningssamordnare = "resurs-utbildning" };
        var (role, group, extra) = Sso.RoleFromGroups(["resurs-utbildning"], g);
        Assert.Equal(UserRole.Lasare, role);
        Assert.Null(group);
        Assert.Equal([Roles.Utbildningssamordnare], extra);
        Assert.Empty(Sso.RoleFromGroups(["resurs-admin"], g).ExtraRoles);
    }

    [Fact]
    public void Identiteten_lases_fran_claims()
    {
        var p = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", "abc"), new Claim("email", "Anna@Example.SE"), new Claim("email_verified", "True"),
            new Claim("name", "Anna A"), new Claim("groups", "a"), new Claim("groups", "b"), new Claim("groups", "A"),
        ], "test"));
        var id = SsoIdentity.From(p, "groups")!;
        Assert.Equal("abc", id.Subject);
        Assert.Equal("anna@example.se", id.Email);
        Assert.True(id.EmailVerified);
        Assert.Equal(["a", "b"], id.Groups);
        Assert.Null(SsoIdentity.From(new ClaimsPrincipal(new ClaimsIdentity([new Claim("email", "x@y.se")])), "groups"));
    }

    [Fact]
    public async Task Nytt_konto_far_rollen_fran_gruppen_en_gang()
    {
        var id = Person("ny.planerare@example.se", true, "resurs-planerare");
        var first = await WithDb(db => Sso.SignInAsync(db, id, Groups));
        Assert.NotNull(first.User);
        Assert.Equal(UserRole.Planerare, first.User!.Role);
        Assert.Equal("resurs-planerare", first.User.SsoRoleGroup);
        Assert.Equal("", first.User.PasswordHash);
        Assert.Equal("ny.planerare@example.se", first.User.UserName);

        // Admin ändrar rollen i appen. Grupperna läses inte om vid nästa inloggning.
        await WithDb(async db =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == first.User.Id);
            u.Role = UserRole.Lasare;
            return await db.SaveChangesAsync();
        });
        var again = await WithDb(db => Sso.SignInAsync(db, id with { Groups = ["resurs-admin"] }, Groups));
        Assert.Equal(first.User.Id, again.User!.Id);
        Assert.Equal(UserRole.Lasare, again.User.Role);
    }

    [Fact]
    public async Task Utan_grupp_blir_det_ingen_atkomst_och_inget_konto()
    {
        var res = await WithDb(db => Sso.SignInAsync(db, Person("utan.grupp@example.se", true, "annat"), Groups));
        Assert.Null(res.User);
        Assert.Equal(SsoResult.NoAccess, res.Error);
        Assert.False(await WithDb(db => db.Users.AnyAsync(u => u.UserName == "utan.grupp@example.se")));
    }

    [Fact]
    public async Task Befintligt_konto_kopplas_bara_med_verifierad_epost()
    {
        var existing = await WithDb(async db =>
        {
            var u = new User { UserName = "bo.befintlig@example.se", DisplayName = "Bo", Role = UserRole.Planerare, PasswordHash = "x" };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });

        // Overifierad e-post kopplas inte: personen saknar grupp och kommer inte in.
        var unverified = await WithDb(db => Sso.SignInAsync(db, Person("bo.befintlig@example.se", false), Groups));
        Assert.Null(unverified.User);

        var id = Person("Bo.Befintlig@example.se", true);
        var linked = await WithDb(db => Sso.SignInAsync(db, id with { Email = "bo.befintlig@example.se" }, Groups));
        Assert.Equal(existing, linked.User!.Id);
        Assert.Equal(UserRole.Planerare, linked.User.Role);
        Assert.Equal(id.Subject, linked.User.ExternalSubject);
    }

    [Fact]
    public async Task Inaktivt_konto_kommer_inte_in()
    {
        var id = Person("inaktiv@example.se", true, "resurs-lasare");
        var created = await WithDb(db => Sso.SignInAsync(db, id, Groups));
        await WithDb(async db =>
        {
            (await db.Users.FirstAsync(u => u.Id == created.User!.Id)).IsActive = false;
            return await db.SaveChangesAsync();
        });
        var res = await WithDb(db => Sso.SignInAsync(db, id, Groups));
        Assert.Null(res.User);
        Assert.Equal(SsoResult.Inactive, res.Error);
    }

    [Fact]
    public async Task Ihopkoppling_flyttar_chefsvalet_till_det_befintliga_kontot()
    {
        // v1.39.1: personer som hade SSO-kontot som chef ska inte peka kvar på ett inaktivt konto.
        var c = await Admin();
        var old = await Read(await c.PostAsJsonAsync("/api/users", new
        {
            userName = "doris.chef", displayName = "Doris", role = "Lasare", password = "lösenord1", extraRoles = new[] { "Funktionschef" },
        }));
        var oldId = old.GetProperty("id").GetInt32();
        var id = Person("doris.d@example.se", true, "resurs-lasare");
        var sso = (await WithDb(db => Sso.SignInAsync(db, id, Groups))).User!;
        await WithDb(async db =>
        {
            var kalle = await db.Resources.FirstAsync(r => r.Slug == "kalle-anka");
            kalle.ManagerUserId = sso.Id;
            return await db.SaveChangesAsync();
        });

        await Read(await c.PostAsJsonAsync($"/api/users/{oldId}/sso-link", new { ssoUserId = sso.Id }));

        var manager = await Read(await c.GetAsync("/api/people/kalle-anka/manager"));
        Assert.Equal(oldId, manager.GetProperty("managerUserId").GetInt32());
        Assert.True(manager.GetProperty("managerActive").GetBoolean());
    }

    [Fact]
    public async Task Admin_kopplar_ihop_ett_befintligt_konto_med_ett_sso_konto()
    {
        var c = await Admin();
        var old = await Read(await c.PostAsJsonAsync("/api/users", new
        {
            userName = "cecilia", displayName = "Cecilia", role = "Planerare", password = "lösenord1",
        }));
        var oldId = old.GetProperty("id").GetInt32();
        var id = Person("cecilia.c@example.se", true, "resurs-lasare");
        var sso = (await WithDb(db => Sso.SignInAsync(db, id, Groups))).User!;

        // Ett konto utan SSO går inte att koppla ihop med.
        var wrong = await c.PostAsJsonAsync($"/api/users/{sso.Id}/sso-link", new { ssoUserId = oldId });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var linked = await Read(await c.PostAsJsonAsync($"/api/users/{oldId}/sso-link", new { ssoUserId = sso.Id }));
        Assert.True(linked.GetProperty("sso").GetBoolean());
        Assert.Equal("cecilia.c@example.se", linked.GetProperty("email").GetString());
        Assert.Equal("Planerare", linked.GetProperty("role").GetString());

        var users = await Read(await c.GetAsync("/api/users"));
        var merged = users.EnumerateArray().First(u => u.GetProperty("id").GetInt32() == sso.Id);
        Assert.False(merged.GetProperty("isActive").GetBoolean());
        Assert.Equal(oldId, merged.GetProperty("mergedIntoUserId").GetInt32());

        // Nästa SSO-inloggning hamnar i det gamla kontot.
        var next = await WithDb(db => Sso.SignInAsync(db, id, Groups));
        Assert.Equal(oldId, next.User!.Id);

        var changes = await Read(await c.GetAsync("/api/changes?take=1"));
        Assert.Contains("kopplades ihop med kontot cecilia", changes[0].GetProperty("summary").GetString());

        // Två SSO-konton går inte att koppla ihop.
        var other = (await WithDb(db => Sso.SignInAsync(db, Person("annan@example.se", true, "resurs-lasare"), Groups))).User!;
        Assert.Equal(HttpStatusCode.BadRequest,
            (await c.PostAsJsonAsync($"/api/users/{oldId}/sso-link", new { ssoUserId = other.Id })).StatusCode);

        // Koppla bort: går för kontot med lösenord, inte för kontot utan.
        var unlinked = await Read(await c.DeleteAsync($"/api/users/{oldId}/sso-link"));
        Assert.False(unlinked.GetProperty("sso").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.DeleteAsync($"/api/users/{other.Id}/sso-link")).StatusCode);
    }

    [Fact]
    public async Task Utan_installningar_ar_sso_avstangt()
    {
        var c = factory.CreateClient();
        var config = await Read(await c.GetAsync("/api/auth/config"));
        Assert.False(config.GetProperty("sso").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/auth/sso")).StatusCode);

        var info = await Read(await (await Admin()).GetAsync("/api/admin/sso"));
        Assert.False(info.GetProperty("enabled").GetBoolean());
        Assert.False(info.GetProperty("secretSet").GetBoolean());
    }

    [Fact]
    public async Task Konto_utan_losenord_kan_inte_logga_in_med_losenord()
    {
        await WithDb(db => Sso.SignInAsync(db, Person("bara.sso@example.se", true, "resurs-lasare"), Groups));
        var c = factory.CreateClient();
        var res = await c.PostAsJsonAsync("/api/auth/login", new { userName = "bara.sso@example.se", password = "" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }
}

public class SsoEnabledTests(SsoApiFactory factory) : IClassFixture<SsoApiFactory>
{
    [Fact]
    public async Task Inloggningssidan_far_knappen()
    {
        var c = factory.CreateClient();
        var config = await c.GetFromJsonAsync<JsonElement>("/api/auth/config");
        Assert.True(config.GetProperty("sso").GetBoolean());
        Assert.Equal("Logga in med jobbkontot", config.GetProperty("ssoButton").GetString());
    }

    [Fact]
    public async Task Inloggningen_skickas_till_leverantoren_med_pkce()
    {
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var res = await c.GetAsync("/api/auth/sso?till=/planering");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var location = res.Headers.Location!.ToString();
        Assert.StartsWith("https://idp.example.test/api/oidc/authorize?", location);
        Assert.Contains("client_id=resurs-kapacitet", location);
        Assert.Contains("response_type=code", location);
        Assert.Contains("code_challenge_method=S256", location);
        Assert.Contains("groups", location);
        Assert.Contains("signin-oidc", location);
        Assert.DoesNotContain(SsoApiFactory.Secret, location);
    }

    [Fact]
    public async Task Hemligheten_visas_aldrig()
    {
        var c = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await c.PostAsJsonAsync("/api/auth/login", new { userName = "admin", password = "hemligt1" })).EnsureSuccessStatusCode();
        var body = await c.GetStringAsync("/api/admin/sso");
        Assert.DoesNotContain(SsoApiFactory.Secret, body);
        var info = JsonDocument.Parse(body).RootElement;
        Assert.True(info.GetProperty("enabled").GetBoolean());
        Assert.True(info.GetProperty("secretSet").GetBoolean());
        Assert.EndsWith("/signin-oidc", info.GetProperty("redirectUri").GetString());
    }

    [Theory]
    [InlineData("/planering", "/planering")]
    [InlineData("//evil.example", "/")]
    [InlineData("https://evil.example", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData(null, "/")]
    public void Bara_adresser_inom_appen(string? url, string expected) => Assert.Equal(expected, SsoLogin.SafeReturnUrl(url));
}
