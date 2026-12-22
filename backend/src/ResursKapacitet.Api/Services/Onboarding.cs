using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

public record ChecklistTaskDto(int Id, string Title, string? Description, ChecklistRole Role, string AssigneeName, string? AssigneeRole,
    int OffsetDays, DateOnly DueOn, string? Link, string? LinkText, string? CheckKey, bool Auto, bool Done, DateTime? DoneAt, string? DoneBy,
    bool NotNeeded, bool Overdue, bool Waiting, bool CanTick, bool IsCustom);

/// <summary>Vad den inloggade får göra med checklistan. Samma regler som i API:et, så att vyn kan dölja knappar.</summary>
public record ChecklistRightsDto(bool AddTask, bool ChangeDate, bool Announce, bool Cancel, bool Handover, bool SetBuddy);

public record ChecklistDto(int Id, ChecklistKind Kind, int ResourceId, string Name, string Slug, string? TeamName, DateOnly Date,
    bool Announced, bool Closed, DateTime StartedAt, string StartedBy, PersonRefDto? Buddy, bool IsSelf, int Done, int Total, int Overdue,
    List<ChecklistTaskDto> Tasks, ChecklistRightsDto Rights);

/// <summary>En uppgift under Att hantera på Översikt, med vem den gäller.</summary>
public record ChecklistInboxTaskDto(int ChecklistId, ChecklistKind Kind, string PersonName, string PersonSlug, DateOnly Date,
    bool CanOpen, ChecklistTaskDto Task);

/// <summary>En påminnelse som inte är en uppgift: Berätta för teamet, eller att den sista adminens konto inte stängs av.</summary>
public record ChecklistReminderDto(string Kind, int ChecklistId, string PersonName, string PersonSlug, string Text, DateOnly DueOn, bool Overdue);

public record ChecklistInboxDto(List<ChecklistDto> Mine, List<ChecklistInboxTaskDto> Tasks, List<ChecklistReminderDto> Reminders);

/// <summary>En rad i Börjar och slutar. ChecklistId null = datumet finns på personen men ingen checklista är startad.</summary>
public record ChecklistUpcomingDto(int? ChecklistId, ChecklistKind Kind, int ResourceId, string Name, string Slug, string? TeamName,
    DateOnly Date, bool Announced, int Done, int Total, int Overdue, int Handovers, bool CanStart);

/// <summary>
/// Checklistor när någon börjar eller slutar (v1.39): vem som ser vad, vem som ansvarar, kontrollerna som appen gör själv och
/// avstängningen av kontot dagen efter sista dagen. Se docs/plan-onboarding.md.
/// </summary>
public static class Onboarding
{
    public const string EntityType = "Checklista";
    public const string TemplateEntityType = "Checklistmall";
    /// <summary>Andras uppgifter syns under Att hantera så här många dagar före sitt datum.</summary>
    public const int InboxDays = 14;
    public const int UpcomingDays = 60;

    public const string CheckManager = "chef", CheckBuddy = "fadder", CheckAllocation = "tilldelning", CheckAccount = "konto",
        CheckLogin = "inloggad", CheckProfile = "profil", CheckSkills = "kompetenser", CheckPlan = "kompetensplan",
        CheckHandover = "overlamnat", CheckAccountClosed = "konto-avstangt";

    /// <summary>Kontrollerna som admin kan välja i en mall: nyckel, typ av checklista, förslag på text, roll och dag.</summary>
    public static readonly IReadOnlyList<(string Key, ChecklistKind Kind, string Title, ChecklistRole Role, int Offset)> Checks =
    [
        (CheckManager, ChecklistKind.Borjar, "Chef satt", ChecklistRole.Planerare, -14),
        (CheckBuddy, ChecklistKind.Borjar, "Fadder utsedd", ChecklistRole.Teamledare, -14),
        (CheckAllocation, ChecklistKind.Borjar, "Första tilldelningen planerad", ChecklistRole.Planerare, -7),
        (CheckAccount, ChecklistKind.Borjar, "Konto skapat och kopplat till personen", ChecklistRole.Admin, -3),
        (CheckLogin, ChecklistKind.Borjar, "Logga in i PULS", ChecklistRole.Personen, 0),
        (CheckProfile, ChecklistKind.Borjar, "Lägg upp en bild och skriv kort om dig", ChecklistRole.Personen, 4),
        (CheckSkills, ChecklistKind.Borjar, "Fyll i dina kompetenser", ChecklistRole.Personen, 14),
        (CheckPlan, ChecklistKind.Borjar, "Starta din kompetensplan", ChecklistRole.Personen, 28),
        (CheckHandover, ChecklistKind.Slutar, "Allt är överlämnat", ChecklistRole.Planerare, -7),
        (CheckAccountClosed, ChecklistKind.Slutar, "PULS-kontot stängs av", ChecklistRole.Admin, 1),
    ];

