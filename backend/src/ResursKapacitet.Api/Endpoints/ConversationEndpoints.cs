using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;
using ResursKapacitet.Api.Services.Xlsx;

namespace ResursKapacitet.Api.Endpoints;

// ---------------- DTO:er ----------------

public record ConversationPeriodDto(int Id, string Name, int Year, DateOnly OpensOn, DateOnly ClosesOn, DateOnly? FollowUpOn,
    int TemplateId, string TemplateName, int Conversations, bool CanPrune);

public record ConversationPeriodRequest(string? Name, int? Year, DateOnly? OpensOn, DateOnly? ClosesOn, DateOnly? FollowUpOn,
    int? TemplateId);

public record ConversationQuestionDto(int Id, string Group, string Text, string? Hint, ConversationQuestionKind Kind,
    List<string> Options, ConversationAudience Audience, int SortOrder);

public record ConversationQuestionRequest(int? Id, string? Group, string? Text, string? Hint, ConversationQuestionKind? Kind,
    string? Options, ConversationAudience? Audience);

public record ConversationTemplateDto(int Id, string Name, int Version, List<ConversationQuestionDto> Questions);

public record ConversationTemplateRequest(string? Name, List<ConversationQuestionRequest>? Questions);

public record ConversationListItemDto(int Id, int PeriodId, string PeriodName, int ResourceId, string ResourceName, string ResourceSlug,
    ConversationAuthor MyRole, string OtherName, ConversationStatus Status, string StatusLabel, DateTime? ScheduledAt,
    bool SharedByEmployee, bool SharedByManager, bool PendingManagerApproval);

public record ConversationAnswerDto(int QuestionId, ConversationAuthor Author, int? Value, string? Text, DateTime UpdatedAt);

public record ConversationAnswerRequest(int QuestionId, int? Value, string? Text);

public record ConversationAnswersRequest(List<ConversationAnswerRequest>? Answers);

public record ConversationRatingDto(int Id, int? AssignmentId, string Title, int? Rating, string? Comment);

public record ConversationRatingRequest(int? Id, int? AssignmentId, string? Title, int? Rating, string? Comment);

public record ConversationRatingsRequest(List<ConversationRatingRequest>? Ratings);

public record ConversationHiddenRequest(List<string>? Keys);

public record ConversationActionDto(int Id, string Text, string Owner, DateOnly? DueOn, ConversationActionStatus Status,
    string StatusLabel, int? AssignmentId, int? PlanRowId, string? Topic, bool ChangedAfterAgreement);

public record ConversationActionRequest(string? Text, string? Owner, DateOnly? DueOn, ConversationActionStatus? Status,
    int? AssignmentId, int? PlanRowId, string? Topic);

public record ConversationNotesRequest(string? Text);

public record ConversationScheduleRequest(DateTime? ScheduledAt);

public record ConversationApprovalRequest(bool Approve);

public record ConversationExportLogRequest(string? Format);

public record ConversationLogDto(int Seq, string UserName, DateTime At, string Action, string? AuthMethod, string? Detail);

public record ConversationRevisionDto(int Seq, string Field, string UserName, DateTime At, string? OldValue, string? NewValue);

public record ConversationDto(int Id, ConversationPeriodDto Period, int ResourceId, string ResourceName, string ResourceSlug,
    string EmployeeName, string ManagerName, string? PendingManagerName, ConversationAuthor MyRole, ConversationStatus Status,
    string StatusLabel, DateTime? ScheduledAt, DateTime? SharedByEmployeeAt, DateTime? SharedByManagerAt, DateTime? HeldAt,
    DateTime? AgreedByEmployeeAt, DateTime? AgreedByManagerAt, DateTime? FollowedUpAt, bool OthersVisible,
    List<ConversationQuestionDto> Questions, List<ConversationAnswerDto> Answers, UnderlagDto? Underlag, bool UnderlagFrozen,
    List<string> Hidden, List<ConversationRatingDto> Ratings, List<ConversationActionDto> Actions, string? JointNotes,
    List<ConversationLogDto> AccessLog, List<ConversationRevisionDto> Revisions, bool ChainOk, string? ChainProblem,
    string? Checksum, string? ChecksumShort, List<MoodSummaryDto>? MoodSummary = null);

public record MoodSummaryDto(string Question, double Average, int Count);

public record MyEmployeeDto(int ResourceId, string Name, string Slug, string? Team, bool HasAccount, string? PlanStatus,
    int Wishes, int? Occupancy, int? ConversationId, string? ConversationStatus, DateTime? ScheduledAt, bool SharedByEmployee,
    bool PendingMyApproval, bool OtherManagerConversation, List<string> Signals);

public record MyEmployeesDto(ConversationPeriodDto? Period, List<ConversationPeriodDto> Periods, List<MyEmployeeDto> Members,
    List<MoodSummaryDto> MoodSummary, int SharedCount);

public record TeamStartRequest(int PeriodId, List<int>? ResourceIds);

/// <summary>ManagerActive = chefens konto är aktivt och har tilläggsrollen Funktionschef (v1.39.1).</summary>
public record ManagerDto(int? ManagerUserId, string? ManagerName, List<ManagerCandidateDto> Candidates, bool ManagerActive = true);

public record ManagerCandidateDto(int Id, string Name);

public record ManagerRequest(int? ManagerUserId);

public record AccountChangeDto(int Id, string Kind, DateTime At, string ByName);

public record AccountChangeConfirmRequest(bool WasMe);

public record PersonActionsDto(string PeriodName, int ConversationId, List<ConversationActionDto> Actions);

/// <summary>
/// Medarbetarsamtal (v1.28). Bara medarbetaren och samtalets chef når ett samtal (ConversationAccess, lager 1). Fel
/// person får 404 och ett säkerhetslarm. Inget skrivs i appens ändringslogg (lager 6): allt loggas i samtalets egen
/// åtkomstlogg och ändringshistorik.
/// </summary>
public static class ConversationEndpoints
{
    private static IResult Problem(string detail, int status = 400) => Results.Problem(detail, statusCode: status);

    private static IResult NoKey() =>
        Problem("Medarbetarsamtal är inte påslagna: krypteringsnyckeln saknas på servern (se README, Medarbetarsamtal).", 503);

    public static void MapConversationEndpoints(this IEndpointRouteBuilder app)
    {
        MapPeriods(app);
        MapTeam(app);
        MapConversations(app);
        MapManager(app);
        MapAccountChanges(app);
    }

    // ================= Perioder och mallar =================

    private static bool IsManager(ClaimsPrincipal u) => u.IsInRole(Roles.Funktionschef);

    private static bool CanManagePeriods(ClaimsPrincipal u) => IsManager(u) || u.IsInRole(nameof(UserRole.Admin));

    private static async Task<List<ConversationPeriodDto>> PeriodDtosAsync(AppDbContext db)
    {
        var periods = await db.ConversationPeriods.AsNoTracking().Include(p => p.Template).OrderByDescending(p => p.Year)
            .ThenByDescending(p => p.OpensOn).ToListAsync();
        var counts = await db.Conversations.AsNoTracking().GroupBy(c => c.PeriodId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        // Gallring: innevarande och förra perioden behålls.
        var keep = periods.Take(2).Select(p => p.Id).ToHashSet();
        return periods.Select(p => new ConversationPeriodDto(p.Id, p.Name, p.Year, p.OpensOn, p.ClosesOn, p.FollowUpOn,
            p.TemplateId, $"{p.Template!.Name} v{p.Template.Version}", counts.GetValueOrDefault(p.Id), !keep.Contains(p.Id))).ToList();
    }

    private static ConversationQuestionDto ToDto(ConversationQuestion q) => new(q.Id, q.Group, q.Text, q.Hint, q.Kind,
        Conversations.OptionList(q.Options), q.Audience, q.SortOrder);

    private static void MapPeriods(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/conversation-periods").RequireAuthorization();

        // Perioderna med antal samtal (beslut 13a: admin ser bara antal, för gallringen).
        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user) =>
            CanManagePeriods(user) ? Results.Ok(await PeriodDtosAsync(db)) : Results.NotFound());

