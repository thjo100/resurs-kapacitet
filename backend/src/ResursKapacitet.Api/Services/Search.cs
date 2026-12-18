using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public record SearchHit(
    string Type, int? Id, string Title, string? Sub, string Href, string? Field, string? Snippet, int Score,
    string? Badge = null, string? BadgeKind = null, long? PhotoVersion = null, string? Color = null, string? TimeCode = null);

public record SearchGroup(string Key, string Label, int Total, List<SearchHit> Items);

public record SearchResult(string Query, int Total, List<SearchGroup> Groups);

/// <summary>
/// Sök i allt: personer, kontaktpersoner, team, applikationer, uppdrag, objekt, kompetenser (v1.16) och fokusområden (v1.17). Tidkoder hittas på uppdrag
/// och applikationer, och tekniken (applikationsfälten) på applikationerna.
/// Ordning: träff i namnet först (exakt, början, ord, del), sedan fält som koder och kompetenser, sist fritext.
/// Datamängden är liten (hundratals poster) så sökningen görs i minnet.
/// </summary>
public static class Search
{
    public const int MinLength = 2;

    private static readonly (string Key, string Label)[] GroupLabels =
    [
        ("person", "Personer"), ("team", "Team"), ("applikation", "Applikationer"), ("uppdrag", "Uppdrag"), ("objekt", "Objekt"),
        ("kompetens", "Kompetenser"), ("fokus", "Fokusområden"), ("omrade", "Kompetensmatris"), ("kurs", "Kurser"),
    ];

    private record Candidate(string Type, int? Id, string Title, string? Sub, string Href,
        (string Field, string? Value, int Weight)[] Fields, string? Badge = null, string? BadgeKind = null,
        long? PhotoVersion = null, string? Color = null, string? TimeCode = null);

