using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>Role är grundrollen. ExtraRoles är tilläggsrollerna ovanpå den, t.ex. ["Utbildningssamordnare"] (v1.18).</summary>
public record UserDto(int Id, string UserName, string DisplayName, UserRole Role, bool IsActive,
    bool MustChangePassword, DateTime CreatedAt, DateTime? LastLoginAt, int? ResourceId = null,
    List<string>? ExtraRoles = null, string? Email = null, bool Sso = false, bool HasPassword = true,
    string? SsoRoleGroup = null, int? MergedIntoUserId = null);

/// <summary>Koppla ihop ett befintligt konto med SSO-kontot SsoUserId (v1.26).</summary>
public record SsoLinkRequest(int SsoUserId);

/// <summary>
/// ResourceId: null = oförändrad, 0 = ingen kopplad resurs, annars resursens id.
/// ExtraRoles: null = oförändrade, [] = inga tilläggsroller, annars rollerna som kontot ska ha.
/// </summary>
public record UserRequest(string UserName, string DisplayName, UserRole? Role, bool? IsActive, string? Password,
    bool? MustChangePassword, int? ResourceId = null, List<string>? ExtraRoles = null);

/// <summary>Skapa konton för flera resurser på en gång. Lösenorden visas en gång i svaret.</summary>
public record BulkUsersRequest(List<int> ResourceIds, UserRole? Role);

public record CreatedAccountDto(int Id, int ResourceId, string DisplayName, string UserName, string Password);

public record SettingsRequest(
    string? OrganizationName, int? StandardCapacity, int? PlanningCeilingPercent, double[]? MonthFactors,
    int? ThresholdLow, int? ThresholdHigh, int? ThresholdCritical, bool? RequireLoginToView,
    int? ChangeLogRetentionMonths, bool? AutoWorkdays = null);

