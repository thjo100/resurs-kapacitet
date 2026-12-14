using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

// ---------- Den gamla kompetensmatrisens JSON-fil ----------

public record OldLink(string? Title, string? Url);

public record OldNode(string? Id, string? ParentId, string? Title, int? Priority, string? Description, List<OldLink>? Links);

public record OldCourse(string? Id, string? NodeId, string? Title, DateTimeOffset? Start, DateTimeOffset? End, string? Url,
    string? Teacher, string? Description);

public record OldData(List<OldNode>? Nodes, List<OldCourse>? Courses);

/// <summary>
/// Importen från den gamla appen. Data: filens innehåll. FocusAreas: valt fokusområde per Områdesansvarig-nod (den gamla
/// nodens id → fokusområdets id, eller null för att importera noden som ett vanligt område). Saknas en nod används förslaget.
/// </summary>
public record CompetencyImportRequest(JsonElement Data, Dictionary<string, int?>? FocusAreas = null);

/// <summary>En nod som heter Områdesansvarig, med föreslaget fokusområde (samma namn som området ovanför).</summary>
public record CompetencyImportResponsible(string ExternalId, string Path, string? Description, int? SuggestedFocusAreaId,
    int? FocusAreaId);

public record CompetencyImportResult(bool Applied, string? Error, int Nodes, int NewNodes, int Courses, int NewCourses,
    List<string> Trees, int High, int Medium, int Low, int NoPriority, List<CompetencyImportResponsible> Responsible,
    List<string> Warnings);

// ---------- Kompetensmatrisen i verksamhetsdatan (JSON-exporten) ----------

public record DatasetCompetencyNode(string Id, string? ParentId, string Title, string? Priority = null, string? Description = null,
    List<DatasetLink>? Links = null, bool? KeyCompetency = null, string? CompetencyType = null, List<string>? Skills = null,
    string? FocusArea = null);

public record DatasetCourse(string Id, string NodeId, string Title, DateTime Start, DateTime? End = null, string? Url = null,
    string? Teacher = null, string? TeacherResource = null, string? Description = null);

/// <summary>Kompetensmatrisen (v1.19): områdena i dokumentordning och kurserna. Importen lägger till och uppdaterar, men tar inte bort.</summary>
public record DatasetCompetencyModel(List<DatasetCompetencyNode>? Nodes, List<DatasetCourse>? Courses = null);

