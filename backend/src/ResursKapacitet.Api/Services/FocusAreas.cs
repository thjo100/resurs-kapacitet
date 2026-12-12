using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Ett fokusområde (v1.17). People: aktiva personer som har området. Responsible: de områdesansvariga, i namnordning.
/// Inaktiva områden och inaktiva ansvariga visas bara för planerare och admin.
/// </summary>
public record FocusAreaDto(int Id, string Name, string Slug, string? Description, int SortOrder, bool IsActive,
    List<PersonRefDto> Responsible, int People);

/// <summary>Ett av personens fokusområden, på personkorten, teamsidan och personsidan.</summary>
public record PersonFocusDto(int Id, string Name, string Slug, bool IsResponsible);

/// <summary>Nytt eller ändrat fokusområde. Null lämnar fältet orört vid ändring.</summary>
public record FocusAreaRequest(string? Name, string? Description = null, bool? IsActive = null);

public record FocusAreaOrderRequest(List<int>? Ids);

public record FocusResponsibleRequest(List<int>? ResourceIds);

/// <summary>
/// Fokusområden (v1.17): en kort lista med breda områden som admin håller, t.ex. Frontend och Arkitektur. Personen väljer
/// själv 0–3 fokusområden på sin sida. Områdesansvarig är ett uppdrag som planerare och admin ger, och personen kan inte
/// ta bort ett område den är ansvarig för. Namnen "Fokusområde" och "Områdesansvarig" finns bara i gränssnittets texter.
/// </summary>
public static class FocusAreas
{
    public const string EntityType = "Fokusområde";
    public const int MaxPerPerson = 3;
    public const int NameMaxLength = 40;
    public const int DescriptionMaxLength = 200;

    /// <summary>
    /// Förslag på fokusområden. Admin lägger till dem med ett klick (de som saknas), och demodatan börjar med dem.
    /// I drift finns inga områden från början.
    /// </summary>
    public static readonly (string Name, string Description)[] Suggested =
    [
        ("Frontend", "Webbgränssnitt, komponenter och designsystem."), ("Backend", "API:er, tjänster och databaser."),
        ("Integration", "Kopplingar mellan system, meddelanden och API-hantering."),
        ("Arkitektur", "Helheten, riktlinjer och tekniska vägval."), ("Säkerhet", "Inloggning, behörigheter och säker kod."),
        ("Test", "Testautomation, testmiljöer och kvalitet."), ("Data", "Rapporter, dataflöden och databaser."),
        ("DevOps och drift", "Bygge, driftsättning och övervakning."),
        ("UX och tillgänglighet", "Användarupplevelse, design och tillgänglighet."),
    ];

    public static string? CleanName(string? name)
    {
        var n = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return n.Length == 0 ? null : n;
    }

