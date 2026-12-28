using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// En sak som behöver gå till någon annan när personen slutar. Id är uppdragsraden, objektet, fokusområdet, uppdraget,
/// kontaktraden, teamet eller medarbetaren beroende på Kind. Action: Person, PersonEllerTom, Chef eller null (bara information,
/// görs via Link). Blocking = räknas som kvar att lämna över.
/// </summary>
public record HandoverDto(string Kind, string Label, int? Id, string Name, string? Detail, string? Action, bool Blocking, string? Link,
    int? Hours = null);

/// <summary>Det som personen ansvarar för i PULS när hen slutar (v1.39). Räknas fram varje gång, inget sparas.</summary>
public static class Handovers
{
    public const string Hours = "timmar", Object = "objekt", Focus = "fokusomrade", Assignment = "uppdrag", Contact = "kontakt",
        Team = "team", Manager = "chef", Notes = "info", Approvals = "godkannande", Absence = "franvaro", Course = "kurs";

    /// <summary>Månaderna efter månaden med sista dagen. Den sista månaden räknas ner av kapaciteten i sig.</summary>
    public static bool IsAfter(int year, int month, DateOnly lastDay) => year > lastDay.Year || (year == lastDay.Year && month > lastDay.Month);

    public static async Task<List<HandoverDto>> FindAsync(AppDbContext db, Checklist c, Resource r, Onboarding.Context ctx,
        CancellationToken ct = default)
    {
        var list = new List<HandoverDto>();
        var last = c.Date;
        var key = Contacts.Key(r.Name);
        var userIds = await db.Users.AsNoTracking().Where(u => u.ResourceId == r.Id).Select(u => u.Id).ToListAsync(ct);

        var months = await db.AllocationMonths.AsNoTracking()
            .Where(m => m.Allocation!.ResourceId == r.Id && m.Hours > 0 && m.Year >= last.Year)
            .Select(m => new { m.AllocationId, m.Year, m.Month, m.Hours, m.Allocation!.Assignment!.Name, m.Allocation.AssignmentId }).ToListAsync(ct);
        foreach (var g in months.Where(m => IsAfter(m.Year, m.Month, last)).GroupBy(m => m.AllocationId).OrderByDescending(g => g.Sum(x => x.Hours)))
            list.Add(new HandoverDto(Hours, "Timmar efter sista dagen", g.Key, g.First().Name,
                string.Join(", ", g.OrderBy(x => x.Year).ThenBy(x => x.Month)
                    .Select(x => $"{ChangeLog.MonthNames[x.Month - 1].ToLowerInvariant()}{(x.Year == last.Year ? "" : $" {x.Year}")} {x.Hours} h")),
                "PersonEllerTom", true, $"/uppdrag/{g.First().AssignmentId}", g.Sum(x => x.Hours)));

        foreach (var o in await db.Objects.AsNoTracking().Where(o => o.ResponsibleResourceId == r.Id && o.IsActive).OrderBy(o => o.Name).ToListAsync(ct))
            list.Add(new HandoverDto(Object, "Ansvarig för objekt", o.Id, o.Name, null, "Person", true, $"/uppdrag?q={Uri.EscapeDataString(o.Name)}"));

        foreach (var f in await db.ResourceFocusAreas.AsNoTracking().Where(l => l.ResourceId == r.Id && l.IsResponsible && l.FocusArea!.IsActive)
                     .Select(l => new { l.FocusAreaId, l.FocusArea!.Name, l.FocusArea.Slug }).ToListAsync(ct))
            list.Add(new HandoverDto(Focus, "Ansvarig för fokusområde", f.FocusAreaId, f.Name, null, "Person", true, $"/utvecklare?fokus={f.Slug}"));

        // Ansvariga på uppdrag och kontaktpersoner sparas som namn, så de visas för kontroll innan något byts.
        foreach (var a in (await db.Assignments.AsNoTracking().Where(a => a.Responsible != null && a.Status != AssignmentStatus.Klar)
                     .Select(a => new { a.Id, a.Name, a.Responsible }).ToListAsync(ct)).Where(a => Contacts.Key(a.Responsible) == key))
            list.Add(new HandoverDto(Assignment, "Ansvarig på uppdrag", a.Id, a.Name, null, "Person", true, $"/uppdrag/{a.Id}"));

        foreach (var a in (await db.ApplicationContacts.AsNoTracking().Where(a => a.Application!.IsActive)
                     .Select(a => new { a.Id, a.Name, a.Role, App = a.Application!.Name, a.Application.Slug }).ToListAsync(ct))
                 .Where(a => Contacts.Key(a.Name) == key))
            list.Add(new HandoverDto(Contact, "Kontaktperson", a.Id, a.App, a.Role, "Person", true, $"/applikationer/{a.Slug}"));

        foreach (var t in (await db.Teams.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(ct))
                 .Where(t => Contacts.Key(t.Lead) == key || (t.LeadUserId is { } l && userIds.Contains(l))))
            list.Add(new HandoverDto(Team, "Teamledare", t.Id, t.Name, "Namnet och kontot byts", "Person", true, $"/team/{t.Slug}"));

        foreach (var e in await db.Resources.AsNoTracking()
                     .Where(x => x.ManagerUserId != null && userIds.Contains(x.ManagerUserId.Value) && x.IsActive && (x.EndDate == null || x.EndDate >= ctx.Today))
                     .OrderBy(x => x.Name).ToListAsync(ct))
            list.Add(new HandoverDto(Manager, "Chef för", e.Id, e.Name, "Medarbetaren godkänner den nya chefen för ett pågående samtal", "Chef", true, $"/person/{e.Slug}"));

        foreach (var n in await db.ManagerNotes.AsNoTracking().Where(n => userIds.Contains(n.AuthorUserId) && n.EndDate >= ctx.Today)
                     .OrderBy(n => n.StartDate).ToListAsync(ct))
            list.Add(new HandoverDto(Notes, "Info till medarbetarna", null, n.Title,
                $"Visas till {n.EndDate:yyyy-MM-dd}. Den nya chefen behöver skriva den på nytt.", null, false, null));

        var waiting = await db.Absences.AsNoTracking().Include(a => a.Resource).Where(a => a.Status == AbsenceStatus.Vantar && a.ResourceId != r.Id).ToListAsync(ct);
        var approve = 0;
        foreach (var a in waiting)
        {
            var ap = await Absences.ApproversAsync(db, a.Resource!, a, ct);
            if ((ap.LeadRequired && ap.LeadUserId is { } l && userIds.Contains(l)) || (ap.ManagerRequired && ap.ManagerUserId is { } m && userIds.Contains(m))) approve++;
        }
        if (approve > 0)
            list.Add(new HandoverDto(Approvals, "Frånvaro att godkänna", null, approve == 1 ? "1 väntar" : $"{approve} väntar",
                "Godkänns före sista dagen, eller av den nya teamledaren eller chefen", null, true, "/franvaro"));

        // Bara Ledig, aldrig typen.
        foreach (var a in await db.Absences.AsNoTracking().Where(a => a.ResourceId == r.Id && a.EndDate > last && a.Status != AbsenceStatus.InteGodkand).ToListAsync(ct))
            list.Add(new HandoverDto(Absence, "Egen frånvaro efter sista dagen", null, $"Ledig {Absences.Period(a.StartDate, a.EndDate)}", null, null, false, "/franvaro"));

        var from = last.ToDateTime(TimeOnly.MaxValue);
        foreach (var x in await db.Courses.AsNoTracking().Where(x => x.TeacherResourceId == r.Id && x.Start > from).OrderBy(x => x.Start).ToListAsync(ct))
            list.Add(new HandoverDto(Course, "Håller kurs", null, x.Title, $"{x.Start:yyyy-MM-dd}", null, true, "/kompetensmatris"));
        return list;
    }
}
