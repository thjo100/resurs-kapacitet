using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

/// <summary>
/// Kompetensmatrisen: /api/competency (v1.19). Läsning som övriga läs-API:er. Utbildningssamordnaren och admin
/// (policy Kompetensmodell) ändrar träden, kurserna och inställningarna. Importen från den gamla appen kräver Admin.
/// </summary>
public static partial class CompetencyEndpoints
{
    public static void MapCompetencyEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/competency");

        g.MapGet("/model", async (AppDbContext db, SettingsStore store, ClaimsPrincipal user, CancellationToken ct) =>
            await Competency.ModelAsync(db, await store.GetAsync(ct), user, ct));

        // ---------- Områden ----------

        g.MapPost("/nodes", async (CompetencyNodeRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var nodes = await db.CompetencyNodes.ToListAsync();
            if (req.ParentId is { } pid && nodes.All(n => n.Id != pid)) return Bad("Området ovanför finns inte.");
            var node = new CompetencyNode
            {
                ParentId = req.ParentId,
                SortOrder = Competency.Siblings(nodes, req.ParentId).Select(n => n.SortOrder).DefaultIfEmpty(0).Max() + 1,
            };
            if (await ApplyAsync(db, node, req, nodes, await store.GetAsync()) is { } error) return error;
            db.CompetencyNodes.Add(node);
            await db.SaveChangesAsync();
            var byId = (await db.CompetencyNodes.AsNoTracking().ToListAsync()).ToDictionary(n => n.Id);
            db.Log(user, Competency.EntityType, node.Id, "Skapad", node.ParentId is null
                ? $"Trädet {node.Title} skapades i kompetensmatrisen"
                : $"Området {Competency.Path(byId, byId[node.Id])} lades till i kompetensmatrisen");
            await db.SaveChangesAsync();
            return Results.Ok(Competency.ToDto(node));
        }).RequireAuthorization("Kompetensmodell");

        g.MapPut("/nodes/{id:int}", async (int id, CompetencyNodeRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var nodes = await db.CompetencyNodes.Include(n => n.Links).Include(n => n.Skills).AsSplitQuery().ToListAsync();
            if (nodes.FirstOrDefault(n => n.Id == id) is not { } node) return Results.NotFound();
            var before = Describe(node, await SkillNamesAsync(db, node.Skills.Select(s => s.SkillId)), await FocusNameAsync(db, node.FocusAreaId));
            if (await ApplyAsync(db, node, req, nodes, await store.GetAsync()) is { } error) return error;
            var after = Describe(node, await SkillNamesAsync(db, node.Skills.Select(s => s.SkillId)), await FocusNameAsync(db, node.FocusAreaId));
            var diff = ChangeLog.Diff(before.Zip(after, (b, a) => (b.Label, (object?)b.Value, (object?)a.Value)).ToArray());
            if (diff.Length > 0)
            {
                var byId = nodes.ToDictionary(n => n.Id);
                db.Log(user, Competency.EntityType, id, "Ändrad", $"Området {Competency.Path(byId, node)} ändrades: {diff}");
            }
            await db.SaveChangesAsync();
            return Results.Ok(Competency.ToDto(node));
        }).RequireAuthorization("Kompetensmodell");

