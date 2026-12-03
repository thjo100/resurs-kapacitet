using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public record SearchHit(
    string Type, int? Id, string Title, string? Sub, string Href, string? Field, string? Snippet, int Score,
    string? Badge = null, string? BadgeKind = null, long? PhotoVersion = null, string? Color = null);

public record SearchGroup(string Key, string Label, int Total, List<SearchHit> Items);

public record SearchResult(string Query, int Total, List<SearchGroup> Groups);

/// <summary>
/// Sök i allt: personer, kontaktpersoner, team, uppdrag och objekt (applikationer, tidkoder och teknik kommer i v1.8).
/// Ordning: träff i namnet först (exakt, början, ord, del), sedan fält som koder och kompetenser, sist fritext.
/// Datamängden är liten (hundratals poster) så sökningen görs i minnet.
/// </summary>
public static class Search
{
    public const int MinLength = 2;

    private static readonly (string Key, string Label)[] GroupLabels =
    [
        ("person", "Personer"), ("team", "Team"), ("uppdrag", "Uppdrag"), ("objekt", "Objekt"),
    ];

    private record Candidate(string Type, int? Id, string Title, string? Sub, string Href,
        (string Field, string? Value, int Weight)[] Fields, string? Badge = null, string? BadgeKind = null,
        long? PhotoVersion = null, string? Color = null);

    public static async Task<SearchResult> RunAsync(AppDbContext db, string? query, bool planner, CancellationToken ct = default)
    {
        var q = (query ?? "").Trim();
        if (q.Length < MinLength) return new SearchResult(q, 0, []);

        var teams = await db.Teams.AsNoTracking().ToListAsync(ct);
        var resources = await db.Resources.AsNoTracking().ToListAsync(ct);
        var objects = await db.Objects.AsNoTracking().ToListAsync(ct);
        var assignments = await db.Assignments.AsNoTracking().ToListAsync(ct);
        var allocations = await db.Allocations.AsNoTracking().Select(a => new { a.ResourceId, a.AssignmentId }).ToListAsync(ct);
        var photos = await db.ProfilePhotos.AsNoTracking().Select(p => new { p.ResourceId, p.UpdatedAt }).ToListAsync(ct);
        var photoBy = photos.ToDictionary(p => p.ResourceId, p => PersonPages.PhotoVersion(p.UpdatedAt));
        var teamBy = teams.ToDictionary(t => t.Id);
        var objectBy = objects.ToDictionary(o => o.Id);
        var resourceBy = resources.ToDictionary(r => r.Id);
        var asgBy = assignments.ToDictionary(a => a.Id);
        var now = DateTime.UtcNow;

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
                ("uppdrag", asgNames, 10),
                ("team", team?.Name, 5),
                ("just nu", PersonPages.CurrentStatus(r, now), 2),
                ("om mig", RichText.ToPlainText(r.AboutHtml), 0),
            ], r.IsActive ? null : "Inaktiv", "chip", photoBy.TryGetValue(r.Id, out var pv) ? pv : null, team?.Color));
        }

        // ---- Kontaktpersoner: objektägare, beställare, ansvariga och teamledare som inte är resurser ----
        var resourceNames = resources.Select(r => r.Name.Trim().ToLowerInvariant()).ToHashSet();
        var contacts = new Dictionary<string, (string Name, List<string> Roles)>();
        void AddContact(string? name, string role)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            var key = name.Trim().ToLowerInvariant();
            if (resourceNames.Contains(key)) return;
            if (!contacts.TryGetValue(key, out var c)) contacts[key] = c = (name.Trim(), []);
            if (!c.Roles.Contains(role)) c.Roles.Add(role);
        }
        foreach (var o in objects.Where(o => planner || o.IsActive)) AddContact(o.Owner, $"objektägare {o.Name}");
        foreach (var t in teams.Where(t => planner || t.IsActive)) AddContact(t.Lead, $"teamledare {t.Name}");
        foreach (var a in assignments.Where(a => a.Status != AssignmentStatus.Klar))
        {
            AddContact(a.Requester, $"beställare {a.Name}");
            AddContact(a.Responsible, $"ansvarig {a.Name}");
        }
        foreach (var (name, roles) in contacts.Values)
        {
            var owner = roles.Where(r => r.StartsWith("objektägare")).ToList();
            var requester = roles.Count(r => r.StartsWith("beställare"));
            var sub = string.Join(" · ", owner.Select(Capitalize)
                .Concat(roles.Where(r => r.StartsWith("teamledare")).Select(Capitalize))
                .Append(requester > 0 ? $"beställare för {requester} uppdrag" : null).OfType<string>());
            candidates.Add(new Candidate("person", null, name, sub, $"/uppdrag?q={Uri.EscapeDataString(name)}",
                [("roller", string.Join(", ", roles), 10)], "Kontaktperson", "chip"));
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

        // ---- Uppdrag ----
        foreach (var a in assignments)
        {
            var obj = a.ObjectId is { } oid ? objectBy.GetValueOrDefault(oid) : null;
            var people = allocations.Where(x => x.AssignmentId == a.Id)
                .Select(x => resourceBy.GetValueOrDefault(x.ResourceId)).OfType<Resource>()
                .Where(r => planner || r.IsActive).Select(r => r.Name).Distinct().ToList();
            candidates.Add(new Candidate("uppdrag", a.Id, a.Name,
                string.Join(" · ", new[] { obj?.Name, a.Requester is null ? null : $"beställare {a.Requester}" }.Where(s => s is not null)),
                $"/uppdrag?q={Uri.EscapeDataString(a.Name)}",
            [
                ("objekt", obj?.Name, 10),
                ("beställare", a.Requester, 8),
                ("ansvarig", a.Responsible, 8),
                ("resurser", string.Join(", ", people), 5),
                ("beskrivning", a.Description, 0),
            ], StatusName(a.Status), $"st-{a.Status}", null, obj?.Color));
        }

        // ---- Objekt ----
        foreach (var o in objects.Where(o => planner || o.IsActive))
        {
            var n = assignments.Count(a => a.ObjectId == o.Id && a.Status != AssignmentStatus.Klar);
            candidates.Add(new Candidate("objekt", o.Id, o.Name,
                string.Join(" · ", new[] { o.Type == ObjectType.Projekt ? "Projekt" : "Förvaltningsobjekt", o.Owner is null ? null : $"ägare {o.Owner}", $"{n} uppdrag" }.Where(s => s is not null)),
                $"/uppdrag?q={Uri.EscapeDataString(o.Name)}",
            [
                ("ägare", o.Owner, 10),
                ("beskrivning", o.Description, 0),
            ], o.IsActive ? null : "Inaktivt", "chip", null, o.Color));
        }

        var hits = candidates.Select(c => Score(c, q)).OfType<SearchHit>().ToList();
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
    private static SearchHit? Score(Candidate c, string q)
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
            var best = c.Fields
                .Where(f => !string.IsNullOrEmpty(f.Value) && f.Value.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Weight).FirstOrDefault();
            if (best.Value is null) return null;
            score = 40 + best.Weight;
            field = best.Field;
            snippet = Snippet(best.Value, q);
        }
        return new SearchHit(c.Type, c.Id, c.Title, c.Sub, c.Href, field, snippet, score, c.Badge, c.BadgeKind,
            c.PhotoVersion, c.Color);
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
