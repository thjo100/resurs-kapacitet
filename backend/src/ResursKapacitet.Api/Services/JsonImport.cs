using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

public record DatasetSettings(string? OrganizationName, int? StandardCapacity, int? PlanningCeilingPercent, double[]? MonthFactors);
public record DatasetLink(string Label, string Url);
/// <summary>Teamsidan (v1.7). Valfri – saknas den lämnas sidan orörd.</summary>
public record DatasetTeamPage(string? Slug, string? About, string? OrderInfo, List<DatasetLink>? Links, List<string>? HiddenSections);
public record DatasetTeam(string Name, string? Lead, string? Description, string? Color, bool? IsActive = null,
    DatasetTeamPage? Page = null);
public record DatasetAbsence(int Month, int Hours, string? Reason, int? Year);
/// <summary>Personsidan (v1.7). Valfri – saknas den lämnas sidan orörd. Profilbilden följer inte med (finns i backupen).</summary>
public record DatasetProfile(string? Slug, string? Status, string? StatusUntil, string? About, List<string>? Skills,
    string? CoverColor, string? CoverPattern, List<string>? HiddenSections);
public record DatasetResource(
    string Name, string? Team, string? Role, string? Type, int? CapacityPerMonth, int? EmploymentPercent,
    string? StartDate, string? EndDate, string? Notes, List<DatasetAbsence>? Absence, bool? IsActive = null,
    DatasetProfile? Profile = null);
public record DatasetObject(string Name, string? Type, string? Owner, int? BudgetHoursPerYear, string? Description, string? Color, bool? IsActive = null);
public record DatasetAssignment(
    string Name, string? Object, int? EstimatedHours, int? Priority, string? Status, string? StartDate,
    string? EndDate, string? Requester, string? Responsible, string? Description);
public record DatasetAllocation(string Resource, string Assignment, string? Object, int? Year, int[] Hours, string? Note);

/// <summary>Hela verksamhetsdatan i ett JSON-dokument. Alla delar är valfria.</summary>
public record Dataset(
    int? Year, DatasetSettings? Settings, List<DatasetTeam>? Teams, List<DatasetResource>? Resources,
    List<DatasetObject>? Objects, List<DatasetAssignment>? Assignments, List<DatasetAllocation>? Allocations);