    public static readonly IReadOnlyDictionary<ChecklistRole, string> RoleNames = new Dictionary<ChecklistRole, string>
    {
        [ChecklistRole.Personen] = "Personen själv", [ChecklistRole.Chef] = "Chef", [ChecklistRole.Teamledare] = "Teamledare",
        [ChecklistRole.Planerare] = "Planerare", [ChecklistRole.Admin] = "Admin",
        [ChecklistRole.Utbildningssamordnare] = "Utbildningssamordnare",
    };

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public static string KindText(ChecklistKind k) => k == ChecklistKind.Borjar ? "Börjar" : "Slutar";

    /// <summary>Har personens sista dag passerat? Personen är kvar som aktiv till årsskiftet, så att årets siffror stämmer.</summary>
    public static bool HasLeft(Resource r, DateOnly today) => r.EndDate is { } e && e < today;

    /// <summary>Adresser i appen (/team), http(s) och mailto. Aldrig //adress, som leder till en annan webbplats.</summary>
    public static bool IsLink(string link) =>
        link.Length <= 500 && ((link.StartsWith('/') && !link.StartsWith("//") && !link.Contains('\\')) || PageEndpoints.IsLinkUrl(link));

    // ---------------- Standardmallarna ----------------

    public static async Task EnsureTemplatesAsync(AppDbContext db)
    {
        if (await db.ChecklistTemplates.AnyAsync()) return;
        db.ChecklistTemplates.AddRange(DefaultTemplates());
        await db.SaveChangesAsync();
    }

    public static List<ChecklistTemplate> DefaultTemplates()
    {
        ChecklistTemplateTask K(string key) => Checks.Where(c => c.Key == key)
            .Select(c => new ChecklistTemplateTask { Title = c.Title, Role = c.Role, OffsetDays = c.Offset, CheckKey = key }).First();
        ChecklistTemplateTask T(string title, ChecklistRole role, int offset, string? link = null, string? description = null) =>
            new() { Title = title, Role = role, OffsetDays = offset, Link = link, Description = description };
        ChecklistTemplate M(int order, ChecklistKind kind, ResourceType? type, string name, params ChecklistTemplateTask[] tasks)
        {
            for (var i = 0; i < tasks.Length; i++) tasks[i].SortOrder = i + 1;
            return new ChecklistTemplate { Kind = kind, ResourceType = type, Name = name, SortOrder = order, Tasks = [.. tasks] };
        }
        ChecklistTemplateTask Order() => T("Beställ dator och behörigheter", ChecklistRole.Teamledare, -12, null, "Görs i IT-portalen.");
        ChecklistTemplateTask Welcome() => T("Välkomstmöte och genomgång av förvaltningsobjekten", ChecklistRole.Teamledare, 1);
        ChecklistTemplateTask Safety() => T("Arbetsmiljö: risker, utrymning och hur tillbud rapporteras", ChecklistRole.Chef, 4);
        ChecklistTemplateTask Info() => T("Informationssäkerhet och personuppgifter", ChecklistRole.Teamledare, 4);
        ChecklistTemplateTask Guide() => T("Läs Kom igång i PULS", ChecklistRole.Personen, 4, "/kom-igang");
        return
        [
            M(1, ChecklistKind.Borjar, ResourceType.Intern, "Börjar – intern", K(CheckManager), K(CheckBuddy), Order(), K(CheckAllocation),
                K(CheckAccount), K(CheckLogin), Welcome(), Safety(), Info(), Guide(), T("Ta en fika med din fadder", ChecklistRole.Personen, 4),
                K(CheckProfile), K(CheckSkills), T("Läs om teamets applikationer", ChecklistRole.Personen, 14, "/applikationer"), K(CheckPlan),
                T("Förbered uppföljningen med chefen", ChecklistRole.Personen, 28),
                T("Uppföljning efter första månaden", ChecklistRole.Chef, 28)),
            M(2, ChecklistKind.Borjar, ResourceType.Konsult, "Börjar – konsult", Order(), K(CheckAllocation), K(CheckAccount), K(CheckLogin),
                Welcome(), Info(), Guide(), K(CheckProfile)),
            M(3, ChecklistKind.Borjar, ResourceType.Praktikant, "Börjar – praktikant", K(CheckBuddy), Order(), K(CheckAccount), Welcome(),
                Safety(), Info(), Guide()),
            M(4, ChecklistKind.Slutar, null, "Slutar", T("Kunskapsöverföring och överlämningsmöte", ChecklistRole.Teamledare, -14),
                T("Stäm av semester och flextid", ChecklistRole.Chef, -14), K(CheckHandover), T("Avslutningssamtal", ChecklistRole.Chef, -7),
                T("Exportera det du vill spara, t.ex. dina medarbetarsamtal", ChecklistRole.Personen, -3, "/medarbetarsamtal",
                    "Ditt PULS-konto stängs av dagen efter sista dagen."),
                T("Lämna tillbaka dator, telefon och passerkort", ChecklistRole.Personen, 0),
                T("Avsluta behörigheter i andra system", ChecklistRole.Chef, 0, null, "Görs i IT-portalen."), K(CheckAccountClosed)),
        ];
    }

