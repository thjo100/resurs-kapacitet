using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>AutoWorkdays (v1.47): månadsfaktorerna är då bara semester och ledighet. Null = lämna som det är.</summary>
public record DatasetSettings(string? OrganizationName, int? StandardCapacity, int? PlanningCeilingPercent, double[]? MonthFactors,
    bool? AutoWorkdays = null);
public record DatasetLink(string Label, string Url);
/// <summary>Teamsidan (v1.7). Valfri – saknas den lämnas sidan orörd.</summary>
public record DatasetTeamPage(string? Slug, string? About, string? OrderInfo, List<DatasetLink>? Links, List<string>? HiddenSections,
    TeamLayoutDto? Layout = null);
public record DatasetTeam(string Name, string? Lead, string? Description, string? Color, bool? IsActive = null,
    DatasetTeamPage? Page = null);
public record DatasetAbsence(int Month, int Hours, string? Reason, int? Year);
/// <summary>
/// Personsidan (v1.7). Valfri – saknas den lämnas sidan orörd. Profilbilden följer inte med (finns i backupen).
/// Egna länkar (v1.10) ersätter personens länkar när de finns med.
/// </summary>
public record DatasetProfile(string? Slug, string? Status, string? StatusUntil, string? About, List<string>? Skills,
    string? CoverColor, string? CoverPattern, List<string>? HiddenSections, List<DatasetLink>? Links = null,
    List<string>? FocusAreas = null);
/// <summary>Period med annan sysselsättningsgrad (v1.15). EndDate saknas = tills vidare.</summary>
public record DatasetEmploymentPeriod(string? StartDate, string? EndDate, int? Percent, string? Note = null);
/// <summary>EmploymentPeriods (v1.15) ersätter resursens perioder när den finns med; saknas den lämnas de orörda.</summary>
public record DatasetResource(
    string Name, string? Team, string? Role, string? Type, int? CapacityPerMonth, int? EmploymentPercent,
    string? StartDate, string? EndDate, string? Notes, List<DatasetAbsence>? Absence, bool? IsActive = null,
    DatasetProfile? Profile = null, List<DatasetEmploymentPeriod>? EmploymentPeriods = null);
/// <summary>
/// TimeCode (v1.12): grund-tidkoden för objektets uppdrag som inte har en egen tidkod, med beskrivning. Utelämnad lämnas
/// den orörd, en helt tom kod tar bort den. Label och isDefault används inte.
/// </summary>
public record DatasetObject(string Name, string? Type, string? Owner, int? BudgetHoursPerYear, string? Description, string? Color,
    bool? IsActive = null, DatasetTimeCode? TimeCode = null);
/// <summary>Tidkod på ett uppdrag (v1.8). Koderna är text så att nollor först behålls. Description: valfri beskrivning (v1.12).</summary>
public record DatasetTimeCode(string? ProjKod, string? VhtKod, string? SpecKod, string? Label = null, bool? IsDefault = null,
    string? Description = null);
/// <summary>
/// TimeCodes och Applications (v1.8) är valfria. Finns de ersätter de uppdragets tidkoder respektive
/// applikationer (applikationerna anges med namn). Saknas de lämnas uppdraget orört.
/// </summary>
public record DatasetAssignment(
    string Name, string? Object, int? EstimatedHours, int? Priority, string? Status, string? StartDate,
    string? EndDate, string? Requester, string? Responsible, string? Description,
    List<DatasetTimeCode>? TimeCodes = null, List<string>? Applications = null, DatasetUpgrade? Upgrade = null,
    List<DatasetAssignmentSkill>? Skills = null);
/// <summary>
/// Kompetensbehov på ett uppdrag (v1.37): en kompetens i katalogen, som läggs till om den saknas. Required: Måste,
/// annars Bra att ha. Finns listan ersätter den uppdragets behov; saknas den lämnas behoven orörda.
/// </summary>
public record DatasetAssignmentSkill(string Name, bool? Required = null);
/// <summary>Uppgraderingsuppdrag (v1.9): värdet i ett listfält som uppdraget uppgraderar bort från.</summary>
public record DatasetUpgrade(string Field, string Value);
/// <summary>
/// Livscykel för ett värde i ett listfält (v1.9). Status: Aktuell, Utgaende eller EjSupporterad.
/// SupportEndsOn: ÅÅÅÅ-MM-DD, tom sträng tar bort datumet. Det som saknas lämnas orört.
/// </summary>
public record DatasetOptionLifecycle(string Value, string? Status = null, string? SupportEndsOn = null, DatasetEol? Eol = null);
/// <summary>
/// Koppling till endoflife.date (v1.24). På ett fält: Product för hela fältet. På ett värde: Product och Release,
/// Paused (admin har tagit över datumet) och Ignore (satt för hand med flit). Tom Product tar bort kopplingen.
/// </summary>
public record DatasetEol(string? Product = null, string? Release = null, bool? Paused = null, bool? Ignore = null);
/// <summary>
/// Fält i applikationsregistret (v1.8). Type: Lista, Text eller Lank. Options gäller listfält.
/// Lifecycle (v1.9): livscykel för de värden som inte är Aktuell utan slutdatum.
/// </summary>
public record DatasetApplicationField(string Name, string? Type = null, bool? ShowInTable = null, List<string>? Options = null,
    List<DatasetOptionLifecycle>? Lifecycle = null, DatasetEol? Eol = null, bool? Multiple = null);
public record DatasetContact(string Name, string? Role = null, string? Email = null);
/// <summary>
/// Applikation (v1.8). Fields: fältnamn → värde (tomt värde tar bort). Kontaktlistorna ersätter dem som finns när de är med.
/// ProjKod och ProjKodDescription (v1.12): applikationens egen projektkod och en beskrivning av den. Tom text tar bort.
/// </summary>
public record DatasetApplication(
    string Name, string? Slug = null, string? Team = null, string? Object = null, string? DevOpsUrl = null,
    string? Description = null, bool? IsActive = null, Dictionary<string, string?>? Fields = null,
    List<DatasetContact>? ContactsIt = null, List<DatasetContact>? ContactsBusiness = null, string? ProjKod = null,
    string? ProjKodDescription = null);
/// <summary>
/// Kontaktperson i kontaktregistret (v1.14). Substitute: ersättarens namn, som också ska finnas i registret eller i filen.
/// Det som saknas lämnas orört och tom text tar bort värdet (även ersättaren).
/// </summary>
public record DatasetContactPerson(string Name, string? Role = null, string? Organization = null, string? Email = null,
    string? Phone = null, string? Substitute = null);
public record DatasetAllocation(string Resource, string Assignment, string? Object, int? Year, int[] Hours, string? Note);
/// <summary>
/// En kompetens i katalogen (v1.16). Matchas på nyckeln (se SkillCatalog.Key) eller en annan stavning. Category: tom
/// text tar bort kategorin. Aliases läggs till de stavningar som finns. Inget tas bort.
/// </summary>
public record DatasetSkill(string Name, string? Category = null, List<string>? Aliases = null);

/// <summary>
/// Fokusområde (v1.17). Matchas på namnet. Responsible ersätter de områdesansvariga när den finns med (resursernas namn,
/// i filen eller redan i appen). Personernas egna fokusområden står i profile.focusAreas.
/// </summary>
public record DatasetFocusArea(string Name, string? Description = null, bool? IsActive = null, List<string>? Responsible = null);

/// <summary>Hela verksamhetsdatan i ett JSON-dokument. Alla delar är valfria.</summary>
public record Dataset(
    int? Year, DatasetSettings? Settings, List<DatasetTeam>? Teams, List<DatasetResource>? Resources,
    List<DatasetObject>? Objects, List<DatasetAssignment>? Assignments, List<DatasetAllocation>? Allocations,
    List<DatasetApplicationField>? ApplicationFields = null, List<DatasetApplication>? Applications = null,
    List<DatasetContactPerson>? Contacts = null, List<DatasetSkill>? Skills = null, List<DatasetFocusArea>? FocusAreas = null,
    DatasetCompetencyModel? CompetencyModel = null);