        // Flytta till en (ny) förälder och plats bland syskonen. ParentId null gör området till ett eget träd.
        g.MapPost("/nodes/{id:int}/move", async (int id, CompetencyMoveRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var nodes = await db.CompetencyNodes.ToListAsync();
            if (nodes.FirstOrDefault(n => n.Id == id) is not { } node) return Results.NotFound();
            if (req.ParentId is { } pid)
            {
                if (nodes.All(n => n.Id != pid)) return Bad("Området ovanför finns inte.");
                if (Competency.Subtree(nodes, id).Contains(pid)) return Bad("Ett område kan inte flyttas in under sig självt.");
            }
            var oldParent = node.ParentId;
            var byId = nodes.ToDictionary(n => n.Id);
            var fromPath = Competency.Path(byId, node);
            var siblings = Competency.Siblings(nodes, req.ParentId).Where(n => n != node).ToList();
            siblings.Insert(Math.Clamp(req.Index, 0, siblings.Count), node);
            node.ParentId = req.ParentId;
            Competency.Renumber(siblings);
            if (oldParent != req.ParentId) Competency.Renumber(Competency.Siblings(nodes, oldParent).ToList());
            if (Competency.CheckKeyCompetencies(nodes) is { } keyError) return Bad(keyError);
            db.Log(user, Competency.EntityType, id, "Ändrad", oldParent == req.ParentId
                ? $"Området {fromPath} fick plats {siblings.IndexOf(node) + 1} av {siblings.Count}"
                : $"Området {fromPath} flyttades till {(req.ParentId is { } p ? Competency.Path(byId, byId[p]) : "ett eget träd")}");
            await db.SaveChangesAsync();
            return Results.Ok(Competency.ToDto(node));
        }).RequireAuthorization("Kompetensmodell");

