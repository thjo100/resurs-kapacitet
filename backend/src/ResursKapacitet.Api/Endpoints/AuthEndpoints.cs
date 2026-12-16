using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record LoginRequest(string UserName, string Password);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>ExtraRoles: tilläggsrollerna ovanpå grundrollen, t.ex. ["Utbildningssamordnare"] (v1.18).</summary>
public record MeDto(int Id, string UserName, string DisplayName, UserRole Role, bool MustChangePassword,
    int? ResourceId = null, string? ResourceSlug = null, long? PhotoVersion = null,
    Dictionary<string, JsonElement>? Preferences = null, List<string>? ExtraRoles = null,
    bool ViaSso = false, bool HasPassword = true)
{
    /// <summary>ViaSso: inloggad med SSO (v1.26). HasPassword: kontot har ett lösenord (annars döljs Byt lösenord).</summary>
    public static MeDto From(User u, long? photoVersion = null) => new(u.Id, u.UserName, u.DisplayName, u.Role,
        u.MustChangePassword, u.ResourceId, u.Resource?.Slug, photoVersion, UserPreferences.Parse(u.Preferences),
        Roles.ParseExtra(u.ExtraRoles), false, !string.IsNullOrEmpty(u.PasswordHash));

    /// <summary>Med profilbildens version, så att toppmenyn kan visa bilden för den som har en kopplad resurs.</summary>
    public static async Task<MeDto> FromAsync(AppDbContext db, User u)
    {
        if (u.ResourceId is not { } rid) return From(u);
        var updated = await db.ProfilePhotos.AsNoTracking().Where(p => p.ResourceId == rid)
            .Select(p => (DateTime?)p.UpdatedAt).FirstOrDefaultAsync();
        return From(u, updated is { } d ? PersonPages.PhotoVersion(d) : null);
    }
}

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth");

        g.MapPost("/login", async (LoginRequest req, AppDbContext db, HttpContext http, SecurityAlerts alerts, SsoOptions sso) =>
        {
            var userName = (req.UserName ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.Include(u => u.Resource).FirstOrDefaultAsync(u => u.UserName == userName && u.IsActive);
            if (user is null || !Passwords.Verify(user, req.Password ?? ""))
            {
                // Säkerhetslarm (v1.28): fem misslyckade inloggningar på 15 minuter på en deltagares konto.
                if (user is not null && SecurityAlerts.RecordFailure(user.Id, DateTime.UtcNow) &&
                    await ConversationAccess.IsParticipantAsync(db, user.Id))
                {
                    var ip = http.Connection.RemoteIpAddress?.ToString();
                    var detail = $"{SecurityAlerts.FailureLimit} misslyckade inloggningar på {SecurityAlerts.FailureWindow.TotalMinutes:0} minuter " +
                                 $"på kontot för {user.DisplayName} ({user.UserName}), senast från {ip ?? "okänd adress"}.";
                    await alerts.RaiseAsync(new SecurityAlert
                    {
                        Kind = SecurityAlerts.FailedLogins, Severity = SecurityAlertSeverity.Medel, SubjectUserId = user.Id,
                        SubjectResourceId = user.ResourceId, Detail = detail, AdminDetail = detail, AuthMethod = "Lösenord", RemoteAddress = ip,
                    });
                }
                return Results.Problem("Fel användarnamn eller lösenord.", statusCode: 401);
            }
            SecurityAlerts.ResetFailures(user.Id);
            // Lösenord i stället för SSO på ett konto som brukar logga in med SSO, när samtal kräver SSO.
            if (sso.Enabled && user.ExternalSubject is not null && await ConversationAccess.IsParticipantAsync(db, user.Id))
            {
                var detail = $"{user.DisplayName} ({user.UserName}) loggade in med lösenord, fast kontot brukar logga in med SSO. " +
                             "Medarbetarsamtal öppnas inte med en sådan inloggning.";
                await alerts.RaiseAsync(new SecurityAlert
                {
                    Kind = SecurityAlerts.PasswordInsteadOfSso, Severity = SecurityAlertSeverity.Medel, ActorUserId = user.Id,
                    ActorName = user.DisplayName, SubjectUserId = user.Id, SubjectResourceId = user.ResourceId, Detail = detail,
                    AdminDetail = detail, AuthMethod = "Lösenord", RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
                });
            }

            user.LastLoginAt = DateTime.UtcNow;
            await db.SaveChangesAsync();

            // En Role-claim per roll: grundrollen och varje tilläggsroll.
            await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Roles.Principal(user),
                new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(await MeDto.FromAsync(db, user));
        }).RequireRateLimiting("login");

        g.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        g.MapGet("/me", async (ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (principal.UserId() is not { } id) return Results.Ok((MeDto?)null);
            var user = await db.Users.AsNoTracking().Include(u => u.Resource).FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
            return Results.Ok(user is null ? null : await MeDto.FromAsync(db, user) with
            {
                ViaSso = principal.HasClaim(c => c.Type == Sso.SsoClaim),
            });
        });

        // ---- SSO via OpenID Connect (v1.26) ----

        // Vad inloggningssidan ska visa.
        g.MapGet("/config", (SsoOptions sso) => Results.Ok(new
        {
            sso = sso.Enabled,
            ssoButton = sso.Enabled ? sso.Button : null,
            ssoSignOut = sso.Enabled && sso.SignOutAtProvider,
        }));

        // Startar inloggningen: skickar vidare till identitetsleverantören. till = sidan att gå till efteråt.
        // Når appen inte leverantören visas ett fel på inloggningssidan i stället för ett serverfel.
        g.MapGet("/sso", async (string? till, SsoOptions sso, HttpContext http, ILoggerFactory logs,
            Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions> oidc) =>
        {
            if (!sso.Enabled) return Results.NotFound();
            try
            {
                var o = oidc.Get(Sso.Scheme);
                if (o.Configuration is null && o.ConfigurationManager is { } cm) await cm.GetConfigurationAsync(http.RequestAborted);
            }
            catch (Exception ex)
            {
                logs.CreateLogger("Sso").LogWarning(ex, "Kunde inte hämta leverantörens inställningar från {Authority}", sso.Authority);
                return Results.Redirect("/logga-in?sso=fel");
            }
            return Results.Challenge(new AuthenticationProperties { RedirectUri = SsoLogin.SafeReturnUrl(till) }, [Sso.Scheme]);
        });

        // Loggar ut ur appen och, om inloggningen gjordes med SSO, även hos identitetsleverantören.
        g.MapGet("/sso/logout", async (HttpContext http, SsoOptions sso,
            Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions> oidc,
            ILoggerFactory logs) =>
        {
            var viaSso = http.User.HasClaim(c => c.Type == Sso.SsoClaim);
            if (sso.Enabled && sso.SignOutAtProvider && viaSso)
            {
                try
                {
                    var o = oidc.Get(Sso.Scheme);
                    var conf = await o.ConfigurationManager!.GetConfigurationAsync(http.RequestAborted);
                    if (!string.IsNullOrEmpty(conf.EndSessionEndpoint))
                    {
                        // Leverantören får id-token från kakan, så kakan tas bort efteråt i samma svar.
                        await http.SignOutAsync(Sso.Scheme, new AuthenticationProperties { RedirectUri = "/" });
                        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return Results.Empty;
                    }
                }
                catch (Exception ex)
                {
                    logs.CreateLogger("Sso").LogWarning(ex, "Kunde inte logga ut hos identitetsleverantören");
                }
            }
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/");
        });

        g.MapPost("/password", async (ChangePasswordRequest req, ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (principal.UserId() is not { } id) return Results.Unauthorized();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (user is null) return Results.Unauthorized();
            if (!Passwords.Verify(user, req.CurrentPassword ?? ""))
                return Results.Problem("Nuvarande lösenord stämmer inte.", statusCode: 400);
            if ((req.NewPassword ?? "").Length < 6)
                return Results.Problem("Lösenordet måste vara minst 6 tecken.", statusCode: 400);
            user.PasswordHash = Passwords.Hash(user, req.NewPassword!);
            user.MustChangePassword = false;
            db.Log(principal, "Användare", user.Id, "Ändrad", $"{user.DisplayName} bytte lösenord");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization();

        // Visningsval (sortering, gruppering m.m.) sparas på kontot. Bara valen som skickas ändras; null tar bort ett val.
        // Loggas inte i ändringsloggen: det är personliga val och inga ändringar i planeringen, och en ny rad
        // i loggen får andras webbläsare att ladda om planeringen.
        g.MapPut("/preferences", async (Dictionary<string, JsonElement>? changes, ClaimsPrincipal principal, AppDbContext db) =>
        {
            if (principal.UserId() is not { } id) return Results.Unauthorized();
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
            if (user is null) return Results.Unauthorized();
            var (prefs, error) = UserPreferences.Merge(user.Preferences, changes);
            if (prefs is null) return Results.Problem(error, statusCode: 400);
            user.Preferences = UserPreferences.Serialize(prefs);
            await db.SaveChangesAsync();
            return Results.Ok(prefs);
        }).RequireAuthorization();
    }
}
