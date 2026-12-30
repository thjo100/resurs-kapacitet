using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Grundroll och tilläggsroller (v1.18). Grundrollen är en av Läsare, Teammedlem, Planerare och Admin.
/// Tilläggsrollerna läggs ovanpå grundrollen och sparas kommaseparerade i User.ExtraRoles, så att en äldre
/// version kan köras mot samma databas (den läser inte kolumnen).
/// </summary>
public static class Roles
{
    public const string Utbildningssamordnare = "Utbildningssamordnare";
    /// <summary>Funktionschef (v1.28): håller medarbetarsamtal med personerna där kontot är satt som chef.</summary>
    public const string Funktionschef = "Funktionschef";

    /// <summary>Tilläggsrollerna som går att ge, med vad rollen får.</summary>
    public static readonly IReadOnlyList<(string Name, string Description)> Extra =
    [
        (Utbildningssamordnare,
            "Ser och kommenterar allas kompetensplaner, håller planperioderna och ändrar kompetensmatrisen och kurserna."),
        (Funktionschef,
            "Chef för personerna där kontot är satt som chef: medarbetarsamtal, Mina medarbetare, info till dem överst på Översikt, frånvaro åt dem och egna godkännanderegler, ledningsgruppen och säkerhetslarm om dem. Skapar samtalsperioder."),
    ];

    private static readonly string[] ExtraNames = Extra.Select(e => e.Name).ToArray();

    private static IEnumerable<string> Split(string? stored) =>
        (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>De kända tilläggsrollerna i ett konto, i fast ordning.</summary>
    public static List<string> ParseExtra(string? stored)
    {
        var set = Split(stored).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return ExtraNames.Where(set.Contains).ToList();
    }

    /// <summary>
    /// Kontrollerar tilläggsrollerna i en förfrågan. Stavningen rättas (utbildningssamordnare → Utbildningssamordnare).
    /// Returnerar rollerna, eller null och ett fel om någon roll är okänd.
    /// </summary>
    public static (List<string>? Roles, string? Error) ValidateExtra(IEnumerable<string?> requested)
    {
        var chosen = new HashSet<string>();
        foreach (var raw in requested)
        {
            var name = (raw ?? "").Trim();
            if (name.Length == 0) continue;
            var known = ExtraNames.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (known is null)
                return (null, $"Okänd tilläggsroll: {name}. Det går att ge {string.Join(", ", ExtraNames)}.");
            chosen.Add(known);
        }
        return (ExtraNames.Where(chosen.Contains).ToList(), null);
    }

    /// <summary>
    /// Värdet som sparas i User.ExtraRoles. Roller som den här versionen inte känner till (från en nyare version)
    /// behålls, så att en tillfällig återgång till en äldre version inte tar bort dem.
    /// </summary>
    public static string? SerializeExtra(IEnumerable<string> roles, string? previous = null)
    {
        var all = roles.Concat(Split(previous).Where(r => !ExtraNames.Contains(r, StringComparer.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return all.Count == 0 ? null : string.Join(',', all);
    }

    /// <summary>Grundrollen och tilläggsrollerna, t.ex. "Planerare + Utbildningssamordnare" (för ändringsloggen).</summary>
    public static string Label(UserRole role, IEnumerable<string> extra) =>
        string.Join(" + ", extra.Prepend(Endpoints.AdminEndpoints.RoleNames[role]));

    /// <summary>Inloggningens claims: id, namn och en Role-claim per roll (grundrollen och varje tilläggsroll).</summary>
    /// <param name="viaSso">Inloggningen gjordes med SSO (v1.26). Styr utloggningen hos identitetsleverantören.</param>
    public static ClaimsPrincipal Principal(User user, bool viaSso = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new(ClaimsPrincipalExtensions.DisplayNameClaim, user.DisplayName),
            new(ClaimTypes.Role, user.Role.ToString()),
        };
        claims.AddRange(ParseExtra(user.ExtraRoles).Select(r => new Claim(ClaimTypes.Role, r)));
        if (viaSso) claims.Add(new Claim(Sso.SsoClaim, "1"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    /// <summary>
    /// Läser kontot vid varje anrop. En ändrad roll eller ett nytt namn gäller från nästa anrop, och ett konto som
    /// har gjorts inaktivt eller tagits bort loggas ut direkt.
    /// </summary>
    public static async Task RefreshPrincipal(CookieValidatePrincipalContext ctx)
    {
        if (ctx.Principal?.UserId() is not { } id) return;
        var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.IsActive);
        if (user is null)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }
        var fresh = Principal(user, ctx.Principal.HasClaim(c => c.Type == Sso.SsoClaim));
        if (Fingerprint(ctx.Principal) == Fingerprint(fresh)) return;
        ctx.ReplacePrincipal(fresh);
        ctx.ShouldRenew = true;
    }

    private static string Fingerprint(ClaimsPrincipal p) => string.Join('\n',
        p.Claims.Where(c => c.Type is ClaimTypes.Name or ClaimTypes.Role or ClaimsPrincipalExtensions.DisplayNameClaim)
            .Select(c => $"{c.Type}={c.Value}").Order(StringComparer.Ordinal));
}
