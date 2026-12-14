using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services.Xlsx;

/// <summary>
/// Kompetensplanen som Excel-fil (v1.20). Flikarna är Kompetensplan, Önskemål, Uppföljning, Avstämning, Nivåskala och,
/// bara när personen själv exporterar och vill det, Mina anteckningar.
/// </summary>
public static class CompetencyPlanXlsx
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] Headers =
    [
        "Kompetenstyp", "Nyckelkompetens", "Vår prioritet", "Förväntad nivå", "Förra målet", "Resultat", "Nu", "Mål",
        "Förändring", "Hur når jag dit?", "Uppföljning", "Status", "Nivå nu", "Nivå mål",
    ];

    public static byte[] Build(CompetencyPlan plan, Resource resource, IReadOnlyList<CompetencyNode> nodes, AppSettings settings,
        List<PrivateNote>? notes)
    {
        var period = plan.Period!;
        var levels = Competency.Levels(settings);
        var byId = nodes.ToDictionary(n => n.Id);
        var x = new XlsxWriter();
        var title = $"{period.Name} – {resource.Name}";

        // ---------------- Kompetensplan ----------------
        var s = x.AddSheet("Kompetensplan")
            .Columns(16, 30, 13, 11, 10, 13, 7, 7, 20, 44, 12, 11, 34, 34);
        s.Row(1, new XCell(title, XStyle.Title)).Height(1, 22);
        var facts = new List<string>();
        if (resource.Team?.Name is { } team) facts.Add($"Team: {team}");
        facts.Add($"Status: {CompetencyPlans.StatusLabel(plan.Status)}");
        if (plan.SubmittedAt is { } sub) facts.Add($"Inlämnad {sub.ToLocalTime():yyyy-MM-dd}");
        if (plan.ReviewedAt is { } rev) facts.Add($"Avstämd {rev.ToLocalTime():yyyy-MM-dd}");
        facts.Add($"Sista dag {period.DueOn:yyyy-MM-dd}");
        s.Row(2, new XCell(string.Join(" · ", facts), XStyle.Muted));
        s.Row(3, new XCell($"Bara för {resource.Name}, utbildningssamordnare och admin.", XStyle.Muted));

        const int headerRow = 5;
        s.Row(headerRow, Headers.Select(h => new XCell(h, XStyle.Header)).ToArray()).Height(headerRow, 30);
        var row = headerRow + 1;
        var rows = plan.Rows.OrderBy(r => r.SortOrder).ToList();
        foreach (var group in rows.GroupBy(r => r.Group, (k, g) => (Group: k, Rows: g.ToList())))
        {
            var first = row;
            foreach (var r in group.Rows)
            {
                var priority = r.NodeId is { } n && byId.TryGetValue(n, out var node) ? node.Priority : null;
                var move = CompetencyPlans.IsMove(r.Current, r.Target);
                s.Row(row,
                    new XCell(group.Group, XStyle.Group),
                    new XCell(r.Title, XStyle.Wrap),
                    new XCell(priority is null ? null : Competency.PriorityLabel(priority), PriorityStyle(priority)),
                    new XCell(CompetencyPlans.ExpectedLevel(priority), XStyle.Number),
                    new XCell(r.PreviousTarget, XStyle.Number),
                    new XCell(CompetencyPlans.Result(r.PreviousCurrent, r.PreviousTarget, r.Current), XStyle.Text),
                    Level(r.Current, false),
                    Level(r.Target, move),
                    new XCell(CompetencyPlans.Change(r.Current, r.Target), XStyle.Text),
                    new XCell(r.HowText, XStyle.Wrap),
                    move && r.FollowUpOn is { } f ? new XCell(f, XStyle.Date) : new XCell(null, XStyle.Text),
                    new XCell(move ? CompetencyPlans.MoveStatusLabel(r.MoveStatus) : null, XStyle.Text),
                    new XCell(r.Current is { } c ? $"{c} {levels[c]}" : null, XStyle.Wrap),
                    new XCell(r.Target is { } t ? $"{t} {levels[t]}" : null, XStyle.Wrap));
                row++;
            }
            s.Merge(first, 1, row - 1, 1);
        }
        var last = Math.Max(row - 1, headerRow);
        if (rows.Count == 0) s.Row(row++, new XCell("Planen har inga rader än.", XStyle.Muted));
        row++;
        var moves = CompetencyPlans.Moves(rows);
        s.Row(row, new XCell($"Förflyttningar: {moves} · rekommenderat 1–{period.RecommendedMoves}", XStyle.Bold));
        s.Row(row + 1, new XCell("Nu och Mål: 0 = ingen erfarenhet … 5 = expert. Se fliken Nivåskala.", XStyle.Footnote));
        s.Freeze(headerRow, 2).Filter(headerRow, 1, last, Headers.Length)
            .Print(landscape: true, titleRow: headerRow, footer: title);

        // ---------------- Önskemål ----------------
        var w = x.AddSheet("Önskemål").Columns(34, 60, 50);
        w.Row(1, new XCell($"Önskemål – {resource.Name}", XStyle.Title)).Height(1, 22);
        w.Row(2, new XCell("Syns för personen, planerare, utbildningssamordnare och admin.", XStyle.Muted));
        w.Row(4, new XCell("Fråga", XStyle.Header), new XCell("Svar", XStyle.Header), new XCell("Kommentar", XStyle.Header));
        var wr = 5;
        void Line(string q, string? a, string? comment = null) =>
            w.Row(wr++, new XCell(q, XStyle.Group), new XCell(a, XStyle.Wrap), new XCell(comment, XStyle.Wrap));
        Line("Nu (6 månader)", plan.GoalNow);
        Line("Imorgon (1–2 år)", plan.GoalTomorrow);
        Line("Framtid (5–10 år)", plan.GoalFuture);
        Line("Roll jag vill utvecklas mot", plan.TargetRole);
        var comments = CompetencyPlans.ReadComments(plan.WishComments);
        foreach (var kind in Enum.GetValues<CompetencyWishKind>())
        {
            var tags = plan.Wishes.Where(x2 => x2.Kind == kind).OrderBy(x2 => x2.SortOrder)
                .Select(x2 => x2.StillRelevant == false ? $"{x2.Text} (inte längre aktuellt)" : x2.Text);
            var answer = string.Join(", ", tags);
            if (kind == CompetencyWishKind.HallaKurs)
            {
                var willing = CompetencyPlans.TeachLabel(plan.TeachWillingness);
                Line("Kan du tänka dig att hålla kurser?", string.Join(" – ", new[] { willing, answer }.Where(a => a.Length > 0)),
                    plan.TeachComment);
            }
            else Line(CompetencyPlans.WishKindLabel(kind), answer, comments.GetValueOrDefault(kind.ToString()));
        }
        w.Freeze(4, 0).Print(landscape: false, titleRow: 4, footer: title);

        // ---------------- Uppföljning ----------------
        var u = x.AddSheet("Uppföljning").Columns(30, 12, 22, 60, 14);
        u.Row(1, new XCell($"Uppföljning – {resource.Name}", XStyle.Title)).Height(1, 22);
        u.Row(3, new[] { "Nyckelkompetens", "Datum", "Vem", "Text", "Status efter" }.Select(h => new XCell(h, XStyle.Header)).ToArray());
        var ur = 4;
        foreach (var r in rows)
            foreach (var f in r.FollowUps.OrderBy(f => f.Date).ThenBy(f => f.Id))
                u.Row(ur++, new XCell(r.Title, XStyle.Wrap), new XCell(f.Date, XStyle.Date), new XCell(f.AuthorName, XStyle.Text),
                    new XCell(f.Text, XStyle.Wrap), new XCell(CompetencyPlans.MoveStatusLabel(f.StatusAfter), XStyle.Text));
        if (ur == 4) u.Row(ur++, new XCell("Inga uppföljningar än.", XStyle.Muted));
        else u.Filter(3, 1, ur - 1, 5);
        u.Freeze(3, 0).Print(landscape: false, titleRow: 3, footer: title);

        // ---------------- Avstämning ----------------
        var a = x.AddSheet("Avstämning").Columns(24, 90);
        a.Row(1, new XCell($"Avstämning – {resource.Name}", XStyle.Title)).Height(1, 22);
        a.Row(3, new XCell("Status", XStyle.Group), new XCell(CompetencyPlans.StatusLabel(plan.Status), XStyle.Text));
        a.Row(4, new XCell("Avstämd", XStyle.Group),
            plan.ReviewedAt is { } ra ? new XCell(DateOnly.FromDateTime(ra.ToLocalTime()), XStyle.Date) : new XCell(null, XStyle.Text));
        a.Row(5, new XCell("Av", XStyle.Group), new XCell(plan.ReviewedBy, XStyle.Text));
        a.Row(6, new XCell("Anteckningar", XStyle.Group), new XCell(RichText.ToPlainText(plan.ReviewNotesHtml), XStyle.Wrap));
        a.Print(landscape: false, footer: title);

        // ---------------- Nivåskala ----------------
        var n2 = x.AddSheet("Nivåskala").Columns(14, 70);
        n2.Row(1, new XCell("Nivåskala", XStyle.Title)).Height(1, 22);
        n2.Row(3, new XCell("Nivå", XStyle.Header), new XCell("Text", XStyle.Header));
        for (var i = 0; i < levels.Count; i++) n2.Row(4 + i, Level(i, false), new XCell(levels[i], XStyle.Wrap));
        var pr = 4 + levels.Count + 1;
        n2.Row(pr++, new XCell("Vår prioritet", XStyle.Header), new XCell("Förväntad nivå", XStyle.Header));
        foreach (var p in new[] { CompetencyPriority.Hog, CompetencyPriority.Medel, CompetencyPriority.Lag, CompetencyPriority.Ingen })
            n2.Row(pr++, new XCell(Competency.PriorityLabel(p), PriorityStyle(p)), new XCell(CompetencyPlans.ExpectedLevel(p), XStyle.Text));
        pr++;
        n2.Row(pr++, new XCell("Mål − Nu", XStyle.Header), new XCell("Förändring", XStyle.Header));
        foreach (var (d, label) in new[] { (0, "Ingen förändring"), (1, "Liten ökad kunskap"), (2, "Medel ökad kunskap"),
                     (3, "Stor ökad kunskap (3 eller fler)"), (-1, "Liten nedtrappning"), (-2, "Medel nedtrappning"),
                     (-3, "Stor nedtrappning (3 eller fler)") })
            n2.Row(pr++, new XCell(d, XStyle.Number), new XCell(label, XStyle.Text));
        n2.Print(landscape: false, footer: title);

        // ---------------- Mina anteckningar ----------------
        if (notes is not null)
        {
            var m = x.AddSheet("Mina anteckningar").Columns(12, 30, 80);
            m.Row(1, new XCell($"Mina anteckningar – {resource.Name}", XStyle.Title)).Height(1, 22);
            m.Row(2, new XCell("Bara du ser dessa i appen. Tänk på vem du delar filen med.", XStyle.Muted));
            m.Row(4, new XCell("Datum", XStyle.Header), new XCell("Förflyttning", XStyle.Header), new XCell("Text", XStyle.Header));
            var mr = 5;
            foreach (var note in notes)
                m.Row(mr++, new XCell(DateOnly.FromDateTime(note.CreatedAt.ToLocalTime()), XStyle.Date),
                    new XCell(note.Row?.Title, XStyle.Wrap), new XCell(note.Text, XStyle.Wrap));
            if (notes.Count == 0) m.Row(mr, new XCell("Inga anteckningar.", XStyle.Muted));
            m.Freeze(4, 0).Print(landscape: false, titleRow: 4, footer: title);
        }

        return x.Save();
    }

    internal static XCell Level(int? level, bool bold) => level is { } l and >= 0 and <= 5
        ? new XCell(l, (bold ? XStyle.Level0Bold : XStyle.Level0) + l)
        : new XCell(null, XStyle.Number);

    internal static XStyle PriorityStyle(CompetencyPriority? p) => p switch
    {
        CompetencyPriority.Hog => XStyle.PriorityHog,
        CompetencyPriority.Medel => XStyle.PriorityMedel,
        CompetencyPriority.Lag => XStyle.PriorityLag,
        CompetencyPriority.Ingen => XStyle.PriorityIngen,
        _ => XStyle.Text,
    };
}
