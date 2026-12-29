using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Endpoints;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Vilka rader i ändringsloggen den inloggade får se (v1.39.4). Samma regler gäller överallt där loggen lämnas ut:
/// Senaste ändringar på Översikt, Ändringslogg, sidorna för uppdrag, applikationer och personer och "Ändrades senast av".
/// En rad visas bara om man får se det raden handlar om.
/// </summary>
public static class ChangeLogAccess
{
    /// <summary>Rader om sådant som bara admin når: konton, inställningar och mallarna för checklistor.</summary>
    public static readonly string[] AdminOnly = ["Användare", "Inställningar", Onboarding.TemplateEntityType];

    /// <summary>Avvikande kapacitet och sysselsättning per person (MasterDataEndpoints).</summary>
    public const string CapacityEntityType = "Kapacitet";

    /// <summary>Början på raden när chefen för en person byts (ConversationEndpoints, AdminEndpoints).</summary>
    public const string ManagerSummaryPrefix = "Chef för ";

    public static async Task<IQueryable<ChangeLogEntry>> VisibleAsync(IQueryable<ChangeLogEntry> query, AppDbContext db,
        ClaimsPrincipal user)
    {
        // Utan inloggning visas ingenting (v1.39.2).
        if (!ChangeLog.CanRead(user)) return query.Where(_ => false);

        // Kompetensplaner (samordnare, admin och personen) och checklistor (den som får se checklistan).
        query = await CompetencyPlans.VisibleAsync(query, db, user);

        var uid = user.UserId();
        var name = user.DisplayName();

        // Info från chefen: bara chefen som skrev den, inte heller admin (som inte ser infon). Mottagarna ser infon på Översikt.
        // En borttagen info finns inte kvar, så då räcker det att raden är skriven av den inloggade.
        var allNotes = await db.ManagerNotes.AsNoTracking().Select(n => new { n.Id, n.AuthorUserId }).ToListAsync();
        var mine = allNotes.Where(n => n.AuthorUserId == uid).Select(n => n.Id).ToList();
        var existing = allNotes.Select(n => n.Id).ToList();
        query = query.Where(c => c.EntityType != ManagerNotes.EntityType || (c.EntityId != null &&
            (mine.Contains(c.EntityId.Value) || (!existing.Contains(c.EntityId.Value) && c.User == name))));

        // Chefens godkännanderegler (v1.44): bara chefen själv och admin. EntityId är chefens konto.
        query = query.Where(c => c.EntityType != Absences.RuleEntityType || (c.EntityId != null && c.EntityId == uid));

        // Ledningsgruppen (v1.45): bara medlemmarna och admin. Raderna säger bara att något skapats eller ändrats, aldrig innehållet.
        if (!user.IsInRole(nameof(UserRole.Admin)) && await Leadership.ViewerAsync(db, user) is null)
            query = query.Where(c => c.EntityType != Leadership.EntityType);

        if (user.IsInRole(nameof(UserRole.Admin))) return query;

        var own = uid is { } id
            ? await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.ResourceId).FirstOrDefaultAsync()
            : null;
        var planner = PageEndpoints.IsPlanner(user);

        query = query.Where(c => !AdminOnly.Contains(c.EntityType));

        // Förslag: admin hanterar dem, övriga ser bara sina egna (som under Mina förslag).
        var feedback = uid is { } fu ? await db.Feedback.AsNoTracking().Where(f => f.UserId == fu).Select(f => f.Id).ToListAsync() : [];
        query = query.Where(c => c.EntityType != "Förslag" || (c.EntityId != null && feedback.Contains(c.EntityId.Value)));

        // Borta i dag (v1.41): bara personen och chefen, eftersom raderna tillsammans visar hur ofta någon har varit borta.
        // Gallras efter 30 dagar (DayAbsences.PurgeAsync).
        var managed = uid is { } du
            ? await db.Resources.AsNoTracking().Where(r => r.ManagerUserId == du).Select(r => r.Id).ToListAsync()
            : [];
        query = query.Where(c => c.EntityType != DayAbsences.EntityType ||
            (c.ResourceId != null && (c.ResourceId == own || managed.Contains(c.ResourceId.Value))));

        if (!planner)
        {
            // Frånvaro och avvikande kapacitet för en person (raderna kan ha orsaken, t.ex. sjukdom): bara de som ser
            // detaljerna, alltså personen, teamledaren, chefen, planerare och admin (kapaciteten sedan v1.39.5).
            var absenceIds = (await Absences.DetailResourceIdsAsync(db, user))?.ToList() ?? [];
            query = query.Where(c => (c.EntityType != Absences.EntityType && c.EntityType != CapacityEntityType) ||
                c.ResourceId == null || absenceIds.Contains(c.ResourceId.Value));

            // Vem som är chef får bara planerare och admin se i API:et. I loggen ser personen och chefen raden också (v1.39.5).
            var managedIds = uid is { } mu
                ? await db.Resources.AsNoTracking().Where(r => r.ManagerUserId == mu).Select(r => r.Id).ToListAsync()
                : [];
            query = query.Where(c => c.EntityType != "Resurs" || !c.Summary.StartsWith(ManagerSummaryPrefix) ||
                (c.ResourceId != null && (c.ResourceId == own || managedIds.Contains(c.ResourceId.Value))));

            // Den som har dolt Ändringar på sin personsida: raderna om personen syns bara för personen, planerare och admin.
            var hidden = (await db.Resources.AsNoTracking().Where(r => r.HiddenSections != null)
                    .Select(r => new { r.Id, r.HiddenSections }).ToListAsync())
                .Where(r => r.Id != own && Sections.Parse(r.HiddenSections, PersonPages.Sections).Contains(PersonPages.Changes))
                .Select(r => r.Id).ToList();
            if (hidden.Count > 0)
                query = query.Where(c => c.ResourceId == null || !hidden.Contains(c.ResourceId.Value));
        }

        return query;
    }
}
