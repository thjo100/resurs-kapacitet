using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services.Xlsx;

/// <summary>
/// Medarbetarsamtalet som Excel-fil (v1.28): flikarna Samtal, Uppdrag, Åtgärder, Kompetensplan och Önskemål.
/// Mående och mjuka värden är med bara om personen väljer det (beslut 7a), eftersom en fil kan skickas vidare.
/// </summary>
public static class ConversationXlsx
{
    public const string ContentType = CompetencyPlanXlsx.ContentType;

    private static readonly HashSet<string> Sensitive = [Conversations.MoodGroup, "Mjuka värden"];

    public static byte[] Build(ConversationDto c, bool includeMood)
    {
        var x = new XlsxWriter();
        var title = $"{c.Period.Name} – {c.ResourceName}";
        var footer = $"{title} · kontrollsumma {c.ChecksumShort ?? "–"}";

        // ---------------- Samtal ----------------
        var s = x.AddSheet("Samtal").Columns(22, 44, 10, 60);
        s.Row(1, new XCell(title, XStyle.Title)).Height(1, 22);
        s.Row(2, new XCell($"Medarbetare: {c.EmployeeName} · Chef: {c.ManagerName} · Status: {c.StatusLabel}", XStyle.Muted));
        s.Row(3, new XCell($"Bara för {c.EmployeeName} och {c.ManagerName}. Kontrollsumma {c.ChecksumShort ?? "–"}.", XStyle.Muted));
        s.Row(5, new XCell("Grupp", XStyle.Header), new XCell("Fråga", XStyle.Header), new XCell("Värde", XStyle.Header),
            new XCell("Svar", XStyle.Header));
        var row = 6;
        foreach (var q in c.Questions.Where(q => q.Kind is ConversationQuestionKind.Text or ConversationQuestionKind.Skala
                     or ConversationQuestionKind.Val or ConversationQuestionKind.Checklista))
        {
            if (!includeMood && Sensitive.Contains(q.Group)) continue;
            foreach (var a in c.Answers.Where(a => a.QuestionId == q.Id))
            {
                object? value = q.Kind switch
                {
                    ConversationQuestionKind.Val when a.Value is { } v && v < q.Options.Count => q.Options[v],
                    ConversationQuestionKind.Checklista => a.Value == 1 ? "Klart" : "Inte klart",
                    _ => a.Value,
                };
                s.Row(row++, new XCell(q.Group, XStyle.Group), new XCell($"{q.Text} ({(a.Author == ConversationAuthor.Chef ? "chefen" : "medarbetaren")})", XStyle.Wrap),
                    new XCell(value, value is int ? XStyle.Number : XStyle.Text), new XCell(a.Text, XStyle.Wrap));
            }
        }
        if (c.JointNotes is { } notes)
        {
            row++;
            s.Row(row++, new XCell("Gemensamma anteckningar", XStyle.Bold));
            s.Row(row, new XCell(notes, XStyle.Wrap));
            s.Merge(row, 1, row, 4);
        }
        s.Print(landscape: false, footer: footer);

        // ---------------- Uppdrag ----------------
        var u = x.AddSheet("Uppdrag").Columns(40, 26, 12, 10, 10, 10, 10, 50);
        u.Row(1, new XCell($"Uppdrag och projekt {c.Underlag?.Year}", XStyle.Title));
        u.Row(3, new[] { "Uppdrag", "Objekt", "Typ", "Timmar", "Från", "Till", "Hur gick det?", "Det här vill jag lyfta" }
            .Select(h => new XCell(h, XStyle.Header)).ToArray());
        row = 4;
        foreach (var a in c.Underlag?.Assignments ?? [])
        {
            var r = c.Ratings.FirstOrDefault(r => r.AssignmentId == a.AssignmentId);
            u.Row(row++, new XCell(a.Name, XStyle.Wrap), a.ObjectName, a.ObjectType, new XCell(a.Hours, XStyle.Number), a.FirstMonth,
                a.LastMonth, new XCell(r?.Rating, XStyle.Number), new XCell(r?.Comment, XStyle.Wrap));
        }
        foreach (var r in c.Ratings.Where(r => r.AssignmentId is null))
            u.Row(row++, new XCell(r.Title, XStyle.Wrap), "Egen rad", null, null, null, null, new XCell(r.Rating, XStyle.Number),
                new XCell(r.Comment, XStyle.Wrap));
        u.Print(landscape: true, titleRow: 3, footer: footer);

        // ---------------- Åtgärder ----------------
        var t = x.AddSheet("Åtgärder").Columns(60, 14, 12, 12, 20);
        t.Row(1, new XCell("Överenskommelser", XStyle.Title));
        t.Row(3, new[] { "Åtgärd", "Ansvarig", "Datum", "Status", "Område" }.Select(h => new XCell(h, XStyle.Header)).ToArray());
        row = 4;
        foreach (var a in c.Actions)
            t.Row(row++, new XCell(a.Text + (a.ChangedAfterAgreement ? " (ändrad efter överenskommelsen)" : ""), XStyle.Wrap), a.Owner,
                a.DueOn is { } d ? new XCell(d, XStyle.Date) : new XCell(null), a.StatusLabel, a.Topic);
        t.Print(landscape: false, titleRow: 3, footer: footer);

        // ---------------- Kompetensplan ----------------
        var k = x.AddSheet("Kompetensplan").Columns(36, 8, 8, 44, 12, 14, 16);
        var plan = c.Underlag?.PlanCurrent;
        k.Row(1, new XCell(plan is null ? "Ingen kompetensplan" : $"{plan.PeriodName} ({plan.Status})", XStyle.Title));
        k.Row(3, new[] { "Område", "Nu", "Mål", "Hur", "Uppföljning", "Status", "Förra målet" }.Select(h => new XCell(h, XStyle.Header)).ToArray());
        row = 4;
        foreach (var m in plan?.Moves ?? [])
            k.Row(row++, new XCell(m.Title, XStyle.Wrap), new XCell(m.Current, XStyle.Number), new XCell(m.Target, XStyle.Number),
                new XCell(m.How, XStyle.Wrap), m.FollowUpOn is { } f ? new XCell(f, XStyle.Date) : new XCell(null), m.Status, m.PreviousResult);
        k.Print(landscape: true, titleRow: 3, footer: footer);

        // ---------------- Önskemål ----------------
        var w = x.AddSheet("Önskemål").Columns(22, 40, 40);
        w.Row(1, new XCell("Vilja och önskemål", XStyle.Title));
        w.Row(3, new[] { "Önskemål", "Vad", "Mot planerade uppdrag" }.Select(h => new XCell(h, XStyle.Header)).ToArray());
        row = 4;
        foreach (var sgn in c.Underlag?.WishSignals ?? [])
            w.Row(row++, sgn.Kind, new XCell(sgn.Text, XStyle.Wrap), new XCell(sgn.Signal, XStyle.Wrap));
        foreach (var wish in (c.Underlag?.Wishes ?? []).Where(wi => !(c.Underlag?.WishSignals ?? []).Any(sg => sg.Text == wi.Text)))
            w.Row(row++, wish.Kind, new XCell(wish.Text, XStyle.Wrap), null);
        w.Print(landscape: false, titleRow: 3, footer: footer);

        return x.Save();
    }
}
