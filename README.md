# Resurs & Kapacitet

Resurs- och kapacitetsplanering för systemutvecklare i team. Verktyget ersätter Excel-arket
*Resurs | Tillhörighet | Uppdrag | Förvaltningsobjekt/Projekt | JAN–DEC*. Det har samma snabba Excel-känsla, men också
beläggning, backlogg med drag-n-drop, sammanställningar, ändringslogg och admin.

- **Backend:** .NET 10 (ASP.NET Core minimal API), EF Core och SQLite.
- **Frontend:** Vue 3 och Vite, i JavaScript.
- **Leverans:** färdiga container-images på `ghcr.io/thjo100/resurs-kapacitet`, byggda i GitHub Actions. Det finns en variant för Podman som root och en för rootless Podman.
- **Drift:** skriptet [`deploy/rk`](deploy/rk) installerar appen som en systemd-tjänst. Det tar nattliga säkerhetskopior och uppgraderar säkert, med automatisk tillbakarullning. Se [docs/drift.md](docs/drift.md).

> **Är appen redan i drift med riktig data?** Följ [Uppgradera produktionen – steg för steg](#uppgradera-produktionen--steg-för-steg).
> Stegen byter bara ut programmet. Datan ligger kvar där den är, och den kopieras flera gånger innan något ändras.

## Uppgradera produktionen – steg för steg

Det här avsnittet är skrivet för teknikern. Det gäller servern där appen installerades första gången med `docker build`
och `docker-compose up`, och där det nu finns riktig verksamhetsdata.

**Därför skrivs datan inte över:**

- All data ligger i en **volym** på servern, troligen `deploy_resurs-data`. Det gäller resurser, planering, uppdrag och
  användare. Volymen är skild från programmet.
- En uppgradering byter bara programmet. Inget av stegen nedan tar bort eller tömmer volymen.
- Innan något ändras finns tre kopior av datan:
  - den du laddar ner i steg 1;
  - den du tar på servern i steg 1;
  - den som `rk` tar automatiskt i steg 3.
- Går en uppgradering fel går `rk` automatiskt tillbaka till förra versionen och förra datan.

Allt körs på servern som en användare med `sudo`. Det tar ungefär 15 minuter.

### Steg 1 – Spara egna kopior (innan något annat)

**a) Ladda ner databasen via appen.**

1. Logga in som admin.
2. Gå till *Admin → Import & export → Säkerhetskopia av databasen*.
3. Spara filen på ett säkert ställe utanför servern.

**b) Kopiera hela datavolymen på servern.** Visa volymerna och leta upp den som slutar på `resurs-data`:

```bash
sudo podman volume ls
```

Visa containrarna och anteckna namnet på appens container, under NAMES (t.ex. `deploy_app_1`):

```bash
sudo podman ps -a
```

Kommandona nedan använder namnen `deploy_resurs-data` och `deploy_app_1`. Byt ut dem om era namn är andra.
Stoppa appen en kort stund, så att kopian blir hel:

```bash
sudo podman stop deploy_app_1
```

```bash
sudo tar czf /root/resurs-data-kopia.tgz -C "$(sudo podman volume inspect deploy_resurs-data --format '{{.Mountpoint}}')" .
```

```bash
sudo podman start deploy_app_1
```

Kontrollera kopian. Listan ska innehålla `./resurs.db`:

```bash
sudo tar tzf /root/resurs-data-kopia.tgz
```

### Steg 2 – Installera rk

```bash
sudo curl -fsSLo /usr/local/sbin/rk https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/rk
```

```bash
sudo chmod 0755 /usr/local/sbin/rk
```

### Steg 3 – Låt rk ta över installationen

```bash
sudo rk adopt
```

`rk` visar volymerna som innehåller en databas. Kontrollera att `deploy_resurs-data` finns med och att datumet efter
*ändrad* stämmer med när appen senast användes. Skriv sedan `JA`.

Därefter gör `rk` det här av sig själv:

1. Den gamla containern stoppas.
2. En full kopia av volymen sparas i `/var/lib/resurs-kapacitet/backups`.
3. Den gamla containern tas bort. **Volymen och datan rörs inte.**
4. Samma version som förut startas som en tjänst, som startar automatiskt när servern startar om.
5. Appen uppgraderas till senaste versionen. Först tas en kopia av databasen. Svarar den nya versionen inte, går `rk`
   automatiskt tillbaka till förra versionen och förra datan.

