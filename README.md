# PULS

**P**lanering, **U**ppdrag, **L**ärande, **S**amtal. Tidigare Resurs & Kapacitet.

PULS är funktionens gemensamma verktyg för systemutvecklare i team. Det samlar fyra saker som förut låg i olika Excel-ark
och dokument:

- **Planering och kapacitet:** vem jobbar med vad, hur många timmar per månad, och räcker tiden?
- **Uppdrag, team och personer:** uppdrag, förvaltningsobjekt, applikationer, teamsidor och personsidor.
- **Lärande:** kompetensmatrisen, kurser och varje persons kompetensplan.
- **Samtal:** medarbetarsamtal mellan medarbetaren och funktionschefen, krypterade och bara för de två.

Inloggade användare hittar **Kom igång** i menyn. Fliken *Börja här* har det varje ny användare behöver, och flikarna efter
har korta guider för planering, frånvaro, kompetens, medarbetarsamtal, info från chefen, börjar och slutar, admin och roller.
Nyheterna började om från noll i v1.47.1, så Kom igång är stället att lära sig appen. Äldre nyheter finns i git och
under releaserna på GitHub.

- **Backend:** .NET 10 (ASP.NET Core minimal API), EF Core och SQLite.
- **Frontend:** Vue 3 och Vite, i JavaScript.
- **Leverans:** färdiga container-images på `ghcr.io/thjo100/resurs-kapacitet`, byggda i GitHub Actions.
- **Drift:** `docker-compose` eller `podman-compose` med filen [`deploy/compose.yaml`](deploy/compose.yaml).

## Innehåll