/// <summary>Import av kompetensmatrisen: från den gamla appen och som del av verksamhetsdatan (JSON).</summary>
public static class CompetencyImport
{
    public const string ResponsibleTitle = "Områdesansvarig";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Läser in den gamla appens data. Noderna känns igen på sitt gamla id (ExternalId), så importen kan köras igen utan
    /// dubbletter. Prioritet 1, 2 och 3 blir Hög, Medel och Låg. Nyckelkompetens, kopplingar och kompetenstyp lämnas orörda.
    /// </summary>
    public static async Task<CompetencyImportResult> RunAsync(AppDbContext db, CompetencyImportRequest req, ClaimsPrincipal user,
        bool dryRun)
    {
        OldData? data;
        try { data = req.Data.ValueKind == JsonValueKind.Object ? req.Data.Deserialize<OldData>(Json) : null; }
        catch (JsonException e) { return Fail($"Filen går inte att läsa: {e.Message}"); }
        if (data?.Nodes is not { Count: > 0 } oldNodes) return Fail("Filen innehåller inga områden. Välj JSON-filen från den gamla kompetensmatrisen.");
        var oldCourses = data.Courses ?? [];

        // Kontrollera att filen hänger ihop.
        var ids = new HashSet<string>();
        foreach (var n in oldNodes)
        {
            if (string.IsNullOrWhiteSpace(n.Id) || !ids.Add(n.Id)) return Fail("Alla områden i filen måste ha ett unikt id.");
            if (Competency.Clean(n.Title) is not { } t) return Fail($"Området {n.Id} saknar namn.");
            if (t.Length > Competency.TitleMaxLength) return Fail($"Namnet {t[..40]}… är längre än {Competency.TitleMaxLength} tecken.");
            if (n.Id.Length > 60) return Fail("Ett id i filen är för långt.");
        }
        var oldById = oldNodes.ToDictionary(n => n.Id!);
        foreach (var n in oldNodes)
        {
            if (n.ParentId is not null && !ids.Contains(n.ParentId)) return Fail($"Området {n.Title} pekar på ett område som inte finns.");
            var seen = new HashSet<string> { n.Id! };
            for (var p = n.ParentId; p is not null; p = oldById[p].ParentId)
                if (!seen.Add(p)) return Fail($"Området {n.Title} ligger i en cykel.");
        }
        foreach (var c in oldCourses)
        {
            if (string.IsNullOrWhiteSpace(c.Id) || c.NodeId is null || !ids.Contains(c.NodeId))
                return Fail($"Kursen {c.Title} pekar på ett område som inte finns.");
            if (Competency.Clean(c.Title) is null || c.Start is null) return Fail("Alla kurser måste ha namn och starttid.");
        }

        var nodes = await db.CompetencyNodes.Include(n => n.Links).AsSplitQuery().ToListAsync();
        var areas = await db.FocusAreas.AsNoTracking().ToListAsync();
        var warnings = new List<string>();
        string OldPath(OldNode n)
        {
            var parts = new List<string> { Competency.Clean(n.Title)! };
            for (var p = n.ParentId; p is not null; p = oldById[p].ParentId) parts.Insert(0, Competency.Clean(oldById[p].Title)!);
            return string.Join(" › ", parts);
        }

        // Områdesansvarig-noderna blir kopplingar till fokusområden på området ovanför.
        var responsible = new List<CompetencyImportResponsible>();
        var skipped = new HashSet<string>();
        var focusFor = new Dictionary<string, int>();
        foreach (var n in oldNodes.Where(n => string.Equals(Competency.Clean(n.Title), ResponsibleTitle, StringComparison.CurrentCultureIgnoreCase)
                     && n.ParentId is not null))
        {
            var parent = oldById[n.ParentId!];
            var suggested = FocusAreas.Find(areas, parent.Title)?.Id;
            var chosen = req.FocusAreas is not null && req.FocusAreas.TryGetValue(n.Id!, out var c) ? c : suggested;
            if (chosen is { } cid && areas.All(a => a.Id != cid)) return Fail("Ett valt fokusområde finns inte.");
            var hasChildren = oldNodes.Any(x => x.ParentId == n.Id);
            if (chosen is { } fid && !hasChildren)
            {
                skipped.Add(n.Id!);
                focusFor[parent.Id!] = fid;
            }
            responsible.Add(new CompetencyImportResponsible(n.Id!, OldPath(parent), Competency.Clean(n.Description), suggested,
                hasChildren ? null : chosen));
        }

        // Områdena, i filens ordning (syskonens ordning är ordningen i listan).
        var byExternal = nodes.Where(n => n.ExternalId is not null).GroupBy(n => n.ExternalId!).ToDictionary(g => g.Key, g => g.First());
        var map = new Dictionary<string, CompetencyNode>();
        int created = 0, high = 0, medium = 0, low = 0, none = 0;
        foreach (var o in oldNodes.Where(o => !skipped.Contains(o.Id!)))
        {
            if (!byExternal.TryGetValue(o.Id!, out var node))
            {
                node = new CompetencyNode { ExternalId = o.Id };
                db.CompetencyNodes.Add(node);
                nodes.Add(node);
                created++;
            }
            map[o.Id!] = node;
            node.Title = Competency.Clean(o.Title)!;
            node.Priority = o.Priority switch
            {
                1 => CompetencyPriority.Hog, 2 => CompetencyPriority.Medel, 3 => CompetencyPriority.Lag, _ => null,
            };
            switch (o.Priority) { case 1: high++; break; case 2: medium++; break; case 3: low++; break; default: none++; break; }
            if (o.Priority is not (null or 1 or 2 or 3)) warnings.Add($"{OldPath(o)}: okänd prioritet {o.Priority}, sattes inte.");
            node.DescriptionHtml = Competency.TextToHtml(o.Description);
            var links = new List<CompetencyLinkDto>();
            foreach (var l in o.Links ?? [])
            {
                if (Competency.CleanLinks([new CompetencyLinkDto(l.Title ?? "", l.Url ?? "")], out var one) is { } error)
                    warnings.Add($"{OldPath(o)}: {error} ({l.Url})");
                else links.AddRange(one);
            }
            db.CompetencyNodeLinks.RemoveRange(node.Links);
            node.Links.Clear();
            var order = 0;
            foreach (var l in links.Take(Competency.MaxLinks))
                node.Links.Add(new CompetencyNodeLink { Title = l.Title, Url = l.Url, SortOrder = ++order });
            if (focusFor.TryGetValue(o.Id!, out var focusId)) node.FocusAreaId = focusId;
        }
        // Föräldrar och ordning när alla noder finns.
        var mapped = map.Values.ToHashSet();
        var rootBase = nodes.Where(n => n.ParentId is null && n.Id != 0 && !mapped.Contains(n)).Select(n => n.SortOrder).DefaultIfEmpty(0).Max();
        var siblingOrder = new Dictionary<string, int>();
        foreach (var o in oldNodes.Where(o => !skipped.Contains(o.Id!)))
        {
            var node = map[o.Id!];
            node.Parent = o.ParentId is null ? null : map[o.ParentId];
            if (node.Parent is null) node.ParentId = null;
            else if (node.Parent.Id != 0) node.ParentId = node.Parent.Id;
            var key = o.ParentId ?? "";
            siblingOrder[key] = siblingOrder.GetValueOrDefault(key) + 1;
            // Nya träd hamnar efter de träd som redan finns.
            node.SortOrder = siblingOrder[key] + (o.ParentId is null ? rootBase : 0);
        }
        if (Competency.CheckKeyCompetencies(nodes) is { } keyError) return Fail(keyError);

        // Kurserna. En kurs på en Områdesansvarig-nod flyttas till området ovanför.
        var courses = await db.Courses.Where(c => c.ExternalId != null).ToListAsync();
        var resources = await db.Resources.AsNoTracking().Select(r => new { r.Id, r.Name }).ToListAsync();
        var newCourses = 0;
        foreach (var o in oldCourses)
        {
            var course = courses.FirstOrDefault(c => c.ExternalId == o.Id);
            if (course is null)
            {
                course = new Course { ExternalId = o.Id };
                db.Courses.Add(course);
                newCourses++;
            }
            var nodeKey = skipped.Contains(o.NodeId!) ? oldById[o.NodeId!].ParentId! : o.NodeId!;
            course.Node = map[nodeKey];
            if (course.Node.Id != 0) course.NodeId = course.Node.Id;
            course.Title = Competency.Clean(o.Title)!;
            course.Start = o.Start!.Value.UtcDateTime;
            course.End = o.End?.UtcDateTime;
            var url = string.IsNullOrWhiteSpace(o.Url) ? null : o.Url.Trim();
            if (Competency.CheckUrl(url, "Möteslänken") is { } urlError)
            {
                warnings.Add($"Kursen {course.Title}: {urlError}");
                url = null;
            }
            course.Url = url;
            var teacher = Competency.Clean(o.Teacher);
            var resource = teacher is null ? null : resources.FirstOrDefault(r => string.Equals(r.Name, teacher, StringComparison.CurrentCultureIgnoreCase));
            course.TeacherResourceId = resource?.Id;
            course.TeacherName = resource is null ? teacher : null;
            course.Description = string.IsNullOrWhiteSpace(o.Description) ? null : o.Description.Trim();
        }

        var trees = oldNodes.Where(n => n.ParentId is null).Select(n => Competency.Clean(n.Title)!).ToList();
        var total = oldNodes.Count - skipped.Count;
        if (!dryRun)
        {
            db.Log(user, Competency.EntityType, null, "Importerad",
                $"Kompetensmatrisen importerades från den gamla appen: {total} områden ({created} nya), {oldCourses.Count} kurser ({newCourses} nya)" +
                (skipped.Count > 0 ? $", {skipped.Count} områdesansvariga blev kopplingar till fokusområden" : ""));
            await db.SaveChangesAsync();
        }
        return new CompetencyImportResult(!dryRun, null, total, created, oldCourses.Count, newCourses, trees, high, medium, low, none,
            responsible, warnings);
    }