    public static async Task<SearchResult> RunAsync(AppDbContext db, string? query, bool planner, CancellationToken ct = default)
    {
        var q = (query ?? "").Trim();
        if (q.Length < MinLength) return new SearchResult(q, 0, []);

        var teams = await db.Teams.AsNoTracking().ToListAsync(ct);
        var resources = await db.Resources.AsNoTracking().ToListAsync(ct);
        var objects = await db.Objects.AsNoTracking().ToListAsync(ct);
        var assignments = await db.Assignments.AsNoTracking().Include(a => a.TimeCodes).ToListAsync(ct);
        var apps = await db.Applications.AsNoTracking().Include(a => a.FieldValues).ThenInclude(v => v.Field)
            .Include(a => a.Contacts).Include(a => a.Assignments).AsSplitQuery().ToListAsync(ct);
        var allocations = await db.Allocations.AsNoTracking().Select(a => new { a.ResourceId, a.AssignmentId }).ToListAsync(ct);
        var photos = await db.ProfilePhotos.AsNoTracking().Select(p => new { p.ResourceId, p.UpdatedAt }).ToListAsync(ct);
        var focus = await FocusAreas.ForPeopleAsync(db, null, ct);
        // Kontaktregistret (v1.14): roll, organisation och ersättare för namnen.
        var registry = await db.Contacts.AsNoTracking().ToListAsync(ct);
        var registryById = registry.ToDictionary(c => c.Id);
        var registryBy = registry.GroupBy(c => Contacts.Key(c.Name)).ToDictionary(g => g.Key, g => g.First());
        Contact? InRegistry(string? name) => registryBy.GetValueOrDefault(Contacts.Key(name));
        string? SubstituteOf(Contact? c) => c?.SubstituteId is { } sid ? registryById.GetValueOrDefault(sid)?.Name : null;
        var photoBy = photos.ToDictionary(p => p.ResourceId, p => PersonPages.PhotoVersion(p.UpdatedAt));
        var teamBy = teams.ToDictionary(t => t.Id);
        var objectBy = objects.ToDictionary(o => o.Id);
        var resourceBy = resources.ToDictionary(r => r.Id);
        var asgBy = assignments.ToDictionary(a => a.Id);
        var now = DateTime.UtcNow;
        // Applikationer där en person är kontaktperson (matchas på namn).
        var contactOf = apps.Where(x => planner || x.IsActive)
            .SelectMany(x => x.Contacts.Select(c => (Key: Contacts.Key(c.Name), x.Name)))
            .ToLookup(x => x.Key, x => x.Name);

        var candidates = new List<Candidate>();

        // ---- Personer (resurser) ----
        foreach (var r in resources.Where(r => planner || r.IsActive))
        {
            var hidden = Sections.Parse(r.HiddenSections, PersonPages.Sections);
            var team = r.TeamId is { } tid ? teamBy.GetValueOrDefault(tid) : null;
            var asgNames = hidden.Contains(PersonPages.Assignments)
                ? null
                : string.Join(", ", allocations.Where(a => a.ResourceId == r.Id)
                    .Select(a => asgBy.GetValueOrDefault(a.AssignmentId)).OfType<Assignment>()
                    .Where(a => a.Status != AssignmentStatus.Klar).Select(a => a.Name).Distinct());
            var sub = string.Join(" · ", new[]
            {
                r.Role + (r.Type == ResourceType.Konsult ? ", konsult" : r.Type == ResourceType.Praktikant ? ", praktikant" : ""),
                team?.Name,
            }.Where(s => !string.IsNullOrWhiteSpace(s)));
            candidates.Add(new Candidate("person", r.Id, r.Name, sub, $"/person/{r.Slug}",
            [
                ("roll", r.Role, 12),
                ("kompetenser", hidden.Contains(PersonPages.Skills) ? null : string.Join(", ", PersonPages.SplitSkills(r.Skills)), 15),
                ("fokusområden", focus.TryGetValue(r.Id, out var fa) ? string.Join(", ", fa.Select(f => f.Name)) : null, 14),
                ("uppdrag", asgNames, 10),
                ("kontaktperson för", string.Join(", ", contactOf[Contacts.Key(r.Name)].Distinct()), 8),
                ("ersättare", SubstituteOf(InRegistry(r.Name)), 4),
                ("team", team?.Name, 5),
                ("just nu", PersonPages.CurrentStatus(r, now), 2),
                ("om mig", RichText.ToPlainText(r.AboutHtml), 0),
            ], r.IsActive ? null : "Inaktiv", "chip", photoBy.TryGetValue(r.Id, out var pv) ? pv : null, team?.Color));
        }

        // ---- Kontaktpersoner: kontaktregistret, objektägare, beställare, ansvariga och teamledare som inte är resurser ----
        var resourceNames = resources.Select(r => Contacts.Key(r.Name)).ToHashSet();
        var contacts = new Dictionary<string, (string Name, List<string> Roles)>();
        void AddContact(string? name, string role)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            var key = Contacts.Key(name);
            if (resourceNames.Contains(key)) return;
            if (!contacts.TryGetValue(key, out var c)) contacts[key] = c = (ApplicationViews.Clean(name)!, []);
            if (role.Length > 0 && !c.Roles.Contains(role)) c.Roles.Add(role);
        }
        // Registrets namn först, så att namnet skrivs som i registret. Även de som inte används någonstans hittas.
        foreach (var c in registry) AddContact(c.Name, "");
        foreach (var o in objects.Where(o => planner || o.IsActive)) AddContact(o.Owner, $"objektägare {o.Name}");
        foreach (var t in teams.Where(t => planner || t.IsActive)) AddContact(t.Lead, $"teamledare {t.Name}");
        foreach (var a in assignments.Where(a => a.Status != AssignmentStatus.Klar))
        {
            AddContact(a.Requester, $"beställare {a.Name}");
            AddContact(a.Responsible, $"ansvarig {a.Name}");
        }
        foreach (var app in apps.Where(x => planner || x.IsActive))
        foreach (var c in app.Contacts.OrderBy(c => c.SortOrder))
            AddContact(c.Name, $"kontaktperson {(c.Kind == ContactKind.It ? "IT" : "verksamheten")} {app.Name}");
        foreach (var (name, roles) in contacts.Values)
        {
            var owner = roles.Where(r => r.StartsWith("objektägare")).ToList();
            var requester = roles.Count(r => r.StartsWith("beställare"));
            var appContact = roles.Where(r => r.StartsWith("kontaktperson")).ToList();
            var entry = InRegistry(name);
            var sub = string.Join(" · ", new[] { entry?.Role, entry?.Organization }.OfType<string>()
                .Concat(owner.Select(Capitalize))
                .Concat(roles.Where(r => r.StartsWith("teamledare")).Select(Capitalize))
                .Append(requester > 0 ? $"beställare för {requester} uppdrag" : null)
                .Append(appContact.Count == 1 ? Capitalize(appContact[0]) : appContact.Count > 1 ? $"kontaktperson för {appContact.Count} applikationer" : null)
                .OfType<string>());
            // Används namnet ingenstans leder träffen till registret (planerare) eller till sökningen.
            var href = roles.Count > 0 ? $"/uppdrag?q={Uri.EscapeDataString(name)}"
                : planner ? $"/admin/kontaktpersoner?q={Uri.EscapeDataString(name)}" : $"/sok?q={Uri.EscapeDataString(name)}";
            candidates.Add(new Candidate("person", null, name, sub, href,
            [
                ("roller", string.Join(", ", roles), 10),
                ("roll", entry?.Role, 12),
                ("organisation", entry?.Organization, 8),
                ("e-post", entry?.Email, 4),
                ("telefon", entry?.Phone, 4),
                ("ersättare", SubstituteOf(entry), 4),
            ], "Kontaktperson", "chip"));
        }

