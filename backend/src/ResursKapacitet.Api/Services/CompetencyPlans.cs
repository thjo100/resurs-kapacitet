using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

// ---------------- DTO:er (v1.20) ----------------

public record PlanPeriodDto(int Id, string Name, DateOnly OpensOn, DateOnly DueOn, DateTime? ClosedAt, string? InstructionsHtml,
    int RecommendedMoves, DateOnly? DefaultFollowUpOn, List<ResourceType> ResourceTypes, List<int> TeamIds, bool IsOpen,
    int? Plans = null);

public record PlanPeriodRefDto(int Id, string Name, bool IsOpen);

public record PlanFollowUpDto(int Id, DateOnly Date, string AuthorName, string Text, CompetencyMoveStatus? StatusAfter);

public record PlanRowDto(int Id, CompetencyRowKind Kind, int? NodeId, string Title, string Group, CompetencyPriority? Priority,
    string? ExpectedLevel, int? Current, int? Target, int? PreviousCurrent, int? PreviousTarget, string? Result, string? Change,
    bool IsMove, string? HowText, CompetencyHindrance? Hindrance, string? HindranceText, DateOnly? FollowUpOn,
    CompetencyMoveStatus? MoveStatus, List<PlanFollowUpDto> FollowUps, List<string>? Skills = null, bool IsNew = false);

public record PlanWishDto(int Id, CompetencyWishKind Kind, int? NodeId, int? SkillId, int? ApplicationId, string Text,
    bool? StillRelevant);

public record PlanTreeRefDto(int Id, string Title);

/// <summary>
/// En persons kompetensplan. Access är "full" (personen själv, samordnare och admin) eller "wishes" (planerare: bara
/// önskemålen). Med "wishes" är raderna tomma och status, avstämning och förra planperioden null.
/// </summary>
public record CompetencyPlanDto(int Id, int ResourceId, string ResourceName, string ResourceSlug, string? TeamName,
    PlanPeriodDto Period, string Access, bool IsSelf, bool CanEdit, bool CanReview,
    PlanTreeRefDto? Tree, PlanTreeRefDto? OtherRoleTree, List<PlanTreeRefDto> Trees,
    CompetencyPlanStatus? Status, DateTime? SubmittedAt, DateTime? ReviewedAt, string? ReviewedBy, string? ReviewNotesHtml,
    bool ChangedAfterReview, DateTime? UpdatedAt, string? UpdatedBy, List<PlanRowDto> Rows, int? Moves,
    string? GoalNow, string? GoalTomorrow, string? GoalFuture, string? TargetRole,
    CompetencyTeachWillingness? TeachWillingness, string? TeachComment, Dictionary<string, string> WishComments,
    List<PlanWishDto> Wishes, string? PreviousPeriodName, List<string> Levels, List<PlanPeriodRefDto> Periods,
    DateTime? ReopenedAt = null, int NewRows = 0);

/// <summary>En rad i samordnarens lista över planerna i en planperiod.</summary>
public record PlanListItemDto(int ResourceId, string Name, string Slug, string? TeamName, int? PlanId, string Status,
    int Filled, int Total, int Moves, DateOnly? NextFollowUp, DateTime? SubmittedAt, DateTime? ReviewedAt,
    bool ChangedAfterReview, bool HasAccount, bool InScope, bool Reopened = false, int NewRows = 0);

public record PlanListDto(PlanPeriodDto? Period, List<PlanPeriodDto> Periods, List<PlanListItemDto> Plans);

public record NoteDto(int Id, string Text, int? RowId, string? RowTitle, DateTime CreatedAt, DateTime UpdatedAt);

// ---------------- Förfrågningar ----------------

public record PlanPeriodRequest(string? Name, DateOnly? OpensOn, DateOnly? DueOn, string? InstructionsHtml = null,
    int? RecommendedMoves = null, DateOnly? DefaultFollowUpOn = null, List<string>? ResourceTypes = null,
    List<int>? TeamIds = null, bool? Closed = null);

/// <summary>En rad i planen. Utan Id är det en ny egen rad. Title ändras bara på egna rader.</summary>
public record PlanRowRequest(int? Id, string? Title = null, int? Current = null, int? Target = null, string? HowText = null,
    string? Hindrance = null, string? HindranceText = null, DateOnly? FollowUpOn = null, string? MoveStatus = null);

public record PlanWishRequest(string? Kind, int? NodeId = null, int? SkillId = null, int? ApplicationId = null,
    string? Text = null, bool? StillRelevant = null);

/// <summary>
/// Sparar planen. Utelämnade fält (null) lämnas orörda. Rows och Wishes ersätter listorna när de finns med; rader från
/// trädet kan inte tas bort, men egna rader som saknas tas bort. ReviewNotesHtml sparas bara av samordnare och admin.
/// </summary>
public record CompetencyPlanRequest(int? TreeId = null, List<PlanRowRequest>? Rows = null, string? GoalNow = null,
    string? GoalTomorrow = null, string? GoalFuture = null, string? TargetRole = null, string? TeachWillingness = null,
    string? TeachComment = null, Dictionary<string, string?>? WishComments = null, List<PlanWishRequest>? Wishes = null,
    string? ReviewNotesHtml = null);

public record PlanOtherRoleRequest(int? TreeId);

/// <summary>
/// Flytta in en egen rad i trädet (v1.23): ett nytt område under ParentId, med raden som namn, eller ett befintligt område
/// (NodeId). Nyckelkompetens, kompetenstyp och prioritet gäller bara ett nytt område.
/// </summary>
public record PlanRowToTreeRequest(int? ParentId = null, int? NodeId = null, bool? IsKeyCompetency = null,
    string? CompetencyType = null, string? Priority = null);

/// <summary>Planen efter flytten, området och hur många andra planer som hade en egen rad med samma namn och kopplades.</summary>
public record PlanRowToTreeResult(CompetencyPlanDto Plan, CompetencyNodeDto Node, int OtherPlans);

public record PlanReviewRequest(bool? Reviewed = true, string? NotesHtml = null);