    // ---------------- Den inloggade och rättigheterna ----------------

    public record Viewer(int? UserId, int? ResourceId, bool Planner, bool Admin, bool Manager, bool Coordinator);

    public static async Task<Viewer> ViewerAsync(AppDbContext db, ClaimsPrincipal user) =>
        new(user.UserId(), await CompetencyPlans.OwnResourceIdAsync(db, user), PageEndpoints.IsPlanner(user),
            user.IsInRole(nameof(UserRole.Admin)), user.IsInRole(Roles.Funktionschef), CompetencyPlans.IsCoordinator(user));

    /// <summary>Den inloggades förhållande till en checklista. Teamledaren räknas för Slutar först när det är berättat för teamet.</summary>
    public record Access(bool Self, bool Chef, bool Lead, bool Planner, bool Admin)
    {
        public bool See => Self || Chef || Lead || Planner;
        /// <summary>Får bocka av allas uppgifter.</summary>
        public bool ManageAll => Chef || Planner;
        public bool AddTask => ManageAll || Lead;
    }

    public static bool IsChef(Viewer v, Resource r) => v.Manager && v.UserId is { } uid && r.ManagerUserId == uid && v.ResourceId != r.Id;

    public static Access AccessTo(Viewer v, Checklist c, Resource r, Context ctx) => new(
        v.ResourceId is { } rid && rid == r.Id, IsChef(v, r),
        v.UserId is { } uid && ctx.LeadOf(r) == uid && IsPublic(c), v.Planner, v.Admin);

    /// <summary>Börjar är öppen för teamledaren direkt. Slutar är det först när det är berättat.</summary>
    public static bool IsPublic(Checklist c) => c.Kind == ChecklistKind.Borjar || c.AnnouncedAt is not null;

    public static ChecklistRightsDto Rights(Access a, Checklist c, Resource r)
    {
        var open = c.CancelledAt is null && c.ClosedAt is null;
        var slutar = c.Kind == ChecklistKind.Slutar;
        return new ChecklistRightsDto(open && a.AddTask,
            c.CancelledAt is null && (slutar ? a.Chef || a.Admin : a.Admin || (a.Planner && r.StartDate is null)),
            slutar && c.CancelledAt is null && c.AnnouncedAt is null && (a.Chef || a.Admin),
            open && (slutar ? a.Chef || a.Admin : a.Planner),
            slutar && c.CancelledAt is null && a.Planner,
            !slutar && open && a.AddTask);
    }

    // ---------------- Sammanhanget: konton och teamledare ----------------

    public record Account(int Id, string Name, UserRole Role, List<string> Extra, int? ResourceId);

    /// <summary>Aktiva konton, teamledarnas konton och öppna planperioder, inlästa en gång per anrop.</summary>
    public class Context
    {
        public required List<Account> Accounts { get; init; }
        public required Dictionary<int, int?> Leads { get; init; }
        public required List<CompetencyPeriod> OpenPeriods { get; init; }
        public required DateOnly Today { get; init; }

