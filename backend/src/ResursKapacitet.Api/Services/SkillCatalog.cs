using System.Text;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// En kompetens i katalogen. People: antalet aktiva personer som visar sina kompetenser, det som alla ser.
/// Total: alla som har kompetensen, även inaktiva och de som döljer sina kompetenser. Distinct: kompetenser med liknande
/// namn som har markerats som olika (v1.16.1). Total och Distinct bara för planerare och admin.
/// </summary>
public record SkillDto(int Id, string Name, string? Category, List<string> Aliases, int People, int? Total,
    List<int>? Distinct = null, List<SkillNodeDto>? Nodes = null);

/// <summary>
/// Ett område i kompetensmatrisen som kompetensen är kopplad till (v1.25). Path: rubrikerna från roten till området.
/// Key: närmaste nyckelkompetens, området självt eller en förälder. Order: områdets plats i trädet, uppifrån och ned.
/// </summary>
public record SkillNodeDto(int Id, string Title, List<string> Path, int? KeyId, string? Key, int Order);

/// <summary>
/// Ändra en kompetens. Null lämnar fältet orört. Aliases ersätter de andra stavningarna. NodeIds ersätter områdena i
/// kompetensmatrisen som kompetensen är kopplad till (v1.25).
/// </summary>
public record SkillRequest(string? Name, string? Category = null, List<string>? Aliases = null, List<int>? NodeIds = null);

public record SkillMergeRequest(int? IntoId);

/// <summary>Markera två kompetenser som olika, så att de inte föreslås för sammanslagning.</summary>
public record SkillDistinctRequest(int? OtherId);

/// <summary>Resultatet av en ändring: kompetensen och hur många personer som berördes.</summary>
public record SkillSavedDto(SkillDto? Skill, int People, string Message);

/// <summary>
/// Kompetenskatalogen (v1.16). Kompetenserna jämförs på en nyckel: gemener, utan mellanslag, punkter, bindestreck och
/// understreck, så att "Vue.js", "VueJS" och "vue js" blir samma. En sammanslagen kompetens sparas som en annan
/// stavning (alias). Samma nyckel finns i frontend/src/utils/skills.js.
/// Resource.Skills (texten) skrivs alltid med katalogens namn, så att en äldre version fungerar efter en rollback.
/// </summary>
public static class SkillCatalog
{
    public const string EntityType = "Kompetens";
    public const int NameMaxLength = PersonPages.SkillMaxLength;
    public const int CategoryMaxLength = 40;
    public const int MaxAliases = 20;

    /// <summary>Kategorierna som föreslås. Kategorin är fritext, så fler kan läggas till.</summary>
    public static readonly string[] DefaultCategories =
        ["Språk", "Ramverk", "Plattform och moln", "Data", "Test", "Metod", "Verksamhet", "Övrigt"];

