using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Lager 1: en enda kontroll för vem som får öppna ett medarbetarsamtal. Kontot är samtalets medarbetare eller
/// samtalets chef, och kontot är aktivt. Ingen roll ger åtkomst, inte heller Admin. Fel person får 404, så att det inte
/// ens går att se att samtalet finns. Se docs/plan-medarbetarsamtal.md, Bara du och din chef.
/// </summary>
public static class ConversationAccess
{
    /// <summary>Medarbetare, Chef eller null (ingen åtkomst).</summary>
    public static ConversationAuthor? RoleOf(int? userId, Conversation c)
    {
        if (userId is not { } uid) return null;
        if (uid == c.EmployeeUserId) return ConversationAuthor.Medarbetare;
        if (uid == c.ManagerUserId) return ConversationAuthor.Chef;
        return null;
    }

    public static bool CanOpen(int? userId, Conversation c) => RoleOf(userId, c) is not null;

    /// <summary>Hur den inloggade loggade in: SSO eller Lösenord.</summary>
    public static string AuthMethod(ClaimsPrincipal user) => user.HasClaim(c => c.Type == Sso.SsoClaim) ? "SSO" : "Lösenord";

    /// <summary>
    /// Samtal kräver SSO (beslut 12a): när SSO är på öppnas samtal bara efter inloggning med SSO, där identiteten
    /// kommer från organisationens inloggning och inte kan sättas i appen.
    /// </summary>
    public static bool RequiresSso(SsoOptions sso, ClaimsPrincipal user) => sso.Enabled && AuthMethod(user) != "SSO";

    /// <summary>Kontots aktiva id, eller null om kontot inte finns eller är inaktivt.</summary>
    public static async Task<int?> ActiveUserIdAsync(AppDbContext db, ClaimsPrincipal user)
    {
        if (user.UserId() is not { } uid) return null;
        return await db.Users.AsNoTracking().AnyAsync(u => u.Id == uid && u.IsActive) ? uid : null;
    }

    /// <summary>
    /// Är kontot "känsligt", det vill säga en deltagare: medarbetare med chef, chef för någon, eller deltagare i ett samtal?
    /// Ändringar på sådana konton och misslyckade inloggningar på dem larmar.
    /// </summary>
    public static async Task<bool> IsParticipantAsync(AppDbContext db, int userId)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId);
        if (u is null) return false;
        if (u.ResourceId is { } rid && await db.Resources.AsNoTracking().AnyAsync(r => r.Id == rid && r.ManagerUserId != null)) return true;
        if (await db.Resources.AsNoTracking().AnyAsync(r => r.ManagerUserId == userId)) return true;
        return await db.Conversations.AsNoTracking().AnyAsync(c => c.EmployeeUserId == userId || c.ManagerUserId == userId);
    }
}

/// <summary>Åtkomstloggen (lager 4) och ändringshistoriken (lager 4b), med hashkedjor per samtal.</summary>
public static class ConversationLog
{
    public static object?[] Fields(ConversationAccessLog l) =>
        [l.ConversationId, l.Seq, l.UserId, l.UserName, l.At, l.Action, l.AuthMethod, l.Detail];

    public static object?[] Fields(ConversationRevision r) =>
        [r.ConversationId, r.Seq, r.Field, r.UserId, r.UserName, r.At, r.OldValue, r.NewValue];

