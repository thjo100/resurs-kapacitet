using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

// ---------------- DTO:er (v1.22) ----------------

public record WishTagDto(CompetencyWishKind Kind, string Text, int? NodeId, int? SkillId, int? ApplicationId);

/// <summary>Ett önskemål som matchar uppdraget. On säger vad det matchade, t.ex. "Vue 3 i Ärendehantering".</summary>
public record WishMatchDto(CompetencyWishKind Kind, string Text, string On);

/// <summary>
/// En persons önskemål i den senaste planperioden som har öppnat. Önskemål som personen markerat som inte längre
/// aktuella är borttagna. Matches är tom utan uppdrag.
/// </summary>
public record PersonWishesDto(int ResourceId, string Name, string Slug, int? TeamId, string PeriodName, string? GoalNow,
    string? TargetRole, CompetencyTeachWillingness? TeachWillingness, Dictionary<string, string> Comments,
    List<WishTagDto> Wishes, List<WishMatchDto> Matches);

public record WishesDto(int? AssignmentId, List<PersonWishesDto> People);

/// <summary>
/// Önskemål i planeringen (v1.22): planerare ser önskemålen från kompetensplanerna på teamsidan, under Utvecklare och
/// när de bemannar ett uppdrag. Ett önskemål matchar ett uppdrag när märket finns i uppdragets applikationer, i
/// applikationernas teknik (fälten i applikationsregistret) eller i uppdragets namn. Kompetenser i katalogen räknas
/// med sina andra stavningar, och ett område i matrisen med sina kopplade kompetenser.
/// Samma regler finns i frontend/src/utils/wishes.js (demoläget), med samma testfall.
/// </summary>
public static class Wishes
{
    /// <summary>Önskemål som är positiva för bemanningen och sorteras först.</summary>
    public static bool IsPositive(CompetencyWishKind k) => k is CompetencyWishKind.Mer or CompetencyWishKind.ByggaUpp;

    public static bool IsNegative(CompetencyWishKind k) => k is CompetencyWishKind.VillInte or CompetencyWishKind.Mindre;