        g.MapPost("/", async (ConversationPeriodRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!CanManagePeriods(user)) return Results.NotFound();
            var p = new ConversationPeriod();
            if (await ApplyAsync(p, req, db) is { } error) return Problem(error);
            db.ConversationPeriods.Add(p);
            await db.SaveChangesAsync();
            return Results.Ok((await PeriodDtosAsync(db)).First(x => x.Id == p.Id));
        });

        g.MapPut("/{id:int}", async (int id, ConversationPeriodRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!CanManagePeriods(user)) return Results.NotFound();
            var p = await db.ConversationPeriods.FindAsync(id);
            if (p is null) return Results.NotFound();
            if (req.TemplateId is { } t && t != p.TemplateId && await db.Conversations.AnyAsync(c => c.PeriodId == id))
                return Problem("Mallen går inte att byta när perioden har samtal.");
            if (await ApplyAsync(p, req, db) is { } error) return Problem(error);
            await db.SaveChangesAsync();
            return Results.Ok((await PeriodDtosAsync(db)).First(x => x.Id == p.Id));
        });

        // Gallring: tar bort en äldre period med dess samtal, historik och logg. Visar aldrig namn eller innehåll.
        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!CanManagePeriods(user)) return Results.NotFound();
            var dto = (await PeriodDtosAsync(db)).FirstOrDefault(x => x.Id == id);
            if (dto is null) return Results.NotFound();
            if (!dto.CanPrune) return Problem("Innevarande och förra samtalsperioden behålls.");
            var p = await db.ConversationPeriods.FindAsync(id);
            db.ConversationPeriods.Remove(p!);
            await db.SaveChangesAsync();
            return Results.Ok(new { removed = dto.Conversations });
        });

        var t = app.MapGroup("/api/conversation-templates").RequireAuthorization();

        t.MapGet("/", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!CanManagePeriods(user)) return Results.NotFound();
            await Conversations.EnsureTemplateAsync(db);
            var list = await db.ConversationTemplates.AsNoTracking().Include(x => x.Questions).OrderBy(x => x.Id).ToListAsync();
            return Results.Ok(list.Select(x => new ConversationTemplateDto(x.Id, x.Name, x.Version,
                x.Questions.OrderBy(q => q.SortOrder).Select(ToDto).ToList())));
        });

        // Ändra en mall. Frågor med svar går inte att ta bort eller byta typ på. Då görs en ny version av mallen i stället.
        t.MapPut("/{id:int}", async (int id, ConversationTemplateRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!CanManagePeriods(user)) return Results.NotFound();
            var tpl = await db.ConversationTemplates.Include(x => x.Questions).FirstOrDefaultAsync(x => x.Id == id);
            if (tpl is null) return Results.NotFound();
            var name = (req.Name ?? tpl.Name).Trim();
            if (name.Length is 0 or > 120) return Problem("Mallen behöver ett namn (högst 120 tecken).");
            var incoming = req.Questions ?? [];
            var answered = await db.ConversationAnswers.Where(a => tpl.Questions.Select(q => q.Id).Contains(a.QuestionId))
                .Select(a => a.QuestionId).Distinct().ToListAsync();
            var keepIds = incoming.Where(q => q.Id is not null).Select(q => q.Id!.Value).ToHashSet();
            var removed = tpl.Questions.Where(q => !keepIds.Contains(q.Id)).ToList();
            var changedKind = incoming.Where(q => q.Id is { } qid && tpl.Questions.FirstOrDefault(x => x.Id == qid) is { } old
                                                 && q.Kind is { } k && k != old.Kind).Select(q => q.Id!.Value).ToList();
            var target = tpl;
            if (removed.Any(q => answered.Contains(q.Id)) || changedKind.Any(answered.Contains))
            {
                // Ny version: befintliga samtal behåller sina frågor.
                target = new ConversationTemplate { Name = name, Version = tpl.Version + 1 };
                tpl.IsActive = false;
                db.ConversationTemplates.Add(target);
            }
            target.Name = name;
            var order = 0;
            var existing = target == tpl ? tpl.Questions.ToDictionary(q => q.Id) : [];
            foreach (var q in incoming)
            {
                var text = Conversations.Clean(q.Text);
                var group = Conversations.Clean(q.Group);
                if (text is null || group is null) return Problem("Varje fråga behöver en grupp och en text.");
                if (text.Length > 400 || group.Length > 80) return Problem("En fråga får vara högst 400 tecken och en grupp högst 80.");
                ConversationQuestion entity;
                if (q.Id is { } qid && existing.TryGetValue(qid, out var found)) entity = found;
                else
                {
                    entity = new ConversationQuestion();
                    target.Questions.Add(entity);
                }
                entity.Group = group;
                entity.Text = text;
                entity.Hint = Conversations.Clean(q.Hint) is { } h && h.Length <= 1000 ? h : null;
                entity.Kind = q.Kind ?? entity.Kind;
                entity.Options = Conversations.Clean(q.Options);
                entity.Audience = q.Audience ?? entity.Audience;
                entity.SortOrder = order++;
            }
            if (target == tpl) db.ConversationQuestions.RemoveRange(removed);
            await db.SaveChangesAsync();
            await db.Entry(target).Collection(x => x.Questions).LoadAsync();
            return Results.Ok(new ConversationTemplateDto(target.Id, target.Name, target.Version,
                target.Questions.OrderBy(q => q.SortOrder).Select(ToDto).ToList()));
        });
    }

    private static async Task<string?> ApplyAsync(ConversationPeriod p, ConversationPeriodRequest req, AppDbContext db)
    {
        var name = Conversations.Clean(req.Name) ?? p.Name;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120) return "Perioden behöver ett namn (högst 120 tecken).";
        p.Name = name;
        p.Year = req.Year ?? (p.Year == 0 ? (req.OpensOn ?? CompetencyPlans.Today()).Year : p.Year);
        if (p.Year is < 2000 or > 2100) return "Året måste vara mellan 2000 och 2100.";
        p.OpensOn = req.OpensOn ?? (p.OpensOn == default ? CompetencyPlans.Today() : p.OpensOn);
        p.ClosesOn = req.ClosesOn ?? (p.ClosesOn == default ? p.OpensOn.AddMonths(2) : p.ClosesOn);
        if (p.ClosesOn < p.OpensOn) return "Perioden kan inte sluta innan den börjar.";
        if (req.FollowUpOn is not null) p.FollowUpOn = req.FollowUpOn;
        if (req.TemplateId is { } t)
        {
            if (!await db.ConversationTemplates.AnyAsync(x => x.Id == t)) return "Mallen finns inte.";
            p.TemplateId = t;
        }
        if (p.TemplateId == 0)
        {
            await Conversations.EnsureTemplateAsync(db);
            p.TemplateId = await db.ConversationTemplates.Where(x => x.IsActive).OrderByDescending(x => x.Id).Select(x => x.Id).FirstAsync();
        }
        return null;
    }

    // ================= Mina medarbetare =================

    private static void MapTeam(IEndpointRouteBuilder app)
    {
        // Funktionschefens lista: personerna där kontot är satt som chef, med status och signaler.
        app.MapGet("/api/conversations/team", async (int? period, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            if (!IsManager(user) || await ConversationAccess.ActiveUserIdAsync(db, user) is not { } uid) return Results.NotFound();
            var periods = await PeriodDtosAsync(db);
            var current = period is { } pid ? periods.FirstOrDefault(p => p.Id == pid) : periods.FirstOrDefault();
            var members = await db.Resources.AsNoTracking().Include(r => r.Team).Include(r => r.CapacityOverrides)
                .Include(r => r.EmploymentPeriods).Where(r => r.ManagerUserId == uid && r.IsActive && (r.EndDate == null || r.EndDate >= CompetencyPlans.Today()))
                .ToListAsync();
            var ids = members.Select(m => m.Id).ToList();
            var accounts = await db.Users.AsNoTracking().Where(u => u.ResourceId != null && ids.Contains(u.ResourceId.Value) && u.IsActive)
                .Select(u => u.ResourceId!.Value).ToListAsync();
            var settings = await store.GetAsync();
            var today = CompetencyPlans.Today();
            var plans = await db.CompetencyPlans.AsNoTracking().Include(p => p.Period).Include(p => p.Wishes)
                .Where(p => ids.Contains(p.ResourceId) && p.Period!.OpensOn <= today).ToListAsync();
            var year = today.Year;
            var months = await db.AllocationMonths.AsNoTracking().Where(m => m.Year == year && ids.Contains(m.Allocation!.ResourceId))
                .Select(m => new { m.Allocation!.ResourceId, m.Month, m.Hours }).ToListAsync();
            var convs = current is null ? [] : await db.Conversations.AsNoTracking()
                .Where(c => c.PeriodId == current.Id && ids.Contains(c.ResourceId)).ToListAsync();

            var list = new List<MyEmployeeDto>();
            foreach (var r in members.OrderBy(m => m.Name, ApplicationViews.Swedish))
            {
                var plan = plans.Where(p => p.ResourceId == r.Id).OrderByDescending(p => p.Period!.OpensOn).FirstOrDefault();
                var cap = CapacityCalculator.ForYear(r, settings, year);
                var alloc = new int[12];
                foreach (var m in months.Where(m => m.ResourceId == r.Id)) alloc[m.Month - 1] += m.Hours;
                var worked = Enumerable.Range(0, 12).Where(i => cap[i] > 0).ToList();
                int? occ = worked.Count == 0 ? null : CapacityCalculator.UtilizationPercent(worked.Sum(i => alloc[i]), worked.Sum(i => cap[i]));
                var over = worked.Count(i => CapacityCalculator.UtilizationPercent(alloc[i], cap[i]) > 100);
                var conv = convs.FirstOrDefault(c => c.ResourceId == r.Id);
                var mine = conv is not null && conv.ManagerUserId == uid;
                var signals = new List<string>();
                if (!accounts.Contains(r.Id)) signals.Add("Har inget konto: samtalet kan inte startas");
                if (plan is null) signals.Add("Ingen kompetensplan");
                else if (plan.Status == CompetencyPlanStatus.Utkast) signals.Add("Kompetensplanen är inte inlämnad");
                if (over > 0) signals.Add($"Beläggning över 100 % i {over} {(over == 1 ? "månad" : "månader")} i år");
                list.Add(new MyEmployeeDto(r.Id, r.Name, r.Slug ?? "", r.Team?.Name, accounts.Contains(r.Id),
                    plan is null ? null : CompetencyPlans.StatusLabel(plan.Status),
                    plan?.Wishes.Count(w => w.StillRelevant != false) ?? 0, occ,
                    mine ? conv!.Id : null, mine ? Conversations.StatusLabel(conv!.Status) : null, mine ? conv!.ScheduledAt : null,
                    mine && conv!.SharedByEmployeeAt is not null, conv?.PendingManagerUserId == uid,
                    conv is not null && !mine, signals));
            }

            // Sammanställningen för funktionen: snitt per fråga om mående när minst tre har delat.
            var mood = new List<MoodSummaryDto>();
            var shared = convs.Where(c => c.ManagerUserId == uid && c.SharedByEmployeeAt != null).Select(c => c.Id).ToList();
            if (shared.Count >= Conversations.MinForSummary && ConversationCrypto.Available)
            {
                var questions = await db.ConversationQuestions.AsNoTracking()
                    .Where(q => q.Group == Conversations.MoodGroup && q.Kind == ConversationQuestionKind.Skala).ToListAsync();
                var qids = questions.Select(q => q.Id).ToList();
                var values = await db.ConversationAnswers.AsNoTracking()
                    .Where(a => shared.Contains(a.ConversationId) && qids.Contains(a.QuestionId) && a.Value != null
                                && a.Author == ConversationAuthor.Medarbetare)
                    .Select(a => new { a.QuestionId, a.Value }).ToListAsync();
                foreach (var q in questions.OrderBy(q => q.SortOrder))
                {
                    var v = values.Where(x => x.QuestionId == q.Id).Select(x => x.Value!.Value).ToList();
                    if (v.Count >= Conversations.MinForSummary) mood.Add(new MoodSummaryDto(q.Text, Math.Round(v.Average(), 1), v.Count));
                }
            }
            return Results.Ok(new MyEmployeesDto(current, periods, list, mood, shared.Count));
        });

        // Starta samtal för en eller flera medarbetare. Kontona låses i samtalet (lager 2).
        app.MapPost("/api/conversations/team/start", async (TeamStartRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!IsManager(user) || await ConversationAccess.ActiveUserIdAsync(db, user) is not { } uid) return Results.NotFound();
            if (!ConversationCrypto.Available) return NoKey();
            var period = await db.ConversationPeriods.FindAsync(req.PeriodId);
            if (period is null) return Results.NotFound();
            var ids = req.ResourceIds ?? [];
            var resources = await db.Resources.Where(r => r.ManagerUserId == uid && r.IsActive && (r.EndDate == null || r.EndDate >= CompetencyPlans.Today()) && (ids.Count == 0 || ids.Contains(r.Id)))
                .ToListAsync();
            if (ids.Count > 0 && resources.Count != ids.Distinct().Count())
                return Problem("Du kan bara starta samtal för dina egna medarbetare.");
            var existing = await db.Conversations.Where(c => c.PeriodId == period.Id).Select(c => c.ResourceId).ToListAsync();
            var created = new List<Conversation>();
            foreach (var r in resources.Where(r => !existing.Contains(r.Id)))
            {
                var employee = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.ResourceId == r.Id && u.IsActive);
                if (employee is null) continue;
                if (employee.Id == uid) continue; // Ingen håller samtal med sig själv.
                var c = new Conversation { PeriodId = period.Id, ResourceId = r.Id, EmployeeUserId = employee.Id, ManagerUserId = uid };
                db.Conversations.Add(c);
                created.Add(c);
            }
            await db.SaveChangesAsync();
            foreach (var c in created)
                await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Skapade samtalet", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(new { created = created.Count });
        });
    }

    // ================= Samtalen =================

    /// <summary>
    /// Laddar samtalet och kontrollerar åtkomsten. Fel person, inloggad eller inte, får 404 och ett säkerhetslarm om
    /// samtalet finns. Ett konto med obekräftade ändringar av admin får 423 (lager 3).
    /// </summary>
    private static async Task<(IResult? Error, Conversation? Conv, ConversationAuthor Role, int UserId)> LoadAsync(
        AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts, SsoOptions sso, int id, string attempt,
        bool allowLocked = false)
    {
        if (!ConversationCrypto.Available) return (NoKey(), null, default, 0);
        var conv = await db.Conversations.Include(c => c.Period).Include(c => c.Resource).FirstOrDefaultAsync(c => c.Id == id);
        if (conv is null) return (Results.NotFound(), null, default, 0);
        var uid = await ConversationAccess.ActiveUserIdAsync(db, user);
        var role = ConversationAccess.RoleOf(uid, conv);
        if (role is null)
        {
            await RaiseOpenAttemptAsync(db, alerts, user, http, conv, attempt);
            return (Results.NotFound(), null, default, 0);
        }
        if (ConversationAccess.RequiresSso(sso, user))
            return (Problem("Medarbetarsamtal öppnas bara efter inloggning med SSO. Logga ut och logga in med SSO.", 403), null, default, 0);
        if (!allowLocked && await AccountChanges.UnconfirmedAsync(db, uid!.Value) is { Count: > 0 } changes)
            return (Results.Json(new
            {
                title = "Samtalet är låst",
                detail = "Ditt konto har ändrats av admin. Bekräfta ändringen innan samtalet öppnas.",
                status = 423,
                accountChanges = changes.Select(c => new AccountChangeDto(c.Id, c.Kind, c.At, c.ByName)),
            }, statusCode: 423), null, default, 0);
        return (null, conv, role.Value, uid!.Value);
    }

    private static async Task RaiseOpenAttemptAsync(AppDbContext db, SecurityAlerts alerts, ClaimsPrincipal user, HttpContext http,
        Conversation conv, string attempt)
    {
        var name = user.Identity?.IsAuthenticated == true ? user.DisplayName() : "Någon som inte är inloggad";
        var method = user.Identity?.IsAuthenticated == true ? ConversationAccess.AuthMethod(user) : null;
        await alerts.RaiseAsync(new SecurityAlert
        {
            Kind = SecurityAlerts.OpenAttempt, Severity = SecurityAlertSeverity.Hog, ActorUserId = user.UserId(), ActorName = name,
            SubjectResourceId = conv.ResourceId, ConversationId = conv.Id,
            Detail = $"{name} försökte {attempt} {conv.Resource?.Name}s medarbetarsamtal ({conv.Period?.Name}) utan att delta i det. Svaret blev 404.",
            AdminDetail = $"{name} försökte {attempt} ett medarbetarsamtal som kontot inte deltar i. Vilket samtal visas bara för funktionschefen.",
            AuthMethod = method, RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
        });
        // Försöket syns också i samtalets egen logg, för medarbetaren och chefen.
        await ConversationLog.AccessAsync(db, conv.Id, user.UserId(), name, "Försök att öppna (nekat)", method);
        await db.SaveChangesAsync();
    }

    private static async Task<string> NameAsync(AppDbContext db, int? userId) =>
        userId is { } id ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.DisplayName).FirstOrDefaultAsync() ?? "Okänt konto"
            : "–";

    /// <summary>Namn och användarnamn, t.ex. "Thomas (thomas.chef)", så att två konton med samma namn går att skilja åt (v1.39.1).</summary>
    private static async Task<string> AccountNameAsync(AppDbContext db, int userId) =>
        await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.DisplayName + " (" + u.UserName + ")").FirstOrDefaultAsync()
        ?? "Okänt konto";

    private static ConversationActionDto ToDto(ConversationAction a) => new(a.Id, a.Text, a.Owner, a.DueOn, a.Status,
        Conversations.ActionStatusLabel(a.Status), a.AssignmentId, a.PlanRowId, a.Topic, a.ChangedAfterAgreement);

    private static async Task<ConversationDto> DtoAsync(AppDbContext db, SettingsStore store, SecurityAlerts alerts, Conversation c,
        ConversationAuthor role, int uid)
    {
        await db.Entry(c).Collection(x => x.Answers).LoadAsync();
        await db.Entry(c).Collection(x => x.Ratings).LoadAsync();
        await db.Entry(c).Collection(x => x.Actions).LoadAsync();
        var period = (await PeriodDtosAsync(db)).First(p => p.Id == c.PeriodId);
        var questions = await db.ConversationQuestions.AsNoTracking().Where(q => q.TemplateId == c.Period!.TemplateId)
            .OrderBy(q => q.SortOrder).ToListAsync();
        var visible = Conversations.OthersVisible(c);
        var hidden = Conversations.HiddenKeys(c.HiddenItems);
        var questionAudience = questions.ToDictionary(q => q.Id, q => q.Audience);

        // Egna svar alltid. Den andras svar när båda har delat, eller när samtalet har hållits.
        // Checklistan för chefen ser medarbetaren alltid: den visar bara att något är gjort.
        var answers = c.Answers.Where(a => a.Author == role || visible ||
                                           (role == ConversationAuthor.Medarbetare && questions.Any(q => q.Id == a.QuestionId
                                               && q.Group == "Checklista för chefen")))
            .Select(a => new ConversationAnswerDto(a.QuestionId, a.Author, a.Value, a.Text, a.UpdatedAt)).ToList();

        UnderlagDto? underlag = Conversations.ReadSnapshot(c.SnapshotJson);
        var frozen = underlag is not null;
        underlag ??= await Conversations.BuildUnderlagAsync(db, await store.GetAsync(), c.Period!, c.ResourceId, c.Id);
        if (role == ConversationAuthor.Chef) underlag = Conversations.WithoutHidden(underlag, hidden);

        var ratings = role == ConversationAuthor.Medarbetare || visible
            ? c.Ratings.Where(r => role == ConversationAuthor.Medarbetare || r.AssignmentId is null || !hidden.Contains($"a:{r.AssignmentId}"))
                .OrderBy(r => r.Id).Select(r => new ConversationRatingDto(r.Id, r.AssignmentId, r.Title, r.Rating, r.Comment)).ToList()
            : [];

        var logs = await db.ConversationAccessLogs.AsNoTracking().Where(l => l.ConversationId == c.Id).OrderByDescending(l => l.Seq)
            .Select(l => new ConversationLogDto(l.Seq, l.UserName, l.At, l.Action, l.AuthMethod, l.Detail)).ToListAsync();
        // Historiken: egna ändringar, och den andras när svaren är synliga för båda.
        var revisions = (await db.ConversationRevisions.AsNoTracking().Where(r => r.ConversationId == c.Id).OrderByDescending(r => r.Seq)
                .ToListAsync())
            .Where(r => visible || r.UserId == uid)
            .Select(r => new ConversationRevisionDto(r.Seq, r.Field, r.UserName, r.At, r.OldValue, r.NewValue)).ToList();
        var problem = await ConversationLog.VerifyAsync(db, c.Id);
        if (problem is not null) await ConversationLog.AlertIfTamperedAsync(db, alerts, c, problem);
        var checksum = await ConversationLog.ChecksumAsync(db, c.Id);

        return new ConversationDto(c.Id, period, c.ResourceId, c.Resource!.Name, c.Resource.Slug ?? "",
            await NameAsync(db, c.EmployeeUserId), await NameAsync(db, c.ManagerUserId),
            c.PendingManagerUserId is { } pm ? await NameAsync(db, pm) : null, role, c.Status, Conversations.StatusLabel(c.Status),
            c.ScheduledAt, c.SharedByEmployeeAt, c.SharedByManagerAt, c.HeldAt, c.AgreedByEmployeeAt, c.AgreedByManagerAt,
            c.FollowedUpAt, visible,
            questions.Where(q => role == ConversationAuthor.Chef || q.Audience != ConversationAudience.Chef || q.Group == "Checklista för chefen"
                                 || visible).Select(ToDto).ToList(),
            answers, underlag, frozen, role == ConversationAuthor.Medarbetare ? hidden : [], ratings,
            c.Actions.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).Select(ToDto).ToList(),
            visible ? c.JointNotes : null, logs, revisions, problem is null, problem, checksum, ConversationLog.ShortChecksum(checksum));
    }

    private static void MapConversations(IEndpointRouteBuilder app)
    {
        // Samtalen där den inloggade är medarbetare eller chef. Andra konton får en tom lista.
        app.MapGet("/api/conversations/mine", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await ConversationAccess.ActiveUserIdAsync(db, user) is not { } uid) return Results.Ok(Array.Empty<ConversationListItemDto>());
            var list = await db.Conversations.AsNoTracking().Include(c => c.Period).Include(c => c.Resource)
                .Where(c => c.EmployeeUserId == uid || c.ManagerUserId == uid || c.PendingManagerUserId == uid)
                .OrderByDescending(c => c.Period!.Year).ToListAsync();
            var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.DisplayName);
            return Results.Ok(list.Where(c => c.EmployeeUserId == uid || c.ManagerUserId == uid).Select(c =>
            {
                var role = ConversationAccess.RoleOf(uid, c)!.Value;
                var other = role == ConversationAuthor.Medarbetare ? c.ManagerUserId : c.EmployeeUserId;
                return new ConversationListItemDto(c.Id, c.PeriodId, c.Period!.Name, c.ResourceId, c.Resource!.Name, c.Resource.Slug ?? "",
                    role, names.GetValueOrDefault(other, "Okänt konto"), c.Status, Conversations.StatusLabel(c.Status), c.ScheduledAt,
                    c.SharedByEmployeeAt is not null, c.SharedByManagerAt is not null,
                    role == ConversationAuthor.Medarbetare && c.PendingManagerUserId is not null);
            }));
        });

        var g = app.MapGroup("/api/conversations/{id:int}");

        g.MapGet("/", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts, SsoOptions sso,
            SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "öppna");
            if (error is not null) return error;
            await ConversationLog.AccessAsync(db, c!.Id, uid, user.DisplayName(), "Öppnade", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Svar på frågorna. Var och en svarar bara på sina egna frågor.
        g.MapPut("/answers", async (int id, ConversationAnswersRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "ändra svar i");
            if (error is not null) return error;
            if (c!.Status >= ConversationStatus.Overens) return Problem("Samtalet är klart. Svaren går inte att ändra.");
            var questions = await db.ConversationQuestions.AsNoTracking().Where(q => q.TemplateId == c.Period!.TemplateId)
                .ToDictionaryAsync(q => q.Id);
            await db.Entry(c).Collection(x => x.Answers).LoadAsync();
            var changed = 0;
            foreach (var a in req.Answers ?? [])
            {
                if (!questions.TryGetValue(a.QuestionId, out var q)) return Problem("Frågan finns inte i samtalets mall.");
                if (!Conversations.Answers(q.Audience, role)) return Problem($"Frågan {q.Text} besvaras inte av {(role == ConversationAuthor.Chef ? "chefen" : "medarbetaren")}.");
                var text = Conversations.Clean(a.Text);
                if (text?.Length > Conversations.TextMaxLength) return Problem($"Ett svar får vara högst {Conversations.TextMaxLength} tecken.");
                int? value = a.Value;
                switch (q.Kind)
                {
                    case ConversationQuestionKind.Skala when value is not null and not (>= 1 and <= 5):
                        return Problem("Skalan är 1–5.");
                    case ConversationQuestionKind.Val when value is { } v && (v < 0 || v >= Conversations.OptionList(q.Options).Count):
                        return Problem("Valet finns inte.");
                    case ConversationQuestionKind.Checklista when value is not null and not (0 or 1):
                        return Problem("Checklistan är 0 eller 1.");
                    case ConversationQuestionKind.Text:
                        value = null;
                        break;
                }
                var existing = c.Answers.FirstOrDefault(x => x.QuestionId == q.Id && x.Author == role);
                if (existing is null)
                {
                    if (value is null && text is null) continue;
                    existing = new ConversationAnswer { ConversationId = c.Id, QuestionId = q.Id, Author = role };
                    c.Answers.Add(existing);
                }
                var oldText = existing.Text;
                var oldValue = existing.Value;
                if (oldText == text && oldValue == value) continue;
                existing.Text = text;
                existing.Value = value;
                existing.UpdatedAt = DateTime.UtcNow;
                changed++;
                static string? Show(int? v, string? t) => v is null && t is null ? null : string.Join(" · ", new[] { v?.ToString(), t }.Where(x => x != null));
                await ConversationLog.RevisionAsync(db, c.Id, uid, user.DisplayName(), $"Svar: {q.Text}", Show(oldValue, oldText), Show(value, text));
            }
            if (changed > 0)
                await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ändrade svar", ConversationAccess.AuthMethod(user),
                    $"{changed} {(changed == 1 ? "svar" : "svar")}");
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Medarbetarens bedömning av uppdragen och egna rader.
        g.MapPut("/ratings", async (int id, ConversationRatingsRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "ändra bedömningar i");
            if (error is not null) return error;
            if (role != ConversationAuthor.Medarbetare) return Problem("Bara medarbetaren bedömer uppdragen (beslut 3).");
            if (c!.Status >= ConversationStatus.Overens) return Problem("Samtalet är klart. Bedömningarna går inte att ändra.");
            await db.Entry(c).Collection(x => x.Ratings).LoadAsync();
            var keep = new HashSet<int>();
            foreach (var r in req.Ratings ?? [])
            {
                if (r.Rating is not null and not (>= 1 and <= 5)) return Problem("Skalan är 1–5.");
                var comment = Conversations.Clean(r.Comment);
                if (comment?.Length > Conversations.TextMaxLength) return Problem($"En kommentar får vara högst {Conversations.TextMaxLength} tecken.");
                var title = Conversations.Clean(r.Title);
                ConversationAssignmentRating? row = r.Id is { } rid ? c.Ratings.FirstOrDefault(x => x.Id == rid)
                    : r.AssignmentId is { } aid ? c.Ratings.FirstOrDefault(x => x.AssignmentId == aid) : null;
                if (row is null)
                {
                    if (r.AssignmentId is null && title is null) return Problem("En egen rad behöver en rubrik.");
                    if (r.AssignmentId is { } aid2 && !await db.Assignments.AnyAsync(a => a.Id == aid2)) return Problem("Uppdraget finns inte.");
                    row = new ConversationAssignmentRating { ConversationId = c.Id, AssignmentId = r.AssignmentId };
                    c.Ratings.Add(row);
                }
                var newTitle = title ?? row.Title;
                if (r.AssignmentId is { } a3 && title is null && row.Title.Length == 0)
                    newTitle = await db.Assignments.Where(a => a.Id == a3).Select(a => a.Name).FirstAsync();
                if (newTitle.Length > 200) return Problem("En rubrik får vara högst 200 tecken.");
                var label = $"Bedömning: {newTitle}";
                await ConversationLog.RevisionAsync(db, c.Id, uid, user.DisplayName(), label,
                    row.Id == 0 ? null : $"{row.Rating?.ToString() ?? "–"} · {row.Comment}", $"{r.Rating?.ToString() ?? "–"} · {comment}");
                row.Title = newTitle;
                row.Rating = r.Rating;
                row.Comment = comment;
                if (row.Id != 0) keep.Add(row.Id);
            }
            // Egna rader som inte skickas med tas bort. Bedömningar av uppdrag finns kvar.
            foreach (var gone in c.Ratings.Where(x => x.Id != 0 && x.AssignmentId is null && !keep.Contains(x.Id)).ToList())
            {
                await ConversationLog.RevisionAsync(db, c.Id, uid, user.DisplayName(), $"Egen rad borttagen: {gone.Title}", gone.Comment ?? gone.Title, null);
                db.ConversationAssignmentRatings.Remove(gone);
            }
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ändrade bedömningar", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Rader i underlaget som medarbetaren döljer för chefen, före delningen.
        g.MapPut("/hidden", async (int id, ConversationHiddenRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "dölja rader i");
            if (error is not null) return error;
            if (role != ConversationAuthor.Medarbetare) return Problem("Bara medarbetaren döljer rader.");
            if (c!.SharedByEmployeeAt is not null) return Problem("Underlaget är delat. Rader går inte att dölja efteråt.");
            var keys = (req.Keys ?? []).Where(k => k.Length is > 0 and <= 40).Distinct().Take(500).ToList();
            c.HiddenItems = keys.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(keys);
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Dolde rader i underlaget", ConversationAccess.AuthMethod(user),
                $"{keys.Count} dolda");
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Dela: medarbetaren fryser underlaget som ögonblicksbild. Var och en ser den andras svar när båda har delat.
        g.MapPost("/share", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "dela");
            if (error is not null) return error;
            if (role == ConversationAuthor.Medarbetare)
            {
                if (c!.SharedByEmployeeAt is not null) return Problem("Du har redan delat.");
                var underlag = await Conversations.BuildUnderlagAsync(db, await store.GetAsync(), c.Period!, c.ResourceId, c.Id);
                c.SnapshotJson = System.Text.Json.JsonSerializer.Serialize(underlag, Conversations.Json);
                c.SharedByEmployeeAt = DateTime.UtcNow;
                if (c.Status == ConversationStatus.Forbereder) c.Status = ConversationStatus.Delat;
            }
            else
            {
                if (c!.SharedByManagerAt is not null) return Problem("Du har redan delat.");
                c.SharedByManagerAt = DateTime.UtcNow;
            }
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Delade", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Uppdatera underlaget fram till samtalet (beslut 4a).
        g.MapPost("/refresh", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "uppdatera underlaget i");
            if (error is not null) return error;
            if (role != ConversationAuthor.Medarbetare) return Problem("Bara medarbetaren uppdaterar underlaget.");
            if (c!.Status >= ConversationStatus.Genomfort) return Problem("Samtalet är hållet. Underlaget visar det som diskuterades.");
            if (c.SharedByEmployeeAt is null) return Problem("Underlaget är levande tills du delar.");
            var underlag = await Conversations.BuildUnderlagAsync(db, await store.GetAsync(), c.Period!, c.ResourceId, c.Id);
            c.SnapshotJson = System.Text.Json.JsonSerializer.Serialize(underlag, Conversations.Json);
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Uppdaterade underlaget", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        g.MapPut("/schedule", async (int id, ConversationScheduleRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "boka");
            if (error is not null) return error;
            if (role != ConversationAuthor.Chef) return Problem("Chefen bokar samtalet.");
            c!.ScheduledAt = req.ScheduledAt;
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Bokade tid", ConversationAccess.AuthMethod(user),
                req.ScheduledAt?.ToString("yyyy-MM-dd HH:mm") ?? "ingen tid");
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Chefen startar samtalet: då ser båda varandras svar.
        g.MapPost("/held", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "starta");
            if (error is not null) return error;
            if (role != ConversationAuthor.Chef) return Problem("Chefen startar samtalet.");
            if (c!.Status >= ConversationStatus.Genomfort) return Problem("Samtalet är redan startat.");
            c.Status = ConversationStatus.Genomfort;
            c.HeldAt = DateTime.UtcNow;
            if (c.SnapshotJson is null)
                c.SnapshotJson = System.Text.Json.JsonSerializer.Serialize(
                    await Conversations.BuildUnderlagAsync(db, await store.GetAsync(), c.Period!, c.ResourceId, c.Id), Conversations.Json);
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Startade samtalet", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Gemensamma anteckningar: båda kan skriva när svaren är synliga för båda.
        g.MapPut("/notes", async (int id, ConversationNotesRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "ändra anteckningar i");
            if (error is not null) return error;
            if (!Conversations.OthersVisible(c!)) return Problem("Gemensamma anteckningar skrivs när båda har delat eller samtalet har startat.");
            var text = Conversations.Clean(req.Text);
            if (text?.Length > Conversations.NotesMaxLength) return Problem($"Anteckningarna får vara högst {Conversations.NotesMaxLength} tecken.");
            await ConversationLog.RevisionAsync(db, c!.Id, uid, user.DisplayName(), "Gemensamma anteckningar", c.JointNotes, text);
            c.JointNotes = text;
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ändrade anteckningar", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        g.MapPost("/actions", async (int id, ConversationActionRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "lägga till en överenskommelse i");
            if (error is not null) return error;
            if (c!.Status < ConversationStatus.Genomfort && !Conversations.OthersVisible(c))
                return Problem("Överenskommelser skrivs i samtalet, när båda har delat eller samtalet har startat.");
            var action = new ConversationAction { ConversationId = c.Id };
            if (await ApplyActionAsync(action, req, db, c) is { } e) return Problem(e);
            action.SortOrder = await db.ConversationActions.CountAsync(a => a.ConversationId == c.Id);
            action.ChangedAfterAgreement = c.Status >= ConversationStatus.Overens;
            db.ConversationActions.Add(action);
            await ConversationLog.RevisionAsync(db, c.Id, uid, user.DisplayName(), "Ny överenskommelse", null, Describe(action));
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Lade till en överenskommelse", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        g.MapPut("/actions/{actionId:int}", async (int id, int actionId, ConversationActionRequest req, AppDbContext db, ClaimsPrincipal user,
            HttpContext http, SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "ändra en överenskommelse i");
            if (error is not null) return error;
            var action = await db.ConversationActions.FirstOrDefaultAsync(a => a.Id == actionId && a.ConversationId == c!.Id);
            if (action is null) return Results.NotFound();
            var before = Describe(action);
            if (await ApplyActionAsync(action, req, db, c!) is { } e) return Problem(e);
            var after = Describe(action);
            if (before != after && c!.Status >= ConversationStatus.Overens) action.ChangedAfterAgreement = true;
            await ConversationLog.RevisionAsync(db, c!.Id, uid, user.DisplayName(), $"Överenskommelse {action.SortOrder + 1}", before, after);
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ändrade en överenskommelse", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Vi är överens: båda klickar. Ändringar efteråt märks Ändrad efter överenskommelsen.
        g.MapPost("/agree", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "godkänna");
            if (error is not null) return error;
            if (c!.Status < ConversationStatus.Genomfort) return Problem("Samtalet behöver ha startat innan ni kan vara överens.");
            if (role == ConversationAuthor.Medarbetare) c.AgreedByEmployeeAt ??= DateTime.UtcNow;
            else c.AgreedByManagerAt ??= DateTime.UtcNow;
            if (c.AgreedByEmployeeAt is not null && c.AgreedByManagerAt is not null && c.Status < ConversationStatus.Overens)
                c.Status = ConversationStatus.Overens;
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Vi är överens", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        g.MapPost("/follow-up", async (int id, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "följa upp");
            if (error is not null) return error;
            if (role != ConversationAuthor.Chef) return Problem("Chefen markerar uppföljningen.");
            if (c!.Status < ConversationStatus.Overens) return Problem("Ni behöver vara överens innan samtalet följs upp.");
            c.Status = ConversationStatus.Uppfoljt;
            c.FollowedUpAt = DateTime.UtcNow;
            await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Följde upp", ConversationAccess.AuthMethod(user));
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // En ny chef får åtkomst först när medarbetaren godkänner det (lager 2).
        g.MapPost("/manager-approval", async (int id, ConversationApprovalRequest req, AppDbContext db, ClaimsPrincipal user,
            HttpContext http, SecurityAlerts alerts, SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "godkänna ny chef i");
            if (error is not null) return error;
            if (role != ConversationAuthor.Medarbetare) return Problem("Bara medarbetaren godkänner en ny chef.");
            if (c!.PendingManagerUserId is not { } pending) return Problem("Ingen ny chef väntar.");
            var name = await NameAsync(db, pending);
            if (req.Approve)
            {
                c.ManagerUserId = pending;
                c.SharedByManagerAt = null;
                await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ny chef godkänd", ConversationAccess.AuthMethod(user), name);
            }
            else
                await ConversationLog.AccessAsync(db, c.Id, uid, user.DisplayName(), "Ny chef nekad", ConversationAccess.AuthMethod(user), name);
            c.PendingManagerUserId = null;
            await db.SaveChangesAsync();
            if (!req.Approve) return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
            return Results.Ok(await DtoAsync(db, store, alerts, c, role, uid));
        });

        // Excel med flikarna Samtal, Uppdrag, Åtgärder, Kompetensplan och Önskemål. Skrivs i åtkomstloggen.
        g.MapGet("/export.xlsx", async (int id, bool? mood, AppDbContext db, ClaimsPrincipal user, HttpContext http, SecurityAlerts alerts,
            SsoOptions sso, SettingsStore store) =>
        {
            var (error, c, role, uid) = await LoadAsync(db, user, http, alerts, sso, id, "exportera");
            if (error is not null) return error;
            await ConversationLog.AccessAsync(db, c!.Id, uid, user.DisplayName(), "Exporterade", ConversationAccess.AuthMethod(user), "Excel");
            await db.SaveChangesAsync();
            var dto = await DtoAsync(db, store, alerts, c, role, uid);
            var bytes = ConversationXlsx.Build(dto, mood == true);
            return Results.File(bytes, ConversationXlsx.ContentType, $"{dto.Period.Name} – {dto.ResourceName}.xlsx");
        });

        // Mejl, utskrift och kopiera görs i webbläsaren. De skrivs i åtkomstloggen här.
        g.MapPost("/export-log", async (int id, ConversationExportLogRequest req, AppDbContext db, ClaimsPrincipal user, HttpContext http,
            SecurityAlerts alerts, SsoOptions sso) =>
        {
            var (error, c, _, uid) = await LoadAsync(db, user, http, alerts, sso, id, "exportera");
            if (error is not null) return error;
            var format = req.Format switch { "mejl" => "Mejl", "pdf" => "Utskrift/PDF", "kopiera" => "Kopierat", _ => "Annat" };
            await ConversationLog.AccessAsync(db, c!.Id, uid, user.DisplayName(), "Exporterade", ConversationAccess.AuthMethod(user), format);
            await db.SaveChangesAsync();
            return Results.Ok(new { checksum = await ConversationLog.ChecksumAsync(db, c.Id) });
        });

        // Överenskommelserna på personsidan, bara för personen och chefen.
        app.MapGet("/api/people/{key}/conversation-actions", async (string key, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (!ConversationCrypto.Available || await ConversationAccess.ActiveUserIdAsync(db, user) is not { } uid)
                return Results.NoContent();
            var rid = await Slugs.ResolveAsync(db, Slugs.PersonKind, key);
            if (rid is null) return Results.NotFound();
            var conv = await db.Conversations.AsNoTracking().Include(c => c.Period).Include(c => c.Actions)
                .Where(c => c.ResourceId == rid && (c.EmployeeUserId == uid || c.ManagerUserId == uid) && c.Status >= ConversationStatus.Overens)
                .OrderByDescending(c => c.Period!.Year).FirstOrDefaultAsync();
            if (conv is null) return Results.NoContent();
            return Results.Ok(new PersonActionsDto(conv.Period!.Name, conv.Id, conv.Actions.OrderBy(a => a.SortOrder).Select(ToDto).ToList()));
        });
    }

    private static string Describe(ConversationAction a) =>
        string.Join(" · ", new[] { a.Text, a.Owner, a.DueOn?.ToString("yyyy-MM-dd"), Conversations.ActionStatusLabel(a.Status), a.Topic }
            .Where(x => !string.IsNullOrEmpty(x)));

    private static async Task<string?> ApplyActionAsync(ConversationAction a, ConversationActionRequest req, AppDbContext db, Conversation c)
    {
        var text = Conversations.Clean(req.Text) ?? (a.Id == 0 ? null : a.Text);
        if (text is null) return "Skriv vad ni har kommit överens om.";
        if (text.Length > 1000) return "En överenskommelse får vara högst 1000 tecken.";
        var owner = Conversations.Clean(req.Owner) ?? a.Owner;
        if (!Conversations.Owners.Contains(owner)) return $"Ansvarig är {string.Join(", ", Conversations.Owners)}.";
        if (req.AssignmentId is { } aid && !await db.Assignments.AnyAsync(x => x.Id == aid)) return "Uppdraget finns inte.";
        if (req.PlanRowId is { } prid && !await db.CompetencyPlanRows.AnyAsync(x => x.Id == prid && x.Plan!.ResourceId == c.ResourceId))
            return "Förflyttningen finns inte i personens kompetensplan.";
        a.Text = text;
        a.Owner = owner;
        a.DueOn = req.DueOn ?? a.DueOn;
        if (req.Status is { } s) a.Status = s;
        a.AssignmentId = req.AssignmentId ?? a.AssignmentId;
        a.PlanRowId = req.PlanRowId ?? a.PlanRowId;
        var topic = Conversations.Clean(req.Topic);
        if (topic?.Length > 80) return "Området får vara högst 80 tecken.";
        a.Topic = topic ?? a.Topic;
        return null;
    }

    // ================= Chef på personsidan =================

    private static void MapManager(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/people/{key}/manager", async (string key, AppDbContext db) =>
        {
            var rid = await Slugs.ResolveAsync(db, Slugs.PersonKind, key);
            var r = rid is null ? null : await db.Resources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid);
            if (r is null) return Results.NotFound();
            var users = await db.Users.AsNoTracking().Where(u => u.IsActive && u.ExtraRoles != null).ToListAsync();
            var chefs = users.Where(u => Roles.ParseExtra(u.ExtraRoles).Contains(Roles.Funktionschef))
                .OrderBy(u => u.DisplayName, ApplicationViews.Swedish).ToList();
            // Två konton med samma namn (t.ex. ett adminkonto och ett chefskonto) skiljs åt med användarnamnet (v1.39.1).
            var twins = chefs.GroupBy(u => u.DisplayName.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
                .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var candidates = chefs.Select(u => new ManagerCandidateDto(u.Id,
                twins.Contains(u.DisplayName.Trim()) ? $"{u.DisplayName} ({u.UserName})" : u.DisplayName)).ToList();
            var active = r.ManagerUserId is not { } current || candidates.Any(c => c.Id == current);
            return Results.Ok(new ManagerDto(r.ManagerUserId, r.ManagerUserId is { } m ? await AccountNameAsync(db, m) : null, candidates, active));
        }).RequireAuthorization("Planner");

        // Planerare och admin sätter chefen. Pågående samtal får inte den nya chefen förrän medarbetaren godkänner (lager 2).
        app.MapPut("/api/people/{key}/manager", async (string key, ManagerRequest req, AppDbContext db, ClaimsPrincipal user,
            HttpContext http, SecurityAlerts alerts) =>
        {
            var rid = await Slugs.ResolveAsync(db, Slugs.PersonKind, key);
            var r = rid is null ? null : await db.Resources.FirstOrDefaultAsync(x => x.Id == rid);
            if (r is null) return Results.NotFound();
            int? next = req.ManagerUserId is > 0 ? req.ManagerUserId : null;
            if (await SetManagerAsync(r, next, db, user, http, alerts) is { } error) return Problem(error);
            return Results.Ok(new { managerUserId = next });
        }).RequireAuthorization("Planner");
    }

    /// <summary>Chefen måste vara ett aktivt konto med tilläggsrollen Funktionschef, och inte personen själv. Returnerar ett fel eller null.</summary>
    internal static async Task<string?> ManagerErrorAsync(AppDbContext db, int managerUserId, int resourceId)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == managerUserId && x.IsActive);
        if (u is null || !Roles.ParseExtra(u.ExtraRoles).Contains(Roles.Funktionschef))
            return "Chefen måste vara ett aktivt konto med tilläggsrollen Funktionschef.";
        return u.ResourceId == resourceId ? "En person kan inte vara sin egen chef." : null;
    }

    /// <summary>
    /// Sätter chefen för en person, med logg, väntande godkännande i pågående samtal och larm. Används på personsidan och när
    /// en checklista startas (v1.39). Returnerar ett fel eller null.
    /// </summary>
    internal static async Task<string?> SetManagerAsync(Resource r, int? next, AppDbContext db, ClaimsPrincipal user, HttpContext http,
        SecurityAlerts alerts)
    {
        if (next is { } n && await ManagerErrorAsync(db, n, r.Id) is { } error) return error;
        if (next == r.ManagerUserId) return null;
        var before = r.ManagerUserId is { } b ? await AccountNameAsync(db, b) : null;
        var after = next is { } a ? await AccountNameAsync(db, a) : null;
        r.ManagerUserId = next;
        db.Log(user, "Resurs", r.Id, "Ändrad", $"Chef för {r.Name}: {before ?? "–"} → {after ?? "–"}", resourceId: r.Id);

        // Pågående samtal: den nya chefen väntar på medarbetarens godkännande.
        var ongoing = await db.Conversations.Where(c => c.ResourceId == r.Id && c.Status < ConversationStatus.Uppfoljt).ToListAsync();
        if (ConversationCrypto.Available)
            foreach (var c in ongoing.Where(c => c.ManagerUserId != next))
            {
                c.PendingManagerUserId = next;
                await ConversationLog.AccessAsync(db, c.Id, user.UserId(), user.DisplayName(),
                    next is null ? "Chefen togs bort på personsidan" : "Ny chef väntar på godkännande",
                    ConversationAccess.AuthMethod(user), after);
            }
        await db.SaveChangesAsync();

        // Satte sig själv som chef för en person med pågående samtal.
        if (next is not null && next == user.UserId() && ongoing.Any(c => c.ManagerUserId != next))
        {
            var detail = $"{user.DisplayName()} satte sig själv som chef för {r.Name}, som har ett pågående medarbetarsamtal. " +
                         "Den nya chefen får inte åtkomst förrän medarbetaren godkänner det.";
            await alerts.RaiseAsync(new SecurityAlert
            {
                Kind = SecurityAlerts.SelfManager, Severity = SecurityAlertSeverity.Hog, ActorUserId = user.UserId(),
                ActorName = user.DisplayName(), SubjectResourceId = r.Id, Detail = detail,
                AdminDetail = $"{user.DisplayName()} satte sig själv som chef för {r.Name}, som har ett pågående medarbetarsamtal.",
                AuthMethod = ConversationAccess.AuthMethod(user), RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
            });
        }
        return null;
    }

    // ================= Kontoändringar (lager 3) =================

    private static void MapAccountChanges(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/me/account-changes").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            if (user.UserId() is not { } uid) return Results.Ok(Array.Empty<AccountChangeDto>());
            return Results.Ok((await AccountChanges.UnconfirmedAsync(db, uid)).Select(c => new AccountChangeDto(c.Id, c.Kind, c.At, c.ByName)));
        });

        // "Ditt konto ändrades av admin 12 mars 09:14. Var det du som bad om det?" Nej larmar funktionschefen.
        g.MapPost("/{id:int}/confirm", async (int id, AccountChangeConfirmRequest req, AppDbContext db, ClaimsPrincipal user,
            HttpContext http, SecurityAlerts alerts) =>
        {
            var change = await db.AccountChanges.FirstOrDefaultAsync(c => c.Id == id && c.UserId == user.UserId());
            if (change is null) return Results.NotFound();
            if (change.ConfirmedAt is not null) return Results.NoContent();
            change.ConfirmedAt = DateTime.UtcNow;
            change.ConfirmedByOwner = req.WasMe;
            if (ConversationCrypto.Available)
            {
                var convs = await db.Conversations.AsNoTracking()
                    .Where(c => c.EmployeeUserId == change.UserId || c.ManagerUserId == change.UserId).Select(c => c.Id).ToListAsync();
                foreach (var cid in convs)
                    await ConversationLog.AccessAsync(db, cid, user.UserId(), user.DisplayName(),
                        req.WasMe ? "Bekräftade kontoändringen" : "Kontoändringen var inte min", ConversationAccess.AuthMethod(user),
                        $"{change.Kind} {change.At:yyyy-MM-dd HH:mm} av {change.ByName}");
            }
            await db.SaveChangesAsync();
            if (!req.WasMe)
            {
                var me = await db.Users.AsNoTracking().FirstAsync(u => u.Id == change.UserId);
                var detail = $"{me.DisplayName} säger att ändringen \"{change.Kind}\" som {change.ByName} gjorde {change.At:yyyy-MM-dd HH:mm} " +
                             "inte var något hen bad om.";
                await alerts.RaiseAsync(new SecurityAlert
                {
                    Kind = SecurityAlerts.AccountChangeDenied, Severity = SecurityAlertSeverity.Kritisk, ActorUserId = me.Id,
                    ActorName = me.DisplayName, SubjectUserId = me.Id, SubjectResourceId = me.ResourceId, Detail = detail, AdminDetail = detail,
                    AuthMethod = ConversationAccess.AuthMethod(user), RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
                });
            }
            return Results.NoContent();
        });
    }
}