    private static DateTime Now()
    {
        var n = DateTime.UtcNow;
        return new DateTime(n.Ticks - n.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    // Rader som lagts till i samma anrop men inte sparats än, per samtal.
    private static ConversationAccessLog? LastPendingLog(AppDbContext db, int conversationId) =>
        db.ChangeTracker.Entries<ConversationAccessLog>().Where(e => e.State == EntityState.Added && e.Entity.ConversationId == conversationId)
            .Select(e => e.Entity).OrderByDescending(e => e.Seq).FirstOrDefault();

    private static ConversationRevision? LastPendingRevision(AppDbContext db, int conversationId) =>
        db.ChangeTracker.Entries<ConversationRevision>().Where(e => e.State == EntityState.Added && e.Entity.ConversationId == conversationId)
            .Select(e => e.Entity).OrderByDescending(e => e.Seq).FirstOrDefault();

    /// <summary>Lägger till en rad i åtkomstloggen (sparas vid nästa SaveChanges).</summary>
    public static async Task AccessAsync(AppDbContext db, int conversationId, int? userId, string userName, string action,
        string? authMethod, string? detail = null)
    {
        var last = LastPendingLog(db, conversationId) is { } p ? (p.Seq, p.Hash)
            : await db.ConversationAccessLogs.AsNoTracking().Where(l => l.ConversationId == conversationId)
                .OrderByDescending(l => l.Seq).Select(l => new ValueTuple<int, string>(l.Seq, l.Hash)).FirstOrDefaultAsync();
        var row = new ConversationAccessLog
        {
            ConversationId = conversationId, Seq = last.Item1 + 1, UserId = userId,
            UserName = userName.Length > 120 ? userName[..120] : userName, At = Now(), Action = action,
            AuthMethod = authMethod, Detail = detail, PrevHash = last.Item2 ?? HashChain.Genesis,
        };
        row.Hash = HashChain.Compute(row.PrevHash, Fields(row));
        db.ConversationAccessLogs.Add(row);
    }

    /// <summary>Sparar en ändring av en text i historiken, om värdet har ändrats.</summary>
    public static async Task RevisionAsync(AppDbContext db, int conversationId, int? userId, string userName, string field,
        string? oldValue, string? newValue)
    {
        if ((oldValue ?? "") == (newValue ?? "")) return;
        var last = LastPendingRevision(db, conversationId) is { } p ? (p.Seq, p.Hash)
            : await db.ConversationRevisions.AsNoTracking().Where(l => l.ConversationId == conversationId)
                .OrderByDescending(l => l.Seq).Select(l => new ValueTuple<int, string>(l.Seq, l.Hash)).FirstOrDefaultAsync();
        var row = new ConversationRevision
        {
            ConversationId = conversationId, Seq = last.Item1 + 1, Field = field.Length > 200 ? field[..200] : field,
            UserId = userId, UserName = userName.Length > 120 ? userName[..120] : userName, At = Now(),
            OldValue = oldValue, NewValue = newValue, PrevHash = last.Item2 ?? HashChain.Genesis,
        };
        row.Hash = HashChain.Compute(row.PrevHash, Fields(row));
        db.ConversationRevisions.Add(row);
    }

    /// <summary>Stämmer både åtkomstloggen och historiken för samtalet? Null = ja, annars vad som är fel.</summary>
    public static async Task<string?> VerifyAsync(AppDbContext db, int conversationId, CancellationToken ct = default)
    {
        var logs = await db.ConversationAccessLogs.AsNoTracking().Where(l => l.ConversationId == conversationId)
            .OrderBy(l => l.Seq).ToListAsync(ct);
        if (HashChain.FirstBreak(logs, l => l.PrevHash, l => l.Hash, Fields) is { } i)
            return $"Åtkomstloggen stämmer inte från rad {i + 1}.";
        if (logs.Select((l, idx) => l.Seq != idx + 1).Any(x => x)) return "En rad saknas i åtkomstloggen.";
        var revs = await db.ConversationRevisions.AsNoTracking().Where(l => l.ConversationId == conversationId)
            .OrderBy(l => l.Seq).ToListAsync(ct);
        if (HashChain.FirstBreak(revs, l => l.PrevHash, l => l.Hash, Fields) is { } j)
            return $"Ändringshistoriken stämmer inte från rad {j + 1}.";
        if (revs.Select((l, idx) => l.Seq != idx + 1).Any(x => x)) return "En rad saknas i ändringshistoriken.";
        return null;
    }

    /// <summary>Kontrollsumman för samtalet: den senaste raden i åtkomstloggen. Står också i det exporterade mejlet.</summary>
    public static async Task<string?> ChecksumAsync(AppDbContext db, int conversationId) =>
        await db.ConversationAccessLogs.AsNoTracking().Where(l => l.ConversationId == conversationId)
            .OrderByDescending(l => l.Seq).Select(l => l.Hash).FirstOrDefaultAsync();

    /// <summary>Kort form av kontrollsumman, t.ex. 3f9a-12bc-77de.</summary>
    public static string? ShortChecksum(string? hash)
    {
        if (hash is null || hash.Length < 15) return null;
        var hex = hash[3..15];
        return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
    }

    /// <summary>Larmar om ett samtals logg har ändrats utanför appen (en gång tills någon kvitterar).</summary>
    public static async Task AlertIfTamperedAsync(AppDbContext db, SecurityAlerts alerts, Conversation c, string problem)
    {
        var detail = $"Loggen i ett medarbetarsamtal har ändrats utanför appen: {problem}";
        if (await SecurityAlerts.OpenExistsAsync(db, SecurityAlerts.LogTampered, detail, c.Id)) return;
        await alerts.RaiseAsync(new SecurityAlert
        {
            Kind = SecurityAlerts.LogTampered, Severity = SecurityAlertSeverity.Kritisk, ActorName = "Kontrollen i appen",
            SubjectResourceId = c.ResourceId, ConversationId = c.Id, Detail = detail,
            AdminDetail = "Loggen i ett medarbetarsamtal har ändrats utanför appen. Vilket samtal visas bara för funktionschefen.",
        });
    }

    /// <summary>Kontrollerar alla samtal (vid start och en gång i timmen).</summary>
    public static async Task CheckAllAsync(IServiceScopeFactory scopes, SecurityAlerts alerts, CancellationToken ct)
    {
        if (!ConversationCrypto.Available) return;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var all = await db.Conversations.AsNoTracking().Select(c => new Conversation { Id = c.Id, ResourceId = c.ResourceId })
            .ToListAsync(ct);
        foreach (var c in all)
            if (await VerifyAsync(db, c.Id, ct) is { } problem) await AlertIfTamperedAsync(db, alerts, c, problem);
    }
}

/// <summary>
/// Lager 3: ändringar som admin gör på ett konto (lösenord, SSO-koppling, resurskoppling) sparas, skrivs i åtkomstloggen
/// för kontots samtal och larmar funktionschefen. Samtalen låses tills kontots ägare har bekräftat ändringen.
/// </summary>
public static class AccountChanges
{
    public const string Password = "Nytt lösenord";
    public const string SsoLinked = "Ny SSO-koppling";
    public const string SsoUnlinked = "SSO-kopplingen borttagen";
    public const string ResourceLink = "Ny resurskoppling";

    /// <summary>Sparar ändringen och skriver den i kontots samtal. Anroparen sparar. Larmet skrivs av RaiseAsync efteråt.</summary>
    public static async Task<AccountChange> RecordAsync(AppDbContext db, User changed, ClaimsPrincipal admin, string kind)
    {
        var change = new AccountChange
        {
            UserId = changed.Id, ByUserId = admin.UserId(), ByName = admin.DisplayName(), Kind = kind, At = DateTime.UtcNow,
        };
        db.AccountChanges.Add(change);
        if (ConversationCrypto.Available)
        {
            var convs = await db.Conversations.AsNoTracking()
                .Where(c => c.EmployeeUserId == changed.Id || c.ManagerUserId == changed.Id).Select(c => c.Id).ToListAsync();
            foreach (var id in convs)
                await ConversationLog.AccessAsync(db, id, admin.UserId(), admin.DisplayName(), "Kontot ändrat av admin",
                    ConversationAccess.AuthMethod(admin), $"{kind} på kontot för {changed.DisplayName}");
        }
        return change;
    }

    /// <summary>Larmar om ändringen gäller en deltagare (medarbetare med chef, chef eller deltagare i ett samtal).</summary>
    public static async Task AlertAsync(AppDbContext db, SecurityAlerts alerts, User changed, ClaimsPrincipal admin, string kind,
        HttpContext? http, int? extraResourceId = null)
    {
        if (!await ConversationAccess.IsParticipantAsync(db, changed.Id) && extraResourceId is null) return;
        var detail = $"{kind} på kontot för {changed.DisplayName} ({changed.UserName}), gjort av {admin.DisplayName()}. " +
                     "Kontots samtal är låsta tills kontots ägare har bekräftat ändringen.";
        await alerts.RaiseAsync(new SecurityAlert
        {
            Kind = SecurityAlerts.AccountChanged, Severity = SecurityAlertSeverity.Hog,
            ActorUserId = admin.UserId(), ActorName = admin.DisplayName(),
            SubjectUserId = changed.Id, SubjectResourceId = changed.ResourceId ?? extraResourceId,
            Detail = detail, AdminDetail = detail, AuthMethod = ConversationAccess.AuthMethod(admin),
            RemoteAddress = http?.Connection.RemoteIpAddress?.ToString(),
        });
    }

    /// <summary>Ändringar på kontot som ägaren inte har bekräftat ännu.</summary>
    public static Task<List<AccountChange>> UnconfirmedAsync(AppDbContext db, int userId) =>
        db.AccountChanges.AsNoTracking().Where(c => c.UserId == userId && c.ConfirmedAt == null).OrderBy(c => c.Id).ToListAsync();
}