    private static CompetencyImportResult Fail(string error) => new(false, error, 0, 0, 0, 0, [], 0, 0, 0, 0, [], []);

    // ---------- Verksamhetsdatan ----------

    public static async Task<DatasetCompetencyModel?> ExportAsync(AppDbContext db)
    {
        var nodes = await db.CompetencyNodes.AsNoTracking().Include(n => n.Links).Include(n => n.Skills).ThenInclude(s => s.Skill)
            .Include(n => n.FocusArea).AsSplitQuery().ToListAsync();
        if (nodes.Count == 0) return null;
        var courses = await db.Courses.AsNoTracking().Include(c => c.TeacherResource).OrderBy(c => c.Start).ToListAsync();
        var byParent = nodes.ToLookup(n => n.ParentId);
        var list = new List<DatasetCompetencyNode>();
        void Walk(int? parentId)
        {
            foreach (var n in byParent[parentId].OrderBy(n => n.SortOrder).ThenBy(n => n.Id))
            {
                list.Add(new DatasetCompetencyNode(n.Id.ToString(), n.ParentId?.ToString(), n.Title,
                    n.Priority?.ToString(), n.DescriptionHtml,
                    n.Links.Count == 0 ? null : n.Links.OrderBy(l => l.SortOrder).Select(l => new DatasetLink(l.Title, l.Url)).ToList(),
                    n.IsKeyCompetency ? true : null, n.CompetencyType,
                    n.Skills.Count == 0 ? null : n.Skills.Select(s => s.Skill!.Name).Order(ApplicationViews.Swedish).ToList(),
                    n.FocusArea?.Name));
                Walk(n.Id);
            }
        }
        Walk(null);
        return new DatasetCompetencyModel(list, courses.Count == 0 ? null : courses.Select(c => new DatasetCourse(c.Id.ToString(),
            c.NodeId.ToString(), c.Title, c.Start, c.End, c.Url, c.TeacherName, c.TeacherResource?.Name, c.Description)).ToList());
    }

