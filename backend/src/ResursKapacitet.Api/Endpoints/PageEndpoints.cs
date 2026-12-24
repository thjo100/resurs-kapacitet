using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Endpoints;

public record PersonRefDto(int Id, string Name, string Slug, long? PhotoVersion = null);

public record TeamRefDto(int Id, string Name, string Slug, string Color);

public record TeamLinkDto(int Id, string Label, string Url);

public record LastEditDto(string User, DateTime Timestamp);

public record TeamCardDto(
    int Id, string Name, string Slug, string? Lead, PersonRefDto? LeadPerson, string? Description, string Color,
    bool IsActive, int SortOrder, int People, int Assignments, List<MonthRef> Months, int[]? Allocated, int[]? Capacity);

/// <summary>EmploymentPercent är den ordinarie graden och EmploymentNow graden som gäller i dag (v1.15).</summary>
public record TeamMemberDto(
    int Id, string Name, string Slug, string? Role, ResourceType Type, int EmploymentPercent, bool IsLead,
    long? PhotoVersion, int[]? Allocated, int[]? Capacity, int? EmploymentNow = null, List<PersonFocusDto>? FocusAreas = null,
    DateOnly? StartDate = null, DateOnly? EndDate = null);

/// <summary>InheritedCode (v1.12): objektets grund-tidkod när uppdraget saknar egen tidkod.</summary>
public record TeamAssignmentDto(
    int Id, string Name, string? ObjectName, string? ObjectColor, AssignmentStatus Status, List<PersonRefDto> People,
    int Hours, List<TimeCodeDto>? TimeCodes = null, InheritedCodeDto? InheritedCode = null);

/// <summary>Applikation som teamet förvaltar, med tidkoden från applikationens första uppdrag.</summary>
public record TeamAppDto(int Id, string Name, string Slug, TimeCodeDto? TimeCode, int MoreTimeCodes, int Assignments);

/// <summary>Teknik i teamets applikationer som behöver uppgraderas (v1.9).</summary>
public record TeamTechDto(int OptionId, string Label, OptionLifecycle Lifecycle, DateOnly? SupportEndsOn, string Text,
    List<string> Applications);

/// <summary>En kompetens i teamet (v1.16.1): medlemmarna som har den, i samma ordning som Members.</summary>
public record TeamSkillDto(int Id, string Name, string? Category, List<int> Members);

public record TeamPageDto(
    int Id, string Name, string Slug, string? Lead, PersonRefDto? LeadPerson, string? Description, string Color,
    bool IsActive, string? About, string? OrderInfo, List<TeamLinkDto> Links, List<string> HiddenSections,
    List<MonthRef> Months, List<TeamMemberDto> Members, int[]? TotalAllocated, int[]? TotalCapacity,
    List<TeamAssignmentDto>? Assignments, bool CanEdit, LastEditDto? LastEdit, List<TeamAppDto>? Applications = null,
    List<TeamTechDto>? Tech = null, List<TeamSkillDto>? Skills = null, TeamLayoutDto? Layout = null,
    bool CanEditBasics = false);

public record TeamLinkRequest(string? Label, string? Url);

/// <summary>Layout (v1.40): null lämnar upplägget orört.</summary>
public record TeamPageRequest(
    string Name, string? Lead, string? Description, string? Color, string? Slug, string? About, string? OrderInfo,
    List<TeamLinkRequest>? Links, List<string>? HiddenSections, TeamLayoutDto? Layout = null);

/// <summary>InheritedCode (v1.12): objektets grund-tidkod när uppdraget saknar egen tidkod.</summary>
public record PersonAssignmentDto(
    int Id, string Name, string? ObjectName, string? ObjectColor, AssignmentStatus Status, int[] Hours,
    List<TimeCodeDto>? TimeCodes = null, InheritedCodeDto? InheritedCode = null);

public record PersonAbsenceDto(int Year, int Month, int Hours, string? Reason);

public record PersonPageDto(
    int Id, string Name, string Slug, string? Role, ResourceType Type, int EmploymentPercent, DateOnly? StartDate,
    DateOnly? EndDate, bool IsActive, TeamRefDto? Team, bool IsTeamLead,
    string? Status, DateTime? StatusUntil, string? AboutHtml, List<string> Skills, string? CoverColor, string CoverPattern,
    List<string> HiddenSections, long? PhotoVersion, bool CanEdit, bool IsSelf, UserRole? AccountRole,
    List<MonthRef> Months, List<PersonAssignmentDto>? Assignments, int[]? WindowAllocated, int[]? WindowCapacity,
    int Year, int[]? YearAllocated, int[]? YearCapacity, List<PersonAbsenceDto> Absences,
    List<ChangeDto>? RecentChanges, List<string>? SuggestedSkills, LastEditDto? LastEdit,
    List<TeamLinkDto>? Links = null, int? EmploymentNow = null, List<EmploymentPeriodDto>? EmploymentPeriods = null,
    List<PersonFocusDto>? FocusAreas = null);

/// <summary>
/// Links = null lämnar länkarna orörda (äldre klienter skickar inte med dem). FocusAreas (v1.17): fokusområdenas namn,
/// null lämnar dem orörda. Områdesansvarig påverkas inte.
/// </summary>
public record ProfileRequest(
    string? Status, DateTime? StatusUntil, string? AboutHtml, List<string>? Skills, string? CoverColor,
    string? CoverPattern, List<string>? HiddenSections, List<TeamLinkRequest>? Links = null, List<string>? FocusAreas = null);