- [Prova på en minut](#prova-på-en-minut)
- [Funktioner](#funktioner)
- [Roller och inloggning](#roller-och-inloggning)
- [Drift på servern](#drift-på-servern)
- [Utveckling](#utveckling)
- [CI/CD och PR-miljöer](#cicd-och-pr-miljöer)
- [Projektstruktur](#projektstruktur)
- [Dokumentation](#dokumentation)

## Prova på en minut

```bash
podman run --rm -p 8080:8080 -e SEED_DEMO=true ghcr.io/thjo100/resurs-kapacitet:latest
```

Öppna http://localhost:8080 och logga in med `admin`/`admin` eller `planerare`/`planerare` (demodata). Datan försvinner när
containern stoppas. Det går också att köra helt utan server, se [Demoläge](#demoläge-utan-server).

## Funktioner

### Planering och kapacitet

- **Planering som i Excel.** Varje resurs fälls ut till uppdragsrader med timmar per månad. Tab, Enter och piltangenterna
  flyttar, block klistras in från Excel, Ctrl+Enter fyller till höger, Ctrl+Z ångrar och Ctrl+Y gör om. Allt sparas
  automatiskt, och ändringar från andra syns direkt.
- **Kvar att fördela** för vald rad (estimat, fördelat, kvar), Fördela efter ledig tid, jämnt eller efter kapacitet,
  Flytta rad och Kommentar.
- **Beläggning** per resurs, team och månad med färgnivåer (Ledigt, Bra, Överbelagd, Kraftigt överbelagd). Visa som
  timmar, procent eller ledig tid.
- **Kapacitet** = 160 h × sysselsättningsgrad × månadsfaktor × planeringstak (90 %). En heltidsresurs har 144 h en vanlig
  månad och 36 h i juli. Frånvaro anges per månad, och sysselsättningsgraden kan variera i perioder (t.ex. 75 % under en
  föräldraledighet). Logiken finns i `Services/CapacityCalculator.cs` och `frontend/src/utils/calc.js`.
- **Arbetsdagar automatiskt** (v1.47, slås på under Admin › Inställningar med *Visa förslag*): kapaciteten följer månadens
  arbetsdagar jämfört med årets snitt, så att röda dagar räknas in varje år (januari 2027 har 19 arbetsdagar, april 22).
  Månadsfaktorn betyder då bara semester och ledighet och gäller alla år. Se `docs/plan-arbetsdagar.md`.
- **Planerad frånvaro** under *Frånvaro* i menyn, med vecko-, månads- och årsvy för dig, ditt team eller alla. Upp till 3
  arbetsdagar godkänns direkt, längre frånvaro godkänns först av teamledaren och sedan av chefen under *Att hantera* på Översikt, där de
  också kan planera om uppdragen. Teamledarens konto hittas via namnet på teamet, eller väljs under *Redigera sidan*.
  Funktionschefen lägger in frånvaro åt sina medarbetare och väljer under *Mina godkännanderegler* per typ vad som kräver
  chefens godkännande, i dagar eller timmar (v1.44). Teamledaren får alltid en notis och godkänner det som är längre än grundregeln. Godkänd frånvaro drar ner kapaciteten och syns på Planering som en låst rad *Frånvaro* under personens uppdrag (v1.46). Raden är upplysning och räknas inte in i beläggningen, och raden under heter *Kapacitet efter frånvaro*. Klick på en cell visar uträkningen. Väntande frånvaro och typen syns bara för personen, godkännarna, planerare och admin. Frånvaroperioder (t.ex. Julledigt) är flikar i rutan
  *Frånvaro* på Översikt (v1.42): en kommande period per vecka med hur många som har planerat och knappen *Påminn de som inte
  planerat*, en pågående dag för dag. Andra än personen, godkännarna, planerare och admin ser bara *Ledig*.
- **Borta i dag** (v1.41): den som är borta samma dag anmäler det på Översikt eller i menyn under sitt namn, med del av
  dagen och när hen är tillbaka, men aldrig orsaken. Chefen, teamledaren, planerare och admin kan anmäla andra. Fliken
  *I dag* i rutan *Frånvaro* överst på Översikt visar alla som saknas i dag i en tabell med kolumnen Team (orange = Borta i dag,
  lila = planerad frånvaro) och På plats per team. Chefen och teamledaren får en notis under *Att hantera*. Bara inloggade
  ser listan och bara för i dag. Anmälningarna raderas 30 dagar efter återkomsten (`Services/DayAbsences.cs`).
- **Kalender** (v1.43): ersätter den gemensamma kalendern utanför appen. Under *Kalender* i menyn (månad, vecka eller
  lista) och i rutan *Kalender* på Översikt lägger var och en in när hen jobbar från **annan ort eller är på tjänsteresa**
  (ort, dagar och en kort kommentar), och Teammedlem och högre lägger till **händelser för gruppen**, till exempel en
  konferens. Annan ort räknas aldrig som frånvaro och påverkar inte kapaciteten. Chefen, teamledaren, planerare och admin
  kan lägga in annan ort åt andra, och den som skapade en händelse, planerare och admin kan ändra den. Händelser visas
  alltid för alla, teamvalet filtrerar bara annan ort. Bara inloggade ser kalendern, och annan ort raderas 90 dagar efter
  sista dagen (`Services/Calendar.cs`). Klick på en dag öppnar Lägg till med dagen ifylld (v1.44.3), och dra med musen över flera dagar fyller i hela perioden (v1.44.4). I månaden blir händelser över flera dagar staplar, en dag visar högst tre rader och "+N till" öppnar hela dagen, och Lägg till i Outlook laddar ner händelsen som .ics-fil (v1.44.4). I veckan markeras bara cellen man pekar på, och raden avgör om Lägg till öppnar med Händelse eller Annan ort (v1.44.6). *Visa frånvaro*
  (av från början) visar antalet som är borta per vardag, utan namn, räknat ur Frånvaro. Klick på antalet öppnar
  Frånvaro för dagen.
- **Avvikande arbetsdagar.** Admin lägger in årets klämdagar och förkortade arbetsdagar under Admin › Inställningar
  (*Föreslå för året* fyller i de vanliga). De syns under Frånvaro och drar ner kapaciteten. Har månadsfaktorn redan
  sänkts används det lägsta, så att inget dras av två gånger. Svenska helgdagar räknas fram automatiskt.
- **Backlogg.** Prioritera genom att dra korten, och dra ett uppdrag till en resurs för att tilldela det. Korten visar
  antal kompetensbehov. *Tilldela* visar resurserna i en tabell som sorteras på *Bäst matchning* mot behoven, *Mest
  ledig tid* eller *Namn*, med ledig tid i perioden och varför (Jobbat med appen, fokusområde, önskemål från
  kompetensplanen). *Räcker kapaciteten?* jämför det som är kvar med ledig tid per team. Knapparna *Inget fördelat*,
  *Delvis fördelat*, *Fördelat* och *Överfördelat* filtrerar backloggen och övriga uppdrag, med antal på varje (v1.44.7). Långa namn
  kortas med … och visas hela när man pekar på kortet (v1.44.8).
- **Översikt.** Nyckeltal, kapacitet och planerat per månad, heatmap per team, överbelagda månader, *Att hålla koll på*,
  kommande kurser, teknik som behöver uppgraderas (hopfälld från början) och de senaste ändringarna (bara för inloggade).
  Den som är inloggad anpassar sin Översikt: välj team (teamledaren ser sitt team från början), vilka rutor som syns och i vilken
  ordning. Valen sparas på kontot. Info från chefen, säkerhetslarm och sådant man behöver göra står alltid överst.
- **Info från chefen** överst på Översikt. Funktionschefen skriver info till sina medarbetare med formatering, länkar
  och bilder, väljer nivå (Info, Viktigt, Kritiskt), period och team, och kan be om *Jag har läst*. Chefen ser vilka som
  bekräftat. *Visa vilka* listar mottagarna och vilka som saknar konto. Info vars slutdatum passerat ligger kvar under
  *Tidigare info*.

- **Ledningsgrupp** (v1.45): funktionschefen, teamledarna och arkitekten förbereder veckomötet. Alla skickar in punkter
  (beslut, diskussion eller info, med tid), även med *Ta upp i ledningsgruppen* från uppdrag, team, personer och
  applikationer, och chefen drar dem i den ordning de ska tas. *Förslag från appen* visar överbelagda team, uppdrag utan
  timmar, veckor med mycket frånvaro och teknik som slutar få stöd. Mötesläget tar en punkt i taget med fria anteckningar,
  beslut och åtgärder, och det som inte hinns följer med. Protokoll och beslut går att söka i, och rutan *Från
  ledningsgruppen* på Översikt påminner och visar ens åtgärder. Bara ledningsgruppen ser innehållet, inte admin eller
  planerare (`Services/Leadership.cs`). En ny punkt med bara en rubrik går att lägga till när som helst, även efter sista
  dag för inskick och under mötet, och allt uppdateras i realtid hos alla som har sidan öppen (v1.45.1, server-sent
  events på `/api/leadership/events`). Står servern bakom en proxy ska den inte buffra svaret; appen skickar
  `X-Accel-Buffering: no` för nginx. Fungerar inte kanalen hämtar sidan i stället var 15:e sekund. Chefen kan lämna över gruppen till en annan
  funktionschef under Inställningar, och allt följer med (v1.45.2).
- **Checklistor när någon börjar eller slutar.** Planerare och admin startar *Börjar*, chefen och admin *Slutar*. Varje
  uppgift har en ansvarig och ett datum. Personen ser sina under *Dina uppgifter* på Översikt, andra ansvariga under
  *Att hantera*. Det PULS själv kan se är klart bockas av automatiskt. När någon slutar listas det som ska lämnas över,
  sista dagen syns för teamet först när chefen eller admin väljer *Berätta för teamet*, och kontot stängs av dagen
  efter sista dagen. Mallarna ändras under *Admin › Checklistor*.

### Uppdrag, team och personer

- **Uppdrag** per förvaltningsobjekt/projekt eller som lista, med estimat, fördelat och kvar.
- **Kompetensbehov på uppdrag.** På uppdragssidan väljer planerare vilka kompetenser ur katalogen som är *Måste* och
  *Bra att ha*, med förslag från de kopplade applikationernas teknik. *Förslag på personer* visar vem som har behoven
  och ledig tid i uppdragets period. Bara katalogen räknas, aldrig nivåerna i de privata kompetensplanerna.
- **Ansvarigt team eller ansvarig resurs** på varje objekt (aldrig båda), vald under Admin › Objekt & projekt. Den
  ansvariga syns på objektets uppdrag och i listan Uppdrag, och går att söka på.
- **Teamsidor** med medlemmar, beläggning, kompetenser i teamet och teamets önskemål. Teamledaren (och planerare och
  admin) bestämmer upplägget för alla: vad som visas, ordning, huvud- eller sidospalt och egna rutor med text.
- **Utvecklare och personsidor.** Om mig, kompetenser ur en gemensam katalog, upp till tre fokusområden, länkar, planerade
  uppdrag, sysselsättning och chef. Personen redigerar sin egen sida och kan dölja delar. Filter på kompetens,
  fokusområde och *Vill göra mer av*.
- **Applikationsregister** med teknikfält, tidkoder, kontaktpersoner med ersättare och flera roller, och livscykel från
  [endoflife.date](https://endoflife.date) (*Se över värden*).
- **Sök** över allt: personer, team, uppdrag, applikationer, kompetenser, områden och kurser.
- **Ändringslogg** som visar vem som ändrade vad och när (bara för inloggade).

### Lärande: kompetensmatris och kompetensplaner

- **Kompetensmatrisen** som karta eller lista: områden med prioritet, förväntad nivå, nyckelkompetenser, kopplade
  kompetenser, fokusområden och kurser. Linserna *Behov och täckning* och *Nivåer*. Kod-vyn (F7) ändrar trädet som text.
  Kartan fyller skärmen, och *Anpassa* zoomar ut så att hela bredden syns (v1.44.5).
- **Kurser** med *Jag är intresserad*, Teams-länk och kalenderfil.
- **Min kompetensplan** per planperiod: Nu och Mål 0–5 per nyckelkompetens, förflyttningar med Hur, uppföljningsdatum,
  status och hinder, önskemål, privata anteckningar och export till Excel. En inlämnad plan kan öppnas igen, och
  nyckelkompetenser som har tillkommit sedan dess märks med *Ny*.
- **Kompetensplaner** för utbildningssamordnaren: planperioder, status per person, Att följa upp, Flera vill samma,
  Sårbarheter, matris med Excel-export och Hinder.

### Samtal: medarbetarsamtal

- Medarbetaren och funktionschefen förbereder sig var för sig. Underlaget hämtas automatiskt: förra årets uppdrag med
  timmar, beläggningen per månad, kompetensplanen, önskemålen och förra årets överenskommelser.
- I samtalet står svaren sida vid sida, med gemensamma anteckningar och överenskommelser som sedan syns på personsidan för
  de två. Export som mejl, Excel eller utskrift.
- *Mina medarbetare* för funktionschefen, med status, signaler och mående i funktionen (snitt när minst tre har delat).
- **Sex skyddslager:** bara medarbetaren och chefen når ett samtal (alla andra får 404 och ett larm), låsta deltagare,
  kontoändringar låser samtalet, hashkedjad logg, krypterat innehåll och inget i appens ändringslogg.
- **Säkerhetslarm** på Översikt, som inte går att ändra eller ta bort.

### Admin och övrigt

- Resurser, team, objekt, uppdrag, kontaktpersoner, kompetenser, fokusområden, applikationsfält, användare och
  inställningar (planeringstak, månadsfaktorer, färgnivåer, avvikande arbetsdagar, Kräv inloggning).
- Import och export (Excel och JSON), kopiera ett års plan till ett annat och nedladdning av databasen.
- *Ge förslag* för alla, som admin hanterar under Admin › Förslag.
- **Nyheter** med release notes. Efter en uppgradering visas "Nytt i version X".
- Menyn är grupperad under Planering, Organisation, Kompetens och Övrigt. *Föregående* och *Nästa* på uppdrags- och
  applikationssidan bläddrar i samma ordning som listan visades.
- Responsiv med mobilmeny, ljust och mörkt tema, och visningsval som sparas i profilen.

Mer i [docs/funktionsspec.md](docs/funktionsspec.md) och [docs/designspec.md](docs/designspec.md).

## Roller och inloggning

Alla på intranätet kan **se** planeringen utan att logga in. Det kan stängas av med *Kräv inloggning* under
*Admin → Inställningar*. Kompetensplaner, medarbetarsamtal och ändringsloggen (*Senaste ändringar*, *Ändringslogg* och
*Ändrades senast av*) kräver alltid inloggning.

Ändringsloggen visar bara rader om sådant man får se (v1.39.4): konton, inställningar och checklistmallar bara för
admin, förslag för admin och den som lämnade dem, info från chefen bara för chefen som skrev den, frånvaro för personen,
teamledaren, chefen, planerare och admin, Borta i dag bara för personen, chefen och admin (v1.41), och kompetensplaner och checklistor för dem som får öppna dem. Har någon dolt
*Ändringar* på sin personsida syns raderna om personen bara för personen, planerare och admin.

Servern lämnar bara ut det var och en får se (v1.39.5): orsaken till avvikande kapacitet (till exempel sjukdom) bara
till personen, teamledaren, chefen, planerare och admin, och kommentaren på en resurs bara till planerare och admin.
Andra ser timmarna. Byte av chef syns i ändringsloggen för planerare, admin, personen och chefen.

Varje konto har en **grundroll**:

| Grundroll | Kan |
|---|---|
| Läsare | se planeringen, uppdragen, teamen, utvecklarna, applikationerna och kompetensmatrisen, söka och exportera |
| Teammedlem | som Läsare, och redigera sin egen personsida |
| Planerare | fördela tid, hantera backlogg och uppdrag, ange frånvaro och sysselsättning, redigera teamsidor, starta checklistan när någon börjar, lämna över när någon slutar, se önskemålen |
| Admin | allt ovan, plus resurser, team, objekt, användare, roller, mallar för checklistor, inställningar, import och säkerhetskopia |

Ett konto kan också ha **tilläggsroller** ovanpå grundrollen:

| Tilläggsroll | Kan |
|---|---|
| Utbildningssamordnare | ändra kompetensmatrisen och kurserna, skapa planperioder, se och stämma av allas kompetensplaner (inte Mina anteckningar). Admin har samma åtkomst. |
| Funktionschef | skapa samtalsperioder och hålla medarbetarsamtal med personerna där kontot är satt som chef, se *Mina medarbetare* och säkerhetslarm om dem, skriva info till dem överst på Översikt, lägga in frånvaro åt dem och välja under *Mina godkännanderegler* vad som kräver chefens godkännande, leda ledningsgruppen, och starta checklistan när någon av dem slutar |

Roller ges under *Admin → Användare* och gäller från nästa anrop. Chef sätts på personsidan under *Fakta → Chef* (planerare
och admin). Har två konton samma namn visar listan användarnamnet. Admin ser aldrig innehållet i ett medarbetarsamtal.

Kontot kopplas till en person (resurs) under *Admin → Användare*. Då får användaren *Min sida* och *Min kompetensplan* i
menyn under sitt namn, och kan ha medarbetarsamtal med sin chef. Den egna kompetensplanen och de egna samtalen hänger på
kopplingen, inte på grundrollen.

Säkerheten i inloggningen:

- Lösenorden lagras hashade med PBKDF2.
- Inloggningen sparas i en cookie med `HttpOnly` och `SameSite=Strict`.
- Inloggningsförsöken är begränsade till 10 per minut och IP-adress. Fem misslyckade försök på samma konto ger ett
  säkerhetslarm.
- Från v1.26 går det att logga in med SSO via OpenID Connect, se [Inloggning med SSO](#inloggning-med-sso-openid-connect).

Första gången skapas kontot `admin`:

- Är variabeln `ADMIN_PASSWORD` satt får kontot det lösenordet.
- Annars får det lösenordet `admin`, som måste bytas vid första inloggningen.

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

3. Ta en säkerhetskopia av all data. Den hamnar i katalogen `backups` som `resurs-<datum>.tgz` (se
   [Säkerhetskopior och återställning](#säkerhetskopior-och-återställning)):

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

- Första installationen startades med demodata. Kontona `admin`/`admin` och `planerare`/`planerare` (och från v1.41.1
  `chef`, `anna`, `sara` och `kalle`) kan därför finnas kvar. Byt deras lösenord under *Admin → Användare*, eller
  inaktivera dem.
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

Behöver datan också läggas tillbaka, gör som i [Återställa från en säkerhetskopia](#återställa-från-en-säkerhetskopia).

Ta bort raden `IMAGE=` i `.env` för att åter följa `:latest`.

### Säkerhetskopior och återställning

**Ta en kopia.** Kopian hamnar i katalogen `backups` som `resurs-<datum>.tgz`, med databasen och nycklarna för
inloggningen:

```bash
docker-compose run --rm backup
```

Från v1.39.3 blir kopian hel även om appen kör, och databasen kontrolleras innan kopian sparas. Står det `FEL:` sparades
ingen kopia. Har servern en `compose.yaml` från före v1.39.3, byt raden `command:` under `backup:` mot raden i
[deploy/compose.yaml](deploy/compose.yaml). Den gamla raden fungerar fortfarande, men bara när appen är stoppad.

**Varje natt.** Lägg en rad i `crontab -e` (som samma användare som kör appen). Byt sökvägen mot katalogen med
`compose.yaml`. Raden tar en kopia klockan 02 och tar bort kopior som är äldre än 60 dagar:

```bash
0 2 * * * cd /opt/resurs-kapacitet/deploy && docker-compose run --rm backup >/dev/null && find backups -name 'resurs-*.tgz' -mtime +60 -delete
```

**Spara kopiorna på en annan plats också.** Katalogen `backups` ligger på samma server som appen och hjälper inte om
servern går sönder. Kopiera den regelbundet till en filserver eller liknande, till exempel med `rsync` eller `scp`.

**Det här finns inte i kopian** och behövs för att starta på en ny server. Spara det i lösenordshanteraren:

- `secrets/samtal-nyckel`. Utan den går medarbetarsamtalen inte att läsa, inte heller ur en kopia.
- `secrets/Oidc__ClientSecret` och filen `.env` (SSO-inställningarna och eventuell `IMAGE=`).

Databasen kan också laddas ner i appen under *Admin → Import & export → Säkerhetskopia av databasen*. Den filen
(`resurs-kapacitet-<datum>.db`) är hela databasen men saknar nycklarna, så alla får logga in igen efter en återställning.
*Verksamhetsdata (JSON)* på samma ställe är ingen säkerhetskopia: den saknar till exempel användare, frånvaro,
kompetensplaner och medarbetarsamtal.

#### Återställa från en säkerhetskopia

Det fungerar likadant efter en olycka, när datavolymen är borta och på en ny server (lägg först tillbaka `compose.yaml`,
`.env`, `secrets` och kopian i `backups`). Byt filnamnet mot er kopia. Allt som ändrats efter kopian försvinner, så ta
gärna en kopia av läget just nu först.

```bash
docker-compose stop
```

```bash
docker-compose run --rm backup "rm -f /data/resurs.db-wal /data/resurs.db-shm && tar xzf /backups/resurs-20261203-101500.tgz -C /data"
```

```bash
docker-compose up -d
```

Är kopian en nedladdad `.db`-fil, lägg den i `backups` och kör det här i stället för mittenkommandot:

```bash
docker-compose run --rm backup "rm -f /data/resurs.db-wal /data/resurs.db-shm && cp /backups/resurs-kapacitet-2026-12-03-1015.db /data/resurs.db && chown --reference=/data /data/resurs.db"
```

Är kopian från en äldre version uppdateras databasen när appen startar. Efter återställningen kan admin och
funktionschefer få säkerhetslarmet *en äldre säkerhetskopia har lästs in*. Det är väntat: larmen som kom efter kopian
finns inte längre.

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
OIDC_AUTHORITY=https://sso.example.se/api/oidc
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
- Den som slutar: starta checklistan *Slutar* på personsidan, så stängs kontot av automatiskt dagen efter sista dagen (från
  v1.39). Ska det ske tidigare inaktiverar admin kontot under *Admin → Användare*. Det gäller direkt.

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

Knappen *Hämta från endoflife.date* under *Admin → Applikationsfält* (v1.24) behöver att servern når
`https://endoflife.date` (utgående HTTPS). Gör den inte det visar appen att hämtningen inte gick, och datumen som
redan finns gäller. Inget annat i appen påverkas.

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

Öppna http://localhost:5173. Med demodata finns kontona `admin`/`admin` och `planerare`/`planerare`, och för att prova
frånvaro, godkännanden och info från chefen även `chef`/`chef` (funktionschef för alla), `anna`/`anna` och `sara`/`sara`
(teamledare i Team 1 och 2) och `kalle`/`kalle` (teammedlem). Demodatan skapas bara när databasen är tom.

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
frontend/                        Vue 3 + Vite
  src/views/                     En vy per sida (Planering, Kompetensmatris, Medarbetarsamtal, Kom igång …)
  src/components/                Delade komponenter
  src/utils/                     Ren logik med tester (calc.js, competency.js, guides.js …)
  src/styles/                    Designtokens (tokens.css) och gemensam CSS
  src/demo/                      Demo-backend i webbläsaren för demoläget
deploy/compose.yaml              Drift på servern (app och säkerhetskopia)
docs/                            Specifikationer, planer och underlag
scripts/local.ps1                Lokal körning på Windows
.github/workflows/               CI/CD (ci.yml, pr-cleanup.yml)
.claude/agents/                  Expertagenter: resursplanerare och ux-designer
Containerfile                    Multi-stage build (Node → .NET SDK → ASP.NET runtime)
```

## Dokumentation

| Dokument | Innehåll |
|---|---|
| [docs/funktionsspec.md](docs/funktionsspec.md) | Datamodell, beräkningar och alla funktioner, version för version |
| [docs/designspec.md](docs/designspec.md) | Design, färger och komponenter |
| [docs/egen-data.md](docs/egen-data.md) | Läsa in egen verksamhetsdata från JSON |
| [docs/lokal-windows.md](docs/lokal-windows.md) | Köra lokalt på Windows |
| [docs/plan-teamsidor-och-applikationer.md](docs/plan-teamsidor-och-applikationer.md) | Teamsidor, personsidor, sök, applikationsregister och tidkoder |
| [docs/plan-sysselsattning-och-kompetenser.md](docs/plan-sysselsattning-och-kompetenser.md) | Sysselsättning i perioder, kompetenskatalog och fokusområden |
| [docs/plan-kompetensplaner.md](docs/plan-kompetensplaner.md) | Kompetensmatris, kompetensplaner och utbildningssamordnare |
| [docs/plan-kompetenskoppling.md](docs/plan-kompetenskoppling.md) | Kompetenskatalogen kopplad till kompetensmatrisen |
| [docs/plan-endoflife-date.md](docs/plan-endoflife-date.md) | Livscykel från endoflife.date och Se över värden |
| [docs/plan-sso-oidc.md](docs/plan-sso-oidc.md) | Inloggning med SSO via OpenID Connect |
| [docs/plan-medarbetarsamtal.md](docs/plan-medarbetarsamtal.md) | Medarbetarsamtal, skyddslagren och säkerhetslarm |
| [docs/plan-franvaro.md](docs/plan-franvaro.md) | Planerad frånvaro med godkännande, notiser och frånvarovyer |
| [docs/plan-franvaro-idag.md](docs/plan-franvaro-idag.md) | Borta i dag och rutan Frånvaro i dag på Översikt (v1.41) |
| [docs/plan-kalender.md](docs/plan-kalender.md) | Gemensam kalender: annan ort, tjänsteresor och händelser (v1.43) |
| [docs/plan-chefens-godkannanderegler.md](docs/plan-chefens-godkannanderegler.md) | Chefens godkännanden och godkännanderegler (v1.44) |
| [docs/plan-franvarorad.md](docs/plan-franvarorad.md) | Frånvaroraden på Planering (v1.46) |
| [docs/plan-klamdagar.md](docs/plan-klamdagar.md) | Avvikande arbetsdagar: klämdagar och förkortade arbetsdagar |
| [docs/plan-kompetensbehov.md](docs/plan-kompetensbehov.md) | Kompetensbehov på uppdrag och matchning i Tilldela |
| [docs/plan-info-fran-chefen.md](docs/plan-info-fran-chefen.md) | Info från funktionschefen överst på Översikt |
| [docs/plan-ledningsgrupp.md](docs/plan-ledningsgrupp.md) | Ledningsgruppens veckomöte med agenda, beslut och åtgärder |
| [docs/plan-onboarding.md](docs/plan-onboarding.md) | Checklistor när någon börjar eller slutar, med överlämning |
| [docs/teamledare/](docs/teamledare/) | Underlag för teamledare (PDF) |
