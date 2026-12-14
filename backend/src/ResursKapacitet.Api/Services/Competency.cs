using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

public record CompetencyLinkDto(string Title, string Url);

public record CompetencyNodeDto(int Id, int? ParentId, string Title, CompetencyPriority? Priority, string? DescriptionHtml,
    int SortOrder, bool IsKeyCompetency, string? CompetencyType, int? FocusAreaId, List<CompetencyLinkDto> Links, List<int> SkillIds);

public record CourseTeacherDto(int Id, string Name, string? Slug);

/// <summary>
/// En kurs. Interested är antalet intresserade och Interest om den inloggade är intresserad (v1.21). Vilka som är
/// intresserade (InterestedPeople) ser bara utbildningssamordnare och admin.
/// </summary>
public record CourseDto(int Id, int NodeId, string Title, DateTime Start, DateTime? End, string? Url, string? TeacherName,
    CourseTeacherDto? TeacherResource, string? Description, int Interested = 0, bool Interest = false,
    List<PersonRefDto>? InterestedPeople = null);

/// <summary>En kopplad kompetens med antal personer som visar den (inaktiva och de som döljer sina kompetenser räknas inte).</summary>
public record CompetencySkillDto(int Id, string Name, int People);

/// <summary>Ett fokusområde som ett område är kopplat till, med områdesansvariga.</summary>
public record CompetencyFocusDto(int Id, string Name, string Slug, List<PersonRefDto> Responsible);

/// <summary>
/// Hela kompetensmatrisen. Coverage (v1.21, linsen Behov och täckning): antalet personer per område som har någon av
/// områdets kopplade kompetenser, räknat som i katalogen. Områden utan kopplingar saknas.
/// </summary>
public record CompetencyModelDto(List<CompetencyNodeDto> Nodes, List<CourseDto> Courses, List<string> Levels, List<string> Types,
    List<CompetencySkillDto> Skills, List<CompetencyFocusDto> FocusAreas, Dictionary<int, int>? Coverage = null,
    int CourseCandidateThreshold = 3, int FollowUpWindowDays = 14, bool HasResource = false);

/// <summary>Nytt eller ändrat område, med alla fält från dialogen. ParentId används bara när området skapas (flytta: move).</summary>
public record CompetencyNodeRequest(int? ParentId, string? Title, string? Priority = null, string? DescriptionHtml = null,
    List<CompetencyLinkDto>? Links = null, bool? IsKeyCompetency = null, string? CompetencyType = null, List<int>? SkillIds = null,
    int? FocusAreaId = null);

public record CompetencyMoveRequest(int? ParentId, int Index);

public record CompetencyOutlineRequest(int? ParentId, string? Text);

/// <summary>
/// En rad i Kod-vyn. Key är id:t för ett befintligt område eller en tillfällig nyckel för ett nytt (t.ex. "n1"). ParentKey
/// pekar på en rad ovanför. Priority: Hog, Medel, Lag, Ingen eller null.
/// </summary>
public record CompetencyTreeItem(string? Key, string? ParentKey, string? Title, string? Priority);

public record CompetencyTreeRequest(List<CompetencyTreeItem>? Nodes);

/// <summary>En kompetenstyp i inställningarna. Previous: namnet före ett namnbyte, så att nyckelkompetenserna följer med.</summary>
public record CompetencyTypeEdit(string? Name, string? Previous = null);

public record CompetencySettingsRequest(List<string>? Levels, List<CompetencyTypeEdit>? Types, int? CourseCandidateThreshold = null,
    int? FollowUpWindowDays = null);

public record CourseRequest(int? NodeId, string? Title, DateTime? Start, DateTime? End = null, string? Url = null,
    string? TeacherName = null, int? TeacherResourceId = null, string? Description = null);

/// <summary>Ett område som ska tas bort: hur många underområden och kurser som följer med.</summary>
public record CompetencyDeleteInfo(int Nodes, int Courses);