Det är klart när det står `==> Klart! Version … körs.`

### Steg 4 – Kontrollera

1. Öppna appen som vanligt och kontrollera att er data finns kvar, till exempel resurserna och planeringen.
2. Visa status. Kontrollera att *Svarar* visar `ja`:

   ```bash
   sudo rk status
   ```

3. Gå till *Admin → Säkerhetskopior* i appen och läs eventuella varningar.

### Steg 5 – Byt standardlösenord

Den första installationen startades med demodata påslagen. Därför kan kontona `admin`/`admin` och `planerare`/`planerare`
finnas kvar. Varnar *Admin → Säkerhetskopior* för något konto, byt dess lösenord under *Admin → Användare*. Används
`planerare` inte, kan du inaktivera det i stället.

### Framöver

- **Uppdatera till en ny version:**

  ```bash
  sudo rk upgrade
  ```

  Det kan också ske automatiskt från GitHub, se [docs/drift.md](docs/drift.md#automatisk-driftsättning-från-ci).
- **Säkerhetskopior:** appen tar en kopia varje natt kl 02:00 till `/var/lib/resurs-kapacitet/backups`. Ta med den
  katalogen i serverns vanliga backup.
- **Gå tillbaka efter en uppgradering:** `sudo rk rollback`.

### Gör aldrig

- Starta den gamla installationen igen med `docker-compose up` eller `podman-compose up`.
- Köra `down -v`, `podman volume rm`, `podman volume prune` eller `podman system prune --volumes`. Alla de raderar datan.
- Köra `rk install` på den här servern. Använd `rk adopt`. (`rk install` vägrar ändå när det redan finns data i en annan volym.)

### Om något ser annorlunda ut eller går fel

- **Visar `sudo podman volume ls` ingen volym som slutar på `resurs-data`?** Sluta där, för inget har ändrats ännu.
  Kör `podman volume ls` utan sudo, eller `docker volume ls`. Installationen kan ha gjorts med en annan användare eller
  med Docker.
- **Avbryter `rk` med ett felmeddelande?** Ingen data har raderats. Läs meddelandet och kör `sudo rk status`.
- **Behöver datan återställas** till hur den var innan du började? Använd kopian från steg 1:

  ```bash
  sudo rk restore /root/resurs-data-kopia.tgz
  ```

Mer om drift, säkerhetskopior och felsökning finns i [docs/drift.md](docs/drift.md).

## Prova på en minut

```bash
podman run --rm -p 8080:8080 -e SEED_DEMO=true ghcr.io/thjo100/resurs-kapacitet:latest
```

Öppna http://localhost:8080 och logga in med `admin`/`admin` eller `planerare`/`planerare` (demodata). Datan försvinner när
containern stoppas. Det går också att köra helt utan server, se [Demoläge](#demoläge-utan-server).

## Funktioner

- **Planering som i Excel.** Varje resurs kan fällas ut till uppdragsrader med timmar per månad.
  - Du navigerar med Tab, Enter och piltangenterna och kan klistra in block direkt från Excel.
  - Ctrl+Enter fyller till höger. Ctrl+Z ångrar och Ctrl+Y gör om.
  - Ändringar sparas automatiskt.
- **Kvar att fördela.** Visar estimat, fördelat och kvar för vald rad, och resursens lediga tid i månaden.
- **Beläggning** per resurs, team och månad, med färgnivåer. Du kan växla mellan timmar, procent och ledig tid.
- **Backlogg.** Prioritera genom att dra korten. Dra ett uppdrag till en resurs för att tilldela det. Timmarna fördelas efter ledig tid, jämnt eller efter kapacitet.
- **Översikt.** Nyckeltal, diagram, en heatmap per team, varningar och de senaste ändringarna.
- **Uppdragssammanställning** per förvaltningsobjekt/projekt.
- **Ändringslogg.** Visar vem som ändrade vad och när. Den är sökbar, och ändringar från andra syns direkt.
- **Frånvaro och semester** per resurs och månad, månadsfaktorer (t.ex. juli 25 %) och ett planeringstak.
- **Admin.** Resurser, team, objekt, uppdrag, användare och inställningar.
  - Import och export (Excel och JSON).
  - Kopiera ett års plan till ett annat år.
  - Säkerhetskopior: status, varningar, ta en kopia nu och nedladdning.
- **Nyheter.** Release notes visas i appen, och efter en uppgradering visas "Nytt i version X".
- **Mobil och tema.** Responsiv, med ljust och mörkt tema.

Mer i [docs/funktionsspec.md](docs/funktionsspec.md) och [docs/designspec.md](docs/designspec.md).

## Driftsättning

Produktionen körs med **Podman och systemd** (Quadlet). Allt sköts med skriptet `rk`:

```bash
sudo curl -fsSLo /usr/local/sbin/rk https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/rk
```

```bash
sudo chmod 0755 /usr/local/sbin/rk
```

Ny installation på en server utan tidigare data:

```bash
sudo rk install
```

Finns appen redan i drift? Följ [Uppgradera produktionen – steg för steg](#uppgradera-produktionen--steg-för-steg) (`rk adopt`).

| Variant | Image-taggar | När |
|---|---|---|
| standard | `:latest`, `:1.5.0`, `:1.5`, `:1`, `:sha-abc1234` | Podman som root (och Docker). Appen kör som en vanlig användare (uid 1654) i containern. |
| rootless | samma med suffixet `-rootless`, t.ex. `:latest-rootless` | Rootless Podman. Appen kör som root i containern, vilket är din egen användare på servern. Backupfilerna ägs då av dig. Varianten vägrar starta under riktig root. |

`rk` väljer variant själv: standard när det körs med `sudo`, rootless när det körs som vanlig användare.

Allt om installation, konfiguration, uppgradering, säkerhetskopior, återställning och felsökning finns i
**[docs/drift.md](docs/drift.md)**.

## Uppgraderingar och säkerhetskopior i korthet

- **Datan ligger i en namngiven volym.** Den skiljs från imagen, så att byta image skriver aldrig över databasen.
- **Nattlig säkerhetskopia.** Appen tar en kopia varje natt kl 02:00 till en katalog på servern (`/var/lib/resurs-kapacitet/backups`).
  - Varje kopia kontrolleras med `PRAGMA integrity_check`.
  - Kopior sparas 14 dagar, 8 veckor och 12 månader bakåt.
  - Status och varningar visas under *Admin → Säkerhetskopior*.
- **Uppgradering med `rk upgrade`** sker i den här ordningen. CI kör den automatiskt efter varje merge till `main`.
  1. Den nya imagen hämtas.
  2. En kontrollerad kopia av databasen tas.
  3. Tjänsten startas om med den nya versionen.
  4. `rk` kontrollerar att appen svarar och kör rätt version.
  5. Blir den nya versionen inte frisk rullas både imagen och databasen tillbaka automatiskt. Den misslyckade databasen och loggen sparas.
- **Migreringar.** Appen tar själv en kopia före varje schemaändring.
- **Nedgradering.** En äldre version vägrar starta mot en databas som en nyare version redan har migrerat.
- **En instans åt gången.** Två instanser kan inte skriva i samma databas samtidigt.
- **Återställning.** `rk restore <fil>` sparar först den nuvarande databasen som en egen kopia.

**Gör aldrig** `compose down -v`, `podman volume rm`, `podman volume prune` eller `podman system prune --volumes` på servern.
Alla de raderar databasen. Bygg inte heller images på servern, utan använd de färdiga från ghcr.io.

## Roller och inloggning

Alla på intranätet kan **se** planeringen utan att logga in. Det kan stängas av under *Admin → Inställningar*.

| Roll | Kan |
|---|---|
| Läsare | se allt (när inloggning krävs för läsning) |
| Planerare | fördela tid, hantera backlogg och uppdrag, ange frånvaro |
| Admin | allt ovan, plus resurser, team, objekt, användare, inställningar, import och säkerhetskopior |

Inloggningen är medvetet enkel (en användartabell) eftersom appen ligger på intranätet. Säkerheten ser ut så här:

- Lösenorden lagras hashade med PBKDF2.
- Inloggningen sparas i en cookie med `HttpOnly` och `SameSite=Strict`.
- Inloggningsförsöken är begränsade till 10 per minut och IP-adress.

Första gången skapas kontot `admin`:

- Är variabeln `ADMIN_PASSWORD` satt får kontot det lösenordet.
- Annars får det lösenordet `admin`, som måste bytas vid första inloggningen.

Appen varnar i loggen och under *Admin → Säkerhetskopior* om något konto har kvar standardlösenordet. Det gäller till exempel
demokontot `planerare`, om installationen har startats med demodata.

### Miljövariabler

| Variabel | Standard | Beskrivning |
|---|---|---|
| `DATA_DIR` | `/data` | SQLite-databas och nycklar. Montera som volym. |
| `BACKUP_DIR` | `<DATA_DIR>/backups` | Säkerhetskopior. Montera en katalog på servern som `/backups` och sätt `BACKUP_DIR=/backups` (det gör `rk`). |
| `BACKUP_TIME` | `02:00` | När den nattliga kopian tas (lokal tid). |
| `BACKUP_KEEP_DAILY` / `_WEEKLY` / `_MONTHLY` | `14` / `8` / `12` | Hur många dagar, veckor och månader bakåt nattliga kopior sparas. |
| `BACKUP_ENABLED` | `true` | `false` stänger av nattliga kopior. |
| `ADMIN_PASSWORD` | – | Lösenord för det första admin-kontot. |
| `SEED_DEMO` | `false` | Skapa demodata om databasen är tom. Använd inte i produktion. |
| `SEED_FILE` | – | JSON-fil med egen data som läses in när databasen är tom, se [docs/egen-data.md](docs/egen-data.md). |
| `APP_ENV_LABEL` | – | Etikett i topbaren, t.ex. `PR #12` eller `Test`. |
| `TZ` | `Europe/Stockholm` | Tidszon. |
| `ALLOW_NEWER_SCHEMA` | `false` | Starta ändå mot en databas från en nyare version (nödläge). |
| `ALLOW_REAL_ROOT` | `false` | Låt rootless-varianten starta under riktig root (rekommenderas inte). |

## Utveckling

Krav: .NET 10 SDK och Node 22.

```bash
cd backend/src/ResursKapacitet.Api
```

```bash
SEED_DEMO=true ASPNETCORE_URLS=http://localhost:5080 dotnet run
```

Starta frontenden i en annan terminal:

```bash
cd frontend && npm install && npm run dev
```

Öppna http://localhost:5173. Med demodata finns kontona `admin`/`admin` och `planerare`/`planerare`.

Tester:

```bash
dotnet test backend/ResursKapacitet.slnx
```

```bash
cd frontend && npm test
```

```bash
deploy/tests/rk-test.sh
```

På Windows: se [docs/lokal-windows.md](docs/lokal-windows.md) och skriptet `scripts/local.ps1` (start, backup, restore, upgrade).
Egen verksamhetsdata från JSON: se [docs/egen-data.md](docs/egen-data.md).

### Demoläge (utan server)

```bash
cd frontend && npm run build:demo
```

Bygget ger `frontend/dist-demo/resurs-kapacitet-demo.html`. Det är en fristående fil med hela gränssnittet och en demo-backend i webbläsaren, och datan sparas i webbläsarens localStorage. Export och säkerhetskopior fungerar bara i den riktiga installationen.

### Databasändringar

Ändra entiteterna i `backend/src/ResursKapacitet.Api/Data` och skapa en migrering:

```bash
dotnet tool install --global dotnet-ef
```

```bash
cd backend/src/ResursKapacitet.Api && dotnet ef migrations add BeskrivandeNamn -o Data/Migrations
```

Migreringarna körs automatiskt när appen startar, och före varje schemaändring tas en kopia av databasen. CI fallerar om en
modelländring saknar migrering. CI provar också att uppgradera från föregående `:latest` mot en volym med data.

### Bygga imagen själv

Det behövs bara för utveckling. Produktionen använder de färdiga images som CI bygger.

```bash
podman build --format docker -t resurs-kapacitet .
```

```bash
podman build --format docker --build-arg VARIANT=rootless --build-arg RUN_AS=root -t resurs-kapacitet:rootless .
```

`--format docker` behövs för att `HEALTHCHECK` ska följa med i imagen.

## CI/CD och PR-miljöer

Flödet: **PR → bygge och test → image `:pr-<nr>` → PR-miljö med egen adress → granska → merge → images på ghcr.io → säker driftsättning.**

| Händelse | Vad händer |
|---|---|
| Pull request | Följande körs: bygge och test av frontend, backend och `rk`, kontroll av migreringar, röktest av båda image-varianterna och ett uppgraderingstest från föregående `:latest`. Imagen pushas som `:pr-<nr>` och PR-miljön startas på `http://<PREVIEW_HOST>:<9000+nr>` med demodata. En kommentar i PR:en får adressen. |
| Ny push i PR:en | PR-miljön uppdateras. Data i miljön ligger kvar mellan pusharna. |
| PR stängs eller mergas | PR-miljön tas bort, och PR-images raderas från ghcr.io. |
| Merge till main | Images pushas som `:latest`, `:main` och `:sha-xxxxxxx`, i båda varianterna. Vid en ny version i release notes pushas dessutom `:X.Y.Z`, `:X.Y` och `:X`, och de skrivs aldrig över. En tagg `v<version>` och en GitHub Release skapas. Produktionen uppgraderas med `rk upgrade sha-xxxxxxx` om det är aktiverat. |

### Engångskonfiguration i GitHub

1. **ghcr.io.** Inga secrets behövs, eftersom CI loggar in med `GITHUB_TOKEN`. Efter första bygget på `main` gör du två inställningar under *Packages → resurs-kapacitet → Package settings*:
   - Sätt *Change visibility* till **Public**. Repot är publikt, och då kan servern hämta utan inloggning. Ska paketet vara privat, se [docs/drift.md](docs/drift.md#privat-paket).
   - Ge repot rollen **Admin** under *Manage Actions access*. Det behövs för att PR-images ska kunna raderas.
2. **Self-hosted runner på intranätet.** Den behövs för PR-miljöer och produktion.
   - Installera en GitHub Actions-runner på en Linux-server med Podman och ge den etiketten `podman`. Se *Settings → Actions → Runners*.
   - Variabler:
     - `PREVIEW_HOST`: serverns namn, t.ex. `resurs-test.intranet.local`. Variabeln aktiverar PR-miljöerna.
     - `PREVIEW_BASE_PORT`: valfri, standard `9000`.
     - `PREVIEW_URL_TEMPLATE`: valfri, t.ex. `https://pr-{pr}.resurs.intranet.local`.
   - PR-miljöerna körs som runner-användaren i rootless Podman. De delar alltså inte lagring med produktionen.
3. **Produktion.**
   - Installera tjänsten med `sudo rk install` eller `sudo rk adopt`.
   - Ge runner-användaren rätt att köra `rk upgrade` och `rk status` via sudo, se [docs/drift.md](docs/drift.md#automatisk-driftsättning-från-ci).
   - Sätt variablerna `PRODUCTION_DEPLOY=true` och `PRODUCTION_URL` (t.ex. `http://resurs.intranet.local:8080`).
   - Skapa environmentet `production` med *Required reviewers* om varje driftsättning ska godkännas.
4. **Skydda main.**
   - Kräv pull request.
   - Kräv att statuskontrollerna **Bygg & test** och **Container-image** är gröna.

Secrets och variabler för Docker Hub (`DOCKERHUB_*`) används inte längre och kan tas bort.

### Släppa en ny version med "Nyheter"

Lägg till en ny post **överst** i `backend/src/ResursKapacitet.Api/ReleaseNotes.json`:

```json
{
  "version": "1.6.0",
  "date": "2026-12-15",
  "title": "Kortare rubrik",
  "items": [
    { "type": "new", "text": "Något nytt" },
    { "type": "improved", "text": "Något bättre" },
    { "type": "fix", "text": "Något rättat" }
  ]
}
```

Versionsnumret blir image-taggen och GitHub-releasen. Efter uppgraderingen händer följande för användarna:

- Den som har appen öppen ser en banner om att det finns en ny version.
- Vid nästa besök visas dialogen "Nytt i version 1.6.0".
- Menyn *Nyheter* får en prick.

CI varnar i PR:en om versionen inte har höjts.

## Projektstruktur

```
backend/
  src/ResursKapacitet.Api/      .NET 10 API (Program.cs, Endpoints/, Data/, Services/, ReleaseNotes.json)
  tests/ResursKapacitet.Tests/  xUnit – API-, behörighets-, backup- och beräkningstester
frontend/                        Vue 3 + Vite (src/views, src/components, src/styles, src/utils)
deploy/                          rk (driftskript), tests/ (tester för rk), Quadlet-exempel, compose, rk.env-exempel
docs/                            Drifthandbok, funktions- och designspecifikation, lokal körning
scripts/local.ps1                Lokal körning på Windows
.github/workflows/               CI/CD (ci.yml, pr-cleanup.yml)
.claude/agents/                  Expertagenter: resursplanerare och ux-designer
Containerfile                    Multi-stage build (Node → .NET SDK → ASP.NET runtime), varianterna standard och rootless
```
