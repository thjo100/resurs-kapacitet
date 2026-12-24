# CLAUDE.md

PULS (Planering, Uppdrag, Lärande, Samtal, tidigare Resurs & Kapacitet): resurs- och kapacitetsplanering, kompetensplaner och medarbetarsamtal. Backend .NET 10 (minimal API, EF Core SQLite), frontend Vue 3 + Vite (JavaScript).
UI-text och kodkommentarer skrivs på svenska.

## Kommandon

- Backend-tester: `dotnet test backend/ResursKapacitet.slnx`
- Kör API med demodata: `cd backend/src/ResursKapacitet.Api && SEED_DEMO=true ASPNETCORE_URLS=http://localhost:5080 dotnet run`
- Frontend: `cd frontend && npm install && npm run dev` (proxar `/api` till :5080), tester `npm test`, bygg `npm run build`
- Ny migrering: `cd backend/src/ResursKapacitet.Api && dotnet ef migrations add <Namn> -o Data/Migrations`
- Container (bara för utveckling – CI bygger och publicerar till ghcr.io): `podman build --format docker -t resurs-kapacitet .`

## Konventioner

- När en ändring är klar: committa, pusha och skapa alltid en pull request mot `main` (följ `.github/pull_request_template.md`), så att den kan testas i PR-miljön.
- Alla ändringar som ska synas för användare: ny post överst i `backend/src/ResursKapacitet.Api/ReleaseNotes.json` (höj versionen).
- Varje skrivande endpoint loggar en läsbar rad i ändringsloggen via `db.Log(...)`. Loggen lämnas bara ut genom `Services/ChangeLogAccess.VisibleAsync`, som döljer rader om sådant användaren inte får se (v1.39.4). Ny känslig entitetstyp: lägg till en regel där. Frånvarodetaljer och orsaken till avvikande kapacitet följer `Absences.DetailResourceIdsAsync` (personen, teamledaren, chefen, planerare och admin, v1.39.5).
- Roller: policy `Planner` (Planerare + Admin) och `Admin`. Läs-API:er är öppna om inte inställningen "Kräv inloggning" är på.
- Timmar är heltal. Kapacitet räknas i `Services/CapacityCalculator.cs`; motsvarande nivålogik i `frontend/src/utils/calc.js`.
- Designtokens i `frontend/src/styles/tokens.css` – använd variabler, inga hårdkodade färger. Mjuka övergångar via `components/Expander.vue`.
- Experter finns som agenter i `.claude/agents/` (resursplanerare, ux-designer).
- Pågående planering (teamsidor, personsidor, sök, applikationsregister, tidkoder): läs `docs/plan-teamsidor-och-applikationer.md` först. Där finns faserna, besluten och länken till UX-skisserna.
- Sysselsättning i perioder, kompetenskatalog och fokusområden (v1.15–v1.17, byggt): `docs/plan-sysselsattning-och-kompetenser.md`.
- Beslutat och planerat härnäst (kompetensmatrisen flyttar in, kompetensplaner med Excel-export, tilläggsroller som Utbildningssamordnare, första planperioden i appen januari 2027, vision om medarbetarsamtal): `docs/plan-kompetensplaner.md`.
- Kompetenskatalogen kopplad till kompetensmatrisen (v1.25, byggt): `docs/plan-kompetenskoppling.md`. Grupperingen finns i `frontend/src/utils/skills.js` (`groupByMatrix`, `groupPersonSkills`), platserna i `SkillCatalog.MatrixPlacesAsync`.
- Livscykel från endoflife.date och Se över värden (v1.24, byggt): `docs/plan-endoflife-date.md`. Tolkningen finns i `Services/EndOfLife.cs` och `Services/OptionReview.cs`, och samma i `frontend/src/utils/endoflife.js`.
- Inloggning med SSO via OpenID Connect (v1.26, byggt): `docs/plan-sso-oidc.md`. Kopplingen till konton finns i `Services/Sso.cs`, flödet i `Services/SsoLogin.cs`. Hemligheten läses som fil från `/run/secrets` och får aldrig hamna i Git eller loggen.
- Medarbetarsamtal med funktionschef och säkerhetslarm på Översikt (v1.28, byggt): `docs/plan-medarbetarsamtal.md`. Sex skyddslager: bara medarbetaren och chefen når ett samtal (alla andra får 404 och ett larm), innehållet krypteras med nyckeln i `/run/secrets/samtal-nyckel`, och samtalen skrivs aldrig i `db.Log(...)` utan i samtalets egen hashkedjade logg. Säkerhetslarm (`Services/SecurityAlerts.cs`) får aldrig gå att ändra eller ta bort.
- Drift (se README): servern kör `deploy/compose.yaml` med färdig image från ghcr.io. Uppdatering = `pull`, `stop`, `run --rm backup`, `up -d`. Håll det så enkelt – inga egna driftskript eller extra driftfunktioner i appen. Migreringar ska vara bakåtkompatibla (lägg till, ta inte bort), så att man kan gå tillbaka till förra versionen.
- Lathund i PDF om kompetenser, kompetensmatrisen, kompetensplaner och roller: `docs/lathund/` (se README där). Bygg om den när de vyerna ändras.
- Planerad frånvaro med godkännande, notiser och frånvarovyer på Översikt (v1.33, byggt): `docs/plan-franvaro.md`. Logiken i `Services/Absences.cs`, svenska helgdagar i `Services/Holidays.cs` och `frontend/src/utils/holidays.js`. Andra än personen, godkännarna, planerare och admin ser bara Ledig, aldrig typen.
- Avvikande arbetsdagar, alltså klämdagar och förkortade arbetsdagar som admin lägger in år för år (v1.35, byggt): `docs/plan-klamdagar.md`. Kalendern finns i `Services/WorkCalendar.cs` och samma regler i `frontend/src/utils/holidays.js`. Kapaciteten använder det lägsta av månadsfaktorn och de kända dagarna, så att inget dras av två gånger.
- Kompetensbehov på uppdrag och matchning i Tilldela (v1.37, byggt; fas 2 Efterfrågat i uppdrag planerad i en senare version, eftersom v1.38 blev info från chefen): `docs/plan-kompetensbehov.md`. Bygger på önskemålsmatchningen i `Services/Wishes.cs` och `frontend/src/utils/wishes.js`. Nivåerna i kompetensplanerna är privata och används inte i matchningen.
- Info från funktionschefen överst på Översikt, med nivå, period, team, bilder och Jag har läst (v1.38, byggt): `docs/plan-info-fran-chefen.md`. Logiken i `Services/ManagerNotes.cs` och `Endpoints/ManagerNoteEndpoints.cs`, gränssnittet i `components/ManagerNote*.vue` och `utils/managerNotes.js`. Mottagarna styrs av chefen på personsidan (`Resource.ManagerUserId`). Bilder sparas i appen och får bara vara chefens egna uppladdade (`RichText.Sanitize(..., allowImages: true)`). Bekräftelser loggas inte i `db.Log(...)`.
- Anpassad Översikt (v1.40, byggt): var och en väljer team, vilka rutor som syns och ordningen. Logiken i `frontend/src/utils/overview.js`, valen sparas som visningsval (`oversikt.rutor`, `oversikt.team`). Teamledaren (`Team.LeadUserId`) ser sitt team från början. Det som kräver handling (info från chefen, säkerhetslarm, Dina uppgifter, Att hantera) ligger alltid överst och går inte att dölja. Ny ruta på Översikt: lägg till den i `OVERVIEW_SECTIONS`. Teamsidans upplägg (spalter, ordning, egna rutor) bestäms av teamledaren för alla: `Services/TeamLayout.cs` och `frontend/src/utils/teamLayout.js` (samma regler), sparas i `Team.PageLayout`. Teamledaren redigerar teamsidan (`PageEndpoints.CanEditTeamPageAsync`) men inte namn, teamledare eller adress. Dolda Applikationer och Teknik lämnas inte ut av servern.
- Checklistor när någon börjar eller slutar (v1.39, byggt): `docs/plan-onboarding.md`. Logiken i `Services/Onboarding.cs` och `Services/Handovers.cs`, gränssnittet i `components/Checklist*.vue` och `utils/checklists.js`. En Slutar som inte är berättad för teamet får aldrig synas för andra än personen, chefen, planerare och admin, varken i API:et eller i ändringsloggen. Ansvarig är en roll som räknas om till person när listan läses.
- Borta i dag och rutan Frånvaro i dag överst på Översikt (v1.41, byggt): `docs/plan-franvaro-idag.md`. Logiken i `Services/DayAbsences.cs` och `Endpoints/DayAbsenceEndpoints.cs`, gränssnittet i `components/AbsenceToday.vue`, `DayAbsenceDialog.vue` och `utils/absenceToday.js`. Ingen orsak sparas. Alla inloggade ser bara dagens anmälningar, tidigare lämnas aldrig ut. Raderna i ändringsloggen syns bara för personen, chefen och admin, och allt gallras 30 dagar efter återkomsten.