/// <summary>
/// Kompetensmatrisen (v1.19): ett eller flera träd med områden som utbildningssamordnaren och admin håller. Ett område kan
/// ha prioritet, beskrivning, länkar, kurser, kopplade kompetenser i katalogen och ett fokusområde. Nyckelkompetenser blir
/// rader i kompetensplanen (v1.20).
/// </summary>
public static partial class Competency
{
    public const string EntityType = "Kompetensmatris";
    public const string CourseEntityType = "Kurs";
    public const int TitleMaxLength = 200;
    public const int TypeMaxLength = 40;
    public const int UrlMaxLength = 2000;
    public const int CourseDescriptionMaxLength = 10_000;
    public const int MaxLinks = 20;
    public const int MaxTypes = 10;
    public const int LevelMaxLength = 200;

    public static readonly string[] DefaultLevels =
    [
        "Ingen erfarenhet eller vill lämna området",
        "Väldigt lite erfarenhet, kan göra lite själv",
        "Grundläggande förståelse, kan göra mer själv men behöver lite stöd",
        "Kan använda i enklare projekt, mesta delen utan stöd",
        "Självständig och trygg, kan göra allt utan stöd",
        "Expert, kan stötta och lära ut till andra",
    ];

    public static readonly string[] DefaultTypes = ["Kärnkompetens", "Breddkompetens"];

    // ---------- Inställningar ----------

    public static List<string> Levels(AppSettings s) => ReadList(s.CompetencyLevels) is { Count: 6 } l ? l : [.. DefaultLevels];

    public static List<string> Types(AppSettings s) => ReadList(s.CompetencyTypes) ?? [.. DefaultTypes];