    /// <summary>
    /// Kompetensmatrisen från verksamhetsdatan. Ett område känns igen på ExternalId (en tidigare import) eller på id:t i samma app.
    /// Nya områden sparar filens id som ExternalId, så att en andra import inte ger dubbletter. Inget tas bort.
    /// Returnerar antalet nya områden.
    /// </summary>
    public static async Task<int> ApplyDatasetAsync(AppDbContext db, DatasetCompetencyModel model, SkillCatalog.Index catalog,
        List<FocusArea> areas, List<Resource> resources, List<string> errors)
    {
        var nodes = await db.CompetencyNodes.Include(n => n.Links).Include(n => n.Skills).AsSplitQuery().ToListAsync();
        var settings = await db.Settings.FirstAsync();
        var types = Competency.Types(settings);
        var map = new Dictionary<string, CompetencyNode>();
        var created = 0;
        var label = "competencyModel.nodes";
        foreach (var d in model.Nodes ?? [])
        {
            if (string.IsNullOrWhiteSpace(d.Id) || d.Id.Length > 60) { errors.Add($"{label}: ett område saknar id."); continue; }
            if (map.ContainsKey(d.Id)) { errors.Add($"{label}: id {d.Id} förekommer flera gånger."); continue; }
            var title = Competency.Clean(d.Title);
            if (title is null || title.Length > Competency.TitleMaxLength) { errors.Add($"{label} {d.Id}: namnet saknas eller är för långt."); continue; }
            CompetencyNode? parent = null;
            if (d.ParentId is not null && !map.TryGetValue(d.ParentId, out parent))
            {
                errors.Add($"{label} {title}: området ovanför måste stå före i listan.");
                continue;
            }
            var node = nodes.FirstOrDefault(n => n.ExternalId == d.Id)
                       ?? (int.TryParse(d.Id, out var nid) ? nodes.FirstOrDefault(n => n.Id == nid) : null);
            if (node is null)
            {
                node = new CompetencyNode { ExternalId = d.Id };
                db.CompetencyNodes.Add(node);
                nodes.Add(node);
                created++;
            }
            map[d.Id] = node;
            node.Title = title;
            if (!Competency.TryParsePriority(d.Priority, out var priority)) errors.Add($"{label} {title}: okänd prioritet {d.Priority}.");
            node.Priority = priority;
            try { node.DescriptionHtml = RichText.Sanitize(d.Description); }
            catch (RichText.TooLongException) { errors.Add($"{label} {title}: beskrivningen är för lång."); }
            if (Competency.CleanLinks(d.Links?.Select(l => new CompetencyLinkDto(l.Label, l.Url)).ToList(), out var links) is { } linkError)
                errors.Add($"{label} {title}: {linkError}");
            db.CompetencyNodeLinks.RemoveRange(node.Links);
            node.Links.Clear();
            var order = 0;
            foreach (var l in links) node.Links.Add(new CompetencyNodeLink { Title = l.Title, Url = l.Url, SortOrder = ++order });
            node.IsKeyCompetency = d.KeyCompetency ?? false;
            node.CompetencyType = null;
            if (node.IsKeyCompetency)
            {
                var type = Competency.Clean(d.CompetencyType);
                if (type is not null && !types.Contains(type))
                {
                    // Okända typer läggs till i inställningarna, så att rundresan fungerar.
                    types.Add(type);
                    settings.CompetencyTypes = Competency.WriteList(types);
                }
                node.CompetencyType = type ?? types[0];
            }
            var skillIds = new List<int>();
            foreach (var name in d.Skills ?? [])
            {
                if (catalog.Find(name) is { } skill) skillIds.Add(skill.Id);
                else errors.Add($"{label} {title}: kompetensen {name} finns inte i katalogen.");
            }
            foreach (var s in node.Skills.Where(s => !skillIds.Contains(s.SkillId)).ToList())
            {
                node.Skills.Remove(s);
                db.CompetencyNodeSkills.Remove(s);
            }
            foreach (var sid in skillIds.Distinct().Where(sid => node.Skills.All(s => s.SkillId != sid)))
                node.Skills.Add(new CompetencyNodeSkill { SkillId = sid });
            node.FocusAreaId = null;
            if (d.FocusArea is not null)
            {
                if (FocusAreas.Find(areas, d.FocusArea) is { } area) node.FocusArea = area;
                else errors.Add($"{label} {title}: fokusområdet {d.FocusArea} finns inte.");
            }
            node.Parent = parent;
            if (parent is null) node.ParentId = null;
            else if (parent.Id != 0) node.ParentId = parent.Id;
        }
        // Ordningen bland syskonen följer filen.
        foreach (var group in map.Values.GroupBy(n => n.Parent))
        {
            var i = 0;
            foreach (var n in group) n.SortOrder = ++i;
        }
        if (Competency.CheckKeyCompetencies(nodes) is { } keyError) errors.Add($"competencyModel: {keyError}");

        var courses = await db.Courses.ToListAsync();
        foreach (var d in model.Courses ?? [])
        {
            if (!map.TryGetValue(d.NodeId ?? "", out var node)) { errors.Add($"competencyModel.courses {d.Title}: området {d.NodeId} finns inte i filen."); continue; }
            var title = Competency.Clean(d.Title);
            if (title is null) { errors.Add("competencyModel.courses: en kurs saknar namn."); continue; }
            var course = courses.FirstOrDefault(c => c.ExternalId == d.Id)
                         ?? (int.TryParse(d.Id, out var cid) ? courses.FirstOrDefault(c => c.Id == cid) : null);
            if (course is null)
            {
                course = new Course { ExternalId = d.Id };
                db.Courses.Add(course);
                courses.Add(course);
            }
            course.Node = node;
            if (node.Id != 0) course.NodeId = node.Id;
            course.Title = title;
            course.Start = d.Start.ToUniversalTime();
            course.End = d.End?.ToUniversalTime();
            course.Url = Competency.CheckUrl(d.Url, "Möteslänken") is null ? d.Url : null;
            var resource = d.TeacherResource is null ? null
                : resources.FirstOrDefault(r => string.Equals(r.Name, d.TeacherResource.Trim(), StringComparison.CurrentCultureIgnoreCase));
            if (d.TeacherResource is not null && resource is null)
                errors.Add($"competencyModel.courses {title}: personen {d.TeacherResource} finns inte.");
            course.TeacherResource = resource;
            if (resource is null) course.TeacherResourceId = null;
            course.TeacherName = resource is null ? Competency.Clean(d.Teacher) : null;
            course.Description = string.IsNullOrWhiteSpace(d.Description) ? null : d.Description.Trim();
        }
        return created;
    }
}
