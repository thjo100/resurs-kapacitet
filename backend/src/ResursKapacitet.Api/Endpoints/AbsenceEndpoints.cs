using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record AbsenceCheckRequest(int AssignmentId, bool Done, string? Note);

public record PlannedAbsenceRequest(int ResourceId, string? Kind, DateOnly StartDate, DateOnly EndDate,
    bool HalfDayStart = false, bool HalfDayEnd = false, string? Label = null, List<AbsenceCheckRequest>? Checks = null);

public record AbsenceDecisionRequest(bool Approve, string? Comment);

public record AbsenceSettingsRequest(int ApprovalDays);

public record AbsenceViewRequest(string? Name, DateOnly StartDate, DateOnly EndDate, List<int>? TeamIds, int? MinPresent,
    bool? OpenByDefault, bool? IsArchived);

public record AbsenceViewDto(int Id, string Name, DateOnly StartDate, DateOnly EndDate, List<int> TeamIds, int? MinPresent,
    bool OpenByDefault, bool IsArchived, int SortOrder);

/// <summary>Flytta timmar: från en cell till en annan månad, en annan person eller båda. Samma uppdrag.</summary>
public record ReplanMove(int AllocationId, int Year, int Month, int Hours, int? ToResourceId, int? ToYear, int? ToMonth);

public record ReplanRequest(List<ReplanMove> Moves);

public record AbsenceNoticeDto(int Id, int? AbsenceId, string Text, DateTime CreatedAt);

public record AbsenceInboxDto(List<PlannedAbsenceDto> ToApprove, List<AbsenceNoticeDto> Notices, List<PlannedAbsenceDto> Mine, int Count);

public record AbsencePreviewMonth(int Year, int Month, double Days, int Workdays);

public record AbsencePreviewDto(double Workdays, bool NeedsApproval, int ApprovalDays, AbsenceApproversDto Approvers,
    List<AbsencePreviewMonth> Months, List<AbsenceCheckDto> Assignments, string Period, string? Overlap);

public record TeamLeadUserRequest(int? UserId);

/// <summary>UserId = valt konto. AutoUserId = kontot som hittas via teamledarens namn när inget är valt (v1.37.2).</summary>
public record TeamLeadUserDto(int? UserId, string? UserName, List<TeamLeadCandidateDto> Candidates, int? AutoUserId = null);

/// <summary>Ett konto att välja som teamledare. ResourceName = personen kontot hör till.</summary>
public record TeamLeadCandidateDto(int Id, string Name, string? ResourceName);