/// <summary>En person i listan Utvecklare (/utvecklare).</summary>
public record PersonCardDto(
    int Id, string Name, string Slug, string? Role, ResourceType Type, bool IsActive, TeamRefDto? Team, bool IsTeamLead,
    string? Status, List<string> Skills, long? PhotoVersion, int[]? Allocated, int[]? Capacity,
    List<PersonFocusDto>? FocusAreas = null, DateOnly? StartDate = null, DateOnly? EndDate = null);

public record PeopleListDto(List<MonthRef> Months, List<PersonCardDto> People);

/// <summary>Teamsidor (/team, /team/:slug) och personsidor (/person/:slug).</summary>
public static class PageEndpoints
{
    public const int MaxPhotoBytes = 2 * 1024 * 1024;

    public static void MapPageEndpoints(this IEndpointRouteBuilder app)
    {
        MapTeamPages(app);
        MapPeople(app);

        // Sök i allt (toppmenyn och /sok). Visar bara det användaren får se.
        app.MapGet("/api/search", async (string? q, AppDbContext db, ClaimsPrincipal user, CancellationToken ct) =>
            await Search.RunAsync(db, q, IsPlanner(user), ct));
    }

    internal static bool IsPlanner(ClaimsPrincipal user) =>
        user.IsInRole(nameof(UserRole.Planerare)) || user.IsInRole(nameof(UserRole.Admin));

    private static long? PhotoVersion(DateTime? updatedAt) => updatedAt is { } u ? PersonPages.PhotoVersion(u) : null;

    /// <summary>Profilbildernas versioner per resurs. Den som saknar bild finns inte med.</summary>
    internal static Dictionary<int, long> PhotoVersions(AppDbContext db) =>
        db.ProfilePhotos.AsNoTracking().Select(p => new { p.ResourceId, p.UpdatedAt })
            .AsEnumerable().ToDictionary(p => p.ResourceId, p => PersonPages.PhotoVersion(p.UpdatedAt));

    internal static long? PhotoOf(Dictionary<int, long> versions, int resourceId) =>
        versions.TryGetValue(resourceId, out var v) ? v : null;