    private static List<string>? ReadList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<List<string>>(json); }
        catch (JsonException) { return null; }
    }

    public static string WriteList(IEnumerable<string> list) => JsonSerializer.Serialize(list.ToList());

    // ---------- Prioritet ----------

    /// <summary>"Hög", "Hog", "1" … till en prioritet. Tom text = null. Okänd text ger ett fel.</summary>
    public static bool TryParsePriority(string? text, out CompetencyPriority? priority)
    {
        priority = null;
        var t = (text ?? "").Trim().ToLowerInvariant();
        switch (t)
        {
            case "": return true;
            case "hog" or "hög" or "1": priority = CompetencyPriority.Hog; return true;
            case "medel" or "2": priority = CompetencyPriority.Medel; return true;
            case "lag" or "låg" or "3": priority = CompetencyPriority.Lag; return true;
            case "ingen" or "0": priority = CompetencyPriority.Ingen; return true;
            default: return false;
        }
    }

    public static string PriorityLabel(CompetencyPriority? p) => p switch
    {
        CompetencyPriority.Hog => "Hög",
        CompetencyPriority.Medel => "Medel",
        CompetencyPriority.Lag => "Låg",
        CompetencyPriority.Ingen => "Ingen",
        _ => "inte satt",
    };

    // ---------- Text ----------

    public static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Kontrollerar en länk: http, https eller mailto. Returnerar ett fel, eller null.</summary>
    public static string? CheckUrl(string? url, string field)
    {
        if (url is null) return null;
        if (url.Length > UrlMaxLength) return $"{field} får vara högst {UrlMaxLength} tecken.";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto"))
            return $"{field} måste börja med http:// eller https://";
        return null;
    }

    /// <summary>Städar länkarna. Returnerar ett fel, eller null.</summary>
    public static string? CleanLinks(List<CompetencyLinkDto>? input, out List<CompetencyLinkDto> links)
    {
        links = [];
        foreach (var l in input ?? [])
        {
            var url = l.Url?.Trim();
            if (string.IsNullOrEmpty(url)) continue;
            if (CheckUrl(url, "Länken") is { } error) return error;
            var title = Clean(l.Title) ?? url;
            if (title.Length > TitleMaxLength) return $"Länktiteln får vara högst {TitleMaxLength} tecken.";
            links.Add(new CompetencyLinkDto(title, url));
        }
        return links.Count > MaxLinks ? $"Högst {MaxLinks} länkar." : null;
    }

    /// <summary>Gammal beskrivning i vanlig text (den gamla appen) till HTML: ett stycke per tomrad, radbrytningar behålls.</summary>
    public static string? TextToHtml(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var paragraphs = text.Replace("\r", "").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim()).Where(p => p.Length > 0)
            .Select(p => "<p>" + string.Join("<br>", p.Split('\n').Select(System.Net.WebUtility.HtmlEncode)) + "</p>");
        return RichText.Sanitize(string.Concat(paragraphs));
    }

    // ---------- Trädet ----------

    /// <summary>Id:n för området och alla dess underområden.</summary>
    public static HashSet<int> Subtree(IEnumerable<CompetencyNode> nodes, int id)
    {
        var byParent = nodes.Where(n => n.ParentId is not null).ToLookup(n => n.ParentId!.Value);
        var result = new HashSet<int> { id };
        var queue = new Queue<int>([id]);
        while (queue.Count > 0)
            foreach (var c in byParent[queue.Dequeue()])
                if (result.Add(c.Id)) queue.Enqueue(c.Id);
        return result;
    }

    /// <summary>Rotens id för ett område.</summary>
    public static int RootOf(IReadOnlyDictionary<int, CompetencyNode> byId, int id)
    {
        var n = byId[id];
        for (var guard = 0; n.ParentId is { } p && byId.TryGetValue(p, out var parent) && guard < 1000; guard++) n = parent;
        return n.Id;
    }

    /// <summary>"Systemutvecklare › Frontend › HTML".</summary>
    public static string Path(IReadOnlyDictionary<int, CompetencyNode> byId, CompetencyNode node)
    {
        var parts = new List<string> { node.Title };
        for (var n = node; n.ParentId is { } p && byId.TryGetValue(p, out var parent) && parts.Count < 50; n = parent)
            parts.Insert(0, parent.Title);
        return string.Join(" › ", parts);
    }

    /// <summary>
    /// En nyckelkompetens får inte ligga under en annan nyckelkompetens. Returnerar ett fel för det första området som bryter
    /// mot regeln, eller null. Används efter varje ändring av trädet.
    /// </summary>
    public static string? CheckKeyCompetencies(ICollection<CompetencyNode> nodes)
    {
        var byId = nodes.Where(n => n.Id != 0).ToDictionary(n => n.Id);
        foreach (var n in nodes.Where(n => n.IsKeyCompetency))
        {
            var guard = 0;
            for (var p = Parent(n); p is not null && guard++ < 1000; p = Parent(p))
                if (p.IsKeyCompetency)
                    return $"{n.Title} kan inte vara nyckelkompetens eftersom den ligger under nyckelkompetensen {p.Title}.";
        }
        return null;

        // ParentId först: efter en flytt kan navigeringen fortfarande peka på den gamla föräldern.
        CompetencyNode? Parent(CompetencyNode n) =>
            (n.ParentId is { } id ? byId.GetValueOrDefault(id) : null) ?? n.Parent;
    }

    /// <summary>Sätter SortOrder 1, 2, 3 … för syskonen i den ordning de står.</summary>
    public static void Renumber(IEnumerable<CompetencyNode> siblings)
    {
        var i = 1;
        foreach (var n in siblings) n.SortOrder = i++;
    }

    public static IEnumerable<CompetencyNode> Siblings(IEnumerable<CompetencyNode> nodes, int? parentId) =>
        nodes.Where(n => n.ParentId == parentId).OrderBy(n => n.SortOrder).ThenBy(n => n.Id);

    // ---------- Indenterad lista (klistra in) ----------

    public record OutlineItem(string Title, CompetencyPriority? Priority, List<OutlineItem> Children, int Line);

    /// <summary>
    /// Tolkar en indenterad textlista, t.ex. inklistrad från MindManager, Word eller Markdown. Indrag (mellanslag eller tab)
    /// anger nivå. [Hög], [Medel], [Låg], [Ingen], eller den gamla appens [1], [2] och [3], först på raden blir prioritet.
    /// Punktlistetecken tas bort. Samma regler som parseOutline i frontend/src/utils/competency.js.
    /// </summary>
    public static List<OutlineItem> ParseOutline(string text, out string? error)
    {
        error = null;
        var roots = new List<OutlineItem>();
        var stack = new Stack<(int Indent, OutlineItem Item)>();
        var lines = text.Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var indent = 0;
            foreach (var ch in raw)
            {
                if (ch == ' ') indent += 1;
                else if (ch == '\t') indent += 4;
                else break;
            }
            var line = Bullet().Replace(raw.Trim(), "");
            CompetencyPriority? priority = null;
            var m = PriorityPrefix().Match(line);
            if (m.Success && TryParsePriority(m.Groups[1].Value, out var p))
            {
                priority = p;
                line = line[m.Length..];
            }
            line = line.Trim();
            if (line.Length == 0) continue;
            if (line.Length > TitleMaxLength)
            {
                error = $"Rad {i + 1}: namnet är längre än {TitleMaxLength} tecken.";
                return [];
            }
            var item = new OutlineItem(line, priority, [], i + 1);
            while (stack.Count > 0 && stack.Peek().Indent >= indent) stack.Pop();
            (stack.Count > 0 ? stack.Peek().Item.Children : roots).Add(item);
            stack.Push((indent, item));
        }
        return roots;
    }

    [GeneratedRegex(@"^([-*•+]|\d+\.)\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^[\[(](hög|hog|medel|låg|lag|ingen|[123])[\])]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex PriorityPrefix();

    // ---------- Läsning ----------

    public static CompetencyNodeDto ToDto(CompetencyNode n) => new(n.Id, n.ParentId, n.Title, n.Priority, n.DescriptionHtml,
        n.SortOrder, n.IsKeyCompetency, n.CompetencyType, n.FocusAreaId,
        n.Links.OrderBy(l => l.SortOrder).Select(l => new CompetencyLinkDto(l.Title, l.Url)).ToList(),
        n.Skills.Select(s => s.SkillId).Order().ToList());

    public static CourseDto ToDto(Course c) => new(c.Id, c.NodeId, c.Title, c.Start, c.End, c.Url, c.TeacherName,
        c.TeacherResource is { } r ? new CourseTeacherDto(r.Id, r.Name, r.Slug) : null, c.Description);

    public static async Task<CompetencyModelDto> ModelAsync(AppDbContext db, AppSettings settings, CancellationToken ct = default)
        => await ModelAsync(db, settings, null, ct);

    public static async Task<CompetencyModelDto> ModelAsync(AppDbContext db, AppSettings settings,
        System.Security.Claims.ClaimsPrincipal? user, CancellationToken ct = default)
    {
        var nodes = await db.CompetencyNodes.AsNoTracking().Include(n => n.Links).Include(n => n.Skills).AsSplitQuery()
            .OrderBy(n => n.ParentId).ThenBy(n => n.SortOrder).ThenBy(n => n.Id).ToListAsync(ct);
        var courses = await db.Courses.AsNoTracking().Include(c => c.TeacherResource).OrderBy(c => c.Start).ToListAsync(ct);

        // Kopplade kompetenser med antal: bara aktiva personer som visar sina kompetenser, som i katalogen.
        var skillIds = nodes.SelectMany(n => n.Skills).Select(s => s.SkillId).ToHashSet();
        var skills = skillIds.Count == 0 ? [] : (await SkillCatalog.ListAsync(db, false, ct)).ToDictionary(s => s.Id);
        var names = skillIds.Count == 0 ? [] : await db.Skills.AsNoTracking().Where(s => skillIds.Contains(s.Id))
            .Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        var skillDtos = names.Select(s => new CompetencySkillDto(s.Id, s.Name, skills.GetValueOrDefault(s.Id)?.People ?? 0))
            .OrderBy(s => s.Name, ApplicationViews.Swedish).ToList();

        var focusIds = nodes.Where(n => n.FocusAreaId is not null).Select(n => n.FocusAreaId!.Value).ToHashSet();
        var focus = focusIds.Count == 0 ? [] : (await FocusAreas.ListAsync(db, false, ct))
            .Where(a => focusIds.Contains(a.Id))
            .Select(a => new CompetencyFocusDto(a.Id, a.Name, a.Slug, a.Responsible)).ToList();

        // Behov och täckning: personer som har någon av områdets kompetenser och visar dem, utan dubbletter.
        var coverage = new Dictionary<int, int>();
        if (skillIds.Count > 0)
        {
            var links = await db.ResourceSkills.AsNoTracking().Where(l => skillIds.Contains(l.SkillId))
                .Select(l => new { l.SkillId, l.ResourceId, l.Resource!.IsActive, l.Resource.HiddenSections }).ToListAsync(ct);
            var bySkill = links
                .Where(l => l.IsActive && !Sections.Parse(l.HiddenSections, PersonPages.Sections).Contains(PersonPages.Skills))
                .ToLookup(l => l.SkillId, l => l.ResourceId);
            foreach (var n in nodes.Where(n => n.Skills.Count > 0))
                coverage[n.Id] = n.Skills.SelectMany(s => bySkill[s.SkillId]).Distinct().Count();
        }

        // Kursintresse (v1.21): antal för alla, vem som är intresserad bara för samordnare och admin.
        var own = user is null ? null : await CompetencyPlans.OwnResourceIdAsync(db, user);
        var coordinator = user is not null && CompetencyPlans.IsCoordinator(user);
        var interests = await db.CourseInterests.AsNoTracking()
            .Select(i => new { i.CourseId, i.ResourceId, i.Resource!.Name, i.Resource.Slug }).ToListAsync(ct);
        var byCourse = interests.ToLookup(i => i.CourseId);
        CourseDto WithInterest(Course c)
        {
            var list = byCourse[c.Id].ToList();
            return ToDto(c) with
            {
                Interested = list.Count,
                Interest = own is { } rid && list.Any(i => i.ResourceId == rid),
                InterestedPeople = coordinator
                    ? list.OrderBy(i => i.Name, ApplicationViews.Swedish).Select(i => new PersonRefDto(i.ResourceId, i.Name, i.Slug)).ToList()
                    : null,
            };
        }

        return new CompetencyModelDto(nodes.Select(ToDto).ToList(), courses.Select(WithInterest).ToList(), Levels(settings),
            Types(settings), skillDtos, focus, coverage, settings.CourseCandidateThreshold, settings.FollowUpWindowDays,
            own is not null);
    }

    // ---------- Kalender ----------

    /// <summary>Kursen som en kalenderfil (.ics) som går att öppna i Outlook.</summary>
    public static string Ics(Course c, string host)
    {
        static string Stamp(DateTime d) => d.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'");
        static string Esc(string? s) => (s ?? "").Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n")
            .Replace(",", "\\,").Replace(";", "\\;");
        var end = c.End ?? c.Start.AddHours(1);
        var teacher = c.TeacherResource?.Name ?? c.TeacherName;
        var description = string.Join("\n\n", new[] { c.Description, teacher is null ? null : $"Kursledare: {teacher}", c.Url }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        var lines = new List<string>
        {
            "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Resurs och Kapacitet//Kompetensmatris//SV", "METHOD:PUBLISH",
            "BEGIN:VEVENT", $"UID:kurs-{c.Id}@{host}", $"DTSTAMP:{Stamp(DateTime.UtcNow)}",
            $"DTSTART:{Stamp(c.Start)}", $"DTEND:{Stamp(end)}", $"SUMMARY:{Esc(c.Title)}",
        };
        if (description.Length > 0) lines.Add($"DESCRIPTION:{Esc(description)}");
        if (c.Url is not null)
        {
            lines.Add($"LOCATION:{Esc(c.Url)}");
            lines.Add($"URL:{c.Url}");
        }
        lines.AddRange(["END:VEVENT", "END:VCALENDAR"]);
        return string.Join("\r\n", lines.Select(Fold)) + "\r\n";
    }

    /// <summary>Rader i en .ics-fil får vara högst 75 byte. Längre rader viks med en inledande blank.</summary>
    private static string Fold(string line)
    {
        if (Encoding.UTF8.GetByteCount(line) <= 75) return line;
        var sb = new StringBuilder();
        var count = 0;
        foreach (var ch in line)
        {
            var n = Encoding.UTF8.GetByteCount(ch.ToString());
            if (count + n > 74)
            {
                sb.Append("\r\n ");
                count = 1;
            }
            sb.Append(ch);
            count += n;
        }
        return sb.ToString();
    }
}