        g.MapDelete("/nodes/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var nodes = await db.CompetencyNodes.ToListAsync();
            if (nodes.FirstOrDefault(n => n.Id == id) is not { } node) return Results.NotFound();
            var byId = nodes.ToDictionary(n => n.Id);
            var path = Competency.Path(byId, node);
            var ids = Competency.Subtree(nodes, id);
            var courses = await db.Courses.CountAsync(c => ids.Contains(c.NodeId));
            await db.Courses.Where(c => ids.Contains(c.NodeId)).ExecuteDeleteAsync();
            db.CompetencyNodes.RemoveRange(nodes.Where(n => ids.Contains(n.Id)));
            Competency.Renumber(Competency.Siblings(nodes, node.ParentId).Where(n => n != node).ToList());
            var extra = new[]
            {
                ids.Count > 1 ? $"{ids.Count - 1} underområden" : null,
                courses > 0 ? (courses == 1 ? "1 kurs" : $"{courses} kurser") : null,
            }.Where(s => s is not null).ToList();
            db.Log(user, Competency.EntityType, id, "Borttagen",
                (node.ParentId is null ? $"Trädet {path} togs bort" : $"Området {path} togs bort") +
                (extra.Count > 0 ? $" med {string.Join(" och ", extra)}" : ""));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Kompetensmodell");

        // Klistra in en indenterad lista: nya områden under ParentId, eller nya träd.
        g.MapPost("/nodes/outline", async (CompetencyOutlineRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var nodes = await db.CompetencyNodes.ToListAsync();
            CompetencyNode? parent = null;
            if (req.ParentId is { } pid && (parent = nodes.FirstOrDefault(n => n.Id == pid)) is null)
                return Bad("Området ovanför finns inte.");
            var items = Competency.ParseOutline(req.Text ?? "", out var error);
            if (error is not null) return Bad(error);
            if (items.Count == 0) return Bad("Texten innehåller inga rader.");
            var created = new List<CompetencyNode>();
            void Add(CompetencyNode? p, IEnumerable<Competency.OutlineItem> list, int start)
            {
                var order = start;
                foreach (var item in list)
                {
                    var n = new CompetencyNode { Parent = p, ParentId = p?.Id, Title = item.Title, Priority = item.Priority, SortOrder = ++order };
                    created.Add(n);
                    Add(n, item.Children, 0);
                }
            }
            Add(parent, items, Competency.Siblings(nodes, req.ParentId).Select(n => n.SortOrder).DefaultIfEmpty(0).Max());
            db.CompetencyNodes.AddRange(created);
            var byId = nodes.ToDictionary(n => n.Id);
            db.Log(user, Competency.EntityType, req.ParentId, "Skapad", parent is null
                ? $"{Areas(created.Count)} klistrades in som nya träd: {string.Join(", ", items.Select(i => i.Title))}"
                : $"{Areas(created.Count)} klistrades in under {Competency.Path(byId, parent)}");
            await db.SaveChangesAsync();
            return Results.Ok(created.Select(Competency.ToDto).ToList());
        }).RequireAuthorization("Kompetensmodell");

        // Kod-vyn: ersätter ett helt träds struktur (namn, prioritet, ordning och nivåer). Befintliga områden behåller id,
        // beskrivning, länkar, kopplingar och kurser. Områden i trädet som inte finns med tas bort.
        g.MapPut("/trees/{id:int}", async (int id, CompetencyTreeRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var nodes = await db.CompetencyNodes.ToListAsync(ct);
            if (nodes.FirstOrDefault(n => n.Id == id) is not { } root) return Results.NotFound();
            if (root.ParentId is not null) return Bad("Det är inte roten i ett träd.");
            var items = req.Nodes ?? [];
            if (items.Count == 0 || items[0].Key != id.ToString() || items[0].ParentKey is not null)
                return Bad("Första raden måste vara trädets namn.");

            var treeIds = Competency.Subtree(nodes, id);
            var byId = nodes.ToDictionary(n => n.Id);
            var byKey = new Dictionary<string, CompetencyNode>();
            var order = new Dictionary<CompetencyNode, int>();
            int created = 0, renamed = 0, moved = 0, reprioritized = 0;
            foreach (var item in items)
            {
                var key = item.Key ?? "";
                if (!ValidKey().IsMatch(key)) return Bad("Ogiltig nyckel.");
                if (byKey.ContainsKey(key)) return Bad($"Nyckeln {key} förekommer flera gånger.");
                var title = Competency.Clean(item.Title);
                if (title is null) return Bad("Varje rad måste ha ett namn.");
                if (title.Length > Competency.TitleMaxLength) return Bad($"Namnet får vara högst {Competency.TitleMaxLength} tecken.");
                if (!Competency.TryParsePriority(item.Priority, out var priority)) return Bad($"Okänd prioritet på {title}.");
                CompetencyNode? parent = null;
                if (item != items[0] && (item.ParentKey is null || !byKey.TryGetValue(item.ParentKey, out parent)))
                    return Bad($"{title} måste ligga under en rad ovanför sig.");

                CompetencyNode node;
                if (int.TryParse(key, out var existingId))
                {
                    if (!treeIds.Contains(existingId))
                        return Bad(byId.ContainsKey(existingId) ? $"Området {existingId} tillhör ett annat träd." : $"Området {existingId} finns inte.");
                    node = byId[existingId];
                    if (node.Title != title) renamed++;
                    if (node.Priority != priority) reprioritized++;
                    if (parent is not null && node.ParentId != parent.Id) moved++;
                }
                else
                {
                    node = new CompetencyNode();
                    db.CompetencyNodes.Add(node);
                    created++;
                }
                node.Title = title;
                node.Priority = priority;
                if (parent is not null)
                {
                    node.Parent = parent;
                    if (parent.Id != 0) node.ParentId = parent.Id;
                    order[parent] = order.GetValueOrDefault(parent) + 1;
                    node.SortOrder = order[parent];
                }
                byKey[key] = node;
            }

            var kept = byKey.Values.ToHashSet();
            var removed = nodes.Where(n => treeIds.Contains(n.Id) && !kept.Contains(n)).ToList();
            if (Competency.CheckKeyCompetencies([.. nodes.Where(n => !removed.Contains(n)), .. kept.Where(n => n.Id == 0)]) is { } keyError)
                return Bad(keyError);

            // Kurser på borttagna områden tas bort med dem.
            var removedIds = removed.Select(n => n.Id).ToList();
            var courses = await db.Courses.Where(c => removedIds.Contains(c.NodeId)).ToListAsync(ct);
            db.Courses.RemoveRange(courses);
            // Kvarvarande barn har redan fått en ny förälder. Släpp kopplingen så att borttagningen inte tar dem med sig.
            foreach (var n in removed)
            {
                n.Children.Clear();
                n.ParentId = null;
                n.Parent = null;
            }
            db.CompetencyNodes.RemoveRange(removed);

            var parts = new[]
            {
                Count(created, "nytt område", "nya områden"), Count(renamed, "nytt namn", "nya namn"),
                Count(moved, "flyttat", "flyttade"), Count(reprioritized, "ny prioritet", "nya prioriteter"),
                Count(removed.Count, "borttaget", "borttagna"), Count(courses.Count, "borttagen kurs", "borttagna kurser"),
            }.Where(s => s is not null).ToList();
            db.Log(user, Competency.EntityType, id, "Ändrad",
                $"Trädet {root.Title} ändrades i Kod-vyn: {(parts.Count > 0 ? string.Join(", ", parts) : "ny ordning")}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(await Competency.ModelAsync(db, await store.GetAsync(ct), user, ct));
        }).RequireAuthorization("Kompetensmodell");

        // ---------- Inställningar ----------

        g.MapPut("/settings", async (CompetencySettingsRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var s = await db.Settings.FirstAsync();
            var oldLevels = Competency.Levels(s);
            var oldTypes = Competency.Types(s);
            var levels = oldLevels;
            if (req.Levels is not null)
            {
                levels = req.Levels.Select(l => Competency.Clean(l) ?? "").ToList();
                if (levels.Count != 6 || levels.Any(l => l.Length == 0)) return Bad("Fyll i en text för varje nivå, 0–5.");
                if (levels.Any(l => l.Length > Competency.LevelMaxLength))
                    return Bad($"En nivåtext får vara högst {Competency.LevelMaxLength} tecken.");
            }
            var types = oldTypes;
            var renames = new List<(string From, string To)>();
            if (req.Types is not null)
            {
                types = [];
                foreach (var t in req.Types)
                {
                    var name = Competency.Clean(t.Name);
                    if (name is null) continue;
                    if (name.Length > Competency.TypeMaxLength) return Bad($"En kompetenstyp får vara högst {Competency.TypeMaxLength} tecken.");
                    if (types.Contains(name, StringComparer.CurrentCultureIgnoreCase)) return Bad($"Kompetenstypen {name} finns två gånger.");
                    types.Add(name);
                    if (t.Previous is { } prev && oldTypes.Contains(prev) && prev != name) renames.Add((prev, name));
                }
                if (types.Count == 0) return Bad("Det måste finnas minst en kompetenstyp.");
                if (types.Count > Competency.MaxTypes) return Bad($"Högst {Competency.MaxTypes} kompetenstyper.");
            }
            var changes = new List<string>();
            var nodes = await db.CompetencyNodes.Where(n => n.CompetencyType != null).ToListAsync();
            foreach (var (from, to) in renames)
                foreach (var n in nodes.Where(n => n.CompetencyType == from)) n.CompetencyType = to;
            var removedTypes = oldTypes.Where(t => !types.Contains(t) && renames.All(r => r.From != t)).ToList();
            foreach (var t in removedTypes)
            {
                var used = nodes.Count(n => n.CompetencyType == t);
                if (used > 0) return Bad($"Kompetenstypen {t} används av {(used == 1 ? "1 nyckelkompetens" : $"{used} nyckelkompetenser")}. Byt typ på dem först.");
            }
            // Signalerna i översikten (v1.21): tröskeln för Flera vill samma och fönstret för Att följa upp.
            if (req.CourseCandidateThreshold is { } threshold)
            {
                if (threshold is < 1 or > 50) return Bad("Flera vill samma ska vara 1–50 personer.");
                if (threshold != s.CourseCandidateThreshold) changes.Add($"flera vill samma från {threshold} personer");
                s.CourseCandidateThreshold = threshold;
            }
            if (req.FollowUpWindowDays is { } window)
            {
                if (window is < 0 or > 365) return Bad("Att följa upp ska vara 0–365 dagar.");
                if (window != s.FollowUpWindowDays) changes.Add($"att följa upp {window} dagar framåt");
                s.FollowUpWindowDays = window;
            }
            s.CompetencyLevels = levels.SequenceEqual(Competency.DefaultLevels) ? null : Competency.WriteList(levels);
            s.CompetencyTypes = types.SequenceEqual(Competency.DefaultTypes) ? null : Competency.WriteList(types);
            for (var i = 0; i < 6; i++)
                if (oldLevels[i] != levels[i]) changes.Add($"nivå {i}: {levels[i]}");
            if (!oldTypes.SequenceEqual(types)) changes.Add($"kompetenstyper: {string.Join(", ", types)}");
            if (changes.Count > 0)
                db.Log(user, Competency.EntityType, null, "Ändrad", $"Inställningarna för kompetensmatrisen ändrades: {string.Join("; ", changes)}");
            await db.SaveChangesAsync();
            store.Invalidate();
            return Results.Ok(new { levels, types, s.CourseCandidateThreshold, s.FollowUpWindowDays });
        }).RequireAuthorization("Kompetensmodell");

        // ---------- Kurser ----------

        g.MapPost("/courses", async (CourseRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var course = new Course();
            if (await ApplyAsync(db, course, req) is { } error) return error;
            db.Courses.Add(course);
            await db.SaveChangesAsync();
            db.Log(user, Competency.CourseEntityType, course.Id, "Skapad", $"Kursen {course.Title} lades till ({When(course)})");
            await db.SaveChangesAsync();
            await db.Entry(course).Reference(c => c.TeacherResource).LoadAsync();
            return Results.Ok(Competency.ToDto(course));
        }).RequireAuthorization("Kompetensmodell");

        g.MapPut("/courses/{id:int}", async (int id, CourseRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await db.Courses.Include(c => c.TeacherResource).FirstOrDefaultAsync(c => c.Id == id) is not { } course)
                return Results.NotFound();
            var before = (course.Title, When(course), Teacher(course), course.Url, course.Description, course.NodeId);
            if (await ApplyAsync(db, course, req) is { } error) return error;
            await db.Entry(course).Reference(c => c.TeacherResource).LoadAsync();
            var diff = ChangeLog.Diff(("Namn", before.Title, course.Title), ("Tid", before.Item2, When(course)),
                ("Kursledare", before.Item3, Teacher(course)), ("Möteslänk", before.Url, course.Url),
                ("Beskrivning", before.Description, course.Description), ("Område", before.NodeId, course.NodeId));
            if (diff.Length > 0) db.Log(user, Competency.CourseEntityType, id, "Ändrad", $"Kursen {course.Title} ändrades: {diff}");
            await db.SaveChangesAsync();
            return Results.Ok(Competency.ToDto(course));
        }).RequireAuthorization("Kompetensmodell");

        g.MapDelete("/courses/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await db.Courses.FindAsync(id) is not { } course) return Results.NotFound();
            db.Courses.Remove(course);
            db.Log(user, Competency.CourseEntityType, id, "Borttagen", $"Kursen {course.Title} ({When(course)}) togs bort");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Kompetensmodell");

        // Jag är intresserad (v1.21): för den som är inloggad med en resurs. Bara kurser som inte är slut.
        g.MapPost("/courses/{id:int}/interest", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await db.Courses.FindAsync(id) is not { } course) return Results.NotFound();
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid)
                return Bad("Ditt konto är inte kopplat till en person. Be admin koppla det under Admin › Användare.");
            if ((course.End ?? course.Start) < DateTime.UtcNow) return Bad("Kursen har redan varit.");
            if (!await db.CourseInterests.AnyAsync(i => i.CourseId == id && i.ResourceId == rid))
            {
                db.CourseInterests.Add(new CourseInterest { CourseId = id, ResourceId = rid });
                var name = await db.Resources.Where(r => r.Id == rid).Select(r => r.Name).FirstAsync();
                db.Log(user, Competency.CourseEntityType, id, "Ändrad", $"{name} är intresserad av kursen {course.Title}", resourceId: rid);
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { interested = await db.CourseInterests.CountAsync(i => i.CourseId == id), interest = true });
        }).RequireAuthorization();

        g.MapDelete("/courses/{id:int}/interest", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            if (await db.Courses.FindAsync(id) is not { } course) return Results.NotFound();
            if (await CompetencyPlans.OwnResourceIdAsync(db, user) is not { } rid) return Results.NotFound();
            if (await db.CourseInterests.FirstOrDefaultAsync(i => i.CourseId == id && i.ResourceId == rid) is { } interest)
            {
                db.CourseInterests.Remove(interest);
                var name = await db.Resources.Where(r => r.Id == rid).Select(r => r.Name).FirstAsync();
                db.Log(user, Competency.CourseEntityType, id, "Ändrad", $"{name} är inte längre intresserad av kursen {course.Title}", resourceId: rid);
                await db.SaveChangesAsync();
            }
            return Results.Ok(new { interested = await db.CourseInterests.CountAsync(i => i.CourseId == id), interest = false });
        }).RequireAuthorization();

        // Kalenderfilen för en kurs. Öppen som övriga läs-API:er, så att länken går att dela.
        g.MapGet("/courses/{id:int}.ics", async (int id, AppDbContext db, HttpRequest request) =>
        {
            if (await db.Courses.AsNoTracking().Include(c => c.TeacherResource).FirstOrDefaultAsync(c => c.Id == id) is not { } course)
                return Results.NotFound();
            var ics = Competency.Ics(course, request.Host.Host is { Length: > 0 } h ? h : "resurs-kapacitet");
            return Results.File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", $"kurs-{id}.ics");
        });

        // ---------- Import från den gamla appen ----------

        g.MapPost("/import/preview", async (CompetencyImportRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var result = await CompetencyImport.RunAsync(db, req, user, dryRun: true);
            return result.Error is not null ? Bad(result.Error) : Results.Ok(result);
        }).RequireAuthorization("Admin");

        g.MapPost("/import", async (CompetencyImportRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var result = await CompetencyImport.RunAsync(db, req, user, dryRun: false);
            return result.Error is not null ? Bad(result.Error) : Results.Ok(result);
        }).RequireAuthorization("Admin");
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,40}$")]
    private static partial Regex ValidKey();

    private static IResult Bad(string message, int status = 400) => Results.Problem(message, statusCode: status);

    private static string Areas(int n) => n == 1 ? "1 område" : $"{n} områden";

    private static string? Count(int n, string one, string many) => n == 0 ? null : $"{n} {(n == 1 ? one : many)}";

    private static string When(Course c) =>
        c.Start.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + (c.End is { } e ? "–" + e.ToLocalTime().ToString("HH:mm") : "");

    private static string? Teacher(Course c) => c.TeacherResource?.Name ?? c.TeacherName;

    private static async Task<string?> SkillNamesAsync(AppDbContext db, IEnumerable<int> ids)
    {
        var list = ids.ToList();
        if (list.Count == 0) return null;
        var names = await db.Skills.AsNoTracking().Where(s => list.Contains(s.Id)).Select(s => s.Name).ToListAsync();
        return string.Join(", ", names.Order(ApplicationViews.Swedish));
    }

    private static async Task<string?> FocusNameAsync(AppDbContext db, int? id) =>
        id is { } i ? (await db.FocusAreas.AsNoTracking().FirstOrDefaultAsync(a => a.Id == i))?.Name : null;

    private static List<(string Label, string? Value)> Describe(CompetencyNode n, string? skills, string? focus) =>
    [
        ("Namn", n.Title), ("Prioritet", n.Priority is null ? null : Competency.PriorityLabel(n.Priority)),
        ("Beskrivning", n.DescriptionHtml is null ? null : RichText.ToPlainText(n.DescriptionHtml)),
        ("Länkar", n.Links.Count == 0 ? null : string.Join(", ", n.Links.OrderBy(l => l.SortOrder).Select(l => l.Title))),
        ("Nyckelkompetens", n.IsKeyCompetency ? n.CompetencyType ?? "ja" : null), ("Kopplade kompetenser", skills), ("Fokusområde", focus),
    ];

    /// <summary>Validerar och sätter alla fält från dialogen. Returnerar ett fel, eller null.</summary>
    private static async Task<IResult?> ApplyAsync(AppDbContext db, CompetencyNode node, CompetencyNodeRequest req,
        List<CompetencyNode> nodes, AppSettings settings)
    {
        var title = Competency.Clean(req.Title);
        if (title is null) return Bad("Området måste ha ett namn.");
        if (title.Length > Competency.TitleMaxLength) return Bad($"Namnet får vara högst {Competency.TitleMaxLength} tecken.");
        if (!Competency.TryParsePriority(req.Priority, out var priority)) return Bad("Prioriteten måste vara Hög, Medel, Låg eller Ingen.");
        string? description;
        try { description = RichText.Sanitize(req.DescriptionHtml); }
        catch (RichText.TooLongException e) { return Bad(e.Message); }
        if (description?.Length > RichText.MaxLength) return Bad("Beskrivningen är för lång.");
        if (Competency.CleanLinks(req.Links, out var links) is { } linkError) return Bad(linkError);

        var isKey = req.IsKeyCompetency ?? false;
        string? type = null;
        if (isKey)
        {
            var types = Competency.Types(settings);
            type = Competency.Clean(req.CompetencyType);
            if (type is null || !types.Contains(type)) return Bad($"Välj kompetenstyp: {string.Join(", ", types)}.");
        }

        var skillIds = (req.SkillIds ?? []).Distinct().ToList();
        if (skillIds.Count > 0 && await db.Skills.CountAsync(s => skillIds.Contains(s.Id)) != skillIds.Count)
            return Bad("En av kompetenserna finns inte i katalogen.");
        if (req.FocusAreaId is { } fid && await db.FocusAreas.FindAsync(fid) is null) return Bad("Fokusområdet finns inte.");

        node.Title = title;
        node.Priority = priority;
        node.DescriptionHtml = description;
        node.IsKeyCompetency = isKey;
        node.CompetencyType = type;
        node.FocusAreaId = req.FocusAreaId;
        if (Competency.CheckKeyCompetencies(node.Id == 0 ? [.. nodes, node] : nodes) is { } keyError) return Bad(keyError);

        db.CompetencyNodeLinks.RemoveRange(node.Links);
        node.Links.Clear();
        var order = 0;
        foreach (var l in links) node.Links.Add(new CompetencyNodeLink { Title = l.Title, Url = l.Url, SortOrder = ++order });
        foreach (var s in node.Skills.Where(s => !skillIds.Contains(s.SkillId)).ToList())
        {
            node.Skills.Remove(s);
            db.CompetencyNodeSkills.Remove(s);
        }
        foreach (var sid in skillIds.Where(sid => node.Skills.All(s => s.SkillId != sid)))
            node.Skills.Add(new CompetencyNodeSkill { SkillId = sid });
        return null;
    }

    private static async Task<IResult?> ApplyAsync(AppDbContext db, Course course, CourseRequest req)
    {
        if (req.NodeId is not { } nodeId || await db.CompetencyNodes.FindAsync(nodeId) is null)
            return Bad("Kursen måste höra till ett område.");
        var title = Competency.Clean(req.Title);
        if (title is null) return Bad("Kursen måste ha ett namn.");
        if (title.Length > Competency.TitleMaxLength) return Bad($"Namnet får vara högst {Competency.TitleMaxLength} tecken.");
        if (req.Start is not { } start) return Bad("Kursen måste ha en starttid.");
        if (req.End is { } end && end < start) return Bad("Sluttiden kan inte vara före starttiden.");
        var url = string.IsNullOrWhiteSpace(req.Url) ? null : req.Url.Trim();
        if (Competency.CheckUrl(url, "Möteslänken") is { } urlError) return Bad(urlError);
        var teacherName = Competency.Clean(req.TeacherName);
        if (teacherName?.Length > Competency.TitleMaxLength) return Bad($"Kursledaren får vara högst {Competency.TitleMaxLength} tecken.");
        if (req.TeacherResourceId is { } rid && await db.Resources.FindAsync(rid) is null) return Bad("Kursledaren finns inte.");
        var description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim();
        if (description?.Length > Competency.CourseDescriptionMaxLength)
            return Bad($"Beskrivningen får vara högst {Competency.CourseDescriptionMaxLength} tecken.");

        course.NodeId = nodeId;
        course.Title = title;
        course.Start = start.ToUniversalTime();
        course.End = req.End?.ToUniversalTime();
        course.Url = url;
        course.TeacherResourceId = req.TeacherResourceId;
        course.TeacherName = req.TeacherResourceId is null ? teacherName : null;
        course.Description = description;
        return null;
    }
}
