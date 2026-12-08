using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record AppAssignmentRefDto(int Id, string Name, AssignmentStatus Status, List<TimeCodeDto> TimeCodes);

/// <summary>En rad i applikationsregistret. Fields: fältets id → värde. ProjKod är applikationens egen projektkod (v1.12).</summary>
public record ApplicationListDto(
    int Id, string Name, string Slug, int? TeamId, int? ObjectId, string? DevOpsUrl, string? Description, bool IsActive,
    Dictionary<int, string> Fields, List<AppAssignmentRefDto> Assignments, List<string> ContactsIt,
    List<string> ContactsBusiness, string? ProjKod = null, string? ProjKodDescription = null);

/// <summary>Kort referens till en applikation (planeringen, uppdragsdialogen).</summary>
public record ApplicationRefDto(int Id, string Name, string Slug, int? TeamId, int? ObjectId, bool IsActive);

/// <summary>
/// Ett värde i ett listfält. Lifecycle och SupportEndsOn är vad admin satt, Effective livscykeln som gäller i dag
/// (supportslutet kan göra den strängare) och Text en kort beskrivning av den (v1.9).
/// </summary>
public record FieldOptionDto(int Id, string Value, int Used, OptionLifecycle Lifecycle = OptionLifecycle.Aktuell,
    DateOnly? SupportEndsOn = null, OptionLifecycle Effective = OptionLifecycle.Aktuell, string? Text = null);

public record ApplicationFieldDto(
    int Id, string Name, ApplicationFieldType Type, bool ShowInTable, int SortOrder, int Used, List<FieldOptionDto> Options);

/// <summary>Ett fält på applikationssidan. För listfält även värdets livscykel som den gäller i dag (v1.9).</summary>
public record AppFieldViewDto(int FieldId, string Name, ApplicationFieldType Type, string? Value, int? OptionId = null,
    OptionLifecycle? Lifecycle = null, DateOnly? SupportEndsOn = null, string? LifecycleText = null);

public record AppContactDto(int Id, ContactKind Kind, string Name, string? Role, string? Email);

public record AppObjectRefDto(int Id, string Name, string? Owner, string Color);

public record AppPageAssignmentDto(
    int Id, string Name, AssignmentStatus Status, string? ObjectName, string? ObjectColor, List<TimeCodeDto> TimeCodes,
    List<PersonRefDto> People, int EstimatedHours, int PlannedYear, int PlannedTotal, int OtherApplications,
    int? UpgradeOptionId = null);

public record ApplicationPageDto(
    int Id, string Name, string Slug, bool IsActive, TeamRefDto? Team, AppObjectRefDto? Object, string? DevOpsUrl,
    string? Description, List<AppFieldViewDto> Fields, List<AppContactDto> Contacts, List<AppPageAssignmentDto> Assignments,
    int Year, List<ChangeDto> RecentChanges, bool CanEdit, LastEditDto? LastEdit, string? ProjKod = null,
    string? ProjKodDescription = null);

public record AppContactRequest(ContactKind Kind, string? Name, string? Role = null, string? Email = null);

/// <summary>ProjKod och ProjKodDescription (v1.12): null lämnar dem orörda, tom text tar bort dem.</summary>
public record ApplicationRequest(
    string? Name, string? Slug = null, int? TeamId = null, int? ObjectId = null, string? DevOpsUrl = null,
    string? Description = null, bool? IsActive = null, Dictionary<int, string?>? Fields = null,
    List<AppContactRequest>? Contacts = null, List<int>? AssignmentIds = null, string? ProjKod = null,
    string? ProjKodDescription = null);

/// <summary>
/// Ett värde i listan. Lifecycle (v1.9): skickas den sätts livscykel och supportslut som de skickas. Saknas den
/// lämnas livscykeln orörd (nya värden blir Aktuell), så äldre klienter kan fortsätta skicka bara värdena.
/// </summary>
public record FieldOptionRequest(int? Id, string? Value, OptionLifecycle? Lifecycle = null, DateOnly? SupportEndsOn = null);

