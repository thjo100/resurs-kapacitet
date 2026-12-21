using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

// ---------------- DTO:er (v1.37) ----------------

/// <summary>Ett kompetensbehov på ett uppdrag. Required: Måste, annars Bra att ha.</summary>
public record AssignmentSkillDto(int SkillId, string Name, bool Required);

/// <summary>Ett behov som skickas in. SkillId eller Name: ett namn som inte finns i katalogen läggs till där.</summary>
public record AssignmentSkillRequest(int? SkillId, string? Name, bool Required);

/// <summary>En kompetens i katalogen som kopplade applikationer eller uppdragets namn tyder på. On: var den hittades.</summary>
public record SkillSuggestionDto(int SkillId, string Name, string On);

/// <summary>Tid på andra uppdrag för samma applikation de senaste åren: timmar och uppdraget med flest timmar.</summary>
public record ExperienceDto(int Hours, string Assignment, string Application);

/// <summary>
/// En person och uppdragets behov. SkillIds: behoven personen har i katalogen. Focus: personens fokusområden som hör
/// till behoven. Free: ledig tid i perioden (kapacitet minus tilldelat). Wishes: önskemål som matchar uppdraget, bara
/// för planerare och admin.
/// </summary>
public record SkillMatchPersonDto(int ResourceId, string Name, string Slug, int? TeamId, string? TeamName, ResourceType Type,
    string? Role, List<int> SkillIds, List<string> Focus, ExperienceDto? Experience, int Free, List<WishMatchDto> Wishes);

/// <summary>Underlaget för Förslag på personer och Tilldela. FromMonth och ToMonth är 1–12 i Year.</summary>
public record SkillMatchesDto(int AssignmentId, int Year, int FromMonth, int ToMonth, int? ResponsibleTeamId,
    List<AssignmentSkillDto> Needs, List<SkillMatchPersonDto> People);

/// <summary>
/// Kompetensbehov på uppdrag (v1.37). Behoven väljs ur kompetenskatalogen som Måste eller Bra att ha. Matchningen går
/// bara på katalogen, fokusområden, tidigare tid på samma applikation och önskemål – aldrig på nivåerna i de privata
/// kompetensplanerna. Ordningen räknas i frontend/src/utils/match.js.
/// </summary>
public static class SkillNeeds
{
    public const int MaxNeeds = 30;
    public const string EntityType = "Uppdrag";

    /// <summary>Hur många år bakåt "Jobbat med appen" räknas, utöver det valda året.</summary>
    public const int ExperienceYears = 2;

    public static async Task<Dictionary<int, List<AssignmentSkillDto>>> ByAssignmentAsync(AppDbContext db, CancellationToken ct = default)
    {
        var rows = await db.AssignmentSkills.AsNoTracking()
            .Select(x => new { x.AssignmentId, x.SkillId, x.Skill!.Name, x.IsRequired, x.SortOrder }).ToListAsync(ct);
        return rows.GroupBy(x => x.AssignmentId).ToDictionary(g => g.Key,
            g => g.OrderByDescending(x => x.IsRequired).ThenBy(x => x.SortOrder)
                .Select(x => new AssignmentSkillDto(x.SkillId, x.Name, x.IsRequired)).ToList());
    }

    public static async Task<List<AssignmentSkillDto>> ForAssignmentAsync(AppDbContext db, int id, CancellationToken ct = default) =>
        (await ByAssignmentAsync(db, ct)).GetValueOrDefault(id) ?? [];

    /// <summary>"OpenID Connect (Måste), Vue" för ändringsloggen.</summary>
    public static string Describe(IEnumerable<AssignmentSkillDto> needs) =>
        string.Join(", ", needs.Select(n => n.Required ? $"{n.Name} (Måste)" : n.Name));

    /// <summary>
    /// Kompetenser i katalogen som finns i kopplade applikationers namn och teknik, i värdet uppdraget uppgraderar från
    /// eller i uppdragets namn. Samma regler som önskemålen (Wishes.Contains), så ".NET" matchar ".NET 8" men "Java"
    /// inte "JavaScript". Behov som redan finns föreslås inte.
    /// </summary>
    public static List<SkillSuggestionDto> Suggest(Wishes.Target target, IEnumerable<Skill> skills, ISet<int> existing)
    {
        var result = new List<SkillSuggestionDto>();
        foreach (var s in skills.OrderBy(s => s.Name, ApplicationViews.Swedish))
        {
            if (existing.Contains(s.Id)) continue;
            foreach (var name in s.Aliases.Select(a => a.Name).Prepend(s.Name))
            {
                var words = Wishes.Words(name);
                var hit = target.Texts.FirstOrDefault(t => Wishes.Contains(t.Words, words));
                if (hit.Label is null) continue;
                result.Add(new SkillSuggestionDto(s.Id, s.Name, hit.Label));
                break;
            }
        }
        return result;
    }

