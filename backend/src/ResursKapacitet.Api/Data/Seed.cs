using Microsoft.EntityFrameworkCore;
using ResursKapacitet.Api.Services;

namespace ResursKapacitet.Api.Data;

public static partial class Seed
{
    public static async Task RunAsync(AppDbContext db, IConfiguration config, ILogger logger)
    {
        if (!await db.Settings.AnyAsync())
        {
            db.Settings.Add(new AppSettings());
            await db.SaveChangesAsync();
        }

        if (!await db.Users.AnyAsync())
        {
            var password = config["ADMIN_PASSWORD"];
            var isDefault = string.IsNullOrWhiteSpace(password);
            var admin = new User
            {
                UserName = "admin", DisplayName = "Administratör", Role = UserRole.Admin,
                MustChangePassword = isDefault,
            };
            admin.PasswordHash = Passwords.Hash(admin, isDefault ? "admin" : password!);
            db.Users.Add(admin);
            await db.SaveChangesAsync();
            logger.LogWarning(isDefault
                ? "Skapade användaren 'admin' med lösenordet 'admin'. Byt lösenord vid första inloggningen!"
                : "Skapade användaren 'admin' med lösenord från ADMIN_PASSWORD.");
        }

        var seedDemo = config.GetValue<bool>("SEED_DEMO");
        if (seedDemo && string.IsNullOrWhiteSpace(config["SEED_FILE"]) && !await db.Teams.AnyAsync() && !await db.Resources.AnyAsync())
        {
            await SeedDemoAsync(db, DateTime.Now.Year);
            // Frånvaro, chefer och teamledare (v1.41.1). Testerna stänger av det med SEED_DEMO_EXTRA=false.
            if (config.GetValue("SEED_DEMO_EXTRA", true)) await SeedExtraDemoAsync(db, DateTime.Now.Year);
            logger.LogInformation("Demodata skapad.");
        }

        // Egen data: SEED_FILE pekar på en JSON-fil som läses in när databasen är tom (se docs/egen-data.md).
        var seedFile = config["SEED_FILE"];
        if (!string.IsNullOrWhiteSpace(seedFile) && !await db.Teams.AnyAsync() && !await db.Resources.AnyAsync())
        {
            if (!File.Exists(seedFile)) logger.LogError("SEED_FILE {File} finns inte.", seedFile);
            else
            {
                var ds = JsonImport.Parse(await File.ReadAllTextAsync(seedFile));
                var result = ds is null ? null : await JsonImport.ApplyAsync(db, ds, dryRun: false);
                if (result is { Applied: true })
                    logger.LogInformation("Data inläst från {File}: {R} resurser, {A} uppdrag, {F} fördelningar.",
                        seedFile, result.NewResources, result.NewAssignments, result.NewAllocations);
                else
                    logger.LogError("Kunde inte läsa {File}: {Errors}", seedFile, string.Join(" | ", result?.Errors ?? ["tom fil"]));
            }
        }

        // Team och resurser från före v1.7 saknar adress (slug) till sin sida.
        await Slugs.BackfillAsync(db);

        // Rensa gammal ändringslogg enligt inställd lagringstid.
        var settings = await db.Settings.AsNoTracking().FirstAsync();
        var cutoff = DateTime.UtcNow.AddMonths(-settings.ChangeLogRetentionMonths);
        await db.ChangeLog.Where(c => c.Timestamp < cutoff).ExecuteDeleteAsync();
    }

