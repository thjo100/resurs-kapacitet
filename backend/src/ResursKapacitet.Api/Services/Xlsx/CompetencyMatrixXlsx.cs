using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services.Xlsx;

/// <summary>
/// Kompetensmatrisen för en planperiod som Excel-fil (v1.21), bara för utbildningssamordnare och admin. Flikarna är
/// Sammanfattning, Matris (personer × nyckelkompetenser, "3 → 4" färgad efter Nu), Planer (en rad per person och rad,
/// med filter för pivottabeller) och Uppföljningar (alla förflyttningar med datum).
/// </summary>
public static class CompetencyMatrixXlsx
{
    private static readonly Dictionary<string, string> StatusLabels = new()
    {
        ["EjPaborjad"] = "Ej påbörjad", ["Utkast"] = "Utkast", ["Inlamnad"] = "Inlämnad", ["Avstamd"] = "Avstämd",
    };

    public static string FileName(CompetencyInsights.Data d, string? team) =>
        $"Kompetensmatris {d.Period?.Name ?? ""}{(team is null ? "" : $" – {team}")}".Trim() + ".xlsx";

    public static byte[] Build(CompetencyInsights.Data d, string? team)
    {
        var overview = CompetencyInsights.Overview(d);
        var matrix = CompetencyInsights.Matrix(d);
        var levels = Competency.Levels(d.Settings);
        var period = d.Period;
        var title = $"Kompetensmatris – {period?.Name ?? "ingen planperiod"}{(team is null ? "" : $" – {team}")}";
        var x = new XlsxWriter();

        // ---------------- Sammanfattning ----------------
        var s = x.AddSheet("Sammanfattning").Columns(30, 14, 14, 14, 14, 14);
        s.Row(1, new XCell(title, XStyle.Title)).Height(1, 22);
        s.Row(2, new XCell("Bara för utbildningssamordnare och admin. Innehåller personers självskattningar.", XStyle.Muted));
        var row = 4;
        if (overview.Status is { } st && period is not null)
        {
            s.Row(row++, new XCell($"{period.Name}: {period.OpensOn:yyyy-MM-dd} – {period.DueOn:yyyy-MM-dd}", XStyle.Bold));
            s.Row(row++, new XCell("Team", XStyle.Header), new XCell("Personer", XStyle.Header), new XCell("Ej påbörjad", XStyle.Header),
                new XCell("Utkast", XStyle.Header), new XCell("Inlämnad", XStyle.Header), new XCell("Avstämd", XStyle.Header));
            foreach (var t in st.Teams.Append(new TeamStatusDto(null, "Alla", st.Total, st.NotStarted, st.Draft, st.Submitted, st.Reviewed)))
                s.Row(row++, new XCell(t.Name, t.Name == "Alla" ? XStyle.Bold : XStyle.Text), new XCell(t.Total, XStyle.Number),
                    new XCell(t.NotStarted, XStyle.Number), new XCell(t.Draft, XStyle.Number), new XCell(t.Submitted, XStyle.Number),
                    new XCell(t.Reviewed, XStyle.Number));
            row++;
        }

        s.Row(row++, new XCell("Sårbarheter", XStyle.Bold));
        s.Row(row++, new XCell($"Prioritet Hög eller Medel där högst en person har nivå {CompetencyInsights.Strong} eller mer.", XStyle.Footnote));
        if (overview.Vulnerabilities.Count == 0) s.Row(row++, new XCell("Inga.", XStyle.Muted));
        foreach (var v in overview.Vulnerabilities)
            s.Row(row++, new XCell(v.Title, XStyle.Text), new XCell(Competency.PriorityLabel(v.Priority), CompetencyPlanXlsx.PriorityStyle(v.Priority)),
                new XCell(VulnerabilityText(v), XStyle.Text));
        row++;

        s.Row(row++, new XCell("Flera vill samma", XStyle.Bold));
        s.Row(row++, new XCell($"Områden där minst {overview.Threshold} vill höja sig.", XStyle.Footnote));
        if (overview.Candidates.Count == 0) s.Row(row++, new XCell("Inga.", XStyle.Muted));
        foreach (var c in overview.Candidates)
            s.Row(row++, new XCell(c.Title, XStyle.Text), new XCell(c.People.Count, XStyle.Number),
                new XCell(string.Join(", ", c.People.Select(p => $"{p.Name} {p.Current}→{p.Target}")), XStyle.Text),
                new XCell(c.Teachers.Count == 0 ? null : "Kan hålla kurs: " + string.Join(", ", c.Teachers.Select(t => t.Name)), XStyle.Text));
        foreach (var o in overview.OtherRoles)
            s.Row(row++, new XCell($"{o.People.Count} vill mot rollen {o.Title}", XStyle.Text), new XCell(o.People.Count, XStyle.Number),
                new XCell(string.Join(", ", o.People.Select(p => p.Name)), XStyle.Text));
        row++;

        s.Row(row++, new XCell("Hinder", XStyle.Bold));
        if (overview.Hindrances.Count == 0) s.Row(row++, new XCell("Inga.", XStyle.Muted));
        foreach (var h in overview.Hindrances)
            s.Row(row++, new XCell(h.Label, XStyle.Text), new XCell(h.Count, XStyle.Number),
                new XCell(string.Join(", ", h.Items.Select(i => $"{i.Name} ({i.Title})")), XStyle.Text));
        s.Print(landscape: true, footer: title);

        // ---------------- Matris ----------------
        var m = x.AddSheet("Matris").Columns([24, 14, 12, .. matrix.Columns.Select(_ => 11.0)]);
        m.Row(1, new XCell(title, XStyle.Title)).Height(1, 22);
        m.Row(2, new XCell("Cellen visar Nu → Mål och är färgad efter Nu.", XStyle.Muted));
        const int head = 4;
        m.Row(head - 1, [new XCell(null), new XCell(null), new XCell(null),
            .. matrix.Columns.Select(c => new XCell(c.CompetencyType ?? c.Tree, XStyle.Muted))]);
        m.Row(head, [new XCell("Person", XStyle.Header), new XCell("Team", XStyle.Header), new XCell("Status", XStyle.Header),
            .. matrix.Columns.Select(c => new XCell(c.Title, XStyle.Header))]).Height(head, 45);
        row = head + 1;
        foreach (var r in matrix.Rows)
        {
            m.Row(row, [new XCell(r.Name, XStyle.Text), new XCell(r.TeamName, XStyle.Text),
                new XCell(StatusLabels.GetValueOrDefault(r.Status, r.Status), XStyle.Text),
                .. matrix.Columns.Select(c => Cell(r.Cells.GetValueOrDefault(c.NodeId)))]);
            row++;
        }
        var lastPerson = Math.Max(row - 1, head);
        if (matrix.Rows.Count == 0) m.Row(row++, new XCell("Inga personer i planperioden.", XStyle.Muted));
        row++;
        m.Row(row++, [new XCell($"Nivå {CompetencyInsights.Strong} eller mer", XStyle.Bold), new XCell(null), new XCell(null),
            .. matrix.Columns.Select(c => new XCell(c.AtLeast4, XStyle.Number))]);
        m.Row(row++, [new XCell("Förväntad nivå", XStyle.Bold), new XCell(null), new XCell(null),
            .. matrix.Columns.Select(c => new XCell(c.ExpectedLevel, XStyle.Number))]);
        m.Row(row++, [new XCell("Svar", XStyle.Bold), new XCell(null), new XCell(null),
            .. matrix.Columns.Select(c => new XCell(c.Answers, XStyle.Number))]);
        m.Freeze(head, 1).Filter(head, 1, lastPerson, 3 + matrix.Columns.Count).Print(landscape: true, titleRow: head, footer: title);

        // ---------------- Planer ----------------
        string[] headers =
        [
            "Person", "Team", "Status", "Träd", "Grupp", "Rad", "Typ av rad", "Prioritet", "Förväntad nivå", "Förra målet", "Resultat",
            "Nu", "Mål", "Förändring", "Förflyttning", "Hur når jag dit?", "Uppföljning", "Status förflyttning", "Hinder",
            "Om hindret", "Nivå nu", "Nivå mål",
        ];
        var p = x.AddSheet("Planer").Columns(22, 14, 12, 16, 18, 26, 12, 10, 10, 10, 12, 6, 6, 18, 11, 40, 12, 14, 16, 30, 30, 30);
        p.Row(1, headers.Select(h => new XCell(h, XStyle.Header)).ToArray()).Height(1, 30);
        row = 2;
        foreach (var plan in d.Plans.OrderBy(pl => d.Resources[pl.ResourceId].Team?.Name ?? "￿", ApplicationViews.Swedish)
                     .ThenBy(pl => d.Resources[pl.ResourceId].Name, ApplicationViews.Swedish))
        {
            var res = d.Resources[plan.ResourceId];
            foreach (var r in plan.Rows.OrderBy(r => r.SortOrder))
            {
                var node = r.NodeId is { } nid ? d.NodeById.GetValueOrDefault(nid) : null;
                var tree = node is null ? null : d.NodeById.GetValueOrDefault(Competency.RootOf(d.NodeById, node.Id))?.Title;
                var move = CompetencyPlans.IsMove(r.Current, r.Target);
                p.Row(row++,
                    new XCell(res.Name, XStyle.Text), new XCell(res.Team?.Name, XStyle.Text),
                    new XCell(StatusLabels[CompetencyInsights.Status(plan)], XStyle.Text), new XCell(tree, XStyle.Text),
                    new XCell(r.Group, XStyle.Text), new XCell(r.Title, XStyle.Text),
                    new XCell(r.Kind switch { CompetencyRowKind.Egen => "Egen", CompetencyRowKind.AnnanRoll => "Annan roll", _ => "Träd" }, XStyle.Text),
                    new XCell(node?.Priority is null ? null : Competency.PriorityLabel(node.Priority), XStyle.Text),
                    new XCell(CompetencyPlans.ExpectedLevel(node?.Priority), XStyle.Text),
                    new XCell(r.PreviousTarget, XStyle.Number),
                    new XCell(CompetencyPlans.Result(r.PreviousCurrent, r.PreviousTarget, r.Current), XStyle.Text),
                    new XCell(r.Current, XStyle.Number), new XCell(r.Target, XStyle.Number),
                    new XCell(CompetencyPlans.Change(r.Current, r.Target), XStyle.Text),
                    new XCell(move ? "Ja" : "Nej", XStyle.Text),
                    new XCell(r.HowText, XStyle.Text),
                    move && r.FollowUpOn is { } f ? new XCell(f, XStyle.Date) : new XCell(null, XStyle.Text),
                    new XCell(move ? CompetencyPlans.MoveStatusLabel(r.MoveStatus) : null, XStyle.Text),
                    new XCell(r.Hindrance is null ? null : CompetencyPlans.HindranceLabel(r.Hindrance), XStyle.Text),
                    new XCell(r.HindranceText, XStyle.Text),
                    new XCell(r.Current is { } c ? levels[c] : null, XStyle.Text),
                    new XCell(r.Target is { } t ? levels[t] : null, XStyle.Text));
            }
        }
        p.Freeze(1, 1).Filter(1, 1, Math.Max(row - 1, 1), headers.Length).Print(landscape: true, titleRow: 1, footer: title);

        // ---------------- Uppföljningar ----------------
        var u = x.AddSheet("Uppföljningar").Columns(12, 22, 14, 26, 6, 6, 14, 40, 14, 10);
        u.Row(1, new XCell("Uppföljning", XStyle.Header), new XCell("Person", XStyle.Header), new XCell("Team", XStyle.Header),
            new XCell("Rad", XStyle.Header), new XCell("Nu", XStyle.Header), new XCell("Mål", XStyle.Header),
            new XCell("Status", XStyle.Header), new XCell("Hur når jag dit?", XStyle.Header),
            new XCell("Senast uppföljd", XStyle.Header), new XCell("Antal", XStyle.Header)).Height(1, 30);
        row = 2;
        var moves = d.Plans.SelectMany(pl => pl.Rows.Where(r => CompetencyPlans.IsMove(r.Current, r.Target) && r.FollowUpOn is not null)
                .Select(r => (Resource: d.Resources[pl.ResourceId], Row: r)))
            .OrderBy(xr => xr.Row.FollowUpOn).ThenBy(xr => xr.Resource.Name, ApplicationViews.Swedish);
        foreach (var (res, r) in moves)
            u.Row(row++, new XCell(r.FollowUpOn, XStyle.Date), new XCell(res.Name, XStyle.Text), new XCell(res.Team?.Name, XStyle.Text),
                new XCell(r.Title, XStyle.Text), new XCell(r.Current, XStyle.Number), new XCell(r.Target, XStyle.Number),
                new XCell(CompetencyPlans.MoveStatusLabel(r.MoveStatus), XStyle.Text), new XCell(r.HowText, XStyle.Wrap),
                r.FollowUps.Count == 0 ? new XCell(null, XStyle.Text) : new XCell(r.FollowUps.Max(f => f.Date), XStyle.Date),
                new XCell(r.FollowUps.Count, XStyle.Number));
        if (row == 2) u.Row(row++, new XCell("Inga förflyttningar med uppföljningsdatum.", XStyle.Muted));
        u.Freeze(1, 0).Filter(1, 1, Math.Max(row - 1, 1), 10).Print(landscape: true, titleRow: 1, footer: title);

        return x.Save();
    }