    public static async Task<List<SkillSuggestionDto>?> SuggestAsync(AppDbContext db, int id, CancellationToken ct = default)
    {
        var a = await db.Assignments.AsNoTracking().Include(x => x.UpgradeOption).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return null;
        var apps = await db.Applications.AsNoTracking().Include(x => x.FieldValues).ThenInclude(v => v.Field)
            .Where(x => x.Assignments.Any(aa => aa.AssignmentId == id)).ToListAsync(ct);
        var skills = await db.Skills.AsNoTracking().Include(s => s.Aliases).ToListAsync(ct);
        var existing = (await db.AssignmentSkills.Where(x => x.AssignmentId == id).Select(x => x.SkillId).ToListAsync(ct)).ToHashSet();
        return Suggest(Wishes.TargetFor(a, apps), skills, existing);
    }

    /// <summary>
    /// Perioden i året som ledig tid räknas för, 1–12: uppdragets start och slut när de ligger i året, och tidigast
    /// innevarande månad när året är i år. Samma som förvalet i Tilldela.
    /// </summary>
    public static (int From, int To) Period(Assignment a, int year, DateOnly today)
    {
        var from = year == today.Year ? today.Month : 1;
        if (a.StartDate is { } s && s.Year == year) from = Math.Max(from, s.Month);
        var to = a.EndDate is { } e && e.Year == year ? e.Month : 12;
        if (to < from) to = from;
        return (from, to);
    }

    /// <summary>Byter uppdragets behov. Ett namn som inte finns i katalogen läggs till där. Returnerar ett fel eller null.</summary>
    public static async Task<string?> ReplaceAsync(AppDbContext db, Assignment a, List<AssignmentSkillRequest> req)
    {
        if (req.Count > MaxNeeds) return $"Ett uppdrag kan ha högst {MaxNeeds} kompetensbehov.";
        var catalog = await SkillCatalog.Index.LoadAsync(db);
        var wanted = new List<(Skill Skill, bool Required)>();
        foreach (var r in req)
        {
            Skill? skill;
            if (r.SkillId is { } sid)
            {
                skill = catalog.ById(sid);
                if (skill is null) return "En av kompetenserna finns inte i katalogen.";
            }
            else
            {
                var name = SkillCatalog.CleanName(r.Name);
                if (name is null) return "Ange ett namn på kompetensen.";
                skill = catalog.Resolve(name);
            }
            // Samma kompetens två gånger blir en, och Måste vinner.
            var i = wanted.FindIndex(w => w.Skill == skill);
            if (i >= 0) wanted[i] = (skill, wanted[i].Required || r.Required);
            else wanted.Add((skill, r.Required));
        }

        bool Same(AssignmentSkill link, Skill sk) => ReferenceEquals(link.Skill, sk) || (sk.Id != 0 && link.SkillId == sk.Id);
        foreach (var link in a.Skills.ToList())
        {
            if (wanted.Any(w => Same(link, w.Skill))) continue;
            a.Skills.Remove(link);
            db.AssignmentSkills.Remove(link);
        }
        var order = 1;
        foreach (var (skill, required) in wanted)
        {
            var link = a.Skills.FirstOrDefault(l => Same(l, skill));
            if (link is null)
            {
                link = new AssignmentSkill { Skill = skill };
                a.Skills.Add(link);
            }
            link.IsRequired = required;
            link.SortOrder = order++;
        }
        return null;
    }