        public int? LeadOf(Resource r) => r.TeamId is { } t ? Leads.GetValueOrDefault(t) : null;
        public Account? Get(int? id) => id is { } i ? Accounts.FirstOrDefault(a => a.Id == i) : null;
    }

    public static async Task<Context> ContextAsync(AppDbContext db, DateOnly? today = null, CancellationToken ct = default)
    {
        var day = today ?? Today;
        var users = await db.Users.AsNoTracking().Where(u => u.IsActive && u.MergedIntoUserId == null)
            .Select(u => new { u.Id, u.DisplayName, u.Role, u.ExtraRoles, u.ResourceId }).ToListAsync(ct);
        return new Context
        {
            Accounts = users.Select(u => new Account(u.Id, u.DisplayName, u.Role, Roles.ParseExtra(u.ExtraRoles), u.ResourceId)).ToList(),
            Leads = await Absences.LeadUsersAsync(db, null, ct),
            OpenPeriods = (await db.CompetencyPeriods.AsNoTracking().Where(p => p.ClosedAt == null).ToListAsync(ct))
                .Where(p => CompetencyPlans.IsOpen(p, day)).ToList(),
            Today = day,
        };
    }

    public record Assignee(List<int> UserIds, string Name, string? RoleText);

    /// <summary>
    /// Vem som ansvarar just nu. Saknas chefen eller teamledarens konto går uppgiften till planerarna, och en teamledare får inte
    /// uppgifter om sig själv (de går till chefen).
    /// </summary>
    public static Assignee AssigneeOf(ChecklistRole role, Resource r, Context ctx)
    {
        Assignee Planners(string? missing)
        {
            var list = ctx.Accounts.Where(a => a.Role == UserRole.Planerare).ToList();
            if (list.Count == 0) list = ctx.Accounts.Where(a => a.Role == UserRole.Admin).ToList();
            return new Assignee(list.Select(a => a.Id).ToList(), "Planerare", missing);
        }
        Assignee One(Account a, string text) => new([a.Id], a.Name, text);
        var chef = ctx.Get(r.ManagerUserId) is { } m && m.ResourceId != r.Id ? m : null;
        switch (role)
        {
            case ChecklistRole.Personen:
                return new Assignee(ctx.Accounts.Where(a => a.ResourceId == r.Id).Select(a => a.Id).ToList(), r.Name, null);
            case ChecklistRole.Chef:
                return chef is not null ? One(chef, "chef") : Planners("chef saknas");
            case ChecklistRole.Teamledare:
                var lead = ctx.Get(ctx.LeadOf(r));
                if (lead is not null && lead.ResourceId != r.Id) return One(lead, "teamledare");
                return lead is not null && chef is not null ? One(chef, "chef") : Planners("teamledare med konto saknas");
            case ChecklistRole.Admin:
                return new Assignee(ctx.Accounts.Where(a => a.Role == UserRole.Admin).Select(a => a.Id).ToList(), "Admin", null);
            case ChecklistRole.Utbildningssamordnare:
                var list = ctx.Accounts.Where(a => a.Extra.Contains(Roles.Utbildningssamordnare)).Select(a => a.Id).ToList();
                return list.Count > 0 ? new Assignee(list, "Utbildningssamordnare", null) : Planners("samordnare saknas");
            default:
                return Planners(null);
        }
    }

    // ---------------- Vad den inloggade ser och får bocka av ----------------

    /// <summary>Raden om kompetensplanen visas bara för den som får se planen (personen, chefen, samordnare och admin).</summary>
    public static bool SeesTask(Viewer v, Access a, ChecklistTask t) =>
        t.CheckKey != CheckPlan || a.Self || a.Chef || v.Coordinator;

    /// <summary>
    /// Får bocka av: chefen, planerare och admin alla uppgifter, andra bara sina egna. Teamledaren och samordnaren har inga
    /// uppgifter i en Slutar som inte är berättad.
    /// </summary>
    public static bool CanTick(Viewer v, Access a, Checklist c, ChecklistTask t, Assignee assignee) =>
        c.CancelledAt is null && SeesTask(v, a, t) &&
        (a.ManageAll || (v.UserId is { } uid && assignee.UserIds.Contains(uid) && (t.Role == ChecklistRole.Personen || IsPublic(c))));