    /// <summary>Teamledaren anges som text. Finns en resurs med samma namn länkas den.</summary>
    private static Resource? LeadResource(Team team, IEnumerable<Resource> resources) =>
        string.IsNullOrWhiteSpace(team.Lead)
            ? null
            : resources.Where(r => string.Equals(r.Name.Trim(), team.Lead.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.TeamId == team.Id).ThenByDescending(r => r.IsActive).FirstOrDefault();

    internal static async Task<LastEditDto?> LastEditAsync(AppDbContext db, ClaimsPrincipal user, string entityType, int id) =>
        !ChangeLog.CanRead(user) ? null : await (await ChangeLogAccess.VisibleAsync(db.ChangeLog.AsNoTracking(), db, user))
            .Where(c => c.EntityType == entityType && c.EntityId == id)
            .OrderByDescending(c => c.Id).Select(c => new LastEditDto(c.User, c.Timestamp)).FirstOrDefaultAsync();

    /// <summary>Id som en adress pekar på: nuvarande adress, en gammal adress (alias) eller ett id.</summary>
    private static Task<int?> ResolveSlugAsync(AppDbContext db, string kind, string slug) => Slugs.ResolveAsync(db, kind, slug);

    // ---------------- Team ----------------
    private static void MapTeamPages(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/teams");

        // Alla team med nyckeltal för kommande tre månader (/team).
        g.MapGet("/pages", async (AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var settings = await store.GetAsync();
            var planner = IsPlanner(user);
            var teams = await db.Teams.AsNoTracking().Where(t => planner || t.IsActive)
                .OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync();
            var resources = await db.Resources.AsNoTracking().ToListAsync();
            var members = resources.Where(r => r.IsActive && r.TeamId != null).ToList();
            var window = await LoadWindow.BuildAsync(db, settings, members, LoadWindow.Upcoming(DateTime.Now));
            var photos = PhotoVersions(db);

            return teams.Select(t =>
            {
                var own = members.Where(r => r.TeamId == t.Id).ToList();
                var showOccupancy = !Sections.Parse(t.HiddenSections, TeamPages.Sections).Contains(TeamPages.Occupancy);
                var lead = LeadResource(t, resources);
                var assignments = window.ByAssignment.Where(kv => own.Any(r => r.Id == kv.Key.ResourceId) && kv.Value.Sum() > 0)
                    .Select(kv => kv.Key.AssignmentId).Distinct().Count();
                return new TeamCardDto(t.Id, t.Name, t.Slug ?? "", t.Lead,
                    lead is null ? null : new PersonRefDto(lead.Id, lead.Name, lead.Slug ?? "", PhotoOf(photos, lead.Id)),
                    t.Description, t.Color, t.IsActive, t.SortOrder, own.Count, assignments, window.Months,
                    showOccupancy ? Sum(own.Select(r => window.AllocatedOf(r.Id)), window.Months.Count) : null,
                    showOccupancy ? Sum(own.Select(r => window.CapacityOf(r.Id)), window.Months.Count) : null);
            });
        });

        g.MapGet("/page/{slug}", async (string slug, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var teamId = await ResolveSlugAsync(db, Slugs.TeamKind, slug);
            var team = await db.Teams.AsNoTracking().Include(t => t.Links).FirstOrDefaultAsync(t => t.Id == teamId);
            if (team is null || (!team.IsActive && !IsPlanner(user))) return Results.NotFound();
            var settings = await store.GetAsync();
            var hidden = Sections.Parse(team.HiddenSections, TeamPages.Sections);
            var resources = await db.Resources.AsNoTracking().ToListAsync();
            var members = resources.Where(r => r.TeamId == team.Id && r.IsActive)
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToList();
            var lead = LeadResource(team, resources);
            var window = await LoadWindow.BuildAsync(db, settings, members, LoadWindow.Upcoming(DateTime.Now));
            var photos = PhotoVersions(db);
            var showOccupancy = !hidden.Contains(TeamPages.Occupancy);
            var n = window.Months.Count;

            List<TeamAssignmentDto>? assignments = null;
            if (!hidden.Contains(TeamPages.Assignments))
            {
                var memberIds = members.Select(r => r.Id).ToHashSet();
                // Uppdrag där teamets medlemmar har en rad: planerade timmar de närmaste månaderna, eller pågående/planerade.
                var rows = await db.Allocations.AsNoTracking()
                    .Where(a => memberIds.Contains(a.ResourceId))
                    .Select(a => new { a.ResourceId, a.AssignmentId }).ToListAsync();
                var asgIds = rows.Select(r => r.AssignmentId).Distinct().ToList();
                var asgs = await db.Assignments.AsNoTracking().Include(a => a.Object).Include(a => a.TimeCodes)
                    .Where(a => asgIds.Contains(a.Id)).ToListAsync();
                assignments = asgs.Select(a =>
                    {
                        var people = rows.Where(r => r.AssignmentId == a.Id).Select(r => r.ResourceId).Distinct()
                            .Select(id => members.First(m => m.Id == id)).OrderBy(m => m.SortOrder).ToList();
                        var hours = people.Sum(p => window.ByAssignment.GetValueOrDefault((p.Id, a.Id))?.Sum() ?? 0);
                        return (a, people, hours);
                    })
                    .Where(x => x.hours > 0 || x.a.Status is AssignmentStatus.Pagaende or AssignmentStatus.Planerad)
                    .OrderByDescending(x => x.hours).ThenBy(x => x.a.Priority)
                    .Select(x => new TeamAssignmentDto(x.a.Id, x.a.Name, x.a.Object?.Name, x.a.Object?.Color, x.a.Status,
                        x.people.Select(p => new PersonRefDto(p.Id, p.Name, p.Slug ?? "")).ToList(), x.hours,
                        TimeCodes.Dtos(x.a.TimeCodes), TimeCodes.Inherited(x.a)))
                    .ToList();
            }

            // Applikationer som teamet förvaltar. Dolda delar lämnas inte ut (v1.40).
            var apps = hidden.Contains(TeamPages.Applications) ? [] : (await db.Applications.AsNoTracking()
                    .Where(a => a.TeamId == team.Id && a.IsActive)
                    .Include(a => a.Assignments).ThenInclude(x => x.Assignment).ThenInclude(x => x!.TimeCodes)
                    .ToListAsync())
                .OrderBy(a => a.Name, StringComparer.Create(new System.Globalization.CultureInfo("sv-SE"), true))
                .Select(a =>
                {
                    var codes = ApplicationViews.OrderedAssignments(a).SelectMany(x => TimeCodes.Ordered(x.TimeCodes)).ToList();
                    return new TeamAppDto(a.Id, a.Name, a.Slug ?? "", codes.Count > 0 ? TimeCodeDto.From(codes[0]) : null,
                        Math.Max(0, codes.Count - 1), a.Assignments.Count);
                }).ToList();

            var periodIds = members.Select(r => r.Id).ToList();
            var focus = await FocusAreas.ForPeopleAsync(db, periodIds);
            var periods = (await db.EmploymentPeriods.AsNoTracking().Where(p => periodIds.Contains(p.ResourceId)).ToListAsync())
                .ToLookup(p => p.ResourceId);

            // Kompetenser i teamet: de aktiva medlemmarna som visar sina kompetenser. Vanligast först.
            List<TeamSkillDto>? skills = null;
            if (!hidden.Contains(TeamPages.Skills))
            {
                var order = members.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);
                var showing = members
                    .Where(r => !Sections.Parse(r.HiddenSections, PersonPages.Sections).Contains(PersonPages.Skills))
                    .Select(r => r.Id).ToList();
                var links = await db.ResourceSkills.AsNoTracking().Include(l => l.Skill)
                    .Where(l => showing.Contains(l.ResourceId)).ToListAsync();
                skills = links.GroupBy(l => l.SkillId)
                    .Select(sk => new TeamSkillDto(sk.Key, sk.First().Skill!.Name, sk.First().Skill!.Category,
                        sk.Select(l => l.ResourceId).OrderBy(id => order[id]).ToList()))
                    .OrderByDescending(x => x.Members.Count).ThenBy(x => x.Name, ApplicationViews.Swedish).ToList();
            }

            var today = Lifecycles.Today;
            var tech = hidden.Contains(TeamPages.Tech) ? [] : (await LifecycleUses.FindAsync(db, team.Id))
                .Select(u => new TeamTechDto(u.Option.Id, Lifecycles.Label(u.Option), u.Effective, u.Option.SupportEndsOn,
                    Lifecycles.Describe(u.Effective, u.Option.SupportEndsOn, today), u.Apps.Select(a => a.Name).ToList()))
                .ToList();

            return Results.Ok(new TeamPageDto(team.Id, team.Name, team.Slug ?? "", team.Lead,
                lead is null ? null : new PersonRefDto(lead.Id, lead.Name, lead.Slug ?? "", PhotoOf(photos, lead.Id)),
                team.Description, team.Color, team.IsActive, team.About, team.OrderInfo,
                team.Links.OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => new TeamLinkDto(l.Id, l.Label, l.Url)).ToList(),
                hidden, window.Months,
                members.Select(r => new TeamMemberDto(r.Id, r.Name, r.Slug ?? "", r.Role, r.Type, r.EmploymentPercent,
                    lead?.Id == r.Id, PhotoOf(photos, r.Id),
                    showOccupancy ? window.AllocatedOf(r.Id) : null, showOccupancy ? window.CapacityOf(r.Id) : null,
                    Employment.PercentOn(r.EmploymentPercent, periods[r.Id], DateOnly.FromDateTime(DateTime.Now)),
                    focus.GetValueOrDefault(r.Id) ?? [], r.StartDate, r.EndDate)).ToList(),
                showOccupancy ? Sum(members.Select(r => window.AllocatedOf(r.Id)), n) : null,
                showOccupancy ? Sum(members.Select(r => window.CapacityOf(r.Id)), n) : null,
                assignments, await CanEditTeamPageAsync(db, user, team.Id), await LastEditAsync(db, user, "Teamsida", team.Id),
                apps, tech, skills, TeamLayout.Parse(team.PageLayout), IsPlanner(user)));
        });

