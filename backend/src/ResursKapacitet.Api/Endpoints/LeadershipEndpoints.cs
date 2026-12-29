using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record LeadershipSettingsRequest(string? Name, int MeetingWeekday, string? StartTime, string? EndTime, string? MeetingUrl,
    bool SkipHolidays, int DeadlineDaysBefore, string? DeadlineTime, bool ReminderEnabled, int ReminderDaysBefore,
    string? ReminderTime, bool ReminderOnlyMissing, bool ReminderOpenActions, string? ReminderText, int SuggestOverPercent,
    bool SuggestMissingHours, int SuggestAbsencePercent, int SuggestEolMonths, List<int>? MemberIds);

public record LeadershipMeetingRequest(DateOnly Date, string? StartTime, string? EndTime);
public record LeadershipStartRequest(JsonElement? Snapshot);
public record LeadershipCurrentRequest(int? ItemId);
public record LeadershipItemRequest(string? Title, LeadershipItemKind Kind, string? Background, int? Minutes, string? LinkType,
    int? LinkId, bool Private, string? SuggestionKey);
public record LeadershipNotesRequest(string? Notes);
public record LeadershipStatusRequest(LeadershipItemStatus Status);
public record LeadershipOrderRequest(List<int> Ids);
public record LeadershipDecisionRequest(int ItemId, string? Text);
public record LeadershipActionRequest(int? ItemId, string? Title, int AssigneeUserId, DateOnly? DueDate);
public record LeadershipDoneRequest(bool Done);
public record LeadershipDismissRequest(string? Key, string? Fingerprint);

public record LeadershipLinkDto(string Type, int Id, string Label, string Url);
public record LeadershipOwnerRequest(int UserId);
public record LeadershipMemberDto(int UserId, string Name, string? Role, string? ResourceSlug, bool IsOwner);
public record LeadershipDecisionDto(int Id, string Text, int MeetingId, DateOnly MeetingDate, int? ItemId, string? ItemTitle,
    LeadershipLinkDto? Link, string CreatedBy, DateTime CreatedAt);
public record LeadershipActionDto(int Id, string Title, int AssigneeUserId, string AssigneeName, DateOnly? DueDate, DateTime? DoneAt,
    int MeetingId, DateOnly MeetingDate, int? ItemId, string? ItemTitle, int MeetingsOpen);
public record LeadershipItemDto(int Id, int MeetingId, string Title, LeadershipItemKind Kind, string? Background, string? Notes,
    int? Minutes, LeadershipLinkDto? Link, int SubmittedByUserId, string SubmittedBy, bool Private, string? SuggestionKey,
    int SortOrder, LeadershipItemStatus Status, int CarryCount, bool CanEdit, List<LeadershipDecisionDto> Decisions,
    List<LeadershipActionDto> Actions);
public record LeadershipMeetingDto(int Id, DateOnly Date, string StartTime, string EndTime, LeadershipMeetingStatus Status,
    DateTime? StartedAt, DateTime? EndedAt, int? CurrentItemId, JsonElement? Snapshot, DateTime Deadline);

/// <summary>Ledningsgruppens veckomöte (v1.45). Se docs/plan-ledningsgrupp.md och Services/Leadership.cs.</summary>
public static class LeadershipEndpoints
{
    private static IResult Problem(string message, int status = 400) => Results.Problem(message, statusCode: status);

    private static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim() is var t && t.Length > max ? t[..max] : s.Trim();

    public static void MapLeadershipEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/leadership").RequireAuthorization();

