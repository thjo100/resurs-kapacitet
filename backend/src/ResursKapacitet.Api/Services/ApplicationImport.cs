using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Kolumnernas betydelse: name, team, object, devops, description, contactsIt, contactsBusiness, projKod, vhtKod,
/// specKod, field:{id}, newField:{namn} (bara Admin) eller skip.
/// RowOptions gäller en rad (radnumret som i granskningen): objekt och vad som händer när inget uppdrag har tidkoden
/// ("create" = skapa uppdrag i backloggen, "none" = spara utan uppdrag, eller ett uppdrags id).
/// </summary>
public record MatrixImportRequest(
    List<string> Columns, List<List<string>> Rows, int? TeamId = null, int? ObjectId = null,
    Dictionary<int, MatrixRowOption>? RowOptions = null, bool DryRun = true);

public record MatrixRowOption(int? ObjectId = null, string? Assignment = null);

/// <summary>
/// Resultat per rad. Status: Ny, Uppdateras, Oförändrad eller Fel. AssignmentState: linked (redan kopplad),
/// link (kopplas), missing (inget uppdrag har tidkoden), create, none, existing (kopplas till valt uppdrag) eller null.
/// </summary>
public record MatrixRowResult(
    int Row, string? Name, string Status, List<string> Changes, List<string> Warnings, string? Error, string? TimeCode,
    string? AssignmentState, int? AssignmentId, string? AssignmentName, List<string> KeptAssignments, int? ObjectId,
    string? ObjectName, bool IsNew);

public record MatrixImportResult(
    int Rows, int New, int Updated, int Unchanged, int Errors, int Warnings, int Links, List<string> NewAssignments,
    List<string> NewValues, List<string> NewFields, List<MatrixRowResult> Items, bool Applied);

/// <summary>
/// Import av teamens uppdragsmatriser (Excel eller Word, inklistrade). Applikationer matchas på namn och uppdatereras
/// med de kolumner som är kopplade. Tomma celler lämnar värdet orört och inget tas bort.
/// ProjKod + VHTKod (+ SpecKod om den finns) bildar en tidkod: finns ett uppdrag med tidkoden kopplas applikationen till det.
/// </summary>
public static class ApplicationImport
{
    public const int MaxRows = 1000;