/// <summary>Planerad frånvaro (v1.32). Se docs/plan-franvaro.md och Services/Absences.cs.</summary>
public static class AbsenceEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    public static void MapAbsenceEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/absences").RequireAuthorization();

        g.MapGet("/settings", async (SettingsStore store) =>
        {
            var s = await store.GetAsync();
            return Results.Ok(new { approvalDays = s.AbsenceApprovalDays, kinds = Absences.Kinds });
        });

        g.MapPut("/settings", async (AbsenceSettingsRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            if (req.ApprovalDays is < 0 or > 60) return Problem("Gränsen ska vara 0–60 arbetsdagar.");
            var s = await db.Settings.FirstOrDefaultAsync() ?? db.Settings.Add(new AppSettings()).Entity;
            if (s.AbsenceApprovalDays != req.ApprovalDays)
            {
                db.Log(user, Absences.EntityType, null, "Ändrad",
                    $"Frånvaro längre än {req.ApprovalDays} arbetsdagar kräver godkännande (förut {s.AbsenceApprovalDays})");
                s.AbsenceApprovalDays = req.ApprovalDays;
                await db.SaveChangesAsync();
                store.Invalidate();
            }
            return Results.Ok(new { approvalDays = s.AbsenceApprovalDays, kinds = Absences.Kinds });
        }).RequireAuthorization("Admin");

        // Frånvaron som berör en period, för kalendern och frånvarovyerna.
        g.MapGet("/", async (DateOnly? from, DateOnly? to, int? teamId, int? resourceId, AppDbContext db, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var start = from ?? new DateOnly(DateTime.Now.Year, 1, 1);
            var end = to ?? start.AddYears(1).AddDays(-1);
            if (end < start || end.DayNumber - start.DayNumber > 800) return Problem("Ogiltig period.");
            var v = await Absences.ViewerAsync(db, user);
            var q = db.Absences.AsNoTracking().Include(a => a.Resource)
                .Where(a => a.StartDate <= end && a.EndDate >= start && a.Status != AbsenceStatus.InteGodkand);
            if (teamId is { } tid) q = q.Where(a => a.Resource!.TeamId == tid);
            if (resourceId is { } rid) q = q.Where(a => a.ResourceId == rid);
            var list = await q.OrderBy(a => a.StartDate).ToListAsync(ct);
            // Egna avslag syns för personen själv.
            if (v.ResourceId is { } own && (resourceId is null || resourceId == own))
                list.AddRange(await db.Absences.AsNoTracking().Include(a => a.Resource)
                    .Where(a => a.ResourceId == own && a.Status == AbsenceStatus.InteGodkand && a.StartDate <= end && a.EndDate >= start)
                    .ToListAsync(ct));
            var leads = await Absences.LeadUsersAsync(db, null, ct);
            var cal = await WorkCalendar.LoadAsync(db, ct);
            return Results.Ok(list.Select(a => Absences.Basic(a, a.Resource!, Absences.Workdays(a, cal),
                Absences.SeesDetails(v, a.Resource!, a.Resource!.TeamId is { } t ? leads.GetValueOrDefault(t) : null))).ToList());
        });

        g.MapGet("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var a = await Load(db, id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            var dto = await Absences.ToDtoAsync(db, a, v, true, ct);
            if (a.Status == AbsenceStatus.InteGodkand && !dto.Details) return Results.NotFound();
            return Results.Ok(dto);
        });

        // Förhandsvisning i dialogen: arbetsdagar, om det behöver godkännas, av vem, och uppdragen under perioden.
        g.MapGet("/preview", async (int resourceId, DateOnly start, DateOnly end, bool? halfDayStart, bool? halfDayEnd,
            int? excludeId, AppDbContext db, SettingsStore store, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Absences.ViewerAsync(db, user);
            if (!Absences.CanEdit(v, resourceId)) return Results.Forbid();
            var r = await db.Resources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == resourceId, ct);
            if (r is null) return Results.NotFound();
            if (ValidatePeriod(start, end) is { } err) return Problem(err);
            var hs = halfDayStart ?? false;
            var he = halfDayEnd ?? false;
            var cal = await WorkCalendar.LoadAsync(db, ct);
            var byMonth = Absences.DaysByMonth(start, end, hs, he, cal);
            var workdays = byMonth.Values.Sum();
            var settings = await store.GetAsync(ct);
            var checks = excludeId is { } ex ? await db.AbsenceChecks.AsNoTracking().Where(c => c.AbsenceId == ex).ToListAsync(ct) : null;
            var overlap = await Overlap(db, resourceId, start, end, excludeId, ct);
            return Results.Ok(new AbsencePreviewDto(workdays, workdays > settings.AbsenceApprovalDays, settings.AbsenceApprovalDays,
                (await Absences.ApproversAsync(db, r, ct)).ToDto(),
                byMonth.OrderBy(x => x.Key).Select(x => new AbsencePreviewMonth(x.Key.Year, x.Key.Month, x.Value,
                    cal.WorkdaysInMonth(x.Key.Year, x.Key.Month))).ToList(),
                await Absences.AffectedAsync(db, resourceId, start, end, checks, ct), Absences.Period(start, end),
                overlap is null ? null : $"Det finns redan frånvaro {Absences.Period(overlap.StartDate, overlap.EndDate)}."));
        });

        g.MapPost("/", async (PlannedAbsenceRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Absences.ViewerAsync(db, user);
            if (!Absences.CanEdit(v, req.ResourceId)) return Results.Forbid();
            var r = await db.Resources.FirstOrDefaultAsync(x => x.Id == req.ResourceId, ct);
            if (r is null) return Results.NotFound();
            if (await Validate(db, req, null, ct) is { } err) return Problem(err);

            var a = new Absence { ResourceId = r.Id, CreatedBy = v.Name };
            Apply(a, req);
            var workdays = Absences.Workdays(a, await WorkCalendar.LoadAsync(db, ct));
            var settings = await store.GetAsync(ct);
            var needs = workdays > settings.AbsenceApprovalDays;
            a.Status = needs ? AbsenceStatus.Vantar : AbsenceStatus.Godkand;
            a.AutoApproved = !needs;
            db.Absences.Add(a);
            SetChecks(a, req.Checks);
            await db.SaveChangesAsync(ct);

            var period = Absences.Period(a.StartDate, a.EndDate);
            var ap = await Absences.ApproversAsync(db, r, ct);
            if (!needs)
            {
                var open = await OpenChecksAsync(db, a, ct);
                var text = $"{r.Name} lade in {a.Kind.ToLowerInvariant()} {period} ({Absences.Days(workdays)}), godkänd direkt." +
                           (open > 0 ? $" {open} uppdrag är inte {(open == 1 ? "avstämt" : "avstämda")}." : "");
                Absences.Notify(db, ap.LeadUserId, a, text);
                Absences.Notify(db, ap.ManagerUserId, a, text);
            }
            db.Log(user, Absences.EntityType, a.Id, "Skapad",
                $"{r.Name}: frånvaro {period} ({Absences.Days(workdays)}), {(needs ? "väntar på godkännande" : "godkänd direkt")}",
                resourceId: r.Id);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await Absences.ToDtoAsync(db, (await Load(db, a.Id, ct))!, v, true, ct));
        });

        g.MapPut("/{id:int}", async (int id, PlannedAbsenceRequest req, AppDbContext db, SettingsStore store, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var a = await db.Absences.Include(x => x.Approvals).Include(x => x.Checks).Include(x => x.Resource)
                .FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            if (!Absences.CanEdit(v, a.ResourceId)) return Results.Forbid();
            if (req.ResourceId != a.ResourceId) return Problem("Frånvaron kan inte flyttas till en annan person.");
            if (await Validate(db, req, id, ct) is { } err) return Problem(err);

            var r = a.Resource!;
            var cal = await WorkCalendar.LoadAsync(db, ct);
            var before = (a.StartDate, a.EndDate, a.Kind, Days: Absences.Workdays(a, cal), a.Status);
            Apply(a, req);
            var workdays = Absences.Workdays(a, cal);
            var settings = await store.GetAsync(ct);
            var needs = workdays > settings.AbsenceApprovalDays;
            var longer = a.StartDate < before.StartDate || a.EndDate > before.EndDate || workdays > before.Days || a.Kind != before.Kind;
            var ap = await Absences.ApproversAsync(db, r, ct);
            var period = Absences.Period(a.StartDate, a.EndDate);
            string outcome;
            if (!needs)
            {
                if (a.Status != AbsenceStatus.Godkand || !a.AutoApproved) a.Approvals.Clear();
                a.Status = AbsenceStatus.Godkand;
                a.AutoApproved = true;
                outcome = "godkänd direkt";
            }
            else if (a.Status == AbsenceStatus.InteGodkand || (a.Status == AbsenceStatus.Godkand && (longer || a.AutoApproved)))
            {
                a.Status = AbsenceStatus.Vantar;
                a.AutoApproved = false;
                a.Approvals.Clear();
                outcome = "väntar på godkännande igen";
            }
            else outcome = a.Status == AbsenceStatus.Godkand ? "fortfarande godkänd" : "väntar på godkännande";
            if (a.Status != AbsenceStatus.InteGodkand)
            {
                a.DecidedAt = null;
                a.DecidedBy = null;
                a.DecisionComment = null;
            }
            a.UpdatedAt = DateTime.UtcNow;
            if (req.Checks is not null) SetChecks(a, req.Checks);

            if (before.Status == AbsenceStatus.Godkand)
            {
                var text = $"{r.Name} ändrade sin frånvaro till {period} ({Absences.Days(workdays)}), {outcome}.";
                Absences.Notify(db, ap.LeadUserId, a, text);
                Absences.Notify(db, ap.ManagerUserId, a, text);
            }
            db.Log(user, Absences.EntityType, a.Id, "Ändrad",
                $"{r.Name}: frånvaro {Absences.Period(before.StartDate, before.EndDate)} → {period} ({Absences.Days(workdays)}), {outcome}",
                resourceId: r.Id);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await Absences.ToDtoAsync(db, (await Load(db, a.Id, ct))!, v, true, ct));
        });

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var a = await db.Absences.Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            if (!Absences.CanEdit(v, a.ResourceId)) return Results.Forbid();
            var r = a.Resource!;
            var period = Absences.Period(a.StartDate, a.EndDate);
            if (a.Status != AbsenceStatus.InteGodkand)
            {
                var ap = await Absences.ApproversAsync(db, r, ct);
                var text = $"{r.Name} tog bort sin frånvaro {period}.";
                Absences.Notify(db, ap.LeadUserId, a, text);
                Absences.Notify(db, ap.ManagerUserId, a, text);
            }
            foreach (var n in await db.AbsenceNotices.Where(n => n.AbsenceId == id).ToListAsync(ct)) n.AbsenceId = null;
            db.Absences.Remove(a);
            db.Log(user, Absences.EntityType, id, "Borttagen", $"{r.Name}: frånvaro {period} togs bort", resourceId: r.Id);
            await db.SaveChangesAsync(ct);
            // Notiserna ovan pekade på frånvaron som nu är borta.
            foreach (var n in await db.AbsenceNotices.Where(n => n.AbsenceId == id).ToListAsync(ct)) n.AbsenceId = null;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Avstämt per uppdrag. Personen kan bocka av efter att frånvaron är inlagd.
        g.MapPut("/{id:int}/checks", async (int id, List<AbsenceCheckRequest> req, AppDbContext db, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var a = await db.Absences.Include(x => x.Checks).Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            if (!Absences.CanEdit(v, a.ResourceId)) return Results.Forbid();
            if (req.Any(c => (c.Note?.Trim().Length ?? 0) > 200)) return Problem("Kommentaren får vara högst 200 tecken.");
            var before = a.Checks.Count(c => c.Done);
            SetChecks(a, req);
            var after = a.Checks.Count(c => c.Done);
            if (after != before)
                db.Log(user, Absences.EntityType, a.Id, "Avstämd",
                    $"{a.Resource!.Name}: {after} uppdrag avstämda för frånvaron {Absences.Period(a.StartDate, a.EndDate)}",
                    resourceId: a.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await Absences.ToDtoAsync(db, (await Load(db, a.Id, ct))!, v, true, ct));
        });

        // Godkänn eller Inte godkänd, av teamledaren, chefen eller (när ingen av dem finns) en planerare.
        g.MapPost("/{id:int}/decision", async (int id, AbsenceDecisionRequest req, AppDbContext db, ClaimsPrincipal user,
            CancellationToken ct) =>
        {
            var a = await db.Absences.Include(x => x.Approvals).Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            var r = a.Resource!;
            var ap = await Absences.ApproversAsync(db, r, ct);
            var role = Absences.ApproveRole(v, ap, a);
            if (role is null) return Results.Forbid();
            if (a.Status != AbsenceStatus.Vantar) return Problem("Frånvaron väntar inte på godkännande.", 409);
            if (role == "Chef" && Absences.WaitsForLead(a, ap)) return Problem("Teamledaren godkänner först.", 409);
            var comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
            if (comment?.Length > 500) return Problem("Kommentaren får vara högst 500 tecken.");
            var period = Absences.Period(a.StartDate, a.EndDate);
            var ownerUser = await db.Users.AsNoTracking().Where(u => u.ResourceId == r.Id && u.IsActive).Select(u => (int?)u.Id).FirstOrDefaultAsync(ct);

            if (!req.Approve)
            {
                a.Status = AbsenceStatus.InteGodkand;
                a.DecidedAt = DateTime.UtcNow;
                a.DecidedBy = v.Name;
                a.DecisionComment = comment;
                Absences.Notify(db, ownerUser, a, $"Din frånvaro {period} är inte godkänd av {v.Name}." + (comment is null ? "" : $" {comment}"));
                db.Log(user, Absences.EntityType, a.Id, "Inte godkänd", $"{r.Name}: frånvaro {period} är inte godkänd ({role})", resourceId: r.Id);
            }
            else
            {
                a.Approvals.RemoveAll(x => x.Role == role);
                a.Approvals.Add(new AbsenceApproval { Role = role, UserId = v.UserId, UserName = v.Name });
                if (Absences.FullyApproved(a, ap))
                {
                    a.Status = AbsenceStatus.Godkand;
                    a.DecidedAt = DateTime.UtcNow;
                    a.DecidedBy = v.Name;
                    a.DecisionComment = comment;
                    Absences.Notify(db, ownerUser, a, $"Din frånvaro {period} är godkänd." + (comment is null ? "" : $" {v.Name}: {comment}"));
                }
                else if (role == "Teamledare" && ap.ManagerRequired)
                    Absences.Notify(db, ap.ManagerUserId, a,
                        $"{a.Kind} för {r.Name} {period} är godkänd av teamledaren och väntar på ditt godkännande.");
                db.Log(user, Absences.EntityType, a.Id, "Godkänd",
                    $"{r.Name}: frånvaro {period} godkänd av {role.ToLowerInvariant()}" + (a.Status == AbsenceStatus.Godkand ? "" : ", väntar på fler"),
                    resourceId: r.Id);
            }
            a.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.Ok(await Absences.ToDtoAsync(db, (await Load(db, a.Id, ct))!, v, true, ct));
        });

        // Att hantera på Översikt: frånvaro att godkänna, notiser och egen frånvaro som väntar eller inte blev godkänd.
        g.MapGet("/inbox", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Absences.ViewerAsync(db, user);
            var toApprove = new List<PlannedAbsenceDto>();
            var pending = await db.Absences.AsNoTracking().Include(a => a.Approvals).Include(a => a.Checks).Include(a => a.Resource)
                .Where(a => a.Status == AbsenceStatus.Vantar).OrderBy(a => a.StartDate).ToListAsync(ct);
            foreach (var a in pending)
            {
                var ap = await Absences.ApproversAsync(db, a.Resource!, ct);
                var role = Absences.ApproveRole(v, ap, a);
                if (role is null || a.Approvals.Any(x => x.Role == role)) continue;
                if (role == "Chef" && Absences.WaitsForLead(a, ap)) continue;
                toApprove.Add(await Absences.ToDtoAsync(db, a, v, true, ct));
            }
            var notices = v.UserId is { } uid
                ? await db.AbsenceNotices.AsNoTracking().Where(n => n.UserId == uid && n.SeenAt == null)
                    .OrderByDescending(n => n.CreatedAt).Take(50)
                    .Select(n => new AbsenceNoticeDto(n.Id, n.AbsenceId, n.Text, n.CreatedAt)).ToListAsync(ct)
                : [];
            var mine = new List<PlannedAbsenceDto>();
            if (v.ResourceId is { } rid)
            {
                var today = DateOnly.FromDateTime(DateTime.Now);
                foreach (var a in await db.Absences.AsNoTracking().Include(a => a.Approvals).Include(a => a.Checks).Include(a => a.Resource)
                             .Where(a => a.ResourceId == rid && a.EndDate >= today).OrderBy(a => a.StartDate).ToListAsync(ct))
                    mine.Add(await Absences.ToDtoAsync(db, a, v, true, ct));
            }
            return Results.Ok(new AbsenceInboxDto(toApprove, notices, mine, toApprove.Count + notices.Count));
        });

        g.MapPost("/notices/{id:int}/seen", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var n = await db.AbsenceNotices.FirstOrDefaultAsync(x => x.Id == id && x.UserId == user.UserId());
            if (n is null) return Results.NotFound();
            n.SeenAt ??= DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/notices/seen", async (AppDbContext db, ClaimsPrincipal user) =>
        {
            foreach (var n in await db.AbsenceNotices.Where(x => x.UserId == user.UserId() && x.SeenAt == null).ToListAsync())
                n.SeenAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Planera om under frånvaron: flytta timmar till en annan månad eller en kollega. Planerare, admin och teamledaren.
        g.MapPost("/{id:int}/replan", async (int id, ReplanRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var a = await db.Absences.Include(x => x.Resource).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (a is null) return Results.NotFound();
            var v = await Absences.ViewerAsync(db, user);
            var lead = await Absences.LeadUserAsync(db, a.Resource!.TeamId, ct);
            if (!Absences.CanReplan(v, lead)) return Results.Forbid();
            if (req.Moves.Count == 0) return Results.Ok(new { moved = 0 });
            if (req.Moves.Any(m => m.Hours <= 0 || m.Hours > 744 || m.Month is < 1 or > 12 || m.ToMonth is < 1 or > 12))
                return Problem("Ogiltiga timmar eller månader.");

            var moved = 0;
            var lines = new List<string>();
            foreach (var m in req.Moves)
            {
                var src = await db.Allocations.Include(x => x.Months).Include(x => x.Assignment)
                    .FirstOrDefaultAsync(x => x.Id == m.AllocationId && x.ResourceId == a.ResourceId, ct);
                if (src is null) return Problem("Raden hör inte till personen.");
                var cell = src.Months.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month);
                if (cell is null || cell.Hours < m.Hours) return Problem($"{src.Assignment?.Name} har inte {m.Hours} h i {ChangeLog.MonthNames[m.Month - 1]} {m.Year}.");
                var toResource = m.ToResourceId ?? a.ResourceId;
                var toYear = m.ToYear ?? m.Year;
                var toMonth = m.ToMonth ?? m.Month;
                if (toResource == a.ResourceId && toYear == m.Year && toMonth == m.Month) continue;
                var target = toResource == src.ResourceId ? src : await db.Allocations.Include(x => x.Months)
                    .FirstOrDefaultAsync(x => x.ResourceId == toResource && x.AssignmentId == src.AssignmentId, ct);
                var targetResource = await db.Resources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == toResource, ct);
                if (targetResource is null) return Problem("Personen finns inte.");
                if (target is null)
                {
                    target = new Allocation { ResourceId = toResource, AssignmentId = src.AssignmentId };
                    db.Allocations.Add(target);
                }
                var tcell = target.Months.FirstOrDefault(x => x.Year == toYear && x.Month == toMonth);
                if (tcell is null)
                {
                    tcell = new AllocationMonth { Year = toYear, Month = toMonth };
                    target.Months.Add(tcell);
                }
                cell.Hours -= m.Hours;
                cell.UpdatedAt = DateTime.UtcNow;
                cell.UpdatedBy = v.Name;
                tcell.Hours += m.Hours;
                tcell.UpdatedAt = DateTime.UtcNow;
                tcell.UpdatedBy = v.Name;
                moved += m.Hours;
                lines.Add($"{src.Assignment?.Name}: {m.Hours} h {ChangeLog.MonthNames[m.Month - 1]} → " +
                          (toResource == a.ResourceId ? "" : $"{targetResource.Name} ") + $"{ChangeLog.MonthNames[toMonth - 1]} {toYear}");
            }
            if (moved > 0)
                db.Log(user, "Allokering", null, "Omplanerad",
                    $"{a.Resource.Name}: omplanerat under frånvaron {Absences.Period(a.StartDate, a.EndDate)}. {string.Join("; ", lines)}",
                    resourceId: a.ResourceId);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { moved });
        });

        MapViews(app);
        MapTeamLead(app);
    }

    // ---------------- Frånvarovyer på Översikt ----------------

    private static AbsenceViewDto ToDto(AbsenceView x) => new(x.Id, x.Name, x.StartDate, x.EndDate,
        (x.TeamIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out var i) ? i : 0).Where(i => i > 0).ToList(),
        x.MinPresent, x.OpenByDefault, x.IsArchived, x.SortOrder);

    private static void MapViews(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/absence-views").RequireAuthorization();

        g.MapGet("/", async (bool? all, AppDbContext db, ClaimsPrincipal user) =>
        {
            var q = db.AbsenceViews.AsNoTracking();
            if (all != true || !PageEndpoints.IsPlanner(user)) q = q.Where(x => !x.IsArchived);
            return Results.Ok((await q.OrderBy(x => x.SortOrder).ThenBy(x => x.StartDate).ToListAsync()).Select(ToDto));
        });

        g.MapPost("/", async (AbsenceViewRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var x = new AbsenceView { SortOrder = (await db.AbsenceViews.MaxAsync(v => (int?)v.SortOrder) ?? 0) + 1 };
            if (await ApplyView(db, x, req) is { } err) return Problem(err);
            db.AbsenceViews.Add(x);
            db.Log(user, Absences.EntityType, null, "Vy skapad", $"Frånvarovyn {x.Name} ({Absences.Period(x.StartDate, x.EndDate)}) skapades på Översikt");
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(x));
        }).RequireAuthorization("Planner");

        g.MapPut("/{id:int}", async (int id, AbsenceViewRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var x = await db.AbsenceViews.FindAsync(id);
            if (x is null) return Results.NotFound();
            if (await ApplyView(db, x, req) is { } err) return Problem(err);
            db.Log(user, Absences.EntityType, null, "Vy ändrad", $"Frånvarovyn {x.Name} ändrades" + (x.IsArchived ? " (arkiverad)" : ""));
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(x));
        }).RequireAuthorization("Planner");

        // Påminn dem som inte har lagt in någon frånvaro under en kommande period (v1.42). En notis i Att hantera, inget
        // mejl. Den som redan har en oläst påminnelse om samma period får ingen till.
        g.MapPost("/{id:int}/remind", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var x = await db.AbsenceViews.FindAsync([id], ct);
            if (x is null || x.IsArchived) return Results.NotFound();
            if (x.EndDate < DateOnly.FromDateTime(DateTime.Now)) return Problem("Perioden är redan slut.");
            var teamIds = ToDto(x).TeamIds;
            var people = await db.Resources.AsNoTracking().Where(r => r.IsActive).Select(r => new { r.Id, r.TeamId }).ToListAsync(ct);
            var inView = people.Where(r => teamIds.Count == 0 || (r.TeamId is { } t && teamIds.Contains(t))).Select(r => r.Id).ToList();
            var planned = await db.Absences.AsNoTracking()
                .Where(a => a.Status != AbsenceStatus.InteGodkand && a.StartDate <= x.EndDate && a.EndDate >= x.StartDate)
                .Select(a => a.ResourceId).Distinct().ToListAsync(ct);
            var missing = inView.Except(planned).ToList();
            var users = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && u.MergedIntoUserId == null && u.ResourceId != null && missing.Contains(u.ResourceId.Value))
                .Select(u => u.Id).ToListAsync(ct);
            var text = $"Planera din frånvaro för {x.Name} ({Absences.Period(x.StartDate, x.EndDate)}) under Frånvaro i menyn.";
            var already = await db.AbsenceNotices.AsNoTracking().Where(n => n.SeenAt == null && n.Text == text).Select(n => n.UserId).ToListAsync(ct);
            var sent = 0;
            foreach (var uid in users.Except(already))
            {
                db.AbsenceNotices.Add(new AbsenceNotice { UserId = uid, Text = text.Length > 400 ? text[..400] : text });
                sent++;
            }
            if (sent > 0)
                db.Log(user, Absences.EntityType, null, "Påminnelse",
                    $"Påminnelse om att planera {x.Name} till {sent} {(sent == 1 ? "person" : "personer")}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { sent, planned = inView.Count - missing.Count, total = inView.Count });
        }).RequireAuthorization("Planner");

        g.MapDelete("/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var x = await db.AbsenceViews.FindAsync(id);
            if (x is null) return Results.NotFound();
            db.AbsenceViews.Remove(x);
            db.Log(user, Absences.EntityType, null, "Vy borttagen", $"Frånvarovyn {x.Name} togs bort från Översikt");
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization("Planner");
    }

    private static async Task<string?> ApplyView(AppDbContext db, AbsenceView x, AbsenceViewRequest req)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length == 0) return "Vyn behöver ett namn, t.ex. Julledigt 2026.";
        if (name.Length > 80) return "Namnet får vara högst 80 tecken.";
        if (req.EndDate < req.StartDate) return "Slutdatumet är före startdatumet.";
        if (req.EndDate.DayNumber - req.StartDate.DayNumber > 186) return "En vy kan vara högst ett halvår.";
        if (req.MinPresent is < 0 or > 99) return "Gränsen för På plats ska vara 0–99.";
        var teamIds = (req.TeamIds ?? []).Distinct().ToList();
        if (teamIds.Count > 0 && await db.Teams.CountAsync(t => teamIds.Contains(t.Id)) != teamIds.Count) return "Något av teamen finns inte.";
        x.Name = name;
        x.StartDate = req.StartDate;
        x.EndDate = req.EndDate;
        x.TeamIds = teamIds.Count == 0 ? null : string.Join(',', teamIds);
        x.MinPresent = req.MinPresent is > 0 ? req.MinPresent : null;
        x.OpenByDefault = req.OpenByDefault ?? x.OpenByDefault;
        x.IsArchived = req.IsArchived ?? x.IsArchived;
        return null;
    }

    // ---------------- Teamledarens konto ----------------

    private static void MapTeamLead(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/teams/{id:int}/lead-user", async (int id, AppDbContext db) =>
        {
            var t = await db.Teams.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            var users = (await db.Users.AsNoTracking().Where(u => u.IsActive && u.MergedIntoUserId == null)
                    .Select(u => new TeamLeadCandidateDto(u.Id, u.DisplayName, u.Resource != null ? u.Resource.Name : null)).ToListAsync())
                .OrderBy(u => u.Name, ApplicationViews.Swedish).ToList();
            var name = t.LeadUserId is { } lid ? await db.Users.AsNoTracking().Where(u => u.Id == lid).Select(u => u.DisplayName).FirstOrDefaultAsync() : null;
            var auto = Absences.MatchLead(t.Lead, users.Select(u => new Absences.LeadCandidate(u.Id, u.Name, u.ResourceName)).ToList());
            return Results.Ok(new TeamLeadUserDto(t.LeadUserId, name, users, auto));
        }).RequireAuthorization("Planner");

        app.MapPut("/api/teams/{id:int}/lead-user", async (int id, TeamLeadUserRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var t = await db.Teams.FirstOrDefaultAsync(x => x.Id == id);
            if (t is null) return Results.NotFound();
            int? next = req.UserId is > 0 ? req.UserId : null;
            string? name = null;
            if (next is { } n)
            {
                var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == n && x.IsActive);
                if (u is null) return Problem("Teamledaren måste vara ett aktivt konto.");
                name = u.DisplayName;
            }
            if (next == t.LeadUserId) return Results.Ok(new { leadUserId = next });
            var before = t.LeadUserId is { } b ? await db.Users.AsNoTracking().Where(u => u.Id == b).Select(u => u.DisplayName).FirstOrDefaultAsync() : null;
            t.LeadUserId = next;
            db.Log(user, "Team", t.Id, "Ändrad", $"Team {t.Name}: teamledarens konto {before ?? "–"} → {name ?? "–"}");
            await db.SaveChangesAsync();
            return Results.Ok(new { leadUserId = next });
        }).RequireAuthorization("Planner");
    }

    // ---------------- Hjälp ----------------

    private static Task<Absence?> Load(AppDbContext db, int id, CancellationToken ct) =>
        db.Absences.AsNoTracking().Include(a => a.Approvals).Include(a => a.Checks).Include(a => a.Resource)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

    private static string? ValidatePeriod(DateOnly start, DateOnly end)
    {
        if (end < start) return "Sista dagen är före första dagen.";
        if (end.DayNumber - start.DayNumber >= Absences.MaxDays) return "Frånvaron kan vara högst ett år åt gången.";
        if (start.Year < 2000 || end.Year > 2100) return "Ogiltigt datum.";
        return null;
    }

    private static async Task<Absence?> Overlap(AppDbContext db, int resourceId, DateOnly start, DateOnly end, int? excludeId,
        CancellationToken ct) =>
        await db.Absences.AsNoTracking().Where(a => a.ResourceId == resourceId && a.Id != (excludeId ?? 0) &&
                a.Status != AbsenceStatus.InteGodkand && a.StartDate <= end && a.EndDate >= start)
            .OrderBy(a => a.StartDate).FirstOrDefaultAsync(ct);

    private static async Task<string?> Validate(AppDbContext db, PlannedAbsenceRequest req, int? id, CancellationToken ct)
    {
        if (ValidatePeriod(req.StartDate, req.EndDate) is { } err) return err;
        if (req.Kind is null || !Absences.Kinds.Contains(req.Kind)) return $"Välj typ: {string.Join(", ", Absences.Kinds)}.";
        if ((req.Label?.Trim().Length ?? 0) > 80) return "Benämningen får vara högst 80 tecken.";
        if (req.Checks?.Any(c => (c.Note?.Trim().Length ?? 0) > 200) == true) return "Kommentaren får vara högst 200 tecken.";
        if (Absences.Workdays(req.StartDate, req.EndDate, req.HalfDayStart, req.HalfDayEnd, await WorkCalendar.LoadAsync(db, ct)) <= 0)
            return "Perioden har inga arbetsdagar.";
        if (await Overlap(db, req.ResourceId, req.StartDate, req.EndDate, id, ct) is { } o)
            return $"Det finns redan frånvaro {Absences.Period(o.StartDate, o.EndDate)}. Ändra den i stället.";
        return null;
    }

    private static void Apply(Absence a, PlannedAbsenceRequest req)
    {
        a.Kind = req.Kind!;
        a.StartDate = req.StartDate;
        a.EndDate = req.EndDate;
        a.HalfDayStart = req.HalfDayStart;
        a.HalfDayEnd = req.HalfDayEnd && (req.EndDate != req.StartDate || !req.HalfDayStart);
        a.Label = string.IsNullOrWhiteSpace(req.Label) ? null : req.Label.Trim();
    }

    private static void SetChecks(Absence a, IEnumerable<AbsenceCheckRequest>? checks)
    {
        if (checks is null) return;
        foreach (var c in checks)
        {
            var existing = a.Checks.FirstOrDefault(x => x.AssignmentId == c.AssignmentId);
            var note = string.IsNullOrWhiteSpace(c.Note) ? null : c.Note.Trim();
            if (existing is null)
            {
                if (!c.Done && note is null) continue;
                a.Checks.Add(new AbsenceCheck { AssignmentId = c.AssignmentId, Done = c.Done, Note = note });
            }
            else if (existing.Done != c.Done || existing.Note != note)
            {
                existing.Done = c.Done;
                existing.Note = note;
                existing.UpdatedAt = DateTime.UtcNow;
            }
        }
    }

    private static async Task<int> OpenChecksAsync(AppDbContext db, Absence a, CancellationToken ct) =>
        (await Absences.AffectedAsync(db, a.ResourceId, a.StartDate, a.EndDate, a.Checks, ct)).Count(c => !c.Done);
}