/// <summary>Säkerhetslarmen på Översikt (v1.28). Det finns ingen adress som ändrar eller tar bort ett larm.</summary>
public static class SecurityAlertEndpoints
{
    public static void MapSecurityAlertEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/security-alerts", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await SecurityAlerts.ViewerAsync(db, user) is not { } v)
                return Results.Ok(new SecurityAlertsDto([], 0, true, null, null));
            return Results.Ok(await SecurityAlerts.ListAsync(db, v));
        });

        // Kvittera: en ny rad i kedjan. Larmet finns kvar och flyttar till Tidigare larm.
        app.MapPost("/api/security-alerts/{id:long}/ack", async (long id, SecurityAlertAckRequest req, AppDbContext db,
            ClaimsPrincipal user, SecurityAlerts alerts, HttpContext http) =>
        {
            if (await SecurityAlerts.ViewerAsync(db, user) is not { } v) return Results.NotFound();
            var alert = await db.SecurityAlerts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Kind != SecurityAlerts.Ack);
            if (alert is null || !SecurityAlerts.Access(v, alert).Visible) return Results.NotFound();
            var comment = Conversations.Clean(req.Comment);
            if (comment?.Length > 1000) return Results.Problem("Kommentaren får vara högst 1000 tecken.", statusCode: 400);
            if (alert.Kind == SecurityAlerts.AlertLogTampered && comment is null)
                return Results.Problem("Skriv en kommentar om vad som har hänt innan larmet kvitteras.", statusCode: 400);
            if (await db.SecurityAlerts.AnyAsync(a => a.AckOfAlertId == id && a.ActorUserId == v.UserId)) return Results.NoContent();
            await alerts.RaiseAsync(new SecurityAlert
            {
                Kind = SecurityAlerts.Ack, Severity = SecurityAlertSeverity.Medel, ActorUserId = v.UserId, ActorName = user.DisplayName(),
                AckOfAlertId = id, Comment = comment, Detail = $"Kvitterade larm nr {id}",
                AuthMethod = ConversationAccess.AuthMethod(user), RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
            });
            return Results.NoContent();
        }).RequireAuthorization();

        // Kvittot i webbläsaren: senaste larmnumret och kontrollsumman som funktionschefen såg. Saknas raden eller har den
        // en annan summa nu, har larm tagits bort eller ändrats utanför appen (eller en äldre backup lästs in).
        app.MapPost("/api/security-alerts/anchor", async (SecurityAlertAnchorRequest req, AppDbContext db, ClaimsPrincipal user,
            SecurityAlerts alerts) =>
        {
            if (await SecurityAlerts.ViewerAsync(db, user) is not { IsManager: true } && !user.IsInRole(nameof(UserRole.Admin)))
                return Results.NotFound();
            if (req.LastId is not { } lastId || string.IsNullOrEmpty(req.LastHash)) return Results.Ok(new { ok = true });
            var row = await db.SecurityAlerts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == lastId);
            if (row is not null && row.Hash == req.LastHash) return Results.Ok(new { ok = true });
            var detail = row is null
                ? $"Larm nr {lastId}, som {user.DisplayName()} har sett tidigare, finns inte längre. Larm har tagits bort utanför appen, eller en äldre säkerhetskopia har lästs in."
                : $"Larm nr {lastId} har en annan kontrollsumma än när {user.DisplayName()} såg det. Larmet har ändrats utanför appen.";
            if (!await SecurityAlerts.OpenExistsAsync(db, SecurityAlerts.AlertLogTampered, detail))
                await alerts.RaiseAsync(new SecurityAlert
                {
                    Kind = SecurityAlerts.AlertLogTampered, Severity = SecurityAlertSeverity.Kritisk, ActorName = "Kvittot i webbläsaren",
                    Detail = detail,
                });
            return Results.Ok(new { ok = false });
        }).RequireAuthorization();

        // Försök att ändra eller ta bort larm: stoppas med 405 och ger ett extra larm till alla funktionschefer.
        var guarded = new[] { "PUT", "DELETE", "PATCH" };
        RequestDelegate refuse = async http =>
        {
            var alerts = http.RequestServices.GetRequiredService<SecurityAlerts>();
            var user = http.User;
            var name = user.Identity?.IsAuthenticated == true ? user.DisplayName() : "Någon som inte är inloggad";
            var detail = $"{name} försökte {(http.Request.Method == "DELETE" ? "ta bort" : "ändra")} larm ({http.Request.Method} {http.Request.Path}). Försöket stoppades.";
            await alerts.RaiseAsync(new SecurityAlert
            {
                Kind = SecurityAlerts.DeleteAttempt, Severity = SecurityAlertSeverity.Kritisk, ActorUserId = user.UserId(), ActorName = name,
                Detail = detail, AdminDetail = detail,
                AuthMethod = user.Identity?.IsAuthenticated == true ? ConversationAccess.AuthMethod(user) : null,
                RemoteAddress = http.Connection.RemoteIpAddress?.ToString(),
            });
            http.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            http.Response.Headers.Allow = "GET, POST";
            await http.Response.WriteAsJsonAsync(new { title = "Larm går inte att ändra eller ta bort.", status = 405 });
        };
        app.MapMethods("/api/security-alerts", guarded, refuse);
        app.MapMethods("/api/security-alerts/{**rest}", guarded, refuse);
    }
}