    public static string? CleanDescription(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static bool SameName(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Området för ett namn eller en adress, t.ex. "frontend".</summary>
    public static FocusArea? Find(IEnumerable<FocusArea> areas, string? nameOrSlug)
    {
        var n = CleanName(nameOrSlug);
        if (n is null) return null;
        var slug = Slugs.Slugify(n);
        return areas.FirstOrDefault(a => SameName(a.Name, n)) ?? areas.FirstOrDefault(a => a.Slug == slug);
    }

    /// <summary>Är kopplingen till området? Ett nytt område (från JSON-importen) har inget id ännu.</summary>
    private static bool Is(ResourceFocusArea l, FocusArea area) => l.FocusArea == area || (area.Id != 0 && l.FocusAreaId == area.Id);

    /// <summary>"1 person" / "3 personer".</summary>
    public static string People(int n) => SkillCatalog.People(n);

    /// <summary>
    /// Fokusområdena per person, bara aktiva områden. De personen är ansvarig för först, sedan i personens ordning.
    /// </summary>
    public static async Task<Dictionary<int, List<PersonFocusDto>>> ForPeopleAsync(AppDbContext db, IEnumerable<int>? ids = null,
        CancellationToken ct = default)
    {
        var q = db.ResourceFocusAreas.AsNoTracking().Where(l => l.FocusArea!.IsActive);
        if (ids is not null)
        {
            var set = ids.ToList();
            q = q.Where(l => set.Contains(l.ResourceId));
        }
        var links = await q.Select(l => new
        {
            l.ResourceId, l.FocusAreaId, l.FocusArea!.Name, l.FocusArea.Slug, l.IsResponsible, l.SortOrder,
            AreaOrder = l.FocusArea.SortOrder,
        }).ToListAsync(ct);
        return links.GroupBy(l => l.ResourceId).ToDictionary(g => g.Key, g => g
            .OrderByDescending(l => l.IsResponsible).ThenBy(l => l.SortOrder).ThenBy(l => l.AreaOrder)
            .Select(l => new PersonFocusDto(l.FocusAreaId, l.Name, l.Slug, l.IsResponsible)).ToList());
    }

    /// <summary>
    /// Sätter personens egna fokusområden från namn eller adresser, i den ordningen. Områden personen är ansvarig för
    /// behålls, och kopplingar till inaktiva områden lämnas orörda. Returnerar ett fel, eller null.
    /// </summary>
    public static string? SetForPerson(AppDbContext db, Resource r, IEnumerable<string> names, List<FocusArea> areas)
    {
        var chosen = new List<FocusArea>();
        foreach (var raw in names)
        {
            if (CleanName(raw) is not { } name) continue;
            if (Find(areas.Where(a => a.IsActive), name) is not { } area) return $"Fokusområdet {name} finns inte.";
            if (!chosen.Contains(area)) chosen.Add(area);
        }
        bool Active(ResourceFocusArea l) => (l.FocusArea ?? areas.FirstOrDefault(a => a.Id == l.FocusAreaId))?.IsActive ?? true;
        bool IsChosen(ResourceFocusArea l) => chosen.Any(a => Is(l, a));
        var responsible = r.FocusLinks.Where(l => l.IsResponsible && Active(l)).ToList();
        var total = chosen.Count + responsible.Count(l => !IsChosen(l));
        if (total > Math.Max(MaxPerPerson, responsible.Count)) return $"Högst {MaxPerPerson} fokusområden.";

        foreach (var l in r.FocusLinks.Where(l => !l.IsResponsible && Active(l) && !IsChosen(l)).ToList())
        {
            r.FocusLinks.Remove(l);
            db.ResourceFocusAreas.Remove(l);
        }
        // Personens ordning först, sedan de områden den är ansvarig för men inte valt.
        var placed = new HashSet<ResourceFocusArea>();
        var order = 1;
        foreach (var area in chosen)
        {
            var link = r.FocusLinks.FirstOrDefault(l => Is(l, area));
            if (link is null)
            {
                link = new ResourceFocusArea { ResourceId = r.Id, Resource = r, FocusAreaId = area.Id, FocusArea = area };
                r.FocusLinks.Add(link);
            }
            link.SortOrder = order++;
            placed.Add(link);
        }
        foreach (var l in r.FocusLinks.Where(l => !placed.Contains(l)).OrderBy(l => l.SortOrder).ToList()) l.SortOrder = order++;
        return null;
    }

    /// <summary>
    /// Sätter de områdesansvariga. Den som inte längre är ansvarig behåller området som fokusområde. Returnerar namnen
    /// före och efter, för loggen.
    /// </summary>
    public static (List<string> Before, List<string> After) SetResponsible(AppDbContext db, FocusArea area, List<Resource> people)
    {
        // Nya personer och områden (från JSON-importen) har inget id ännu, så de jämförs som objekt.
        static bool Same(ResourceFocusArea l, Resource p) => l.Resource == p || (p.Id != 0 && l.ResourceId == p.Id);
        var before = area.Resources.Where(l => l.IsResponsible).Select(l => l.Resource!.Name).Order(ApplicationViews.Swedish).ToList();
        foreach (var l in area.Resources.Where(l => l.IsResponsible && !people.Any(p => Same(l, p)))) l.IsResponsible = false;
        foreach (var p in people)
        {
            var link = p.FocusLinks.FirstOrDefault(l => Is(l, area)) ?? area.Resources.FirstOrDefault(l => Same(l, p));
            if (link is null)
            {
                link = new ResourceFocusArea
                {
                    ResourceId = p.Id, Resource = p, FocusAreaId = area.Id, FocusArea = area,
                    SortOrder = p.FocusLinks.Count == 0 ? 1 : p.FocusLinks.Max(x => x.SortOrder) + 1,
                };
                p.FocusLinks.Add(link);
                area.Resources.Add(link);
                db.ResourceFocusAreas.Add(link);
            }
            else if (!area.Resources.Contains(link)) area.Resources.Add(link);
            link.IsResponsible = true;
        }
        var after = people.Select(p => p.Name).Order(ApplicationViews.Swedish).ToList();
        return (before, after);
    }

    /// <summary>Alla fokusområden i ordning. Andra än planerare ser bara aktiva områden och aktiva ansvariga.</summary>
    public static async Task<List<FocusAreaDto>> ListAsync(AppDbContext db, bool planner, CancellationToken ct = default)
    {
        var areas = await db.FocusAreas.AsNoTracking().Include(a => a.Resources).ThenInclude(l => l.Resource)
            .AsSplitQuery().ToListAsync(ct);
        return areas.Where(a => planner || a.IsActive)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Name, ApplicationViews.Swedish)
            .Select(Dto(planner)).ToList();
    }

    public static Func<FocusArea, FocusAreaDto> Dto(bool planner) => a => new FocusAreaDto(a.Id, a.Name, a.Slug, a.Description,
        a.SortOrder, a.IsActive,
        a.Resources.Where(l => l.IsResponsible && l.Resource is { } r && (planner || r.IsActive))
            .Select(l => l.Resource!).OrderBy(r => r.Name, ApplicationViews.Swedish)
            .Select(r => new PersonRefDto(r.Id, r.Name, r.Slug ?? "")).ToList(),
        a.Resources.Count(l => l.Resource?.IsActive == true));

    /// <summary>Ledig adress för ett namn, t.ex. "UX och tillgänglighet" → "ux-och-tillganglighet".</summary>
    public static string SlugFor(string name, IEnumerable<FocusArea> others) =>
        Slugs.Unique(Slugs.Slugify(name), others.Select(a => a.Slug).ToHashSet(), "omrade");
}
