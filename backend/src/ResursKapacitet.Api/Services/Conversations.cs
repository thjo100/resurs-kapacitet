using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

// ---------------- Underlaget som skjuts in automatiskt ----------------

public record UnderlagAssignmentDto(string Key, int AssignmentId, string Name, string? ObjectName, string? ObjectType, int Hours,
    string FirstMonth, string LastMonth, List<string> Applications);

public record UnderlagNumbersDto(int TotalHours, int Assignments, int Applications, int? AverageOccupancy, int MonthsOver100);

public record UnderlagMonthDto(int Month, int Allocated, int Capacity, int Percent);

public record UnderlagMoveDto(string Title, int? Current, int? Target, string? How, DateOnly? FollowUpOn, string? Status,
    string? PreviousResult, string? Hindrance);

public record UnderlagPlanDto(string PeriodName, string Status, string? GoalNow, string? TargetRole, List<UnderlagMoveDto> Moves);

public record UnderlagWishDto(string Kind, string Text);

public record UnderlagWishSignalDto(string Kind, string Text, int PlannedHours, string Signal);

public record UnderlagActionDto(string PeriodName, string Text, string Owner, DateOnly? DueOn, string Status);

/// <summary>
/// Underlaget till samtalet: uppdragen förra året med timmar, året i siffror, beläggningen per månad, kompetensplanerna,
/// önskemålen, vilja mot planerade uppdrag och förra årets överenskommelser. Levande tills medarbetaren delar, sedan
/// fryst som ögonblicksbild (Conversation.SnapshotJson, krypterad).
/// </summary>
public record UnderlagDto(int Year, DateTime BuiltAt, List<UnderlagAssignmentDto> Assignments, UnderlagNumbersDto Numbers,
    List<UnderlagMonthDto> Occupancy, UnderlagPlanDto? PlanPrevious, UnderlagPlanDto? PlanCurrent, string? PlanSlug,
    List<UnderlagWishDto> Wishes, List<UnderlagWishSignalDto> WishSignals, List<UnderlagActionDto> PreviousActions);

/// <summary>Medarbetarsamtal (v1.28): startmallen, underlaget och texterna. Se docs/plan-medarbetarsamtal.md.</summary>
public static class Conversations
{
    public const int TextMaxLength = 4000;
    public const int NotesMaxLength = 20000;
    public const string MoodGroup = "Mående";
    /// <summary>Gränsen för sammanställningar: snitt visas först när minst så många har delat.</summary>
    public const int MinForSummary = 3;
    /// <summary>Vill göra mindre: en signal när så här många timmar är planerade det första halvåret.</summary>
    public const int ManyHours = 80;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string StatusLabel(ConversationStatus s) => s switch
    {
        ConversationStatus.Forbereder => "Förbereder",
        ConversationStatus.Delat => "Delat",
        ConversationStatus.Genomfort => "Genomfört",
        ConversationStatus.Overens => "Överens",
        ConversationStatus.Uppfoljt => "Uppföljt",
        _ => s.ToString(),
    };

    public static string ActionStatusLabel(ConversationActionStatus s) => s switch
    {
        ConversationActionStatus.Planerad => "Planerad",
        ConversationActionStatus.Pagar => "Pågår",
        ConversationActionStatus.Klar => "Klar",
        ConversationActionStatus.Struken => "Struken",
        _ => s.ToString(),
    };

    public static readonly string[] Owners = ["Medarbetaren", "Chefen", "Båda"];

    /// <summary>Var och en ser den andras svar först när båda har delat, eller när samtalet har hållits.</summary>
    public static bool OthersVisible(Conversation c) =>
        (c.SharedByEmployeeAt is not null && c.SharedByManagerAt is not null) || c.Status >= ConversationStatus.Genomfort;

    public static bool Answers(ConversationAudience audience, ConversationAuthor author) => audience switch
    {
        ConversationAudience.Bada => true,
        ConversationAudience.Medarbetare => author == ConversationAuthor.Medarbetare,
        ConversationAudience.Chef => author == ConversationAuthor.Chef,
        _ => false,
    };

    public static string? Clean(string? text)
    {
        if (text is null) return null;
        var t = text.Replace("\r\n", "\n").Trim();
        return t.Length == 0 ? null : t;
    }