public record DatasetImportResult(
    bool Applied, int Teams, int Resources, int Objects, int Assignments, int Allocations,
    int NewTeams, int NewResources, int NewObjects, int NewAssignments, int NewAllocations, int Hours,
    List<string> Errors, int Applications = 0, int NewApplications = 0, int Contacts = 0, int NewContacts = 0);

/// <summary>
/// Läser in verksamhetsdata från JSON. Matchar på namn (skiftlägesokänsligt): finns posten uppdateras den,
/// annars skapas den. Inget raderas. Timmar för en fördelning ersätts för angivet år.
/// </summary>
public static class JsonImport
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static Dataset? Parse(string json) => JsonSerializer.Deserialize<Dataset>(json, Options);

    public static async Task<DatasetImportResult> ApplyAsync(AppDbContext db, Dataset ds, bool dryRun)
    {
        var errors = new List<string>();
        var year = ds.Year ?? DateTime.Now.Year;
        int nTeams = 0, nRes = 0, nObj = 0, nAsg = 0, nAlloc = 0, nApps = 0, nContacts = 0, hours = 0;

        await using var tx = await db.Database.BeginTransactionAsync();

        static bool Same(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        // ---- Inställningar ----
        if (ds.Settings is { } st)
        {
            var s = await db.Settings.FirstAsync();
            if (!string.IsNullOrWhiteSpace(st.OrganizationName)) s.OrganizationName = st.OrganizationName.Trim();
            if (st.StandardCapacity is { } sc) s.StandardCapacity = Math.Clamp(sc, 0, 400);
            if (st.PlanningCeilingPercent is { } pc) s.PlanningCeilingPercent = Math.Clamp(pc, 0, 200);
            if (st.MonthFactors is { Length: 12 } mf) s.SetMonthFactors(mf);
            else if (st.MonthFactors is not null) errors.Add("settings.monthFactors måste ha exakt 12 värden.");
            if (st.AutoWorkdays is { } aw) s.AutoWorkdays = aw;
        }

        // ---- Kontaktpersoner (v1.14) ----
        if (ds.Contacts is { Count: > 0 }) nContacts = await ApplyContactsAsync(db, ds.Contacts, errors);

        var teams = await db.Teams.ToListAsync();
        var resources = await db.Resources.Include(r => r.CapacityOverrides).Include(r => r.EmploymentPeriods)
            .Include(r => r.SkillLinks).Include(r => r.FocusLinks).AsSplitQuery().ToListAsync();
        // ---- Kompetenskatalogen (v1.16), före personerna så att deras kompetenser kopplas till den ----
        var catalog = await SkillCatalog.Index.LoadAsync(db);
        var nSkills = ds.Skills is { Count: > 0 } ? ApplySkills(db, ds.Skills, catalog, resources, errors) : 0;
        // ---- Fokusområden (v1.17), före personerna. De områdesansvariga sätts efter personerna. ----
        var focusAreas = await db.FocusAreas.Include(a => a.Resources).ThenInclude(l => l.Resource).AsSplitQuery().ToListAsync();
        var nFocus = ds.FocusAreas is { Count: > 0 } ? ApplyFocusAreas(db, ds.FocusAreas, focusAreas, errors) : 0;
        var objects = await db.Objects.ToListAsync();
        var assignments = await db.Assignments.Include(a => a.TimeCodes).Include(a => a.Applications)
            .Include(a => a.Skills).ThenInclude(l => l.Skill).AsSplitQuery().ToListAsync();
        var allocations = await db.Allocations.Include(a => a.Months).ToListAsync();
        var fields = await db.ApplicationFields.Include(f => f.Options).ToListAsync();
        var apps = await db.Applications.Include(a => a.FieldValues).Include(a => a.Contacts).AsSplitQuery().ToListAsync();

        // ---- Team ----
        foreach (var t in ds.Teams ?? [])
        {
            if (string.IsNullOrWhiteSpace(t.Name)) { errors.Add("Team utan namn hoppades över."); continue; }
            var team = teams.FirstOrDefault(x => Same(x.Name, t.Name));
            if (team is null)
            {
                team = new Team { Name = t.Name.Trim(), SortOrder = teams.Count + 1 };
                teams.Add(team);
                db.Teams.Add(team);
                nTeams++;
            }
            if (t.Lead is not null) team.Lead = t.Lead;
            if (t.Description is not null) team.Description = t.Description;
            if (!string.IsNullOrWhiteSpace(t.Color)) team.Color = t.Color;
            if (t.IsActive is { } ta) team.IsActive = ta;
            if (t.Page is { } page) await ApplyTeamPage(db, team, page, teams, errors);
        }

        // ---- Objekt ----
        foreach (var o in ds.Objects ?? [])
        {
            if (string.IsNullOrWhiteSpace(o.Name)) { errors.Add("Objekt utan namn hoppades över."); continue; }
            var obj = objects.FirstOrDefault(x => Same(x.Name, o.Name));
            if (obj is null)
            {
                obj = new WorkObject { Name = o.Name.Trim() };
                objects.Add(obj);
                db.Objects.Add(obj);
                nObj++;
            }
            if (o.Type is not null) obj.Type = ParseEnum(o.Type, obj.Type, errors, $"objekt '{o.Name}' type");
            if (o.Owner is not null) obj.Owner = o.Owner;
            if (o.BudgetHoursPerYear is { } b) obj.BudgetHoursPerYear = b;
            if (o.Description is not null) obj.Description = o.Description;
            if (!string.IsNullOrWhiteSpace(o.Color)) obj.Color = o.Color;
            if (o.IsActive is { } oa) obj.IsActive = oa;
            if (o.TimeCode is { } tc && TimeCodes.ApplyBase(obj, new TimeCodeRequest(tc.ProjKod, tc.VhtKod, tc.SpecKod, Description: tc.Description)) is { } codeError)
                errors.Add($"objekt '{o.Name}' timeCode: {codeError}");
        }

        // ---- Resurser ----
        foreach (var r in ds.Resources ?? [])
        {
            if (string.IsNullOrWhiteSpace(r.Name)) { errors.Add("Resurs utan namn hoppades över."); continue; }
            var res = resources.FirstOrDefault(x => Same(x.Name, r.Name));
            if (res is null)
            {
                res = new Resource { Name = r.Name.Trim(), SortOrder = resources.Count + 1 };
                resources.Add(res);
                db.Resources.Add(res);
                nRes++;
            }
            if (!string.IsNullOrWhiteSpace(r.Team))
            {
                var team = teams.FirstOrDefault(x => Same(x.Name, r.Team));
                if (team is null)
                {
                    team = new Team { Name = r.Team.Trim(), SortOrder = teams.Count + 1 };
                    teams.Add(team);
                    db.Teams.Add(team);
                    nTeams++;
                }
                res.Team = team;
            }
            if (r.Role is not null) res.Role = r.Role;
            if (r.Type is not null) res.Type = ParseEnum(r.Type, res.Type, errors, $"resurs '{r.Name}' type");
            if (r.CapacityPerMonth is { } c) res.CapacityPerMonth = c;
            if (r.EmploymentPercent is { } e) res.EmploymentPercent = Math.Clamp(e, 0, 100);
            if (ParseDate(r.StartDate, errors, $"resurs '{r.Name}' startDate") is { } sd) res.StartDate = sd;
            if (ParseDate(r.EndDate, errors, $"resurs '{r.Name}' endDate") is { } ed) res.EndDate = ed;
            if (r.Notes is not null) res.Notes = r.Notes;
            if (r.IsActive is { } ra) res.IsActive = ra;
            if (r.Profile is { } profile) await ApplyProfile(db, res, profile, resources, catalog, focusAreas, errors);
            if (r.EmploymentPeriods is { } dp)
            {
                var label = $"resurs '{r.Name}' employmentPeriods";
                var input = dp.Select(p => new EmploymentPeriodRequest(ParseDate(p.StartDate, errors, $"{label} startDate"),
                    ParseDate(p.EndDate, errors, $"{label} endDate"), p.Percent, p.Note)).ToList();
                if (Employment.Parse(input, out var periods) is { } periodError) errors.Add($"{label}: {periodError}");
                else Employment.Replace(db, res, periods);
            }

            foreach (var a in r.Absence ?? [])
            {
                if (a.Month is < 1 or > 12) { errors.Add($"Resurs '{r.Name}': ogiltig månad {a.Month} i absence."); continue; }
                var y = a.Year ?? year;
                var o = res.CapacityOverrides.FirstOrDefault(x => x.Year == y && x.Month == a.Month);
                if (o is null)
                {
                    o = new CapacityOverride { Year = y, Month = a.Month };
                    res.CapacityOverrides.Add(o);
                }
                o.Hours = Math.Max(0, a.Hours);
                if (a.Reason is not null) o.Reason = a.Reason;
            }
        }

        // ---- Områdesansvariga (v1.17): personerna finns nu, i filen eller i appen ----
        foreach (var d in ds.FocusAreas ?? [])
        {
            if (d.Responsible is null || FocusAreas.Find(focusAreas, d.Name) is not { } area) continue;
            var people = new List<Resource>();
            foreach (var name in d.Responsible.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                if (resources.FirstOrDefault(x => Same(x.Name, name)) is { } person) { if (!people.Contains(person)) people.Add(person); }
                else errors.Add($"fokusområde '{d.Name}' responsible: resursen '{name}' finns inte.");
            }
            FocusAreas.SetResponsible(db, area, people);
        }

        // ---- Applikationsfält och applikationer (v1.8) ----
        foreach (var f in ds.ApplicationFields ?? []) ApplyField(db, f, fields, errors);
        foreach (var a in ds.Applications ?? [])
            if (await ApplyApplication(db, a, apps, fields, teams, objects, errors)) nApps++;

        // ---- Uppdrag ----
        var maxPriority = assignments.Count == 0 ? 0 : assignments.Max(a => a.Priority);
        WorkObject? FindObject(string? name) => string.IsNullOrWhiteSpace(name) ? null : objects.FirstOrDefault(x => Same(x.Name, name));
        Assignment? FindAssignment(string name, string? objName)
        {
            var obj = FindObject(objName);
            return assignments.FirstOrDefault(a => Same(a.Name, name) &&
                (string.IsNullOrWhiteSpace(objName) || (obj is not null && (a.Object == obj || (obj.Id != 0 && a.ObjectId == obj.Id)))));
        }

        foreach (var a in ds.Assignments ?? [])
        {
            if (string.IsNullOrWhiteSpace(a.Name)) { errors.Add("Uppdrag utan namn hoppades över."); continue; }
            WorkObject? obj = null;
            if (!string.IsNullOrWhiteSpace(a.Object))
            {
                obj = FindObject(a.Object);
                if (obj is null)
                {
                    obj = new WorkObject
                    {
                        Name = a.Object.Trim(),
                        Type = a.Object.StartsWith("Projekt", StringComparison.OrdinalIgnoreCase) ? ObjectType.Projekt : ObjectType.Forvaltning,
                    };
                    objects.Add(obj);
                    db.Objects.Add(obj);
                    nObj++;
                }
            }
            var asg = FindAssignment(a.Name, a.Object);
            if (asg is null)
            {
                asg = new Assignment { Name = a.Name.Trim(), Priority = ++maxPriority };
                assignments.Add(asg);
                db.Assignments.Add(asg);
                nAsg++;
            }
            if (obj is not null) asg.Object = obj;
            if (a.EstimatedHours is { } eh) asg.EstimatedHours = Math.Max(0, eh);
            if (a.Priority is { } p) asg.Priority = p;
            if (a.Status is not null) asg.Status = ParseEnum(a.Status, asg.Status, errors, $"uppdrag '{a.Name}' status");
            if (ParseDate(a.StartDate, errors, $"uppdrag '{a.Name}' startDate") is { } sd) asg.StartDate = sd;
            if (ParseDate(a.EndDate, errors, $"uppdrag '{a.Name}' endDate") is { } ed) asg.EndDate = ed;
            if (a.Requester is not null) asg.Requester = a.Requester;
            if (a.Responsible is not null) asg.Responsible = a.Responsible;
            if (a.Description is not null) asg.Description = a.Description;
            if (a.TimeCodes is not null) ApplyTimeCodes(db, asg, a.TimeCodes, errors);
            if (a.Upgrade is { } up)
            {
                var field = fields.FirstOrDefault(f => Same(f.Name, up.Field));
                var option = field?.Options.FirstOrDefault(o => Same(o.Value, up.Value));
                if (option is null) errors.Add($"uppdrag '{a.Name}' upgrade: värdet '{up.Value}' finns inte i fältet '{up.Field}'.");
                else
                {
                    asg.UpgradeOption = option;
                    asg.UpgradeOptionId = option.Id == 0 ? null : option.Id;
                }
            }
            if (a.Applications is not null)
            {
                var wanted = new List<Application>();
                foreach (var name in a.Applications)
                {
                    var app = apps.FirstOrDefault(x => Same(x.Name, name));
                    if (app is null) errors.Add($"uppdrag '{a.Name}' applications: applikationen '{name}' finns inte (lägg den under \"applications\").");
                    else if (!wanted.Contains(app)) wanted.Add(app);
                }
                foreach (var link in asg.Applications.Where(l => wanted.All(w => w.Id == 0 || w.Id != l.ApplicationId)).ToList())
                {
                    asg.Applications.Remove(link);
                    db.ApplicationAssignments.Remove(link);
                }
                foreach (var app in wanted.Where(w => w.Id == 0 || asg.Applications.All(l => l.ApplicationId != w.Id)))
                    asg.Applications.Add(new ApplicationAssignment { Application = app, ApplicationId = app.Id });
            }
            if (a.Skills is not null)
            {
                var wanted = new List<(Skill Skill, bool Required)>();
                foreach (var need in a.Skills)
                {
                    if (SkillCatalog.CleanName(need.Name) is not { } name)
                    {
                        errors.Add($"uppdrag '{a.Name}' skills: en kompetens saknar namn.");
                        continue;
                    }
                    var skill = catalog.Resolve(name);
                    var i = wanted.FindIndex(w => w.Skill == skill);
                    if (i >= 0) wanted[i] = (skill, wanted[i].Required || need.Required == true);
                    else wanted.Add((skill, need.Required == true));
                }
                if (wanted.Count > SkillNeeds.MaxNeeds)
                {
                    errors.Add($"uppdrag '{a.Name}' skills: högst {SkillNeeds.MaxNeeds} kompetensbehov, resten hoppades över.");
                    wanted = wanted.Take(SkillNeeds.MaxNeeds).ToList();
                }
                bool SameSkill(AssignmentSkill l, Skill sk) => ReferenceEquals(l.Skill, sk) || (sk.Id != 0 && l.SkillId == sk.Id);
                foreach (var link in asg.Skills.Where(l => !wanted.Any(w => SameSkill(l, w.Skill))).ToList())
                {
                    asg.Skills.Remove(link);
                    db.AssignmentSkills.Remove(link);
                }
                var order = 1;
                foreach (var (skill, required) in wanted)
                {
                    var link = asg.Skills.FirstOrDefault(l => SameSkill(l, skill));
                    if (link is null) asg.Skills.Add(link = new AssignmentSkill { Skill = skill });
                    link.IsRequired = required;
                    link.SortOrder = order++;
                }
            }
        }

        // ---- Fördelningar (timmar per månad) ----
        foreach (var f in ds.Allocations ?? [])
        {
            var label = $"fördelning {f.Resource} → {f.Assignment}";
            var res = resources.FirstOrDefault(x => Same(x.Name, f.Resource));
            var asg = FindAssignment(f.Assignment, f.Object);
            if (res is null) { errors.Add($"{label}: resursen finns inte (lägg den under \"resources\")."); continue; }
            if (asg is null) { errors.Add($"{label}: uppdraget finns inte (lägg det under \"assignments\")."); continue; }
            if (f.Hours is not { Length: 12 }) { errors.Add($"{label}: hours måste ha exakt 12 värden (JAN–DEC)."); continue; }
            if (f.Hours.Any(h => h < 0)) { errors.Add($"{label}: negativa timmar är inte tillåtna."); continue; }

            var y = f.Year ?? year;
            var alloc = allocations.FirstOrDefault(x =>
                (x.Resource == res || (res.Id != 0 && x.ResourceId == res.Id)) &&
                (x.Assignment == asg || (asg.Id != 0 && x.AssignmentId == asg.Id)));
            if (alloc is null)
            {
                alloc = new Allocation { Resource = res, Assignment = asg };
                allocations.Add(alloc);
                db.Allocations.Add(alloc);
                nAlloc++;
            }
            if (f.Note is not null) alloc.Note = f.Note;
            for (var m = 1; m <= 12; m++)
            {
                var cell = alloc.Months.FirstOrDefault(x => x.Year == y && x.Month == m);
                if (cell is null)
                {
                    if (f.Hours[m - 1] == 0) continue;
                    cell = new AllocationMonth { Year = y, Month = m };
                    alloc.Months.Add(cell);
                }
                cell.Hours = f.Hours[m - 1];
                cell.UpdatedBy = "Import";
                cell.UpdatedAt = DateTime.UtcNow;
            }
            hours += f.Hours.Sum();
        }

        // ---- Kompetensmatrisen (v1.19), sist så att kompetenser, fokusområden och personer finns ----
        var nCompetency = ds.CompetencyModel is { } cm
            ? await CompetencyImport.ApplyDatasetAsync(db, cm, catalog, focusAreas, resources, errors) : 0;

        // Importen är allt-eller-inget: vid fel eller torrkörning rullas allt tillbaka.
        var apply = !dryRun && errors.Count == 0;
        if (apply)
        {
            db.ChangeLog.Add(new ChangeLogEntry
            {
                User = "Import", EntityType = "Import", Action = "Importerad",
                Summary = $"JSON-import {year}: {nTeams} nya team, {nRes} nya resurser, {nObj} nya objekt, " +
                          $"{nAsg} nya uppdrag, {ds.Allocations?.Count ?? 0} fördelningar, {hours} h" +
                          (ds.Applications is { Count: > 0 } ? $", {ds.Applications.Count} applikationer ({nApps} nya)" : "") +
                          (ds.Contacts is { Count: > 0 } ? $", {ds.Contacts.Count} kontaktpersoner ({nContacts} nya)" : "") +
                          (ds.Skills is { Count: > 0 } ? $", {ds.Skills.Count} kompetenser ({nSkills} nya)" : "") +
                          (ds.FocusAreas is { Count: > 0 } ? $", {ds.FocusAreas.Count} fokusområden ({nFocus} nya)" : "") +
                          (ds.CompetencyModel?.Nodes is { Count: > 0 } cn ? $", {cn.Count} områden i kompetensmatrisen ({nCompetency} nya)" : ""),
            });
            await db.SaveChangesAsync();
            await SkillCatalog.PruneAsync(db);
            await tx.CommitAsync();
        }
        else
        {
            await db.SaveChangesAsync();   // ger id:n/kontroller, rullas tillbaka nedan
            await tx.RollbackAsync();
        }

        return new DatasetImportResult(apply,
            ds.Teams?.Count ?? 0, ds.Resources?.Count ?? 0, ds.Objects?.Count ?? 0, ds.Assignments?.Count ?? 0,
            ds.Allocations?.Count ?? 0, nTeams, nRes, nObj, nAsg, nAlloc, hours, errors, ds.Applications?.Count ?? 0, nApps,
            ds.Contacts?.Count ?? 0, nContacts);
    }

    /// <summary>
    /// Kontaktregistret (v1.14): matchar på namn, skapar de som saknas och sätter ersättarna när alla finns.
    /// Returnerar antalet nya kontaktpersoner.
    /// </summary>
    private static async Task<int> ApplyContactsAsync(AppDbContext db, List<DatasetContactPerson> list, List<string> errors)
    {
        var contacts = await db.Contacts.ToListAsync();
        var added = 0;
        static string? Pick(string? value, string? current) => value is null ? current : value.Trim().Length == 0 ? null : value;

        var wanted = new List<(Contact Contact, DatasetContactPerson Row)>();
        foreach (var c in list)
        {
            var key = Services.Contacts.Key(c.Name);
            if (key.Length == 0) { errors.Add("Kontaktperson utan namn hoppades över."); continue; }
            var label = $"kontaktperson '{ApplicationViews.Clean(c.Name)}'";
            if (wanted.Any(w => Services.Contacts.Key(w.Contact.Name) == key)) { errors.Add($"{label} finns två gånger i filen."); continue; }
            var contact = contacts.FirstOrDefault(x => Services.Contacts.Key(x.Name) == key);
            var (error, v) = Services.Contacts.Clean(c.Name, Pick(c.Role, contact?.Role), Pick(c.Organization, contact?.Organization),
                Pick(c.Email, contact?.Email), Pick(c.Phone, contact?.Phone));
            if (error is not null) { errors.Add($"{label}: {error}"); continue; }
            // En befintlig kontaktperson behåller sitt namn (byt namn under Admin › Kontaktpersoner, så följer det med överallt).
            if (contact is null)
            {
                contact = new Contact { Name = v!.Name };
                contacts.Add(contact);
                db.Contacts.Add(contact);
                added++;
            }
            contact.Role = v!.Role;
            contact.Organization = v.Organization;
            contact.Email = v.Email;
            contact.Phone = v.Phone;
            wanted.Add((contact, c));
        }

        // Ersättarna sätts när alla kontaktpersoner finns, så att ordningen i filen inte spelar någon roll.
        foreach (var (contact, row) in wanted.Where(w => w.Row.Substitute is not null))
        {
            var label = $"kontaktperson '{contact.Name}'";
            if (row.Substitute!.Trim().Length == 0)
            {
                contact.Substitute = null;
                contact.SubstituteId = null;
                continue;
            }
            var sub = contacts.FirstOrDefault(x => Services.Contacts.Key(x.Name) == Services.Contacts.Key(row.Substitute));
            if (sub is null) errors.Add($"{label}: ersättaren '{row.Substitute.Trim()}' finns inte bland kontaktpersonerna.");
            else if (sub == contact) errors.Add($"{label}: en kontaktperson kan inte vara sin egen ersättare.");
            else contact.Substitute = sub;
        }

        // En ring av ersättare (A ersätts av B som ersätts av A) går inte att använda. Ringen bryts så att
        // provkörningen kan sparas och rullas tillbaka (importen sparas inte när det finns fel).
        foreach (var (contact, _) in wanted)
        {
            var seen = new HashSet<Contact> { contact };
            for (var cur = contact.Substitute; cur is not null; cur = cur.Substitute)
            {
                if (cur == contact)
                {
                    errors.Add($"kontaktperson '{contact.Name}': ersättarna går i ring.");
                    contact.Substitute = null;
                    contact.SubstituteId = null;
                    break;
                }
                if (!seen.Add(cur)) break;
            }
        }
        return added;
    }

    private static void ApplyField(AppDbContext db, DatasetApplicationField f, List<ApplicationField> fields, List<string> errors)
    {
        var name = ApplicationViews.Clean(f.Name);
        if (name is null) { errors.Add("Applikationsfält utan namn hoppades över."); return; }
        var label = $"applikationsfält '{name}'";
        if (name.Length > ApplicationViews.FieldNameMaxLength) { errors.Add($"{label}: namnet får vara högst {ApplicationViews.FieldNameMaxLength} tecken."); return; }
        var field = fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        if (field is null)
        {
            if (fields.Count >= ApplicationViews.MaxFields) { errors.Add($"{label}: högst {ApplicationViews.MaxFields} fält."); return; }
            field = new ApplicationField { Name = name, SortOrder = (fields.Count == 0 ? 0 : fields.Max(x => x.SortOrder)) + 1 };
            fields.Add(field);
            db.ApplicationFields.Add(field);
        }
        if (f.Type is not null) field.Type = ParseEnum(f.Type, field.Type, errors, $"{label} type");
        if (f.ShowInTable is { } show) field.ShowInTable = show;
        // Flera värden per applikation (v1.31), bara i listfält. Stängs aldrig av här, så att inga värden försvinner.
        if (f.Multiple == true && field.Type == ApplicationFieldType.Lista) field.Multiple = true;
        if (f.Eol?.Product is { } fieldProduct)
        {
            var product = fieldProduct.Trim().ToLowerInvariant();
            if (product.Length == 0) field.EolProduct = null;
            else if (EndOfLife.IsValidProduct(product)) field.EolProduct = product;
            else errors.Add($"{label} eol: ogiltigt produktnamn '{fieldProduct}'.");
        }
        // Värden läggs till, inget tas bort (de kan användas av applikationer).
        foreach (var raw in f.Options ?? [])
        {
            var value = ApplicationViews.Clean(raw);
            if (value is null) continue;
            if (value.Length > ApplicationViews.OptionMaxLength) { errors.Add($"{label}: värdet '{value[..20]}…' är för långt."); continue; }
            if (field.Options.Any(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase))) continue;
            field.Options.Add(new ApplicationFieldOption { Value = value, SortOrder = field.Options.Count + 1 });
        }
        foreach (var lc in f.Lifecycle ?? [])
        {
            var value = ApplicationViews.Clean(lc.Value);
            if (value is null) continue;
            if (field.Type != ApplicationFieldType.Lista) { errors.Add($"{label} lifecycle: bara listfält har livscykel."); break; }
            if (value.Length > ApplicationViews.OptionMaxLength) { errors.Add($"{label}: värdet '{value[..20]}…' är för långt."); continue; }
            var option = field.Options.FirstOrDefault(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase));
            if (option is null)
            {
                option = new ApplicationFieldOption { Value = value, SortOrder = field.Options.Count + 1 };
                field.Options.Add(option);
            }
            if (lc.Status is not null)
                option.Lifecycle = ParseEnum(lc.Status.Replace(" ", ""), option.Lifecycle, errors, $"{label} '{value}' status");
            if (lc.SupportEndsOn is not null)
                option.SupportEndsOn = lc.SupportEndsOn.Trim().Length == 0
                    ? null
                    : ParseDate(lc.SupportEndsOn, errors, $"{label} '{value}' supportEndsOn") ?? option.SupportEndsOn;
            if (lc.Eol is { } eol)
            {
                if (eol.Product is { } raw)
                {
                    var product = raw.Trim().ToLowerInvariant();
                    if (product.Length == 0) { option.EolProduct = null; option.EolRelease = null; }
                    else if (EndOfLife.IsValidProduct(product))
                    {
                        option.EolProduct = product;
                        option.EolRelease = string.IsNullOrWhiteSpace(eol.Release) ? null : eol.Release.Trim()[..Math.Min(40, eol.Release.Trim().Length)];
                    }
                    else errors.Add($"{label} '{value}' eol: ogiltigt produktnamn '{raw}'.");
                }
                if (eol.Paused is { } paused) option.EolPaused = paused;
                if (eol.Ignore is { } ignore) option.EolIgnore = ignore;
            }
        }
    }

    private static async Task<bool> ApplyApplication(AppDbContext db, DatasetApplication a, List<Application> apps,
        List<ApplicationField> fields, List<Team> teams, List<WorkObject> objects, List<string> errors)
    {
        var name = ApplicationViews.Clean(a.Name);
        if (name is null) { errors.Add("Applikation utan namn hoppades över."); return false; }
        var label = $"applikation '{name}'";
        if (name.Length > ApplicationViews.NameMaxLength) { errors.Add($"{label}: namnet får vara högst {ApplicationViews.NameMaxLength} tecken."); return false; }
        var app = apps.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
        var isNew = app is null;
        if (app is null)
        {
            app = new Application { Name = name };
            apps.Add(app);
            db.Applications.Add(app);
        }
        if (!string.IsNullOrWhiteSpace(a.Slug))
        {
            var slug = a.Slug.Trim().ToLowerInvariant();
            if (!Slugs.IsValid(slug)) errors.Add($"{label}.slug: '{a.Slug}' är ingen giltig adress (a–z, 0–9 och bindestreck).");
            else if (apps.Any(x => x != app && x.Slug == slug)) errors.Add($"{label}.slug: adressen {slug} används redan.");
            else if (app.Slug != slug)
            {
                if (app.Id != 0) await Slugs.ChangeAsync(db, Slugs.AppKind, app.Id, app.Slug, slug);
                app.Slug = slug;
            }
        }
        if (a.Team is not null)
        {
            if (string.IsNullOrWhiteSpace(a.Team)) app.TeamId = null;
            else if (teams.FirstOrDefault(t => string.Equals(t.Name, a.Team.Trim(), StringComparison.OrdinalIgnoreCase)) is { } team) app.Team = team;
            else errors.Add($"{label}.team: teamet '{a.Team}' finns inte (lägg det under \"teams\").");
        }
        if (a.Object is not null)
        {
            if (string.IsNullOrWhiteSpace(a.Object)) app.ObjectId = null;
            else if (objects.FirstOrDefault(o => string.Equals(o.Name, a.Object.Trim(), StringComparison.OrdinalIgnoreCase)) is { } obj) app.Object = obj;
            else errors.Add($"{label}.object: objektet '{a.Object}' finns inte (lägg det under \"objects\").");
        }
        if (a.DevOpsUrl is not null)
        {
            var url = ApplicationViews.Clean(a.DevOpsUrl);
            if (url is not null && !ApplicationViews.IsHttpUrl(url)) errors.Add($"{label}.devOpsUrl: '{a.DevOpsUrl}' är ingen giltig adress (https://).");
            else app.DevOpsUrl = url;
        }
        if (a.Description is not null)
        {
            var text = string.IsNullOrWhiteSpace(a.Description) ? null : a.Description.Trim();
            if (text?.Length > ApplicationViews.DescriptionMaxLength) errors.Add($"{label}.description: högst {ApplicationViews.DescriptionMaxLength} tecken.");
            else app.Description = text;
        }
        var (pk, pkText, pkError) = TimeCodes.CleanProjKodFields(a.ProjKod, a.ProjKodDescription, app.ProjKod, app.ProjKodDescription);
        if (pkError is not null) errors.Add($"{label}.projKod: {pkError}");
        else (app.ProjKod, app.ProjKodDescription) = (pk, pkText);
        if (a.IsActive is { } active) app.IsActive = active;
        foreach (var (fieldName, value) in a.Fields ?? [])
        {
            var field = fields.FirstOrDefault(f => string.Equals(f.Name, fieldName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (field is null) { errors.Add($"{label}.fields: fältet '{fieldName}' finns inte (lägg det under \"applicationFields\")."); continue; }
            if (ApplicationViews.SetValue(db, app, field, value) is { } err) errors.Add($"{label}.fields: {err}");
        }
        foreach (var (list, kind, key) in new[] { (a.ContactsIt, ContactKind.It, "contactsIt"), (a.ContactsBusiness, ContactKind.Verksamhet, "contactsBusiness") })
        {
            if (list is null) continue;
            var wanted = new List<ApplicationContact>();
            foreach (var c in list)
            {
                var cname = ApplicationViews.Clean(c.Name);
                if (cname is null) continue;
                var email = ApplicationViews.Clean(c.Email);
                if (cname.Length > ApplicationViews.ContactNameMaxLength) { errors.Add($"{label}.{key}: namnet '{cname[..20]}…' är för långt."); continue; }
                if (email is not null && !ApplicationViews.IsEmail(email)) { errors.Add($"{label}.{key}: '{email}' är ingen e-postadress."); continue; }
                if (wanted.Any(w => string.Equals(w.Name, cname, StringComparison.OrdinalIgnoreCase))) continue;
                var role = ApplicationViews.Clean(c.Role);
                wanted.Add(new ApplicationContact
                {
                    Name = cname, Role = role is { Length: > ApplicationViews.ContactNameMaxLength } ? role[..ApplicationViews.ContactNameMaxLength] : role,
                    Email = email, SortOrder = wanted.Count + 1,
                });
            }
            if (wanted.Count > ApplicationViews.MaxContacts) { errors.Add($"{label}.{key}: högst {ApplicationViews.MaxContacts} kontaktpersoner."); continue; }
            ApplicationViews.ReplaceContacts(db, app, kind, wanted, keepDetails: true);
        }
        return isNew;
    }

    private static void ApplyTimeCodes(AppDbContext db, Assignment asg, List<DatasetTimeCode> list, List<string> errors)
    {
        var label = $"uppdrag '{asg.Name}' timeCodes";
        var (codes, error) = TimeCodes.Clean(list.Select(c => new TimeCodeRequest(c.ProjKod, c.VhtKod, c.SpecKod, c.Label, c.IsDefault ?? false, c.Description)));
        if (error is not null) { errors.Add($"{label}: {error}"); return; }
        // Samma tidkod får finnas på flera uppdrag (v1.33.1).
        TimeCodes.Replace(db, asg, codes);
    }

    private static async Task ApplyTeamPage(AppDbContext db, Team team, DatasetTeamPage page, List<Team> teams, List<string> errors)
    {
        var label = $"team '{team.Name}' page";
        if (!string.IsNullOrWhiteSpace(page.Slug))
        {
            var slug = page.Slug.Trim().ToLowerInvariant();
            if (!Slugs.IsValid(slug)) errors.Add($"{label}.slug: '{page.Slug}' är ingen giltig adress (a–z, 0–9 och bindestreck).");
            else if (teams.Any(t => t != team && t.Slug == slug)) errors.Add($"{label}.slug: adressen {slug} används redan.");
            else if (team.Slug != slug)
            {
                if (team.Id != 0) await Slugs.ChangeAsync(db, Slugs.TeamKind, team.Id, team.Slug, slug);
                team.Slug = slug;
            }
        }
        if (page.About is not null) team.About = string.IsNullOrWhiteSpace(page.About) ? null : page.About.Trim();
        if (page.OrderInfo is not null) team.OrderInfo = string.IsNullOrWhiteSpace(page.OrderInfo) ? null : page.OrderInfo.Trim();
        if (page.HiddenSections is not null)
        {
            if (Sections.Unknown(page.HiddenSections, TeamPages.Sections) is { } u) errors.Add($"{label}.hiddenSections: okänd del '{u}'.");
            team.HiddenSections = Sections.Join(page.HiddenSections, TeamPages.Sections);
        }
        if (page.Layout is not null)
        {
            if (TeamLayout.Validate(page.Layout) is { } e) errors.Add($"{label}.layout: {e}");
            else team.PageLayout = TeamLayout.Serialize(page.Layout);
        }
        if (page.Links is not null)
        {
            var links = DatasetLinks(page.Links, TeamPages.MaxLinks, label, errors)
                .Select((l, i) => new TeamLink { Label = l.Label, Url = l.Url, SortOrder = i + 1 }).ToList();
            if (team.Id != 0) db.TeamLinks.RemoveRange(await db.TeamLinks.Where(x => x.TeamId == team.Id).ToListAsync());
            team.Links = links;
        }
    }

    /// <summary>Giltiga länkar ur filen. Ogiltiga adresser och länkar över gränsen blir fel i importrapporten.</summary>
    private static List<(string Label, string Url)> DatasetLinks(List<DatasetLink> links, int max, string label, List<string> errors)
    {
        var result = new List<(string Label, string Url)>();
        foreach (var l in links)
        {
            var url = (l.Url ?? "").Trim();
            if (!Endpoints.PageEndpoints.IsLinkUrl(url))
            {
                errors.Add($"{label}.links: '{l.Url}' är ingen giltig adress (https://, http:// eller mailto:).");
                continue;
            }
            var text = string.IsNullOrWhiteSpace(l.Label) ? url : l.Label.Trim();
            result.Add((text.Length > 80 ? text[..80] : text, url));
        }
        if (result.Count <= max) return result;
        errors.Add($"{label}.links: högst {max} länkar, resten hoppades över.");
        return result[..max];
    }

    /// <summary>
    /// Kompetenskatalogen (v1.16): lägger till kompetenser, sätter kategori och lägger till andra stavningar.
    /// En kompetens med samma nyckel får filens stavning, och personerna som har den får det nya namnet. Returnerar antalet nya.
    /// </summary>
    private static int ApplySkills(AppDbContext db, List<DatasetSkill> list, SkillCatalog.Index catalog, List<Resource> resources,
        List<string> errors)
    {
        var added = 0;
        var renamed = new HashSet<Skill>();
        foreach (var d in list)
        {
            var label = $"kompetens '{d.Name}'";
            if (SkillCatalog.CleanName(d.Name) is not { } name) { errors.Add("skills: en kompetens saknar namn."); continue; }
            if (name.Length > SkillCatalog.NameMaxLength) { errors.Add($"{label}: namnet får vara högst {SkillCatalog.NameMaxLength} tecken."); continue; }
            var skill = catalog.Find(name);
            if (skill is null)
            {
                skill = catalog.Resolve(name);
                added++;
            }
            else if (skill.Key == SkillCatalog.Key(name) && skill.Name != name)
            {
                skill.Name = name;
                renamed.Add(skill);
            }
            if (d.Category is not null)
            {
                var category = SkillCatalog.CleanCategory(d.Category, out var categoryError);
                if (categoryError is not null) errors.Add($"{label}: {categoryError}");
                else skill.Category = category;
            }
            if (d.Aliases is { Count: > 0 })
            {
                var (aliasError, aliases) = SkillCatalog.CleanAliases(skill, skill.Key,
                    skill.Aliases.Select(a => a.Name).Concat(d.Aliases), catalog);
                if (aliasError is not null) errors.Add($"{label}: {aliasError}");
                else
                {
                    SkillCatalog.SetAliases(db, skill, aliases);
                    catalog.Rebuild();
                }
            }
        }
        // Personerna har katalogens namn i texten.
        foreach (var r in resources.Where(r => r.SkillLinks.Any(l => l.Skill is { } s && renamed.Contains(s))))
            SkillCatalog.RewriteText(r);
        return added;
    }

    /// <summary>Lägger till och ändrar fokusområden (namn, beskrivning, aktiv). Returnerar antalet nya.</summary>
    private static int ApplyFocusAreas(AppDbContext db, List<DatasetFocusArea> list, List<FocusArea> areas, List<string> errors)
    {
        var added = 0;
        foreach (var d in list)
        {
            var label = $"fokusområde '{d.Name}'";
            if (FocusAreas.CleanName(d.Name) is not { } name) { errors.Add("focusAreas: ett fokusområde saknar namn."); continue; }
            if (name.Length > FocusAreas.NameMaxLength) { errors.Add($"{label}: namnet får vara högst {FocusAreas.NameMaxLength} tecken."); continue; }
            var area = areas.FirstOrDefault(a => FocusAreas.SameName(a.Name, name));
            if (area is null)
            {
                area = new FocusArea
                {
                    Name = name, Slug = FocusAreas.SlugFor(name, areas),
                    SortOrder = areas.Count == 0 ? 1 : areas.Max(a => a.SortOrder) + 1,
                };
                areas.Add(area);
                db.FocusAreas.Add(area);
                added++;
            }
            if (d.Description is not null)
            {
                var description = FocusAreas.CleanDescription(d.Description);
                if (description?.Length > FocusAreas.DescriptionMaxLength)
                    errors.Add($"{label}: beskrivningen får vara högst {FocusAreas.DescriptionMaxLength} tecken.");
                else area.Description = description;
            }
            if (d.IsActive is { } active) area.IsActive = active;
        }
        return added;
    }

    private static async Task ApplyProfile(AppDbContext db, Resource res, DatasetProfile p, List<Resource> resources,
        SkillCatalog.Index catalog, List<FocusArea> focusAreas, List<string> errors)
    {
        var label = $"resurs '{res.Name}' profile";
        if (!string.IsNullOrWhiteSpace(p.Slug))
        {
            var slug = p.Slug.Trim().ToLowerInvariant();
            if (!Slugs.IsValid(slug)) errors.Add($"{label}.slug: '{p.Slug}' är ingen giltig adress (a–z, 0–9 och bindestreck).");
            else if (resources.Any(r => r != res && r.Slug == slug)) errors.Add($"{label}.slug: adressen {slug} används redan.");
            else if (res.Slug != slug)
            {
                if (res.Id != 0) await Slugs.ChangeAsync(db, Slugs.PersonKind, res.Id, res.Slug, slug);
                res.Slug = slug;
            }
        }
        if (p.Status is not null)
        {
            var status = string.IsNullOrWhiteSpace(p.Status) ? null : p.Status.Trim();
            if (status?.Length > PersonPages.StatusMaxLength) errors.Add($"{label}.status: högst {PersonPages.StatusMaxLength} tecken.");
            res.Status = status;
            res.StatusUntil = null;
        }
        if (!string.IsNullOrWhiteSpace(p.StatusUntil))
        {
            if (DateTime.TryParse(p.StatusUntil, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var until))
                res.StatusUntil = until;
            else errors.Add($"{label}.statusUntil: '{p.StatusUntil}' är ingen tidpunkt.");
        }
        if (p.About is not null)
        {
            try
            {
                res.AboutHtml = RichText.Sanitize(p.About);
            }
            catch (RichText.TooLongException ex)
            {
                errors.Add($"{label}.about: {ex.Message}");
            }
        }
        if (p.Skills is not null)
        {
            var skills = PersonPages.CleanSkills(p.Skills);
            if (skills.Count > PersonPages.MaxSkills) errors.Add($"{label}.skills: högst {PersonPages.MaxSkills} kompetenser.");
            // Kopplas till katalogen (v1.16): en annan stavning blir kompetensen som finns, nya läggs till.
            SkillCatalog.SetSkills(db, res,
                skills.Select(x => x.Length > PersonPages.SkillMaxLength ? x[..PersonPages.SkillMaxLength].TrimEnd() : x), catalog);
        }
        if (p.FocusAreas is not null && FocusAreas.SetForPerson(db, res, p.FocusAreas, focusAreas) is { } focusError)
            errors.Add($"{label}.focusAreas: {focusError}");
        if (p.CoverColor is not null)
        {
            if (p.CoverColor.Length > 0 && !PersonPages.HexColor().IsMatch(p.CoverColor)) errors.Add($"{label}.coverColor: använd #rrggbb.");
            else res.CoverColor = p.CoverColor.Length == 0 ? null : p.CoverColor;
        }
        if (p.CoverPattern is not null)
        {
            var pattern = p.CoverPattern.Trim().ToLowerInvariant();
            if (pattern.Length > 0 && !PersonPages.Patterns.Contains(pattern)) errors.Add($"{label}.coverPattern: använd none, lines eller dots.");
            else res.CoverPattern = pattern.Length == 0 ? null : pattern;
        }
        if (p.HiddenSections is not null)
        {
            if (Sections.Unknown(p.HiddenSections, PersonPages.Sections) is { } u) errors.Add($"{label}.hiddenSections: okänd del '{u}'.");
            res.HiddenSections = Sections.Join(p.HiddenSections, PersonPages.Sections);
        }
        if (p.Links is not null)
        {
            var links = DatasetLinks(p.Links, PersonPages.MaxLinks, label, errors)
                .Select((l, i) => new PersonLink { Label = l.Label, Url = l.Url, SortOrder = i + 1 }).ToList();
            if (res.Id != 0) db.PersonLinks.RemoveRange(await db.PersonLinks.Where(x => x.ResourceId == res.Id).ToListAsync());
            res.Links = links;
        }
    }

    /// <summary>Exporterar hela databasen i samma format som importen läser (rundresa: exportera, redigera, importera).</summary>
    public static async Task<Dataset> ExportAsync(AppDbContext db, int year)
    {
        var st = await db.Settings.AsNoTracking().FirstAsync();
        var teams = await db.Teams.AsNoTracking().Include(t => t.Links).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
        var resources = await db.Resources.AsNoTracking().Include(r => r.Team).Include(r => r.CapacityOverrides)
            .Include(r => r.Links).Include(r => r.EmploymentPeriods).AsSplitQuery()
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();
        var objects = await db.Objects.AsNoTracking().OrderBy(o => o.Name).ToListAsync();
        var assignments = await db.Assignments.AsNoTracking().Include(a => a.Object).Include(a => a.TimeCodes)
            .Include(a => a.Applications).ThenInclude(l => l.Application)
            .Include(a => a.Skills).ThenInclude(l => l.Skill)
            .Include(a => a.UpgradeOption).ThenInclude(o => o!.Field)
            .AsSplitQuery().OrderBy(a => a.Priority).ToListAsync();
        var fields = await db.ApplicationFields.AsNoTracking().Include(f => f.Options).OrderBy(f => f.SortOrder).ThenBy(f => f.Name).ToListAsync();
        var apps = await db.Applications.AsNoTracking().Include(a => a.Team).Include(a => a.Object).Include(a => a.FieldValues)
            .ThenInclude(v => v.Field).Include(a => a.Contacts).AsSplitQuery().ToListAsync();
        var allocations = await db.Allocations.AsNoTracking().Include(a => a.Resource).Include(a => a.Assignment)
            .ThenInclude(a => a!.Object).Include(a => a.Months).ToListAsync();
        var registry = await db.Contacts.AsNoTracking().Include(c => c.Substitute).ToListAsync();
        var skills = await db.Skills.AsNoTracking().Include(s => s.Aliases).ToListAsync();
        var focusAreas = await db.FocusAreas.AsNoTracking().Include(a => a.Resources).ThenInclude(l => l.Resource)
            .AsSplitQuery().OrderBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync();
        // Personens egna fokusområden. De den är ansvarig för står under focusAreas.responsible.
        List<string>? FocusOf(Resource r)
        {
            var links = focusAreas.SelectMany(a => a.Resources.Where(l => l.ResourceId == r.Id).Select(l => (a, l))).ToList();
            return links.Count == 0 ? null : links.Where(x => !x.l.IsResponsible && x.a.IsActive)
                .OrderBy(x => x.l.SortOrder).Select(x => x.a.Name).ToList();
        }

        static string? D(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var allocs = new List<DatasetAllocation>();
        foreach (var a in allocations.OrderBy(a => a.Resource!.SortOrder).ThenBy(a => a.Resource!.Name).ThenBy(a => a.Assignment!.Priority))
        {
            var years = a.Months.Select(m => m.Year).Distinct().DefaultIfEmpty(year).Order();
            foreach (var y in years)
            {
                var hours = new int[12];
                foreach (var m in a.Months.Where(m => m.Year == y && m.Month is >= 1 and <= 12)) hours[m.Month - 1] = m.Hours;
                allocs.Add(new DatasetAllocation(a.Resource!.Name, a.Assignment!.Name, a.Assignment.Object?.Name, y, hours, a.Note));
            }
        }

        return new Dataset(
            year,
            new DatasetSettings(st.OrganizationName, st.StandardCapacity, st.PlanningCeilingPercent, st.GetMonthFactors(), st.AutoWorkdays),
            teams.Select(t => new DatasetTeam(t.Name, t.Lead, t.Description, t.Color, t.IsActive,
                new DatasetTeamPage(t.Slug, t.About, t.OrderInfo,
                    t.Links.Count == 0 ? null : t.Links.OrderBy(l => l.SortOrder).Select(l => new DatasetLink(l.Label, l.Url)).ToList(),
                    t.HiddenSections is null ? null : Sections.Parse(t.HiddenSections, TeamPages.Sections),
                    t.PageLayout is null ? null : TeamLayout.Parse(t.PageLayout)))).ToList(),
            resources.Select(r => new DatasetResource(r.Name, r.Team?.Name, r.Role, r.Type.ToString(), r.CapacityPerMonth,
                r.EmploymentPercent, D(r.StartDate), D(r.EndDate), r.Notes,
                r.CapacityOverrides.OrderBy(o => o.Year).ThenBy(o => o.Month)
                    .Select(o => new DatasetAbsence(o.Month, o.Hours, o.Reason, o.Year)).ToList(), r.IsActive,
                new DatasetProfile(r.Slug, r.Status,
                    r.StatusUntil?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), r.AboutHtml,
                    r.Skills is null ? null : PersonPages.SplitSkills(r.Skills), r.CoverColor, r.CoverPattern,
                    r.HiddenSections is null ? null : Sections.Parse(r.HiddenSections, PersonPages.Sections),
                    r.Links.Count == 0 ? null : r.Links.OrderBy(l => l.SortOrder).Select(l => new DatasetLink(l.Label, l.Url)).ToList(),
                    FocusOf(r)),
                r.EmploymentPeriods.Count == 0 ? null : Employment.Ordered(r.EmploymentPeriods)
                    .Select(p => new DatasetEmploymentPeriod(D(p.StartDate), D(p.EndDate), p.Percent, p.Note)).ToList())).ToList(),
            objects.Select(o => new DatasetObject(o.Name, o.Type.ToString(), o.Owner, o.BudgetHoursPerYear, o.Description, o.Color, o.IsActive,
                BaseCodeDto.From(o) is { } c ? new DatasetTimeCode(c.ProjKod, c.VhtKod, c.SpecKod, Description: c.Description) : null)).ToList(),
            assignments.Select(a => new DatasetAssignment(a.Name, a.Object?.Name, a.EstimatedHours, a.Priority, a.Status.ToString(),
                D(a.StartDate), D(a.EndDate), a.Requester, a.Responsible, a.Description,
                a.TimeCodes.Count == 0 ? null : TimeCodes.Ordered(a.TimeCodes)
                    .Select(c => new DatasetTimeCode(c.ProjKod, c.VhtKod, c.SpecKod, c.Label, c.IsDefault ? true : null, c.Description)).ToList(),
                a.Applications.Count == 0 ? null : a.Applications.Select(l => l.Application!.Name).Order(ApplicationViews.Swedish).ToList(),
                a.UpgradeOption is { } uo ? new DatasetUpgrade(uo.Field!.Name, uo.Value) : null,
                a.Skills.Count == 0 ? null : a.Skills.OrderByDescending(l => l.IsRequired).ThenBy(l => l.SortOrder)
                    .Select(l => new DatasetAssignmentSkill(l.Skill!.Name, l.IsRequired ? true : null)).ToList())).ToList(),
            allocs,
            fields.Select(f => new DatasetApplicationField(f.Name, f.Type.ToString(), f.ShowInTable,
                f.Options.Count == 0 ? null : f.Options.OrderBy(o => o.SortOrder).ThenBy(o => o.Value).Select(o => o.Value).ToList(),
                LifecycleOf(f), f.EolProduct is null ? null : new DatasetEol(f.EolProduct), f.Multiple ? true : null)).ToList(),
            apps.OrderBy(a => a.Name, ApplicationViews.Swedish).Select(a => new DatasetApplication(a.Name, a.Slug, a.Team?.Name,
                a.Object?.Name, a.DevOpsUrl, a.Description, a.IsActive,
                a.FieldValues.Count == 0 ? null : a.FieldValues.OrderBy(v => v.Field!.SortOrder).ToDictionary(v => v.Field!.Name, v => (string?)v.Value),
                Contacts(a, ContactKind.It), Contacts(a, ContactKind.Verksamhet), a.ProjKod, a.ProjKodDescription)).ToList(),
            registry.Count == 0 ? null : registry.OrderBy(c => c.Name, ApplicationViews.Swedish)
                .Select(c => new DatasetContactPerson(c.Name, c.Role, c.Organization, c.Email, c.Phone, c.Substitute?.Name)).ToList(),
            skills.Count == 0 ? null : skills.OrderBy(s => s.Name, ApplicationViews.Swedish)
                .Select(s => new DatasetSkill(s.Name, s.Category,
                    s.Aliases.Count == 0 ? null : s.Aliases.Select(a => a.Name).Order(ApplicationViews.Swedish).ToList())).ToList(),
            focusAreas.Count == 0 ? null : focusAreas.Select(a => new DatasetFocusArea(a.Name, a.Description, a.IsActive ? null : false,
                a.Resources.Where(l => l.IsResponsible).Select(l => l.Resource!.Name).Order(ApplicationViews.Swedish).ToList() is { Count: > 0 } rs
                    ? rs : null)).ToList(),
            await CompetencyImport.ExportAsync(db));
    }

    private static List<DatasetOptionLifecycle>? LifecycleOf(ApplicationField f)
    {
        var list = f.Options.Where(o => o.Lifecycle != OptionLifecycle.Aktuell || o.SupportEndsOn is not null ||
                                        o.EolProduct is not null || o.EolPaused || o.EolIgnore)
            .OrderBy(o => o.SortOrder).ThenBy(o => o.Value)
            .Select(o => new DatasetOptionLifecycle(o.Value, o.Lifecycle.ToString(),
                o.SupportEndsOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                o.EolProduct is null && !o.EolPaused && !o.EolIgnore ? null
                    : new DatasetEol(o.EolProduct, o.EolRelease, o.EolPaused ? true : null, o.EolIgnore ? true : null))).ToList();
        return list.Count == 0 ? null : list;
    }

    private static List<DatasetContact>? Contacts(Application a, ContactKind kind)
    {
        var list = a.Contacts.Where(c => c.Kind == kind).OrderBy(c => c.SortOrder)
            .Select(c => new DatasetContact(c.Name, c.Role, c.Email)).ToList();
        return list.Count == 0 ? null : list;
    }

    private static string Norm(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant();

    /// <summary>Tolerant enum-tolkning: ignorerar skiftläge och å/ä/ö ("Pågående" = Pagaende, "Förvaltning" = Forvaltning).</summary>
    private static T ParseEnum<T>(string value, T fallback, List<string> errors, string label) where T : struct, Enum
    {
        foreach (var n in Enum.GetNames<T>())
            if (Norm(n) == Norm(value.Trim())) return Enum.Parse<T>(n);
        errors.Add($"{label}: okänt värde '{value}'. Tillåtna: {string.Join(", ", Enum.GetNames<T>())}.");
        return fallback;
    }

    private static DateOnly? ParseDate(string? s, List<string> errors, string label)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateOnly.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        errors.Add($"{label}: '{s}' är inget datum (använd ÅÅÅÅ-MM-DD).");
        return null;
    }
}