        // Teamsidan: grunduppgifter, adress, texter, länkar, vad som visas och upplägget. Planerare och admin, och
        // teamledaren (v1.40), som ändrar allt utom namn, teamledare och adress.
        g.MapPut("/{id:int}/page", async (int id, TeamPageRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var team = await db.Teams.Include(t => t.Links).FirstOrDefaultAsync(t => t.Id == id);
            if (team is null) return Results.NotFound();
            if (!await CanEditTeamPageAsync(db, user, team.Id)) return Results.Forbid();
            if (!IsPlanner(user)) req = req with { Name = team.Name, Lead = team.Lead, Slug = team.Slug };
            if (req.Layout is not null && TeamLayout.Validate(req.Layout) is { } layoutError)
                return Results.Problem(layoutError, statusCode: 400);
            var layout = req.Layout is null ? team.PageLayout : TeamLayout.Serialize(req.Layout);

            var name = (req.Name ?? "").Trim();
            if (name.Length == 0) return Results.Problem("Teamet måste ha ett namn.", statusCode: 400);
            if (name.Length > 100) return Results.Problem("Namnet får vara högst 100 tecken.", statusCode: 400);
            if (await db.Teams.AnyAsync(t => t.Name == name && t.Id != id))
                return Results.Problem($"Det finns redan ett team som heter {name}.", statusCode: 409);
            var slug = string.IsNullOrWhiteSpace(req.Slug) ? team.Slug ?? "" : req.Slug.Trim().ToLowerInvariant();
            if (await Slugs.ValidateAsync(db, Slugs.TeamKind, id, slug) is { } slugError)
                return Results.Problem(slugError, statusCode: Slugs.IsValid(slug) ? 409 : 400);
            if (req.Color is { } color && !PersonPages.HexColor().IsMatch(color))
                return Results.Problem("Färgen måste anges som #rrggbb.", statusCode: 400);
            var about = Clean(req.About);
            var orderInfo = Clean(req.OrderInfo);
            if (about?.Length > 4000) return Results.Problem("Om oss får vara högst 4 000 tecken.", statusCode: 400);
            if (orderInfo?.Length > 2000)
                return Results.Problem("Så beställer du arbete av oss får vara högst 2 000 tecken.", statusCode: 400);
            if (Sections.Unknown(req.HiddenSections, TeamPages.Sections) is { } unknown)
                return Results.Problem($"Okänd del av sidan: {unknown}.", statusCode: 400);

            if (ParseLinks(req.Links, TeamPages.MaxLinks, out var parsed) is { } linkError)
                return Results.Problem(linkError, statusCode: 400);
            var links = parsed.Select((l, i) => new TeamLink { Label = l.Label, Url = l.Url, SortOrder = i + 1 }).ToList();

            var hidden = Sections.Join(req.HiddenSections, TeamPages.Sections);
            var oldLinks = LinkKey(team.Links.OrderBy(l => l.SortOrder).Select(l => (l.Label, l.Url)));
            var newLinks = LinkKey(parsed);
            var diff = ChangeLog.Diff(("Namn", team.Name, name), ("Teamledare", team.Lead, Clean(req.Lead)),
                ("Beskrivning", team.Description, Clean(req.Description)), ("Färg", team.Color, req.Color ?? team.Color),
                ("Adress", team.Slug, slug), ("Dolda delar", team.HiddenSections, hidden));
            var texts = new List<string>();
            if (Clean(team.About) != about) texts.Add("Om oss");
            if (Clean(team.OrderInfo) != orderInfo) texts.Add("Så beställer du");
            if (oldLinks != newLinks) texts.Add($"länkar ({links.Count})");
            if (layout != team.PageLayout) texts.Add("upplägg och egna rutor");
            var summary = string.Join(", ", new[] { diff, texts.Count > 0 ? "ändrat: " + string.Join(", ", texts) : "" }
                .Where(s => s.Length > 0));

            await Slugs.ChangeAsync(db, Slugs.TeamKind, id, team.Slug, slug);
            team.Name = name;
            team.Lead = Clean(req.Lead);
            team.Description = Clean(req.Description);
            team.Color = req.Color ?? team.Color;
            team.Slug = slug;
            team.About = about;
            team.OrderInfo = orderInfo;
            team.HiddenSections = hidden;
            team.PageLayout = layout;
            db.TeamLinks.RemoveRange(team.Links);
            team.Links = links;
            db.Log(user, "Teamsida", team.Id, "Ändrad",
                $"Teamsidan för {team.Name} ändrades" + (summary.Length > 0 ? $": {summary}" : ""));
            await db.SaveChangesAsync();
            return Results.Ok(new { team.Id, team.Slug });
        }).RequireAuthorization();
    }

    /// <summary>Planerare, admin och teamets teamledare (kontot som valts eller hittas via namnet) ändrar teamsidan.</summary>
    internal static async Task<bool> CanEditTeamPageAsync(AppDbContext db, ClaimsPrincipal user, int teamId) =>
        IsPlanner(user) || (user.UserId() is { } uid && await Absences.LeadUserAsync(db, teamId) == uid);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Replace("\r\n", "\n");

    /// <summary>
    /// Läser länkar från ett formulär (team- och personsidor). Tomma rader hoppas över och saknas texten visas adressen.
    /// Returnerar ett felmeddelande, eller null om länkarna är giltiga.
    /// </summary>
    internal static string? ParseLinks(List<TeamLinkRequest>? req, int max, out List<(string Label, string Url)> links)
    {
        links = [];
        foreach (var l in req ?? [])
        {
            var label = (l.Label ?? "").Trim();
            var url = (l.Url ?? "").Trim();
            if (label.Length == 0 && url.Length == 0) continue;
            if (label.Length == 0) label = url;
            if (label.Length > 80) return "Länktexten får vara högst 80 tecken.";
            if (!IsLinkUrl(url))
                return $"Länken \"{label}\" behöver en adress som börjar med https://, http:// eller mailto:.";
            links.Add((label, url));
        }
        return links.Count > max ? $"Högst {max} länkar." : null;
    }

    private static string LinkKey(IEnumerable<(string Label, string Url)> links) =>
        string.Join("|", links.Select(l => l.Label + "=" + l.Url));

    public static bool IsLinkUrl(string url) =>
        url.Length is > 0 and <= 500 && Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        u.Scheme is "http" or "https" or "mailto";

    private static int[] Sum(IEnumerable<int[]> rows, int n)
    {
        var sum = new int[n];
        foreach (var r in rows)
            for (var i = 0; i < n; i++) sum[i] += r[i];
        return sum;
    }

    // ---------------- Personer ----------------
    private static void MapPeople(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/people");

        // Alla personer (/utvecklare): roll, team, status, kompetenser och beläggning de kommande månaderna.
        // Det personen valt att dölja på sin sida visas inte här heller. Inaktiva visas bara för planerare.
        g.MapGet("", async (AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var settings = await store.GetAsync();
            var planner = IsPlanner(user);
            var all = await db.Resources.AsNoTracking().Include(r => r.Team).ToListAsync();
            var people = all.Where(r => planner || r.IsActive)
                .OrderBy(r => r.Name, StringComparer.Create(new System.Globalization.CultureInfo("sv-SE"), true)).ToList();
            var window = await LoadWindow.BuildAsync(db, settings, people, LoadWindow.Upcoming(DateTime.Now));
            var photos = PhotoVersions(db);
            var leads = (await db.Teams.AsNoTracking().ToListAsync())
                .Select(t => LeadResource(t, all)?.Id).OfType<int>().ToHashSet();
            var focus = await FocusAreas.ForPeopleAsync(db);
            var now = DateTime.UtcNow;

            return new PeopleListDto(window.Months, people.Select(r =>
            {
                var hidden = Sections.Parse(r.HiddenSections, PersonPages.Sections);
                var occupancy = !hidden.Contains(PersonPages.Occupancy);
                return new PersonCardDto(r.Id, r.Name, r.Slug ?? "", r.Role, r.Type, r.IsActive,
                    r.Team is null ? null : new TeamRefDto(r.Team.Id, r.Team.Name, r.Team.Slug ?? "", r.Team.Color),
                    leads.Contains(r.Id), PersonPages.CurrentStatus(r, now),
                    hidden.Contains(PersonPages.Skills) ? [] : PersonPages.SplitSkills(r.Skills), PhotoOf(photos, r.Id),
                    occupancy ? window.AllocatedOf(r.Id) : null, occupancy ? window.CapacityOf(r.Id) : null,
                    focus.GetValueOrDefault(r.Id) ?? [], r.StartDate, r.EndDate);
            }).ToList());
        });

        g.MapGet("/{slug}", async (string slug, int? year, AppDbContext db, SettingsStore store, ClaimsPrincipal user) =>
        {
            var resourceId = await ResolveSlugAsync(db, Slugs.PersonKind, slug);
            var r = await db.Resources.AsNoTracking().Include(x => x.Team).Include(x => x.Links).Include(x => x.EmploymentPeriods)
                .FirstOrDefaultAsync(x => x.Id == resourceId);
            var planner = IsPlanner(user);
            if (r is null || (!r.IsActive && !planner)) return Results.NotFound();

            var settings = await store.GetAsync();
            var canEdit = await PersonPages.CanEditAsync(db, user, r.Id);
            var account = await db.Users.AsNoTracking().Where(u => u.ResourceId == r.Id && u.IsActive)
                .Select(u => new { u.Id, u.Role }).FirstOrDefaultAsync();
            var isSelf = account is not null && account.Id == user.UserId();
            var hidden = Sections.Parse(r.HiddenSections, PersonPages.Sections);
            // Den som får redigera sidan ser allt (för att kunna redigera det); andra ser bara det som visas.
            bool Show(string section) => canEdit || !hidden.Contains(section);
            var now = DateTime.Now;
            var y = year is >= 2000 and <= 2100 ? year.Value : now.Year;

            var window = await LoadWindow.BuildAsync(db, settings, [r], LoadWindow.Upcoming(now));
            var yearLoad = await LoadWindow.BuildAsync(db, settings, [r], LoadWindow.Year(y));
            var photo = await db.ProfilePhotos.AsNoTracking().Where(p => p.ResourceId == r.Id)
                .Select(p => (DateTime?)p.UpdatedAt).FirstOrDefaultAsync();

            List<PersonAssignmentDto>? assignments = null;
            if (Show(PersonPages.Assignments))
            {
                var asgIds = await db.Allocations.AsNoTracking().Where(a => a.ResourceId == r.Id)
                    .Select(a => a.AssignmentId).ToListAsync();
                var asgs = await db.Assignments.AsNoTracking().Include(a => a.Object).Include(a => a.TimeCodes)
                    .Where(a => asgIds.Contains(a.Id)).ToListAsync();
                assignments = asgs
                    .Select(a => (a, hours: window.ByAssignment.GetValueOrDefault((r.Id, a.Id)) ?? new int[window.Months.Count]))
                    .Where(x => x.hours.Sum() > 0 || x.a.Status is AssignmentStatus.Pagaende or AssignmentStatus.Planerad)
                    .OrderByDescending(x => x.hours.Sum()).ThenBy(x => x.a.Priority)
                    .Select(x => new PersonAssignmentDto(x.a.Id, x.a.Name, x.a.Object?.Name, x.a.Object?.Color, x.a.Status, x.hours,
                        TimeCodes.Dtos(x.a.TimeCodes), TimeCodes.Inherited(x.a)))
                    .ToList();
            }

            var firstMonth = new DateTime(now.Year, now.Month, 1);
            // Orsaken (t.ex. sjukdom) bara för personen, teamledaren, chefen, planerare och admin (v1.39.5).
            var reasons = Absences.SeesDetails(await Absences.DetailResourceIdsAsync(db, user), r.Id);
            var absences = (await db.CapacityOverrides.AsNoTracking().Where(o => o.ResourceId == r.Id).ToListAsync())
                .Where(o => new DateTime(o.Year, o.Month, 1) >= firstMonth && new DateTime(o.Year, o.Month, 1) < firstMonth.AddMonths(12))
                .OrderBy(o => o.Year).ThenBy(o => o.Month).Take(6)
                .Select(o => new PersonAbsenceDto(o.Year, o.Month, o.Hours, reasons ? o.Reason : null)).ToList();

            List<ChangeDto>? changes = null;
            if (Show(PersonPages.Changes) && ChangeLog.CanRead(user))
                changes = await (await ChangeLogAccess.VisibleAsync(db.ChangeLog.AsNoTracking(), db, user))
                    .Where(c => c.ResourceId == r.Id).OrderByDescending(c => c.Id).Take(6)
                    .Select(c => new ChangeDto(c.Id, c.Timestamp, c.User, c.EntityType, c.EntityId, c.Action, c.Summary,
                        c.ResourceId, c.AssignmentId)).ToListAsync();

            List<string>? suggested = null;
            var skills = PersonPages.SplitSkills(r.Skills);
            if (canEdit)
            {
                // Kompetenser som är vanliga i teamet (eller hos alla, om personen saknar team).
                var others = await db.Resources.AsNoTracking()
                    .Where(x => x.Id != r.Id && x.Skills != null && (r.TeamId == null || x.TeamId == r.TeamId))
                    .Select(x => x.Skills).ToListAsync();
                suggested = others.SelectMany(PersonPages.SplitSkills)
                    .GroupBy(s => s.ToLowerInvariant()).OrderByDescending(gr => gr.Count()).ThenBy(gr => gr.Key)
                    .Select(gr => gr.First())
                    .Where(s => !skills.Contains(s, StringComparer.OrdinalIgnoreCase)).Take(6).ToList();
            }

            var teamLead = r.Team is { } t && LeadResource(t, await db.Resources.AsNoTracking().ToListAsync())?.Id == r.Id;

            return Results.Ok(new PersonPageDto(r.Id, r.Name, r.Slug ?? "", r.Role, r.Type, r.EmploymentPercent,
                r.StartDate, r.EndDate, r.IsActive,
                r.Team is null ? null : new TeamRefDto(r.Team.Id, r.Team.Name, r.Team.Slug ?? "", r.Team.Color), teamLead,
                PersonPages.CurrentStatus(r, DateTime.UtcNow), canEdit ? r.StatusUntil : null, r.AboutHtml,
                Show(PersonPages.Skills) ? skills : [], r.CoverColor, r.CoverPattern ?? PersonPages.DefaultPattern,
                hidden, PhotoVersion(photo), canEdit, isSelf,
                user.Identity?.IsAuthenticated == true ? account?.Role : null,
                window.Months, assignments,
                Show(PersonPages.Occupancy) ? window.AllocatedOf(r.Id) : null,
                Show(PersonPages.Occupancy) ? window.CapacityOf(r.Id) : null,
                y,
                Show(PersonPages.Occupancy) ? yearLoad.AllocatedOf(r.Id) : null,
                Show(PersonPages.Occupancy) ? yearLoad.CapacityOf(r.Id) : null,
                Show(PersonPages.Occupancy) ? absences : [],
                changes, suggested, await LastEditAsync(db, user, "Personsida", r.Id),
                r.Links.OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => new TeamLinkDto(l.Id, l.Label, l.Url)).ToList(),
                Employment.PercentOn(r.EmploymentPercent, r.EmploymentPeriods, DateOnly.FromDateTime(now)),
                // Anteckningen (t.ex. föräldraledig) visas bara för personen själv, admin och planerare.
                Employment.Ordered(r.EmploymentPeriods).Select(p => EmploymentPeriodDto.From(p, canEdit || planner)).ToList(),
                (await FocusAreas.ForPeopleAsync(db, [r.Id])).GetValueOrDefault(r.Id) ?? []));
        });

        // Redigera personsidan: personen själv (Teammedlem/Planerare med kopplat konto) eller admin.
        g.MapPut("/{id:int}/profile", async (int id, ProfileRequest req, AppDbContext db, ClaimsPrincipal user) =>
        {
            var r = await db.Resources.Include(x => x.Links).Include(x => x.SkillLinks).Include(x => x.FocusLinks)
                .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id);
            if (r is null) return Results.NotFound();
            if (!await PersonPages.CanEditAsync(db, user, id)) return Results.Forbid();

            var status = string.IsNullOrWhiteSpace(req.Status) ? null : string.Join(' ', req.Status.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (status?.Length > PersonPages.StatusMaxLength)
                return Results.Problem($"Statusen får vara högst {PersonPages.StatusMaxLength} tecken.", statusCode: 400);
            string? about;
            try
            {
                about = RichText.Sanitize(req.AboutHtml);
            }
            catch (RichText.TooLongException ex)
            {
                return Results.Problem(ex.Message, statusCode: 400);
            }
            var skills = PersonPages.CleanSkills(req.Skills);
            if (skills.Count > PersonPages.MaxSkills)
                return Results.Problem($"Högst {PersonPages.MaxSkills} kompetenser.", statusCode: 400);
            if (skills.FirstOrDefault(s => s.Length > PersonPages.SkillMaxLength) is { } longSkill)
                return Results.Problem($"Kompetensen \"{longSkill}\" är för lång (högst {PersonPages.SkillMaxLength} tecken).", statusCode: 400);
            var cover = string.IsNullOrWhiteSpace(req.CoverColor) ? null : req.CoverColor.Trim();
            if (cover is not null && !PersonPages.HexColor().IsMatch(cover))
                return Results.Problem("Omslagets färg måste anges som #rrggbb.", statusCode: 400);
            var pattern = string.IsNullOrWhiteSpace(req.CoverPattern) ? null : req.CoverPattern.Trim().ToLowerInvariant();
            if (pattern is not null && !PersonPages.Patterns.Contains(pattern))
                return Results.Problem("Okänt mönster. Välj none, lines eller dots.", statusCode: 400);
            if (Sections.Unknown(req.HiddenSections, PersonPages.Sections) is { } unknown)
                return Results.Problem($"Okänd del av sidan: {unknown}.", statusCode: 400);
            var hidden = Sections.Join(req.HiddenSections, PersonPages.Sections);
            var until = status is null ? null : req.StatusUntil?.ToUniversalTime();
            List<(string Label, string Url)>? links = null;
            if (req.Links is not null && ParseLinks(req.Links, PersonPages.MaxLinks, out links) is { } linkError)
                return Results.Problem(linkError, statusCode: 400);

            var parts = new List<string>();
            if (r.Status != status || (status is not null && r.StatusUntil != until)) parts.Add("Just nu");
            if (r.AboutHtml != about) parts.Add("Om mig");
            // Kompetenserna kopplas till katalogen (v1.16): en annan stavning av en kompetens som finns blir den, och nya
            // kompetenser läggs till i katalogen.
            var oldSkills = r.Skills;
            var catalog = await SkillCatalog.Index.LoadAsync(db);
            var known = catalog.All.Count;
            SkillCatalog.SetSkills(db, r, skills, catalog);
            var added = catalog.All.Skip(known).Select(x => x.Name).ToList();
            if (r.Skills != oldSkills)
                parts.Add(added.Count == 0 ? "kompetenser" : $"kompetenser, ny i katalogen: {string.Join(", ", added)}");
            // Fokusområden (v1.17): högst tre. Områden personen är ansvarig för finns kvar.
            if (req.FocusAreas is not null)
            {
                string FocusKey() => string.Join(",", r.FocusLinks.OrderBy(l => l.SortOrder).Select(l => l.FocusAreaId));
                var before = FocusKey();
                var areas = await db.FocusAreas.ToListAsync();
                if (FocusAreas.SetForPerson(db, r, req.FocusAreas, areas) is { } focusError)
                    return Results.Problem(focusError, statusCode: 400);
                if (FocusKey() != before)
                {
                    var names = r.FocusLinks.OrderBy(l => l.SortOrder)
                        .Select(l => areas.First(a => a.Id == l.FocusAreaId)).Where(a => a.IsActive).Select(a => a.Name).ToList();
                    parts.Add(names.Count == 0 ? "fokusområden: inga" : $"fokusområden: {string.Join(", ", names)}");
                }
            }
            if (r.CoverColor != cover || (r.CoverPattern ?? PersonPages.DefaultPattern) != (pattern ?? PersonPages.DefaultPattern)) parts.Add("omslag");
            if (r.HiddenSections != hidden) parts.Add("vad som visas");
            var oldLinks = r.Links.OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => (l.Label, l.Url)).ToList();
            var linksChanged = links is not null && LinkKey(oldLinks) != LinkKey(links);
            if (linksChanged) parts.Add($"länkar ({links!.Count})");

            r.Status = status;
            r.StatusUntil = until;
            r.AboutHtml = about;
            r.CoverColor = cover;
            r.CoverPattern = pattern;
            r.HiddenSections = hidden;
            if (linksChanged)
            {
                db.PersonLinks.RemoveRange(r.Links);
                r.Links = links!.Select((l, i) => new PersonLink { Label = l.Label, Url = l.Url, SortOrder = i + 1 }).ToList();
            }

            if (parts.Count > 0)
            {
                var self = await db.Users.AsNoTracking().AnyAsync(u => u.Id == user.UserId() && u.ResourceId == id);
                db.Log(user, "Personsida", id, "Ändrad",
                    (self ? $"{r.Name} uppdaterade sin sida" : $"Personsidan för {r.Name} ändrades") + $" ({string.Join(", ", parts)})",
                    resourceId: id);
            }
            await db.SaveChangesAsync();
            if (r.Skills != oldSkills) await SkillCatalog.PruneAsync(db);
            return Results.NoContent();
        }).RequireAuthorization();

        g.MapGet("/{id:int}/photo", async (int id, AppDbContext db, HttpContext http) =>
        {
            var p = await db.ProfilePhotos.AsNoTracking().FirstOrDefaultAsync(x => x.ResourceId == id);
            if (p is null) return Results.NotFound();
            var etag = $"\"{PersonPages.PhotoVersion(p.UpdatedAt)}\"";
            http.Response.Headers.CacheControl = "private, max-age=86400";
            http.Response.Headers.ETag = etag;
            if (http.Request.Headers.IfNoneMatch == etag) return Results.StatusCode(304);
            return Results.File(p.Data, p.ContentType);
        });

        // Profilbild: JPG, PNG eller WebP, högst 2 MB. Skickas som bildfil i anropets kropp.
        g.MapPut("/{id:int}/photo", async (int id, HttpRequest request, AppDbContext db, ClaimsPrincipal user) =>
        {
            var r = await db.Resources.FindAsync(id);
            if (r is null) return Results.NotFound();
            if (!await PersonPages.CanEditAsync(db, user, id)) return Results.Forbid();
            if (request.ContentLength > MaxPhotoBytes)
                return Results.Problem("Bilden är för stor (högst 2 MB).", statusCode: 413);

            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await request.Body.ReadAsync(buffer)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > MaxPhotoBytes) return Results.Problem("Bilden är för stor (högst 2 MB).", statusCode: 413);
            }
            var data = ms.ToArray();
            if (ImageType(data) is not { } contentType)
                return Results.Problem("Bilden måste vara JPG, PNG eller WebP.", statusCode: 415);

            var photo = await db.ProfilePhotos.FirstOrDefaultAsync(p => p.ResourceId == id);
            var isNew = photo is null;
            photo ??= db.ProfilePhotos.Add(new ProfilePhoto { ResourceId = id }).Entity;
            photo.Data = data;
            photo.ContentType = contentType;
            photo.UpdatedAt = DateTime.UtcNow;
            db.Log(user, "Personsida", id, "Ändrad", $"{r.Name}: profilbilden {(isNew ? "lades till" : "byttes")}", resourceId: id);
            await db.SaveChangesAsync();
            return Results.Ok(new { photoVersion = PersonPages.PhotoVersion(photo.UpdatedAt) });
        }).RequireAuthorization();

        g.MapDelete("/{id:int}/photo", async (int id, AppDbContext db, ClaimsPrincipal user) =>
        {
            var r = await db.Resources.FindAsync(id);
            if (r is null) return Results.NotFound();
            if (!await PersonPages.CanEditAsync(db, user, id)) return Results.Forbid();
            var photo = await db.ProfilePhotos.FirstOrDefaultAsync(p => p.ResourceId == id);
            if (photo is null) return Results.NoContent();
            db.ProfilePhotos.Remove(photo);
            db.Log(user, "Personsida", id, "Ändrad", $"{r.Name}: profilbilden togs bort", resourceId: id);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization();
    }

    /// <summary>Bildformat utifrån filens första byte (inte filnamn eller angiven typ).</summary>
    public static string? ImageType(byte[] d)
    {
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
        if (d.Length >= 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47 && d[4] == 0x0D && d[5] == 0x0A &&
            d[6] == 0x1A && d[7] == 0x0A) return "image/png";
        if (d.Length >= 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F' && d[8] == 'W' && d[9] == 'E' &&
            d[10] == 'B' && d[11] == 'P') return "image/webp";
        return null;
    }
}
