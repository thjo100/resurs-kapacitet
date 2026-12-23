using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public record SecurityAlertAckDto(string By, DateTime At, string? Comment);

/// <summary>
/// Ett larm som den inloggade får se. Admin får aldrig Subject eller ConversationId för larm om samtal, bara
/// AdminDetail som text (se SecurityAlerts.ToDto).
/// </summary>
public record SecurityAlertDto(long Id, DateTime At, string Kind, SecurityAlertSeverity Severity, string Text,
    string? Actor, string? Subject, string? SubjectSlug, int? ConversationId, string? AuthMethod, string? RemoteAddress,
    bool Acknowledged, List<SecurityAlertAckDto> Acks, bool RequiresComment);

public record SecurityAlertsDto(List<SecurityAlertDto> Alerts, int New, bool ChainOk, long? LastId, string? LastHash);

public record SecurityAlertAckRequest(string? Comment);

public record SecurityAlertAnchorRequest(long? LastId, string? LastHash);

/// <summary>
/// Säkerhetslarm (v1.28): misstänkta försök att ta sig in i en medarbetares samtal syns direkt på Översikt, för
/// funktionschefen (med detaljer) och separat för admin (utan samtalsdetaljer). Larmen går inte att ändra eller ta bort:
/// det finns ingen sådan adress, tabellen har triggers som stoppar UPDATE och DELETE, och varje rad ingår i en hashkedja.
/// Kvittera lägger till en ny rad. Se docs/plan-medarbetarsamtal.md, Larm vid misstänkt intrång.
/// </summary>
public class SecurityAlerts(IServiceScopeFactory scopes, ILogger<SecurityAlerts> logger)
{
    // Larmtyperna. Texten är den som visas.
    public const string OpenAttempt = "Försök att öppna samtal";
    public const string AccountChanged = "Konto ändrat av admin";
    public const string AccountChangeDenied = "Kontoändringen var inte min";
    public const string SelfManager = "Satte sig själv som chef";
    public const string FailedLogins = "Misslyckade inloggningar";
    public const string PasswordInsteadOfSso = "Lösenord i stället för SSO";
    public const string LogTampered = "Samtalets logg ändrad utanför appen";
    public const string AlertLogTampered = "Larmloggen har ändrats utanför appen";
    public const string DeleteAttempt = "Försök att ta bort larm";
    public const string Ack = "Kvittering";

    /// <summary>Larm som inte gäller en viss person går till alla funktionschefer.</summary>
    public static bool IsGlobal(SecurityAlert a) => a.SubjectResourceId is null && a.SubjectUserId is null;

    // En skrivning i taget, så att två larm inte får samma föregångare i kedjan.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static object?[] Fields(SecurityAlert a) =>
    [
        a.At, a.Kind, a.Severity.ToString(), a.ActorUserId, a.ActorName, a.SubjectResourceId, a.SubjectUserId,
        a.ConversationId, a.AckOfAlertId, a.Detail, a.AdminDetail, a.Comment, a.AuthMethod, a.RemoteAddress,
    ];

