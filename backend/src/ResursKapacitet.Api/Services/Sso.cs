using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Inställningarna för inloggning med SSO via OpenID Connect (v1.26), från avsnittet "Oidc" i konfigurationen
/// (miljövariabler Oidc__Authority, Oidc__ClientId …). Hemligheten (Oidc:ClientSecret) läses helst från filen
/// /run/secrets/Oidc__ClientSecret. SSO är på bara när Authority, ClientId och ClientSecret är satta.
/// </summary>
public class SsoOptions
{
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>Texten på knappen på inloggningssidan.</summary>
    public string? ButtonText { get; set; }
    /// <summary>Appens adress utifrån, t.ex. https://resurs.example.se, om reverse proxyn inte skickar rätt Host.</summary>
    public string? PublicUrl { get; set; }
    /// <summary>Logga ut även hos identitetsleverantören (om den har end_session_endpoint).</summary>
    public bool SignOutAtProvider { get; set; } = true;
    /// <summary>Claimen med gruppernas namn.</summary>
    public string GroupsClaim { get; set; } = "groups";
    public SsoGroups Groups { get; set; } = new();

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(Authority) && !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public string Button => string.IsNullOrWhiteSpace(ButtonText) ? "Logga in med SSO" : ButtonText.Trim();

    public static SsoOptions From(IConfiguration config) => config.GetSection("Oidc").Get<SsoOptions>() ?? new SsoOptions();
}

/// <summary>Grupperna hos identitetsleverantören som ger en roll när kontot skapas. Tom = ingen grupp ger rollen.</summary>
public class SsoGroups
{
    public string? Admin { get; set; }
    public string? Planerare { get; set; }
    public string? Teammedlem { get; set; }
    /// <summary>Tom: alla som kan logga in hos identitetsleverantören får Läsare.</summary>
    public string? Lasare { get; set; }
    public string? Utbildningssamordnare { get; set; }
}

/// <summary>Vad identitetsleverantören säger om personen.</summary>
public record SsoIdentity(string Subject, string? Email, bool EmailVerified, string? PreferredUserName, string? Name,
    IReadOnlyList<string> Groups)
{
    public static SsoIdentity? From(ClaimsPrincipal p, string groupsClaim)
    {
        string? Get(params string[] types) => types.Select(t => p.FindFirst(t)?.Value)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
        var sub = Get("sub", ClaimTypes.NameIdentifier);
        if (sub is null) return null;
        var verified = Get("email_verified");
        var groups = p.FindAll(groupsClaim).Select(c => c.Value.Trim()).Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return new SsoIdentity(sub, Get("email", ClaimTypes.Email)?.ToLowerInvariant(),
            string.Equals(verified, "true", StringComparison.OrdinalIgnoreCase),
            Get("preferred_username"), Get("name", ClaimTypes.Name), groups);
    }
}

/// <summary>Resultatet av en SSO-inloggning: kontot, eller ett fel som visas på inloggningssidan.</summary>
public record SsoResult(User? User, string? Error)
{
    public const string NoAccess = "ingen-behorighet";
    public const string Inactive = "inaktivt";
}

/// <summary>
/// Kopplar en SSO-inloggning till ett konto (v1.26). Se docs/plan-sso-oidc.md.
/// 1. Konto med samma sub. 2. Aktivt konto utan SSO vars användarnamn eller e-post är den verifierade e-postadressen.
/// 3. Nytt konto med rollen från grupperna. Grupperna läses bara när kontot skapas: sedan styr admin rollen i appen.
/// </summary>
public static class Sso
{
    public const string Scheme = "oidc";
    /// <summary>Claim i inloggningskakan när inloggningen gjordes med SSO (styr utloggningen).</summary>
    public const string SsoClaim = "rk_sso";

    private static readonly UserRole[] RoleOrder = [UserRole.Admin, UserRole.Planerare, UserRole.Teammedlem, UserRole.Lasare];

    private static string? GroupFor(SsoGroups g, UserRole role) => role switch
    {
        UserRole.Admin => g.Admin,
        UserRole.Planerare => g.Planerare,
        UserRole.Teammedlem => g.Teammedlem,
        _ => g.Lasare,
    };

    /// <summary>
    /// Grundrollen från grupperna: den högsta vinner (Admin > Planerare > Teammedlem > Läsare). Är ingen grupp satt för
    /// Läsare får alla Läsare. Role null = ingen behörighet. Group är gruppen som gav rollen (null = ingen grupp krävs).
    /// </summary>
    public static (UserRole? Role, string? Group, List<string> ExtraRoles) RoleFromGroups(IEnumerable<string> groups, SsoGroups g)
    {
        var set = groups.ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Has(string? name) => !string.IsNullOrWhiteSpace(name) && set.Contains(name.Trim());
        var extra = Has(g.Utbildningssamordnare) ? new List<string> { Roles.Utbildningssamordnare } : [];
        foreach (var role in RoleOrder)
            if (Has(GroupFor(g, role))) return (role, GroupFor(g, role)!.Trim(), extra);
        if (string.IsNullOrWhiteSpace(g.Lasare)) return (UserRole.Lasare, null, extra);
        return (null, null, extra);
    }

