# PULS

**P**lanering, **U**ppdrag, **L**ärande, **S**amtal. Tidigare Resurs & Kapacitet.

Resurs- och kapacitetsplanering för systemutvecklare i team. Verktyget ersätter Excel-arket
*Resurs | Tillhörighet | Uppdrag | Förvaltningsobjekt/Projekt | JAN–DEC*. Det har samma snabba Excel-känsla, men också
beläggning, backlogg med drag-n-drop, sammanställningar, ändringslogg och admin.

- **Backend:** .NET 10 (ASP.NET Core minimal API), EF Core och SQLite.
- **Frontend:** Vue 3 och Vite, i JavaScript.
- **Leverans:** färdiga container-images på `ghcr.io/thjo100/resurs-kapacitet`, byggda i GitHub Actions.
- **Drift:** `docker-compose` eller `podman-compose` med filen [`deploy/compose.yaml`](deploy/compose.yaml).

## Drift på servern

All data ligger i volymen `deploy_resurs-data`. Den är skild från programmet, så att byta version rör inte datan.
Ta ändå en säkerhetskopia före varje uppdatering. Det är ett enda kommando.

Kör kommandona i katalogen där `compose.yaml` ligger (`deploy` i repot), och som samma användare som när appen startades
första gången (till exempel med `sudo`). `podman-compose` fungerar likadant som `docker-compose`.

### Hämta imagen

Imagen är publik och hämtas utan inloggning:

```bash
podman pull ghcr.io/thjo100/resurs-kapacitet:latest
```

| Tagg | Innehåll |
|---|---|
| `:latest` | Senaste versionen |
| `:1.6.0`, `:1.6`, `:1` | En viss version. Alla versioner finns under *Releases* på GitHub. |
| `:latest-rootless`, `:1.6.0-rootless` … | För rootless Podman. Appen kör då som din egen användare på servern. |

### Uppdatera till en ny version

1. Hämta den nya versionen (appen kör under tiden):

   ```bash
   docker-compose pull
   ```

2. Stoppa appen:

   ```bash
   docker-compose stop
   ```

3. Ta en säkerhetskopia av all data. Den hamnar i katalogen `backups` som `resurs-<datum>.tgz`:

   ```bash
   docker-compose run --rm backup
   ```

4. Starta med den nya versionen:

   ```bash
   docker-compose up -d
   ```

Appen tar dessutom själv en kopia av databasen innan den ändrar databasens struktur.

### Första gången: byt från eget bygge till färdig image

Det här gäller servern där appen installerades med `docker build` och `docker-compose up`. Hämta den nya compose-filen,
som använder den färdiga imagen i stället för att bygga. Kör i katalogen `deploy`:

```bash
curl -fsSLo compose.yaml https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/compose.yaml
```

Kontrollera att datavolymen heter `deploy_resurs-data`:

```bash
docker volume ls
```

Heter den något annat, ändra raden `name: deploy_resurs-data` längst ner i `compose.yaml` till det namnet. Annars startar
appen med en tom databas. Datan finns ändå kvar i den gamla volymen.

Skapa katalogen för säkerhetskopior:

```bash
mkdir -p backups
```