    public static async Task SeedDemoAsync(AppDbContext db, int year)
    {
        if (!await db.Users.AnyAsync(u => u.UserName == "planerare"))
        {
            // Planerare och utbildningssamordnare: visar att roller kan kombineras (v1.18).
            var planner = new User
            {
                UserName = "planerare", DisplayName = "Pia Planerare", Role = UserRole.Planerare,
                ExtraRoles = Roles.Utbildningssamordnare,
            };
            planner.PasswordHash = Passwords.Hash(planner, "planerare");
            db.Users.Add(planner);
        }

        var team1 = new Team
        {
            Name = "Team 1", Lead = "Anna Svensson", Color = "#4f6bed", SortOrder = 1, Description = "Plattform och kärnsystem",
            Slug = "plattform",
            About = "Vi förvaltar och vidareutvecklar kärnsystemen: ärendehantering, inloggning, rapporter och dokumentarkiv. " +
                    "Vi ansvarar också för den gemensamma plattformen som de andra teamen bygger på.\n" +
                    "Vi arbetar i tvåveckorssprintar med demo varannan fredag. Alla är välkomna.",
            OrderInfo = "Beskriv behovet i formuläret under Länkar.\nVi återkommer med en första bedömning inom en vecka.\n" +
                        "Prioritering sker med objektägaren på månadsavstämningen.",
            Links =
            [
                new TeamLink { Label = "Teamets board", Url = "https://dev.azure.com/exempel/plattform", SortOrder = 1 },
                new TeamLink { Label = "Teams-kanal", Url = "https://teams.microsoft.com/l/channel/exempel-plattform", SortOrder = 2 },
                new TeamLink { Label = "Wiki och rutiner", Url = "https://wiki.exempel.se/plattform", SortOrder = 3 },
            ],
        };
        var team2 = new Team
        {
            Name = "Team 2", Lead = "Sara Nilsson", Color = "#0f9d8a", SortOrder = 2, Description = "Integration och e-tjänster",
            Slug = "integration",
            About = "Vi bygger och förvaltar integrationer och e-tjänster. Fråga oss om API:er, meddelandeflöden och e-legitimation.",
        };
        var team3 = new Team
        {
            Name = "Team 3", Lead = "Lisa Berg", Color = "#c2410c", SortOrder = 3, Description = "Webb och UX", Slug = "webb",
            About = "Vi gör kundportalen och hjälper andra team med UX och tillgänglighet.",
        };
        db.Teams.AddRange(team1, team2, team3);

        var areaA = new WorkObject { Name = "Område A", Type = ObjectType.Forvaltning, Owner = "Karin Holm", Color = "#4f6bed" };
        var areaB = new WorkObject { Name = "Område B", Type = ObjectType.Forvaltning, Owner = "Per Ström", Color = "#0f9d8a" };
        var areaC = new WorkObject { Name = "Område C", Type = ObjectType.Forvaltning, Owner = "Karin Holm", Color = "#7c3aed" };
        var nova = new WorkObject { Name = "Projekt Nova", Type = ObjectType.Projekt, Owner = "Ola Dahl", Color = "#c2410c", BudgetHoursPerYear = 4000 };
        // Grund-tidkod (v1.12): gäller för projektets uppdrag som inte har en egen tidkod.
        (nova.ProjKod, nova.VhtKod, nova.SpecKod) = ("90210", "4100", "");
        nova.CodeDescription = "Projekt Nova. Uppdrag i projektet utan egen tidkod rapporterar här.";
        db.Objects.AddRange(areaA, areaB, areaC, nova);

        Resource R(string name, Team team, string role, ResourceType type = ResourceType.Intern, int employment = 100, int order = 0) =>
            new() { Name = name, Team = team, Role = role, Type = type, EmploymentPercent = employment, SortOrder = order };

        var kalle = R("Kalle Anka", team1, "Systemutvecklare", order: 1);
        var anna = R("Anna Svensson", team1, "Lösningsarkitekt", order: 2);
        var erik = R("Erik Lindqvist", team1, "Systemutvecklare", ResourceType.Konsult, order: 3);
        var joe = R("Joe Doe", team2, "Systemutvecklare", order: 4);
        var sara = R("Sara Nilsson", team2, "Testledare", order: 5);
        var mohammed = R("Mohammed Ali", team2, "Systemutvecklare", order: 6);
        var lisa = R("Lisa Berg", team3, "UX-designer", order: 7);
        var johan = R("Johan Ek", team3, "Systemutvecklare", employment: 80, order: 8);
        db.Resources.AddRange(kalle, anna, erik, joe, sara, mohammed, lisa, johan);
        // Ansvarigt team eller ansvarig resurs (v1.36). Område C får ingen, så att det syns hur det ser ut utan.
        areaA.ResponsibleTeam = team1;
        areaB.ResponsibleTeam = team2;
        nova.ResponsibleResource = anna;

        // Sysselsättning i perioder (v1.15): föräldraledig på deltid, och tillbaka till heltid från nästa år.
        mohammed.EmploymentPeriods =
        [
            new EmploymentPeriod { StartDate = new DateOnly(year, 3, 15), EndDate = new DateOnly(year, 8, 31), Percent = 75, Note = "Föräldraledig 25 %" },
        ];
        johan.EmploymentPeriods = [new EmploymentPeriod { StartDate = new DateOnly(year + 1, 1, 1), Percent = 100 }];

        // Personsidor (exempel)
        kalle.Status = "Release av UppdragY i januari.";
        kalle.AboutHtml = "<p>Hej! Jag är systemutvecklare i Team 1 och jobbar mest med <b>UppdragX</b> och <b>UppdragY</b>.</p>" +
                          "<h3>Fråga mig gärna om</h3><ul><li>Backend i .NET och Entity Framework</li>" +
                          "<li>Hur vi bygger och driftsätter i Azure DevOps</li></ul>" +
                          "<blockquote>Bästa sättet att nå mig är i Teams.</blockquote>";
        // Kompetenskatalogen (v1.16): kategorier och andra stavningar. Personernas kompetenser kopplas till den vid start
        // (SkillCatalog.SyncAsync), så Johans "VueJS" och "Node.js" blir Vue och Node. "React 18" visas som ett liknande namn.
        (string Name, string Category, string[] Aliases)[] catalog =
        [
            (".NET", "Ramverk", []), ("C#", "Språk", []), ("Entity Framework", "Ramverk", ["EF Core"]),
            ("Vue", "Ramverk", ["Vue.js"]), ("SQL Server", "Data", ["MSSQL"]), ("Azure DevOps", "Plattform och moln", []),
            ("Azure", "Plattform och moln", []), ("Arkitektur", "Metod", []), ("Scrum", "Metod", []), ("Angular", "Ramverk", []),
            ("TypeScript", "Språk", []), ("Node", "Plattform och moln", ["Node.js"]), ("Java", "Språk", []),
            ("Spring Boot", "Ramverk", []), ("Kafka", "Data", []), ("Testautomation", "Test", []), ("Playwright", "Test", []),
            ("Tillgänglighet", "Metod", []), ("Integrationer", "Plattform och moln", []), ("Azure Service Bus", "Plattform och moln", []),
            ("UX", "Metod", []), ("Figma", "Övrigt", []), ("React", "Ramverk", []),
        ];
        if (!await db.Skills.AnyAsync())
            db.Skills.AddRange(catalog.Select(c => new Skill
            {
                Name = c.Name, Key = SkillCatalog.Key(c.Name), Category = c.Category,
                Aliases = c.Aliases.Select(a => new SkillAlias { Name = a, Key = SkillCatalog.Key(a) }).ToList(),
            }));
        kalle.Skills = ".NET\nC#\nEntity Framework\nVue\nSQL Server\nAzure DevOps";
        anna.Skills = "Arkitektur\n.NET\nAzure\nScrum";
        erik.Skills = "Angular\nTypeScript\nNode";
        joe.Skills = "Java\nSpring Boot\nKafka";
        sara.Skills = "Testautomation\nPlaywright\nTillgänglighet";
        mohammed.Skills = ".NET\nIntegrationer\nAzure Service Bus";
        lisa.Skills = "UX\nFigma\nTillgänglighet\nVue\nReact 18";
        johan.Skills = "VueJS\nReact\nNode.js";
        // Fokusområden (v1.17): admin håller listan, personerna väljer själva och planerare utser områdesansvariga.
        if (!await db.FocusAreas.AnyAsync())
        {
            var areas = FocusAreas.Suggested.Select((a, i) => new FocusArea
            {
                Name = a.Name, Slug = Slugs.Slugify(a.Name), Description = a.Description, SortOrder = i + 1,
            }).ToList();
            db.FocusAreas.AddRange(areas);
            void Focus(Resource r, params (string Area, bool Responsible)[] chosen)
            {
                var order = 1;
                foreach (var (name, responsible) in chosen)
                    r.FocusLinks.Add(new ResourceFocusArea
                    {
                        FocusArea = areas.First(a => a.Name == name), IsResponsible = responsible, SortOrder = order++,
                    });
            }
            Focus(kalle, ("Backend", false), ("DevOps och drift", false));
            Focus(anna, ("Arkitektur", true), ("Backend", false));
            Focus(erik, ("Frontend", false));
            Focus(joe, ("Backend", false), ("Integration", false));
            Focus(sara, ("Test", true));
            Focus(mohammed, ("Integration", true), ("Backend", false));
            Focus(lisa, ("UX och tillgänglighet", true), ("Frontend", false));
            Focus(johan, ("Frontend", true));
        }
        lisa.CoverColor = "#be185d";
        lisa.CoverPattern = "dots";
        kalle.Links =
        [
            new PersonLink { Label = "Boka tid med mig", Url = "https://outlook.office.com/bookwithme", SortOrder = 1 },
            new PersonLink { Label = "Mina anteckningar i wikin", Url = "https://wiki.example.se/kalle", SortOrder = 2 },
        ];

        // Teammedlem som får redigera sin egen sida.
        if (!await db.Users.AnyAsync(u => u.UserName == "kalle"))
        {
            var member = new User { UserName = "kalle", DisplayName = "Kalle Anka", Role = UserRole.Teammedlem, Resource = kalle };
            member.PasswordHash = Passwords.Hash(member, "kalle");
            db.Users.Add(member);
        }

        var p = 0;
        Assignment A(string name, WorkObject obj, int estimate, AssignmentStatus status, string? requester = null) =>
            new() { Name = name, Object = obj, EstimatedHours = estimate, Status = status, Priority = ++p, Requester = requester };

        var x = A("UppdragX", areaA, 1800, AssignmentStatus.Pagaende, "Karin Holm");
        var y = A("UppdragY", areaA, 2400, AssignmentStatus.Pagaende, "Karin Holm");
        var z = A("UppdragZ", areaB, 300, AssignmentStatus.Pagaende, "Per Ström");
        var portal = A("Kundportal 2.0", nova, 4600, AssignmentStatus.Pagaende, "Ola Dahl");
        var integration = A("Integrationsplattform", areaB, 1600, AssignmentStatus.Planerad, "Per Ström");
        var backlog = new[]
        {
            A("Ny inloggningstjänst (e-legitimation)", areaA, 400, AssignmentStatus.Backlogg, "Karin Holm"),
            A("Migrering till .NET 10", areaB, 600, AssignmentStatus.Backlogg, "Per Ström"),
            A("Tillgänglighetsanpassning webb", nova, 320, AssignmentStatus.Backlogg, "Ola Dahl"),
            A("Rapportmodul", areaC, 250, AssignmentStatus.Backlogg, "Karin Holm"),
            A("API för öppna data", areaC, 180, AssignmentStatus.Backlogg),
        };
        db.Assignments.AddRange(x, y, z, portal, integration);
        db.Assignments.AddRange(backlog);

        void Alloc(Resource r, Assignment a, params int?[] hours)
        {
            var allocation = new Allocation { Resource = r, Assignment = a };
            for (var m = 0; m < 12 && m < hours.Length; m++)
                if (hours[m] is int h && h > 0)
                    allocation.Months.Add(new AllocationMonth { Year = year, Month = m + 1, Hours = h, UpdatedBy = "Demodata" });
            db.Allocations.Add(allocation);
        }

        // Från Excel-underlaget
        Alloc(kalle, x, 100, 100, 100, 100, 100, 50, null, 75, 75, 75, 75, 75);
        Alloc(kalle, y, 50, 50, 50, 50, 50, 20, null, 75, 75, 75, 75, 75);
        Alloc(joe, z, 20, 20, 20, 20, 20, 20);
        Alloc(joe, y, 90, 90, 90, 90, 90, 90, null, 90, 90, 90);
        // Övriga
        Alloc(anna, portal, 80, 80, 80, 80, 80, 70, 20, 70, 80, 80, 80, 70);
        Alloc(anna, integration, 40, 40, 40, 40, 40, 30, null, 40, 40, 40, 40, 30);
        Alloc(erik, portal, 140, 140, 140, 140, 140, 130, 40, 130, 140, 140, 140, 120);
        Alloc(sara, x, 60, 60, 60, 60, 60, 50, null, 50, 60, 60, 60, 50);
        Alloc(sara, portal, 60, 60, 60, 60, 60, 50, null, 50, 60, 30, 60, 50);
        Alloc(mohammed, integration, null, null, 120, 120, 120, 110, 30, 110, 120, 120, 120, 100);
        Alloc(lisa, portal, 100, 100, 100, 100, 100, 90, null, 90, 100, 100, 100, 90);
        Alloc(johan, y, 60, 60, 60, 60, 60, 50, null, 50, 60, 60, 60, 50);
        Alloc(johan, z, 40, 40, 40, 40, 40);

        // Tidkoder (ProjKod · VHTKod · SpecKod) och applikationsregistret (v1.8).
        AssignmentTimeCode Code(string pk, string vk, string sk, string? label = null, bool isDefault = true, int order = 1) =>
            new() { ProjKod = pk, VhtKod = vk, SpecKod = sk, Label = label, IsDefault = isDefault, SortOrder = order };
        x.TimeCodes = [Code("71420", "3120", "0418", "Utveckling"), Code("71420", "3120", "0419", "Förvaltning", false, 2)];
        // Beskrivning av en tidkod (v1.12): behövs sällan.
        x.TimeCodes[1].Description = "Fel och driftstöd i befintliga funktioner. Ny funktionalitet rapporteras på Utveckling.";
        y.TimeCodes = [Code("71420", "3120", "0420")];
        z.TimeCodes = [Code("80115", "3300", "0614")];
        portal.TimeCodes = [Code("90210", "4100", "0101", "Projekt"), Code("90210", "4100", "0102", "Test", false, 2)];
        integration.TimeCodes = [Code("80115", "3300", "0620")];
        backlog[0].TimeCodes = [Code("71420", "3120", "0430")];
        backlog[3].TimeCodes = [Code("71480", "3150", "0210")];

        var fields = await db.ApplicationFields.Include(f => f.Options).ToListAsync();
        Application App(string name, Team team, WorkObject obj, string description, string[] tech, string[] it, string[] business,
            params Assignment[] assignments)
        {
            var app = new Application
            {
                Name = name, Team = team, Object = obj, Description = description,
                DevOpsUrl = $"https://dev.azure.com/exempel/{Services.Slugs.Slugify(name)}",
            };
            // tech: ett värde per standardfält i ordning (Ramverk, JS-ramverk, Node-version, Container). Tomt = inget värde.
            var ordered = fields.OrderBy(f => f.SortOrder).ToList();
            for (var i = 0; i < tech.Length && i < ordered.Count; i++)
                if (tech[i].Length > 0) Services.ApplicationViews.SetValue(db, app, ordered[i], tech[i]);
            for (var i = 0; i < it.Length; i++) app.Contacts.Add(new ApplicationContact { Kind = ContactKind.It, Name = it[i], SortOrder = i + 1 });
            for (var i = 0; i < business.Length; i++)
                app.Contacts.Add(new ApplicationContact { Kind = ContactKind.Verksamhet, Name = business[i], SortOrder = i + 1 });
            foreach (var a in assignments) app.Assignments.Add(new ApplicationAssignment { Assignment = a });
            db.Applications.Add(app);
            return app;
        }

        // Applikationens egen projektkod (v1.12), med bokstäver och en beskrivning.
        var arende = App("Ärendehantering", team1, areaA, "Handläggning av ärenden från e-tjänster, e-post och telefon.",
            [".NET 10", "Vue 3", "22", "Ja"], ["Kalle Anka", "Anna Svensson"], ["Karin Holm"], x, y);
        arende.ProjKod = "994144IT";
        arende.ProjKodDescription = "Förvaltningsprojektet för ärendehanteringen. Licenser och drift bokas här.";
        App("Rapporttjänst", team1, areaC, "Rapporter och uttag för verksamheten.",
            [".NET 8", "Vue 3", "20", "Ja"], ["Kalle Anka"], ["Karin Holm"], backlog[3]);
        App("Inloggningstjänst", team1, areaA, "Inloggning med e-legitimation för interna och externa tjänster.",
            [".NET 10", "", "", "Ja"], ["Anna Svensson"], ["Karin Holm"], y, backlog[0]);
        App("Dokumentarkiv", team1, areaA, "Arkiv för ärendedokument.",
            [".NET Framework 4.8", "AngularJS", "", "Nej"], ["Erik Lindqvist"], ["Karin Holm"]);
        // Ett NuGet-paket som byggs för flera .NET-versioner (v1.31): Ramverk har flera värden.
        App("Integrationsplattform", team2, areaB, "Meddelanden och API:er mellan systemen.",
            [".NET 8; .NET 9; .NET 10", "", "", "Ja"], ["Mohammed Ali", "Joe Doe"], ["Per Ström"], integration, z);
        App("E-tjänster", team2, areaB, "Formulär och e-tjänster för invånare.",
            ["Java 21 (Spring Boot)", "React 18", "20", "Ja"], ["Joe Doe"], ["Per Ström"], z);
        App("Öppna data-API", team2, areaC, "Öppna data för externa utvecklare.",
            [".NET 10", "", "", "Ja"], ["Mohammed Ali"], []);
        App("Mina sidor", team3, nova, "Kundportalen där invånare ser sina ärenden.",
            [".NET 10", "Vue 3", "22", "Ja"], ["Johan Ek", "Lisa Berg"], ["Ola Dahl"], portal).ProjKod = "90200";
        App("Intranät", team3, areaC, "Intern webbplats med nyheter och rutiner.",
            ["", "React 18", "20", "Nej"], ["Johan Ek"], ["Karin Holm"]);
        App("Bokning", team3, nova, "Bokning av tider och lokaler.",
            [".NET 8", "Vue 2", "18", "Ja"], ["Lisa Berg"], ["Ola Dahl"], portal).IsActive = false;

        // Livscykel (v1.9) med de verkliga supportdatumen. Datumen gör värdena utgående ett år innan och ej supporterade efteråt.
        ApplicationFieldOption? Lifecycle(string fieldName, string value, OptionLifecycle lifecycle, string? endsOn = null)
        {
            var field = fields.FirstOrDefault(f => f.Name == fieldName);
            if (field is null) return null;
            var option = field.Options.FirstOrDefault(o => o.Value == value);
            if (option is null)
            {
                option = new ApplicationFieldOption { Value = value, SortOrder = field.Options.Count + 1 };
                field.Options.Add(option);
            }
            option.Lifecycle = lifecycle;
            option.SupportEndsOn = endsOn is null ? null : DateOnly.Parse(endsOn, System.Globalization.CultureInfo.InvariantCulture);
            return option;
        }
        Lifecycle("Ramverk", ".NET 10", OptionLifecycle.Aktuell, "2028-11-14");
        var net8 = Lifecycle("Ramverk", ".NET 8", OptionLifecycle.Aktuell, "2026-11-10");
        Lifecycle("Ramverk", ".NET 9", OptionLifecycle.Aktuell, "2026-11-10");
        Lifecycle("Ramverk", ".NET Framework 4.8", OptionLifecycle.Utgaende);
        Lifecycle("JS-ramverk (Frontend)", "AngularJS", OptionLifecycle.EjSupporterad, "2021-12-31");
        Lifecycle("JS-ramverk (Frontend)", "Vue 2", OptionLifecycle.EjSupporterad, "2023-12-31");
        Lifecycle("Node-version", "18", OptionLifecycle.Aktuell, "2025-04-30");
        Lifecycle("Node-version", "20", OptionLifecycle.Aktuell, "2026-04-30");
        Lifecycle("Node-version", "22", OptionLifecycle.Aktuell, "2027-04-30");
        Lifecycle("Node-version", "24", OptionLifecycle.Aktuell, "2028-04-30");
        // endoflife.date (v1.24): Node-version följer nodejs, och några värden är kopplade var för sig. Demodatan
        // hämtar inget, datumen ovan är de som gällde vid senaste hämtningen.
        if (fields.FirstOrDefault(f => f.Name == "Node-version") is { } nodeField) nodeField.EolProduct = "nodejs";
        void Eol(string fieldName, string value, string product, string release)
        {
            var option = fields.FirstOrDefault(f => f.Name == fieldName)?.Options.FirstOrDefault(o => o.Value == value);
            if (option is null) return;
            option.EolProduct = product;
            option.EolRelease = release;
            option.EolSyncedAt = DateTime.UtcNow.AddDays(-12);
        }
        Eol("Ramverk", ".NET 10", "dotnet", "10.0");
        Eol("Ramverk", ".NET 8", "dotnet", "8.0");
        Eol("Ramverk", ".NET 9", "dotnet", "9.0");
        Eol("JS-ramverk (Frontend)", "Vue 2", "vue", "2");
        Eol("JS-ramverk (Frontend)", "AngularJS", "angularjs", "1");
        foreach (var o in fields.FirstOrDefault(f => f.Name == "Node-version")?.Options ?? []) o.EolSyncedAt = DateTime.UtcNow.AddDays(-12);
        // Migreringen i backloggen gäller .NET 8 men är inte kopplad till någon applikation än.
        backlog[1].UpgradeOption = net8;

        db.CapacityOverrides.Add(new CapacityOverride { Resource = kalle, Year = year, Month = 7, Hours = 0, Reason = "Semester" });
        db.CapacityOverrides.Add(new CapacityOverride { Resource = sara, Year = year, Month = 10, Hours = 60, Reason = "Utbildning" });
        db.CapacityOverrides.Add(new CapacityOverride { Resource = lisa, Year = year, Month = 7, Hours = 0, Reason = "Semester" });

        // Kontaktregistret (v1.14). Karin Holm är föräldraledig, så Maria Lund är hennes ersättare.
        var maria = new Contact
        {
            Name = "Maria Lund", Role = "Förvaltningsledare", Organization = "Verksamhetsstöd",
            Email = "maria.lund@exempel.se", Phone = "010-123 45 68",
        };
        db.Contacts.AddRange(maria,
            new Contact
            {
                Name = "Karin Holm", Role = "Objektägare", Organization = "Verksamhetsstöd",
                Email = "karin.holm@exempel.se", Phone = "010-123 45 67", Substitute = maria,
            },
            new Contact { Name = "Per Ström", Role = "Förvaltningsledare", Organization = "Kundtjänst", Email = "per.strom@exempel.se" },
            new Contact { Name = "Ola Dahl", Role = "Projektägare", Organization = "Digitalisering", Email = "ola.dahl@exempel.se" });

        db.ChangeLog.Add(new ChangeLogEntry
        {
            User = "System", EntityType = "System", Action = "Skapad",
            Summary = $"Demodata skapades för {year} (3 team, 8 resurser, 10 uppdrag, 10 applikationer)",
        });

        await db.SaveChangesAsync();

        // Förslag (v1.11), så att Admin › Förslag och Mina förslag har något att visa.
        var users = await db.Users.Where(u => u.UserName == "kalle" || u.UserName == "planerare")
            .ToDictionaryAsync(u => u.UserName, u => u.Id);
        int? UserId(string userName) => users.TryGetValue(userName, out var id) ? id : null;
        var now = DateTime.UtcNow;
        db.Feedback.AddRange(
            new Feedback
            {
                Kind = FeedbackKind.Funktion, Title = "Se min beläggning per vecka",
                Description = "Månaderna är bra för planeringen, men jag vill också se ungefär hur mycket jag är bokad vecka för vecka den närmaste månaden.",
                Page = "/person/kalle-anka", AppVersion = "1.10.0", UserId = UserId("kalle"),
                SubmittedBy = "Kalle Anka", CreatedAt = now.AddDays(-1),
            },
            new Feedback
            {
                Kind = FeedbackKind.Forbattring, Title = "Kopiera ett uppdrag",
                Description = "Vi skapar liknande uppdrag varje år. Det vore smidigt att kunna kopiera ett uppdrag med tidkoder och applikationer.",
                Page = "/backlogg", AppVersion = "1.10.0", UserId = UserId("planerare"),
                SubmittedBy = "Pia Planerare", CreatedAt = now.AddDays(-3), Status = FeedbackStatus.Planerad,
                Reply = "Bra idé! Vi tittar på det till nästa version.", UpdatedAt = now.AddDays(-2),
            },
            new Feedback
            {
                Kind = FeedbackKind.Fel, Title = "Långa uppdragsnamn klipps på mobilen", Page = "/uppdrag",
                AppVersion = "1.9.0", SubmittedBy = "Besökare", CreatedAt = now.AddDays(-9), Status = FeedbackStatus.Klar,
                Reply = "Rättat. Tack för tipset!", DoneInVersion = "1.10.0", UpdatedAt = now.AddDays(-6),
            });
        await db.SaveChangesAsync();
        await SeedCompetencyDemoAsync(db);
        await SeedCompetencyPlanDemoAsync(db, year);
    }