    /// <summary>"3 → 4" färgad efter Nu, eller bara "3".</summary>
    private static XCell Cell(MatrixCellDto? c)
    {
        if (c is null || (c.Current is null && c.Target is null)) return new XCell(null, XStyle.Text);
        var text = c.Current is { } cur && c.Target is { } t && t != cur ? $"{cur} → {t}" : $"{c.Current ?? c.Target}";
        return c.Current is { } l and >= 0 and <= 5 ? new XCell(text, XStyle.Level0 + l) : new XCell(text, XStyle.Text);
    }

    /// <summary>T.ex. "Bara Erik på 4 eller mer, och Erik vill trappa ned".</summary>
    public static string VulnerabilityText(VulnerabilityDto v)
    {
        string Names(List<LevelPersonDto> l) => l.Count == 0 ? "ingen" : string.Join(" och ", l.Select(p => p.Name));
        var now = v.Now.Count == 0 ? $"Ingen på {CompetencyInsights.Strong} eller mer" : $"Bara {Names(v.Now)} på {CompetencyInsights.Strong} eller mer";
        if (v.Leaving.Count > 0) return $"{now}, och {Names(v.Leaving)} vill trappa ned";
        if (v.After.Count != v.Now.Count) return $"{now}, efter förflyttningarna {v.After.Count}";
        return now;
    }
}