    /// <summary>
    /// Skriver ett larm i en egen databasanslutning, så att larmet sparas även när anropet som utlöste det misslyckas.
    /// </summary>
    public async Task<SecurityAlert> RaiseAsync(SecurityAlert alert, CancellationToken ct = default)
    {
        await Gate.WaitAsync(ct);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var prev = await db.SecurityAlerts.AsNoTracking().OrderByDescending(a => a.Id).Select(a => a.Hash)
                .FirstOrDefaultAsync(ct) ?? HashChain.Genesis;
            alert.At = DateTime.SpecifyKind(new DateTime(alert.At.Ticks - alert.At.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
            alert.Detail = Cut(alert.Detail, 1000);
            alert.AdminDetail = Cut(alert.AdminDetail.Length == 0 ? alert.Detail : alert.AdminDetail, 1000);
            alert.PrevHash = prev;
            alert.Hash = HashChain.Compute(prev, Fields(alert));
            db.SecurityAlerts.Add(alert);
            await db.SaveChangesAsync(ct);
            if (alert.Kind != Ack)
                logger.LogWarning("Säkerhetslarm: {Kind} ({Severity})", alert.Kind, alert.Severity);
            return alert;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;

    /// <summary>Ett larm av samma typ och med samma text som ingen har kvitterat ännu, så att samma fel inte larmar om och om igen.</summary>
    public static async Task<bool> OpenExistsAsync(AppDbContext db, string kind, string detail, int? conversationId = null)
    {
        var ids = await db.SecurityAlerts.AsNoTracking()
            .Where(a => a.Kind == kind && a.Detail == detail && a.ConversationId == conversationId)
            .Select(a => a.Id).ToListAsync();
        if (ids.Count == 0) return false;
        var acked = await db.SecurityAlerts.AsNoTracking().Where(a => a.AckOfAlertId != null && ids.Contains(a.AckOfAlertId.Value))
            .Select(a => a.AckOfAlertId!.Value).Distinct().ToListAsync();
        return ids.Except(acked).Any();
    }

    /// <summary>Går igenom hela kedjan. Returnerar null om den stämmer, annars en beskrivning av var den bryts.</summary>
    public static async Task<string?> VerifyAsync(AppDbContext db, CancellationToken ct = default)
    {
        var rows = await db.SecurityAlerts.AsNoTracking().OrderBy(a => a.Id).ToListAsync(ct);
        var brk = HashChain.FirstBreak(rows, a => a.PrevHash, a => a.Hash, Fields);
        if (brk is not { } i) return null;
        return i == 0
            ? "Första larmet i loggen stämmer inte. Larm kan ha tagits bort eller ändrats."
            : $"Kedjan bryts efter larm nr {rows[i - 1].Id}: nr {rows[i].Id} bygger inte på larmet före. Larm kan ha tagits bort eller ändrats.";
    }

    /// <summary>Kontrollerar kedjan och larmar (en gång) om den har ändrats utanför appen.</summary>
    public async Task CheckChainAsync(CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await VerifyAsync(db, ct) is not { } problem) return;
        if (await OpenExistsAsync(db, AlertLogTampered, problem)) return;
        await RaiseAsync(new SecurityAlert
        {
            Kind = AlertLogTampered, Severity = SecurityAlertSeverity.Kritisk, ActorName = "Kontrollen i appen",
            Detail = problem,
        }, ct);
    }

    // ---------------- Vem ser vad ----------------

    public record Viewer(int UserId, bool IsAdmin, bool IsManager, int? OwnResourceId, HashSet<int> ManagedResourceIds);

    public static async Task<Viewer?> ViewerAsync(AppDbContext db, ClaimsPrincipal user)
    {
        if (user.UserId() is not { } uid) return null;
        var me = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uid && u.IsActive);
        if (me is null) return null;
        var isAdmin = user.IsInRole(nameof(UserRole.Admin));
        var isManager = user.IsInRole(Roles.Funktionschef);
        // Funktionschefen ser larm om personerna där kontot är chef, och om samtal där kontot är chef.
        var managed = (await db.Resources.AsNoTracking().Where(r => r.ManagerUserId == uid).Select(r => r.Id).ToListAsync())
            .Concat(await db.Conversations.AsNoTracking().Where(c => c.ManagerUserId == uid || c.PendingManagerUserId == uid)
                .Select(c => c.ResourceId).ToListAsync())
            .ToHashSet();
        return new Viewer(uid, isAdmin, isManager || managed.Count > 0, me.ResourceId, managed);
    }

    /// <summary>Får kontot se larmet, och i så fall med samtalsdetaljer (full) eller bara admins text?</summary>
    public static (bool Visible, bool Full) Access(Viewer v, SecurityAlert a)
    {
        // Funktionschefen för personen, och personen själv (beslut 17), ser allt.
        if (a.SubjectResourceId is { } rid && (v.ManagedResourceIds.Contains(rid) || v.OwnResourceId == rid)) return (true, true);
        if (a.SubjectUserId is { } suid && suid == v.UserId) return (true, true);
        // Larm som inte gäller en viss medarbetare går till alla funktionschefer.
        if (a.SubjectResourceId is null && v.IsManager) return (true, true);
        if (v.IsAdmin) return (true, false);
        return (false, false);
    }

    public static async Task<SecurityAlertsDto> ListAsync(AppDbContext db, Viewer v, int take = 100)
    {
        var all = await db.SecurityAlerts.AsNoTracking().OrderByDescending(a => a.Id).ToListAsync();
        var acks = all.Where(a => a.Kind == Ack && a.AckOfAlertId != null).ToLookup(a => a.AckOfAlertId!.Value);
        var resourceIds = all.Where(a => a.SubjectResourceId != null).Select(a => a.SubjectResourceId!.Value).Distinct().ToList();
        var resources = await db.Resources.AsNoTracking().Where(r => resourceIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => (r.Name, r.Slug));
        var list = new List<SecurityAlertDto>();
        var news = 0;
        foreach (var a in all.Where(a => a.Kind != Ack))
        {
            var (visible, full) = Access(v, a);
            if (!visible) continue;
            var myAck = acks[a.Id].Any(k => k.ActorUserId == v.UserId);
            if (!myAck) news++;
            if (list.Count >= take) continue;
            (string Name, string? Slug)? subject = a.SubjectResourceId is { } rid && resources.TryGetValue(rid, out var r) ? r : null;
            list.Add(new SecurityAlertDto(a.Id, a.At, a.Kind, a.Severity, full ? a.Detail : a.AdminDetail, a.ActorName,
                full ? subject?.Name : null, full ? subject?.Slug : null, full ? a.ConversationId : null, a.AuthMethod,
                a.RemoteAddress, myAck,
                acks[a.Id].OrderBy(k => k.Id).Select(k => new SecurityAlertAckDto(k.ActorName ?? "", k.At, k.Comment)).ToList(),
                a.Kind == AlertLogTampered));
        }
        // Kvittot (senaste numret och kontrollsumman) bara till funktionschefer och admin, som sparar det i webbläsaren.
        // Andra skulle annars se att det finns larm de inte får läsa, och hur många (v1.39.5).
        var last = v.IsManager || v.IsAdmin ? all.FirstOrDefault() : null;
        return new SecurityAlertsDto(list, news, await VerifyAsync(db) is null, last?.Id, last?.Hash);
    }

    // ---------------- Misslyckade inloggningar ----------------

    private static readonly ConcurrentDictionary<int, List<DateTime>> Failures = new();
    public const int FailureLimit = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);

    /// <summary>Räknar ett misslyckat försök. Returnerar true när försöken når gränsen (en gång per fönster).</summary>
    public static bool RecordFailure(int userId, DateTime now)
    {
        var list = Failures.GetOrAdd(userId, _ => []);
        lock (list)
        {
            list.RemoveAll(t => now - t > FailureWindow);
            list.Add(now);
            return list.Count == FailureLimit;
        }
    }

    public static void ResetFailures(int userId) => Failures.TryRemove(userId, out _);
}

/// <summary>Kontrollerar larmkedjan när appen startar och sedan en gång i timmen.</summary>
public class SecurityAlertMonitor(SecurityAlerts alerts, IServiceScopeFactory scopes, ILogger<SecurityAlertMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await alerts.CheckChainAsync(stoppingToken);
                await ConversationLog.CheckAllAsync(scopes, alerts, stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Kunde inte kontrollera larmloggen"); }
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