    public static List<string> HiddenKeys(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    // ---------------- Startmallen ----------------

    public const string DefaultTemplateName = "Medarbetarsamtal";

    /// <summary>Frågorna i startmallen, efter omvärldsspaningen i planen och organisationens befintliga mall.</summary>
    public static List<ConversationQuestion> DefaultQuestions()
    {
        var list = new List<ConversationQuestion>();
        void Add(string group, string text, ConversationQuestionKind kind, ConversationAudience audience = ConversationAudience.Medarbetare,
            string? hint = null, string? options = null) =>
            list.Add(new ConversationQuestion
            {
                Group = group, Text = text, Kind = kind, Audience = audience, Hint = hint, Options = options, SortOrder = list.Count,
            });

        Add("Tillbakablick", "Uppdrag och projekt förra året", ConversationQuestionKind.Uppdrag,
            hint: "Hämtat från planeringen. Bedöm hur det gick, 1–5, och skriv det du vill lyfta. Dölj en rad eller lägg till något som inte syns i appen.");
        Add("Tillbakablick", "Kompetensplanen", ConversationQuestionKind.Kompetensplan,
            hint: "Förra målet och förflyttningarna i år, från kompetensplanen.");
        Add("Tillbakablick", "Vad är du mest nöjd med från året som gått?", ConversationQuestionKind.Text);
        Add("Tillbakablick", "Vad var svårast, och vad lärde du dig av det?", ConversationQuestionKind.Text);

        const string moodHint = "Frågorna handlar om arbetssituationen. Skriv inte om diagnoser eller sjukdomar här. Ta det med din chef direkt.";
        foreach (var q in new[] { "Arbetsbelastning", "Trivsel med arbetsuppgifterna", "Balans och återhämtning",
                     "Samarbete i teamet", "Information och delaktighet", "Stöd och återkoppling från chefen" })
            Add(MoodGroup, q, ConversationQuestionKind.Skala, hint: moodHint);

        foreach (var (q, hint) in new[]
                 {
                     ("Samarbete", "Hur du arbetar med andra i teamet och i uppdragen."),
                     ("Kommunikation", "Hur du delar information, lyssnar och håller andra uppdaterade."),
                     ("Kunskapsdelning", "Hur du delar med dig av det du kan och hjälper andra att lära."),
                     ("Ansvar och initiativ", "Hur du tar ansvar för helheten och driver saker framåt."),
                     ("Flexibilitet", "Hur du hanterar ändrade förutsättningar och prioriteringar."),
                 })
            Add("Mjuka värden", q, ConversationQuestionKind.Skala, hint: hint);

        Add("Framåtblick", "Vilja och önskemål", ConversationQuestionKind.Onskemal,
            hint: "Från kompetensplanens önskemål, och hur de stämmer med uppdragen som är planerade det första halvåret.");
        Add("Framåtblick", "Mina 1–3 mål för året", ConversationQuestionKind.Text);
        Add("Framåtblick", "Vart vill du om 3–5 år?", ConversationQuestionKind.Text);
        Add("Framåtblick", "Vad behöver du från mig som chef?", ConversationQuestionKind.Text);

        Add("Chefens förberedelse", "Det här vill jag lyfta om året som gått", ConversationQuestionKind.Text, ConversationAudience.Chef);
        Add("Chefens förberedelse", "Det här vill jag ta upp framåt", ConversationQuestionKind.Text, ConversationAudience.Chef);
        Add("Chefens förberedelse", "Min återkoppling till medarbetaren", ConversationQuestionKind.Text, ConversationAudience.Chef);

        // Från organisationens befintliga mall (Thomas 2026-12-16). Bara chefen bockar i, medarbetaren ser att det är gjort.
        Add("Checklista för chefen", "Jag har informerat om riktlinjerna för bisysslor på intranätet.", ConversationQuestionKind.Checklista,
            ConversationAudience.Chef);
        Add("Checklista för chefen", "Säkerhetssamtal", ConversationQuestionKind.Val, ConversationAudience.Chef,
            hint: "Gäller medarbetare med säkerhetsklassad tjänst. Hålls det vid ett annat tillfälle, skriv datum i kommentaren.",
            options: "Ej aktuellt\nHållet vid samtalet\nHålls vid annat tillfälle");
        return list;
    }

    /// <summary>Skapar startmallen om det inte finns någon mall (inte demodata: mallen behövs för att skapa en period).</summary>
    public static async Task EnsureTemplateAsync(AppDbContext db)
    {
        if (await db.ConversationTemplates.AnyAsync()) return;
        db.ConversationTemplates.Add(new ConversationTemplate { Name = DefaultTemplateName, Questions = DefaultQuestions() });
        await db.SaveChangesAsync();
    }

    public static List<string> OptionList(string? options) =>
        (options ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    // ---------------- Underlaget ----------------

    private static string Ym(int y, int m) => $"{y:D4}-{m:D2}";

    public static string ObjectTypeLabel(ObjectType t) => t == ObjectType.Projekt ? "Projekt" : "Förvaltning";

    public static async Task<UnderlagDto> BuildUnderlagAsync(AppDbContext db, AppSettings settings, ConversationPeriod period,
        int resourceId, int conversationId)
    {
        var year = period.Year - 1;
        var resource = await db.Resources.AsNoTracking().Include(r => r.CapacityOverrides).Include(r => r.EmploymentPeriods)
            .FirstAsync(r => r.Id == resourceId);

        // Uppdragen förra året, med timmar och period.
        var allocations = await db.Allocations.AsNoTracking().Where(a => a.ResourceId == resourceId)
            .Include(a => a.Months).Include(a => a.Assignment!).ThenInclude(x => x.Object)
            .Include(a => a.Assignment!).ThenInclude(x => x.Applications).ThenInclude(x => x.Application)
            .ToListAsync();
        var assignments = new List<UnderlagAssignmentDto>();
        foreach (var g in allocations.GroupBy(a => a.AssignmentId))
        {
            var months = g.SelectMany(a => a.Months).Where(m => m.Year == year && m.Hours > 0).ToList();
            if (months.Count == 0) continue;
            var a = g.First().Assignment!;
            assignments.Add(new UnderlagAssignmentDto($"a:{a.Id}", a.Id, a.Name, a.Object?.Name,
                a.Object is { } o ? ObjectTypeLabel(o.Type) : null, months.Sum(m => m.Hours),
                Ym(year, months.Min(m => m.Month)), Ym(year, months.Max(m => m.Month)),
                a.Applications.Where(x => x.Application != null).Select(x => x.Application!.Name).Order().ToList()));
        }
        assignments = assignments.OrderByDescending(a => a.Hours).ThenBy(a => a.Name).ToList();

        // Beläggningen per månad.
        var capacity = CapacityCalculator.ForYear(resource, settings, year);
        var allocated = new int[12];
        foreach (var m in allocations.SelectMany(a => a.Months).Where(m => m.Year == year))
            allocated[m.Month - 1] += m.Hours;
        var occupancy = Enumerable.Range(1, 12).Select(m => new UnderlagMonthDto(m, allocated[m - 1], capacity[m - 1],
            CapacityCalculator.UtilizationPercent(allocated[m - 1], capacity[m - 1]))).ToList();
        var worked = occupancy.Where(o => o.Capacity > 0).ToList();
        var numbers = new UnderlagNumbersDto(allocated.Sum(), assignments.Count,
            assignments.SelectMany(a => a.Applications).Distinct().Count(),
            worked.Count == 0 ? null : CapacityCalculator.UtilizationPercent(worked.Sum(o => o.Allocated), worked.Sum(o => o.Capacity)),
            worked.Count(o => o.Percent > 100));

        // Kompetensplanerna: den senaste som har öppnat före samtalsperiodens slut, och den före.
        var plans = await db.CompetencyPlans.AsNoTracking().Include(p => p.Period).Include(p => p.Rows).Include(p => p.Wishes)
            .Where(p => p.ResourceId == resourceId && p.Period!.OpensOn <= period.ClosesOn)
            .OrderByDescending(p => p.Period!.OpensOn).Take(2).ToListAsync();
        UnderlagPlanDto? PlanDto(CompetencyPlan? p) => p is null ? null : new UnderlagPlanDto(p.Period!.Name,
            CompetencyPlans.StatusLabel(p.Status), p.GoalNow, p.TargetRole,
            p.Rows.OrderBy(r => r.SortOrder)
                .Where(r => CompetencyPlans.IsMove(r.Current, r.Target) || r.PreviousTarget is not null)
                .Select(r => new UnderlagMoveDto(r.Title, r.Current, r.Target, r.HowText, r.FollowUpOn,
                    r.MoveStatus is { } ms ? CompetencyPlans.MoveStatusLabel(ms) : null,
                    CompetencyPlans.Result(r.PreviousCurrent, r.PreviousTarget, r.Current),
                    r.Hindrance is { } h ? CompetencyPlans.HindranceLabel(h) : null)).ToList());
        var current = plans.ElementAtOrDefault(0);
        var previous = plans.ElementAtOrDefault(1);

        // Vilja och vilja mot planerade uppdrag det första halvåret.
        var wishes = current?.Wishes.Where(w => w.StillRelevant != false).OrderBy(w => w.Kind).ThenBy(w => w.SortOrder).ToList() ?? [];
        var signals = new List<UnderlagWishSignalDto>();
        if (wishes.Count > 0)
        {
            var planned = allocations
                .Select(a => (a.Assignment!, Hours: a.Months.Where(m => m.Year == period.Year && m.Month <= 6).Sum(m => m.Hours)))
                .Where(x => x.Hours > 0).ToList();
            var lookup = await Wishes.LoadLookupAsync(db);
            var appIds = planned.SelectMany(p => p.Item1.Applications.Select(x => x.ApplicationId)).Distinct().ToList();
            var apps = await db.Applications.AsNoTracking().Include(x => x.FieldValues).ThenInclude(v => v.Field)
                .Where(x => appIds.Contains(x.Id)).ToListAsync();
            var targets = planned.Select(p => (Target: Wishes.TargetFor(p.Item1,
                apps.Where(x => p.Item1.Applications.Any(aa => aa.ApplicationId == x.Id))), p.Hours)).ToList();
            foreach (var w in wishes.Where(w => Wishes.IsPositive(w.Kind) || Wishes.IsNegative(w.Kind)))
            {
                var hours = targets.Where(t => Wishes.Match(w, t.Target, lookup) is not null).Sum(t => t.Hours);
                var label = CompetencyPlans.WishKindLabel(w.Kind);
                if (Wishes.IsPositive(w.Kind) && hours == 0)
                    signals.Add(new UnderlagWishSignalDto(label, w.Text, 0, "Inga planerade timmar det första halvåret"));
                else if (Wishes.IsNegative(w.Kind) && hours >= ManyHours)
                    signals.Add(new UnderlagWishSignalDto(label, w.Text, hours, $"{hours} h planerade det första halvåret"));
                else
                    signals.Add(new UnderlagWishSignalDto(label, w.Text, hours, hours > 0 ? $"{hours} h planerade" : "Inga planerade timmar"));
            }
        }

        // Förra årets överenskommelser.
        var prevConv = await db.Conversations.AsNoTracking().Include(c => c.Period).Include(c => c.Actions)
            .Where(c => c.ResourceId == resourceId && c.Id != conversationId && c.Period!.Year < period.Year)
            .OrderByDescending(c => c.Period!.Year).FirstOrDefaultAsync();
        var prevActions = prevConv?.Actions.OrderBy(a => a.SortOrder).Select(a => new UnderlagActionDto(prevConv.Period!.Name, a.Text,
            a.Owner, a.DueOn, ActionStatusLabel(a.Status))).ToList() ?? [];

        var slug = resource.Slug;
        return new UnderlagDto(year, DateTime.UtcNow, assignments, numbers, occupancy, PlanDto(previous), PlanDto(current),
            current is null ? null : slug,
            wishes.Select(w => new UnderlagWishDto(CompetencyPlans.WishKindLabel(w.Kind), w.Text)).ToList(), signals, prevActions);
    }

    public static UnderlagDto? ReadSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<UnderlagDto>(json, Json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Underlaget utan raderna som medarbetaren har dolt (för chefen).</summary>
    public static UnderlagDto WithoutHidden(UnderlagDto u, IReadOnlyCollection<string> hidden) =>
        hidden.Count == 0 ? u : u with { Assignments = u.Assignments.Where(a => !hidden.Contains(a.Key)).ToList() };
}