    /// <summary>Kompetensplanen går inte att starta förrän en planperiod som personen ingår i är öppen.</summary>
    public static bool Waits(ChecklistTask t, Resource r, Context ctx) =>
        t.CheckKey == CheckPlan && t.DoneAt is null && !t.NotNeeded && !ctx.OpenPeriods.Any(p => CompetencyPlans.InScope(p, r));

    public static bool IsFinished(ChecklistTask t) => t.DoneAt is not null || t.NotNeeded;

    private static (string? Link, string? Text) LinkOf(ChecklistTask t, Resource r)
    {
        var page = $"/person/{r.Slug}";
        return t.CheckKey switch
        {
            CheckManager => (page, "Välj chef"),
            CheckAllocation => ($"/planering?q={Uri.EscapeDataString(r.Name)}", "Öppna Planering"),
            CheckAccount => ("/admin/anvandare", "Öppna Användare"),
            CheckProfile => ($"{page}/redigera", t.Role == ChecklistRole.Personen ? "Öppna min sida" : "Öppna sidan"),
            CheckSkills => ($"{page}/redigera", "Fyll i kompetenser"),
            CheckPlan => ($"{page}/kompetensplan", "Öppna planen"),
            CheckBuddy => ($"{page}#checklista", "Välj fadder"),
            CheckHandover => ($"{page}#checklista", "Visa det som är kvar"),
            _ when t.Link == "/kom-igang" => (t.Link, "Öppna Kom igång"),
            _ => (t.Link, t.Link is null ? null : "Öppna"),
        };
    }

    public static ChecklistTaskDto TaskDto(Viewer v, Access a, Checklist c, Resource r, ChecklistTask t, Context ctx)
    {
        var who = AssigneeOf(t.Role, r, ctx);
        var (link, text) = LinkOf(t, r);
        var waits = Waits(t, r, ctx);
        // Appen stänger av kontot själv, så ingen behöver göra något.
        var self = t.CheckKey == CheckAccountClosed;
        return new ChecklistTaskDto(t.Id, t.Title, t.Description, t.Role, self ? "Sker av sig självt" : who.Name, self ? null : who.RoleText,
            t.OffsetDays, t.DueOn, link, text, t.CheckKey, t.CheckKey is not null, t.DoneAt is not null, t.DoneAt, t.DoneBy, t.NotNeeded,
            !IsFinished(t) && !waits && t.DueOn < ctx.Today, waits, CanTick(v, a, c, t, who), t.IsCustom);
    }

    public static ChecklistDto ToDto(Viewer v, Checklist c, Context ctx, PersonRefDto? buddy)
    {
        var r = c.Resource!;
        var a = AccessTo(v, c, r, ctx);
        var tasks = c.Tasks.Where(t => SeesTask(v, a, t)).OrderBy(t => t.DueOn).ThenBy(t => t.SortOrder).ThenBy(t => t.Id)
            .Select(t => TaskDto(v, a, c, r, t, ctx)).ToList();
        var counted = tasks.Where(t => !t.NotNeeded && !t.Waiting).ToList();
        return new ChecklistDto(c.Id, c.Kind, r.Id, r.Name, r.Slug ?? "", r.Team?.Name, c.Date, IsPublic(c), c.ClosedAt is not null,
            c.StartedAt, c.StartedBy, buddy, a.Self, counted.Count(t => t.Done), counted.Count, tasks.Count(t => t.Overdue), tasks,
            Rights(a, c, r));
    }

    public static async Task<Dictionary<int, PersonRefDto>> BuddiesAsync(AppDbContext db, IEnumerable<Checklist> lists, CancellationToken ct = default)
    {
        var ids = lists.Where(c => c.BuddyResourceId != null).Select(c => c.BuddyResourceId!.Value).Distinct().ToList();
        return ids.Count == 0 ? [] : (await db.Resources.AsNoTracking().Where(r => ids.Contains(r.Id)).ToListAsync(ct))
            .ToDictionary(r => r.Id, r => new PersonRefDto(r.Id, r.Name, r.Slug ?? ""));
    }

    public static PersonRefDto? BuddyOf(Checklist c, Dictionary<int, PersonRefDto> buddies) =>
        c.BuddyResourceId is { } b ? buddies.GetValueOrDefault(b) : null;