        // ---- Team ----
        foreach (var t in teams.Where(t => planner || t.IsActive))
        {
            var count = resources.Count(r => r.TeamId == t.Id && r.IsActive);
            candidates.Add(new Candidate("team", t.Id, t.Name,
                string.Join(" · ", new[] { t.Description, $"{count} {(count == 1 ? "person" : "personer")}" }.Where(s => !string.IsNullOrWhiteSpace(s))),
                $"/team/{t.Slug}",
            [
                ("adress", $"/team/{t.Slug}", 10),
                ("teamledare", t.Lead, 10),
                ("beskrivning", t.Description, 2),
                ("om teamet", t.About, 0),
                ("så beställer du", t.OrderInfo, 0),
            ], t.IsActive ? null : "Inaktivt", "chip", null, t.Color));
        }

        // ---- Applikationer ----
        var appsByAsg = apps.SelectMany(x => x.Assignments.Select(l => (l.AssignmentId, App: x)))
            .ToLookup(x => x.AssignmentId, x => x.App);
        foreach (var app in apps.Where(x => planner || x.IsActive))
        {
            var team = app.TeamId is { } tid ? teamBy.GetValueOrDefault(tid) : null;
            var obj = app.ObjectId is { } oid ? objectBy.GetValueOrDefault(oid) : null;
            // Uppdragens tidkoder, och grund-tidkoden för uppdrag som saknar egen (v1.12).
            var linked = app.Assignments.Select(l => asgBy.GetValueOrDefault(l.AssignmentId)).OfType<Assignment>().ToList();
            var codes = linked.SelectMany(x => TimeCodes.Ordered(x.TimeCodes)).Select(TimeCodes.Text)
                .Concat(linked.Select(x => TimeCodes.Inherited(x, x.ObjectId is { } xo ? objectBy.GetValueOrDefault(xo) : null)?.Text).OfType<string>())
                .Distinct().ToList();
            var tech = app.FieldValues.OrderBy(v => v.Field!.SortOrder).Select(v => $"{v.Field!.Name}: {ApplicationViews.Display(v.Value)}");
            candidates.Add(new Candidate("applikation", app.Id, app.Name,
                string.Join(" · ", new[] { team?.Name, obj?.Name }.Where(s => s is not null)),
                $"/applikationer/{app.Slug}",
            [
                ("tidkod", string.Join(", ", codes), 14),
                ("projektkod", app.ProjKod, 14),
                ("teknik", string.Join(", ", tech), 12),
                ("kontaktpersoner", string.Join(", ", app.Contacts.OrderBy(c => c.Kind).ThenBy(c => c.SortOrder).Select(c => c.Name)), 10),
                ("uppdrag", string.Join(", ", app.Assignments.Select(l => asgBy.GetValueOrDefault(l.AssignmentId)?.Name).OfType<string>()), 8),
                ("team", team?.Name, 5),
                ("objekt", obj?.Name, 5),
                ("beskrivning", app.Description, 0),
                ("beskrivning av projektkoden", app.ProjKodDescription, 0),
            ], app.IsActive ? null : "Inaktiv", "chip", null, team?.Color, codes.FirstOrDefault()));
        }

