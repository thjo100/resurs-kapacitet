using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;

namespace ResursKapacitet.Api.Services;

/// <summary>
/// Ledningsgruppens veckomöte (v1.45). Se docs/plan-ledningsgrupp.md.
/// Minsta behörighet: bara medlemmarna når något om gruppen. Alla andra, även admin och planerare, får 404.
/// Punkter som är <i>Bara chefen</i> syns bara för chefen och den som skickade in dem.
/// Ändringsloggen får bara att något skapats eller ändrats, aldrig innehållet, och raderna syns bara för medlemmarna och admin.
/// </summary>
public static class Leadership
{
    public const string EntityType = "Ledningsgrupp";
    public static readonly string[] LinkTypes = ["Uppdrag", "Team", "Person", "Applikation"];

    /// <summary>Den inloggade i förhållande till gruppen. Null = inte medlem (eller ingen grupp).</summary>
    public sealed record Viewer(LeadershipGroup Group, int UserId, bool IsOwner);

    public static Task<LeadershipGroup?> GroupAsync(AppDbContext db, CancellationToken ct = default) =>
        db.LeadershipGroups.OrderBy(g => g.Id).FirstOrDefaultAsync(ct);

    public static async Task<Viewer?> ViewerAsync(AppDbContext db, ClaimsPrincipal user, CancellationToken ct = default)
    {
        if (user.UserId() is not { } uid) return null;
        var group = await GroupAsync(db, ct);
        if (group is null) return null;
        if (group.OwnerUserId == uid) return new Viewer(group, uid, true);
        var member = await db.LeadershipMembers.AnyAsync(m => m.GroupId == group.Id && m.UserId == uid, ct);
        if (!member) return null;
        // Ett inaktivt konto når inget (det kan inte heller logga in, men kakan kan finnas kvar en stund).
        return await db.Users.AnyAsync(u => u.Id == uid && u.IsActive, ct) ? new Viewer(group, uid, false) : null;
    }

    /// <summary>Medlemmarnas konton, chefen först.</summary>
    public static async Task<List<int>> MemberIdsAsync(AppDbContext db, LeadershipGroup g, CancellationToken ct = default)
    {
        var ids = await db.LeadershipMembers.Where(m => m.GroupId == g.Id).Select(m => m.UserId).ToListAsync(ct);
        return [g.OwnerUserId, .. ids.Where(i => i != g.OwnerUserId)];
    }

    /// <summary>Får den inloggade se punkten? Bara chefen-punkter: chefen och den som skickade in.</summary>
    public static bool CanSee(LeadershipItem item, Viewer v) => !item.Private || v.IsOwner || item.SubmittedByUserId == v.UserId;

    /// <summary>Får den inloggade ändra rubrik, bakgrund och koppling? Den som skickade in och chefen.</summary>
    public static bool CanEdit(LeadershipItem item, Viewer v) => v.IsOwner || item.SubmittedByUserId == v.UserId;

    public static bool ValidTime(string? t) =>
        t is { Length: 5 } && TimeOnly.TryParseExact(t, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public static TimeOnly Time(string t) =>
        TimeOnly.TryParseExact(t, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v : new TimeOnly(9, 0);

    /// <summary>
    /// Nästa mötesdag från och med <paramref name="from"/>: veckodagen, och med SkipHolidays hoppas helgdagar och klämdagar över
    /// (då blir det nästa vecka, inte en annan dag samma vecka).
    /// </summary>
    public static DateOnly NextDate(LeadershipGroup g, DateOnly from, WorkCalendar cal)
    {
        var d = from;
        while ((int)d.DayOfWeek != g.MeetingWeekday) d = d.AddDays(1);
        for (var i = 0; i < 10 && g.SkipHolidays && !cal.IsWorkday(d); i++) d = d.AddDays(7);
        return d;
    }

    /// <summary>
    /// Mötet som är på gång: det som pågår eller det närmaste planerade. Finns inget skapas nästa möte enligt inställningarna.
    /// </summary>
    public static async Task<LeadershipMeeting> CurrentMeetingAsync(AppDbContext db, LeadershipGroup g, CancellationToken ct = default)
    {
        var open = await db.LeadershipMeetings.Where(m => m.GroupId == g.Id && m.Status != LeadershipMeetingStatus.Avslutat)
            .OrderBy(m => m.Status == LeadershipMeetingStatus.Pagar ? 0 : 1).ThenBy(m => m.Date).FirstOrDefaultAsync(ct);
        if (open is not null) return open;
        var last = await db.LeadershipMeetings.Where(m => m.GroupId == g.Id).OrderByDescending(m => m.Date)
            .Select(m => (DateOnly?)m.Date).FirstOrDefaultAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var from = last is { } l && l >= today ? l.AddDays(1) : today;
        var meeting = new LeadershipMeeting
        {
            GroupId = g.Id, Date = NextDate(g, from, await WorkCalendar.LoadAsync(db, ct)), StartTime = g.StartTime, EndTime = g.EndTime,
        };
        db.LeadershipMeetings.Add(meeting);
        await db.SaveChangesAsync(ct);
        return meeting;
    }

    public static DateTime At(DateOnly date, int daysBefore, string time) =>
        date.AddDays(-Math.Clamp(daysBefore, 0, 6)).ToDateTime(Time(time));

    /// <summary>Ska den inloggade få påminnelsen nu? Från påminnelsetiden till att mötet startar.</summary>
    public static bool ReminderDue(LeadershipGroup g, LeadershipMeeting m, DateTime now, bool submitted, bool openActions)
    {
        if (!g.ReminderEnabled || m.Status != LeadershipMeetingStatus.Planerat) return false;
        if (now < At(m.Date, g.ReminderDaysBefore, g.ReminderTime) || now >= m.Date.ToDateTime(Time(m.StartTime))) return false;
        return !g.ReminderOnlyMissing || !submitted || (g.ReminderOpenActions && openActions);
    }

    /// <summary>
    /// Avslutar mötet. Punkter som inte hanns med följer med till nästa möte, sist i ordningen, och räknar hur många gånger.
    /// </summary>
    public static async Task<LeadershipMeeting> EndAsync(AppDbContext db, LeadershipGroup g, LeadershipMeeting m, CancellationToken ct)
    {
        m.Status = LeadershipMeetingStatus.Avslutat;
        m.EndedAt = DateTime.UtcNow;
        m.CurrentItemId = null;
        await db.SaveChangesAsync(ct);
        var next = await CurrentMeetingAsync(db, g, ct);
        var left = await db.LeadershipItems.Where(i => i.MeetingId == m.Id && i.Status == LeadershipItemStatus.Kvar)
            .OrderBy(i => i.SortOrder).ToListAsync(ct);
        var order = await db.LeadershipItems.Where(i => i.MeetingId == next.Id).Select(i => (int?)i.SortOrder).MaxAsync(ct) ?? 0;
        foreach (var item in left)
        {
            item.MeetingId = next.Id;
            item.SortOrder = ++order;
            if (!item.Private) item.CarryCount++;
        }
        await db.SaveChangesAsync(ct);
        return next;
    }
}