    /// <summary>Kompetensmatrisen i demodatan (v1.19): den gamla appens exempelträd, med kopplingar och två kurser.</summary>
    public const string CompetencyDemoOutline = """
        Systemutvecklare
          Generell utvecklarkunskap
            Dokumentstandarder
            git
            Mjukvaruarkitekturer
            Arkitekturmönster
            Felsökningsmetodik
            Säker utveckling
          Grunder i C#
            [Hög] Async/await
            [Hög] Arrayer / Collections
            [Hög] Generics
            [Hög] Interfaces
            [Låg] Delegates/events/action/func
            [Hög] Exception (try/catch/finally)
          Frontend/klient
            [Hög] HTML
            [Hög] CSS
            [Medel] JavaScript
            Ramverk
            Tillgänglighet
            UX
          Backend/server
            [Hög] Webbgrunder
            [Hög] API:er
            Autentisering & auktorisering
            [Medel] Databas
            Loggning
          Test
            [Hög] Enhetstester
            [Medel] End-to-End-tester
          Stödtjänster
            Containerisering
            DevOps
            [Ingen] AI
        """;

    private static async Task SeedCompetencyDemoAsync(AppDbContext db)
    {
        if (await db.CompetencyNodes.AnyAsync()) return;
        var created = new List<CompetencyNode>();
        void Add(CompetencyNode? parent, IEnumerable<Competency.OutlineItem> items)
        {
            var order = 0;
            foreach (var item in items)
            {
                var n = new CompetencyNode { Parent = parent, Title = item.Title, Priority = item.Priority, SortOrder = ++order };
                created.Add(n);
                Add(n, item.Children);
            }
        }
        Add(null, Competency.ParseOutline(CompetencyDemoOutline, out _));
        CompetencyNode Node(string title) => created.First(n => n.Title == title);

        foreach (var (title, type, priority) in new[]
                 {
                     ("Grunder i C#", "Kärnkompetens", CompetencyPriority.Hog), ("Frontend/klient", "Kärnkompetens", CompetencyPriority.Medel),
                     ("Backend/server", "Kärnkompetens", CompetencyPriority.Hog), ("Test", "Kärnkompetens", CompetencyPriority.Medel),
                     ("Stödtjänster", "Breddkompetens", CompetencyPriority.Lag),
                 })
        {
            Node(title).IsKeyCompetency = true;
            Node(title).CompetencyType = type;
            Node(title).Priority = priority;
        }
        Node("Grunder i C#").DescriptionHtml = "<p>Språket och plattformen som de flesta av våra system är byggda i.</p>";
        Node("Grunder i C#").Links.Add(new CompetencyNodeLink
            { Title = "C#-dokumentationen", Url = "https://learn.microsoft.com/dotnet/csharp/", SortOrder = 1 });
        Node("Test").DescriptionHtml = "<p>Automatiserade tester på alla nivåer. Fråga områdesansvarig om testmiljöerna.</p>";

        var areas = await db.FocusAreas.ToListAsync();
        foreach (var (title, area) in new[] { ("Frontend/klient", "Frontend"), ("Backend/server", "Backend"), ("Test", "Test") })
            Node(title).FocusArea = FocusAreas.Find(areas, area);

        var catalog = await SkillCatalog.Index.LoadAsync(db);
        foreach (var (title, skills) in new[]
                 {
                     ("Grunder i C#", new[] { ".NET" }), ("Ramverk", ["Vue", "React", "Angular"]), ("JavaScript", ["TypeScript"]),
                     ("End-to-End-tester", ["Playwright"]), ("Tillgänglighet", ["Tillgänglighet"]), ("DevOps", ["Azure DevOps"]),
                 })
            foreach (var name in skills)
                if (catalog.Find(name) is { } skill) Node(title).Skills.Add(new CompetencyNodeSkill { Skill = skill });

        db.CompetencyNodes.AddRange(created);

        // Kompetensbehov på några uppdrag (v1.37). Måste först.
        foreach (var (assignment, needs) in new[]
                 {
                     ("UppdragX", new[] { ("C#", true), ("Vue", false), ("SQL Server", false) }),
                     ("Ny inloggningstjänst (e-legitimation)", [(".NET", true), ("OpenID Connect", true), ("Tillgänglighet", false)]),
                     ("Tillgänglighetsanpassning webb", [("Tillgänglighet", true), ("Vue", false), ("React", false)]),
                     ("Migrering till .NET 10", [(".NET", true), ("Azure DevOps", false)]),
                 })
        {
            var asg = await db.Assignments.FirstOrDefaultAsync(a => a.Name == assignment);
            if (asg is null) continue;
            var order = 0;
            foreach (var (name, required) in needs)
                db.AssignmentSkills.Add(new AssignmentSkill { Assignment = asg, Skill = catalog.Resolve(name), IsRequired = required, SortOrder = ++order });
        }

        var kalle = await db.Resources.FirstOrDefaultAsync(r => r.Name == "Kalle Anka");
        var nextWeek = DateTime.Today.AddDays(7 - (int)DateTime.Today.DayOfWeek + 2); // tisdag nästa vecka
        db.Courses.AddRange(
            new Course
            {
                Node = Node("Async/await"), Title = "Async/await i praktiken", Start = nextWeek.AddHours(13).ToUniversalTime(),
                End = nextWeek.AddHours(15).ToUniversalTime(), Url = "https://teams.microsoft.com/", TeacherResource = kalle,
                TeacherName = kalle is null ? "Kalle Anka" : null,
                Description = "Vi går igenom async/await med exempel från våra egna system. Ta med en dator.",
            },
            new Course
            {
                Node = Node("Enhetstester"), Title = "Introduktion till enhetstester", Start = DateTime.Today.AddDays(-30).AddHours(9).ToUniversalTime(),
                End = DateTime.Today.AddDays(-30).AddHours(11).ToUniversalTime(), TeacherName = "Extern kursledare",
            });
        db.Log("System", Competency.EntityType, null, "Skapad", $"Kompetensmatrisen skapades med demodata ({created.Count} områden, 2 kurser)");
        await db.SaveChangesAsync();
    }

