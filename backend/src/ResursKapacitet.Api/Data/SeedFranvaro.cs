using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Data;

/// <summary>
/// Demodata för frånvaro, chefer och teamledare (v1.41.1): alla frånvarotyper och statusar, Borta i dag, frånvarovyer,
/// avvikande arbetsdagar, info från chefen och checklistor. Datumen räknas från i dag, så att demon ser levande ut
/// oavsett när den skapas.
/// </summary>
public static partial class Seed
{
    /// <summary>Allt i den här filen. Körs efter <see cref="SeedDemoAsync"/>.</summary>
    public static async Task SeedExtraDemoAsync(AppDbContext db, int year)
    {
        await SeedPeopleDemoAsync(db);
        await SeedAbsenceDemoAsync(db, year);
        await SeedCalendarDemoAsync(db);
        await SeedLeadershipDemoAsync(db);
    }

    /// <summary>
    /// Ledningsgruppen (v1.45): chefen, teamledarna Anna och Sara och Johan som arkitekt. Ett avslutat möte förra veckan
    /// med beslut och åtgärder, och punkter till nästa möte. Allt är påhittat.
    /// </summary>
    private static async Task SeedLeadershipDemoAsync(AppDbContext db)
    {
        if (await db.LeadershipGroups.AnyAsync()) return;
        var chef = await db.Users.FirstOrDefaultAsync(u => u.UserName == "chef");
        if (chef is null) return;
        var people = await db.Resources.ToDictionaryAsync(r => r.Name);
        User Account(string userName, string name)
        {
            var u = new User { UserName = userName, DisplayName = name, Role = UserRole.Teammedlem, Resource = people.GetValueOrDefault(name) };
            u.PasswordHash = Passwords.Hash(u, userName);
            db.Users.Add(u);
            return u;
        }
        var johan = await db.Users.FirstOrDefaultAsync(u => u.UserName == "johan") ?? Account("johan", "Johan Ek");
        await db.SaveChangesAsync();
        // Lisa Berg (Team 3) får inget konto i demon: då blir hon teamledare och Johans frånvaro går till henne i stället för till chefen.
        var anna = await db.Users.FirstAsync(u => u.UserName == "anna");
        var sara = await db.Users.FirstAsync(u => u.UserName == "sara");

        var group = new LeadershipGroup { OwnerUserId = chef.Id, MeetingUrl = "https://teams.microsoft.com/l/meetup-join/exempel" };
        db.LeadershipGroups.Add(group);
        await db.SaveChangesAsync();
        db.LeadershipMembers.AddRange(new[] { anna, sara, johan }.Select(u => new LeadershipMember { GroupId = group.Id, UserId = u.Id }));

        var cal = await WorkCalendar.LoadAsync(db);
        // Nästa möte efter i dag, så att demon alltid har ett möte framför sig.
        var next = Leadership.NextDate(group, Today.AddDays(1), cal);
        var last = new LeadershipMeeting
        {
            GroupId = group.Id, Date = next.AddDays(-7), Status = LeadershipMeetingStatus.Avslutat,
            StartedAt = next.AddDays(-7).ToDateTime(new TimeOnly(9, 0)).ToUniversalTime(),
            EndedAt = next.AddDays(-7).ToDateTime(new TimeOnly(9, 55)).ToUniversalTime(),
            Snapshot = "{\"month\":\"januari\",\"util\":91,\"worstTeam\":\"Team 1\",\"worstPct\":104,\"unallocated\":1240,\"week\":52,\"away\":6,\"people\":8}",
        };
        var upcoming = new LeadershipMeeting { GroupId = group.Id, Date = next };
        db.LeadershipMeetings.AddRange(last, upcoming);
        await db.SaveChangesAsync();

        LeadershipItem Item(LeadershipMeeting m, User by, string title, LeadershipItemKind kind, int order, string? background = null,
            int? minutes = null, bool priv = false, string? linkType = null, int? linkId = null, string? notes = null) => new()
        {
            GroupId = group.Id, MeetingId = m.Id, SubmittedByUserId = by.Id, Title = title, Kind = kind, SortOrder = order,
            Background = background, Minutes = minutes, Private = priv, LinkType = linkType, LinkId = linkId, Notes = notes,
            Status = m == last ? LeadershipItemStatus.Behandlad : LeadershipItemStatus.Kvar,
        };
        var nova = await db.Assignments.Where(a => a.Object != null && a.Object.Name == "Projekt Nova").OrderBy(a => a.Id).FirstOrDefaultAsync();
        var jour = Item(last, sara, "Jourschema för första kvartalet", LeadershipItemKind.Beslut, 1, minutes: 10,
            notes: "Team 2 tar januari och februari. Team 1 tar mars.\nSara skickar förslaget till alla teamledare.");
        var logg = Item(last, johan, "Gemensam loggplattform", LeadershipItemKind.Diskussion, 2, minutes: 15,
            notes: "Driften har en plattform som räcker för alla tre teamen. Johan bokar en genomgång.");
        db.LeadershipItems.AddRange(jour, logg,
            Item(upcoming, anna, "Projekt Nova vill ha två utvecklare från februari", LeadershipItemKind.Beslut, 1,
                "Ola vill börja integrationsdelen 1 februari. Erik och Maja passar, men Erik är redan fullt belagd i Team 1.", 15,
                linkType: nova is null ? null : "Uppdrag", linkId: nova?.Id),
            Item(upcoming, johan, "Gemensam riktlinje för API-versionering", LeadershipItemKind.Diskussion, 2,
                "Förslag: versionen i adressen (/v1/). Alla nya API:er följer riktlinjen.", 15),
            Item(upcoming, chef, "Kompetensplanerna ska vara klara 31 januari", LeadershipItemKind.Info, 3, minutes: 5),
            Item(upcoming, sara, "Vill prata om en person i teamet", LeadershipItemKind.Diskussion, 4, "Tar det hellre med dig först.", priv: true));
        await db.SaveChangesAsync();

        db.LeadershipDecisions.AddRange(
            new LeadershipDecision { GroupId = group.Id, MeetingId = last.Id, ItemId = jour.Id, CreatedByUserId = chef.Id,
                Text = "Team 2 har jouren januari–februari och Team 1 i mars.", CreatedAt = last.EndedAt!.Value });
        db.LeadershipActions.AddRange(
            new LeadershipAction { GroupId = group.Id, MeetingId = last.Id, ItemId = jour.Id, AssigneeUserId = sara.Id, CreatedByUserId = chef.Id,
                Title = "Skicka jourschemat till teamledarna", DueDate = next.AddDays(-3), DoneAt = DateTime.UtcNow.AddDays(-1) },
            new LeadershipAction { GroupId = group.Id, MeetingId = last.Id, ItemId = logg.Id, AssigneeUserId = johan.Id, CreatedByUserId = chef.Id,
                Title = "Boka genomgång av loggplattformen med driften", DueDate = next.AddDays(7) },
            new LeadershipAction { GroupId = group.Id, MeetingId = last.Id, ItemId = logg.Id, AssigneeUserId = anna.Id, CreatedByUserId = chef.Id,
                Title = "Ta reda på vad Team 1 loggar i dag", DueDate = next.AddDays(-1) });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Kalendern (v1.43): annan ort och tjänsteresor den här och nästa vecka, och några händelser för gruppen.
    /// Alla händelser är påhittade.
    /// </summary>
    private static async Task SeedCalendarDemoAsync(AppDbContext db)
    {
        if (await db.WorkLocations.AnyAsync() || await db.CalendarEvents.AnyAsync()) return;
        var people = await db.Resources.ToDictionaryAsync(r => r.Name);
        // Helgdagar hoppas över, så att ingen post ligger på t.ex. nyårsafton.
        var mon = Monday(Today);
        DateOnly Start(int from, int length)
        {
            var d = Weekday(mon.AddDays(from));
            while (Enumerable.Range(0, length + 1).Any(i => !Holidays.IsWorkday(d.AddDays(i)))) d = Weekday(d.AddDays(1));
            return d;
        }
        void Loc(string name, string place, int from, int to, string? comment = null)
        {
            if (people.TryGetValue(name, out var r))
                db.WorkLocations.Add(new WorkLocation
                {
                    Resource = r, Place = place, StartDate = Start(from, to - from), EndDate = Start(from, to - from).AddDays(to - from),
                    Comment = comment, CreatedBy = name,
                });
        }
        Loc("Kalle Anka", "Göteborg", 0, 1, "Kontoret på Lindholmen");
        Loc("Sara Nilsson", "Luleå", 1, 2, "Tjänsteresa till kund");
        Loc("Joe Doe", "Göteborg", 3, 4);
        Loc("Anna Svensson", "Malmö", 3, 3, "Workshop med förvaltningen");
        Loc("Kalle Anka", "Göteborg", 7, 8, "Kontoret på Lindholmen");
        Loc("Joe Doe", "Stockholm", 9, 9);

        void Event(string title, int from, int to, string? place = null, string? url = null, string? description = null) =>
            db.CalendarEvents.Add(new CalendarEvent
            {
                Title = title, StartDate = Start(from, to - from), EndDate = Start(from, to - from).AddDays(to - from), Place = place, Url = url,
                Description = description, CreatedBy = "Anna Svensson",
            });
        Event("Releasedag UppdragY", 0, 0, description: "Driftsättning efter lunch. Undvik större ändringar i testmiljön.");
        Event("DevDagarna", 2, 3, "Göteborg", "https://devdagarna.example",
            "Två dagar om .NET och moln. Säg till om du vill åka med.");
        Event("Frukostseminarium: AI i förvaltning", 4, 4, "Konferensrummet Ugglan");
        Event("Arkitekturforum", 10, 10, "Teams");
        Event("Teamdag Team 2", 15, 15, "Stockholm");
        await db.SaveChangesAsync();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>Första arbetsdagen från och med dagen: helger och helgdagar hoppas över.</summary>
    private static DateOnly Weekday(DateOnly d)
    {
        while (!Holidays.IsWorkday(d)) d = d.AddDays(1);
        return d;
    }

    /// <summary>Måndagen i veckan.</summary>
    private static DateOnly Monday(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>
    /// Konton för teamledarna i Team 1 och 2 och en funktionschef som är chef för alla, så att godkännanden, Att hantera,
    /// info från chefen och checklistor går att prova. Team 3 har en teamledare utan konto (varningen i frånvaron).
    /// </summary>
    private static async Task SeedPeopleDemoAsync(AppDbContext db)
    {
        if (await db.Users.AnyAsync(u => u.UserName == "chef")) return;
        var people = await db.Resources.ToDictionaryAsync(r => r.Name);
        var teams = await db.Teams.ToDictionaryAsync(t => t.Name);

        User Account(string userName, string displayName, UserRole role, Resource? resource, string? extra = null)
        {
            var u = new User { UserName = userName, DisplayName = displayName, Role = role, Resource = resource, ExtraRoles = extra };
            u.PasswordHash = Passwords.Hash(u, userName);
            db.Users.Add(u);
            return u;
        }
        var chef = Account("chef", "Cecilia Chef", UserRole.Lasare, null, Roles.Funktionschef);
        var anna = people.GetValueOrDefault("Anna Svensson") is { } ra ? Account("anna", "Anna Svensson", UserRole.Teammedlem, ra) : null;
        var sara = people.GetValueOrDefault("Sara Nilsson") is { } rs ? Account("sara", "Sara Nilsson", UserRole.Teammedlem, rs) : null;
        await db.SaveChangesAsync();

        foreach (var r in people.Values) r.ManagerUserId = chef.Id;
        if (anna is not null && teams.GetValueOrDefault("Team 1") is { } t1) t1.LeadUserId = anna.Id;
        if (sara is not null && teams.GetValueOrDefault("Team 2") is { } t2) t2.LeadUserId = sara.Id;

        // Info från chefen (v1.38): en som ska bekräftas, en till bara Team 1 och en som har gått ut (Tidigare info).
        var t = Today;
        db.ManagerNotes.AddRange(
            new ManagerNote
            {
                AuthorUserId = chef.Id, Title = "Lägg in din semester för nästa sommar", Level = ManagerNoteLevel.Viktigt,
                BodyHtml = "<p>Lägg in sommarens semester under <b>Frånvaro</b> senast om en månad, så att vi hinner se " +
                           "att varje team har bemanning hela sommaren.</p><ul><li>Minst två på plats i varje team</li>" +
                           "<li>Prata med din teamledare om du är osäker</li></ul>",
                StartDate = t.AddDays(-2), EndDate = t.AddDays(30), RequireAck = true,
            },
            new ManagerNote
            {
                AuthorUserId = chef.Id, Title = "Ny objektägare för Område A", Level = ManagerNoteLevel.Info,
                BodyHtml = "<p>Maria Lund ersätter Karin Holm under hennes föräldraledighet. Frågor om prioriteringar går till Maria.</p>",
                StartDate = t.AddDays(-5), EndDate = t.AddDays(10),
                TeamIds = teams.GetValueOrDefault("Team 1") is { } team1 ? team1.Id.ToString() : null,
            },
            new ManagerNote
            {
                AuthorUserId = chef.Id, Title = "Driftstörning i inloggningen är åtgärdad", Level = ManagerNoteLevel.Kritiskt,
                BodyHtml = "<p>Inloggningen med e-legitimation fungerar igen. Tack till alla som hjälpte till!</p>",
                StartDate = t.AddDays(-30), EndDate = t.AddDays(-25),
            });

        // Checklistor (v1.39): en ny medarbetare som börjar snart, och en konsult som slutar men inte har berättat det
        // för teamet än (syns bara för personen, chefen, planerare och admin).
        await Onboarding.EnsureTemplatesAsync(db);
        var templates = await db.ChecklistTemplates.Include(x => x.Tasks).ToListAsync();
        Checklist Start(Resource r, ChecklistKind kind, DateOnly date, ResourceType? type, int? buddyId, DateTime? announced)
        {
            var template = templates.FirstOrDefault(x => x.Kind == kind && x.ResourceType == type)
                           ?? templates.First(x => x.Kind == kind);
            var c = new Checklist
            {
                Resource = r, Kind = kind, Date = date, TemplateId = template.Id, StartedBy = "Cecilia Chef",
                StartedAt = DateTime.UtcNow.AddDays(-7), BuddyResourceId = buddyId, AnnouncedAt = announced,
                Tasks = template.Tasks.OrderBy(x => x.SortOrder).Select((x, i) => new ChecklistTask
                {
                    Title = x.Title, Description = x.Description, Role = x.Role, OffsetDays = x.OffsetDays, DueOn = date.AddDays(x.OffsetDays),
                    Link = x.Link, CheckKey = x.CheckKey, SortOrder = i + 1,
                }).ToList(),
            };
            db.Checklists.Add(c);
            return c;
        }
        if (teams.GetValueOrDefault("Team 3") is { } team3)
        {
            var nora = new Resource
            {
                Name = "Nora Nyström", Team = team3, Role = "Systemutvecklare", Type = ResourceType.Intern, EmploymentPercent = 100,
                StartDate = Weekday(t.AddDays(10)), SortOrder = 9, ManagerUserId = chef.Id,
            };
            db.Resources.Add(nora);
            var borjar = Start(nora, ChecklistKind.Borjar, nora.StartDate.Value, ResourceType.Intern,
                people.GetValueOrDefault("Johan Ek")?.Id, null);
            // Det som ska vara gjort före första dagen är avbockat, utom beställningen av datorn.
            foreach (var task in borjar.Tasks.Where(x => x.CheckKey is null && x.OffsetDays < 0 && !x.Title.StartsWith("Beställ")))
                (task.DoneAt, task.DoneBy) = (DateTime.UtcNow.AddDays(-2), "Cecilia Chef");
        }
        if (people.GetValueOrDefault("Erik Lindqvist") is { } erik)
            Start(erik, ChecklistKind.Slutar, Weekday(t.AddDays(45)), null, null, null);

        db.Log("System", "System", null, "Skapad",
            "Demodata: konton för teamledarna anna och sara och funktionschefen chef, info från chefen och två checklistor");
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Planerad frånvaro (v1.33) med alla typer och statusar: godkänd, godkänd direkt, väntar på teamledaren, väntar på
    /// chefen efter teamledaren, väntar där teamledaren saknar konto, inte godkänd och halvdagar. Dessutom Borta i dag
    /// (v1.41), notiser, frånvarovyer och avvikande arbetsdagar (v1.35).
    /// </summary>
    private static async Task SeedAbsenceDemoAsync(AppDbContext db, int year)
    {
        if (await db.Absences.AnyAsync() || await db.DayAbsences.AnyAsync()) return;
        var people = await db.Resources.ToDictionaryAsync(r => r.Name);
        var users = await db.Users.Where(u => u.UserName == "anna" || u.UserName == "sara" || u.UserName == "chef")
            .ToDictionaryAsync(u => u.UserName);
        var assignments = await db.Assignments.ToDictionaryAsync(a => a.Name);
        var t = Today;
        var summer = t.Month > 8 ? year + 1 : year;
        var created = DateTime.UtcNow.AddDays(-10);

        Absence? Add(string person, string kind, DateOnly start, DateOnly end, AbsenceStatus status, string? label = null,
            bool halfStart = false, bool halfEnd = false, bool auto = false, params (string Role, string User)[] approvals)
        {
            if (!people.TryGetValue(person, out var r)) return null;
            var a = new Absence
            {
                Resource = r, Kind = kind, StartDate = start, EndDate = end, Status = status, Label = label, HalfDayStart = halfStart,
                HalfDayEnd = halfEnd, AutoApproved = auto, CreatedBy = person, CreatedAt = created, UpdatedAt = created,
            };
            foreach (var (role, userName) in approvals)
                if (users.TryGetValue(userName, out var u))
                    a.Approvals.Add(new AbsenceApproval { Role = role, UserId = u.Id, UserName = u.DisplayName, At = created.AddDays(1) });
            db.Absences.Add(a);
            return a;
        }
        void Check(Absence? a, string assignment, bool done, string? note = null)
        {
            if (a is not null && assignments.TryGetValue(assignment, out var asg))
                a.Checks.Add(new AbsenceCheck { AssignmentId = asg.Id, Done = done, Note = note });
        }
        (string, string) Lead(string u) => ("Teamledare", u);
        var Chef = ("Chef", "chef");

        var mon = Monday(t);
        // Semester: Kalle är ledig nu, Kalle och Johan hade semester förra sommaren, Johan och Joe vill ha nästa sommar.
        var now = Add("Kalle Anka", "Semester", mon, mon.AddDays(11), AbsenceStatus.Godkand, "Ledig över helgerna",
            approvals: [Lead("anna"), Chef]);
        Check(now, "UppdragX", true, "Anna tar releasen.");
        Check(now, "UppdragY", true);
        Add("Kalle Anka", "Semester", new DateOnly(summer - 1, 7, 6), new DateOnly(summer - 1, 7, 31), AbsenceStatus.Godkand,
            "Sommarsemester", approvals: [Lead("anna"), Chef]);
        Add("Johan Ek", "Semester", new DateOnly(summer - 1, 7, 13), new DateOnly(summer - 1, 8, 7), AbsenceStatus.Godkand,
            "Sommarsemester", approvals: [Chef]);
        // Team 3:s teamledare har inget konto, så bara chefen godkänner (varning i frånvaron).
        var johan = Add("Johan Ek", "Semester", new DateOnly(summer, 7, 6), new DateOnly(summer, 7, 31), AbsenceStatus.Vantar,
            "Sommarsemester");
        Check(johan, "UppdragY", true, "Kalle täcker upp.");
        // Teamledaren har godkänt, chefen är näst på tur.
        var joe = Add("Joe Doe", "Semester", new DateOnly(summer, 7, 13), new DateOnly(summer, 8, 7), AbsenceStatus.Vantar,
            "Sommarsemester", approvals: [Lead("sara")]);
        Check(joe, "UppdragY", false);
        Check(joe, "UppdragZ", true);
        // Teamledaren själv: bara chefen godkänner, med halvdag i början.
        Add("Anna Svensson", "Semester", Monday(t.AddDays(40)), Monday(t.AddDays(40)).AddDays(4), AbsenceStatus.Godkand,
            "Skidresa", halfStart: true, approvals: [Chef]);

        // Annan frånvaro för kurser: väntar på teamledaren Anna, och en kurs som Lisa redan har gått.
        var erik = Add("Erik Lindqvist", "Annan frånvaro", Monday(t.AddDays(21)), Monday(t.AddDays(21)).AddDays(3),
            AbsenceStatus.Vantar, "Angular-konferens");
        Check(erik, "Kundportal 2.0", false);
        Add("Lisa Berg", "Annan frånvaro", Monday(t.AddDays(-45)).AddDays(1), Monday(t.AddDays(-45)).AddDays(2), AbsenceStatus.Godkand,
            "Kurs i tillgänglighet", auto: true);

        // Annan frånvaro, kort: godkändes direkt. Teamledaren och chefen fick en notis.
        var komp = Add("Joe Doe", "Annan frånvaro", Weekday(t.AddDays(7)), Weekday(t.AddDays(7)), AbsenceStatus.Godkand,
            "Ledig efter jourvecka", auto: true);
        Add("Sara Nilsson", "Annan frånvaro", Weekday(t.AddDays(-20)), Weekday(t.AddDays(-20)), AbsenceStatus.Godkand,
            "Tandläkare", halfEnd: true, auto: true);

        // Annan frånvaro, lång: teamledaren Sara söker, så det väntar bara på chefen.
        var studier = Weekday(new DateOnly(t.Year, t.Month, 1).AddMonths(3));
        Add("Sara Nilsson", "Annan frånvaro", studier, studier.AddMonths(2).AddDays(-1), AbsenceStatus.Vantar, "Studier på halvfart");

        // Föräldraledig: godkänd av teamledaren och chefen.
        Add("Mohammed Ali", "Föräldraledig", Weekday(t.AddDays(60)), Weekday(t.AddDays(60)).AddDays(32), AbsenceStatus.Godkand,
            "Föräldraledig", approvals: [Lead("sara"), Chef]);

        // Annan frånvaro: inte godkänd, med teamledarens kommentar.
        var flytt = Add("Kalle Anka", "Annan frånvaro", Monday(t.AddDays(28)), Monday(t.AddDays(28)).AddDays(3), AbsenceStatus.InteGodkand,
            "Flytt", halfEnd: true);
        if (flytt is not null && users.TryGetValue("anna", out var annaUser))
        {
            flytt.DecidedBy = annaUser.DisplayName;
            flytt.DecidedAt = created.AddDays(2);
            flytt.DecisionComment = "Releasen av UppdragY är den veckan. Går det veckan efter?";
        }
        await db.SaveChangesAsync();

        // Notiser i Att hantera.
        if (komp is not null)
        {
            var text = $"Joe Doe lade in annan frånvaro {Absences.Period(komp.StartDate, komp.EndDate)} (1 arbetsdag), godkänd direkt.";
            Absences.Notify(db, users.GetValueOrDefault("sara")?.Id, komp, text);
            Absences.Notify(db, users.GetValueOrDefault("chef")?.Id, komp, text);
        }

        // Borta i dag (v1.41): Mohammed anmälde sig själv hela dagen, teamledaren Anna anmälde Erik på förmiddagen.
        var today = t; // en anmälan gäller alltid från i dag
        if (people.TryGetValue("Mohammed Ali", out var mohammed))
            db.DayAbsences.Add(new DayAbsence
            {
                Resource = mohammed, StartDate = today, ReturnDate = Weekday(today.AddDays(1)), Part = DayPart.HelaDagen,
                Message = "Nås på mobilen vid behov.", ReportedByUserId = null, ReportedBy = "Mohammed Ali",
            });
        if (people.TryGetValue("Erik Lindqvist", out var erikR))
            db.DayAbsences.Add(new DayAbsence
            {
                Resource = erikR, StartDate = today, ReturnDate = null, Part = DayPart.Formiddag,
                ReportedByUserId = users.GetValueOrDefault("anna")?.Id, ReportedBy = "Anna Svensson",
            });

        // Frånvarovyer på Översikt: julen närmast och nästa sommar.
        var xmas = t.Month == 1 && t.Day <= 6 ? t.Year - 1 : t.Year;
        db.AbsenceViews.AddRange(
            new AbsenceView
            {
                Name = $"Julledigt {xmas}", StartDate = new DateOnly(xmas, 12, 21), EndDate = new DateOnly(xmas + 1, 1, 6),
                MinPresent = 1, SortOrder = 1,
            },
            new AbsenceView
            {
                Name = $"Sommar {summer}", StartDate = new DateOnly(summer, 6, 22), EndDate = new DateOnly(summer, 8, 14),
                MinPresent = 2, OpenByDefault = false, SortOrder = 2,
            });

        // Avvikande arbetsdagar (v1.35): förslagen för i år och nästa år.
        if (!await db.WorkdayExceptions.AnyAsync())
            foreach (var y in new[] { year, year + 1 })
                db.WorkdayExceptions.AddRange(WorkCalendar.Suggest(y, 8)
                    .Select(e => new WorkdayException { Date = e.Date, Hours = e.Hours, Name = e.Name }));

        db.Log("System", Absences.EntityType, null, "Skapad",
            "Demodata: planerad frånvaro av alla typer, Borta i dag, två frånvarovyer och avvikande arbetsdagar");
        await db.SaveChangesAsync();
    }
}