    /// <summary>Nyckeln som kompetenser jämförs på.</summary>
    public static string Key(string? name)
    {
        var sb = new StringBuilder();
        foreach (var ch in (name ?? "").Normalize(NormalizationForm.FormC))
            if (!char.IsWhiteSpace(ch) && ch is not ('.' or '-' or '_')) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>Trimmar och slår ihop mellanslag. Null när namnet saknar tecken som räknas, t.ex. bara punkter.</summary>
    public static string? CleanName(string? name)
    {
        var n = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return Key(n).Length == 0 ? null : n;
    }

    public static string People(int n) => n == 1 ? "1 person" : $"{n} personer";

    /// <summary>Katalogen i minnet, med uppslag på nyckeln för både namn och andra stavningar.</summary>
    public sealed class Index
    {
        private readonly AppDbContext db;
        private readonly Dictionary<string, Skill> byKey = new();
        public List<Skill> All { get; }

        private Index(AppDbContext db, List<Skill> skills)
        {
            this.db = db;
            All = skills;
            Rebuild();
        }

        public static async Task<Index> LoadAsync(AppDbContext db) =>
            new(db, await db.Skills.Include(s => s.Aliases).ToListAsync());

        /// <summary>Bygger om uppslaget, t.ex. efter ett namnbyte.</summary>
        public void Rebuild()
        {
            byKey.Clear();
            foreach (var s in All)
            {
                foreach (var a in s.Aliases) byKey[a.Key] = s;
                byKey[s.Key] = s;
            }
        }

        public Skill? Find(string? name) => byKey.GetValueOrDefault(Key(name));

        public Skill? ById(int id) => All.FirstOrDefault(s => s.Id == id);

        /// <summary>Kompetensen för ett namn. Finns den inte läggs den till i katalogen, stavad som den skrevs.</summary>
        public Skill Resolve(string name)
        {
            var key = Key(name);
            if (byKey.TryGetValue(key, out var skill)) return skill;
            skill = new Skill { Name = name.Length > NameMaxLength ? name[..NameMaxLength] : name, Key = key };
            db.Skills.Add(skill);
            All.Add(skill);
            byKey[key] = skill;
            return skill;
        }

        /// <summary>Kompetensen som använder nyckeln, som namn eller annan stavning. Null om ingen gör det.</summary>
        public Skill? Owner(string key) => byKey.GetValueOrDefault(key);
    }

    /// <summary>
    /// Sätter personens kompetenser: kopplingarna och texten. names: städade namn (PersonPages.CleanSkills).
    /// För en befintlig resurs måste SkillLinks vara inlästa. Returnerar katalogens namn i ordning.
    /// </summary>
    public static List<string> SetSkills(AppDbContext db, Resource r, IEnumerable<string> names, Index catalog)
    {
        var skills = new List<Skill>();
        foreach (var n in names)
        {
            var s = catalog.Resolve(n);
            if (!skills.Contains(s)) skills.Add(s);
        }
        bool Same(ResourceSkill link, Skill s) => ReferenceEquals(link.Skill, s) || (s.Id != 0 && link.SkillId == s.Id);
        foreach (var link in r.SkillLinks.ToList())
        {
            var i = skills.FindIndex(s => Same(link, s));
            if (i < 0)
            {
                r.SkillLinks.Remove(link);
                db.ResourceSkills.Remove(link);
            }
            else link.SortOrder = i + 1;
        }
        for (var i = 0; i < skills.Count; i++)
            if (!r.SkillLinks.Any(l => Same(l, skills[i])))
                r.SkillLinks.Add(new ResourceSkill { Skill = skills[i], SortOrder = i + 1 });
        var result = skills.Select(s => s.Name).ToList();
        r.Skills = result.Count == 0 ? null : string.Join('\n', result);
        return result;
    }

    /// <summary>Skriver om texten från kopplingarna, t.ex. efter ett namnbyte. Kopplingarna och kompetenserna måste vara inlästa.</summary>
    public static void RewriteText(Resource r)
    {
        var names = r.SkillLinks.OrderBy(l => l.SortOrder).Select(l => l.Skill?.Name).OfType<string>().ToList();
        r.Skills = names.Count == 0 ? null : string.Join('\n', names);
    }

    /// <summary>
    /// Tar bort kompetenser som ingen har och som saknar kategori och andra stavningar, så att katalogen inte växer med
    /// stavfel. Körs efter SaveChanges. Kompetenser som admin har ordnat finns kvar.
    /// </summary>
    public static async Task<int> PruneAsync(AppDbContext db)
    {
        // Kompetenser som är kopplade till kompetensmatrisen (v1.19) eller är behov på ett uppdrag (v1.37) behålls.
        var orphans = await db.Skills.Where(s => s.Category == null && !s.Aliases.Any() && !s.Resources.Any()
            && !db.CompetencyNodeSkills.Any(l => l.SkillId == s.Id)
            && !db.AssignmentSkills.Any(l => l.SkillId == s.Id)).ToListAsync();
        if (orphans.Count == 0) return 0;
        db.Skills.RemoveRange(orphans);
        await db.SaveChangesAsync();
        return orphans.Count;
    }

    /// <summary>
    /// Vid start: jämför texten med kopplingarna och bygger om kopplingarna där de skiljer sig. Det tar hand om den första
    /// uppgraderingen och om ändringar som gjorts i en äldre version. Texten vinner. En ny kompetens som skrivs på flera
    /// sätt får den vanligaste stavningen.
    /// </summary>
    public static async Task SyncAsync(AppDbContext db, ILogger logger)
    {
        var resources = await db.Resources.Include(r => r.SkillLinks).ToListAsync();
        var catalog = await Index.LoadAsync(db);
        // Första gången finns inga kopplingar, men kanske kompetenser som lagts in i förväg (t.ex. demodatan).
        var wasEmpty = resources.All(r => r.SkillLinks.Count == 0);
        List<string> Names(Resource r) => PersonPages.CleanSkills(PersonPages.SplitSkills(r.Skills));
        List<string> Linked(Resource r) =>
            r.SkillLinks.OrderBy(l => l.SortOrder).Select(l => catalog.ById(l.SkillId)?.Name ?? "").ToList();
        var stale = resources.Where(r => !PersonPages.SplitSkills(r.Skills).SequenceEqual(Linked(r), StringComparer.Ordinal)).ToList();
        if (stale.Count > 0)
        {
            var spellings = stale.SelectMany(Names).Where(n => catalog.Find(n) is null).GroupBy(Key);
            foreach (var g in spellings)
                catalog.Resolve(g.GroupBy(n => n, StringComparer.Ordinal)
                    .OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key);
            foreach (var r in stale) SetSkills(db, r, Names(r), catalog);
            var people = stale.Count(r => r.Skills is not null);
            var summary = wasEmpty
                ? $"Kompetenskatalogen skapades: {catalog.All.Count} kompetenser från {People(people)}"
                : $"Kompetenserna kopplades till katalogen igen för {People(stale.Count)}";
            db.Log("System", EntityType, null, wasEmpty ? "Skapad" : "Ändrad", summary);
            await db.SaveChangesAsync();
            logger.LogInformation("{Summary}", summary);
        }
        await PruneAsync(db);
    }

    /// <summary>
    /// Katalogen med antal. Den som döljer sina kompetenser, och inaktiva, räknas bara i Total, som bara planerare får.
    /// </summary>
    public static async Task<List<SkillDto>> ListAsync(AppDbContext db, bool planner, CancellationToken ct = default)
    {
        var skills = await db.Skills.AsNoTracking().Include(s => s.Aliases).ToListAsync(ct);
        var links = await db.ResourceSkills.AsNoTracking()
            .Select(l => new { l.SkillId, l.Resource!.IsActive, l.Resource.HiddenSections }).ToListAsync(ct);
        var visible = links.Where(l => l.IsActive && !Sections.Parse(l.HiddenSections, PersonPages.Sections).Contains(PersonPages.Skills))
            .GroupBy(l => l.SkillId).ToDictionary(g => g.Key, g => g.Count());
        var total = links.GroupBy(l => l.SkillId).ToDictionary(g => g.Key, g => g.Count());
        var pairs = planner ? await db.SkillDistinctPairs.AsNoTracking().ToListAsync(ct) : [];
        var distinct = pairs.SelectMany(p => new[] { (Id: p.FirstId, Other: p.SecondId), (Id: p.SecondId, Other: p.FirstId) })
            .ToLookup(p => p.Id, p => p.Other);
        var places = await MatrixPlacesAsync(db, ct);
        var nodeLinks = (await db.CompetencyNodeSkills.AsNoTracking().ToListAsync(ct)).ToLookup(l => l.SkillId, l => l.NodeId);
        return skills
            .Select(s => new SkillDto(s.Id, s.Name, s.Category,
                s.Aliases.Select(a => a.Name).Order(ApplicationViews.Swedish).ToList(),
                visible.GetValueOrDefault(s.Id), planner ? total.GetValueOrDefault(s.Id) : null,
                planner ? distinct[s.Id].Order().ToList() : null,
                nodeLinks[s.Id].Select(id => places.GetValueOrDefault(id)).OfType<SkillNodeDto>().OrderBy(n => n.Order).ToList()))
            // De som inte syns för någon och saknar kategori och stavningar visas inte för andra än planerare.
            .Where(s => planner || s.People > 0 || s.Category is not null || s.Aliases.Count > 0)
            .OrderBy(s => s.Name, ApplicationViews.Swedish).ToList();
    }

    /// <summary>
    /// Var varje område ligger i kompetensmatrisen (v1.25): rubrikerna från roten, närmaste nyckelkompetens och
    /// platsen i trädet uppifrån och ned. Används för att visa och gruppera kompetenserna efter matrisen.
    /// </summary>
    public static async Task<Dictionary<int, SkillNodeDto>> MatrixPlacesAsync(AppDbContext db, CancellationToken ct = default)
    {
        var nodes = await db.CompetencyNodes.AsNoTracking()
            .Select(n => new { n.Id, n.ParentId, n.Title, n.IsKeyCompetency, n.SortOrder }).ToListAsync(ct);
        var children = nodes.ToLookup(n => n.ParentId);
        var result = new Dictionary<int, SkillNodeDto>();
        var order = 0;
        void Walk(int? parentId, List<string> path, int? keyId, string? key)
        {
            foreach (var n in children[parentId].OrderBy(n => n.SortOrder).ThenBy(n => n.Id))
            {
                if (result.ContainsKey(n.Id)) continue; // skydd mot cykler
                var p = new List<string>(path) { n.Title };
                var (k, kt) = n.IsKeyCompetency ? (n.Id, n.Title) : (keyId, key);
                result[n.Id] = new SkillNodeDto(n.Id, n.Title, p, k, kt, ++order);
                Walk(n.Id, p, k, kt);
            }
        }
        Walk(null, [], null, null);
        return result;
    }

    /// <summary>
    /// Kontrollerar andra stavningar för en kompetens. Returnerar ett fel, eller de städade stavningarna.
    /// Stavningar med samma nyckel som kompetensen hoppas över.
    /// </summary>
    public static (string? Error, List<(string Name, string Key)> Aliases) CleanAliases(Skill skill, string skillKey,
        IEnumerable<string>? input, Index catalog)
    {
        var result = new List<(string, string)>();
        foreach (var raw in input ?? [])
        {
            var name = CleanName(raw);
            if (name is null) continue;
            if (name.Length > NameMaxLength) return ($"Stavningen \"{name}\" är för lång (högst {NameMaxLength} tecken).", []);
            var key = Key(name);
            if (key == skillKey || result.Any(r => r.Item2 == key)) continue;
            if (catalog.Owner(key) is { } other && other != skill)
                return ($"{name} används redan av kompetensen {other.Name}. Slå ihop dem i stället.", []);
            result.Add((name, key));
        }
        if (result.Count > MaxAliases) return ($"Högst {MaxAliases} andra stavningar.", []);
        return (null, result);
    }

    /// <summary>Ersätter kompetensens andra stavningar.</summary>
    public static void SetAliases(AppDbContext db, Skill skill, List<(string Name, string Key)> aliases)
    {
        foreach (var a in skill.Aliases.ToList())
            if (!aliases.Any(x => x.Key == a.Key))
            {
                skill.Aliases.Remove(a);
                db.SkillAliases.Remove(a);
            }
        foreach (var (name, key) in aliases)
        {
            if (skill.Aliases.FirstOrDefault(a => a.Key == key) is { } existing) existing.Name = name;
            else skill.Aliases.Add(new SkillAlias { Name = name, Key = key });
        }
    }

    public static string? CleanCategory(string? category, out string? error)
    {
        error = null;
        var c = string.IsNullOrWhiteSpace(category) ? null : string.Join(' ', category.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (c is { Length: > CategoryMaxLength }) error = $"Kategorin får vara högst {CategoryMaxLength} tecken.";
        return c;
    }
}