    /// <summary>Checklistorna med uppgifter, person och team. Avbrutna är aldrig med.</summary>
    public static IQueryable<Checklist> Query(AppDbContext db) =>
        db.Checklists.Include(c => c.Tasks).Include(c => c.Resource!).ThenInclude(r => r.Team).AsSplitQuery()
            .Where(c => c.CancelledAt == null);

    // ---------------- Kontrollerna ----------------

    private static async Task<bool> CheckAsync(AppDbContext db, Checklist c, Resource r, string key, Context ctx, CancellationToken ct)
    {
        switch (key)
        {
            case CheckManager: return ctx.Get(r.ManagerUserId) is not null;
            case CheckBuddy: return c.BuddyResourceId is { } b && await db.Resources.AnyAsync(x => x.Id == b, ct);
            case CheckAllocation:
                return await db.AllocationMonths.AnyAsync(m => m.Allocation!.ResourceId == r.Id && m.Hours > 0 &&
                    (m.Year > c.Date.Year || (m.Year == c.Date.Year && m.Month >= c.Date.Month)), ct);
            case CheckAccount: return ctx.Accounts.Any(a => a.ResourceId == r.Id);
            case CheckLogin: return await db.Users.AnyAsync(u => u.ResourceId == r.Id && u.IsActive && u.LastLoginAt != null, ct);
            case CheckProfile: return !string.IsNullOrWhiteSpace(r.AboutHtml) && await db.ProfilePhotos.AnyAsync(p => p.ResourceId == r.Id, ct);
            case CheckSkills: return await db.ResourceSkills.AnyAsync(s => s.ResourceId == r.Id, ct);
            case CheckPlan:
                var periods = ctx.OpenPeriods.Select(p => p.Id).ToList();
                // Planen skapas redan när sidan öppnas, även av någon annan. Startad är den när en rad är ifylld.
                return await db.CompetencyPlans.AnyAsync(p => p.ResourceId == r.Id && periods.Contains(p.PeriodId) &&
                    (p.SubmittedAt != null || p.Rows.Any(x => x.Current != null || x.Target != null)), ct);
            case CheckHandover: return !(await Handovers.FindAsync(db, c, r, ctx, ct)).Any(h => h.Blocking);
            case CheckAccountClosed: return c.AccountClosedAt is not null || (c.Date < ctx.Today && ctx.Accounts.All(a => a.ResourceId != r.Id));
            default: return false;
        }
    }

    /// <summary>
    /// Uppdaterar öppna checklistor: datumen följer personsidan, kontrollerna bockas av eller öppnas igen, och en checklista där
    /// allt är klart stängs. Körs när checklistorna läses och en gång i timmen. Listorna måste vara spårade av db.
    /// </summary>
    public static async Task SyncAsync(AppDbContext db, IEnumerable<Checklist> lists, Context ctx, CancellationToken ct = default)
    {
        foreach (var c in lists.Where(c => c.CancelledAt is null && c.ClosedAt is null))
        {
            var r = c.Resource!;
            var source = c.Kind == ChecklistKind.Borjar ? r.StartDate : c.AnnouncedAt is null ? null : r.EndDate;
            if (source is { } date && date != c.Date) MoveDate(c, date, ctx.Today);
            foreach (var t in c.Tasks.Where(t => t.CheckKey is not null && !t.NotNeeded))
            {
                var ok = await CheckAsync(db, c, r, t.CheckKey!, ctx, ct);
                if (ok) t.DoneAt ??= DateTime.UtcNow;
                else t.DoneAt = null;
            }
            CloseIfDone(c, ctx);
        }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
    }

    /// <summary>Stänger checklistan när allt är klart, eller öppnar den igen om något har ångrats.</summary>
    public static void CloseIfDone(Checklist c, Context ctx)
    {
        var done = c.Tasks.Count > 0 && c.Tasks.All(t => IsFinished(t) || Waits(t, c.Resource!, ctx))
                   && (c.Kind == ChecklistKind.Borjar ? c.Date <= ctx.Today : c.AnnouncedAt is not null && c.Date < ctx.Today);
        c.ClosedAt = done ? c.ClosedAt ?? DateTime.UtcNow : null;
    }

