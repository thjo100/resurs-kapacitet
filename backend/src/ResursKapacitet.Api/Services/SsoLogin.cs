using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// OpenID Connect-flödet (v1.26): Authorization Code med PKCE. Efter inloggningen hos identitetsleverantören byts
/// dess identitet mot appens eget konto (Sso.SignInAsync), och inloggningen sparas i samma kaka rk_auth som
/// lösenordsinloggningen. Resten av appen märker ingen skillnad.
/// </summary>
public static class SsoLogin
{
    public const string CallbackPath = "/signin-oidc";
    public const string SignedOutCallbackPath = "/signout-callback-oidc";
    private const string LoginPage = "/logga-in";

    /// <param name="development">Lokal utveckling: leverantören får nås över http (t.ex. en testleverantör på localhost).</param>
    public static AuthenticationBuilder AddSsoLogin(this AuthenticationBuilder auth, SsoOptions sso, bool development = false) =>
        auth.AddOpenIdConnect(Sso.Scheme, "SSO", o =>
        {
            o.RequireHttpsMetadata = !development;
            o.Authority = sso.Authority!.Trim().TrimEnd('/');
            o.ClientId = sso.ClientId!.Trim();
            o.ClientSecret = sso.ClientSecret!.Trim();
            o.ResponseType = OpenIdConnectResponseType.Code;
            // Query fungerar hos alla leverantörer (form_post stöds inte alltid).
            o.ResponseMode = OpenIdConnectResponseMode.Query;
            o.UsePkce = true;
            // Pushed Authorization Requests (.NET 9+) stängs av: vanlig omdirigering fungerar hos alla leverantörer.
            o.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
            o.Scope.Clear();
            foreach (var scope in new[] { "openid", "profile", "email", "groups" }) o.Scope.Add(scope);
            o.GetClaimsFromUserInfoEndpoint = true;
            o.MapInboundClaims = false;
            o.ClaimActions.MapJsonKey(sso.GroupsClaim, sso.GroupsClaim);
            o.ClaimActions.MapUniqueJsonKey("email_verified", "email_verified");
            o.ClaimActions.MapUniqueJsonKey("preferred_username", "preferred_username");
            // Bara id-token sparas (för utloggningen hos leverantören), se OnTicketReceived.
            o.SaveTokens = true;
            o.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            o.CallbackPath = CallbackPath;
            o.SignedOutCallbackPath = SignedOutCallbackPath;
            o.SignedOutRedirectUri = "/";
            o.TokenValidationParameters.NameClaimType = "name";

            var publicUrl = string.IsNullOrWhiteSpace(sso.PublicUrl) ? null : sso.PublicUrl.Trim().TrimEnd('/');
            o.Events = new OpenIdConnectEvents
            {
                OnRedirectToIdentityProvider = ctx =>
                {
                    if (publicUrl is not null) ctx.ProtocolMessage.RedirectUri = publicUrl + CallbackPath;
                    return Task.CompletedTask;
                },
                OnRedirectToIdentityProviderForSignOut = ctx =>
                {
                    if (publicUrl is not null) ctx.ProtocolMessage.PostLogoutRedirectUri = publicUrl + SignedOutCallbackPath;
                    return Task.CompletedTask;
                },
                // Standard är att hemligheten skickas i formuläret (client_secret_post). Stöder leverantören bara
                // client_secret_basic skickas den i stället i Authorization-huvudet.
                OnAuthorizationCodeReceived = async ctx =>
                {
                    var conf = ctx.Options.Configuration ?? (ctx.Options.ConfigurationManager is { } cm
                        ? await cm.GetConfigurationAsync(ctx.HttpContext.RequestAborted)
                        : null);
                    var methods = conf?.TokenEndpointAuthMethodsSupported;
                    if (conf is null || methods is null || methods.Count == 0 || methods.Contains("client_secret_post") ||
                        !methods.Contains("client_secret_basic") || ctx.TokenEndpointRequest is null) return;
                    var form = ctx.TokenEndpointRequest.Parameters
                        .Where(p => p.Key != "client_secret" && p.Value is not null)
                        .ToDictionary(p => p.Key, p => p.Value);
                    using var req = new HttpRequestMessage(HttpMethod.Post, conf.TokenEndpoint) { Content = new FormUrlEncodedContent(form) };
                    var basic = $"{Uri.EscapeDataString(ctx.Options.ClientId!)}:{Uri.EscapeDataString(ctx.Options.ClientSecret!)}";
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",
                        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(basic)));
                    using var res = await ctx.Backchannel.SendAsync(req, ctx.HttpContext.RequestAborted);
                    var body = await res.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted);
                    var message = new OpenIdConnectMessage(body);
                    if (!res.IsSuccessStatusCode || !string.IsNullOrEmpty(message.Error))
                    {
                        ctx.Fail($"Tokenanropet misslyckades ({(int)res.StatusCode}): {message.Error} {message.ErrorDescription}");
                        return;
                    }
                    ctx.HandleCodeRedemption(message);
                },
                OnTicketReceived = async ctx =>
                {
                    var logger = Logger(ctx.HttpContext);
                    var id = ctx.Principal is null ? null : SsoIdentity.From(ctx.Principal, sso.GroupsClaim);
                    if (id is null)
                    {
                        logger.LogWarning("SSO-inloggningen saknade sub");
                        Fail(ctx, "fel");
                        return;
                    }
                    var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                    var result = await Sso.SignInAsync(db, id, sso.Groups, ctx.HttpContext.RequestAborted);
                    if (result.User is not { } user)
                    {
                        logger.LogInformation("SSO-inloggning nekades för {Email} ({Reason}). Grupper: {Groups}",
                            id.Email ?? id.Subject, result.Error, string.Join(", ", id.Groups));
                        Fail(ctx, result.Error!);
                        return;
                    }
                    ctx.Principal = Roles.Principal(user, viaSso: true);
                    var props = ctx.Properties ?? new AuthenticationProperties();
                    var idToken = props.GetTokenValue(OpenIdConnectParameterNames.IdToken);
                    props.StoreTokens(idToken is null ? [] : [new AuthenticationToken { Name = OpenIdConnectParameterNames.IdToken, Value = idToken }]);
                    props.IsPersistent = true;
                    ctx.Properties = props;
                },
                OnRemoteFailure = ctx =>
                {
                    Logger(ctx.HttpContext).LogWarning(ctx.Failure, "SSO-inloggningen misslyckades");
                    ctx.Response.Redirect($"{LoginPage}?sso=fel");
                    ctx.HandleResponse();
                    return Task.CompletedTask;
                },
            };
        });

    private static void Fail(TicketReceivedContext ctx, string reason)
    {
        ctx.Response.Redirect($"{LoginPage}?sso={Uri.EscapeDataString(reason)}");
        ctx.HandleResponse();
    }

    private static ILogger Logger(HttpContext http) =>
        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Sso");

    /// <summary>En adress inom appen att gå till efter inloggningen. Allt annat blir /.</summary>
    public static string SafeReturnUrl(string? url) =>
        url is { Length: > 0 } u && u[0] == '/' && !u.StartsWith("//") && !u.StartsWith("/\\") && !u.Contains("://")
            ? u
            : "/";
}