public record DatasetImportResult(
    bool Applied, int Teams, int Resources, int Objects, int Assignments, int Allocations,
    int NewTeams, int NewResources, int NewObjects, int NewAssignments, int NewAllocations, int Hours,
    List<string> Errors);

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
        int nTeams = 0, nRes = 0, nObj = 0, nAsg = 0, nAlloc = 0, hours = 0;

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
        }

        var teams = await db.Teams.ToListAsync();
        var resources = await db.Resources.Include(r => r.CapacityOverrides).ToListAsync();
        var objects = await db.Objects.ToListAsync();
        var assignments = await db.Assignments.ToListAsync();
        var allocations = await db.Allocations.Include(a => a.Months).ToListAsync();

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
            if (r.Profile is { } profile) await ApplyProfile(db, res, profile, resources, errors);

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

        // Importen är allt-eller-inget: vid fel eller torrkörning rullas allt tillbaka.
        var apply = !dryRun && errors.Count == 0;
        if (apply)
        {
            db.ChangeLog.Add(new ChangeLogEntry
            {
                User = "Import", EntityType = "Import", Action = "Importerad",
                Summary = $"JSON-import {year}: {nTeams} nya team, {nRes} nya resurser, {nObj} nya objekt, " +
                          $"{nAsg} nya uppdrag, {ds.Allocations?.Count ?? 0} fördelningar, {hours} h",
            });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        else
        {
            await db.SaveChangesAsync();   // ger id:n/kontroller, rullas tillbaka nedan
            await tx.RollbackAsync();
        }

        return new DatasetImportResult(apply,
            ds.Teams?.Count ?? 0, ds.Resources?.Count ?? 0, ds.Objects?.Count ?? 0, ds.Assignments?.Count ?? 0,
            ds.Allocations?.Count ?? 0, nTeams, nRes, nObj, nAsg, nAlloc, hours, errors);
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
        if (page.Links is not null)
        {
            var links = new List<TeamLink>();
            foreach (var l in page.Links)
            {
                if (!Endpoints.PageEndpoints.IsLinkUrl((l.Url ?? "").Trim()))
                {
                    errors.Add($"{label}.links: '{l.Url}' är ingen giltig adress (https://, http:// eller mailto:).");
                    continue;
                }
                links.Add(new TeamLink { Label = string.IsNullOrWhiteSpace(l.Label) ? l.Url.Trim() : l.Label.Trim(), Url = l.Url.Trim(), SortOrder = links.Count + 1 });
            }
            if (team.Id != 0) db.TeamLinks.RemoveRange(await db.TeamLinks.Where(x => x.TeamId == team.Id).ToListAsync());
            team.Links = links;
        }
    }

    private static async Task ApplyProfile(AppDbContext db, Resource res, DatasetProfile p, List<Resource> resources, List<string> errors)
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
            res.Skills = skills.Count == 0 ? null : string.Join('\n', skills.Select(x => x.Length > PersonPages.SkillMaxLength ? x[..PersonPages.SkillMaxLength] : x));
        }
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
    }

    /// <summary>Exporterar hela databasen i samma format som importen läser (rundresa: exportera, redigera, importera).</summary>
    public static async Task<Dataset> ExportAsync(AppDbContext db, int year)
    {
        var st = await db.Settings.AsNoTracking().FirstAsync();
        var teams = await db.Teams.AsNoTracking().Include(t => t.Links).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
        var resources = await db.Resources.AsNoTracking().Include(r => r.Team).Include(r => r.CapacityOverrides)
            .OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();
        var objects = await db.Objects.AsNoTracking().OrderBy(o => o.Name).ToListAsync();
        var assignments = await db.Assignments.AsNoTracking().Include(a => a.Object).OrderBy(a => a.Priority).ToListAsync();
        var allocations = await db.Allocations.AsNoTracking().Include(a => a.Resource).Include(a => a.Assignment)
            .ThenInclude(a => a!.Object).Include(a => a.Months).ToListAsync();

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
            new DatasetSettings(st.OrganizationName, st.StandardCapacity, st.PlanningCeilingPercent, st.GetMonthFactors()),
            teams.Select(t => new DatasetTeam(t.Name, t.Lead, t.Description, t.Color, t.IsActive,
                new DatasetTeamPage(t.Slug, t.About, t.OrderInfo,
                    t.Links.Count == 0 ? null : t.Links.OrderBy(l => l.SortOrder).Select(l => new DatasetLink(l.Label, l.Url)).ToList(),
                    t.HiddenSections is null ? null : Sections.Parse(t.HiddenSections, TeamPages.Sections)))).ToList(),
            resources.Select(r => new DatasetResource(r.Name, r.Team?.Name, r.Role, r.Type.ToString(), r.CapacityPerMonth,
                r.EmploymentPercent, D(r.StartDate), D(r.EndDate), r.Notes,
                r.CapacityOverrides.OrderBy(o => o.Year).ThenBy(o => o.Month)
                    .Select(o => new DatasetAbsence(o.Month, o.Hours, o.Reason, o.Year)).ToList(), r.IsActive,
                new DatasetProfile(r.Slug, r.Status,
                    r.StatusUntil?.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), r.AboutHtml,
                    r.Skills is null ? null : PersonPages.SplitSkills(r.Skills), r.CoverColor, r.CoverPattern,
                    r.HiddenSections is null ? null : Sections.Parse(r.HiddenSections, PersonPages.Sections)))).ToList(),
            objects.Select(o => new DatasetObject(o.Name, o.Type.ToString(), o.Owner, o.BudgetHoursPerYear, o.Description, o.Color, o.IsActive)).ToList(),
            assignments.Select(a => new DatasetAssignment(a.Name, a.Object?.Name, a.EstimatedHours, a.Priority, a.Status.ToString(),
                D(a.StartDate), D(a.EndDate), a.Requester, a.Responsible, a.Description)).ToList(),
            allocs);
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