    /// <summary>Alla aktiva personer med det som matchar uppdragets behov. Null om uppdraget inte finns.</summary>
    public static async Task<SkillMatchesDto?> MatchesAsync(AppDbContext db, PlanningService planning, int id, int year,
        bool planner, CancellationToken ct = default)
    {
        var a = await db.Assignments.AsNoTracking().Include(x => x.Object).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return null;
        var needs = await ForAssignmentAsync(db, id, ct);
        var needIds = needs.Select(n => n.SkillId).ToHashSet();
        var (from, to) = Period(a, year, DateOnly.FromDateTime(DateTime.Now));

        var plan = await planning.BuildAsync(year, ct);
        var allocated = new Dictionary<int, int[]>();
        foreach (var row in plan.Allocations)
        {
            var sum = allocated.TryGetValue(row.ResourceId, out var x) ? x : allocated[row.ResourceId] = new int[12];
            for (var m = 0; m < 12; m++) sum[m] += row.Hours[m];
        }
        int Free(ResourceDto r)
        {
            var used = allocated.GetValueOrDefault(r.Id) ?? new int[12];
            var free = 0;
            for (var m = from - 1; m < to; m++) free += r.Capacity[m] - used[m];
            return free;
        }

        var skillsByPerson = (await db.ResourceSkills.AsNoTracking().Where(x => needIds.Contains(x.SkillId))
            .Select(x => new { x.ResourceId, x.SkillId }).ToListAsync(ct)).ToLookup(x => x.ResourceId, x => x.SkillId);

        // Fokusområden som hör till behoven: områdena i matrisen som behoven är kopplade till, och områdena ovanför.
        var nodes = await db.CompetencyNodes.AsNoTracking().Select(n => new { n.Id, n.ParentId, n.FocusAreaId }).ToDictionaryAsync(n => n.Id, ct);
        var needNodes = await db.CompetencyNodeSkills.AsNoTracking().Where(l => needIds.Contains(l.SkillId)).Select(l => l.NodeId).ToListAsync(ct);
        var focusIds = new HashSet<int>();
        foreach (var start in needNodes)
        {
            var seen = new HashSet<int>();
            for (var n = nodes.GetValueOrDefault(start); n is not null && seen.Add(n.Id); n = n.ParentId is { } p ? nodes.GetValueOrDefault(p) : null)
                if (n.FocusAreaId is { } f) focusIds.Add(f);
        }
        var focusByPerson = (await db.ResourceFocusAreas.AsNoTracking()
                .Where(x => focusIds.Contains(x.FocusAreaId) && x.FocusArea!.IsActive)
                .Select(x => new { x.ResourceId, x.FocusArea!.Name, x.FocusArea.SortOrder }).ToListAsync(ct))
            .ToLookup(x => x.ResourceId);

        // Jobbat med appen: tid på andra uppdrag för samma applikationer, det valda året och åren före.
        var appIds = await db.ApplicationAssignments.AsNoTracking().Where(x => x.AssignmentId == id).Select(x => x.ApplicationId).ToListAsync(ct);
        var experience = new Dictionary<int, ExperienceDto>();
        if (appIds.Count > 0)
        {
            var links = await db.ApplicationAssignments.AsNoTracking()
                .Where(x => appIds.Contains(x.ApplicationId) && x.AssignmentId != id)
                .Select(x => new { x.AssignmentId, App = x.Application!.Name }).ToListAsync(ct);
            var others = links.Select(l => l.AssignmentId).ToHashSet();
            var appOf = links.GroupBy(l => l.AssignmentId).ToDictionary(g => g.Key, g => g.Select(x => x.App).Order(ApplicationViews.Swedish).First());
            var rows = await db.AllocationMonths.AsNoTracking()
                .Where(m => others.Contains(m.Allocation!.AssignmentId) && m.Year >= year - ExperienceYears && m.Year <= year && m.Hours > 0)
                .Select(m => new { m.Allocation!.ResourceId, m.Allocation.AssignmentId, AssignmentName = m.Allocation.Assignment!.Name, m.Hours })
                .ToListAsync(ct);
            foreach (var g in rows.GroupBy(r => r.ResourceId))
            {
                var top = g.GroupBy(r => (r.AssignmentId, r.AssignmentName)).OrderByDescending(x => x.Sum(r => r.Hours)).First().Key;
                experience[g.Key] = new ExperienceDto(g.Sum(r => r.Hours), top.AssignmentName, appOf[top.AssignmentId]);
            }
        }

        var wishes = planner ? await Wishes.LoadAsync(db, null, id, ct) : null;
        var wishesBy = wishes?.People.ToDictionary(p => p.ResourceId, p => p.Matches) ?? [];
        var teams = plan.Teams.ToDictionary(t => t.Id, t => t.Name);

        var people = plan.Resources.Where(r => r.IsActive).Select(r => new SkillMatchPersonDto(r.Id, r.Name, r.Slug ?? "",
                r.TeamId, r.TeamId is { } t ? teams.GetValueOrDefault(t) : null, r.Type, r.Role,
                skillsByPerson[r.Id].Distinct().ToList(),
                focusByPerson[r.Id].OrderBy(f => f.SortOrder).Select(f => f.Name).Distinct().ToList(),
                experience.GetValueOrDefault(r.Id), Free(r), wishesBy.GetValueOrDefault(r.Id) ?? []))
            .OrderBy(p => p.Name, ApplicationViews.Swedish).ToList();

        return new SkillMatchesDto(id, year, from, to, a.Object?.ResponsibleTeamId, needs, people);
    }
}