public record ChangeDto(long Id, DateTime Timestamp, string User, string EntityType, int? EntityId, string Action,
    string Summary, int? ResourceId, int? AssignmentId);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        MapUsers(app);
        MapSettings(app);
        MapChanges(app);
    }

    private static UserDto ToDto(User u) => new(u.Id, u.UserName, u.DisplayName, u.Role, u.IsActive,
        u.MustChangePassword, u.CreatedAt, u.LastLoginAt, u.ResourceId, Roles.ParseExtra(u.ExtraRoles),
        u.Email, u.ExternalSubject is not null, !string.IsNullOrEmpty(u.PasswordHash), u.SsoRoleGroup, u.MergedIntoUserId);

    /// <summary>"fick tilläggsrollen X" och "har inte längre tilläggsrollen Y", för ändringsloggen.</summary>
    private static List<string> ExtraRoleChanges(List<string> before, List<string> after) =>
        after.Except(before).Select(r => $"fick tilläggsrollen {r}")
            .Concat(before.Except(after).Select(r => $"har inte längre tilläggsrollen {r}")).ToList();

    public static readonly Dictionary<UserRole, string> RoleNames = new()
    {
        [UserRole.Lasare] = "Läsare", [UserRole.Planerare] = "Planerare", [UserRole.Admin] = "Admin",
        [UserRole.Teammedlem] = "Teammedlem",
    };

    /// <summary>Kontrollerar kopplingen mellan konto och resurs. Returnerar ett fel eller null.</summary>
    private static async Task<IResult?> ValidateResourceLink(AppDbContext db, int? userId, int? resourceId, UserRole role)
    {
        if (resourceId is { } rid)
        {
            if (!await db.Resources.AnyAsync(r => r.Id == rid))
                return Results.Problem("Resursen finns inte.", statusCode: 400);
            var other = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.ResourceId == rid && u.Id != userId);
            if (other is not null)
                return Results.Problem($"Resursen är redan kopplad till kontot {other.UserName}.", statusCode: 409);
        }
        else if (role == UserRole.Teammedlem)
            return Results.Problem("En teammedlem måste vara kopplad till en resurs.", statusCode: 400);
        return null;
    }

    /// <summary>"Kalle Anka" → "kalle.anka", unikt bland befintliga användarnamn.</summary>
    public static string SuggestUserName(string name, ISet<string> taken)
    {
        var parts = Slugs.Slugify(name).Split('-', StringSplitOptions.RemoveEmptyEntries);
        var b = parts.Length == 0 ? "anvandare" : string.Join('.', parts);
        if (b.Length > 50) b = b[..50].TrimEnd('.');
        if (b.Length < 2) b += "1";
        var candidate = b;
        for (var i = 2; taken.Contains(candidate); i++) candidate = $"{b}{i}";
        return candidate;
    }

    /// <summary>Engångslösenord som är lätt att läsa av, t.ex. Kx7-p2Qm-91 (inga förväxlingsbara tecken).</summary>
    public static string OneTimePassword()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        string Part(int n) => new(Enumerable.Range(0, n)
            .Select(_ => chars[System.Security.Cryptography.RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
        return $"{Part(3)}-{Part(4)}-{Part(3)}";
    }

    private static void MapUsers(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/users").RequireAuthorization("Admin");

        g.MapGet("/", async (AppDbContext db) =>
            (await db.Users.AsNoTracking().OrderBy(u => u.DisplayName).ToListAsync()).Select(ToDto));

        g.MapPost("/", async (UserRequest req, AppDbContext db, ClaimsPrincipal user, SecurityAlerts alerts, HttpContext http) =>
        {
            var userName = (req.UserName ?? "").Trim().ToLowerInvariant();
            if (userName.Length < 2) return Results.Problem("Användarnamnet måste vara minst 2 tecken.", statusCode: 400);
            if ((req.Password ?? "").Length < 6)
                return Results.Problem("Lösenordet måste vara minst 6 tecken.", statusCode: 400);
            if (await db.Users.AnyAsync(u => u.UserName == userName))
                return Results.Problem($"Användarnamnet {userName} är upptaget.", statusCode: 409);
            var role = req.Role ?? UserRole.Lasare;
            var (extraRoles, roleError) = Roles.ValidateExtra(req.ExtraRoles ?? []);
            if (extraRoles is null) return Results.Problem(roleError, statusCode: 400);
            var resourceId = req.ResourceId is > 0 ? req.ResourceId : null;
            if (await ValidateResourceLink(db, null, resourceId, role) is { } linkError) return linkError;
            var u = new User
            {
                UserName = userName,
                DisplayName = string.IsNullOrWhiteSpace(req.DisplayName) ? userName : req.DisplayName.Trim(),
                Role = role,
                ExtraRoles = Roles.SerializeExtra(extraRoles),
                IsActive = req.IsActive ?? true,
                MustChangePassword = req.MustChangePassword ?? true,
                ResourceId = resourceId,
            };
            u.PasswordHash = Passwords.Hash(u, req.Password!);
            db.Users.Add(u);
            await db.SaveChangesAsync();
            var resourceName = resourceId is { } rid ? await db.Resources.Where(r => r.Id == rid).Select(r => r.Name).FirstAsync() : null;
            db.Log(user, "Användare", u.Id, "Skapad", $"Användare {u.DisplayName} ({Roles.Label(u.Role, extraRoles)}) skapades" +
                (resourceName is null ? "" : $", kopplad till {resourceName}"), resourceId: resourceId);
            await db.SaveChangesAsync();
            // Lager 3 (v1.28): ett nytt konto kopplat till en medarbetares resurs larmar funktionschefen.
            if (resourceId is { } linked && await db.Resources.AnyAsync(r => r.Id == linked && r.ManagerUserId != null))
                await AccountChanges.AlertAsync(db, alerts, u, user, AccountChanges.ResourceLink, http, linked);
            return Results.Ok(ToDto(u));
        });

        g.MapPut("/{id:int}", async (int id, UserRequest req, AppDbContext db, ClaimsPrincipal user, SecurityAlerts alerts, HttpContext http) =>
        {
            var u = await db.Users.FindAsync(id);
            if (u is null) return Results.NotFound();
            var newRole = req.Role ?? u.Role;
            var newActive = req.IsActive ?? u.IsActive;
            if (u.Role == UserRole.Admin && (newRole != UserRole.Admin || !newActive) &&
                await db.Users.CountAsync(x => x.Role == UserRole.Admin && x.IsActive) <= 1)
                return Results.Problem("Det måste finnas minst en aktiv admin.", statusCode: 400);

            var oldExtra = Roles.ParseExtra(u.ExtraRoles);
            var newExtra = oldExtra;
            if (req.ExtraRoles is not null)
            {
                var (validated, roleError) = Roles.ValidateExtra(req.ExtraRoles);
                if (validated is null) return Results.Problem(roleError, statusCode: 400);
                newExtra = validated;
            }

            var newResourceId = req.ResourceId switch { null => u.ResourceId, 0 => null, var x => x };
            if (await ValidateResourceLink(db, u.Id, newResourceId, newRole) is { } linkError) return linkError;
            var resourceNames = await db.Resources.AsNoTracking()
                .Where(r => r.Id == u.ResourceId || r.Id == newResourceId).ToDictionaryAsync(r => r.Id, r => r.Name);

            var diff = ChangeLog.Diff(("Namn", u.DisplayName, req.DisplayName), ("Roll", RoleNames[u.Role], RoleNames[newRole]),
                ("Aktiv", u.IsActive, newActive),
                ("Kopplad resurs", u.ResourceId is { } a ? resourceNames.GetValueOrDefault(a) : null,
                    newResourceId is { } b ? resourceNames.GetValueOrDefault(b) : null));
            var roleChanges = ExtraRoleChanges(oldExtra, newExtra);
            if (!string.IsNullOrWhiteSpace(req.DisplayName)) u.DisplayName = req.DisplayName.Trim();
            u.Role = newRole;
            if (roleChanges.Count > 0) u.ExtraRoles = Roles.SerializeExtra(newExtra, u.ExtraRoles);
            u.IsActive = newActive;
            // Lager 3 (v1.28): en ny resurskoppling eller ett nytt lösenord skrivs i kontots samtal och larmar funktionschefen.
            var accountChanges = new List<string>();
            int? oldResourceId = u.ResourceId;
            if (newResourceId != u.ResourceId) accountChanges.Add(AccountChanges.ResourceLink);
            u.ResourceId = newResourceId;
            if (req.MustChangePassword is { } mcp) u.MustChangePassword = mcp;
            if (!string.IsNullOrEmpty(req.Password))
            {
                if (req.Password.Length < 6) return Results.Problem("Lösenordet måste vara minst 6 tecken.", statusCode: 400);
                u.PasswordHash = Passwords.Hash(u, req.Password);
                diff += (diff.Length > 0 ? ", " : "") + "lösenord återställt";
                if (user.UserId() != u.Id) accountChanges.Add(AccountChanges.Password);
            }
            foreach (var kind in accountChanges) await AccountChanges.RecordAsync(db, u, user, kind);
            // Bara tilläggsroller: "Anna Svensson fick tilläggsrollen Utbildningssamordnare".
            var summary = diff.Length == 0 && roleChanges.Count > 0
                ? $"{u.DisplayName} {string.Join(" och ", roleChanges)}"
                : $"Användare {u.DisplayName} ändrades" +
                  (diff.Length > 0 || roleChanges.Count > 0 ? ": " + string.Join(", ", roleChanges.Prepend(diff).Where(x => x.Length > 0)) : "");
            db.Log(user, "Användare", u.Id, "Ändrad", summary);
            await db.SaveChangesAsync();
            foreach (var kind in accountChanges)
                await AccountChanges.AlertAsync(db, alerts, u, user, kind, http,
                    kind == AccountChanges.ResourceLink ? newResourceId ?? oldResourceId : null);
            return Results.Ok(ToDto(u));
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var u = await db.Users.FindAsync(id);
            if (u is null) return Results.NotFound();
            if (user.UserId() == id) return Results.Problem("Du kan inte ta bort dig själv.", statusCode: 400);
            if (u.Role == UserRole.Admin && await db.Users.CountAsync(x => x.Role == UserRole.Admin && x.IsActive) <= 1)
                return Results.Problem("Det måste finnas minst en aktiv admin.", statusCode: 400);
            db.Users.Remove(u);
            db.Log(user, "Användare", id, "Borttagen", $"Användare {u.DisplayName} togs bort");
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // SSO (v1.26): koppla ihop ett befintligt konto med ett konto som skapades vid en SSO-inloggning.
        g.MapPost("/{id:int}/sso-link", async (int id, SsoLinkRequest req, AppDbContext db, ClaimsPrincipal user, SecurityAlerts alerts,
            HttpContext http) =>
        {
            var target = await db.Users.FindAsync(id);
            var source = await db.Users.FindAsync(req.SsoUserId);
            if (target is null || source is null) return Results.NotFound();
            if (await Sso.LinkAsync(db, target, source, user) is { } error) return Results.Problem(error, statusCode: 400);
            await AccountChanges.RecordAsync(db, target, user, AccountChanges.SsoLinked);
            await db.SaveChangesAsync();
            // Det som pekar på SSO-kontot flyttar med till det befintliga kontot (v1.39.1): chef på personsidor, teamledare
            // och info från chefen. Annars pekar de kvar på ett inaktivt konto. Samtal får den nya chefen först när
            // medarbetaren godkänner, som när chefen byts på personsidan.
            var managed = await db.Resources.Where(r => r.ManagerUserId == source.Id).ToListAsync();
            foreach (var r in managed)
                if (await ConversationEndpoints.SetManagerAsync(r, target.Id, db, user, http, alerts) is { } managerError)
                    db.Log(user, "Resurs", r.Id, "Ändrad", $"Chef för {r.Name} kunde inte flyttas till {target.DisplayName}: {managerError}",
                        resourceId: r.Id);
            foreach (var t in await db.Teams.Where(t => t.LeadUserId == source.Id).ToListAsync())
            {
                t.LeadUserId = target.Id;
                db.Log(user, "Team", t.Id, "Ändrad", $"Teamledarens konto för {t.Name} flyttades till {target.DisplayName} ({target.UserName})");
            }
            foreach (var n in await db.ManagerNotes.Where(n => n.AuthorUserId == source.Id).ToListAsync()) n.AuthorUserId = target.Id;
            foreach (var i in await db.ManagerNoteImages.Where(i => i.AuthorUserId == source.Id).ToListAsync()) i.AuthorUserId = target.Id;
            await db.SaveChangesAsync();
            await AccountChanges.AlertAsync(db, alerts, target, user, AccountChanges.SsoLinked, http);
            return Results.Ok(ToDto(target));
        });

        // Ta bort SSO-kopplingen, t.ex. om fel konton kopplades ihop. Kontot måste ha ett lösenord för att kunna logga in.
        g.MapDelete("/{id:int}/sso-link", async (int id, AppDbContext db, ClaimsPrincipal user, SecurityAlerts alerts, HttpContext http) =>
        {
            var u = await db.Users.FindAsync(id);
            if (u is null) return Results.NotFound();
            if (u.ExternalSubject is null) return Results.Problem($"{u.DisplayName} är inte kopplat till SSO.", statusCode: 400);
            if (string.IsNullOrEmpty(u.PasswordHash))
                return Results.Problem($"{u.DisplayName} har inget lösenord och skulle inte kunna logga in. Sätt ett lösenord först.",
                    statusCode: 400);
            u.ExternalSubject = null;
            db.Log(user, "Användare", u.Id, "Ändrad", $"SSO-kopplingen för {u.DisplayName} togs bort");
            await AccountChanges.RecordAsync(db, u, user, AccountChanges.SsoUnlinked);
            await db.SaveChangesAsync();
            await AccountChanges.AlertAsync(db, alerts, u, user, AccountChanges.SsoUnlinked, http);
            return Results.Ok(ToDto(u));
        });

        // Konton för flera resurser på en gång (förnamn.efternamn och engångslösenord som måste bytas).
        g.MapPost("/bulk", async (BulkUsersRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var role = req.Role ?? UserRole.Teammedlem;
            var ids = (req.ResourceIds ?? []).Distinct().ToList();
            if (ids.Count == 0) return Results.Problem("Välj minst en resurs.", statusCode: 400);
            if (ids.Count > 200) return Results.Problem("Högst 200 konton åt gången.", statusCode: 400);
            var resources = await db.Resources.Where(r => ids.Contains(r.Id)).ToListAsync();
            if (resources.Count != ids.Count) return Results.Problem("En eller flera resurser finns inte.", statusCode: 400);
            var linked = await db.Users.AsNoTracking().Where(u => u.ResourceId != null && ids.Contains(u.ResourceId.Value))
                .Select(u => u.ResourceId!.Value).ToListAsync();
            if (linked.Count > 0)
                return Results.Problem("Har redan konto: " + string.Join(", ", resources.Where(r => linked.Contains(r.Id)).Select(r => r.Name)) + ".",
                    statusCode: 409);

            var taken = (await db.Users.Select(u => u.UserName).ToListAsync()).ToHashSet();
            var created = new List<(User User, Resource Resource, string Password)>();
            foreach (var r in resources.OrderBy(r => ids.IndexOf(r.Id)))
            {
                var u = new User
                {
                    UserName = SuggestUserName(r.Name, taken), DisplayName = r.Name, Role = role,
                    MustChangePassword = true, ResourceId = r.Id,
                };
                taken.Add(u.UserName);
                var password = OneTimePassword();
                u.PasswordHash = Passwords.Hash(u, password);
                db.Users.Add(u);
                created.Add((u, r, password));
            }
            await db.SaveChangesAsync();
            foreach (var (u, r, _) in created)
                db.Log(user, "Användare", u.Id, "Skapad",
                    $"Användare {u.DisplayName} ({RoleNames[u.Role]}) skapades, kopplad till {r.Name}", resourceId: r.Id);
            await db.SaveChangesAsync();
            return Results.Ok(created.Select(c => new CreatedAccountDto(c.User.Id, c.Resource.Id, c.User.DisplayName, c.User.UserName, c.Password)));
        });
    }

    private static void MapSettings(IEndpointRouteBuilder app)
    {
        // SSO-inställningarna från servern (v1.26), för Admin › Inställningar. Hemligheten visas aldrig, bara om den är satt.
        app.MapGet("/api/admin/sso", (SsoOptions sso, HttpContext http) =>
        {
            var baseUrl = string.IsNullOrWhiteSpace(sso.PublicUrl)
                ? $"{http.Request.Scheme}://{http.Request.Host}"
                : sso.PublicUrl.Trim().TrimEnd('/');
            return Results.Ok(new
            {
                enabled = sso.Enabled,
                authority = sso.Authority,
                clientId = sso.ClientId,
                secretSet = !string.IsNullOrWhiteSpace(sso.ClientSecret),
                redirectUri = baseUrl + SsoLogin.CallbackPath,
                postLogoutRedirectUri = baseUrl + SsoLogin.SignedOutCallbackPath,
                buttonText = sso.Button,
                signOutAtProvider = sso.SignOutAtProvider,
                groupsClaim = sso.GroupsClaim,
                groups = new
                {
                    admin = sso.Groups.Admin,
                    planerare = sso.Groups.Planerare,
                    teammedlem = sso.Groups.Teammedlem,
                    lasare = sso.Groups.Lasare,
                    utbildningssamordnare = sso.Groups.Utbildningssamordnare,
                },
            });
        }).RequireAuthorization("Admin");

        app.MapGet("/api/settings", async (SettingsStore store) => SettingsDto.From(await store.GetAsync()));

        app.MapPut("/api/settings", async (SettingsRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var s = await db.Settings.FirstOrDefaultAsync();
            if (s is null)
            {
                s = new AppSettings();
                db.Settings.Add(s);
            }

            var before = SettingsDto.From(s);
            if (req.OrganizationName is { } on && !string.IsNullOrWhiteSpace(on)) s.OrganizationName = on.Trim();
            if (req.StandardCapacity is { } sc) s.StandardCapacity = Math.Clamp(sc, 0, 400);
            if (req.PlanningCeilingPercent is { } pc) s.PlanningCeilingPercent = Math.Clamp(pc, 10, 100);
            if (req.MonthFactors is { Length: 12 } mf) s.SetMonthFactors(mf);
            if (req.ThresholdLow is { } tl) s.ThresholdLow = Math.Clamp(tl, 0, 300);
            if (req.ThresholdHigh is { } th) s.ThresholdHigh = Math.Clamp(th, 0, 300);
            if (req.ThresholdCritical is { } tc) s.ThresholdCritical = Math.Clamp(tc, 0, 300);
            if (req.RequireLoginToView is { } rl) s.RequireLoginToView = rl;
            if (req.AutoWorkdays is { } aw) s.AutoWorkdays = aw;
            if (req.ChangeLogRetentionMonths is { } cr) s.ChangeLogRetentionMonths = Math.Clamp(cr, 1, 120);
            if (!(s.ThresholdLow <= s.ThresholdHigh && s.ThresholdHigh <= s.ThresholdCritical))
                return Results.Problem("Tröskelvärdena måste vara i stigande ordning.", statusCode: 400);

            var after = SettingsDto.From(s);
            var diff = ChangeLog.Diff(
                ("Organisation", before.OrganizationName, after.OrganizationName),
                ("Standardkapacitet", before.StandardCapacity, after.StandardCapacity),
                ("Planeringstak %", before.PlanningCeilingPercent, after.PlanningCeilingPercent),
                ("Månadsfaktorer", string.Join(" ", before.MonthFactors), string.Join(" ", after.MonthFactors)),
                ("Räkna arbetsdagarna automatiskt", before.AutoWorkdays, after.AutoWorkdays),
                ("Trösklar", $"{before.ThresholdLow}/{before.ThresholdHigh}/{before.ThresholdCritical}",
                    $"{after.ThresholdLow}/{after.ThresholdHigh}/{after.ThresholdCritical}"),
                ("Kräv inloggning för läsning", before.RequireLoginToView, after.RequireLoginToView));
            db.Log(user, "Inställningar", 1, "Ändrad", "Inställningar ändrades" + (diff.Length > 0 ? $": {diff}" : ""));
            await db.SaveChangesAsync();
            store.Invalidate();
            return Results.Ok(after);
        }).RequireAuthorization("Admin");
    }

    private static void MapChanges(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/changes", async (AppDbContext db, ClaimsPrincipal principal, int? take, long? before, string? entityType,
            int? resourceId, int? assignmentId, string? q, string? user) =>
        {
            if (!ChangeLog.CanRead(principal)) return Results.Ok(Array.Empty<ChangeDto>());
            // Bara rader om sådant man får se (v1.39.4), t.ex. kompetensplaner bara för samordnare, admin och personen.
            var query = await ChangeLogAccess.VisibleAsync(db.ChangeLog.AsNoTracking(), db, principal);
            if (before is { } b) query = query.Where(c => c.Id < b);
            if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(c => c.EntityType == entityType);
            if (resourceId is { } rid) query = query.Where(c => c.ResourceId == rid);
            if (assignmentId is { } aid) query = query.Where(c => c.AssignmentId == aid);
            if (!string.IsNullOrWhiteSpace(user)) query = query.Where(c => c.User == user);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var pattern = $"%{q.Trim()}%";
                query = query.Where(c => EF.Functions.Like(c.Summary, pattern) || EF.Functions.Like(c.User, pattern));
            }

            var items = await query.OrderByDescending(c => c.Id).Take(Math.Clamp(take ?? 50, 1, 500))
                .Select(c => new ChangeDto(c.Id, c.Timestamp, c.User, c.EntityType, c.EntityId, c.Action, c.Summary,
                    c.ResourceId, c.AssignmentId))
                .ToListAsync();
            return Results.Ok(items);
        });

        // Lätt anrop för att se om något har ändrats sedan sidan laddades (används för "Ny data finns").
        app.MapGet("/api/changes/latest", async (AppDbContext db, ClaimsPrincipal principal) =>
        {
            // Den som inte är inloggad får bara veta att något har ändrats, inte vem, vad eller vilken sorts ändring (v1.39.5).
            if (!ChangeLog.CanRead(principal))
                return Results.Ok(await db.ChangeLog.AsNoTracking().OrderByDescending(c => c.Id)
                    .Select(c => new { c.Id, c.Timestamp }).FirstOrDefaultAsync());
            var visible = await ChangeLogAccess.VisibleAsync(db.ChangeLog.AsNoTracking(), db, principal);
            var latest = await visible.OrderByDescending(c => c.Id)
                .Select(c => new { c.Id, c.Timestamp, c.User, c.Summary, c.EntityType }).FirstOrDefaultAsync();
            return Results.Ok(latest);
        });
    }
}