    public static async Task<(MatrixImportResult? Result, string? Error)> RunAsync(AppDbContext db, MatrixImportRequest req,
        ClaimsPrincipal user, bool isAdmin)
    {
        var columns = req.Columns.Select(c => (c ?? "skip").Trim()).ToList();
        if (req.Rows.Count == 0) return (null, "Inga rader att importera.");
        if (req.Rows.Count > MaxRows) return (null, $"Högst {MaxRows} rader åt gången.");
        if (columns.Count(c => c == "name") != 1) return (null, "Koppla exakt en kolumn till Namn.");
        foreach (var dup in new[] { "team", "object", "devops", "description", "contactsIt", "contactsBusiness", "projKod", "vhtKod", "specKod" })
            if (columns.Count(c => c == dup) > 1) return (null, "Samma fält är kopplat till två kolumner.");
        if (columns.Where(c => c.StartsWith("field:")).GroupBy(c => c).Any(g => g.Count() > 1))
            return (null, "Samma fält är kopplat till två kolumner.");
        if (!isAdmin && columns.Any(c => c.StartsWith("newField:")))
            return (null, "Bara admin kan lägga till nya fält. Koppla kolumnen till ett befintligt fält eller hoppa över den.");
        // Tidkoden: ProjKod och VHTKod behövs, SpecKod är valfri.
        var hasCode = columns.Contains("projKod") && columns.Contains("vhtKod");
        if (!hasCode && new[] { "projKod", "vhtKod", "specKod" }.Any(columns.Contains))
            return (null, "Koppla kolumnerna för tidkoden: ProjKod och VHTKod, och SpecKod om den finns.");

        var teams = await db.Teams.ToListAsync();
        var objects = await db.Objects.ToListAsync();
        if (req.TeamId is { } dt && teams.All(t => t.Id != dt)) return (null, "Teamet finns inte.");
        if (req.ObjectId is { } dob && objects.All(o => o.Id != dob)) return (null, "Objektet finns inte.");

        var fields = await db.ApplicationFields.Include(f => f.Options).ToListAsync();
        var newFields = new List<string>();
        var fieldOf = new Dictionary<int, ApplicationField>();
        for (var i = 0; i < columns.Count; i++)
        {
            var c = columns[i];
            if (c.StartsWith("field:"))
            {
                var f = int.TryParse(c[6..], out var fid) ? fields.FirstOrDefault(x => x.Id == fid) : null;
                if (f is null) return (null, "Ett av fälten finns inte längre. Ladda om sidan.");
                fieldOf[i] = f;
            }
            else if (c.StartsWith("newField:"))
            {
                var name = ApplicationViews.Clean(c[9..]);
                if (name is null || name.Length > ApplicationViews.FieldNameMaxLength) return (null, "Ogiltigt namn på nytt fält.");
                var f = fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (f is null)
                {
                    f = new ApplicationField { Name = name, SortOrder = (fields.Count == 0 ? 0 : fields.Max(x => x.SortOrder)) + 1 };
                    fields.Add(f);
                    db.ApplicationFields.Add(f);
                    newFields.Add(name);
                }
                fieldOf[i] = f;
            }
        }

        var apps = await db.Applications.Include(a => a.FieldValues).Include(a => a.Contacts).Include(a => a.Assignments)
            .AsSplitQuery().ToListAsync();
        var assignments = await db.Assignments.Include(a => a.TimeCodes).ToListAsync();
        var maxPriority = assignments.Count == 0 ? 0 : assignments.Max(a => a.Priority);
        var created = new Dictionary<string, Assignment>();
        var newAssignments = new List<string>();
        var newValues = new List<string>();
        var items = new List<MatrixRowResult>();
        var touched = new List<(Application App, bool IsNew, List<string> Changes)>();
        // Samma applikation kan stå på flera rader (en per uppdrag). Raderna läggs ihop.
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var createdApps = new HashSet<Application>();
        var links = 0;

        string Cell(List<string> row, string key)
        {
            var i = columns.IndexOf(key);
            return i >= 0 && i < row.Count ? (row[i] ?? "").Trim() : "";
        }

        for (var r = 0; r < req.Rows.Count; r++)
        {
            var row = req.Rows[r];
            var rowNo = r + 2; // Rad 1 är rubrikerna.
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            var option = req.RowOptions?.GetValueOrDefault(rowNo);
            var warnings = new List<string>();
            var changes = new List<string>();
            MatrixRowResult Fail(string? name, string error) =>
                new(rowNo, name, "Fel", [], [], error, null, null, null, null, [], null, null, false);

            var name = ApplicationViews.Clean(Cell(row, "name"));
            if (name is null) { items.Add(Fail(null, "Namn saknas. Raden hoppas över.")); continue; }
            if (name.Length > ApplicationViews.NameMaxLength) { items.Add(Fail(name, "Namnet är för långt. Raden hoppas över.")); continue; }
            if (seen.TryGetValue(name, out var firstRow)) warnings.Add($"Samma applikation som på rad {firstRow}. Raderna läggs ihop.");
            else seen[name] = rowNo;

            var app = apps.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (app is null)
            {
                app = new Application { Name = name };
                apps.Add(app);
                createdApps.Add(app);
                db.Applications.Add(app);
            }
            // Nya applikationer visar inga ändringar, bara att de skapas.
            var isNew = createdApps.Contains(app);

            // Team: kolumnen, annars valt team för nya applikationer och för dem som saknar team.
            var teamCell = Cell(row, "team");
            Team? team = null;
            if (teamCell.Length > 0)
            {
                team = teams.FirstOrDefault(t => string.Equals(t.Name, teamCell, StringComparison.OrdinalIgnoreCase) ||
                                                 string.Equals(t.Slug, teamCell, StringComparison.OrdinalIgnoreCase));
                if (team is null) warnings.Add($"Teamet {teamCell} finns inte. Teamet ändras inte.");
            }
            else if (req.TeamId is { } tid && app.TeamId is null) team = teams.First(t => t.Id == tid);
            if (team is not null && app.TeamId != team.Id)
            {
                if (!isNew) changes.Add($"Team: {teams.FirstOrDefault(t => t.Id == app.TeamId)?.Name ?? "–"} → {team.Name}");
                app.TeamId = team.Id;
            }

            // Objekt: val på raden, kolumnen, annars valt objekt för nya och dem som saknar objekt.
            var objectCell = Cell(row, "object");
            WorkObject? obj = null;
            if (option?.ObjectId is { } rowObj) obj = objects.FirstOrDefault(o => o.Id == rowObj);
            else if (objectCell.Length > 0)
            {
                obj = objects.FirstOrDefault(o => string.Equals(o.Name, objectCell, StringComparison.OrdinalIgnoreCase));
                if (obj is null) warnings.Add($"Objektet {objectCell} finns inte. Objektet ändras inte.");
            }
            else if (req.ObjectId is { } oid && app.ObjectId is null) obj = objects.First(o => o.Id == oid);
            if (obj is not null && app.ObjectId != obj.Id)
            {
                if (!isNew) changes.Add($"Objekt: {objects.FirstOrDefault(o => o.Id == app.ObjectId)?.Name ?? "–"} → {obj.Name}");
                app.ObjectId = obj.Id;
            }

            var devOps = ApplicationViews.Clean(Cell(row, "devops"));
            if (devOps is not null)
            {
                if (!ApplicationViews.IsHttpUrl(devOps)) warnings.Add("Länken till DevOps börjar inte med https:// och hoppas över.");
                else if (app.DevOpsUrl != devOps)
                {
                    if (!isNew) changes.Add("DevOps-länken ändras");
                    app.DevOpsUrl = devOps;
                }
            }

            var description = Cell(row, "description");
            if (description.Length > 0 && app.Description != description)
            {
                if (description.Length > ApplicationViews.DescriptionMaxLength) warnings.Add("Beskrivningen är för lång och hoppas över.");
                else
                {
                    if (!isNew) changes.Add("beskrivningen ändras");
                    app.Description = description;
                }
            }

            foreach (var (i, field) in fieldOf)
            {
                var cell = i < row.Count ? row[i] : null;
                // Flera värden (v1.31): avgränsade med semikolon eller ett per rad i cellen.
                var value = field is { Type: ApplicationFieldType.Lista, Multiple: true }
                    ? ApplicationViews.Display(ApplicationViews.JoinValues(ApplicationViews.SplitValues(cell)), "; ")
                    : ApplicationViews.Clean(cell);
                if (value is null || value is "–" or "-") continue;
                var old = ApplicationViews.Display(app.FieldValues.FirstOrDefault(v => v.Field == field || (field.Id != 0 && v.FieldId == field.Id))?.Value, "; ");
                if (string.Equals(old, value, StringComparison.OrdinalIgnoreCase)) continue;
                var isNewOption = field.Type == ApplicationFieldType.Lista && ApplicationViews.SplitValues(value)
                    .Any(part => field.Options.All(o => !string.Equals(o.Value, part, StringComparison.OrdinalIgnoreCase)));
                var added = new List<string>();
                if (ApplicationViews.SetValue(db, app, field, value, added) is { } err) { warnings.Add(err + " Värdet hoppas över."); continue; }
                if (isNewOption && field.Id != 0)
                    warnings.Add($"Värdet ”{value}” finns inte för {field.Name} och läggs till som nytt värde.");
                newValues.AddRange(added.Where(a => !newValues.Contains(a)));
                if (!isNew) changes.Add($"{field.Name}: {old ?? "–"} → {value}");
            }

            foreach (var (key, kind, label) in new[] { ("contactsIt", ContactKind.It, "Kontaktpersoner IT"), ("contactsBusiness", ContactKind.Verksamhet, "Kontaktpersoner verksamheten") })
            {
                var cell = Cell(row, key);
                if (cell.Length == 0) continue;
                var names = ApplicationViews.SplitNames(cell);
                var tooLong = names.FirstOrDefault(n => n.Length > ApplicationViews.ContactNameMaxLength);
                if (tooLong is not null) { warnings.Add($"{label}: namnet {tooLong[..20]}… är för långt och hoppas över."); continue; }
                var old = ApplicationViews.Names(app.Contacts, kind);
                if (string.Equals(old, string.Join(", ", names), StringComparison.OrdinalIgnoreCase)) continue;
                ApplicationViews.ReplaceContacts(db, app, kind,
                    names.Select((n, idx) => new ApplicationContact { Name = n, SortOrder = idx + 1 }).ToList(), keepDetails: true);
                if (!isNew) changes.Add($"{label}: {(old.Length == 0 ? "–" : old)} → {string.Join(", ", names)}");
            }

            // Tidkoden kopplar applikationen till uppdraget som har den.
            string? timeCode = null, state = null, asgName = null;
            int? asgId = null;
            var kept = new List<string>();
            if (hasCode)
            {
                var p = TimeCodes.CleanPart(Cell(row, "projKod"));
                var v = TimeCodes.CleanPart(Cell(row, "vhtKod"));
                var s = TimeCodes.CleanPart(Cell(row, "specKod"));
                if (p.Length + v.Length + s.Length > 0)
                {
                    var codeError = TimeCodes.PartError("ProjKod", p) ?? TimeCodes.PartError("VHTKod", v) ?? TimeCodes.PartError("SpecKod", s);
                    if (codeError is not null) warnings.Add($"Tidkoden hoppas över: {codeError}");
                    else
                    {
                        timeCode = TimeCodes.Text(p, v, s);
                        var target = assignments.FirstOrDefault(a => a.TimeCodes.Any(c => c.ProjKod == p && c.VhtKod == v && c.SpecKod == s))
                                     ?? created.GetValueOrDefault(timeCode);
                        if (target is not null) state = "link";
                        else
                        {
                            var choice = option?.Assignment ?? "create";
                            if (choice == "none") state = "none";
                            else if (int.TryParse(choice, out var chosenId))
                            {
                                target = assignments.FirstOrDefault(a => a.Id == chosenId);
                                if (target is null) warnings.Add("Det valda uppdraget finns inte.");
                                else
                                {
                                    state = "existing";
                                    target.TimeCodes.Add(new AssignmentTimeCode
                                    {
                                        ProjKod = p, VhtKod = v, SpecKod = s, IsDefault = target.TimeCodes.Count == 0,
                                        SortOrder = target.TimeCodes.Count + 1,
                                    });
                                }
                            }
                            else
                            {
                                state = "create";
                                target = new Assignment
                                {
                                    Name = name, ObjectId = app.ObjectId, Status = AssignmentStatus.Backlogg, Priority = ++maxPriority,
                                    TimeCodes = [new AssignmentTimeCode { ProjKod = p, VhtKod = v, SpecKod = s, IsDefault = true, SortOrder = 1 }],
                                };
                                assignments.Add(target);
                                db.Assignments.Add(target);
                                created[timeCode] = target;
                                newAssignments.Add($"{name} ({timeCode})");
                            }
                        }

                        if (target is not null)
                        {
                            asgId = target.Id == 0 ? null : target.Id;
                            asgName = target.Name;
                            var already = app.Assignments.Any(l => l.Assignment == target || (target.Id != 0 && l.AssignmentId == target.Id));
                            if (already) state = "linked";
                            else
                            {
                                app.Assignments.Add(new ApplicationAssignment { Assignment = target, AssignmentId = target.Id });
                                links++;
                                if (!isNew) changes.Add($"kopplas till {target.Name}");
                            }
                            kept = app.Assignments.Where(l => l.Assignment != target && l.AssignmentId != target.Id)
                                .Select(l => assignments.FirstOrDefault(a => a == l.Assignment || a.Id == l.AssignmentId)?.Name)
                                .OfType<string>().ToList();
                        }
                        else if (state == "none") warnings.Add("Inget uppdrag har tidkoden. Applikationen sparas utan uppdrag.");
                    }
                }
            }

            var status = isNew ? "Ny" : changes.Count > 0 ? "Uppdateras" : "Oförändrad";
            if (touched.FirstOrDefault(t => t.App == app) is { App: not null } earlier) earlier.Changes.AddRange(changes);
            // En kopia: ändringar från senare rader ska inte synas på den första raden i granskningen.
            else if (isNew || changes.Count > 0) touched.Add((app, isNew, [.. changes]));
            var objName = objects.FirstOrDefault(o => o.Id == app.ObjectId)?.Name;
            items.Add(new MatrixRowResult(rowNo, name, status, changes, warnings, null, timeCode, state, asgId, asgName, kept,
                app.ObjectId, objName, isNew));
        }

        // Räknas per applikation, inte per rad.
        var matched = items.Where(i => i.Status != "Fel").Select(i => i.Name!).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var nNew = touched.Count(t => t.IsNew);
        var nUpdated = touched.Count(t => !t.IsNew);
        var result = new MatrixImportResult(items.Count, nNew, nUpdated, matched - nNew - nUpdated, items.Count(i => i.Status == "Fel"),
            items.Count(i => i.Warnings.Count > 0), links, newAssignments, newValues, newFields, items, !req.DryRun);
        if (req.DryRun) return (result, null);

        await db.SaveChangesAsync();
        foreach (var (app, isNew, changes) in touched)
            db.Log(user, "Applikation", app.Id, isNew ? "Skapad" : "Ändrad",
                isNew ? $"Applikationen {app.Name} importerades från uppdragsmatrisen"
                      : $"Applikationen {app.Name} uppdaterades från uppdragsmatrisen: {string.Join(", ", changes)}");
        foreach (var a in created.Values)
            db.Log(user, "Uppdrag", a.Id, "Skapad",
                $"Uppdrag {a.Name} skapades i backloggen vid import av uppdragsmatrisen (tidkod {TimeCodes.Describe(a.TimeCodes)})",
                assignmentId: a.Id);
        db.Log(user, "Import", null, "Importerad",
            $"Uppdragsmatrisen importerades: {result.New} nya och {result.Updated} uppdaterade applikationer, {links} kopplingar till uppdrag" +
            (newAssignments.Count > 0 ? $", {newAssignments.Count} nya uppdrag i backloggen" : ""));
        await db.SaveChangesAsync();
        return (result, null);
    }
}