public record PlanFollowUpRequest(DateOnly? Date, string? Text, string? StatusAfter = null);

public record PrivateNoteRequest(string? Text, int? RowId = null);

/// <summary>Vad den inloggade får se av en persons plan.</summary>
/// <summary>Read (v1.28): funktionschefen läser sina medarbetares planer men ändrar dem inte.</summary>
public enum PlanAccess { None, Wishes, Full, Read }

/// <summary>
/// Kompetensplaner (v1.20): planperioder, planer, beräkningar och behörigheter. Samma beräkningar finns i
/// frontend/src/utils/competency.js, med samma testfall.
/// </summary>
public static class CompetencyPlans
{
    public const string EntityType = "Kompetensplan";
    public const string PeriodEntityType = "Planperiod";
    public const int NameMaxLength = 80;
    public const int TextMaxLength = 4000;
    public const int NoteMaxLength = 4000;
    public const int MaxOwnRows = 5;
    public const int MaxWishesPerKind = 20;
    public const string OwnGroup = "Egna rader";
    public const string DefaultGroup = "Nyckelkompetenser";

    public static string OtherRoleGroup(string treeTitle) => $"Mot rollen {treeTitle}";

    /// <summary>Text på flera rader: radbrytningarna behålls, men tomma rader i början och slutet och fler än en tom rad i rad tas bort.</summary>
    public static string? CleanText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var lines = value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).ToList();
        var text = string.Join('\n', lines).Trim();
        while (text.Contains("\n\n\n")) text = text.Replace("\n\n\n", "\n\n");
        return text;
    }

    // ---------------- Beräkningar ----------------

    /// <summary>Förväntad nivå från prioriteten: Hög 4–5, Medel 3, Låg 1–2, Ingen 0.</summary>
    public static string? ExpectedLevel(CompetencyPriority? p) => p switch
    {
        CompetencyPriority.Hog => "4–5",
        CompetencyPriority.Medel => "3",
        CompetencyPriority.Lag => "1–2",
        CompetencyPriority.Ingen => "0",
        _ => null,
    };

    /// <summary>
    /// Förändringen från Nu till Mål: 0 Ingen förändring, 1 steg Liten, 2 Medel och 3 eller fler Stor ökad kunskap.
    /// Nedåt blir det nedtrappning. Null när Nu eller Mål saknas.
    /// </summary>
    public static string? Change(int? current, int? target)
    {
        if (current is not { } c || target is not { } t) return null;
        var d = t - c;
        if (d == 0) return "Ingen förändring";
        var size = Math.Abs(d) switch { 1 => "Liten", 2 => "Medel", _ => "Stor" };
        return d > 0 ? $"{size} ökad kunskap" : $"{size} nedtrappning";
    }

    /// <summary>En förflyttning är en rad där Mål skiljer sig från Nu.</summary>
    public static bool IsMove(int? current, int? target) => current is { } c && target is { } t && c != t;

    /// <summary>
    /// Nåddes förra målet? Uppnått när Nu har nått förra målet, Delvis när Nu har rört sig åt rätt håll från förra
    /// årets Nu, annars Inte uppnått. Null när förra året inte var en förflyttning eller Nu saknas.
    /// </summary>
    public static string? Result(int? previousCurrent, int? previousTarget, int? current)
    {
        if (previousTarget is not { } pt || current is not { } c) return null;
        if (previousCurrent is { } pc && pc == pt) return null;
        var down = previousCurrent is { } pc2 && pt < pc2;
        if (down ? c <= pt : c >= pt) return "Uppnått";
        if (previousCurrent is { } p && (down ? c < p : c > p)) return "Delvis";
        return "Inte uppnått";
    }

    public static bool IsFilled(CompetencyPlanRow r) => r.Current is not null || r.Target is not null;

    public static int Moves(IEnumerable<CompetencyPlanRow> rows) => rows.Count(r => IsMove(r.Current, r.Target));

    public static string StatusLabel(CompetencyPlanStatus s) => s switch
    {
        CompetencyPlanStatus.Inlamnad => "Inlämnad",
        CompetencyPlanStatus.Avstamd => "Avstämd",
        _ => "Utkast",
    };

    public static string MoveStatusLabel(CompetencyMoveStatus? s) => s switch
    {
        CompetencyMoveStatus.Planerad => "Planerad",
        CompetencyMoveStatus.Pagar => "Pågår",
        CompetencyMoveStatus.Klar => "Klar",
        CompetencyMoveStatus.Pausad => "Pausad",
        CompetencyMoveStatus.Struken => "Struken",
        _ => "",
    };

    public static string HindranceLabel(CompetencyHindrance? h) => h switch
    {
        CompetencyHindrance.Tiden => "Tiden räckte inte",
        CompetencyHindrance.Uppdragen => "Uppdragen gav inget tillfälle",
        CompetencyHindrance.IngenKurs => "Ingen passande kurs",
        CompetencyHindrance.Prioriteringar => "Ändrade prioriteringar",
        CompetencyHindrance.Annat => "Annat",
        _ => "",
    };

    public static string WishKindLabel(CompetencyWishKind k) => k switch
    {
        CompetencyWishKind.VillInte => "Vill inte jobba med",
        CompetencyWishKind.Mindre => "Vill göra mindre",
        CompetencyWishKind.Mer => "Vill göra mer",
        CompetencyWishKind.ByggaUpp => "Vill hjälpa till att bygga upp",
        _ => "Kan hålla kurser i",
    };

    public static string TeachLabel(CompetencyTeachWillingness? t) => t switch
    {
        CompetencyTeachWillingness.Garna => "Gärna",
        CompetencyTeachWillingness.KanTankaMig => "Kan tänka mig",
        CompetencyTeachWillingness.HelstInte => "Helst inte",
        _ => "",
    };

    private static bool TryEnum<T>(string? text, out T? value) where T : struct, Enum
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (Enum.TryParse<T>(text.Trim(), true, out var v) && Enum.IsDefined(v)) { value = v; return true; }
        return false;
    }

    // ---------------- Planperioder ----------------

    public static bool IsOpen(CompetencyPeriod p, DateOnly today) => p.ClosedAt is null && p.OpensOn <= today;

    public static List<ResourceType> Types(CompetencyPeriod p)
    {
        var list = (p.ResourceTypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => Enum.TryParse<ResourceType>(t, out var v) ? v : (ResourceType?)null)
            .OfType<ResourceType>().Distinct().ToList();
        return list.Count == 0 ? [ResourceType.Intern] : list;
    }

    public static List<int> TeamIds(CompetencyPeriod p) =>
        (p.TeamIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => int.TryParse(t, out var v) ? v : 0).Where(v => v > 0).Distinct().ToList();

    /// <summary>Vilka som ingår: aktiva resurser av periodens typer (från start Intern) i periodens team (alla om inget valts).</summary>
    public static bool InScope(CompetencyPeriod p, Resource r)
    {
        if (!r.IsActive || !Types(p).Contains(r.Type)) return false;
        var teams = TeamIds(p);
        return teams.Count == 0 || (r.TeamId is { } t && teams.Contains(t));
    }

    public static PlanPeriodDto ToDto(CompetencyPeriod p, DateOnly today, int? plans = null) => new(p.Id, p.Name, p.OpensOn,
        p.DueOn, p.ClosedAt, p.InstructionsHtml, p.RecommendedMoves, p.DefaultFollowUpOn, Types(p), TeamIds(p),
        IsOpen(p, today), plans);

    public static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Planperioden som gäller nu: den senaste som har öppnat och inte är stängd.</summary>
    public static Task<CompetencyPeriod?> CurrentPeriodAsync(AppDbContext db, DateOnly today) =>
        db.CompetencyPeriods.AsNoTracking().Where(p => p.ClosedAt == null && p.OpensOn <= today)
            .OrderByDescending(p => p.OpensOn).ThenByDescending(p => p.Id).FirstOrDefaultAsync();

    /// <summary>Kontrollerar och sparar en planperiod. Returnerar ett fel eller null.</summary>
    public static string? Apply(CompetencyPeriod p, PlanPeriodRequest req, AppDbContext db)
    {
        var name = Competency.Clean(req.Name);
        if (name is null) return "Planperioden behöver ett namn.";
        if (name.Length > NameMaxLength) return $"Namnet får vara högst {NameMaxLength} tecken.";
        if (req.OpensOn is not { } opens || req.DueOn is not { } due) return "Ange när planperioden öppnar och sista dag.";
        if (due < opens) return "Sista dag kan inte vara före öppningsdagen.";
        if (req.RecommendedMoves is { } rm && rm is < 1 or > 20) return "Rekommenderat antal förflyttningar ska vara 1–20.";
        if (db.CompetencyPeriods.Local.Concat(db.CompetencyPeriods.AsNoTracking())
            .Any(x => x.Id != p.Id && x.Name.ToLower() == name.ToLower()))
            return $"Det finns redan en planperiod som heter {name}.";
        var types = new List<ResourceType>();
        foreach (var t in req.ResourceTypes ?? [])
        {
            if (!Enum.TryParse<ResourceType>(t, true, out var rt)) return $"Okänd resurstyp: {t}.";
            types.Add(rt);
        }
        string? instructions;
        try { instructions = RichText.Sanitize(req.InstructionsHtml); }
        catch (RichText.TooLongException e) { return e.Message; }

        p.Name = name;
        p.OpensOn = opens;
        p.DueOn = due;
        p.InstructionsHtml = instructions;
        p.RecommendedMoves = req.RecommendedMoves ?? p.RecommendedMoves;
        p.DefaultFollowUpOn = req.DefaultFollowUpOn;
        p.ResourceTypes = req.ResourceTypes is null ? p.ResourceTypes
            : types.Count == 0 || types.SequenceEqual([ResourceType.Intern]) ? null : string.Join(',', types.Distinct());
        if (req.TeamIds is not null)
            p.TeamIds = req.TeamIds.Count == 0 ? null : string.Join(',', req.TeamIds.Where(i => i > 0).Distinct());
        if (req.Closed is { } closed) p.ClosedAt = closed ? p.ClosedAt ?? DateTime.UtcNow : null;
        return null;
    }

    // ---------------- Behörighet ----------------

    public static bool IsCoordinator(ClaimsPrincipal user) =>
        user.IsInRole(Roles.Utbildningssamordnare) || user.IsInRole(nameof(UserRole.Admin));

    public static bool IsPlanner(ClaimsPrincipal user) =>
        user.IsInRole(nameof(UserRole.Planerare)) || user.IsInRole(nameof(UserRole.Admin));

    /// <summary>Resursen som den inloggades konto hör till, om kontot är aktivt.</summary>
    public static async Task<int?> OwnResourceIdAsync(AppDbContext db, ClaimsPrincipal user)
    {
        if (user.UserId() is not { } uid) return null;
        return await db.Users.AsNoTracking().Where(u => u.Id == uid && u.IsActive).Select(u => u.ResourceId).FirstOrDefaultAsync();
    }

    /// <summary>
    /// Personen själv, samordnare och admin ser hela planen. Planerare ser bara önskemålen. Alla andra ser ingenting
    /// och får 404, så att det inte går att se om en plan finns.
    /// </summary>
    public static async Task<(PlanAccess Access, bool IsSelf)> AccessAsync(AppDbContext db, ClaimsPrincipal user, int resourceId)
    {
        if (user.Identity?.IsAuthenticated != true) return (PlanAccess.None, false);
        var self = await OwnResourceIdAsync(db, user) == resourceId;
        if (self || IsCoordinator(user)) return (PlanAccess.Full, self);
        // Funktionschefen ser kompetensplan och önskemål för sina medarbetare (v1.28), aldrig Mina anteckningar.
        if (user.IsInRole(Roles.Funktionschef) && user.UserId() is { } uid &&
            await db.Resources.AsNoTracking().AnyAsync(r => r.Id == resourceId && r.ManagerUserId == uid))
            return (PlanAccess.Read, false);
        return (IsPlanner(user) ? PlanAccess.Wishes : PlanAccess.None, false);
    }

    /// <summary>
    /// Ändringsloggen: rader om kompetensplaner visas bara för samordnare, admin och personen själv. Rader om checklistor
    /// (v1.39) visas bara för den som får se checklistan.
    /// </summary>
    public static async Task<IQueryable<ChangeLogEntry>> VisibleAsync(IQueryable<ChangeLogEntry> query, AppDbContext db,
        ClaimsPrincipal user)
    {
        query = await Onboarding.VisibleAsync(query, db, user);
        if (IsCoordinator(user)) return query;
        var own = await OwnResourceIdAsync(db, user);
        return query.Where(c => c.EntityType != EntityType || (own != null && c.ResourceId == own));
    }

    // ---------------- Träd och rader ----------------

    /// <summary>Nyckelkompetenserna i ett träd, i trädets ordning (uppifrån och ned).</summary>
    public static List<CompetencyNode> KeyCompetencies(IReadOnlyList<CompetencyNode> nodes, int treeId)
    {
        var children = nodes.Where(n => n.ParentId is not null).GroupBy(n => n.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(n => n.SortOrder).ThenBy(n => n.Id).ToList());
        var result = new List<CompetencyNode>();
        void Walk(int id)
        {
            foreach (var c in children.GetValueOrDefault(id) ?? [])
            {
                if (c.IsKeyCompetency) result.Add(c);
                Walk(c.Id);
            }
        }
        Walk(treeId);
        return result;
    }

    public static List<CompetencyNode> Roots(IEnumerable<CompetencyNode> nodes) =>
        nodes.Where(n => n.ParentId is null).OrderBy(n => n.SortOrder).ThenBy(n => n.Id).ToList();

    /// <summary>Trädet som en ny plan använder: det första som har nyckelkompetenser, annars det första trädet.</summary>
    public static int? DefaultTree(IReadOnlyList<CompetencyNode> nodes)
    {
        var roots = Roots(nodes);
        return roots.FirstOrDefault(r => KeyCompetencies(nodes, r.Id).Count > 0)?.Id ?? roots.FirstOrDefault()?.Id;
    }

    private static string GroupOf(CompetencyNode n) =>
        string.IsNullOrWhiteSpace(n.CompetencyType) ? DefaultGroup : n.CompetencyType!;

    private static bool IsEmpty(CompetencyPlanRow r) => r.Current is null && r.Target is null && r.PreviousTarget is null
        && string.IsNullOrWhiteSpace(r.HowText) && r.FollowUps.Count == 0;

    /// <summary>
    /// Håller raderna i takt med trädet: nya nyckelkompetenser läggs till, namn och rubrik följer trädet, och tomma rader
    /// för områden som inte längre är nyckelkompetenser tas bort. Ordningen blir trädets, sedan annan roll och egna rader.
    /// </summary>
    public static void SyncRows(CompetencyPlan plan, IReadOnlyList<CompetencyNode> nodes, AppDbContext db)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        if (plan.TreeId is { } t && !byId.ContainsKey(t)) plan.TreeId = null;
        if (plan.OtherRoleTreeId is { } o && !byId.ContainsKey(o)) plan.OtherRoleTreeId = null;

        void Sync(CompetencyRowKind kind, int? treeId, Func<CompetencyNode, string> group)
        {
            var keys = treeId is { } id ? KeyCompetencies(nodes, id) : [];
            var keyIds = keys.Select(k => k.Id).ToHashSet();
            foreach (var row in plan.Rows.Where(r => r.Kind == kind).ToList())
            {
                if (row.NodeId is { } nid && keyIds.Contains(nid))
                {
                    var node = byId[nid];
                    row.Title = node.Title;
                    row.Group = group(node);
                }
                else if (IsEmpty(row))
                {
                    plan.Rows.Remove(row);
                    if (row.Id != 0) db.CompetencyPlanRows.Remove(row);
                }
            }
            foreach (var k in keys.Where(k => plan.Rows.All(r => r.NodeId != k.Id || r.Kind != kind)))
            {
                // En egen rad som är kopplad till området blir raden från trädet, med det som är ifyllt (v1.23).
                if (plan.Rows.FirstOrDefault(r => r.Kind == CompetencyRowKind.Egen && r.NodeId == k.Id) is { } own)
                {
                    own.Kind = kind;
                    own.Title = k.Title;
                    own.Group = group(k);
                }
                else plan.Rows.Add(new CompetencyPlanRow { Kind = kind, NodeId = k.Id, Title = k.Title, Group = group(k), AddedAt = DateTime.UtcNow });
            }
        }

        Sync(CompetencyRowKind.Trad, plan.TreeId, GroupOf);
        var otherTitle = plan.OtherRoleTreeId is { } ot ? byId[ot].Title : "";
        Sync(CompetencyRowKind.AnnanRoll, plan.OtherRoleTreeId, _ => OtherRoleGroup(otherTitle));
        Order(plan, nodes);
    }

    /// <summary>
    /// Flytta in i trädet (v1.23): kopplar en egen rad till ett område i kompetensmatrisen. Är området en nyckelkompetens i
    /// planens träd, eller i trädet för den andra rollen, blir raden en rad från det trädet och behåller det som är ifyllt.
    /// Annars står raden kvar under Egna rader, men får områdets namn och prioritet. En tom rad för samma område tas bort.
    /// Returnerar ett fel eller null.
    /// </summary>
    public static string? LinkOwnRow(CompetencyPlan plan, CompetencyPlanRow row, CompetencyNode node,
        IReadOnlyList<CompetencyNode> nodes, AppDbContext db)
    {
        if (row.Kind != CompetencyRowKind.Egen) return "Bara egna rader kan flyttas in i trädet.";
        var byId = nodes.ToDictionary(n => n.Id);
        var root = Competency.RootOf(byId, node.Id);
        var kind = !node.IsKeyCompetency ? CompetencyRowKind.Egen
            : root == plan.TreeId ? CompetencyRowKind.Trad
            : root == plan.OtherRoleTreeId ? CompetencyRowKind.AnnanRoll
            : CompetencyRowKind.Egen;
        if (plan.Rows.FirstOrDefault(r => r != row && r.NodeId == node.Id && r.Kind == kind) is { } other)
        {
            if (!IsEmpty(other)) return $"Planen har redan en rad för {node.Title}.";
            plan.Rows.Remove(other);
            if (other.Id != 0) db.CompetencyPlanRows.Remove(other);
        }
        row.Kind = kind;
        row.NodeId = node.Id;
        row.Title = node.Title;
        row.Group = kind switch
        {
            CompetencyRowKind.Trad => GroupOf(node),
            CompetencyRowKind.AnnanRoll => OtherRoleGroup(byId[root].Title),
            _ => OwnGroup,
        };
        Order(plan, nodes);
        return null;
    }

    /// <summary>Sorterar raderna: trädets rader grupperade på kompetenstyp i typernas ordning, sedan annan roll och egna rader.</summary>
    public static void Order(CompetencyPlan plan, IReadOnlyList<CompetencyNode> nodes, IList<string>? types = null)
    {
        var position = new Dictionary<int, int>();
        foreach (var root in Roots(nodes))
            foreach (var (n, i) in KeyCompetencies(nodes, root.Id).Select((n, i) => (n, i)))
                position[n.Id] = i;
        int Pos(CompetencyPlanRow r) => r.NodeId is { } n && position.TryGetValue(n, out var p) ? p : 10_000 + r.SortOrder;
        // Utan typernas ordning kommer kompetenstyperna i den ordning de först förekommer i trädet, så att en typ
        // aldrig delas i två grupper (t.ex. en ny nyckelkompetens sist i trädet).
        var firstSeen = plan.Rows.Where(r => r.Kind == CompetencyRowKind.Trad).GroupBy(r => r.Group)
            .ToDictionary(g => g.Key, g => g.Min(Pos));
        int TypeIndex(string g) => types?.IndexOf(g) is >= 0 and var i ? i : 100_000 + firstSeen.GetValueOrDefault(g);
        var ordered = plan.Rows
            .OrderBy(r => r.Kind)
            .ThenBy(r => r.Kind == CompetencyRowKind.Trad ? TypeIndex(r.Group) : 0)
            .ThenBy(r => r.Kind == CompetencyRowKind.Egen ? r.SortOrder : r.NodeId is { } n && position.TryGetValue(n, out var p) ? p : 10_000 + r.SortOrder)
            .ThenBy(r => r.Id).ToList();
        for (var i = 0; i < ordered.Count; i++) ordered[i].SortOrder = i;
    }

    /// <summary>
    /// Skapar en ny plan. Raderna kommer från trädets nyckelkompetenser. Från personens plan i förra planperioden kommer
    /// förra årets Nu och Mål, rader mot en annan roll, egna rader och önskemålen (med rutan Fortfarande aktuellt).
    /// </summary>
    public static async Task<CompetencyPlan> CreateAsync(AppDbContext db, CompetencyPeriod period, int resourceId,
        IReadOnlyList<CompetencyNode> nodes, string actor)
    {
        var previous = await PreviousPlanAsync(db, period, resourceId);
        var byId = nodes.ToDictionary(n => n.Id);
        var plan = new CompetencyPlan
        {
            ResourceId = resourceId,
            PeriodId = period.Id,
            TreeId = previous?.TreeId is { } pt && byId.ContainsKey(pt) && byId[pt].ParentId is null ? pt : DefaultTree(nodes),
            OtherRoleTreeId = previous?.OtherRoleTreeId is { } po && byId.ContainsKey(po) ? po : null,
            UpdatedBy = actor,
        };
        if (plan.OtherRoleTreeId == plan.TreeId) plan.OtherRoleTreeId = null;
        if (previous is not null)
        {
            plan.GoalNow = previous.GoalNow;
            plan.GoalTomorrow = previous.GoalTomorrow;
            plan.GoalFuture = previous.GoalFuture;
            plan.TargetRole = previous.TargetRole;
            plan.TeachWillingness = previous.TeachWillingness;
            plan.TeachComment = previous.TeachComment;
            plan.WishComments = previous.WishComments;
            foreach (var w in previous.Wishes.OrderBy(w => w.SortOrder))
                plan.Wishes.Add(new CompetencyPlanWish
                {
                    Kind = w.Kind, NodeId = w.NodeId, SkillId = w.SkillId, ApplicationId = w.ApplicationId, Text = w.Text,
                    StillRelevant = true, SortOrder = w.SortOrder,
                });
            // Rader mot en annan roll och egna rader följer med, med förra målet.
            foreach (var r in previous.Rows.Where(r => r.Kind != CompetencyRowKind.Trad).OrderBy(r => r.SortOrder))
            {
                if (r.Kind == CompetencyRowKind.AnnanRoll && plan.OtherRoleTreeId is null) continue;
                plan.Rows.Add(new CompetencyPlanRow
                {
                    Kind = r.Kind, NodeId = r.NodeId, Title = r.Title, Group = r.Group, SortOrder = r.SortOrder,
                    PreviousCurrent = r.Current, PreviousTarget = r.Target, AddedAt = DateTime.UtcNow,
                });
            }
        }
        SyncRows(plan, nodes, db);
        if (previous is not null)
            foreach (var row in plan.Rows.Where(r => r.Kind != CompetencyRowKind.Egen && r.NodeId is not null))
                if (previous.Rows.FirstOrDefault(p => p.NodeId == row.NodeId) is { } p)
                {
                    row.PreviousCurrent = p.Current;
                    row.PreviousTarget = p.Target;
                }
        db.CompetencyPlans.Add(plan);
        return plan;
    }

    /// <summary>Personens plan i den senaste planperioden före den här.</summary>
    public static async Task<CompetencyPlan?> PreviousPlanAsync(AppDbContext db, CompetencyPeriod period, int resourceId) =>
        await db.CompetencyPlans.AsNoTracking().Include(p => p.Rows).Include(p => p.Wishes).Include(p => p.Period)
            .Where(p => p.ResourceId == resourceId && p.PeriodId != period.Id &&
                        (p.Period!.OpensOn < period.OpensOn || (p.Period.OpensOn == period.OpensOn && p.PeriodId < period.Id)))
            .OrderByDescending(p => p.Period!.OpensOn).ThenByDescending(p => p.PeriodId).FirstOrDefaultAsync();

    public static IQueryable<CompetencyPlan> WithDetails(this IQueryable<CompetencyPlan> q) =>
        q.Include(p => p.Rows).ThenInclude(r => r.FollowUps).Include(p => p.Wishes).Include(p => p.Period);

    // ---------------- DTO ----------------

    public static Dictionary<string, string> ReadComments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    public static bool ChangedAfterReview(CompetencyPlan p) =>
        p.Status == CompetencyPlanStatus.Avstamd && p.ReviewedAt is { } r && p.UpdatedAt > r.AddSeconds(5);

    /// <summary>
    /// Nytt sedan inlämningen (v1.34): en rad från trädet som kom in i planen efter att den lämnades in, t.ex. en
    /// nyckelkompetens som utbildningssamordnaren har lagt till. Egna rader räknas inte. Märket försvinner när planen
    /// lämnas in igen.
    /// </summary>
    public static bool IsNewSinceSubmit(CompetencyPlan plan, CompetencyPlanRow r) =>
        r.Kind != CompetencyRowKind.Egen && plan.SubmittedAt is { } s && r.AddedAt is { } a && a > s;

    public static int NewRows(CompetencyPlan plan) => plan.Rows.Count(r => IsNewSinceSubmit(plan, r));

    /// <summary>Planen har öppnats igen efter inlämningen och inte lämnats in på nytt.</summary>
    public static bool IsReopened(CompetencyPlan plan) =>
        plan.Status == CompetencyPlanStatus.Utkast && plan.ReopenedAt is not null && plan.SubmittedAt is not null;

    public static PlanRowDto ToDto(CompetencyPlanRow r, IReadOnlyDictionary<int, CompetencyNode> byId,
        Func<int, List<string>>? skills = null, CompetencyPlan? plan = null)
    {
        var priority = r.NodeId is { } n && byId.TryGetValue(n, out var node) ? node.Priority : null;
        return new PlanRowDto(r.Id, r.Kind, r.NodeId, r.Title, r.Group, priority, ExpectedLevel(priority), r.Current, r.Target,
            r.PreviousCurrent, r.PreviousTarget, Result(r.PreviousCurrent, r.PreviousTarget, r.Current), Change(r.Current, r.Target),
            IsMove(r.Current, r.Target), r.HowText, r.Hindrance, r.HindranceText, r.FollowUpOn, r.MoveStatus,
            r.FollowUps.OrderBy(f => f.Date).ThenBy(f => f.Id)
                .Select(f => new PlanFollowUpDto(f.Id, f.Date, f.AuthorName, f.Text, f.StatusAfter)).ToList(),
            r.NodeId is { } id && skills is not null ? skills(id) : null, plan is not null && IsNewSinceSubmit(plan, r));
    }

    /// <summary>
    /// Personens kompetenser per område (v1.25): de kompetenser i katalogen som personen har valt och som är kopplade
    /// till området eller något område under det. Underlag när man sätter Nu och Mål. Tom funktion om personen döljer
    /// sina kompetenser och det inte är personen själv som läser.
    /// </summary>
    public static async Task<Func<int, List<string>>> SkillsByNodeAsync(AppDbContext db, Resource resource, bool isSelf,
        IReadOnlyList<CompetencyNode> nodes)
    {
        var hidden = Sections.Parse(resource.HiddenSections, PersonPages.Sections).Contains(PersonPages.Skills);
        if (hidden && !isSelf) return _ => [];
        var own = await db.ResourceSkills.AsNoTracking().Where(l => l.ResourceId == resource.Id)
            .OrderBy(l => l.SortOrder).Select(l => new { l.SkillId, l.Skill!.Name }).ToListAsync();
        if (own.Count == 0) return _ => [];
        var ownIds = own.Select(o => o.SkillId).ToHashSet();
        var links = (await db.CompetencyNodeSkills.AsNoTracking().Where(l => ownIds.Contains(l.SkillId)).ToListAsync())
            .ToLookup(l => l.NodeId, l => l.SkillId);
        var children = nodes.ToLookup(n => n.ParentId);
        var cache = new Dictionary<int, List<string>>();
        return nodeId =>
        {
            if (cache.TryGetValue(nodeId, out var hit)) return hit;
            var ids = new HashSet<int>();
            var seen = new HashSet<int>();
            var stack = new Stack<int>([nodeId]);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (!seen.Add(n)) continue;
                ids.UnionWith(links[n]);
                foreach (var c in children[n]) stack.Push(c.Id);
            }
            return cache[nodeId] = own.Where(o => ids.Contains(o.SkillId)).Select(o => o.Name).ToList();
        };
    }

    public static async Task<CompetencyPlanDto> ToDtoAsync(AppDbContext db, CompetencyPlan plan, Resource resource,
        PlanAccess access, bool isSelf, bool coordinator, IReadOnlyList<CompetencyNode> nodes, AppSettings settings)
    {
        var today = Today();
        var byId = nodes.ToDictionary(n => n.Id);
        var full = access is PlanAccess.Full or PlanAccess.Read;
        var period = plan.Period!;
        var canEdit = access == PlanAccess.Full && period.ClosedAt is null;
        PlanTreeRefDto? Ref(int? id) => id is { } i && byId.TryGetValue(i, out var n) ? new PlanTreeRefDto(n.Id, n.Title) : null;
        var periods = full
            ? await db.CompetencyPlans.AsNoTracking().Where(p => p.ResourceId == resource.Id)
                .Select(p => p.Period!).OrderByDescending(p => p.OpensOn).ToListAsync()
            : [];
        string? previousName = null;
        if (full) previousName = (await PreviousPlanAsync(db, period, resource.Id))?.Period?.Name;
        var skills = full ? await SkillsByNodeAsync(db, resource, isSelf, nodes) : null;

        return new CompetencyPlanDto(plan.Id, resource.Id, resource.Name, resource.Slug ?? "", resource.Team?.Name,
            ToDto(period, today), full ? "full" : "wishes", isSelf, canEdit, access == PlanAccess.Full && coordinator,
            full ? Ref(plan.TreeId) : null, full ? Ref(plan.OtherRoleTreeId) : null,
            full ? Roots(nodes).Select(r => new PlanTreeRefDto(r.Id, r.Title)).ToList() : [],
            full ? plan.Status : null, full ? plan.SubmittedAt : null, full ? plan.ReviewedAt : null,
            full ? plan.ReviewedBy : null, full ? plan.ReviewNotesHtml : null, full && ChangedAfterReview(plan),
            full ? plan.UpdatedAt : null, full ? plan.UpdatedBy : null,
            full ? plan.Rows.OrderBy(r => r.SortOrder).Select(r => ToDto(r, byId, skills, plan)).ToList() : [],
            full ? Moves(plan.Rows) : null,
            plan.GoalNow, plan.GoalTomorrow, plan.GoalFuture, plan.TargetRole, plan.TeachWillingness, plan.TeachComment,
            ReadComments(plan.WishComments),
            plan.Wishes.OrderBy(w => w.Kind).ThenBy(w => w.SortOrder)
                .Select(w => new PlanWishDto(w.Id, w.Kind, w.NodeId, w.SkillId, w.ApplicationId, w.Text, w.StillRelevant)).ToList(),
            previousName, Competency.Levels(settings),
            periods.Select(p => new PlanPeriodRefDto(p.Id, p.Name, IsOpen(p, today))).ToList(),
            full ? plan.ReopenedAt : null, full ? NewRows(plan) : 0);
    }

    // ---------------- Spara ----------------

    /// <summary>Sparar raderna och önskemålen. Returnerar ett fel eller null.</summary>
    public static string? Apply(CompetencyPlan plan, CompetencyPlanRequest req, IReadOnlyList<CompetencyNode> nodes,
        AppDbContext db, ISet<int> skillIds, ISet<int> applicationIds)
    {
        var byId = nodes.ToDictionary(n => n.Id);
        if (req.TreeId is { } treeId && treeId != plan.TreeId)
        {
            if (!byId.TryGetValue(treeId, out var tree) || tree.ParentId is not null) return "Trädet finns inte.";
            if (treeId == plan.OtherRoleTreeId) return "Trädet används redan för raderna mot en annan roll.";
            plan.TreeId = treeId;
            foreach (var row in plan.Rows.Where(r => r.Kind == CompetencyRowKind.Trad && IsEmpty(r)).ToList())
            {
                plan.Rows.Remove(row);
                if (row.Id != 0) db.CompetencyPlanRows.Remove(row);
            }
            SyncRows(plan, nodes, db);
        }

        if (req.Rows is not null)
        {
            var seen = new HashSet<int>();
            var own = 0;
            var order = 0;
            foreach (var rr in req.Rows)
            {
                CompetencyPlanRow row;
                if (rr.Id is { } id)
                {
                    row = plan.Rows.FirstOrDefault(r => r.Id == id)!;
                    if (row is null) return "Raden finns inte i planen. Ladda om sidan.";
                    if (!seen.Add(id)) return "En rad förekommer flera gånger.";
                }
                else
                {
                    row = new CompetencyPlanRow { Kind = CompetencyRowKind.Egen, Group = OwnGroup, AddedAt = DateTime.UtcNow };
                    plan.Rows.Add(row);
                }
                // En egen rad som är kopplad till ett område (v1.23) har områdets namn.
                if (row.Kind == CompetencyRowKind.Egen && row.NodeId is { } linked && byId.ContainsKey(linked))
                {
                    own++;
                    row.SortOrder = 1000 + order++;
                }
                else if (row.Kind == CompetencyRowKind.Egen)
                {
                    own++;
                    var title = Competency.Clean(rr.Title);
                    if (title is null) return "En egen rad behöver ett namn.";
                    if (title.Length > Competency.TitleMaxLength) return $"Namnet får vara högst {Competency.TitleMaxLength} tecken.";
                    row.Title = title;
                    row.SortOrder = 1000 + order++;
                }
                if (rr.Current is { } c && c is < 0 or > 5) return "Nu ska vara 0–5.";
                if (rr.Target is { } t && t is < 0 or > 5) return "Mål ska vara 0–5.";
                if (!TryEnum<CompetencyHindrance>(rr.Hindrance, out var hindrance)) return $"Okänt hinder: {rr.Hindrance}.";
                if (!TryEnum<CompetencyMoveStatus>(rr.MoveStatus, out var moveStatus)) return $"Okänd status: {rr.MoveStatus}.";
                var how = CleanText(rr.HowText);
                var hindranceText = CleanText(rr.HindranceText);
                if ((how?.Length ?? 0) > TextMaxLength || (hindranceText?.Length ?? 0) > TextMaxLength)
                    return $"Texten får vara högst {TextMaxLength} tecken.";
                var wasMove = IsMove(row.Current, row.Target);
                row.Current = rr.Current;
                row.Target = rr.Target;
                row.HowText = how;
                row.Hindrance = hindrance;
                row.HindranceText = hindranceText;
                row.FollowUpOn = rr.FollowUpOn;
                row.MoveStatus = moveStatus;
                // En ny förflyttning får periodens uppföljningsdatum och status Planerad.
                if (!wasMove && IsMove(row.Current, row.Target))
                {
                    row.FollowUpOn ??= plan.Period?.DefaultFollowUpOn;
                    row.MoveStatus ??= CompetencyMoveStatus.Planerad;
                }
            }
            if (own > MaxOwnRows) return $"Högst {MaxOwnRows} egna rader.";
            // Egna rader som inte finns med tas bort. Rader från träden finns kvar.
            foreach (var row in plan.Rows.Where(r => r.Kind == CompetencyRowKind.Egen && r.Id != 0 && !seen.Contains(r.Id)).ToList())
            {
                plan.Rows.Remove(row);
                if (row.Id != 0) db.CompetencyPlanRows.Remove(row);
            }
            Order(plan, nodes);
        }

        string? Text(string? value, string? current, out string? error)
        {
            error = null;
            if (value is null) return current;
            var v = CleanText(value);
            if ((v?.Length ?? 0) > TextMaxLength) error = $"Texten får vara högst {TextMaxLength} tecken.";
            return v;
        }
        plan.GoalNow = Text(req.GoalNow, plan.GoalNow, out var e1);
        plan.GoalTomorrow = Text(req.GoalTomorrow, plan.GoalTomorrow, out var e2);
        plan.GoalFuture = Text(req.GoalFuture, plan.GoalFuture, out var e3);
        plan.TeachComment = Text(req.TeachComment, plan.TeachComment, out var e4);
        if ((e1 ?? e2 ?? e3 ?? e4) is { } textError) return textError;
        if (req.TargetRole is not null)
        {
            var role = Competency.Clean(req.TargetRole);
            if ((role?.Length ?? 0) > Competency.TitleMaxLength) return $"Rollen får vara högst {Competency.TitleMaxLength} tecken.";
            plan.TargetRole = role;
        }
        if (req.TeachWillingness is not null)
        {
            if (!TryEnum<CompetencyTeachWillingness>(req.TeachWillingness, out var teach)) return $"Okänt svar: {req.TeachWillingness}.";
            plan.TeachWillingness = teach;
        }
        if (req.WishComments is not null)
        {
            var comments = new Dictionary<string, string>();
            foreach (var (key, value) in req.WishComments)
            {
                if (!Enum.TryParse<CompetencyWishKind>(key, true, out var kind)) return $"Okänd lista: {key}.";
                var v = CleanText(value);
                if (v is null) continue;
                if (v.Length > TextMaxLength) return $"Texten får vara högst {TextMaxLength} tecken.";
                comments[kind.ToString()] = v;
            }
            plan.WishComments = comments.Count == 0 ? null : JsonSerializer.Serialize(comments);
        }

        if (req.Wishes is not null)
        {
            var wishes = new List<CompetencyPlanWish>();
            foreach (var w in req.Wishes)
            {
                if (!TryEnum<CompetencyWishKind>(w.Kind, out var kind) || kind is null) return $"Okänd lista: {w.Kind}.";
                int? nodeId = w.NodeId is { } n && byId.ContainsKey(n) ? n : null;
                int? skillId = w.SkillId is { } s && skillIds.Contains(s) ? s : null;
                int? appId = w.ApplicationId is { } a && applicationIds.Contains(a) ? a : null;
                var text = Competency.Clean(w.Text) ?? (nodeId is { } ni ? byId[ni].Title : null);
                if (text is null) return "Ett önskemål saknar text.";
                if (text.Length > Competency.TitleMaxLength) return $"Ett önskemål får vara högst {Competency.TitleMaxLength} tecken.";
                if (wishes.Any(x => x.Kind == kind && string.Equals(x.Text, text, StringComparison.OrdinalIgnoreCase))) continue;
                if (wishes.Count(x => x.Kind == kind) >= MaxWishesPerKind) return $"Högst {MaxWishesPerKind} märken per lista.";
                wishes.Add(new CompetencyPlanWish
                {
                    Kind = kind.Value, NodeId = nodeId, SkillId = skillId, ApplicationId = appId, Text = text,
                    StillRelevant = w.StillRelevant, SortOrder = wishes.Count(x => x.Kind == kind),
                });
            }
            // Behåll befintliga rader där det går, så att id:n inte byts i onödan.
            var existing = plan.Wishes.ToList();
            foreach (var old in existing)
            {
                var match = wishes.FirstOrDefault(x => x.Kind == old.Kind && string.Equals(x.Text, old.Text, StringComparison.OrdinalIgnoreCase));
                if (match is null) { plan.Wishes.Remove(old); db.CompetencyPlanWishes.Remove(old); continue; }
                old.NodeId = match.NodeId;
                old.SkillId = match.SkillId;
                old.ApplicationId = match.ApplicationId;
                old.StillRelevant = match.StillRelevant;
                old.SortOrder = match.SortOrder;
                old.Text = match.Text;
                wishes.Remove(match);
            }
            foreach (var w in wishes) plan.Wishes.Add(w);
        }
        return null;
    }

    /// <summary>
    /// Ändringsloggen för en plan: neutrala rader utan innehåll. Flera sparningar av samma person inom en halvtimme
    /// blir en rad (planen sparas automatiskt).
    /// </summary>
    public static async Task LogChangeAsync(AppDbContext db, ClaimsPrincipal user, CompetencyPlan plan, string resourceName)
    {
        var actor = user.DisplayName();
        var since = DateTime.UtcNow.AddMinutes(-30);
        var recent = await db.ChangeLog.Where(c => c.EntityType == EntityType && c.EntityId == plan.Id && c.Action == "Ändrad"
                                                   && c.User == actor && c.Timestamp > since)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync();
        if (recent is not null)
        {
            recent.Timestamp = DateTime.UtcNow;
            return;
        }
        db.Log(user, EntityType, plan.Id, "Ändrad", $"{plan.Period!.Name} för {resourceName} ändrades", resourceId: plan.ResourceId);
    }

    /// <summary>Den som är inloggad med en resurs kan lägga till anteckningar på sina egna förflyttningar.</summary>
    public static NoteDto ToDto(PrivateNote n) => new(n.Id, n.Text, n.RowId, n.Row?.Title, n.CreatedAt, n.UpdatedAt);
}