    /// <summary>Kompetensplaner i demodatan (v1.20): en öppen planperiod och Kalle Ankas plan, påbörjad.</summary>
    private static async Task SeedCompetencyPlanDemoAsync(AppDbContext db, int year)
    {
        if (await db.CompetencyPeriods.AnyAsync()) return;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var period = new CompetencyPeriod
        {
            Name = $"Kompetensplan {year}",
            OpensOn = today.AddDays(-7),
            DueOn = today.AddDays(30),
            DefaultFollowUpOn = today.AddMonths(5),
            RecommendedMoves = 3,
            InstructionsHtml = "<p>Fyll i var du står i dag (Nu) och vart du vill (Mål) för nyckelkompetenserna. " +
                               "Förflyttningarna ska vara <b>få, balanserade och möjliga att nå</b>, och skriv hur du har tänkt nå dit. " +
                               "Lämna in planen före sista dag, så bokar vi en kort avstämning.</p>",
        };
        db.CompetencyPeriods.Add(period);
        await db.SaveChangesAsync();

        var kalle = await db.Resources.FirstOrDefaultAsync(r => r.Name == "Kalle Anka");
        if (kalle is null) return;
        var nodes = await db.CompetencyNodes.AsNoTracking().ToListAsync();
        var plan = await CompetencyPlans.CreateAsync(db, period, kalle.Id, nodes, "Kalle Anka");
        void Set(string title, int current, int target, string? how = null)
        {
            var row = plan.Rows.First(r => r.Title == title);
            row.Current = current;
            row.Target = target;
            row.HowText = how;
            if (current != target)
            {
                row.FollowUpOn = period.DefaultFollowUpOn;
                row.MoveStatus = CompetencyMoveStatus.Planerad;
            }
        }
        Set("Grunder i C#", 4, 4);
        Set("Frontend/klient", 2, 3, "Kursen i Vue i vår och ett eget litet projekt i UppdragY.");
        Set("Backend/server", 3, 4, "Para med Anna på API:erna i UppdragX.");
        Set("Test", 2, 2);
        plan.GoalNow = "Bli trygg i frontend så att jag kan ta fler uppgifter i UppdragY.";
        plan.GoalTomorrow = "Kunna ta helheten i ett uppdrag, både frontend och backend.";
        plan.TeachWillingness = CompetencyTeachWillingness.KanTankaMig;
        plan.TeachComment = "Gärna en kort genomgång av async/await.";
        var node = nodes.FirstOrDefault(n => n.Title == "Ramverk");
        plan.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.Mer, Text = "Vue", SortOrder = 0 });
        plan.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.Mer, NodeId = node?.Id, Text = "Ramverk", SortOrder = 1 });
        plan.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.VillInte, Text = "CMS", SortOrder = 0 });
        plan.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.HallaKurs, Text = "Async/await", SortOrder = 0 });
        await db.SaveChangesAsync();

        // v1.21: två planer till, så att översikten har något att visa. Tre vill höja sig i Frontend/klient (Flera vill
        // samma), Anna vill trappa ned i Backend/server (Sårbarheter), och Lisa har en uppföljning som har passerat och ett hinder.
        async Task<CompetencyPlan?> Other(string name, Action<CompetencyPlan, Action<string, int, int, string?, DateOnly?>> fill)
        {
            var r = await db.Resources.FirstOrDefaultAsync(x => x.Name == name);
            if (r is null) return null;
            var p = await CompetencyPlans.CreateAsync(db, period, r.Id, nodes, name);
            fill(p, (title, current, target, how, followUp) =>
            {
                var row = p.Rows.First(x => x.Title == title);
                row.Current = current;
                row.Target = target;
                row.HowText = how;
                if (current == target) return;
                row.FollowUpOn = followUp ?? period.DefaultFollowUpOn;
                row.MoveStatus = CompetencyMoveStatus.Planerad;
            });
            await db.SaveChangesAsync();
            return p;
        }
        var anna = await Other("Anna Svensson", (p, set) =>
        {
            set("Grunder i C#", 5, 5, null, null);
            set("Frontend/klient", 2, 3, "Gå Vue-kursen och ta frontenduppgifterna i UppdragX.", today.AddDays(7));
            set("Backend/server", 5, 3, "Lämna över API-ansvaret till Kalle under våren.", null);
            set("Test", 3, 3, null, null);
            set("Stödtjänster", 3, 4, "Sätta upp pipelines för Projekt Nova.", null);
            p.GoalNow = "Mer tid för arkitektur och mindre egen kodning.";
            p.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.HallaKurs, NodeId = nodes.FirstOrDefault(n => n.Title == "Backend/server")?.Id,
                Text = "Backend/server", SortOrder = 0 });
            // v1.22: Anna vill göra mindre .NET, som syns när ett uppdrag med .NET bemannas.
            p.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.Mindre, Text = ".NET", SortOrder = 0 });
            p.TeachWillingness = CompetencyTeachWillingness.Garna;
            p.Status = CompetencyPlanStatus.Inlamnad;
            p.SubmittedAt = DateTime.UtcNow.AddDays(-2);
        });
        var lisa = await Other("Lisa Berg", (p, set) =>
        {
            set("Grunder i C#", 2, 2, null, null);
            set("Frontend/klient", 4, 5, "Leda arbetet med tillgänglighet i webben.", null);
            set("Backend/server", 1, 2, "Para med Johan en dag i veckan.", null);
            set("Test", 2, 3, "End-to-end-tester i Playwright för våra webbar.", today.AddDays(-10));
            set("Stödtjänster", 1, 1, null, null);
            var test = p.Rows.First(x => x.Title == "Test");
            test.Hindrance = CompetencyHindrance.Tiden;
            test.HindranceText = "Mycket i UppdragY just nu.";
            // v1.22: önskemål som syns på teamsidan och när ett uppdrag bemannas.
            p.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.Mer, Text = "Vue", SortOrder = 0 });
            p.Wishes.Add(new CompetencyPlanWish { Kind = CompetencyWishKind.ByggaUpp, Text = "Playwright", SortOrder = 0 });
            p.Status = CompetencyPlanStatus.Avstamd;
            p.SubmittedAt = DateTime.UtcNow.AddDays(-5);
            p.ReviewedAt = DateTime.UtcNow.AddDays(-1);
            p.ReviewedBy = "Pia Planerare";
            p.ReviewNotesHtml = "<p>Bra plan. Vi tittar på testkursen igen i vår.</p>";
        });
        // Demons rader fanns med när planerna lämnades in, så att inget märks som nytt (v1.34).
        foreach (var seeded in new[] { anna, lisa })
            if (seeded is not null) foreach (var row in seeded.Rows) row.AddedAt = seeded.SubmittedAt!.Value.AddDays(-1);
        if (anna is not null) { anna.UpdatedAt = anna.SubmittedAt!.Value; }
        if (lisa is not null) { lisa.UpdatedAt = lisa.ReviewedAt!.Value; }
        // Lisa är intresserad av kursen i async/await.
        var course = await db.Courses.FirstOrDefaultAsync(c => c.Title == "Async/await i praktiken");
        if (lisa is not null && course is not null)
            db.CourseInterests.Add(new CourseInterest { CourseId = course.Id, ResourceId = lisa.ResourceId });
        await db.SaveChangesAsync();
        db.Log("System", CompetencyPlans.PeriodEntityType, period.Id, "Skapad", $"Planperioden {period.Name} skapades med demodata");
        await db.SaveChangesAsync();
    }
}
