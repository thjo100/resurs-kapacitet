# Resurs & Kapacitet

Resurs- och kapacitetsplanering för systemutvecklare i team. Verktyget ersätter Excel-arket
*Resurs | Tillhörighet | Uppdrag | Förvaltningsobjekt/Projekt | JAN–DEC*. Det har samma snabba Excel-känsla, men också
beläggning, backlogg med drag-n-drop, sammanställningar, ändringslogg och admin.

- **Backend:** .NET 10 (ASP.NET Core minimal API), EF Core och SQLite.
- **Frontend:** Vue 3 och Vite, i JavaScript.
- **Leverans:** färdiga container-images på `ghcr.io/thjo100/resurs-kapacitet`, byggda i GitHub Actions. Det finns en variant för Podman som root och en för rootless Podman.
- **Drift:** en systemd-tjänst med Podman. Det är en enda fil, [`deploy/resurs-kapacitet.container`](deploy/resurs-kapacitet.container), och uppdatering sker med Podmans inbyggda `podman auto-update`.

> **Är appen redan i drift med riktig data?** Följ [Uppgradera produktionen – steg för steg](#uppgradera-produktionen--steg-för-steg).

## Uppgradera produktionen – steg för steg

Det här avsnittet är skrivet för teknikern. Det gäller servern där appen installerades första gången med `docker build`
och `docker-compose up`, och där det nu finns riktig verksamhetsdata. Allt körs på servern med `sudo` och tar ungefär
15 minuter.

**Därför skrivs datan inte över:**

- All data ligger i en **volym** på servern, troligen `deploy_resurs-data`. Volymen är skild från programmet.
- Stegen byter bara ut programmet. Inget steg tar bort volymen.
- Du tar två egna kopior i steg 1. Appen tar dessutom själv en kopia före varje databasändring och varje natt.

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

Kontrollera kopian. Listan ska innehålla `./resurs.db`:

```bash
sudo tar tzf /root/resurs-data-kopia.tgz
```

Appen är nu nere tills steg 3 är klart, vilket tar några minuter.

### Steg 2 – Ta bort den gamla containern (volymen finns kvar)

Gå till katalogen där du körde `docker-compose up` och kör samma kommando, fast med `down`. Använd **utan** `-v`, så finns
volymen kvar:

```bash
sudo docker-compose down
```

Fungerar inte det kan du ta bort containern direkt. Även här ska det vara utan `-v`:

```bash
sudo podman rm deploy_app_1
```

Kontrollera att appens container är borta men att volymen finns kvar:

```bash
sudo podman ps -a
```

```bash
sudo podman volume ls
```

### Steg 3 – Installera tjänsten

Skapa katalogerna för tjänstefilen och för de nattliga säkerhetskopiorna:

```bash
sudo mkdir -p /etc/containers/systemd /var/lib/resurs-kapacitet/backups
```

Hämta tjänstefilen:

```bash
sudo curl -fsSLo /etc/containers/systemd/resurs-kapacitet.container https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/resurs-kapacitet.container
```

Filen använder volymen `deploy_resurs-data`. Heter er volym något annat, ändra raden `Volume=deploy_resurs-data:...`
(till exempel med `sudo nano /etc/containers/systemd/resurs-kapacitet.container`).

Starta tjänsten. Första starten hämtar den nya versionen, vilket tar någon minut:

```bash
sudo systemctl daemon-reload
```

```bash
sudo systemctl start resurs-kapacitet
```

Tjänsten startar sedan automatiskt när servern startas om.

### Steg 4 – Kontrollera

1. Kontrollera att tjänsten kör. Det ska stå `active (running)`:

   ```bash
   sudo systemctl status resurs-kapacitet
   ```

2. Öppna appen som vanligt och kontrollera att er data finns kvar, till exempel resurserna och planeringen.
3. Gå till *Admin → Säkerhetskopior* och klicka på *Ta säkerhetskopia nu*. Kopian ska då synas på servern:

   ```bash
   sudo ls /var/lib/resurs-kapacitet/backups
   ```

### Steg 5 – Byt standardlösenord

Den första installationen startades med demodata påslagen. Därför kan kontona `admin`/`admin` och `planerare`/`planerare`
finnas kvar. Varnar *Admin → Säkerhetskopior* för något konto, byt dess lösenord under *Admin → Användare*. Används
`planerare` inte, kan du inaktivera det i stället.

### Om något ser annorlunda ut eller går fel

- **Visar `sudo podman volume ls` ingen volym som slutar på `resurs-data`?** Sluta där, för inget har ändrats ännu.
  Kör `podman volume ls` utan sudo, eller `docker volume ls`. Installationen kan ha gjorts med en annan användare eller
  med Docker.
- **Startar inte tjänsten?** Visa loggen med `sudo journalctl -u resurs-kapacitet -n 100`.
- **Behöver datan återställas** till hur den var innan du började? Se [Återställa en kopia](#återställa-en-kopia) och
  använd kopian från steg 1.

## Uppdatera till en ny version

Uppdateringar görs manuellt. Se först om det finns en ny version. Står det `pending` i kolumnen UPDATED finns det en:

```bash
sudo podman auto-update --dry-run
```

Uppdatera:

```bash
sudo podman auto-update
```

Podman hämtar den nya versionen och startar om tjänsten. Startar den nya versionen inte går Podman automatiskt tillbaka
till den förra. Ändrar den nya versionen databasen tar appen först en kopia av den. Vad som är nytt syns under *Nyheter*
i appen.

## Säkerhetskopior

- Appen tar en kopia av databasen **varje natt kl 02:00** till `/var/lib/resurs-kapacitet/backups`. Kopiorna sparas
  14 dagar, 8 veckor och 12 månader bakåt. Varje kopia kontrolleras så att den inte är trasig.
- Appen tar också en kopia **före varje databasändring** vid uppdatering.
- Under *Admin → Säkerhetskopior* syns alla kopior. Där kan du ladda ner en kopia eller ta en ny direkt. Där varnar appen
  också om nattkopian uteblir eller om något konto har kvar standardlösenordet.
- Ta med `/var/lib/resurs-kapacitet/backups` i serverns vanliga backup, så finns kopiorna även utanför servern.

### Återställa en kopia

Stoppa tjänsten:

```bash
sudo systemctl stop resurs-kapacitet
```

Ta reda på var volymen ligger. Kör resten av kommandona i samma terminalfönster:

```bash
MP=$(sudo podman volume inspect deploy_resurs-data --format '{{.Mountpoint}}')
```

Spara nuläget först, så att inget går förlorat:

```bash
sudo tar czf /root/fore-aterstallning.tgz -C "$MP" .
```

Lägg tillbaka kopian. Byt `<fil>` mot namnet på kopian:

```bash
sudo rm -f "$MP/resurs.db-wal" "$MP/resurs.db-shm"
```

```bash
sudo cp /var/lib/resurs-kapacitet/backups/<fil>.db "$MP/resurs.db"
```

Är kopian en `.tgz`, till exempel den från steg 1, packar du upp den i stället för att köra `cp`:

```bash
sudo tar xzf /root/resurs-data-kopia.tgz -C "$MP"
```

Starta tjänsten igen:

```bash
sudo systemctl start resurs-kapacitet
```

## Gör aldrig

- `docker-compose down -v`, `podman rm -v`, `podman volume rm`, `podman volume prune` eller `podman system prune --volumes`.
  Alla de kan radera databasen.
- Starta den gamla installationen med `docker-compose up` när tjänsten kör.
- Bygga images på servern (`docker build`/`podman build`). Använd de färdiga från ghcr.io.

## Felsökning

| Symptom | Åtgärd |
|---|---|
| Loggen: `får inte skriva i …/resurs.db` eller `attempt to write a readonly database` | Databasfilen ägs av fel användare, till exempel för att den kopierats in som root. Tjänstefilen rättar det själv vid start (`:U` på volymen). Kör du appen på annat sätt, ge datan till appens användare: `sudo podman run --rm --user 0 --entrypoint chown -v deploy_resurs-data:/data ghcr.io/thjo100/resurs-kapacitet:latest -R 1654:1654 /data` |
| Tjänsten startar inte | `sudo journalctl -u resurs-kapacitet -n 100` |
| `Unit resurs-kapacitet.service not found` | Podman är för gammal för tjänstefilen (kräver 4.4 eller senare, se `podman --version`), eller så saknas `sudo systemctl daemon-reload`. |
| Port 8080 är upptagen | Den gamla containern kör fortfarande. Kontrollera med `sudo podman ps -a` och `sudo podman pod ls`, och ta bort den (steg 2). |
| Appen startar men är tom | Tjänsten använder fel volym. Stoppa tjänsten och rätta raden `Volume=` i tjänstefilen till den volym som har datan (`sudo podman volume ls`). Datan finns kvar i den gamla volymen. |

## Prova på en minut

```bash
podman run --rm -p 8080:8080 -e SEED_DEMO=true ghcr.io/thjo100/resurs-kapacitet:latest
```

Öppna http://localhost:8080 och logga in med `admin`/`admin` eller `planerare`/`planerare` (demodata). Datan försvinner när
containern stoppas. Det går också att köra helt utan server, se [Demoläge](#demoläge-utan-server).

## Ny installation

På en server utan tidigare data gör du steg 3 ovan (Installera tjänsten). Volymen skapas då automatiskt. Logga in med
`admin`/`admin` och byt lösenord direkt.

| Variant | Image-taggar | När |
|---|---|---|
| standard | `:latest`, `:1.5.1`, `:1.5`, `:1` | Podman som root (och Docker). Appen kör som en vanlig användare (uid 1654) i containern. |
| rootless | samma med suffixet `-rootless`, t.ex. `:latest-rootless` | Rootless Podman. Appen kör som root i containern, vilket är din egen användare på servern. Backupfilerna ägs då av dig. |

För rootless Podman lägger du tjänstefilen i `~/.config/containers/systemd/`. Byt `Image=` till `:latest-rootless` och
backupkatalogen till en katalog i din hemkatalog. Använd sedan `systemctl --user` och `podman` utan `sudo`. Kör
`sudo loginctl enable-linger $USER` så att tjänsten kör även när du inte är inloggad.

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

### Miljövariabler

| Variabel | Standard | Beskrivning |
|---|---|---|
| `DATA_DIR` | `/data` | SQLite-databas och nycklar. Montera som volym. |
| `BACKUP_DIR` | `<DATA_DIR>/backups` | Säkerhetskopior. Tjänstefilen monterar `/var/lib/resurs-kapacitet/backups` som `/backups` och sätter `BACKUP_DIR=/backups`. |
| `BACKUP_TIME` | `02:00` | När den nattliga kopian tas (lokal tid). |
| `BACKUP_KEEP_DAILY` / `_WEEKLY` / `_MONTHLY` | `14` / `8` / `12` | Hur många dagar, veckor och månader bakåt nattliga kopior sparas. |
| `BACKUP_ENABLED` | `true` | `false` stänger av nattliga kopior. |
| `ADMIN_PASSWORD` | – | Lösenord för det första admin-kontot. |
| `SEED_DEMO` | `false` | Skapa demodata om databasen är tom. Använd inte i produktion. |
| `SEED_FILE` | – | JSON-fil med egen data som läses in när databasen är tom, se [docs/egen-data.md](docs/egen-data.md). |
| `APP_ENV_LABEL` | – | Etikett i topbaren, t.ex. `PR #12` eller `Test`. |
| `TZ` | `Europe/Stockholm` | Tidszon. |

Variabler läggs till som `Environment=NAMN=värde` i tjänstefilen, följt av `sudo systemctl daemon-reload` och
`sudo systemctl restart resurs-kapacitet`.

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

Skriv migreringar så att den förra versionen fortfarande fungerar mot den nya databasen. Lägg till exempel till nya
kolumner med standardvärden i stället för att ta bort eller byta namn. Om en uppdatering rullas tillbaka går Podman
nämligen tillbaka till den förra versionen av programmet, men databasen ligger kvar som den är.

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

Flödet: **PR → bygge och test → image `:pr-<nr>` → PR-miljö med egen adress → granska → merge → images på ghcr.io.**
Servern uppdateras sedan manuellt med `podman auto-update` (se [Uppdatera till en ny version](#uppdatera-till-en-ny-version)).

| Händelse | Vad händer |
|---|---|
| Pull request | Bygge och test av frontend och backend, kontroll av migreringar, röktest av båda image-varianterna och ett uppgraderingstest från föregående `:latest`. Imagen pushas som `:pr-<nr>` och PR-miljön startas på `http://<PREVIEW_HOST>:<9000+nr>` med demodata. En kommentar i PR:en får adressen. |
| Ny push i PR:en | PR-miljön uppdateras. Data i miljön ligger kvar mellan pusharna. |
| PR stängs eller mergas | PR-miljön tas bort, och PR-images raderas från ghcr.io. |
| Merge till main | Images pushas som `:latest`, `:main` och `:sha-xxxxxxx`, i båda varianterna. Vid en ny version i release notes pushas dessutom `:X.Y.Z`, `:X.Y` och `:X`, och de skrivs aldrig över. En tagg `v<version>` och en GitHub Release skapas. |

### Engångskonfiguration i GitHub

1. **ghcr.io.** Inga secrets behövs, eftersom CI loggar in med `GITHUB_TOKEN`. Paketet är publikt, så servern hämtar utan inloggning.
   Ge repot rollen **Admin** under *Packages → resurs-kapacitet → Package settings → Manage Actions access*, så att PR-images kan raderas.
2. **Self-hosted runner på intranätet** (bara för PR-miljöer).
   - Installera en GitHub Actions-runner på en Linux-server med Podman och ge den etiketten `podman`. Se *Settings → Actions → Runners*.
   - Variabler:
     - `PREVIEW_HOST`: serverns namn, t.ex. `resurs-test.intranet.local`. Variabeln aktiverar PR-miljöerna.
     - `PREVIEW_BASE_PORT`: valfri, standard `9000`.
     - `PREVIEW_URL_TEMPLATE`: valfri, t.ex. `https://pr-{pr}.resurs.intranet.local`.
3. **Skydda main.**
   - Kräv pull request.
   - Kräv att statuskontrollerna **Bygg & test** och **Container-image** är gröna.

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
deploy/                          resurs-kapacitet.container (systemd-tjänsten) och compose.yaml (test)
docs/                            Funktions- och designspecifikation, lokal körning, egen data
scripts/local.ps1                Lokal körning på Windows
.github/workflows/               CI/CD (ci.yml, pr-cleanup.yml)
.claude/agents/                  Expertagenter: resursplanerare och ux-designer
Containerfile                    Multi-stage build (Node → .NET SDK → ASP.NET runtime), varianterna standard och rootless
```
