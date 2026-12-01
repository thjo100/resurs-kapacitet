# Drifthandbok – Resurs & Kapacitet

Handboken beskriver hur Resurs & Kapacitet körs på en server med **Podman och systemd**. Den täcker hur du installerar,
uppgraderar, tar säkerhetskopior och återställer utan att förlora data. Allt sköts med skriptet [`rk`](../deploy/rk).

## Innehåll

1. [Så hänger det ihop](#så-hänger-det-ihop)
2. [Akut: säkra dagens data först](#akut-säkra-dagens-data-först)
3. [Installera rk](#installera-rk)
4. [Ta över en befintlig installation (rk adopt)](#ta-över-en-befintlig-installation-rk-adopt)
5. [Ny installation (rk install)](#ny-installation-rk-install)
6. [Konfiguration](#konfiguration)
7. [Uppgraderingar](#uppgraderingar)
8. [Automatisk driftsättning från CI](#automatisk-driftsättning-från-ci)
9. [Säkerhetskopior](#säkerhetskopior)
10. [Återställning](#återställning)
11. [Gör aldrig](#gör-aldrig)
12. [Privat paket](#privat-paket)
13. [Felsökning](#felsökning)

## Så hänger det ihop

```
GitHub Actions ──bygger──▶ ghcr.io/thjo100/resurs-kapacitet:<tagg>   (standard och -rootless)
                                    │
                    rk upgrade ─────┘  hämtar, tar backup, byter version, kontrollerar hälsa, rullar tillbaka vid fel
                        │
systemd ── resurs-kapacitet.service (Quadlet) ── container localhost/resurs-kapacitet:current
                                                   ├── /data     ◀── volym  resurs-kapacitet-data  (databas, nycklar)
                                                   └── /backups  ◀── katalog /var/lib/resurs-kapacitet/backups
```

- **Imagen** innehåller bara programmet. Den byts vid varje uppgradering.
- **Volymen** innehåller databasen. Den rörs aldrig av `rk`, och den finns kvar när containern byts ut.
- **Backupkatalogen** ligger på serverns disk och inte i volymen, så kopiorna finns kvar även om volymen försvinner.
  Ta med katalogen i serverns ordinarie backup, så finns kopiorna även utanför servern.
- **Versionerna.** `rk` taggar den version som körs som `:current` och den föregående som `:previous`. Inget hämtas vid omstart,
  så servern byter aldrig version av sig själv.

| Sökväg | Innehåll |
|---|---|
| `/usr/local/sbin/rk` | Driftskriptet |
| `/etc/resurs-kapacitet/rk.env` | Konfiguration för rk (port, volym, backupkatalog …) |
| `/etc/resurs-kapacitet/app.env` | Miljövariabler till appen (t.ex. `BACKUP_TIME`, `ADMIN_PASSWORD`) |
| `/etc/containers/systemd/resurs-kapacitet.container` | Tjänstefilen (Quadlet), skriven av `rk install` |
| `/var/lib/resurs-kapacitet/backups` | Säkerhetskopior och loggar från misslyckade uppgraderingar |
| `/var/lib/resurs-kapacitet/state.env` | Vad `rk rollback` går tillbaka till |

Med rootless Podman ligger samma filer under `~/.config/resurs-kapacitet`, `~/.config/containers/systemd` och
`~/.local/share/resurs-kapacitet`.

## Akut: säkra dagens data först

Gör det här innan du ändrar något på en server där appen redan kör, till exempel den som startades med
`docker-compose up`. Samma steg finns i [README](../README.md#uppgradera-produktionen--steg-för-steg).

1. Ladda ner databasen via appen: *Admin → Import & export → Säkerhetskopia av databasen*. Spara filen utanför servern.
2. Lista volymer och containrar. Volymen heter troligen `deploy_resurs-data` och containern t.ex. `deploy_app_1`.

   ```bash
   sudo podman volume ls
   ```

   ```bash
   sudo podman ps -a
   ```

3. Stoppa appen kort, kopiera hela volymen och starta appen igen:

   ```bash
   sudo podman stop deploy_app_1
   ```

   ```bash
   sudo tar czf /root/resurs-data-kopia.tgz -C "$(sudo podman volume inspect deploy_resurs-data --format '{{.Mountpoint}}')" .
   ```

   ```bash
   sudo podman start deploy_app_1
   ```

4. Kontrollera att kopian innehåller `./resurs.db`:

   ```bash
   sudo tar tzf /root/resurs-data-kopia.tgz
   ```

Ser du ingen volym med `sudo podman` kördes den gamla installationen troligen som en annan användare eller med riktig
Docker. Prova `podman volume ls` utan sudo eller `docker volume ls`. Inget har ändrats ännu.

Kopian kan återställas med `sudo rk restore /root/resurs-data-kopia.tgz` när `rk` är installerat (se
[Återställning](#återställning)).

## Installera rk

Repot är publikt, så skriptet kan hämtas direkt:

```bash
sudo curl -fsSLo /usr/local/sbin/rk https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/rk
```

```bash
sudo chmod 0755 /usr/local/sbin/rk
```

```bash
rk help
```

Krav på servern: Podman 4.4 eller senare (för Quadlet), systemd, `curl` och `flock`.
RHEL/Rocky/Alma 9 och Ubuntu 24.04 uppfyller kraven.

## Ta över en befintlig installation (rk adopt)

För servrar där appen redan kör med `docker-compose`/`podman-compose`:

```bash
sudo rk adopt
```

Det här händer:

1. `rk` letar upp alla volymer som innehåller `resurs.db` och visar storlek och senaste ändring. Finns det flera får du välja.
2. Den gamla containern stoppas. En **fullständig kopia** av volymen sparas som
   `/var/lib/resurs-kapacitet/backups/resurs-data-<tid>-fore-adopt.tgz`.
3. Den gamla containern tas bort, liksom compose-podden om den är tom. **Volymen tas aldrig bort.** Dess namn skrivs in i
   `RK_VOLUME` i `rk.env`, så ingen data kopieras eller flyttas.
4. Samma version som förut startas som systemd-tjänst. Det kontrollerar att allt fungerar innan versionen byts.
5. Appen uppgraderas sedan till senaste versionen med en vanlig säker uppgradering, med automatisk tillbakarullning.

Gör så här efteråt:

- Kör inte `docker-compose up` i den gamla katalogen igen. Appen vägrar starta en andra instans på samma volym, men
  porten och förvirringen undviks bäst helt.
- Logga in som admin och öppna *Admin → Säkerhetskopior*. Där syns det om kontona `admin` eller `planerare` har kvar
  standardlösenordet. Den första installationen startades med demodata (`SEED_DEMO=true` i den gamla compose-filen) om
  databasen var tom, så demokontot `planerare`/`planerare` och demoteam kan finnas kvar. Byt lösenord eller inaktivera
  kontot under *Användare*, och ta bort demodata som inte används.

## Ny installation (rk install)

**Podman som root** (rekommenderas, standardvarianten):

```bash
sudo rk install
```

Kommandot gör följande:

- skapar `/etc/resurs-kapacitet/rk.env` och `app.env` med standardvärden;
- skapar backupkatalogen;
- hämtar `ghcr.io/thjo100/resurs-kapacitet:latest`;
- skriver tjänstefilen och startar tjänsten;
- väntar tills appen svarar.

Finns det redan en databas i volymen används den, och ingen data ändras. Demodata skapas aldrig.

Logga in med `admin`/`admin` och byt lösenord direkt. Vill du hellre ha ett eget lösenord från början sätter du
`ADMIN_PASSWORD` i `/etc/resurs-kapacitet/app.env` före installationen.

**Rootless Podman** (som en vanlig användare, rootless-varianten):

```bash
mkdir -p ~/.local/bin && curl -fsSLo ~/.local/bin/rk https://raw.githubusercontent.com/thjo100/resurs-kapacitet/main/deploy/rk && chmod 0755 ~/.local/bin/rk
```

```bash
rk install
```

Låt tjänsten köra även när du inte är inloggad:

```bash
sudo loginctl enable-linger $USER
```

Kör `rk install` igen om du ändrar `rk.env`, till exempel porten. Kommandot skriver om tjänstefilen och startar om, men byter
inte version.

## Konfiguration

`/etc/resurs-kapacitet/rk.env` (exempel i [deploy/rk.env.example](../deploy/rk.env.example)):

| Variabel | Standard | Beskrivning |
|---|---|---|
| `RK_IMAGE` | `ghcr.io/thjo100/resurs-kapacitet` | Image utan tagg |
| `RK_TAG` | `latest` | Tagg som `rk upgrade` utan argument hämtar |
| `RK_VARIANT` | `standard` (root), `rootless` (vanlig användare) | Image-variant |
| `RK_PORT` | `8080` | Port på servern |
| `RK_BIND_ADDR` | – | T.ex. `127.0.0.1` om appen ligger bakom en reverse proxy |
| `RK_VOLUME` | `resurs-kapacitet-data` | Volymen med databasen. Byt aldrig namn på en volym som har data, utan ändra namnet här. |
| `RK_BACKUP_DIR` | `/var/lib/resurs-kapacitet/backups` | Backupkatalog på servern |
| `RK_HEALTH_TIMEOUT` | `180` | Sekunder som en ny version får på sig att bli frisk innan den rullas tillbaka |
| `RK_AUTHFILE` | – | Inloggning mot registret, se [Privat paket](#privat-paket) |

`/etc/resurs-kapacitet/app.env` innehåller appens egna variabler, till exempel `BACKUP_TIME`, `BACKUP_KEEP_*`, `ADMIN_PASSWORD`
och `APP_ENV_LABEL` (se tabellen i [README](../README.md#miljövariabler)). Kör `sudo rk restart` efter ändringar.

## Uppgraderingar

```bash
sudo rk upgrade
```

Kommandot uppgraderar till `RK_TAG` (normalt `latest`). Du kan också ange en viss version, till exempel `1.5.0`, eller ett
bygge, till exempel `sha-abc1234`:

```bash
sudo rk upgrade 1.5.0
```

Så går en uppgradering till:

1. Imagen hämtas. Är det redan den som kör händer ingenting mer.
2. `rk` kontrollerar att det finns diskutrymme.
3. En **säkerhetskopia** tas medan appen kör (`resurs-<tid>-fore-uppgradering-<från>-till-<till>.db`), och den kontrolleras.
   Misslyckas kopian avbryts uppgraderingen utan att något har ändrats.
4. Nuvarande version taggas `:previous` och den nya `:current`. Tjänsten startas om.
5. Appen migrerar databasen själv och tar då ytterligare en kopia före schemaändringen.
6. `rk` väntar tills `/api/health` svarar och `/api/version` visar den nya versionen.
7. Uppgraderingen klarar sig eller rullas tillbaka:
   - **Lyckad:** gamla images rensas. Föregående version och kopian finns kvar för `rk rollback`.
   - **Misslyckad** (inte frisk inom `RK_HEALTH_TIMEOUT`): den nya versionens logg sparas. Databasen återställs från kopian,
     och den misslyckade databasen sparas som `…-misslyckad-….db`. Föregående version startas igen, och kommandot avslutas
     med fel.

Gå tillbaka manuellt till föregående version och databasen från före uppgraderingen:

```bash
sudo rk rollback
```

`rk rollback` visar vilka ändringar som försvinner ur den aktiva databasen (allt efter kopian) och frågar innan något görs.
Den nuvarande databasen sparas först som en egen kopia.

## Automatisk driftsättning från CI

Efter varje merge till `main` bygger CI nya images. Jobbet *Driftsätt produktion* kör sedan, på den self-hostade runnern:

```
sudo -n /usr/local/sbin/rk upgrade sha-<commit>
```

Det är exakt den image som byggdes och testades i den körningen. Misslyckas uppgraderingen har `rk` redan rullat tillbaka,
och jobbet blir rött.

Engångsinställningar på servern:

1. Installera en GitHub Actions-runner med etiketten `podman` (*Settings → Actions → Runners*). Kör den som en vanlig
   användare, till exempel `github-runner`.
2. Ge runner-användaren rätt att köra just `rk upgrade` och `rk status` som root:

   ```bash
   echo 'github-runner ALL=(root) NOPASSWD: /usr/local/sbin/rk upgrade *, /usr/local/sbin/rk status' | sudo tee /etc/sudoers.d/resurs-kapacitet
   ```

   ```bash
   sudo chmod 0440 /etc/sudoers.d/resurs-kapacitet && sudo visudo -c
   ```

3. I GitHub, under *Settings → Secrets and variables → Actions → Variables*, sätter du `PRODUCTION_DEPLOY=true` och
   `PRODUCTION_URL`. Skapa environmentet `production` med *Required reviewers* om varje driftsättning ska godkännas först.

PR-miljöerna körs på samma runner, men som runner-användaren i rootless Podman. De har egen lagring och kan aldrig röra
produktionens images eller volymer.

## Säkerhetskopior

| Typ | När | Sparas |
|---|---|---|
| `nattlig` | Varje natt kl `BACKUP_TIME` (02:00). Missades natten tas en kopia strax efter start. | 14 dagar, 8 veckor och 12 månader bakåt (den senaste per dag, vecka och månad) |
| `fore-uppgradering` | `rk upgrade` före varje versionsbyte | de 20 senaste |
| `fore-migrering` | Appen själv, före varje schemaändring | de 20 senaste |
| `manuell` | *Admin → Säkerhetskopior → Ta säkerhetskopia nu*, eller `rk backup` | de 20 senaste |
| `ersatt` | Databasen som ersattes vid en återställning | de 20 senaste |
| `misslyckad` | Databasen från en uppgradering som rullades tillbaka | de 20 senaste |
| `resurs-data-*.tgz` | `rk backup --full`, `rk adopt`, `rk restore` av en `.tgz` | rensas aldrig automatiskt |

Detaljer:

- Alla `.db`-kopior görs med SQLites `VACUUM INTO`, som ger en konsistent kopia även medan appen skriver.
  Varje kopia kontrolleras med `PRAGMA integrity_check` innan den sparas.
- `.tgz`-kopiorna innehåller hela datakatalogen, inklusive nycklarna för inloggningskakor.
- Status och varningar syns under *Admin → Säkerhetskopior*. Där varnas det om nattkopian har uteblivit, om kopiorna ligger
  i samma volym som databasen och om något konto har kvar standardlösenordet.

Lista kopior och kontrollera status:

```bash
sudo rk backups
```

```bash
sudo rk status
```

Ta en kopia nu, eller en full kopia av hela datakatalogen (kort stopp):

```bash
sudo rk backup
```

```bash
sudo rk backup --full
```

**Utanför servern:** ta med `/var/lib/resurs-kapacitet/backups` i organisationens ordinarie filbackup, eller synka katalogen
till en nätverksdisk, till exempel med en egen timer som kör `rsync` efter 02:00.

**Återställningsövning:** återställ en nattlig kopia på en testserver en gång per kvartal, så vet ni att kopiorna fungerar.

## Återställning

```bash
sudo rk restore resurs-20261201-020000-nattlig.db
```

Så går en återställning till:

1. Filen hämtas från backupkatalogen. Anger du en sökväg någon annanstans kopieras filen dit först.
2. Filen kontrolleras. Är den trasig avbryts allt.
3. Du får bekräfta genom att skriva JA.
4. Tjänsten stoppas, och den nuvarande databasen sparas som `…-ersatt-….db`.
5. Kopian läggs in, och en rad skrivs i ändringsloggen under *Databas*.
6. Tjänsten startas, och `rk` väntar tills appen svarar.

En hel datakatalog (`.tgz`, till exempel från `rk adopt` eller en annan server) återställs på samma sätt. Även då sparas den
nuvarande katalogen först som en egen `.tgz`.

```bash
sudo rk restore resurs-data-20261201-101500-fore-adopt.tgz
```

Om du återställer en kopia från en **äldre** version medan en nyare version kör, migrerar appen kopian vid start.
Om du kör en **äldre** version mot en databas som en nyare version har migrerat, vägrar appen starta (se Felsökning).

## Gör aldrig

- `podman-compose down -v` eller `docker compose down -v`. `-v` raderar volymen och därmed databasen.
- `podman volume rm`, `podman volume prune` eller `podman system prune --volumes`.
- Bygga images på servern (`podman build`). Använd de färdiga från ghcr.io, så vet du exakt vad som körs.
- Starta en extra container mot samma volym. Appen vägrar, men använd `rk` i stället.
- Redigera tjänstefilen för hand. Ändra `rk.env`/`app.env` och kör `rk install`.

## Privat paket

Är ghcr-paketet privat behöver servern logga in. Skapa en *personal access token* (classic) med bara `read:packages`.
Spara inloggningen i en fil som överlever omstarter. Standardfilen under `/run` gör inte det.

```bash
sudo podman login ghcr.io --authfile /etc/containers/auth.json
```

Sätt sedan `RK_AUTHFILE=/etc/containers/auth.json` i `/etc/resurs-kapacitet/rk.env`.

## Felsökning

| Symptom | Orsak och åtgärd |
|---|---|
| `rk upgrade` avslutas med "har rullats tillbaka" | Den nya versionen blev inte frisk. Loggen finns i `misslyckad-uppgradering-<tid>.log` i backupkatalogen. Föregående version och data kör igen. |
| Loggen: "En annan instans av Resurs & Kapacitet använder redan /data" | En annan container (t.ex. den gamla compose-containern) använder samma volym. Stoppa den: `sudo podman ps -a --filter volume=<volym>`. |
| Loggen: "Databasen kommer från en nyare version" (kod 3) | En äldre version har startats mot en databas som en nyare version har migrerat. Kör den nyare versionen (`rk upgrade`) eller återställ kopian från före uppgraderingen (`rk rollback` / `rk restore`). |
| Loggen: "Image-varianten 'rootless' körs här som riktig root" (kod 2) | Taggen `-rootless` används med Podman som root. Sätt `RK_VARIANT=standard` och kör `rk install`. |
| "Porten 8080 används redan" | Något annat lyssnar på porten (`sudo ss -ltnp`). Ändra `RK_PORT` eller stoppa det andra. |
| Nattkopian saknas (varning i Admin) | Kör `sudo rk logs` och leta efter "Nattlig säkerhetskopia misslyckades". Kontrollera diskutrymmet (`rk status`) och att backupkatalogen finns. |
| Tjänsten startar inte efter omstart av servern (rootless) | Kör `sudo loginctl enable-linger <användare>`. |
| SELinux nekar åtkomst till `/backups` | `rk` monterar med `:Z`. Har katalogen flyttats, kör `sudo rk install` igen. |

Mer information:

```bash
sudo rk status
```

```bash
sudo rk logs
```

```bash
sudo journalctl -u resurs-kapacitet -n 200
```