        // ---- Uppdrag ----
        foreach (var a in assignments)
        {
            var obj = a.ObjectId is { } oid ? objectBy.GetValueOrDefault(oid) : null;
            var inherited = TimeCodes.Inherited(a, obj);
            var people = allocations.Where(x => x.AssignmentId == a.Id)
                .Select(x => resourceBy.GetValueOrDefault(x.ResourceId)).OfType<Resource>()
                .Where(r => planner || r.IsActive).Select(r => r.Name).Distinct().ToList();
            candidates.Add(new Candidate("uppdrag", a.Id, a.Name,
                string.Join(" · ", new[] { obj?.Name, a.Requester is null ? null : $"beställare {a.Requester}" }.Where(s => s is not null)),
                $"/uppdrag/{a.Id}",
            [
                ("tidkod", string.Join(", ", TimeCodes.Ordered(a.TimeCodes).Select(c => TimeCodes.Text(c) + (c.Label is null ? "" : $" ({c.Label})"))), 14),
                ("objekt", obj?.Name, 10),
                ("beställare", a.Requester, 8),
                ("ansvarig", a.Responsible, 8),
                ("applikationer", string.Join(", ", appsByAsg[a.Id].Where(x => planner || x.IsActive).Select(x => x.Name)), 6),
                ("resurser", string.Join(", ", people), 5),
                ("beskrivning", a.Description, 0),
                // Tidkodens beskrivning (v1.14.2) hittas också när den har siffror, t.ex. "IT-utveckling 1".
                ("beskrivning på tidkod", string.Join(", ", TimeCodes.Ordered(a.TimeCodes).Select(c => c.Label).OfType<string>()), 12),
                ("anteckning om tidkod", string.Join(" ", TimeCodes.Ordered(a.TimeCodes).Select(c => c.Description).OfType<string>()), 0),
                // Grund-tidkoden från objektet gäller när uppdraget inte har en egen tidkod (v1.12).
                (obj?.Type == ObjectType.Projekt ? "tidkod från projektet" : "tidkod från förvaltningsobjektet", inherited?.Text, 12),
            ], StatusName(a.Status), $"st-{a.Status}", null, obj?.Color,
            TimeCodes.Ordered(a.TimeCodes).FirstOrDefault() is { } code ? TimeCodes.Text(code) : inherited?.Text));
        }

        // ---- Objekt ----
        foreach (var o in objects.Where(o => planner || o.IsActive))
        {
            var n = assignments.Count(a => a.ObjectId == o.Id && a.Status != AssignmentStatus.Klar);
            candidates.Add(new Candidate("objekt", o.Id, o.Name,
                string.Join(" · ", new[] { o.Type == ObjectType.Projekt ? "Projekt" : "Förvaltningsobjekt", o.Owner is null ? null : $"ägare {o.Owner}", $"{n} uppdrag" }.Where(s => s is not null)),
                $"/uppdrag?q={Uri.EscapeDataString(o.Name)}",
            [
                ("tidkod", TimeCodes.BaseText(o), 14),
                ("ägare", o.Owner, 10),
                ("beskrivning", o.Description, 0),
                ("anteckning om grund-tidkoden", o.CodeDescription, 0),
            ], o.IsActive ? null : "Inaktivt", "chip", null, o.Color, TimeCodes.BaseText(o)));
        }