        // Realtid: en lyckad skrivning säger till alla som har sidan öppen (Services/LeadershipChanges.cs).
        g.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (!HttpMethods.IsGet(http.Request.Method))
                http.Response.OnCompleted(() =>
                {
                    if (http.Response.StatusCode < 400) LeadershipChanges.Bump();
                    return Task.CompletedTask;
                });
            return await next(ctx);
        });

        // Server-sent events: bara en signal om att något ändrats, aldrig innehåll. Bara medlemmar når den, och
        // medlemskapet kontrolleras igen vid varje ändring, så att den som tas bort ur gruppen inte får fler signaler.
        g.MapGet("/events", async (HttpContext http, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is null) return Results.NotFound();
            http.Response.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-cache, no-transform";
            // Så att en proxy som nginx inte håller kvar signalerna.
            http.Response.Headers["X-Accel-Buffering"] = "no";
            var seen = LeadershipChanges.Version;
            try
            {
                await http.Response.WriteAsync($"retry: 3000\nevent: hello\ndata: {seen}\n\n", ct);
                await http.Response.Body.FlushAsync(ct);
                while (!ct.IsCancellationRequested)
                {
                    if (await LeadershipChanges.WaitAsync(seen, TimeSpan.FromSeconds(25), ct))
                    {
                        seen = LeadershipChanges.Version;
                        db.ChangeTracker.Clear();
                        if (await Leadership.ViewerAsync(db, user, ct) is null) break;
                        await http.Response.WriteAsync($"event: changed\ndata: {seen}\n\n", ct);
                    }
                    else await http.Response.WriteAsync(": ping\n\n", ct);
                    await http.Response.Body.FlushAsync(ct);
                }
            }
            catch (OperationCanceledException)
            {
                // Webbläsaren stängde sidan.
            }
            return Results.Empty;
        });

        // För menyn och Översikt: är den inloggade med, påminnelsen och egna öppna åtgärder.
        // Den som inte är med får bara veta om den kan skapa gruppen (funktionschef och ingen grupp finns).
        g.MapGet("/me", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            var v = await Leadership.ViewerAsync(db, user, ct);
            if (v is null)
            {
                var isManager = user.IsInRole(Roles.Funktionschef);
                var existing = isManager ? await Leadership.GroupAsync(db, ct) : null;
                // En funktionschef som inte är med får veta vem som leder gruppen, så att hen kan be om att få den
                // (v1.45.2). Inget annat om gruppen lämnas ut, och andra roller får inte ens veta att den finns.
                var ownerName = existing is null ? null
                    : await db.Users.Where(u => u.Id == existing.OwnerUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
                return Results.Ok(new { isMember = false, isOwner = false, canCreate = isManager && existing is null, ownerName });
            }
            var meeting = await Leadership.CurrentMeetingAsync(db, v.Group, ct);
            var mine = await ActionsAsync(db, db.LeadershipActions.Where(a => a.GroupId == v.Group.Id && a.AssigneeUserId == v.UserId && a.DoneAt == null), ct);
            var submitted = await db.LeadershipItems.AnyAsync(i => i.MeetingId == meeting.Id && i.SubmittedByUserId == v.UserId, ct);
            var due = Leadership.ReminderDue(v.Group, meeting, DateTime.Now, submitted, mine.Count > 0);
            return Results.Ok(new
            {
                isMember = true, isOwner = v.IsOwner, canCreate = false, name = v.Group.Name,
                meeting = new { meeting.Id, meeting.Date, meeting.StartTime, meeting.EndTime, meeting.Status },
                deadline = Leadership.At(meeting.Date, v.Group.DeadlineDaysBefore, v.Group.DeadlineTime),
                reminder = due ? v.Group.ReminderText : null,
                actions = mine,
            });
        });

        // Chefen skapar gruppen. Teamledarna (Team.LeadUserId) läggs till från början, andra lägger chefen till själv.
        g.MapPost("/", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await db.LeadershipGroups.AnyAsync(ct)) return Problem("Ledningsgruppen finns redan.", 409);
            var uid = user.UserId()!.Value;
            var group = new LeadershipGroup { OwnerUserId = uid };
            db.LeadershipGroups.Add(group);
            await db.SaveChangesAsync(ct);
            var leads = (await LeadTeamsAsync(db, ct)).Select(l => l.Key).ToList();
            var active = await db.Users.Where(u => u.IsActive && leads.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
            db.LeadershipMembers.AddRange(active.Where(i => i != uid).Select(i => new LeadershipMember { GroupId = group.Id, UserId = i }));
            db.Log(user, Leadership.EntityType, group.Id, "Skapad", $"{user.DisplayName()} skapade ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = group.Id });
        }).RequireAuthorization("Funktionschef");

        // Allt om mötet som är på gång. Bara medlemmarna; alla andra får 404, även admin.
        g.MapGet("/", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var grp = v.Group;
            var meeting = await Leadership.CurrentMeetingAsync(db, grp, ct);
            var items = (await db.LeadershipItems.AsNoTracking().Where(i => i.MeetingId == meeting.Id).OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
                .ToListAsync(ct)).Where(i => Leadership.CanSee(i, v)).ToList();
            var dtos = await ItemsAsync(db, items, v, ct);

            // Uppföljning: öppna åtgärder och de som blivit klara sedan förra mötet.
            var lastEnded = await db.LeadershipMeetings.AsNoTracking()
                .Where(m => m.GroupId == grp.Id && m.Status == LeadershipMeetingStatus.Avslutat)
                .OrderByDescending(m => m.EndedAt).Select(m => m.EndedAt).FirstOrDefaultAsync(ct);
            var followUp = await ActionsAsync(db, db.LeadershipActions.Where(a => a.GroupId == grp.Id && a.MeetingId != meeting.Id &&
                (a.DoneAt == null || (lastEnded != null && a.DoneAt >= lastEnded))), ct);

            var members = await MembersAsync(db, grp, ct);
            // Vilka som skickat in: bara synliga punkter räknas, så att ingen ser att någon skickat något till bara chefen.
            var submitted = items.Where(i => i.SuggestionKey == null && (!i.Private || i.SubmittedByUserId == v.UserId))
                .GroupBy(i => i.SubmittedByUserId).ToDictionary(x => x.Key, x => x.Count());
            var dismissals = await db.LeadershipDismissals.AsNoTracking().Where(d => d.GroupId == grp.Id)
                .Select(d => new { d.Key, d.Fingerprint }).ToListAsync(ct);
            return Results.Ok(new
            {
                group = GroupDto(grp), isOwner = v.IsOwner, userId = v.UserId, members,
                meeting = MeetingDto(meeting, grp),
                items = dtos.Where(i => !i.Private).ToList(),
                privateItems = dtos.Where(i => i.Private).ToList(),
                followUp,
                submitted = members.Select(m => new { m.UserId, count = submitted.GetValueOrDefault(m.UserId) }).ToList(),
                dismissals,
            });
        });

        g.MapPut("/settings", async (LeadershipSettingsRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            if (!v.IsOwner) return Problem("Bara chefen ändrar inställningarna.", 403);
            var grp = v.Group;
            if (req.MeetingWeekday is < 1 or > 5) return Problem("Välj en veckodag måndag till fredag.");
            foreach (var t in new[] { req.StartTime, req.EndTime, req.DeadlineTime, req.ReminderTime })
                if (!Leadership.ValidTime(t)) return Problem("Ange tider som 09:00.");
            if (string.CompareOrdinal(req.StartTime, req.EndTime) >= 0) return Problem("Mötet måste sluta efter att det börjar.");
            if (req.DeadlineDaysBefore is < 0 or > 6 || req.ReminderDaysBefore is < 0 or > 6) return Problem("Ange 0–6 dagar före mötet.");
            if (Clean(req.MeetingUrl, 500) is { } url &&
                !(Uri.TryCreate(url, UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp)))
                return Problem("Länken till mötet måste börja med https://.");
            if (req.SuggestOverPercent is < 0 or > 300 || req.SuggestAbsencePercent is < 0 or > 100 || req.SuggestEolMonths is < 0 or > 36)
                return Problem("Ogiltig gräns för förslagen.");

            var ids = (req.MemberIds ?? []).Distinct().Where(i => i != grp.OwnerUserId).ToList();
            var valid = await db.Users.Where(x => x.IsActive && ids.Contains(x.Id)).Select(x => x.Id).ToListAsync(ct);
            if (valid.Count != ids.Count) return Problem("Okänt eller inaktivt konto bland medlemmarna.");

            grp.Name = Clean(req.Name, 80) ?? "Ledningsgrupp";
            grp.MeetingWeekday = req.MeetingWeekday;
            grp.StartTime = req.StartTime!;
            grp.EndTime = req.EndTime!;
            grp.MeetingUrl = Clean(req.MeetingUrl, 500);
            grp.SkipHolidays = req.SkipHolidays;
            grp.DeadlineDaysBefore = req.DeadlineDaysBefore;
            grp.DeadlineTime = req.DeadlineTime!;
            grp.ReminderEnabled = req.ReminderEnabled;
            grp.ReminderDaysBefore = req.ReminderDaysBefore;
            grp.ReminderTime = req.ReminderTime!;
            grp.ReminderOnlyMissing = req.ReminderOnlyMissing;
            grp.ReminderOpenActions = req.ReminderOpenActions;
            grp.ReminderText = Clean(req.ReminderText, 200) ?? "Veckomötet i morgon. Har du något att ta upp?";
            grp.SuggestOverPercent = req.SuggestOverPercent;
            grp.SuggestMissingHours = req.SuggestMissingHours;
            grp.SuggestAbsencePercent = req.SuggestAbsencePercent;
            grp.SuggestEolMonths = req.SuggestEolMonths;

            var current = await db.LeadershipMembers.Where(m => m.GroupId == grp.Id).ToListAsync(ct);
            db.LeadershipMembers.RemoveRange(current.Where(m => !ids.Contains(m.UserId)));
            db.LeadershipMembers.AddRange(ids.Where(i => current.All(m => m.UserId != i)).Select(i => new LeadershipMember { GroupId = grp.Id, UserId = i }));

            // Ett planerat möte som inte har några punkter än flyttas med till den nya veckodagen.
            var planned = await db.LeadershipMeetings.FirstOrDefaultAsync(m => m.GroupId == grp.Id && m.Status == LeadershipMeetingStatus.Planerat, ct);
            if (planned is not null)
            {
                planned.StartTime = grp.StartTime;
                planned.EndTime = grp.EndTime;
                if ((int)planned.Date.DayOfWeek != grp.MeetingWeekday)
                    planned.Date = Leadership.NextDate(grp, DateOnly.FromDateTime(DateTime.Now), await WorkCalendar.LoadAsync(db, ct));
            }
            db.Log(user, Leadership.EntityType, grp.Id, "Ändrad", $"{user.DisplayName()} ändrade inställningarna för ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Bara chefen kan välja vilka konton som är med. Listan visar aktiva konton och vilka som är teamledare.
        g.MapGet("/accounts", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { IsOwner: true }) return Results.NotFound();
            var leads = await LeadTeamsAsync(db, ct);
            var users = await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.DisplayName)
                .Select(u => new { u.Id, u.DisplayName, u.UserName, u.ExtraRoles, Role = u.Resource != null ? u.Resource.Role : null })
                .ToListAsync(ct);
            return Results.Ok(users.Select(u => new
            {
                userId = u.Id, name = u.DisplayName, u.UserName, role = u.Role,
                leads = leads[u.Id].ToList(),
                isManager = Roles.ParseExtra(u.ExtraRoles).Contains(Roles.Funktionschef),
            }));
        });

        // Chefen lämnar över ledningsgruppen till en annan funktionschef (v1.45.2), t.ex. när gruppen skapades från fel
        // konto. Allt i gruppen är kvar. Den nya chefen ser också punkterna som bara är till chefen, och den förra
        // chefen blir vanlig medlem.
        g.MapPost("/owner", async (LeadershipOwnerRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            if (!v.IsOwner) return Problem("Bara chefen lämnar över ledningsgruppen.", 403);
            if (req.UserId == v.UserId) return Problem("Du är redan chef för ledningsgruppen.");
            var target = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == req.UserId && u.IsActive, ct);
            if (target is null || !Roles.ParseExtra(target.ExtraRoles).Contains(Roles.Funktionschef))
                return Problem("Välj ett konto med rollen Funktionschef.");
            var grp = await db.LeadershipGroups.FirstAsync(x => x.Id == v.Group.Id, ct);
            grp.OwnerUserId = target.Id;
            db.LeadershipMembers.RemoveRange(db.LeadershipMembers.Where(m => m.GroupId == grp.Id && m.UserId == target.Id));
            if (!await db.LeadershipMembers.AnyAsync(m => m.GroupId == grp.Id && m.UserId == v.UserId, ct))
                db.LeadershipMembers.Add(new LeadershipMember { GroupId = grp.Id, UserId = v.UserId });
            db.Log(user, Leadership.EntityType, grp.Id, "Ändrad", $"{user.DisplayName()} lämnade över ledningsgruppen till {target.DisplayName}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Chefen flyttar ett planerat möte, t.ex. när veckodagen inte passar en vecka.
        g.MapPut("/meetings/{id:int}", async (int id, LeadershipMeetingRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            if (!v.IsOwner) return Problem("Bara chefen flyttar mötet.", 403);
            var m = await db.LeadershipMeetings.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (m is null) return Results.NotFound();
            if (m.Status != LeadershipMeetingStatus.Planerat) return Problem("Mötet har redan startat.");
            var st = req.StartTime ?? m.StartTime;
            var et = req.EndTime ?? m.EndTime;
            if (!Leadership.ValidTime(st) || !Leadership.ValidTime(et) || string.CompareOrdinal(st, et) >= 0) return Problem("Ange tider som 09:00–10:00.");
            if (req.Date < DateOnly.FromDateTime(DateTime.Now)) return Problem("Välj en dag från och med i dag.");
            m.Date = req.Date;
            m.StartTime = st;
            m.EndTime = et;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} flyttade ledningsgruppens möte till {req.Date:yyyy-MM-dd}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Starta mötet. Läget (nyckeltalen) skickas med och fryses, så att protokollet visar hur det såg ut då.
        g.MapPost("/meetings/{id:int}/start", async (int id, LeadershipStartRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var m = await db.LeadershipMeetings.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (m is null) return Results.NotFound();
            if (m.Status != LeadershipMeetingStatus.Planerat) return Problem("Mötet har redan startat.");
            var snapshot = req.Snapshot is { ValueKind: JsonValueKind.Object } s ? s.GetRawText() : null;
            if (snapshot is { Length: > 20000 }) return Problem("Läget är för stort.");
            m.Status = LeadershipMeetingStatus.Pagar;
            m.StartedAt = DateTime.UtcNow;
            m.Snapshot = snapshot;
            m.CurrentItemId = await db.LeadershipItems.Where(i => i.MeetingId == m.Id && !i.Private && i.Status == LeadershipItemStatus.Kvar)
                .OrderBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => (int?)i.Id).FirstOrDefaultAsync(ct);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} startade ledningsgruppens möte {m.Date:yyyy-MM-dd}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/meetings/{id:int}/current", async (int id, LeadershipCurrentRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var m = await db.LeadershipMeetings.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (m is null) return Results.NotFound();
            if (m.Status != LeadershipMeetingStatus.Pagar) return Problem("Mötet pågår inte.");
            if (req.ItemId is { } iid && !await db.LeadershipItems.AnyAsync(i => i.Id == iid && i.MeetingId == m.Id && !i.Private, ct))
                return Problem("Punkten finns inte på mötet.");
            m.CurrentItemId = req.ItemId;
            // Att bläddra mellan punkterna ändrar inget innehåll och loggas därför inte.
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/meetings/{id:int}/end", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var m = await db.LeadershipMeetings.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (m is null) return Results.NotFound();
            if (m.Status != LeadershipMeetingStatus.Pagar) return Problem("Mötet pågår inte.");
            var next = await Leadership.EndAsync(db, v.Group, m, ct);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} avslutade ledningsgruppens möte {m.Date:yyyy-MM-dd}");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { nextMeetingId = next.Id, nextDate = next.Date });
        });

        // Tidigare möten och ett protokoll.
        g.MapGet("/meetings", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var meetings = await db.LeadershipMeetings.AsNoTracking()
                .Where(m => m.GroupId == v.Group.Id && m.Status == LeadershipMeetingStatus.Avslutat).OrderByDescending(m => m.Date).ToListAsync(ct);
            var ids = meetings.Select(m => m.Id).ToList();
            var items = await db.LeadershipItems.AsNoTracking().Where(i => ids.Contains(i.MeetingId) && !i.Private)
                .GroupBy(i => i.MeetingId).Select(x => new { x.Key, n = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
            var decisions = await db.LeadershipDecisions.AsNoTracking().Where(d => ids.Contains(d.MeetingId))
                .GroupBy(d => d.MeetingId).Select(x => new { x.Key, n = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
            var actions = await db.LeadershipActions.AsNoTracking().Where(a => ids.Contains(a.MeetingId))
                .GroupBy(a => a.MeetingId).Select(x => new { x.Key, n = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.n, ct);
            return Results.Ok(meetings.Select(m => new
            {
                m.Id, m.Date, m.StartTime, m.EndTime, items = items.GetValueOrDefault(m.Id),
                decisions = decisions.GetValueOrDefault(m.Id), actions = actions.GetValueOrDefault(m.Id),
            }));
        });

        g.MapGet("/meetings/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var m = await db.LeadershipMeetings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (m is null) return Results.NotFound();
            // Punkterna som behandlades, och punkter som fick beslut eller åtgärder på mötet men följde med till nästa.
            var touched = await db.LeadershipDecisions.Where(d => d.MeetingId == m.Id && d.ItemId != null).Select(d => d.ItemId!.Value)
                .Concat(db.LeadershipActions.Where(a => a.MeetingId == m.Id && a.ItemId != null).Select(a => a.ItemId!.Value)).ToListAsync(ct);
            var items = await db.LeadershipItems.AsNoTracking().Where(i => (i.MeetingId == m.Id || touched.Contains(i.Id)) && !i.Private)
                .OrderBy(i => i.MeetingId != m.Id).ThenBy(i => i.SortOrder).ThenBy(i => i.Id).ToListAsync(ct);
            var dtos = (await ItemsAsync(db, items, v, ct)).Select(i => i with
            {
                Decisions = i.Decisions.Where(d => d.MeetingId == m.Id).ToList(),
                Actions = i.Actions.Where(a => a.MeetingId == m.Id).ToList(),
            }).ToList();
            return Results.Ok(new { meeting = MeetingDto(m, v.Group), items = dtos });
        });

        // Skicka in en punkt. Hamnar på mötet som är på gång, sist. Ett förslag från appen kan bara tas upp en gång per möte.
        g.MapPost("/items", async (LeadershipItemRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var meeting = await Leadership.CurrentMeetingAsync(db, v.Group, ct);
            var item = new LeadershipItem { GroupId = v.Group.Id, MeetingId = meeting.Id, SubmittedByUserId = v.UserId };
            if (await ApplyAsync(item, req, db, ct) is { } error) return Problem(error);
            // Chefens egna punkter är aldrig "bara chefen".
            item.Private = req.Private && !v.IsOwner;
            item.SuggestionKey = item.Private ? null : Clean(req.SuggestionKey, 120);
            if (item.SuggestionKey is { } key && await db.LeadershipItems.AnyAsync(i => i.MeetingId == meeting.Id && i.SuggestionKey == key, ct))
                return Problem("Förslaget finns redan på agendan.", 409);
            item.SortOrder = (await db.LeadershipItems.Where(i => i.MeetingId == meeting.Id).Select(i => (int?)i.SortOrder).MaxAsync(ct) ?? 0) + 1;
            db.LeadershipItems.Add(item);
            await db.SaveChangesAsync(ct);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Skapad", $"{user.DisplayName()} lade till en punkt till ledningsgruppens möte");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = item.Id });
        });

        g.MapPut("/items/{id:int}", async (int id, LeadershipItemRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == id && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            if (!Leadership.CanEdit(item, v)) return Problem("Bara den som skickade in punkten och chefen kan ändra den.", 403);
            if (await ApplyAsync(item, req, db, ct) is { } error) return Problem(error);
            // Den som skickade in kan göra punkten synlig, men inte göra den privat igen när gruppen redan sett den.
            if (item.Private && !req.Private) item.Private = false;
            item.UpdatedAt = DateTime.UtcNow;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} ändrade en punkt till ledningsgruppens möte");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Fria anteckningar: alla i gruppen skriver på punkter som gruppen ser.
        g.MapPut("/items/{id:int}/notes", async (int id, LeadershipNotesRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == id && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            var notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.TrimEnd();
            if (notes is { Length: > 10000 }) return Problem("Anteckningarna får vara högst 10 000 tecken.");
            if (notes == item.Notes) return Results.NoContent();
            item.Notes = notes;
            item.UpdatedAt = DateTime.UtcNow;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} skrev anteckningar i ledningsgruppens möte");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/items/{id:int}/status", async (int id, LeadershipStatusRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == id && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            if (item.Private) return Problem("Ta upp punkten i gruppen först.");
            item.Status = req.Status;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad",
                $"{user.DisplayName()} markerade en punkt i ledningsgruppens möte som {(req.Status == LeadershipItemStatus.Behandlad ? "behandlad" : "kvar")}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Skjut till nästa möte: punkten flyttar till mötet efter det som är på gång.
        g.MapPost("/items/{id:int}/postpone", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == id && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            if (!v.IsOwner) return Problem("Bara chefen skjuter upp punkter.", 403);
            var meeting = await db.LeadershipMeetings.FirstAsync(m => m.Id == item.MeetingId, ct);
            if (meeting.Status == LeadershipMeetingStatus.Avslutat) return Problem("Mötet är avslutat.");
            var next = await db.LeadershipMeetings.Where(m => m.GroupId == v.Group.Id && m.Status == LeadershipMeetingStatus.Planerat && m.Date > meeting.Date)
                .OrderBy(m => m.Date).FirstOrDefaultAsync(ct);
            if (next is null)
            {
                next = new LeadershipMeeting
                {
                    GroupId = v.Group.Id, StartTime = v.Group.StartTime, EndTime = v.Group.EndTime,
                    Date = Leadership.NextDate(v.Group, meeting.Date.AddDays(1), await WorkCalendar.LoadAsync(db, ct)),
                };
                db.LeadershipMeetings.Add(next);
                await db.SaveChangesAsync(ct);
            }
            if (meeting.CurrentItemId == item.Id) meeting.CurrentItemId = null;
            item.MeetingId = next.Id;
            item.SortOrder = 0;
            item.CarryCount++;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} sköt upp en punkt till ledningsgruppens nästa möte");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapDelete("/items/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == id && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            if (!Leadership.CanEdit(item, v)) return Problem("Bara den som skickade in punkten och chefen kan ta bort den.", 403);
            if (await db.LeadershipDecisions.AnyAsync(d => d.ItemId == id, ct) || await db.LeadershipActions.AnyAsync(a => a.ItemId == id, ct))
                return Problem("Punkten har beslut eller åtgärder. Ta bort dem först.");
            db.LeadershipItems.Remove(item);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Borttagen", $"{user.DisplayName()} tog bort en punkt från ledningsgruppens möte");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Chefen drar punkterna i den ordning de ska tas (ingen röstning).
        g.MapPut("/items/order", async (LeadershipOrderRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            if (!v.IsOwner) return Problem("Bara chefen ordnar agendan.", 403);
            var items = await db.LeadershipItems.Where(i => i.GroupId == v.Group.Id && req.Ids.Contains(i.Id)).ToListAsync(ct);
            for (var i = 0; i < req.Ids.Count; i++)
                if (items.FirstOrDefault(x => x.Id == req.Ids[i]) is { } item) item.SortOrder = i + 1;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} ändrade ordningen på ledningsgruppens agenda");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---- Beslut ----
        g.MapGet("/decisions", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var decisions = await db.LeadershipDecisions.AsNoTracking().Where(d => d.GroupId == v.Group.Id)
                .OrderByDescending(d => d.CreatedAt).ToListAsync(ct);
            return Results.Ok(await DecisionsAsync(db, decisions, v, ct));
        });

        g.MapPost("/decisions", async (LeadershipDecisionRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == req.ItemId && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return Results.NotFound();
            if (item.Private) return Problem("Ta upp punkten i gruppen först.");
            if (Clean(req.Text, 1000) is not { } text) return Problem("Skriv beslutet.");
            var d = new LeadershipDecision { GroupId = v.Group.Id, MeetingId = item.MeetingId, ItemId = item.Id, Text = text, CreatedByUserId = v.UserId };
            db.LeadershipDecisions.Add(d);
            await db.SaveChangesAsync(ct);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Skapad", $"{user.DisplayName()} skrev ett beslut i ledningsgruppens möte");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = d.Id });
        });

        g.MapPut("/decisions/{id:int}", async (int id, LeadershipDecisionRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var d = await db.LeadershipDecisions.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (d is null) return Results.NotFound();
            if (Clean(req.Text, 1000) is not { } text) return Problem("Skriv beslutet.");
            d.Text = text;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} ändrade ett beslut i ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapDelete("/decisions/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var d = await db.LeadershipDecisions.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (d is null) return Results.NotFound();
            db.LeadershipDecisions.Remove(d);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Borttagen", $"{user.DisplayName()} tog bort ett beslut i ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // ---- Åtgärder ----
        g.MapGet("/actions", async (AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            return Results.Ok(await ActionsAsync(db, db.LeadershipActions.Where(a => a.GroupId == v.Group.Id), ct));
        });

        g.MapPost("/actions", async (LeadershipActionRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var a = new LeadershipAction { GroupId = v.Group.Id, CreatedByUserId = v.UserId };
            if (await ApplyActionAsync(a, req, v, db, ct) is { } error) return Problem(error);
            db.LeadershipActions.Add(a);
            await db.SaveChangesAsync(ct);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Skapad", $"{user.DisplayName()} lade till en åtgärd i ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { id = a.Id });
        });

        g.MapPut("/actions/{id:int}", async (int id, LeadershipActionRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var a = await db.LeadershipActions.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (a is null) return Results.NotFound();
            if (await ApplyActionAsync(a, req with { ItemId = a.ItemId }, v, db, ct) is { } error) return Problem(error);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} ändrade en åtgärd i ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPut("/actions/{id:int}/done", async (int id, LeadershipDoneRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var a = await db.LeadershipActions.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (a is null) return Results.NotFound();
            a.DoneAt = req.Done ? a.DoneAt ?? DateTime.UtcNow : null;
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad",
                $"{user.DisplayName()} markerade en åtgärd i ledningsgruppen som {(req.Done ? "klar" : "inte klar")}");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapDelete("/actions/{id:int}", async (int id, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            var a = await db.LeadershipActions.FirstOrDefaultAsync(x => x.Id == id && x.GroupId == v.Group.Id, ct);
            if (a is null) return Results.NotFound();
            db.LeadershipActions.Remove(a);
            db.Log(user, Leadership.EntityType, v.Group.Id, "Borttagen", $"{user.DisplayName()} tog bort en åtgärd i ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Inte nu på ett förslag från appen. Visas igen när läget ändras (ett annat Fingerprint).
        g.MapPost("/dismissals", async (LeadershipDismissRequest req, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
        {
            if (await Leadership.ViewerAsync(db, user, ct) is not { } v) return Results.NotFound();
            if (Clean(req.Key, 120) is not { } key || Clean(req.Fingerprint, 120) is not { } fp) return Problem("Ogiltigt förslag.");
            var d = await db.LeadershipDismissals.FirstOrDefaultAsync(x => x.GroupId == v.Group.Id && x.Key == key, ct);
            if (d is null) db.LeadershipDismissals.Add(new LeadershipDismissal { GroupId = v.Group.Id, Key = key, Fingerprint = fp });
            else
            {
                d.Fingerprint = fp;
                d.DismissedAt = DateTime.UtcNow;
            }
            db.Log(user, Leadership.EntityType, v.Group.Id, "Ändrad", $"{user.DisplayName()} valde Inte nu på ett förslag till ledningsgruppen");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    // ---- Hjälpare ----

    private static object GroupDto(LeadershipGroup g) => new
    {
        g.Name, g.OwnerUserId, g.MeetingWeekday, g.StartTime, g.EndTime, g.MeetingUrl, g.SkipHolidays, g.DeadlineDaysBefore,
        g.DeadlineTime, g.ReminderEnabled, g.ReminderDaysBefore, g.ReminderTime, g.ReminderOnlyMissing, g.ReminderOpenActions,
        g.ReminderText, g.SuggestOverPercent, g.SuggestMissingHours, g.SuggestAbsencePercent, g.SuggestEolMonths,
    };

    private static LeadershipMeetingDto MeetingDto(LeadershipMeeting m, LeadershipGroup g) =>
        new(m.Id, m.Date, m.StartTime, m.EndTime, m.Status, m.StartedAt, m.EndedAt, m.CurrentItemId,
            m.Snapshot is { } s ? JsonSerializer.Deserialize<JsonElement>(s) : null,
            Leadership.At(m.Date, g.DeadlineDaysBefore, g.DeadlineTime));

    /// <summary>
    /// Teamledarna per konto (v1.45.2), med samma regel som frånvaron (<see cref="Absences.LeadUsersAsync"/>): kontot som
    /// valts på teamsidan, annars kontot som hör till personen med teamledarens namn.
    /// </summary>
    private static async Task<ILookup<int, string>> LeadTeamsAsync(AppDbContext db, CancellationToken ct)
    {
        var map = await Absences.LeadUsersAsync(db, null, ct);
        var names = await db.Teams.AsNoTracking().Where(t => t.IsActive).Select(t => new { t.Id, t.Name }).ToListAsync(ct);
        return names.Where(t => map.GetValueOrDefault(t.Id) is not null).OrderBy(t => t.Name)
            .ToLookup(t => map[t.Id]!.Value, t => t.Name);
    }

    private static async Task<List<LeadershipMemberDto>> MembersAsync(AppDbContext db, LeadershipGroup g, CancellationToken ct)
    {
        var ids = await Leadership.MemberIdsAsync(db, g, ct);
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, Slug = u.Resource != null ? u.Resource.Slug : null, Role = u.Resource != null ? u.Resource.Role : null })
            .ToListAsync(ct);
        var leads = await LeadTeamsAsync(db, ct);
        return ids.Select(id => users.FirstOrDefault(u => u.Id == id) is { } u
                ? new LeadershipMemberDto(u.Id, u.DisplayName,
                    id == g.OwnerUserId ? "Chef" : leads[id].Any() ? $"Teamledare {string.Join(", ", leads[id])}" : u.Role,
                    u.Slug, id == g.OwnerUserId)
                : null)
            .OfType<LeadershipMemberDto>().ToList();
    }

    private static async Task<string?> ApplyAsync(LeadershipItem item, LeadershipItemRequest req, AppDbContext db, CancellationToken ct)
    {
        if (Clean(req.Title, 160) is not { } title) return "Skriv en rubrik.";
        if (req.Minutes is < 0 or > 240) return "Ange tiden i minuter, högst 240.";
        if (req.Background is { Length: > 2000 }) return "Bakgrunden får vara högst 2 000 tecken.";
        if (req.LinkType is { } lt)
        {
            if (!Leadership.LinkTypes.Contains(lt) || req.LinkId is not { } lid) return "Okänd koppling.";
            var exists = lt switch
            {
                "Uppdrag" => await db.Assignments.AnyAsync(a => a.Id == lid, ct),
                "Team" => await db.Teams.AnyAsync(t => t.Id == lid, ct),
                "Person" => await db.Resources.AnyAsync(r => r.Id == lid, ct),
                _ => await db.Applications.AnyAsync(a => a.Id == lid, ct),
            };
            if (!exists) return $"{lt} finns inte.";
        }
        item.Title = title;
        item.Kind = req.Kind;
        item.Background = Clean(req.Background, 2000);
        item.Minutes = req.Minutes is > 0 ? req.Minutes : null;
        item.LinkType = req.LinkType;
        item.LinkId = req.LinkType is null ? null : req.LinkId;
        return null;
    }

    private static async Task<string?> ApplyActionAsync(LeadershipAction a, LeadershipActionRequest req, Leadership.Viewer v, AppDbContext db,
        CancellationToken ct)
    {
        if (Clean(req.Title, 200) is not { } title) return "Skriv vad som ska göras.";
        var members = await Leadership.MemberIdsAsync(db, v.Group, ct);
        if (!members.Contains(req.AssigneeUserId)) return "Ansvarig måste vara med i ledningsgruppen.";
        if (a.Id == 0)
        {
            if (req.ItemId is not { } iid) return "Välj punkten som åtgärden hör till.";
            var item = await db.LeadershipItems.FirstOrDefaultAsync(i => i.Id == iid && i.GroupId == v.Group.Id, ct);
            if (item is null || !Leadership.CanSee(item, v)) return "Punkten finns inte.";
            if (item.Private) return "Ta upp punkten i gruppen först.";
            a.ItemId = item.Id;
            a.MeetingId = item.MeetingId;
        }
        a.Title = title;
        a.AssigneeUserId = req.AssigneeUserId;
        a.DueDate = req.DueDate;
        return null;
    }

    private static async Task<Dictionary<(string, int), LeadershipLinkDto>> LinksAsync(AppDbContext db, IEnumerable<LeadershipItem> items,
        CancellationToken ct)
    {
        var list = items.Where(i => i.LinkType != null && i.LinkId != null).Select(i => (i.LinkType!, i.LinkId!.Value)).Distinct().ToList();
        var result = new Dictionary<(string, int), LeadershipLinkDto>();
        List<int> Ids(string t) => list.Where(x => x.Item1 == t).Select(x => x.Item2).ToList();
        var a = Ids("Uppdrag");
        foreach (var x in await db.Assignments.AsNoTracking().Where(x => a.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync(ct))
            result[("Uppdrag", x.Id)] = new("Uppdrag", x.Id, x.Name, $"/uppdrag/{x.Id}");
        var t = Ids("Team");
        foreach (var x in await db.Teams.AsNoTracking().Where(x => t.Contains(x.Id)).Select(x => new { x.Id, x.Name, x.Slug }).ToListAsync(ct))
            result[("Team", x.Id)] = new("Team", x.Id, x.Name, $"/team/{x.Slug}");
        var p = Ids("Person");
        foreach (var x in await db.Resources.AsNoTracking().Where(x => p.Contains(x.Id)).Select(x => new { x.Id, x.Name, x.Slug }).ToListAsync(ct))
            result[("Person", x.Id)] = new("Person", x.Id, x.Name, $"/person/{x.Slug}");
        var ap = Ids("Applikation");
        foreach (var x in await db.Applications.AsNoTracking().Where(x => ap.Contains(x.Id)).Select(x => new { x.Id, x.Name, x.Slug }).ToListAsync(ct))
            result[("Applikation", x.Id)] = new("Applikation", x.Id, x.Name, $"/applikationer/{x.Slug}");
        return result;
    }

    private static async Task<List<LeadershipItemDto>> ItemsAsync(AppDbContext db, List<LeadershipItem> items, Leadership.Viewer v, CancellationToken ct)
    {
        var ids = items.Select(i => i.Id).ToList();
        var links = await LinksAsync(db, items, ct);
        var names = await NamesAsync(db, items.Select(i => i.SubmittedByUserId), ct);
        var decisions = await DecisionsAsync(db, await db.LeadershipDecisions.AsNoTracking().Where(d => d.ItemId != null && ids.Contains(d.ItemId.Value))
            .OrderBy(d => d.CreatedAt).ToListAsync(ct), v, ct);
        var actions = await ActionsAsync(db, db.LeadershipActions.Where(a => a.ItemId != null && ids.Contains(a.ItemId.Value)), ct);
        return items.Select(i => new LeadershipItemDto(i.Id, i.MeetingId, i.Title, i.Kind, i.Background, i.Notes, i.Minutes,
            i.LinkType is { } lt && i.LinkId is { } lid ? links.GetValueOrDefault((lt, lid)) : null, i.SubmittedByUserId,
            names.GetValueOrDefault(i.SubmittedByUserId) ?? "", i.Private, i.SuggestionKey, i.SortOrder, i.Status, i.CarryCount,
            Leadership.CanEdit(i, v), decisions.Where(d => d.ItemId == i.Id).ToList(), actions.Where(a => a.ItemId == i.Id).ToList())).ToList();
    }

    private static async Task<Dictionary<int, string>> NamesAsync(AppDbContext db, IEnumerable<int> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
    }

    private static async Task<List<LeadershipDecisionDto>> DecisionsAsync(AppDbContext db, List<LeadershipDecision> decisions, Leadership.Viewer v,
        CancellationToken ct)
    {
        var itemIds = decisions.Where(d => d.ItemId != null).Select(d => d.ItemId!.Value).Distinct().ToList();
        var items = await db.LeadershipItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var meetingIds = decisions.Select(d => d.MeetingId).Distinct().ToList();
        var dates = await db.LeadershipMeetings.AsNoTracking().Where(m => meetingIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Date, ct);
        var links = await LinksAsync(db, items.Values, ct);
        var names = await NamesAsync(db, decisions.Select(d => d.CreatedByUserId), ct);
        return decisions
            .Where(d => d.ItemId is not { } iid || !items.TryGetValue(iid, out var it) || Leadership.CanSee(it, v))
            .Select(d =>
            {
                var item = d.ItemId is { } iid ? items.GetValueOrDefault(iid) : null;
                return new LeadershipDecisionDto(d.Id, d.Text, d.MeetingId, dates.GetValueOrDefault(d.MeetingId), d.ItemId, item?.Title,
                    item is { LinkType: { } lt, LinkId: { } lid } ? links.GetValueOrDefault((lt, lid)) : null,
                    names.GetValueOrDefault(d.CreatedByUserId) ?? "", d.CreatedAt);
            }).ToList();
    }

    private static async Task<List<LeadershipActionDto>> ActionsAsync(AppDbContext db, IQueryable<LeadershipAction> query, CancellationToken ct)
    {
        var actions = await query.AsNoTracking().OrderBy(a => a.DoneAt != null).ThenBy(a => a.DueDate == null).ThenBy(a => a.DueDate)
            .ThenBy(a => a.Id).ToListAsync(ct);
        if (actions.Count == 0) return [];
        var meetingIds = actions.Select(a => a.MeetingId).Distinct().ToList();
        var meetings = await db.LeadershipMeetings.AsNoTracking().Where(m => meetingIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        var groupId = actions[0].GroupId;
        // Hur många möten åtgärden har följt med: avslutade möten efter mötet där den kom till.
        var ended = await db.LeadershipMeetings.AsNoTracking().Where(m => m.GroupId == groupId && m.Status == LeadershipMeetingStatus.Avslutat)
            .Select(m => m.Date).ToListAsync(ct);
        var itemIds = actions.Where(a => a.ItemId != null).Select(a => a.ItemId!.Value).Distinct().ToList();
        var titles = await db.LeadershipItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Title, ct);
        var names = await NamesAsync(db, actions.Select(a => a.AssigneeUserId), ct);
        return actions.Select(a =>
        {
            var date = meetings.TryGetValue(a.MeetingId, out var m) ? m.Date : default;
            return new LeadershipActionDto(a.Id, a.Title, a.AssigneeUserId, names.GetValueOrDefault(a.AssigneeUserId) ?? "", a.DueDate, a.DoneAt,
                a.MeetingId, date, a.ItemId, a.ItemId is { } iid ? titles.GetValueOrDefault(iid) : null,
                a.DoneAt == null ? ended.Count(d => d > date) : 0);
        }).ToList();
    }
}