    /// <summary>Flyttar datumet. Uppgifternas datum följer med, och flyttas sista dagen framåt kan kontot stängas av på nytt.</summary>
    public static void MoveDate(Checklist c, DateOnly date, DateOnly today)
    {
        c.Date = date;
        foreach (var t in c.Tasks) t.DueOn = date.AddDays(t.OffsetDays);
        if (date >= today) c.AccountClosedAt = null;
    }

    // ---------------- Kontot stängs av dagen efter sista dagen ----------------

    /// <summary>Aktiva konton som hör till personen men som inte får stängas av, eftersom det är den enda aktiva adminen.</summary>
    public static bool IsLastAdmin(Resource r, Context ctx) =>
        ctx.Accounts.Any(a => a.ResourceId == r.Id && a.Role == UserRole.Admin) &&
        !ctx.Accounts.Any(a => a.ResourceId != r.Id && a.Role == UserRole.Admin);

    /// <summary>
    /// Körs en gång i timmen: uppdaterar checklistorna och stänger av kontot dagen efter sista dagen. Bara när Slutar är startad,
    /// aldrig den sista aktiva adminen, och inte om någon har markerat uppgiften som Behövs inte eller tagit bort slutdatumet.
    /// </summary>
    public static async Task RunAsync(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var lists = await Query(db).Where(c => c.ClosedAt == null).ToListAsync(ct);
        if (lists.Count == 0) return;
        var ctx = await ContextAsync(db, today, ct);
        await SyncAsync(db, lists, ctx, ct);
        var closed = false;
        foreach (var c in lists.Where(c => c.Kind == ChecklistKind.Slutar && c.Date < today && c.AccountClosedAt is null))
        {
            var r = c.Resource!;
            if (c.AnnouncedAt is not null && r.EndDate is null) continue;
            if (c.Tasks.Any(t => t.CheckKey == CheckAccountClosed && t.NotNeeded)) continue;
            // Läses på nytt för varje person, så att två admins som slutar samma dag inte stängs av båda två.
            if (IsLastAdmin(r, await ContextAsync(db, today, ct))) continue;
            foreach (var u in await db.Users.Where(u => u.ResourceId == r.Id && u.IsActive).ToListAsync(ct))
            {
                u.IsActive = false;
                db.Log("PULS", "Användare", u.Id, "Ändrad", $"Kontot för {u.DisplayName} stängdes av", resourceId: r.Id);
            }
            c.AccountClosedAt = DateTime.UtcNow;
            // Den som har slutat behöver inte bli klar med Börjar.
            foreach (var b in lists.Where(x => x.ResourceId == r.Id && x.Kind == ChecklistKind.Borjar)) Cancel(db, b);
            await db.SaveChangesAsync(ct);
            closed = true;
        }
        if (closed) await SyncAsync(db, lists, await ContextAsync(db, today, ct), ct);
    }

    /// <summary>Avbryter en checklista: öppna uppgifter tas bort. Datumet på personen lämnas till admin.</summary>
    public static void Cancel(AppDbContext db, Checklist c)
    {
        c.CancelledAt = DateTime.UtcNow;
        db.ChecklistTasks.RemoveRange(c.Tasks.Where(t => !IsFinished(t)));
    }

    // ---------------- Ändringsloggen ----------------

    /// <summary>Rader om en checklista visas bara för den som får se checklistan.</summary>
    public static async Task<IQueryable<ChangeLogEntry>> VisibleAsync(IQueryable<ChangeLogEntry> query, AppDbContext db, ClaimsPrincipal user)
    {
        if (PageEndpoints.IsPlanner(user)) return query;
        if (user.UserId() is null) return query.Where(e => e.EntityType != EntityType);
        var v = await ViewerAsync(db, user);
        var ctx = await ContextAsync(db);
        var ids = (await db.Checklists.AsNoTracking().Include(c => c.Resource).ToListAsync())
            .Where(c => AccessTo(v, c, c.Resource!, ctx).See).Select(c => c.Id).ToList();
        return query.Where(e => e.EntityType != EntityType || (e.EntityId != null && ids.Contains(e.EntityId.Value)));
    }
}

/// <summary>Kör Onboarding.RunAsync en gång i timmen, på samma sätt som kontrollen av säkerhetslarmen.</summary>
public class ChecklistMonitor(IServiceScopeFactory scopes, ILogger<ChecklistMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await Onboarding.RunAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), Onboarding.Today, stoppingToken);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Kunde inte uppdatera checklistorna"); }
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