        // ---- Kompetenser (v1.16): leder till Utvecklare med filtret. Bara de som syns hos någon. ----
        foreach (var sk in await SkillCatalog.ListAsync(db, planner, ct))
        {
            if (sk.People == 0) continue;
            candidates.Add(new Candidate("kompetens", sk.Id, sk.Name,
                string.Join(" · ", new[] { SkillCatalog.People(sk.People), sk.Category }.OfType<string>()),
                $"/utvecklare?kompetens={Uri.EscapeDataString(sk.Name)}",
            [
                ("andra stavningar", string.Join(", ", sk.Aliases), 12),
                ("kategori", sk.Category, 5),
            ]));
        }

        // ---- Fokusområden (v1.17): leder till Utvecklare med filtret, de områdesansvariga först. ----
        foreach (var area in await FocusAreas.ListAsync(db, planner, ct))
        {
            if (!area.IsActive) continue;
            var responsible = area.Responsible.Select(p => p.Name).ToList();
            var sub = string.Join(" · ", new[]
            {
                responsible.Count == 0 ? null : (responsible.Count == 1 ? "områdesansvarig " : "områdesansvariga ") + string.Join(", ", responsible),
                FocusAreas.People(area.People),
            }.OfType<string>());
            candidates.Add(new Candidate("fokus", area.Id, area.Name, sub, $"/utvecklare?fokus={area.Slug}",
            [
                ("områdesansvarig", string.Join(", ", responsible), 8),
                ("beskrivning", area.Description, 4),
            ]));
        }