public record ApplicationFieldRequest(
    string? Name, ApplicationFieldType? Type = null, bool? ShowInTable = null, List<FieldOptionRequest>? Options = null);

/// <summary>Applikationsregistret: /api/applications och fälten som admin styr.</summary>
public static class ApplicationEndpoints
{
    public static void MapApplicationEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/applications");
        MapApplications(g);
        MapFields(g);
    }

    private static IQueryable<Application> WithDetails(this IQueryable<Application> q) =>
        q.Include(a => a.FieldValues).Include(a => a.Contacts)
            .Include(a => a.Assignments).ThenInclude(x => x.Assignment).ThenInclude(x => x!.TimeCodes)
            .AsSplitQuery();

    public static ApplicationListDto ToListDto(Application a) => new(a.Id, a.Name, a.Slug ?? "", a.TeamId, a.ObjectId,
        a.DevOpsUrl, a.Description, a.IsActive,
        a.FieldValues.ToDictionary(v => v.FieldId, v => v.Value),
        ApplicationViews.OrderedAssignments(a).Select(x => new AppAssignmentRefDto(x.Id, x.Name, x.Status, TimeCodes.Dtos(x.TimeCodes))).ToList(),
        a.Contacts.Where(c => c.Kind == ContactKind.It).OrderBy(c => c.SortOrder).Select(c => c.Name).ToList(),
        a.Contacts.Where(c => c.Kind == ContactKind.Verksamhet).OrderBy(c => c.SortOrder).Select(c => c.Name).ToList(),
        a.ProjKod, a.ProjKodDescription);

    private static void MapApplications(RouteGroupBuilder g)
    {
        // Inaktiva (avvecklade) applikationer visas bara för planerare, som inaktiva team och personer.
        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            var planner = PageEndpoints.IsPlanner(user);
            var apps = await db.Applications.AsNoTracking().Where(a => planner || a.IsActive).WithDetails().ToListAsync();
            return apps.OrderBy(a => a.Name, ApplicationViews.Swedish).Select(ToListDto);
        });

        g.MapGet("/page/{slug}", async (string slug, int? year, AppDbContext db, ClaimsPrincipal user) =>
        {
            var id = await Slugs.ResolveAsync(db, Slugs.AppKind, slug);
            var a = await db.Applications.AsNoTracking().WithDetails()
                .Include(x => x.Team).Include(x => x.Object)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (a is null || (!a.IsActive && !PageEndpoints.IsPlanner(user))) return Results.NotFound();
            var y = year is >= 2000 and <= 2100 ? year.Value : DateTime.Now.Year;

            var fields = await db.ApplicationFields.AsNoTracking().Include(f => f.Options)
                .OrderBy(f => f.SortOrder).ThenBy(f => f.Name).ToListAsync();
            var today = Lifecycles.Today;
            var asgIds = a.Assignments.Select(x => x.AssignmentId).ToList();
            var rows = await db.Allocations.AsNoTracking().Where(x => asgIds.Contains(x.AssignmentId))
                .Select(x => new { x.Id, x.AssignmentId, x.ResourceId }).ToListAsync();
            var allocIds = rows.Select(r => r.Id).ToList();
            var months = await db.AllocationMonths.AsNoTracking().Where(m => allocIds.Contains(m.AllocationId))
                .Select(m => new { m.AllocationId, m.Year, m.Hours }).ToListAsync();
            var resIds = rows.Select(r => r.ResourceId).Distinct().ToList();
            var people = await db.Resources.AsNoTracking().Where(r => resIds.Contains(r.Id)).ToListAsync();
            var objects = await db.Objects.AsNoTracking().ToDictionaryAsync(o => o.Id);
            var otherApps = await db.ApplicationAssignments.AsNoTracking()
                .Where(x => asgIds.Contains(x.AssignmentId) && x.ApplicationId != a.Id)
                .GroupBy(x => x.AssignmentId).Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count);

            var assignments = ApplicationViews.OrderedAssignments(a).Select(asg =>
            {
                var own = rows.Where(r => r.AssignmentId == asg.Id).ToList();
                var ownIds = own.Select(r => r.Id).ToHashSet();
                var hours = months.Where(m => ownIds.Contains(m.AllocationId)).ToList();
                var obj = asg.ObjectId is { } oid ? objects.GetValueOrDefault(oid) : null;
                return new AppPageAssignmentDto(asg.Id, asg.Name, asg.Status, obj?.Name, obj?.Color, TimeCodes.Dtos(asg.TimeCodes),
                    own.Select(r => people.FirstOrDefault(p => p.Id == r.ResourceId)).OfType<Resource>()
                        .Where(p => p.IsActive || PageEndpoints.IsPlanner(user))
                        .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
                        .Select(p => new PersonRefDto(p.Id, p.Name, p.Slug ?? "")).ToList(),
                    asg.EstimatedHours, hours.Where(m => m.Year == y).Sum(m => m.Hours), hours.Sum(m => m.Hours),
                    otherApps.GetValueOrDefault(asg.Id), asg.UpgradeOptionId);
            }).ToList();

            var changes = await db.ChangeLog.AsNoTracking()
                .Where(c => c.EntityType == "Applikation" && c.EntityId == a.Id)
                .OrderByDescending(c => c.Id).Take(6)
                .Select(c => new ChangeDto(c.Id, c.Timestamp, c.User, c.EntityType, c.EntityId, c.Action, c.Summary,
                    c.ResourceId, c.AssignmentId)).ToListAsync();

            return Results.Ok(new ApplicationPageDto(a.Id, a.Name, a.Slug ?? "", a.IsActive,
                a.Team is null ? null : new TeamRefDto(a.Team.Id, a.Team.Name, a.Team.Slug ?? "", a.Team.Color),
                a.Object is null ? null : new AppObjectRefDto(a.Object.Id, a.Object.Name, a.Object.Owner, a.Object.Color),
                a.DevOpsUrl, a.Description,
                fields.Select(f => FieldView(f, a.FieldValues.FirstOrDefault(v => v.FieldId == f.Id)?.Value, today)).ToList(),
                a.Contacts.OrderBy(c => c.Kind).ThenBy(c => c.SortOrder)
                    .Select(c => new AppContactDto(c.Id, c.Kind, c.Name, c.Role, c.Email)).ToList(),
                assignments, y, changes, PageEndpoints.IsPlanner(user), await PageEndpoints.LastEditAsync(db, "Applikation", a.Id),
                a.ProjKod, a.ProjKodDescription));
        });

        g.MapPost("/", async (ApplicationRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var app = new Application();
            var (error, _) = await ApplyAsync(db, app, req);
            if (error is not null) return error;
            db.Applications.Add(app);
            await db.SaveChangesAsync();
            var team = app.TeamId is { } tid ? await db.Teams.Where(t => t.Id == tid).Select(t => t.Name).FirstOrDefaultAsync() : null;
            db.Log(user, "Applikation", app.Id, "Skapad", $"Applikationen {app.Name} skapades" + (team is null ? "" : $" ({team})"));
            await db.SaveChangesAsync();
            return Results.Ok(new { app.Id, app.Slug });
        }).RequireAuthorization("Planner");

        g.MapPut("/{id:int}", async (int id, ApplicationRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var app = await db.Applications.Include(a => a.FieldValues).Include(a => a.Contacts).Include(a => a.Assignments)
                .AsSplitQuery().FirstOrDefaultAsync(a => a.Id == id);
            if (app is null) return Results.NotFound();
            var (error, summary) = await ApplyAsync(db, app, req);
            if (error is not null) return error;
            db.Log(user, "Applikation", app.Id, "Ändrad", $"Applikationen {app.Name} ändrades" + (summary.Length > 0 ? $": {summary}" : ""));
            await db.SaveChangesAsync();
            return Results.Ok(new { app.Id, app.Slug });
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var app = await db.Applications.FindAsync(id);
            if (app is null) return Results.NotFound();
            db.Applications.Remove(app);
            await Slugs.RemoveAliasesAsync(db, Slugs.AppKind, id);
            db.Log(user, "Applikation", id, "Borttagen", $"Applikationen {app.Name} togs bort");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");
    }

    private static AppFieldViewDto FieldView(ApplicationField f, string? value, DateOnly today)
    {
        var option = f.Type == ApplicationFieldType.Lista && value is not null
            ? f.Options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase))
            : null;
        if (option is null) return new AppFieldViewDto(f.Id, f.Name, f.Type, value);
        var effective = Lifecycles.Effective(option, today);
        return new AppFieldViewDto(f.Id, f.Name, f.Type, value, option.Id, effective, option.SupportEndsOn,
            Lifecycles.Describe(effective, option.SupportEndsOn, today));
    }

    /// <summary>Läsbar bild av en applikation, fält för fält, för ändringsloggen.</summary>
    private static List<(string Label, string? Value)> Snapshot(Application a, List<ApplicationField> fields,
        Dictionary<int, string> teams, Dictionary<int, string> objects, Dictionary<int, string> assignments) =>
    [
        ("Namn", a.Name),
        ("Adress", a.Slug),
        ("Team", a.TeamId is { } t ? teams.GetValueOrDefault(t) : null),
        ("Objekt", a.ObjectId is { } o ? objects.GetValueOrDefault(o) : null),
        ("DevOps", a.DevOpsUrl),
        ("Projektkod", a.ProjKod),
        ("Aktiv", a.IsActive ? "ja" : "nej"),
        .. fields.Select(f => (f.Name, a.FieldValues.FirstOrDefault(v => v.FieldId == f.Id)?.Value)),
        ("Kontaktpersoner IT", ApplicationViews.Names(a.Contacts, ContactKind.It)),
        ("Kontaktpersoner verksamheten", ApplicationViews.Names(a.Contacts, ContactKind.Verksamhet)),
        ("Uppdrag", string.Join(", ", a.Assignments.Select(x => assignments.GetValueOrDefault(x.AssignmentId)).OfType<string>()
            .Order(ApplicationViews.Swedish))),
    ];

    /// <summary>
    /// Kontrollerar och sparar formulärets värden på applikationen. Returnerar ett fel, eller en sammanfattning av
    /// ändringarna för ändringsloggen.
    /// </summary>
    private static async Task<(IResult? Error, string Summary)> ApplyAsync(AppDbContext db, Application app, ApplicationRequest req)
    {
        static (IResult, string) Bad(string msg, int status = 400) => (Results.Problem(msg, statusCode: status), "");

        var name = ApplicationViews.Clean(req.Name);
        if (name is null) return Bad("Applikationen måste ha ett namn.");
        if (name.Length > ApplicationViews.NameMaxLength) return Bad($"Namnet får vara högst {ApplicationViews.NameMaxLength} tecken.");
        var names = await db.Applications.AsNoTracking().Select(a => new { a.Id, a.Name }).ToListAsync();
        if (names.Any(a => a.Id != app.Id && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)))
            return Bad($"Det finns redan en applikation som heter {name}.", 409);

        var teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.Name);
        var objects = await db.Objects.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Name);
        var assignmentNames = await db.Assignments.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
        var fields = await db.ApplicationFields.Include(f => f.Options).OrderBy(f => f.SortOrder).ThenBy(f => f.Name).ToListAsync();
        var before = Snapshot(app, fields, teams, objects, assignmentNames);
        var oldDescription = app.Description;
        var oldProjKodDescription = app.ProjKodDescription;

        if (req.TeamId is { } teamId && teamId != 0 && !teams.ContainsKey(teamId)) return Bad("Teamet finns inte.");
        if (req.ObjectId is { } objectId && objectId != 0 && !objects.ContainsKey(objectId)) return Bad("Objektet finns inte.");
        var devOps = ApplicationViews.Clean(req.DevOpsUrl);
        if (devOps is not null && !ApplicationViews.IsHttpUrl(devOps))
            return Bad("Länken till DevOps måste börja med https:// eller http://.");
        var description = string.IsNullOrWhiteSpace(req.Description) ? null : req.Description.Trim().Replace("\r\n", "\n");
        if (description is { Length: > ApplicationViews.DescriptionMaxLength })
            return Bad($"Beskrivningen får vara högst {ApplicationViews.DescriptionMaxLength} tecken.");

        // Projektkoden (v1.12): null lämnar den orörd, tom text tar bort den.
        var projKod = req.ProjKod is null ? app.ProjKod : TimeCodes.CleanProjKod(req.ProjKod) is { Length: > 0 } pk ? pk : null;
        if (projKod is not null && TimeCodes.AppProjKodError(projKod) is { } projKodError) return Bad(projKodError);
        var projKodDescription = req.ProjKodDescription is null ? app.ProjKodDescription : TimeCodes.CleanDescription(req.ProjKodDescription);
        if (projKodDescription is { Length: > TimeCodes.DescriptionMaxLength })
            return Bad($"Beskrivningen av projektkoden får vara högst {TimeCodes.DescriptionMaxLength} tecken.");
        if (projKod is null && projKodDescription is not null) return Bad("Ange projektkoden som beskrivningen gäller.");

        var slug = string.IsNullOrWhiteSpace(req.Slug) ? null : req.Slug.Trim().ToLowerInvariant();
        if (slug is not null && slug != app.Slug && await Slugs.ValidateAsync(db, Slugs.AppKind, app.Id, slug) is { } slugError)
            return Bad(slugError, Slugs.IsValid(slug) ? 409 : 400);

        // Kontaktpersoner: hela listan skickas, uppdelad på IT och verksamheten.
        var contacts = new Dictionary<ContactKind, List<ApplicationContact>> { [ContactKind.It] = [], [ContactKind.Verksamhet] = [] };
        if (req.Contacts is not null)
        {
            foreach (var c in req.Contacts)
            {
                var cn = ApplicationViews.Clean(c.Name);
                var role = ApplicationViews.Clean(c.Role);
                var email = ApplicationViews.Clean(c.Email);
                if (cn is null && role is null && email is null) continue;
                if (cn is null) return Bad("Varje kontaktperson behöver ett namn.");
                if (cn.Length > ApplicationViews.ContactNameMaxLength || role is { Length: > 120 })
                    return Bad($"Kontaktpersonen {cn}: namn och roll får vara högst 120 tecken.");
                if (email is not null && !ApplicationViews.IsEmail(email)) return Bad($"E-postadressen för {cn} ser inte rätt ut.");
                var list = contacts[c.Kind];
                if (list.Any(x => string.Equals(x.Name, cn, StringComparison.OrdinalIgnoreCase)))
                    return Bad($"{cn} finns två gånger bland kontaktpersonerna ({ApplicationViews.ContactKindNames[c.Kind]}).");
                list.Add(new ApplicationContact { Kind = c.Kind, Name = cn, Role = role, Email = email, SortOrder = list.Count + 1 });
            }
            if (contacts.Values.Sum(l => l.Count) > ApplicationViews.MaxContacts)
                return Bad($"Högst {ApplicationViews.MaxContacts} kontaktpersoner.");
        }

        var assignmentIds = req.AssignmentIds?.Distinct().ToList();
        if (assignmentIds?.FirstOrDefault(x => !assignmentNames.ContainsKey(x)) is { } missing && missing != 0)
            return Bad("Ett av uppdragen finns inte.");

        app.Name = name;
        app.TeamId = req.TeamId is 0 ? null : req.TeamId;
        app.ObjectId = req.ObjectId is 0 ? null : req.ObjectId;
        app.DevOpsUrl = devOps;
        app.Description = description;
        app.ProjKod = projKod;
        app.ProjKodDescription = projKodDescription;
        app.IsActive = req.IsActive ?? app.IsActive;

        if (req.Fields is not null)
        {
            foreach (var (fieldId, value) in req.Fields)
            {
                var field = fields.FirstOrDefault(f => f.Id == fieldId);
                if (field is null) return Bad("Ett av fälten finns inte längre. Ladda om sidan.");
                if (ApplicationViews.SetValue(db, app, field, value) is { } err) return Bad(err);
            }
        }
        if (req.Contacts is not null)
            foreach (var (kind, list) in contacts) ApplicationViews.ReplaceContacts(db, app, kind, list);
        if (assignmentIds is not null)
        {
            foreach (var link in app.Assignments.Where(x => !assignmentIds.Contains(x.AssignmentId)).ToList())
            {
                app.Assignments.Remove(link);
                db.ApplicationAssignments.Remove(link);
            }
            foreach (var aid in assignmentIds.Where(x => app.Assignments.All(l => l.AssignmentId != x)))
                app.Assignments.Add(new ApplicationAssignment { AssignmentId = aid });
        }

        // Adressen: vald adress, annars följer den namnet om den var automatisk.
        if (app.Id != 0)
        {
            if (slug is not null && slug != app.Slug)
            {
                await Slugs.ChangeAsync(db, Slugs.AppKind, app.Id, app.Slug, slug);
                app.Slug = slug;
            }
            else if (slug is null && before[0].Value is { } oldName &&
                     await Slugs.FollowRenameAsync(db, Slugs.AppKind, app.Id, app.Slug, oldName, name) is { } next)
                app.Slug = next;
        }
        else if (slug is not null) app.Slug = slug;

        var after = Snapshot(app, fields, teams, objects, assignmentNames);
        var parts = before.Zip(after).Where(p => (p.First.Value ?? "") != (p.Second.Value ?? ""))
            .Select(p => $"{p.First.Label}: {Show(p.First.Value)} → {Show(p.Second.Value)}").ToList();
        if (oldDescription != description) parts.Add("beskrivningen ändrades");
        if (oldProjKodDescription != projKodDescription) parts.Add("beskrivningen av projektkoden ändrades");
        return (null, string.Join(", ", parts));
    }

    private static string Show(string? v) => string.IsNullOrWhiteSpace(v) ? "–" : v;

    // ---------------- Fält ----------------

    private static void MapFields(RouteGroupBuilder g)
    {
        g.MapGet("/fields", async (AppDbContext db) => await FieldDtosAsync(db));

        g.MapPost("/fields", async (ApplicationFieldRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var name = ApplicationViews.Clean(req.Name);
            if (name is null) return Results.Problem("Fältet måste ha ett namn.", statusCode: 400);
            if (name.Length > ApplicationViews.FieldNameMaxLength)
                return Results.Problem($"Namnet får vara högst {ApplicationViews.FieldNameMaxLength} tecken.", statusCode: 400);
            var all = await db.ApplicationFields.ToListAsync();
            if (all.Count >= ApplicationViews.MaxFields) return Results.Problem($"Högst {ApplicationViews.MaxFields} fält.", statusCode: 400);
            if (all.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)))
                return Results.Problem($"Det finns redan ett fält som heter {name}.", statusCode: 409);
            var field = new ApplicationField
            {
                Name = name, Type = req.Type ?? ApplicationFieldType.Lista, ShowInTable = req.ShowInTable ?? true,
                SortOrder = all.Count == 0 ? 1 : all.Max(f => f.SortOrder) + 1,
            };
            if (field.Type == ApplicationFieldType.Lista && OptionError(field, req.Options, []) is { } err)
                return Results.Problem(err, statusCode: 400);
            db.ApplicationFields.Add(field);
            await db.SaveChangesAsync();
            db.Log(user, "Applikationsfält", field.Id, "Skapad",
                $"Fältet {field.Name} ({ApplicationViews.FieldTypeNames[field.Type]}) lades till i applikationsregistret");
            await db.SaveChangesAsync();
            return Results.Ok((await FieldDtosAsync(db)).First(f => f.Id == field.Id));
        }).RequireAuthorization("Admin");

        g.MapPut("/fields/{id:int}", async (int id, ApplicationFieldRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var field = await db.ApplicationFields.Include(f => f.Options).FirstOrDefaultAsync(f => f.Id == id);
            if (field is null) return Results.NotFound();
            var name = ApplicationViews.Clean(req.Name) ?? field.Name;
            if (name.Length > ApplicationViews.FieldNameMaxLength)
                return Results.Problem($"Namnet får vara högst {ApplicationViews.FieldNameMaxLength} tecken.", statusCode: 400);
            if (await db.ApplicationFields.AnyAsync(f => f.Id != id && f.Name.ToLower() == name.ToLower()))
                return Results.Problem($"Det finns redan ett fält som heter {name}.", statusCode: 409);
            var type = req.Type ?? field.Type;
            var values = await db.ApplicationFieldValues.Where(v => v.FieldId == id).ToListAsync();
            var log = new List<string>();
            var diff = ChangeLog.Diff(("Namn", field.Name, name),
                ("Typ", ApplicationViews.FieldTypeNames[field.Type], ApplicationViews.FieldTypeNames[type]),
                ("Kolumn i registret", field.ShowInTable, req.ShowInTable ?? field.ShowInTable));
            if (diff.Length > 0) log.Add(diff);

            if (type == ApplicationFieldType.Lista && req.Options is not null)
            {
                if (OptionError(field, req.Options, values, log) is { } err)
                    return Results.Problem(err, statusCode: err.Contains("används av") ? 409 : 400);
            }
            else if (type == ApplicationFieldType.Lista && field.Type != ApplicationFieldType.Lista)
            {
                // Från text till lista: värdena som redan finns blir listans värden.
                foreach (var v in values.Select(v => v.Value).Where(v => v.Length <= ApplicationViews.OptionMaxLength)
                             .DistinctBy(v => v.ToLowerInvariant()).Order(ApplicationViews.Swedish))
                    if (field.Options.All(o => !string.Equals(o.Value, v, StringComparison.OrdinalIgnoreCase)))
                        field.Options.Add(new ApplicationFieldOption { Value = v, SortOrder = field.Options.Count + 1 });
            }

            field.Name = name;
            field.Type = type;
            field.ShowInTable = req.ShowInTable ?? field.ShowInTable;
            if (log.Count > 0)
                db.Log(user, "Applikationsfält", field.Id, "Ändrad", $"Fältet {field.Name} ändrades: {string.Join(", ", log)}");
            await db.SaveChangesAsync();
            return Results.Ok((await FieldDtosAsync(db)).First(f => f.Id == field.Id));
        }).RequireAuthorization("Admin");

        g.MapDelete("/fields/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var field = await db.ApplicationFields.FindAsync(id);
            if (field is null) return Results.NotFound();
            var used = await db.ApplicationFieldValues.CountAsync(v => v.FieldId == id);
            db.ApplicationFields.Remove(field);
            db.Log(user, "Applikationsfält", id, "Borttagen",
                $"Fältet {field.Name} togs bort" + (used > 0 ? $" ({used} applikationer hade ett värde)" : ""));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Admin");

        g.MapPut("/fields/order", async (int[] ids, AppDbContext db, ClaimsPrincipal user) =>
        {
            var all = await db.ApplicationFields.ToListAsync();
            var order = ids.Concat(all.OrderBy(f => f.SortOrder).Select(f => f.Id)).Distinct().ToList();
            foreach (var f in all) f.SortOrder = order.IndexOf(f.Id) + 1;
            db.Log(user, "Applikationsfält", null, "Omprioriterad",
                "Ordningen på applikationsfälten ändrades: " + string.Join(", ", all.OrderBy(f => f.SortOrder).Select(f => f.Name)));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Admin");
    }

    /// <summary>
    /// Uppdaterar listans värden. Ett värde med id byter namn (och applikationernas värden följer med), ett
    /// utan id läggs till och ett som saknas tas bort, men bara om ingen applikation använder det.
    /// </summary>
    private static string? OptionError(ApplicationField field, List<FieldOptionRequest>? options,
        List<ApplicationFieldValue> values, List<string>? log = null)
    {
        var wanted = new List<(ApplicationFieldOption? Existing, string Value, FieldOptionRequest Request)>();
        foreach (var o in options ?? [])
        {
            var v = ApplicationViews.Clean(o.Value);
            if (v is null) continue;
            if (v.Length > ApplicationViews.OptionMaxLength) return $"Värdet {v} är för långt (högst {ApplicationViews.OptionMaxLength} tecken).";
            if (wanted.Any(w => string.Equals(w.Value, v, StringComparison.OrdinalIgnoreCase))) return $"Värdet {v} finns två gånger.";
            if (o.SupportEndsOn is { Year: < 2000 or > 2100 }) return $"{v}: datumet när supporten upphör ser inte rätt ut.";
            var existing = o.Id is { } oid ? field.Options.FirstOrDefault(x => x.Id == oid) : null;
            wanted.Add((existing, v, o));
        }

        var removed = field.Options.Where(x => wanted.All(w => w.Existing != x)).ToList();
        foreach (var r in removed)
        {
            // Finns samma text kvar som nytt värde räknas det inte som borttaget.
            if (wanted.Any(w => w.Existing is null && string.Equals(w.Value, r.Value, StringComparison.OrdinalIgnoreCase))) continue;
            var used = values.Count(v => string.Equals(v.Value, r.Value, StringComparison.OrdinalIgnoreCase));
            if (used > 0)
                return $"Värdet {r.Value} används av {used} {(used == 1 ? "applikation" : "applikationer")} och kan inte tas bort. Byt värde på dem först.";
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            var (existing, v, req) = wanted[i];
            existing ??= removed.FirstOrDefault(r => string.Equals(r.Value, v, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                var added = new ApplicationFieldOption { Value = v, SortOrder = i + 1 };
                SetLifecycle(added, req);
                field.Options.Add(added);
                var lc = added.Lifecycle != OptionLifecycle.Aktuell || added.SupportEndsOn is not null
                    ? $" ({Lifecycles.LogText(added.Lifecycle, added.SupportEndsOn)})" : "";
                log?.Add($"nytt värde {v}{lc}");
                continue;
            }
            removed.Remove(existing);
            if (existing.Value != v)
            {
                log?.Add($"{existing.Value} → {v}");
                foreach (var val in values.Where(x => x.Value == existing.Value)) val.Value = v;
                existing.Value = v;
            }
            var before = Lifecycles.LogText(existing.Lifecycle, existing.SupportEndsOn);
            SetLifecycle(existing, req);
            var after = Lifecycles.LogText(existing.Lifecycle, existing.SupportEndsOn);
            if (before != after) log?.Add($"{v}: {before} → {after}");
            existing.SortOrder = i + 1;
        }
        foreach (var r in removed)
        {
            field.Options.Remove(r);
            log?.Add($"tog bort {r.Value}");
        }
        return null;
    }

    private static void SetLifecycle(ApplicationFieldOption option, FieldOptionRequest req)
    {
        if (req.Lifecycle is { } lc)
        {
            option.Lifecycle = lc;
            option.SupportEndsOn = req.SupportEndsOn;
        }
        else if (req.SupportEndsOn is { } d) option.SupportEndsOn = d;
    }

    public static async Task<List<ApplicationFieldDto>> FieldDtosAsync(AppDbContext db)
    {
        var fields = await db.ApplicationFields.AsNoTracking().Include(f => f.Options)
            .OrderBy(f => f.SortOrder).ThenBy(f => f.Name).ToListAsync();
        var values = await db.ApplicationFieldValues.AsNoTracking().Select(v => new { v.FieldId, v.Value }).ToListAsync();
        var today = Lifecycles.Today;
        return fields.Select(f =>
        {
            var own = values.Where(v => v.FieldId == f.Id).ToList();
            return new ApplicationFieldDto(f.Id, f.Name, f.Type, f.ShowInTable, f.SortOrder, own.Count,
                f.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Value)
                    .Select(o =>
                    {
                        var effective = Lifecycles.Effective(o, today);
                        return new FieldOptionDto(o.Id, o.Value,
                            own.Count(v => string.Equals(v.Value, o.Value, StringComparison.OrdinalIgnoreCase)),
                            o.Lifecycle, o.SupportEndsOn, effective, Lifecycles.Describe(effective, o.SupportEndsOn, today));
                    })
                    .ToList());
        }).ToList();
    }
}
