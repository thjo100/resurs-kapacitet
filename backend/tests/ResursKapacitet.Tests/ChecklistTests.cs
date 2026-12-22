using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ResursKapacitet.Api.Data;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Tests;

/// <summary>
/// Checklistor när någon börjar eller slutar (v1.39). Maria är chef för testpersonerna, Anna är teamledare för Team 1, Olof är en
/// annan funktionschef och Kalle är en kollega. Planeraren heter Pia. Varje test skapar en egen person i Team 1.
/// </summary>
public class ChecklistTests(ApiFactory factory) : PlanTestBase(factory), IClassFixture<ApiFactory>
{
    private static readonly HashSet<ApiFactory> Ready = [];
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static int _counter;

    private Task<HttpClient> Maria() => User("maria", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Olof() => User("olof", "Lasare", extra: ["Funktionschef"]);
    private Task<HttpClient> Anna() => User("anna", "Teammedlem", "anna-svensson");
    private Task<HttpClient> Planner() => Coordinator();

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private static string Day(int offset) => Today.AddDays(offset).ToString("yyyy-MM-dd");

    private async Task<int> UserId(string userName) =>
        (await Read(await (await Admin()).GetAsync("/api/users"))).EnumerateArray()
        .First(u => u.GetProperty("userName").GetString() == userName).GetProperty("id").GetInt32();

    private async Task Setup()
    {
        await Gate.WaitAsync();
        try
        {
            if (Ready.Contains(Factory)) return;
            await Maria();
            await Olof();
            await Anna();
            // Planeraren i demodatan är också samordnare. Här ska hen bara vara planerare.
            await Read(await (await Admin()).PutAsJsonAsync($"/api/users/{await UserId("planerare")}",
                new { userName = "planerare", displayName = "Pia Planerare", extraRoles = Array.Empty<string>() }));
            Ready.Add(Factory);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> f)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task Db(Func<AppDbContext, Task> f) => Db(async db => { await f(db); return 0; });

    /// <summary>En ny person i Team 1 med Maria som chef.</summary>
    private async Task<(int Id, string Slug, string Name)> Person(string? start = null, string? end = null, bool chef = true)
    {
        await Setup();
        var name = $"Test Person{Interlocked.Increment(ref _counter)}";
        var maria = await UserId("maria");
        return await Db(async db =>
        {
            var r = new Resource
            {
                Name = name, TeamId = (await db.Teams.FirstAsync(t => t.Name == "Team 1")).Id, Role = "Systemutvecklare", SortOrder = 99,
                StartDate = start is null ? null : DateOnly.Parse(start), EndDate = end is null ? null : DateOnly.Parse(end),
                ManagerUserId = chef ? maria : null,
            };
            db.Resources.Add(r);
            await db.SaveChangesAsync();
            return (r.Id, r.Slug!, r.Name);
        });
    }

    /// <summary>Ett inloggat konto för en testperson, skapat direkt i databasen (inloggningarna är begränsade per minut).</summary>
    private Task<int> Account(int resourceId, UserRole role = UserRole.Teammedlem) => Db(async db =>
    {
        var u = new User { UserName = $"konto{resourceId}", DisplayName = $"Konto {resourceId}", Role = role, ResourceId = resourceId };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return u.Id;
    });

    private Task<int> TemplateId(string name) => Db(db => db.ChecklistTemplates.Where(t => t.Name == name).Select(t => t.Id).FirstAsync());

    private async Task<HttpResponseMessage> TryStart(HttpClient c, string kind, int resourceId, string date) =>
        await c.PostAsJsonAsync("/api/checklists", new
        {
            kind, date, resourceId, templateId = await TemplateId(kind == "Borjar" ? "Börjar – intern" : "Slutar"),
        });

    private async Task<JsonElement> Start(HttpClient c, string kind, int resourceId, string date) => await Read(await TryStart(c, kind, resourceId, date));

    private static JsonElement Task_(JsonElement list, string title) =>
        list.GetProperty("tasks").EnumerateArray().First(t => t.GetProperty("title").GetString() == title);

    private static bool Has(JsonElement list, string title) =>
        list.GetProperty("tasks").EnumerateArray().Any(t => t.GetProperty("title").GetString() == title);

    private static bool Done(JsonElement list, string title) => Task_(list, title).GetProperty("done").GetBoolean();

    private static async Task<JsonElement> Get(HttpClient c, int id) => await Read(await c.GetAsync($"/api/checklists/{id}"));

    private static async Task<HttpStatusCode> Status(HttpClient c, string url) => (await c.GetAsync(url)).StatusCode;

    private static async Task<HttpStatusCode> Tick(HttpClient c, JsonElement list, string title, bool done = true) =>
        (await c.PutAsJsonAsync($"/api/checklists/tasks/{Id(Task_(list, title))}", new { done })).StatusCode;

    private Task Run(DateOnly today) => Db(db => Onboarding.RunAsync(db, today));

    // ---------------- Behörighet ----------------

    [Fact]
    public async Task Borjar_startas_av_planerare_och_ses_av_dem_som_ar_inblandade()
    {
        var p = await Person(Day(20));
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Maria(), "Borjar", p.Id, Day(20))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Anna(), "Borjar", p.Id, Day(20))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Kalle(), "Borjar", p.Id, Day(20))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TryStart(Anon(), "Borjar", p.Id, Day(20))).StatusCode);

        var list = await Start(await Planner(), "Borjar", p.Id, Day(20));
        var url = $"/api/checklists/{Id(list)}";
        foreach (var c in new[] { await Planner(), await Admin(), await Maria(), await Anna() }) Assert.Equal(HttpStatusCode.OK, await Status(c, url));
        foreach (var c in new[] { await Kalle(), await Olof() })
        {
            Assert.Equal(HttpStatusCode.NotFound, await Status(c, url));
            Assert.Equal(HttpStatusCode.NotFound, await Tick(c, list, "Välkomstmöte och genomgång av förvaltningsobjekten"));
            var page = await Read(await c.GetAsync($"/api/checklists/person/{p.Slug}"));
            Assert.Equal(0, page.GetProperty("checklists").GetArrayLength());
            Assert.False(page.GetProperty("canStartBorjar").GetBoolean());
        }
        // Bara en öppen checklista av samma typ.
        Assert.Equal(HttpStatusCode.Conflict, (await TryStart(await Planner(), "Borjar", p.Id, Day(20))).StatusCode);
    }

    [Fact]
    public async Task Slutar_syns_inte_for_teamet_forran_det_ar_berattat()
    {
        var p = await Person();
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Planner(), "Slutar", p.Id, Day(13))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Olof(), "Slutar", p.Id, Day(13))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TryStart(await Anna(), "Slutar", p.Id, Day(13))).StatusCode);

        var list = await Start(await Maria(), "Slutar", p.Id, Day(13));
        var url = $"/api/checklists/{Id(list)}";
        Assert.False(list.GetProperty("announced").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, await Status(await Planner(), url));
        Assert.Equal(HttpStatusCode.NotFound, await Status(await Anna(), url));
        Assert.Equal(HttpStatusCode.NotFound, await Status(await Olof(), url));

        // Datumet finns varken på personsidan, i Börjar och slutar, bland uppgifterna eller i ändringsloggen för teamledaren.
        async Task<string> Seen(HttpClient c) =>
            (await Read(await c.GetAsync($"/api/people/{p.Slug}"))).GetProperty("endDate").GetRawText() +
            (await Read(await c.GetAsync("/api/checklists/upcoming"))).GetRawText() + (await Read(await c.GetAsync("/api/checklists/inbox"))).GetRawText() +
            (await Read(await c.GetAsync($"/api/changes?resourceId={p.Id}"))).GetRawText();
        var before = await Seen(await Anna());
        Assert.StartsWith("null", before);
        Assert.DoesNotContain(p.Name, before);
        Assert.DoesNotContain(p.Name, await Seen(await Kalle()));
        Assert.Contains(p.Name, (await Read(await (await Planner()).GetAsync("/api/checklists/upcoming"))).GetRawText());

        // Chefen påminns när det är två veckor kvar, men inte planeraren. Planeraren får inte berätta.
        Assert.Contains("Berätta för teamet", (await Read(await (await Maria()).GetAsync("/api/checklists/inbox"))).GetProperty("reminders").GetRawText()
            .Replace("\\u00E4", "ä"));
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).PostAsync($"{url}/announce", null)).StatusCode);

        await Read(await (await Maria()).PostAsync($"{url}/announce", null));
        Assert.Equal(HttpStatusCode.OK, await Status(await Anna(), url));
        var after = await Seen(await Anna());
        Assert.StartsWith($"\"{Day(13)}\"", after);
        Assert.Contains("verl", after); // Kunskapsöverföring, teamledarens uppgift
        Assert.Equal(HttpStatusCode.NotFound, await Status(await Kalle(), url));
    }

    [Fact]
    public async Task Teamledaren_bockar_av_sina_men_inte_chefens_uppgifter()
    {
        var p = await Person(Day(5));
        var list = await Start(await Planner(), "Borjar", p.Id, Day(5));
        Assert.Equal(HttpStatusCode.OK, await Tick(await Anna(), list, "Informationssäkerhet och personuppgifter"));
        Assert.Equal(HttpStatusCode.Forbidden, await Tick(await Anna(), list, "Uppföljning efter första månaden"));
        Assert.Equal(HttpStatusCode.OK, await Tick(await Maria(), list, "Uppföljning efter första månaden"));
        Assert.Equal(HttpStatusCode.OK, await Tick(await Planner(), list, "Ta en fika med din fadder"));
        var now = await Get(await Anna(), Id(list));
        Assert.Equal("anna", Task_(now, "Informationssäkerhet och personuppgifter").GetProperty("doneBy").GetString());
        Assert.Equal(HttpStatusCode.OK, await Tick(await Anna(), list, "Informationssäkerhet och personuppgifter", false));
        Assert.False(Done(await Get(await Anna(), Id(list)), "Informationssäkerhet och personuppgifter"));

        // Andras uppgifter ligger under Att hantera från 14 dagar före: uppföljningen (dag 28) syns inte än för chefen.
        var inbox = (await Read(await (await Anna()).GetAsync("/api/checklists/inbox"))).GetProperty("tasks").EnumerateArray()
            .Where(t => t.GetProperty("checklistId").GetInt32() == Id(list)).Select(t => t.GetProperty("task").GetProperty("title").GetString()).ToList();
        Assert.Contains("Beställ dator och behörigheter", inbox);
        Assert.DoesNotContain("Arbetsmiljö: risker, utrymning och hur tillbud rapporteras", inbox);
    }

    [Fact]
    public async Task Personen_far_sina_uppgifter_och_ser_sin_egen_Slutar()
    {
        await Setup();
        var kalle = await Kalle();
        var kalleId = await ResourceId("kalle-anka");
        await Db(async db => { (await db.Resources.FirstAsync(r => r.Id == kalleId)).ManagerUserId = (await db.Users.FirstAsync(u => u.UserName == "maria")).Id; await db.SaveChangesAsync(); });
        var list = await Start(await Maria(), "Slutar", kalleId, Day(40));
        var mine = (await Read(await kalle.GetAsync("/api/checklists/inbox"))).GetProperty("mine").EnumerateArray().Single();
        Assert.Equal(Id(list), Id(mine));
        Assert.Equal(HttpStatusCode.OK, await Tick(kalle, list, "Lämna tillbaka dator, telefon och passerkort"));
        Assert.Equal(HttpStatusCode.Forbidden, await Tick(kalle, list, "Avslutningssamtal"));
        var rights = mine.GetProperty("rights");
        foreach (var right in new[] { "addTask", "changeDate", "announce", "cancel", "handover" }) Assert.False(rights.GetProperty(right).GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await kalle.PutAsJsonAsync($"/api/checklists/{Id(list)}/date", new { date = Day(50) })).StatusCode);
        await Read(await (await Maria()).PostAsync($"/api/checklists/{Id(list)}/cancel", null));
        Assert.Equal(HttpStatusCode.NotFound, await Status(kalle, $"/api/checklists/{Id(list)}"));
    }

    [Fact]
    public async Task Raden_om_kompetensplanen_visas_bara_for_den_som_far_se_planen()
    {
        var p = await Person(Day(5));
        var list = await Start(await Admin(), "Borjar", p.Id, Day(5));
        Assert.True(Has(list, "Starta din kompetensplan"));
        Assert.True(Has(await Get(await Maria(), Id(list)), "Starta din kompetensplan"));
        Assert.False(Has(await Get(await Planner(), Id(list)), "Starta din kompetensplan"));
        Assert.False(Has(await Get(await Anna(), Id(list)), "Starta din kompetensplan"));
        Assert.Equal(HttpStatusCode.NotFound, await Tick(await Planner(), list, "Starta din kompetensplan"));
    }

    [Fact]
    public async Task Saknas_chefen_gar_uppgiften_till_planerarna_och_en_ny_chef_tar_over()
    {
        var p = await Person(Day(5), chef: false);
        var list = await Start(await Planner(), "Borjar", p.Id, Day(5));
        const string task = "Arbetsmiljö: risker, utrymning och hur tillbud rapporteras";
        Assert.Equal("Planerare", Task_(list, task).GetProperty("assigneeName").GetString());
        Assert.False(Done(list, "Chef satt"));
        await Read(await (await Planner()).PutAsJsonAsync($"/api/people/{p.Slug}/manager", new { managerUserId = await UserId("olof") }));
        var now = await Get(await Olof(), Id(list));
        Assert.Equal("olof", Task_(now, task).GetProperty("assigneeName").GetString());
        Assert.True(Done(now, "Chef satt"));
    }

    // ---------------- Starta ----------------

    [Fact]
    public async Task Redan_angivna_falt_skrivs_aldrig_over()
    {
        var p = await Person(Day(20));
        var olof = await UserId("olof");
        var list = await Read(await (await Admin()).PostAsJsonAsync("/api/checklists", new
        {
            kind = "Borjar", date = Day(30), resourceId = p.Id, templateId = await TemplateId("Börjar – intern"), role = "Annan roll", managerUserId = olof,
        }));
        Assert.Equal(Day(20), list.GetProperty("date").GetString());
        var r = await Db(db => db.Resources.AsNoTracking().FirstAsync(x => x.Id == p.Id));
        Assert.Equal("Systemutvecklare", r.Role);
        Assert.NotEqual(olof, r.ManagerUserId);

        // Planeraren fyller i chefen men inte startdatumet.
        var q = await Person(chef: false);
        await Read(await (await Planner()).PostAsJsonAsync("/api/checklists", new
        {
            kind = "Borjar", date = Day(30), resourceId = q.Id, templateId = await TemplateId("Börjar – intern"), managerUserId = olof,
        }));
        r = await Db(db => db.Resources.AsNoTracking().FirstAsync(x => x.Id == q.Id));
        Assert.Equal(olof, r.ManagerUserId);
        Assert.Null(r.StartDate);
    }

    [Fact]
    public async Task Bara_admin_kan_lagga_upp_en_ny_person()
    {
        await Setup();
        var body = new { kind = "Borjar", date = Day(12), newName = "Nya Nilsson", role = "Testare", type = "Konsult", templateId = await TemplateId("Börjar – konsult") };
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).PostAsJsonAsync("/api/checklists", body)).StatusCode);
        var list = await Read(await (await Admin()).PostAsJsonAsync("/api/checklists", body));
        Assert.Equal(8, list.GetProperty("tasks").GetArrayLength());
        var page = await Read(await (await Admin()).GetAsync("/api/people/nya-nilsson"));
        Assert.Equal(Day(12), page.GetProperty("startDate").GetString());
        Assert.Equal("Konsult", page.GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await (await Admin()).PostAsJsonAsync("/api/checklists", body)).StatusCode);
    }

    // ---------------- Uppgifter och kontroller ----------------

    [Fact]
    public async Task Kontroller_bockas_av_av_sig_sjalva_och_inte_for_hand()
    {
        var p = await Person(Day(5));
        var list = await Start(await Planner(), "Borjar", p.Id, Day(5));
        Assert.True(Done(list, "Chef satt"));
        Assert.False(Done(list, "Fyll i dina kompetenser"));
        Assert.Contains("automatiskt", await Error(await (await Admin()).PutAsJsonAsync($"/api/checklists/tasks/{Id(Task_(list, "Fyll i dina kompetenser"))}", new { done = true })));

        await Db(async db =>
        {
            db.ResourceSkills.Add(new ResourceSkill { ResourceId = p.Id, SkillId = (await db.Skills.FirstAsync()).Id });
            await db.SaveChangesAsync();
        });
        await Account(p.Id);
        list = await Read(await (await Anna()).PutAsJsonAsync($"/api/checklists/{Id(list)}/buddy", new { resourceId = await ResourceId("erik-lindqvist") }));
        Assert.True(Done(list, "Fyll i dina kompetenser"));
        Assert.True(Done(list, "Konto skapat och kopplat till personen"));
        Assert.False(Done(list, "Logga in i PULS"));
        Assert.True(Done(list, "Fadder utsedd"));
        Assert.Equal("Erik Lindqvist", list.GetProperty("buddy").GetProperty("name").GetString());

        // Behövs inte räknas inte med.
        var total = list.GetProperty("total").GetInt32();
        list = await Read(await (await Planner()).PutAsJsonAsync($"/api/checklists/tasks/{Id(Task_(list, "Logga in i PULS"))}", new { notNeeded = true }));
        Assert.Equal(total - 1, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Datumen_foljer_startdatumet_pa_personen()
    {
        var p = await Person(Day(20));
        var list = await Start(await Planner(), "Borjar", p.Id, Day(20));
        Assert.Equal(Day(6), Task_(list, "Fadder utsedd").GetProperty("dueOn").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).PutAsJsonAsync($"/api/checklists/{Id(list)}/date", new { date = Day(27) })).StatusCode);
        await Db(async db => { (await db.Resources.FirstAsync(r => r.Id == p.Id)).StartDate = Today.AddDays(27); await db.SaveChangesAsync(); });
        list = await Get(await Planner(), Id(list));
        Assert.Equal(Day(27), list.GetProperty("date").GetString());
        Assert.Equal(Day(13), Task_(list, "Fadder utsedd").GetProperty("dueOn").GetString());
    }

    [Fact]
    public async Task Egna_kryssrutor_laggs_till_av_teamledaren_och_kan_tas_bort()
    {
        var p = await Person(Day(5));
        var list = await Start(await Planner(), "Borjar", p.Id, Day(5));
        var url = $"/api/checklists/{Id(list)}/tasks";
        object Body(string? link) => new { title = "Beställ passerkort", role = "Teamledare", dueOn = Day(3), link };
        foreach (var bad in new[] { "javascript:alert(1)", "//evil.example", "/\\evil.example", "fil" })
            Assert.Contains("länken", await Error(await (await Anna()).PostAsJsonAsync(url, Body(bad))));
        Assert.Equal(HttpStatusCode.NotFound, (await (await Kalle()).PostAsJsonAsync(url, Body(null))).StatusCode);
        list = await Read(await (await Anna()).PostAsJsonAsync(url, Body("https://it.exempel.se")));
        var task = Task_(list, "Beställ passerkort");
        Assert.True(task.GetProperty("isCustom").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, await Tick(await Anna(), list, "Beställ passerkort"));
        await Error(await (await Anna()).DeleteAsync($"/api/checklists/tasks/{Id(Task_(list, "Läs Kom igång i PULS"))}"));
        list = await Read(await (await Anna()).DeleteAsync($"/api/checklists/tasks/{Id(task)}"));
        Assert.False(Has(list, "Beställ passerkort"));
    }

    // ---------------- Lämna över ----------------

    [Fact]
    public async Task Timmar_efter_sista_dagen_flyttas_eller_laggs_tillbaka()
    {
        var p = await Person();
        var last = new DateOnly(Today.Year + 1, 1, 31);
        var (a1, a2) = await Db(async db =>
        {
            var asgs = await db.Assignments.OrderBy(a => a.Id).Take(2).ToListAsync();
            Allocation New(int asg) => new()
            {
                ResourceId = p.Id, AssignmentId = asg,
                Months = [new AllocationMonth { Year = last.Year, Month = 1, Hours = 40 }, new AllocationMonth { Year = last.Year, Month = 6, Hours = 25 }],
            };
            var (x, y) = (New(asgs[0].Id), New(asgs[1].Id));
            db.Allocations.AddRange(x, y);
            await db.SaveChangesAsync();
            return (x.Id, y.Id);
        });
        var list = await Start(await Maria(), "Slutar", p.Id, last.ToString("yyyy-MM-dd"));
        var url = $"/api/checklists/{Id(list)}/handovers";
        var rows = (await Read(await (await Planner()).GetAsync(url))).EnumerateArray().Where(h => h.GetProperty("kind").GetString() == "timmar").ToList();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, h => Assert.Equal(25, h.GetProperty("hours").GetInt32()));
        Assert.False(Done(list, "Allt är överlämnat"));

        // Chefen ser raderna men får inte lämna över.
        Assert.All((await Read(await (await Maria()).GetAsync(url))).EnumerateArray(), h => Assert.Equal(JsonValueKind.Null, h.GetProperty("action").ValueKind));
        var johan = await ResourceId("johan-ek");
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Maria()).PostAsJsonAsync(url, new { kind = "timmar", id = a1, toResourceId = johan })).StatusCode);

        await Read(await (await Planner()).PostAsJsonAsync(url, new { kind = "timmar", id = a1, toResourceId = johan }));
        list = await Read(await (await Planner()).PostAsJsonAsync(url, new { kind = "timmar", id = a2 }));
        Assert.True(Done(list, "Allt är överlämnat"));
        await Error(await (await Planner()).PostAsJsonAsync(url, new { kind = "timmar", id = a2 }));
        var hours = await Db(db => db.AllocationMonths.Where(m => m.Allocation!.ResourceId == p.Id).GroupBy(m => m.Month)
            .Select(g => new { g.Key, Sum = g.Sum(m => m.Hours) }).ToDictionaryAsync(x => x.Key, x => x.Sum));
        Assert.Equal(80, hours[1]);
        Assert.Equal(0, hours[6]);
        Assert.Equal(25, await Db(db => db.AllocationMonths.Where(m => m.Allocation!.ResourceId == johan && m.Year == last.Year && m.Month == 6).SumAsync(m => m.Hours)));
        // Loggraden är öppen för alla och avslöjar inte att personen slutar.
        var log = await Db(db => db.ChangeLog.Where(c => c.ResourceId == p.Id && c.EntityType == "Allokering").Select(c => c.Summary).ToListAsync());
        Assert.Equal(2, log.Count);
        Assert.All(log, s => Assert.DoesNotContain("sluta", s, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Ansvar_och_roller_lamnas_over_till_en_kollega()
    {
        var p = await Person();
        var userId = await Account(p.Id);
        var ids = await Db(async db =>
        {
            var obj = new WorkObject { Name = $"Objekt {p.Id}", ResponsibleResourceId = p.Id };
            var area = new FocusArea { Name = $"Område {p.Id}", Slug = $"omrade-{p.Id}" };
            var asg = new Assignment { Name = $"Uppdrag {p.Id}", Responsible = p.Name.ToUpperInvariant() };
            var app = await db.Applications.FirstAsync(a => a.IsActive);
            var contact = new ApplicationContact { ApplicationId = app.Id, Name = p.Name, Email = "gammal@exempel.se" };
            var team = new Team { Name = $"Team {p.Id}", Lead = p.Name, LeadUserId = userId };
            var employee = new Resource { Name = $"Medarbetare {p.Id}", ManagerUserId = userId };
            db.AddRange(obj, area, asg, contact, team, employee);
            db.ResourceFocusAreas.Add(new ResourceFocusArea { ResourceId = p.Id, FocusArea = area, IsResponsible = true });
            await db.SaveChangesAsync();
            return (Obj: obj.Id, Area: area.Id, Asg: asg.Id, Contact: contact.Id, Team: team.Id, Employee: employee.Id);
        });
        var list = await Start(await Admin(), "Slutar", p.Id, Day(30));
        var url = $"/api/checklists/{Id(list)}/handovers";
        var johan = await ResourceId("johan-ek");
        var planner = await Planner();
        // Objekt ändras bara av admin, som på Admin-sidan.
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.PostAsJsonAsync(url, new { kind = "objekt", id = ids.Obj, toResourceId = johan })).StatusCode);
        await Read(await (await Admin()).PostAsJsonAsync(url, new { kind = "objekt", id = ids.Obj, toResourceId = johan }));
        await Error(await planner.PostAsJsonAsync(url, new { kind = "team", id = ids.Team, toResourceId = p.Id }));
        foreach (var (kind, id) in new[] { ("fokusomrade", ids.Area), ("uppdrag", ids.Asg), ("kontakt", ids.Contact), ("team", ids.Team) })
            await Read(await planner.PostAsJsonAsync(url, new { kind, id, toResourceId = johan }));
        await Read(await planner.PostAsJsonAsync(url, new { kind = "chef", id = ids.Employee, toUserId = await UserId("olof") }));

        var olof = await UserId("olof");
        await Db(async db =>
        {
            Assert.Equal(johan, (await db.Objects.FirstAsync(o => o.Id == ids.Obj)).ResponsibleResourceId);
            Assert.Equal(johan, (await db.ResourceFocusAreas.SingleAsync(l => l.FocusAreaId == ids.Area && l.IsResponsible)).ResourceId);
            Assert.Equal("Johan Ek", (await db.Assignments.FirstAsync(a => a.Id == ids.Asg)).Responsible);
            var contact = await db.ApplicationContacts.FirstAsync(c => c.Id == ids.Contact);
            Assert.Equal("Johan Ek", contact.Name);
            Assert.NotEqual("gammal@exempel.se", contact.Email);
            var team = await db.Teams.FirstAsync(t => t.Id == ids.Team);
            Assert.Equal("Johan Ek", team.Lead);
            Assert.NotEqual(userId, team.LeadUserId);
            Assert.Equal(olof, (await db.Resources.FirstAsync(r => r.Id == ids.Employee)).ManagerUserId);
        });
        Assert.True(Done(await Get(planner, Id(list)), "Allt är överlämnat"));
    }

    // ---------------- Sista dagen ----------------

    [Fact]
    public async Task Kontot_stangs_av_dagen_efter_sista_dagen_men_bara_en_gang()
    {
        var p = await Person();
        var userId = await Account(p.Id);
        var list = await Start(await Maria(), "Slutar", p.Id, Day(10));
        await Read(await (await Maria()).PostAsync($"/api/checklists/{Id(list)}/announce", null));
        Task<bool> Active() => Db(db => db.Users.Where(u => u.Id == userId).Select(u => u.IsActive).FirstAsync());

        await Run(Today.AddDays(10));
        Assert.True(await Active());
        await Run(Today.AddDays(11));
        Assert.False(await Active());
        Assert.True(await Db(db => db.Resources.Where(r => r.Id == p.Id).Select(r => r.IsActive).FirstAsync()));
        Assert.True(Done(await Get(await Admin(), Id(list)), "PULS-kontot stängs av"));

        // Admin kan aktivera kontot igen utan att det stängs av på nytt.
        await Db(async db => { (await db.Users.FirstAsync(u => u.Id == userId)).IsActive = true; await db.SaveChangesAsync(); });
        await Run(Today.AddDays(12));
        Assert.True(await Active());
    }

    [Fact]
    public async Task Kontot_stangs_inte_av_utan_checklista_eller_nar_det_inte_behovs()
    {
        var noList = await Person(end: Day(3));
        var u1 = await Account(noList.Id);
        var skip = await Person();
        var u2 = await Account(skip.Id);
        var list = await Start(await Maria(), "Slutar", skip.Id, Day(3));
        await Read(await (await Maria()).PutAsJsonAsync($"/api/checklists/tasks/{Id(Task_(list, "PULS-kontot stängs av"))}", new { notNeeded = true }));
        await Run(Today.AddDays(4));
        Assert.Equal(2, await Db(db => db.Users.CountAsync(u => (u.Id == u1 || u.Id == u2) && u.IsActive)));
    }

    [Fact]
    public async Task Den_sista_aktiva_adminen_stangs_aldrig_av()
    {
        var p = await Person();
        var userId = await Account(p.Id, UserRole.Admin);
        await Start(await Maria(), "Slutar", p.Id, Day(3));
        await Db(db => db.Users.Where(u => u.UserName == "admin").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false)));
        try
        {
            await Run(Today.AddDays(4));
            Assert.True(await Db(db => db.Users.Where(u => u.Id == userId).Select(u => u.IsActive).FirstAsync()));
        }
        finally
        {
            await Db(db => db.Users.Where(u => u.UserName == "admin").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, true)));
        }
        await Run(Today.AddDays(4));
        Assert.False(await Db(db => db.Users.Where(u => u.Id == userId).Select(u => u.IsActive).FirstAsync()));
    }

    [Fact]
    public async Task Den_som_har_slutat_raknas_inte_som_medarbetare()
    {
        var p = await Person(end: Day(-1));
        var stays = await Person(end: Day(0));
        var maria = await UserId("maria");
        var names = await Db(async db => (await ManagerNotes.EmployeesAsync(db, maria)).Select(r => r.Name).ToList());
        Assert.DoesNotContain(p.Name, names);
        Assert.Contains(stays.Name, names);
        var mine = (await Read(await (await Maria()).GetAsync("/api/conversations/team"))).GetRawText();
        Assert.DoesNotContain($"\"{p.Name}\"", mine);
        Assert.Contains($"\"{stays.Name}\"", mine);
    }

    // ---------------- Mallar och gallring ----------------

    [Fact]
    public async Task Bara_admin_andrar_mallar_och_pagaende_checklistor_paverkas_inte()
    {
        var p = await Person(Day(20));
        var admin = await Admin();
        Assert.Equal(HttpStatusCode.Forbidden, await Status(await Planner(), "/api/checklist-templates"));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(await Maria(), "/api/checklist-templates"));
        object Task(string title, string? check = null, string? link = null) => new { title, role = "Chef", offsetDays = 2, checkKey = check, link };
        object Body(string name, params object[] tasks) => new { kind = "Borjar", resourceType = "Intern", name, isActive = true, tasks };
        Assert.Contains("kontrollen", await Error(await admin.PostAsJsonAsync("/api/checklist-templates", Body("Fel", Task("X", "overlamnat")))));
        Assert.Contains("en gång", await Error(await admin.PostAsJsonAsync("/api/checklist-templates", Body("Fel", Task("X", "chef"), Task("Y", "chef")))));
        Assert.Contains("länken", await Error(await admin.PostAsJsonAsync("/api/checklist-templates", Body("Fel", Task("X", null, "javascript:1")))));
        var t = await Read(await admin.PostAsJsonAsync("/api/checklist-templates", Body("Egen mall", Task("Ett"), Task("Två"))));
        var list = await Read(await admin.PostAsJsonAsync("/api/checklists", new { kind = "Borjar", date = Day(20), resourceId = p.Id, templateId = Id(t) }));
        await Read(await admin.PutAsJsonAsync($"/api/checklist-templates/{Id(t)}", Body("Egen mall", Task("Tre"))));
        Assert.True(Has(await Get(admin, Id(list)), "Ett"));
        await Read(await admin.DeleteAsync($"/api/checklist-templates/{Id(t)}"));
        Assert.Contains("minst en mall", await Error(await admin.DeleteAsync($"/api/checklist-templates/{await TemplateId("Slutar")}")));
    }

    [Fact]
    public async Task Avslutade_checklistor_kan_gallras_efter_ett_ar()
    {
        var p = await Person();
        var (old, open, recent) = await Db(async db =>
        {
            Checklist New(int days, bool closed) => new() { ResourceId = p.Id, Date = Today.AddDays(-days), StartedBy = "Test", ClosedAt = closed ? DateTime.UtcNow : null };
            var (a, b, c) = (New(400, true), New(400, false), New(300, true));
            db.Checklists.AddRange(a, b, c);
            await db.SaveChangesAsync();
            return (a.Id, b.Id, c.Id);
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await (await Planner()).DeleteAsync("/api/checklists/old")).StatusCode);
        Assert.Equal(1, (await Read(await (await Admin()).GetAsync("/api/checklists/old"))).GetProperty("count").GetInt32());
        await Read(await (await Admin()).DeleteAsync("/api/checklists/old"));
        var left = await Db(db => db.Checklists.Where(c => c.ResourceId == p.Id).Select(c => c.Id).ToListAsync());
        Assert.DoesNotContain(old, left);
        Assert.Contains(open, left);
        Assert.Contains(recent, left);
    }
}
