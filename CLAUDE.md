# CLAUDE.md

Resurs & Kapacitet: resurs- och kapacitetsplanering. Backend .NET 10 (minimal API, EF Core SQLite), frontend Vue 3 + Vite (JavaScript).
UI-text och kodkommentarer skrivs på svenska.

## Kommandon

- Backend-tester: `dotnet test backend/ResursKapacitet.slnx`
- Kör API med demodata: `cd backend/src/ResursKapacitet.Api && SEED_DEMO=true ASPNETCORE_URLS=http://localhost:5080 dotnet run`
- Frontend: `cd frontend && npm install && npm run dev` (proxar `/api` till :5080), tester `npm test`, bygg `npm run build`
- Ny migrering: `cd backend/src/ResursKapacitet.Api && dotnet ef migrations add <Namn> -o Data/Migrations`
- Container (bara för utveckling – CI bygger och publicerar till ghcr.io): `podman build --format docker -t resurs-kapacitet .`
- Driftskriptet: `shellcheck deploy/rk deploy/tests/rk-test.sh && deploy/tests/rk-test.sh`

## Konventioner

- När en ändring är klar: committa, pusha och skapa alltid en pull request mot `main` (följ `.github/pull_request_template.md`), så att den kan testas i PR-miljön.
- Alla ändringar som ska synas för användare: ny post överst i `backend/src/ResursKapacitet.Api/ReleaseNotes.json` (höj versionen).
- Varje skrivande endpoint loggar en läsbar rad i ändringsloggen via `db.Log(...)`.
- Roller: policy `Planner` (Planerare + Admin) och `Admin`. Läs-API:er är öppna om inte inställningen "Kräv inloggning" är på.
- Timmar är heltal. Kapacitet räknas i `Services/CapacityCalculator.cs`; motsvarande nivålogik i `frontend/src/utils/calc.js`.
- Designtokens i `frontend/src/styles/tokens.css` – använd variabler, inga hårdkodade färger. Mjuka övergångar via `components/Expander.vue`.
- Experter finns som agenter i `.claude/agents/` (resursplanerare, ux-designer).
- Drift och datasäkerhet (se `docs/drift.md`): inget får skriva över data utan en kopia först. Säkerhetskopior och återställning går genom `Services/BackupService.cs` (CLI: `--backup/--verify/--restore`), och servern sköts med `deploy/rk`. Ändringar i `rk` ska testas i `deploy/tests/rk-test.sh`. Vid tillbakarullning återställer `rk` databasen från kopian som togs före uppgraderingen, och en äldre version vägrar starta mot ett nyare schema.