    /// <summary>Hittar, kopplar eller skapar kontot för en SSO-inloggning. Sparar ändringarna.</summary>
    public static async Task<SsoResult> SignInAsync(AppDbContext db, SsoIdentity id, SsoGroups groups, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.ExternalSubject == id.Subject, ct);
        if (user is not null)
        {
            if (!user.IsActive) return new(null, SsoResult.Inactive);
            if (id.Email is not null) user.Email = id.Email;
            user.LastLoginAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return new(user, null);
        }

        // Befintligt konto med samma e-post. Bara verifierad e-post, så att ingen kan ta över ett konto med en påhittad adress.
        if (id.EmailVerified && id.Email is { } email)
        {
            var match = await db.Users.Where(u => u.ExternalSubject == null && (u.UserName == email || u.Email == email))
                .OrderByDescending(u => u.IsActive).FirstOrDefaultAsync(ct);
            if (match is not null)
            {
                if (!match.IsActive) return new(null, SsoResult.Inactive);
                match.ExternalSubject = id.Subject;
                match.Email = email;
                match.LastLoginAt = DateTime.UtcNow;
                db.Log(match.DisplayName, "Användare", match.Id, "Ändrad",
                    $"{match.DisplayName} kopplades till SSO ({email})");
                await db.SaveChangesAsync(ct);
                return new(match, null);
            }
        }

        var (role, group, extra) = RoleFromGroups(id.Groups, groups);
        if (role is not { } r) return new(null, SsoResult.NoAccess);

        var taken = (await db.Users.Select(u => u.UserName).ToListAsync(ct)).ToHashSet();
        var baseName = (id.Email ?? id.PreferredUserName ?? $"sso-{id.Subject}").Trim().ToLowerInvariant();
        if (baseName.Length > 55) baseName = baseName[..55];
        var userName = baseName;
        for (var n = 2; taken.Contains(userName); n++) userName = $"{baseName}-{n}";

        var created = new User
        {
            UserName = userName,
            DisplayName = string.IsNullOrWhiteSpace(id.Name) ? userName : id.Name.Trim(),
            PasswordHash = "",
            Role = r,
            ExtraRoles = Roles.SerializeExtra(extra),
            ExternalSubject = id.Subject,
            Email = id.Email,
            SsoRoleGroup = group,
            LastLoginAt = DateTime.UtcNow,
        };
        db.Users.Add(created);
        await db.SaveChangesAsync(ct);
        db.Log(created.DisplayName, "Användare", created.Id, "Skapad",
            $"Användare {created.DisplayName} ({Roles.Label(r, extra)}) skapades via SSO" +
            (group is null ? "" : $" (grupp {group})"));
        await db.SaveChangesAsync(ct);
        return new(created, null);
    }

    /// <summary>
    /// Kopplar ihop ett befintligt konto med ett SSO-konto (admin). Det befintliga kontot får SSO-kopplingen och behåller
    /// roll, historik, visningsval och personsida. SSO-kontot blir inaktivt. Returnerar ett fel, annars null.
    /// </summary>
    public static async Task<string?> LinkAsync(AppDbContext db, User target, User source, ClaimsPrincipal admin)
    {
        if (target.Id == source.Id) return "Välj ett annat konto.";
        if (target.ExternalSubject is not null) return $"{target.DisplayName} är redan kopplat till SSO.";
        if (source.ExternalSubject is null) return $"{source.DisplayName} har ingen SSO-inloggning.";
        if (source.Role == UserRole.Admin && source.IsActive && !(target.Role == UserRole.Admin && target.IsActive) &&
            await db.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive) <= 1)
            return "Det måste finnas minst en aktiv admin.";

        var subject = source.ExternalSubject;
        await using var tx = await db.Database.BeginTransactionAsync();
        // Det unika indexet kräver att SSO-kontot släpper sin sub (och resursen) innan det befintliga tar över dem.
        var movedResource = target.ResourceId is null && source.ResourceId is not null ? source.ResourceId : null;
        source.ExternalSubject = null;
        source.IsActive = false;
        source.MergedIntoUserId = target.Id;
        if (movedResource is not null) source.ResourceId = null;
        await db.SaveChangesAsync();

        target.ExternalSubject = subject;
        target.Email = source.Email ?? target.Email;
        if (movedResource is not null) target.ResourceId = movedResource;
        if (string.IsNullOrEmpty(target.Preferences)) target.Preferences = source.Preferences;
        db.Log(admin, "Användare", target.Id, "Ändrad",
            $"{source.DisplayName} (SSO) kopplades ihop med kontot {target.UserName}. SSO-kontot {source.UserName} är inaktivt.");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return null;
    }
}