    /// <summary>Delar en text i ord och jämför dem som kompetenser (utan skiftläge, punkter, bindestreck).</summary>
    public static string[] Words(string? text) =>
        (text ?? "").Split([' ', '\t', '\n', ',', ';', '/', '(', ')', '+', ':', '&', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(SkillCatalog.Key).Where(k => k.Length > 0).ToArray();

    /// <summary>
    /// Sant när alla ord i märket finns i följd i texten. "Vue" matchar "Vue 3" och ".NET" matchar ".NET 8", men "Java"
    /// matchar inte "JavaScript".
    /// </summary>
    public static bool Contains(string[] text, string[] term)
    {
        if (term.Length == 0 || term.Length > text.Length) return false;
        for (var i = 0; i + term.Length <= text.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < term.Length && ok; j++) ok = text[i + j] == term[j];
            if (ok) return true;
        }
        return false;
    }

    /// <summary>Det ett uppdrag kan matchas mot.</summary>
    public sealed class Target
    {
        public Dictionary<int, string> Applications { get; } = [];
        public List<(string[] Words, string Label)> Texts { get; } = [];

        public void Add(string? text, string label)
        {
            var words = Words(text);
            if (words.Length > 0) Texts.Add((words, label));
        }
    }

    /// <summary>
    /// Texten som ett teknikfält matchas på. Länkar räknas inte. Ja blir fältets namn (Container: Ja ger Container) och
    /// Nej räknas inte. Ett värde utan bokstäver får fältets namn före, så att Node-version 22 matchar Node.
    /// </summary>
    public static string? TechText(ApplicationFieldValue v) => TechTexts(v).FirstOrDefault();

    /// <summary>Texterna för alla värden i fältet: ett fält med flera värden (v1.31) ger en text per värde.</summary>
    public static IEnumerable<string> TechTexts(ApplicationFieldValue v) =>
        ApplicationViews.ValuesOf(v.Value).Select(x => TechText(v.Field, x)).OfType<string>();

    private static string? TechText(ApplicationField? f, string raw)
    {
        var value = raw.Trim();
        var field = f?.Name.Trim() ?? "";
        if (value.Length == 0 || f?.Type == ApplicationFieldType.Lank) return null;
        if (value.Equals("Ja", StringComparison.OrdinalIgnoreCase)) return field.Length > 0 ? field : null;
        if (value.Equals("Nej", StringComparison.OrdinalIgnoreCase)) return null;
        return value.Any(char.IsLetter) || field.Length == 0 ? value : $"{field} {value}";
    }

    /// <summary>Uppdragets applikationer, deras namn och teknik, värdet det uppgraderar från, och uppdragets namn.</summary>
    public static Target TargetFor(Assignment a, IEnumerable<Application> apps)
    {
        var t = new Target();
        foreach (var app in apps.OrderBy(x => x.Name, ApplicationViews.Swedish))
        {
            t.Applications[app.Id] = app.Name;
            t.Add(app.Name, app.Name);
            foreach (var v in app.FieldValues.OrderBy(v => v.Field?.SortOrder ?? 0))
                foreach (var tech in TechTexts(v)) t.Add(tech, $"{tech} i {app.Name}");
        }
        if (a.UpgradeOption?.Value is { } from) t.Add(from, $"uppgraderar från {from}");
        t.Add(a.Name, "uppdragets namn");
        return t;
    }

    /// <summary>Katalogen och matrisen som behövs för att räkna ut ett märkes andra stavningar.</summary>
    public sealed record Lookup(IReadOnlyList<Skill> Skills, IReadOnlyDictionary<int, List<int>> NodeSkills,
        IReadOnlyDictionary<int, string> NodeTitles)
    {
        private readonly Dictionary<int, Skill> _byId = Skills.ToDictionary(s => s.Id);
        private readonly Dictionary<string, Skill> _byKey = BuildKeys(Skills);

        private static Dictionary<string, Skill> BuildKeys(IEnumerable<Skill> skills)
        {
            var d = new Dictionary<string, Skill>();
            foreach (var s in skills)
            {
                d.TryAdd(SkillCatalog.Key(s.Name), s);
                foreach (var a in s.Aliases) d.TryAdd(SkillCatalog.Key(a.Name), s);
            }
            return d;
        }

        private static IEnumerable<string> Names(Skill s) => s.Aliases.Select(a => a.Name).Prepend(s.Name);

        /// <summary>Märkets text och dess andra stavningar.</summary>
        public List<string> Terms(CompetencyPlanWish w)
        {
            var terms = new List<string> { w.Text };
            var skills = new List<Skill>();
            if (w.SkillId is { } sid && _byId.TryGetValue(sid, out var skill)) skills.Add(skill);
            if (_byKey.TryGetValue(SkillCatalog.Key(w.Text), out var byText)) skills.Add(byText);
            if (w.NodeId is { } nid)
            {
                if (NodeTitles.TryGetValue(nid, out var title)) terms.Add(title);
                foreach (var id in NodeSkills.GetValueOrDefault(nid) ?? [])
                    if (_byId.TryGetValue(id, out var s)) skills.Add(s);
            }
            terms.AddRange(skills.SelectMany(Names));
            return terms.DistinctBy(SkillCatalog.Key).ToList();
        }
    }

    /// <summary>Det som matchade märket, eller null.</summary>
    public static string? Match(CompetencyPlanWish w, Target t, Lookup lookup)
    {
        if (w.ApplicationId is { } aid && t.Applications.TryGetValue(aid, out var appName)) return appName;
        foreach (var term in lookup.Terms(w))
        {
            var words = Words(term);
            foreach (var (text, label) in t.Texts)
                if (Contains(text, words)) return label;
        }
        return null;
    }

    public static List<WishMatchDto> Matches(IEnumerable<CompetencyPlanWish> wishes, Target t, Lookup lookup) =>
        wishes.Where(w => w.Kind != CompetencyWishKind.HallaKurs)
            .Select(w => (w, on: Match(w, t, lookup)))
            .Where(x => x.on is not null)
            .Select(x => new WishMatchDto(x.w.Kind, x.w.Text, x.on!))
            .ToList();

    /// <summary>Positivt tal när personen vill göra mer av det uppdraget har, negativt när personen hellre slipper.</summary>
    public static int Score(IEnumerable<WishMatchDto> matches) =>
        matches.Sum(m => IsPositive(m.Kind) ? 1 : IsNegative(m.Kind) ? -1 : 0);

    public static async Task<Lookup> LoadLookupAsync(AppDbContext db, CancellationToken ct = default)
    {
        var skills = await db.Skills.AsNoTracking().Include(s => s.Aliases).ToListAsync(ct);
        var nodeSkills = (await db.CompetencyNodeSkills.AsNoTracking().ToListAsync(ct))
            .GroupBy(x => x.NodeId).ToDictionary(g => g.Key, g => g.Select(x => x.SkillId).ToList());
        var titles = await db.CompetencyNodes.AsNoTracking().ToDictionaryAsync(n => n.Id, n => n.Title, ct);
        return new Lookup(skills, nodeSkills, titles);
    }

    /// <summary>
    /// Önskemålen för aktiva personer, valfritt i ett team, från varje persons senaste plan i en planperiod som har
    /// öppnat. Med ett uppdrag räknas också vilka önskemål som matchar det.
    /// </summary>
    public static async Task<WishesDto?> LoadAsync(AppDbContext db, int? teamId, int? assignmentId, CancellationToken ct = default)
    {
        Target? target = null;
        if (assignmentId is { } id)
        {
            var a = await db.Assignments.AsNoTracking().Include(x => x.UpgradeOption).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return null;
            var apps = await db.Applications.AsNoTracking()
                .Include(x => x.FieldValues).ThenInclude(v => v.Field)
                .Where(x => x.Assignments.Any(aa => aa.AssignmentId == id)).ToListAsync(ct);
            target = TargetFor(a, apps);
        }

        var today = CompetencyPlans.Today();
        var plans = await db.CompetencyPlans.AsNoTracking().Include(p => p.Wishes).Include(p => p.Period)
            .Include(p => p.Resource)
            .Where(p => p.Period!.OpensOn <= today && p.Resource!.IsActive && (teamId == null || p.Resource.TeamId == teamId))
            .ToListAsync(ct);
        var latest = plans.GroupBy(p => p.ResourceId)
            .Select(g => g.OrderByDescending(p => p.Period!.OpensOn).ThenByDescending(p => p.PeriodId).First());
        var lookup = target is null ? null : await LoadLookupAsync(db, ct);

        var people = new List<PersonWishesDto>();
        foreach (var p in latest)
        {
            var wishes = p.Wishes.Where(w => w.StillRelevant != false).OrderBy(w => w.Kind).ThenBy(w => w.SortOrder).ToList();
            var comments = CompetencyPlans.ReadComments(p.WishComments);
            if (wishes.Count == 0 && comments.Count == 0 && string.IsNullOrWhiteSpace(p.GoalNow)
                && string.IsNullOrWhiteSpace(p.TargetRole) && p.TeachWillingness is null) continue;
            var r = p.Resource!;
            people.Add(new PersonWishesDto(r.Id, r.Name, r.Slug ?? "", r.TeamId, p.Period!.Name, p.GoalNow, p.TargetRole,
                p.TeachWillingness, comments,
                wishes.Select(w => new WishTagDto(w.Kind, w.Text, w.NodeId, w.SkillId, w.ApplicationId)).ToList(),
                target is null ? [] : Matches(wishes, target, lookup!)));
        }
        return new WishesDto(assignmentId, people.OrderBy(x => x.Name, ApplicationViews.Swedish).ToList());
    }
}