        // ---- Kompetensmatrisen (v1.21): områden och kurser. Leder till matrisen med området eller kursen öppen. ----
        var nodes = await db.CompetencyNodes.AsNoTracking().ToListAsync(ct);
        var nodeBy = nodes.ToDictionary(n => n.Id);
        foreach (var n in nodes)
        {
            var root = Competency.RootOf(nodeBy, n.Id);
            var parent = n.ParentId is { } pid && nodeBy.TryGetValue(pid, out var pn) ? Competency.Path(nodeBy, pn) : null;
            var sub = string.Join(" · ", new[]
            {
                parent ?? "Träd",
                n.Priority is null ? null : $"prioritet {Competency.PriorityLabel(n.Priority).ToLowerInvariant()}",
                n.IsKeyCompetency ? "nyckelkompetens" : null,
            }.OfType<string>());
            candidates.Add(new Candidate("omrade", n.Id, n.Title, sub, $"/kompetensmatris?trad={root}&omrade={n.Id}",
            [
                ("kompetenstyp", n.CompetencyType, 6),
                ("beskrivning", n.DescriptionHtml is null ? null : RichText.ToPlainText(n.DescriptionHtml), 4),
            ]));
        }
        var courses = await db.Courses.AsNoTracking().Include(c => c.TeacherResource).ToListAsync(ct);
        foreach (var c in courses.Where(c => (c.End ?? c.Start) >= now.AddDays(-90)))
        {
            var root = nodeBy.ContainsKey(c.NodeId) ? Competency.RootOf(nodeBy, c.NodeId) : 0;
            var teacher = c.TeacherResource?.Name ?? c.TeacherName;
            var sub = string.Join(" · ", new[]
            {
                c.Start.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("sv-SE")),
                nodeBy.GetValueOrDefault(c.NodeId)?.Title,
                teacher is null ? null : $"kursledare {teacher}",
            }.OfType<string>());
            candidates.Add(new Candidate("kurs", c.Id, c.Title, sub, $"/kompetensmatris?trad={root}&kurs={c.Id}",
            [
                ("kursledare", teacher, 8),
                ("beskrivning", c.Description, 4),
            ], (c.End ?? c.Start) < now ? "Har varit" : null, (c.End ?? c.Start) < now ? "chip" : null));
        }

        var hits = candidates.Select(c => Score(c, q, CodeQuery(q))).OfType<SearchHit>().ToList();
        var groups = GroupLabels
            .Select(g => (g, items: hits.Where(h => h.Type == g.Key)
                .OrderByDescending(h => h.Score).ThenBy(h => h.Title, StringComparer.Create(new System.Globalization.CultureInfo("sv-SE"), true)).ToList()))
            .Where(x => x.items.Count > 0)
            .OrderByDescending(x => x.items[0].Score)
            .Select(x => new SearchGroup(x.g.Key, x.g.Label, x.items.Count, x.items))
            .ToList();
        return new SearchResult(q, hits.Count, groups);
    }

    /// <summary>Poäng: exakt namn 100, början av namnet 90, början av ett ord 85, del av namnet 75, annars 40 + fältets vikt.</summary>
    private static SearchHit? Score(Candidate c, string q, string? codeQuery)
    {
        var title = c.Title;
        var i = title.IndexOf(q, StringComparison.OrdinalIgnoreCase);
        int score;
        string? field = null, snippet = null;
        if (i >= 0)
        {
            score = title.Length == q.Length ? 100
                : i == 0 ? 90
                : !char.IsLetterOrDigit(title[i - 1]) ? 85
                : 75;
        }
        else
        {
            // Tidkoder matchar också i visningsformatet (71420 · 3120 · 0418), även grund-tidkoden (v1.12).
            string Needle((string Field, string? Value, int Weight) f) => IsCode(f.Field) && codeQuery is not null ? codeQuery : q;
            var best = c.Fields
                .Where(f => !string.IsNullOrEmpty(f.Value) && f.Value.Contains(Needle(f), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Weight).FirstOrDefault();
            if (best.Value is null) return null;
            score = 40 + best.Weight;
            field = best.Field;
            snippet = Snippet(best.Value, Needle(best));
        }
        // Träff på en tidkod: visa den koden (med kopieringsknapp), inte standardkoden.
        var code = c.TimeCode;
        if (field is not null && IsCode(field))
            code = c.Fields.First(f => f.Field == field).Value!.Split(", ")
                .Select(x => x.Split(" (")[0]).FirstOrDefault(x => x.Contains(codeQuery ?? q, StringComparison.OrdinalIgnoreCase)) ?? code;
        return new SearchHit(c.Type, c.Id, c.Title, c.Sub, c.Href, field, snippet, score, c.Badge, c.BadgeKind,
            c.PhotoVersion, c.Color, code);
    }

    /// <summary>Fält med tidkoder: "tidkod" och "tidkod från projektet" (v1.12).</summary>
    private static bool IsCode(string field) => field.StartsWith("tidkod", StringComparison.Ordinal);

    /// <summary>
    /// Söker man på en tidkod med punkter eller bindestreck görs den om till formatet "71420 3120 0418".
    /// ProjKod kan ha bokstäver, så "994144IT · 3120" fungerar också.
    /// </summary>
    private static string? CodeQuery(string q)
    {
        if (!q.Any(char.IsDigit) || q.Any(ch => !char.IsLetterOrDigit(ch) && !char.IsWhiteSpace(ch) && ch is not ('·' or '.' or '-' or '/'))) return null;
        return string.Join(' ', q.Split([' ', '·', '.', '-', '/', '\t'], StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Utdrag runt träffen: lite text före och mer efter, med … där texten är avkortad.</summary>
    public static string Snippet(string value, string q, int before = 28, int after = 44)
    {
        var flat = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var i = flat.IndexOf(q, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return flat.Length > before + after ? flat[..(before + after)] + "…" : flat;
        var start = Math.Max(0, i - before);
        var end = Math.Min(flat.Length, i + q.Length + after);
        return (start > 0 ? "…" : "") + flat[start..end] + (end < flat.Length ? "…" : "");
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string StatusName(AssignmentStatus s) => s switch
    {
        AssignmentStatus.Pagaende => "Pågående",
        _ => s.ToString(),
    };
}