Gör sedan stegen i [Uppdatera till en ny version](#uppdatera-till-en-ny-version). Öppna appen och kontrollera att er data
finns kvar.

Två saker till:

- Första installationen startades med demodata. Kontona `admin`/`admin` och `planerare`/`planerare` kan därför finnas
  kvar. Byt deras lösenord under *Admin → Användare*, eller inaktivera `planerare`.
- Med Podman behövs följande för att appen ska starta igen när servern startas om:

  ```bash
  sudo systemctl enable --now podman-restart.service
  ```

### Gå tillbaka till en tidigare version

Ange versionen på raden `IMAGE=` i filen `.env` bredvid `compose.yaml` och starta om. Filen kan också innehålla
SSO-inställningarna, så skriv inte över den (använd `>>` eller en editor):

```bash
echo "IMAGE=ghcr.io/thjo100/resurs-kapacitet:1.5.0" >> .env
```

```bash
docker-compose up -d
```

Behöver datan också läggas tillbaka, stoppa appen och packa upp en säkerhetskopia. Byt filnamnet mot er kopia i
`backups`:

```bash
docker-compose stop
```

```bash
docker-compose run --rm backup "rm -f /data/resurs.db-wal /data/resurs.db-shm && tar xzf /backups/resurs-20261203-101500.tgz -C /data"
```

```bash
docker-compose up -d
```

Ta bort raden `IMAGE=` i `.env` för att åter följa `:latest`.

### Inloggning med SSO (OpenID Connect)

Från v1.26 kan man logga in med sitt konto hos en OpenID Connect-leverantör. Lösenordsinloggningen finns kvar, och
admin-kontot med lösenord är reservvägen om leverantören ligger nere. Utan inställningar är SSO avstängt.

**Krav:** appen nås via `https` (reverse proxy som skickar `X-Forwarded-Proto`), och servern når leverantörens adress.

**1. Registrera appen hos leverantören** med omdirigerings-URI:n `https://<appens adress>/signin-oidc` och
utloggnings-URI:n `https://<appens adress>/signout-callback-oidc`, och scopen `openid profile email groups`. Där får du
ett Client ID och en hemlighet (Client Secret).

**2. Lägg hemligheten i en fil på servern**, i katalogen med `compose.yaml`. Kommandot frågar efter hemligheten utan
att visa den, och den hamnar inte i skalets historik:

```bash
mkdir -p secrets && chmod 700 secrets
```

```bash
read -rsp "Client Secret: " S && printf '%s' "$S" > secrets/Oidc__ClientSecret && unset S && chmod 644 secrets/Oidc__ClientSecret && echo
```

Katalogen `secrets` kan bara du läsa. Filen i den måste vara läsbar för appens användare i containern, därför `644`.
Hemligheten hamnar inte i `compose.yaml`, inte i miljövariablerna och inte i säkerhetskopian (som bara packar
`/data`). Spara den också i lösenordshanteraren. Skicka den aldrig i mejl, chatt eller ärenden, och lägg den aldrig i Git.

**3. Ta bort `#`** framför raden `- ./secrets/Oidc__ClientSecret:/run/secrets/Oidc__ClientSecret:ro,Z` under
`volumes:` i `compose.yaml`. Har du en äldre
`compose.yaml`, hämta den nya (se *Första gången*) eller lägg till raden och `Oidc__`-raderna under `environment:` för hand.

**4. Lägg inställningarna i `.env`** bredvid `compose.yaml` (de är inte hemliga). Exempel:

```bash
cat >> .env <<'SLUT'
OIDC_AUTHORITY=https://gottsnack.systemutveckling-labb.lansstyrelsen.se/api/oidc
OIDC_CLIENT_ID=<ert client id>
OIDC_BUTTON_TEXT=Logga in med jobbkontot
OIDC_GROUP_ADMIN=resurs-admin
OIDC_GROUP_PLANERARE=resurs-planerare
OIDC_GROUP_TEAMMEDLEM=resurs-team
OIDC_GROUP_LASARE=resurs-lasare
SLUT
```

`OIDC_AUTHORITY` är discovery-adressen utan `/.well-known/openid-configuration`.

**5. Starta om** med `docker-compose up -d`. Loggen (`docker-compose logs --tail 20 app`) visar *Inloggning med SSO är
på*. Under *Admin → Inställningar → Inloggning med SSO* syns inställningarna, omdirigerings-URI:n och om hemligheten
är satt (aldrig själva hemligheten).

| Variabel i `.env` | Beskrivning |
|---|---|
| `OIDC_AUTHORITY` | Leverantörens adress. Tom = SSO avstängt. |
| `OIDC_CLIENT_ID` | Client ID. |
| `OIDC_BUTTON_TEXT` | Texten på knappen. Standard: *Logga in med SSO*. |
| `OIDC_PUBLIC_URL` | Appens adress, t.ex. `https://resurs.example.se`, om omdirigerings-URI:n blir fel bakom proxyn. |
| `OIDC_SIGN_OUT_AT_PROVIDER` | `true` (standard): Logga ut loggar ut även hos leverantören. |
| `OIDC_GROUP_ADMIN`, `OIDC_GROUP_PLANERARE`, `OIDC_GROUP_TEAMMEDLEM` | Gruppen (i claimen `groups`) som ger rollen. |
| `OIDC_GROUP_LASARE` | Gruppen som ger Läsare. Tom = alla som kan logga in hos leverantören får Läsare. |
| `OIDC_GROUP_UTBILDNINGSSAMORDNARE` | Valfri. Gruppen som ger tilläggsrollen. |

**Konton och roller:**

- Första gången någon loggar in med SSO kopplas inloggningen till ett befintligt konto vars användarnamn är samma som
  personens verifierade e-post hos leverantören. Annars skapas ett nytt konto.
- Ett nytt konto får rollen från grupperna (den högsta gäller). Är personen inte med i någon av grupperna kommer den
  inte in. Sedan styrs rollen i appen under *Admin → Användare*, som för andra konton. Grupperna läses inte om.
- Fick någon ett nytt konto fast det fanns ett gammalt: öppna det gamla under *Admin → Användare* och välj
  *Koppla ihop med ett SSO-konto*. Det gamla kontot behåller roll, historik och personsida, och det nya blir inaktivt.
- Den som slutar ska inaktiveras i appen. Det gäller direkt.

**Intern rot-CA.** Har leverantören ett certifikat från en intern CA (loggen visar *UntrustedRoot* när appen hämtar
`.well-known/openid-configuration`) behöver containern lita på den. Certifikatkontrollen ska inte stängas av. Gör så här
i katalogen med `compose.yaml`:

1. Litar servern själv på leverantören (kommandot skriver `OK`), kopiera serverns certifikatfil. Annars: hämta rot-CA:n
   som PEM-fil från IT och lägg den sist i filen.

   ```bash
   curl -sS -o /dev/null https://<leverantörens adress>/.well-known/openid-configuration && echo OK
   ```

   ```bash
   mkdir -p certs && cp /etc/pki/tls/certs/ca-bundle.crt certs/ca-bundle.crt
   ```

   ```bash
   mkdir -p certs && cat /etc/pki/tls/certs/ca-bundle.crt intern-rot-ca.pem > certs/ca-bundle.crt
   ```

   (`/etc/pki/tls/certs/ca-bundle.crt` på RHEL, `/etc/ssl/certs/ca-certificates.crt` på Debian och Ubuntu.)

2. Ta bort `#` framför `SSL_CERT_FILE: /certs/ca-bundle.crt` under `environment:` och framför
   `- ./certs/ca-bundle.crt:/certs/ca-bundle.crt:ro,Z` under `volumes:` i `compose.yaml`.
3. `docker-compose up -d --force-recreate app`.

Montera inte systemets fil direkt: `Z` skulle ändra dess SELinux-etikett. Filen är en kopia, så gör steg 1 igen om IT byter
rot-CA. Rot-certifikat är inte hemliga.

**Byta hemligheten:** skriv över filen med kommandot i steg 2 och kör `docker-compose up -d --force-recreate app`.

### Medarbetarsamtal (krypteringsnyckel)

Från v1.28 finns Medarbetarsamtal. Innehållet sparas krypterat (AES-256-GCM), och nyckeln ligger som fil på servern,
utanför databasen och säkerhetskopian. Utan nyckel är Medarbetarsamtal avstängda, och resten av appen fungerar som vanligt.

**1. Skapa nyckeln en gång**, i katalogen med `compose.yaml`:

```bash
mkdir -p secrets && chmod 700 secrets
```

```bash
openssl rand -base64 32 > secrets/samtal-nyckel && chmod 644 secrets/samtal-nyckel
```

**2. Spara nyckeln i lösenordshanteraren direkt** (`cat secrets/samtal-nyckel`). Utan nyckeln går samtalen inte att
läsa, inte heller från en säkerhetskopia. Skicka den aldrig i mejl, chatt eller ärenden, och lägg den aldrig i Git.
Byt den inte: samtal som är sparade med en nyckel går bara att läsa med samma nyckel.

**3. Ta bort `#`** framför raden `- ./secrets/samtal-nyckel:/run/secrets/samtal-nyckel:ro,Z` under `volumes:` i
`compose.yaml` (eller lägg till raden i en äldre `compose.yaml`) och kör `docker-compose up -d`. Loggen ska inte längre
visa *Medarbetarsamtal är avstängda*.

**4. Ge funktionscheferna tilläggsrollen Funktionschef** under Admin › Användare, och sätt chef på personsidorna
(Fakta › Chef, för planerare och admin). Sedan skapar en funktionschef en samtalsperiod under Medarbetarsamtal.

### Gör aldrig

- `docker-compose down -v`, `docker volume rm`, `docker volume prune` eller `docker system prune --volumes`. Det gäller
  även motsvarande `podman`-kommandon. Alla de raderar datan.
- Bygga images på servern. Använd de färdiga från ghcr.io.

### Felsökning

| Symptom | Åtgärd |
|---|---|
| Loggen visar `får inte skriva i …/resurs.db` eller `attempt to write a readonly database` | Databasfilen ägs av fel användare, till exempel för att den kopierats in som root. Rätta med `docker-compose run --rm backup "chown -R 1654:1654 /data"` och kör `docker-compose up -d`. |
| Appen startar men är tom | Den använder fel volym. Rätta `name:` i `compose.yaml` (se *Första gången*) och kör `docker-compose up -d`. |
| Appen startar inte efter omstart av servern (Podman) | `sudo systemctl enable --now podman-restart.service` |
| SSO: inloggningssidan säger att inloggningen inte gick | Läs loggen. *Correlation failed*: appen nås inte via `https`. Fel omdirigerings-URI: sätt `OIDC_PUBLIC_URL`. *invalid_client*: fel Client ID eller hemlighet. |
| Loggen visar `UntrustedRoot` eller `PartialChain` vid SSO | Leverantörens certifikat kommer från en intern CA. Se *Intern rot-CA* under *Inloggning med SSO*. |
| SSO: *Du har inte behörighet* | Personen är inte med i någon av grupperna. Loggen visar vilka grupper leverantören skickade. |
| Annat | Läs loggen med `docker-compose logs --tail 100 app`. |

Databasen kan också laddas ner från appen: *Admin → Import & export → Säkerhetskopia av databasen*.

Knappen *Hämta från endoflife.date* under *Admin → Applikationsfält* (v1.24) behöver att servern når
`https://endoflife.date` (utgående HTTPS). Gör den inte det visar appen att hämtningen inte gick, och datumen som
redan finns gäller. Inget annat i appen påverkas.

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
- **Admin.** Resurser, team, objekt, uppdrag, kontaktpersoner, användare och inställningar.
  - Kontaktpersoner med ersättare. Ersättaren visas med en ikon överallt där kontaktpersonen står.
  - Import och export (Excel och JSON).
  - Nedladdning av databasen som säkerhetskopia.
  - Kopiera ett års plan till ett annat år.
- **Nyheter.** Release notes visas i appen, och efter en uppgradering visas "Nytt i version X".
- **Mobil och tema.** Responsiv, med ljust och mörkt tema.

Mer i [docs/funktionsspec.md](docs/funktionsspec.md) och [docs/designspec.md](docs/designspec.md).

Planerat (förslag): teamsidor, personsidor, sök, applikationsregister och tidkoder, se [docs/plan-teamsidor-och-applikationer.md](docs/plan-teamsidor-och-applikationer.md).

## Roller och inloggning

Alla på intranätet kan **se** planeringen utan att logga in. Det kan stängas av under *Admin → Inställningar*.

Varje konto har en grundroll:

| Grundroll | Kan |
|---|---|
| Läsare | se allt (när inloggning krävs för läsning) |
| Teammedlem | som Läsare, och redigera sin egen personsida |
| Planerare | fördela tid, hantera backlogg och uppdrag, ange frånvaro |
| Admin | allt ovan, plus resurser, team, objekt, användare, inställningar och import |

Ett konto kan också ha tilläggsroller ovanpå grundrollen (v1.18). Den första är **Utbildningssamordnare**, som ser allas kompetensplaner och ändrar kompetensmatrisen när de delarna kommer. Admin har samma åtkomst. Roller ges under *Admin → Användare*, och en ändrad roll gäller från nästa anrop.

Inloggningen är medvetet enkel (en användartabell) eftersom appen ligger på intranätet. Säkerheten ser ut så här:

- Lösenorden lagras hashade med PBKDF2.
- Inloggningen sparas i en cookie med `HttpOnly` och `SameSite=Strict`.
- Inloggningsförsöken är begränsade till 10 per minut och IP-adress.
- Från v1.26 går det också att logga in med SSO via OpenID Connect, se *Inloggning med SSO* under *Drift på servern*.

Första gången skapas kontot `admin`:

- Är variabeln `ADMIN_PASSWORD` satt får kontot det lösenordet.
- Annars får det lösenordet `admin`, som måste bytas vid första inloggningen.

### Miljövariabler

| Variabel | Standard | Beskrivning |
|---|---|---|
| `DATA_DIR` | `/data` | Plats för SQLite-databas, nycklar och kopior före migrering. Montera som volym. |
| `ADMIN_PASSWORD` | – | Lösenord för det första admin-kontot. |
| `SEED_DEMO` | `false` | Skapa demodata om databasen är tom. Använd inte i produktion. |
| `SEED_FILE` | – | JSON-fil med egen data som läses in när databasen är tom, se [docs/egen-data.md](docs/egen-data.md). |
| `APP_ENV_LABEL` | – | Etikett i topbaren, t.ex. `PR #12` eller `Test`. |
| `TZ` | `Europe/Stockholm` | Tidszon. |
| `ConnectionStrings__Default` | – | Annan SQLite-sökväg vid behov. |
| `Oidc__Authority`, `Oidc__ClientId`, `Oidc__…` | – | Inloggning med SSO, se *Inloggning med SSO*. I `compose.yaml` sätts de från `.env`. |
| `SECRETS_DIR` | `/run/secrets` | Katalog där varje fil blir en inställning (filen `Oidc__ClientSecret` blir hemligheten). |

Variabler läggs under `environment:` för tjänsten `app` i `compose.yaml`.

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

Bygget ger `frontend/dist-demo/resurs-kapacitet-demo.html`. Det är en fristående fil med hela gränssnittet och en demo-backend i webbläsaren, och datan sparas i webbläsarens localStorage. Export och säkerhetskopia fungerar bara i den riktiga installationen.

### Databasändringar

Ändra entiteterna i `backend/src/ResursKapacitet.Api/Data` och skapa en migrering:

```bash
dotnet tool install --global dotnet-ef
```

```bash
cd backend/src/ResursKapacitet.Api && dotnet ef migrations add BeskrivandeNamn -o Data/Migrations
```

Migreringarna körs automatiskt när appen startar. Innan schemat ändras sparas en kopia av databasen i
`/data/backups`, och de 10 senaste kopiorna behålls. CI fallerar om en modelländring saknar migrering. CI provar också
att uppgradera från föregående `:latest` mot en volym med data.

Skriv migreringar så att den förra versionen fortfarande fungerar mot den nya databasen. Lägg till nya kolumner med
standardvärden i stället för att ta bort eller byta namn. Då går det att gå tillbaka till förra versionen utan att
återställa datan.

### Bygga imagen själv

Det behövs bara för utveckling. Servern använder de färdiga images som CI bygger.

```bash
podman build --format docker -t resurs-kapacitet .
```

`--format docker` behövs för att `HEALTHCHECK` ska följa med i imagen.

## CI/CD och PR-miljöer

Flödet: **PR → bygge och test → image `:pr-<nr>` → PR-miljö med egen adress → granska → merge → images på ghcr.io.**
Servern uppdateras sedan med stegen i [Uppdatera till en ny version](#uppdatera-till-en-ny-version).

| Händelse | Vad händer |
|---|---|
| Pull request | Bygge och test av frontend och backend, kontroll av migreringar, röktest av båda image-varianterna och ett uppgraderingstest från föregående `:latest` (med säkerhetskopian ovan). Imagen pushas som `:pr-<nr>` och PR-miljön startas på `http://<PREVIEW_HOST>:<9000+nr>` med demodata. En kommentar i PR:en får adressen. |
| Ny push i PR:en | PR-miljön uppdateras. Data i miljön ligger kvar mellan pusharna. |
| PR stängs eller mergas | PR-miljön tas bort, och PR-images raderas från ghcr.io. |
| Merge till main | Images pushas som `:latest`, `:main` och `:sha-xxxxxxx`, i båda varianterna. Vid en ny version i release notes pushas dessutom `:X.Y.Z`, `:X.Y` och `:X`, och de skrivs aldrig över. En tagg `v<version>` och en GitHub Release skapas. |

### Engångskonfiguration i GitHub

1. **ghcr.io.** Inga secrets behövs, eftersom CI loggar in med `GITHUB_TOKEN`. Paketet är publikt. Ge repot rollen
   **Admin** under *Packages → resurs-kapacitet → Package settings → Manage Actions access*, så att PR-images kan raderas.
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
  "version": "1.7.0",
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
- Vid nästa besök visas dialogen "Nytt i version 1.7.0".
- Menyn *Nyheter* får en prick.

CI varnar i PR:en om versionen inte har höjts.

## Projektstruktur

```
backend/
  src/ResursKapacitet.Api/      .NET 10 API (Program.cs, Endpoints/, Data/, Services/, ReleaseNotes.json)
  tests/ResursKapacitet.Tests/  xUnit – API-, behörighets- och beräkningstester
frontend/                        Vue 3 + Vite (src/views, src/components, src/styles, src/utils)
deploy/compose.yaml              Drift på servern (app och säkerhetskopia)
docs/                            Funktions- och designspecifikation, lokal körning, egen data
scripts/local.ps1                Lokal körning på Windows
.github/workflows/               CI/CD (ci.yml, pr-cleanup.yml)
.claude/agents/                  Expertagenter: resursplanerare och ux-designer
Containerfile                    Multi-stage build (Node → .NET SDK → ASP.NET runtime)
```
