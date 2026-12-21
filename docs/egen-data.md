# Egen verksamhetsdata via JSON

Du kan bygga upp riktig data i en JSON-fil och läsa in den i appen. Utgå från mallen
[`exempel/verksamhet.json`](../exempel/verksamhet.json) (kopiera den, t.ex. till `data-lokal/verksamhet.json`, och fyll på).
Kommentarer (`//`) och avslutande komma är tillåtna.

## Regler

- Alla delar är valfria: `settings`, `teams`, `resources`, `objects`, `assignments`, `allocations`, `applicationFields`, `applications`, `contacts`, `skills`, `focusAreas`, `competencyModel`.
- Poster matchas på **namn** (skiftlägesokänsligt). Finns de uppdateras de med de fält du anger, annars skapas de. **Inget raderas.**
  Det betyder att samma fil kan köras flera gånger och att du kan läsa in en liten fil med bara ändringar.
- `allocations.hours` är exakt 12 heltal (JAN–DEC) och **ersätter** timmarna för den raden och det året.
  Resursen och uppdraget måste finnas (i filen eller redan i appen). Skriv `object` om samma uppdragsnamn finns under flera objekt.
- Enum-värden är toleranta för versaler och å/ä/ö: `Intern|Konsult|Praktikant`, `Forvaltning|Projekt`,
  `Backlogg|Planerad|Pagaende|Pausad|Klar`. Datum skrivs `ÅÅÅÅ-MM-DD`.
- `absence` på en resurs sätter **kapacitet i timmar** en viss månad (t.ex. semester).
- Importen är **allt eller inget**: ett enda fel i filen betyder att ingenting sparas, och felen listas.

## Team- och personsidor (från v1.7)

Ett team kan ha en valfri del `page` och en resurs en valfri del `profile`. Saknas delen lämnas sidan orörd. Inom delen
ändras bara de fält du anger; en tom sträng eller tom lista tömmer fältet.

```jsonc
"teams": [
  {
    "name": "Team 1",
    "page": {
      "slug": "plattform",                  // adressen /team/plattform (a–z, 0–9, bindestreck)
      "about": "Vi förvaltar kärnsystemen.", // Om oss, vanlig text med radbrytningar
      "orderInfo": "Beskriv behovet i formuläret.\nVi återkommer inom en vecka.",
      "links": [{ "label": "Teamets board", "url": "https://dev.azure.com/exempel/plattform" }], // ersätter alla länkar
      "hiddenSections": ["belaggning"]      // dölj belaggning, uppdrag och/eller kompetenser (v1.16.1)
    }
  }
],
"resources": [
  {
    "name": "Kalle Anka",
    "profile": {
      "slug": "kalle-anka",
      "status": "Release av UppdragY i januari.", // Just nu
      "statusUntil": "2027-01-31",               // valfritt: när statusen försvinner
      "about": "<p>Hej! Fråga mig om <b>.NET</b>.</p>", // Om mig, rensas till tillåten formatering
      "skills": [".NET", "C#", "Vue"],          // från v1.16 kopplade till kompetenskatalogen
      "focusAreas": ["Backend", "DevOps och drift"], // v1.17, högst tre, se Fokusområden nedan
      "coverColor": "#4f6bed",
      "coverPattern": "lines",                  // none, lines eller dots
      "hiddenSections": ["andringar"],          // uppdrag, belaggning, kompetenser, andringar
      "links": [{ "label": "Boka tid med mig", "url": "https://outlook.office.com/bookwithme" }] // v1.10, ersätter alla länkar, högst 10
    }
  }
]
```

Profilbilder följer inte med i JSON, men finns i säkerhetskopian av databasen. Excel-importen och -exporten är oförändrade.

## Applikationer och tidkoder (från v1.8)

Delen `applicationFields` lägger till fält i applikationsregistret och `applications` lägger till eller uppdaterar
applikationer. Ett uppdrag kan ha `timeCodes` och `applications`. Finns de ersätter de uppdragets tidkoder respektive
applikationer, saknas de lämnas uppdraget orört.

```jsonc
"applicationFields": [
  { "name": "Databas", "type": "Lista", "options": ["SQL Server", "PostgreSQL"] }  // Lista, Text eller Lank
],
"applications": [
  {
    "name": "Ärendehantering",
    "slug": "arendehantering",               // valfritt: adressen /applikationer/arendehantering
    "team": "Team 1",
    "object": "Område A",
    "devOpsUrl": "https://dev.azure.com/exempel/arendehantering",
    "description": "Handläggning av ärenden.",
    "projKod": "994144IT",                    // valfritt (v1.12): applikationens egen projektkod
    "projKodDescription": "Förvaltningsprojektet.", // valfritt (v1.12): beskrivning av projektkoden
    "fields": { "Ramverk": ".NET 10", "Databas": "SQL Server" }, // fältnamn → värde, tomt värde tar bort
    "contactsIt": [{ "name": "Kalle Anka", "role": "Utvecklare", "email": "kalle@exempel.se" }],
    "contactsBusiness": [{ "name": "Karin Holm" }]  // listorna ersätter kontaktpersonerna när de är med
  }
],
"assignments": [
  {
    "name": "UppdragX",
    "timeCodes": [
      { "projKod": "71420", "vhtKod": "3120", "specKod": "0418", "label": "Utveckling", "isDefault": true }, // label: beskrivning, en del av koden
      { "projKod": "71420", "vhtKod": "3120", "specKod": "0419", "label": "Förvaltning",
        "description": "Fel och driftstöd." }  // description: valfri anteckning (v1.12)
    ],
    "applications": ["Ärendehantering"]       // applikationerna med namn
  }
]
```

Tidkoderna skrivs som text så att nollor först behålls. Samma regler som i appen gäller: siffror och bokstäver
A–Z i alla delar, till exempel 994144IT IT20, som sparas med versaler (VHTKod och SpecKod från v1.12.1), ProjKod och VHTKod måste finnas (SpecKod är valfri från v1.9, utelämna den eller lämna den tom) och samma tidkod inte på två
uppdrag. På samma uppdrag kan koden finnas flera gånger om `label` skiljer (v1.14.1). Värden i listfält som inte finns läggs till i listan.

## Kompetensbehov på uppdrag (från v1.37)

Ett uppdrag kan ha `skills`: kompetenser ur katalogen som uppdraget behöver. `required: true` betyder Måste, annars Bra
att ha. En kompetens som inte finns läggs till i katalogen, och andra stavningar blir samma kompetens. Finns listan
ersätter den uppdragets behov, saknas den lämnas behoven orörda. Högst 30 per uppdrag.

```jsonc
"assignments": [
  { "name": "UppdragX", "skills": [{ "name": "C#", "required": true }, { "name": "Vue" }] }
]
```

Applikationens `projKod` (v1.12) följer samma regler som ProjKod men är inte en tidkod och kopplar inte till något
uppdrag. Utelämnad lämnas den orörd, tom text tar bort den. `projKodDescription` kräver en `projKod`. Beskrivningarna
får vara högst 500 tecken.

Förvaltningsobjekt och projekt i `objects` kan ha en grund-tidkod, `timeCode` (v1.12). Den gäller för uppdragen i
objektet som inte har en egen tidkod. Samma regler som uppdragens tidkoder: `projKod` och `vhtKod` behövs, `specKod`
och `description` är valfria. Utelämnad lämnas den orörd, en helt tom kod tar bort den.

```jsonc
"objects": [
  {
    "name": "Projekt Nova", "type": "Projekt",
    "timeCode": { "projKod": "90210", "vhtKod": "4100", "specKod": "", "description": "Uppdrag utan egen tidkod rapporterar här." }
  }
]
```

## Livscykel och uppgraderingar (från v1.9)

Ett listfält kan ha `lifecycle`: livscykeln för de värden som inte är aktuella eller som har ett datum när supporten
upphör. Värden som saknas i listan läggs till. Ett uppdrag kan ha `upgrade`: vilket värde uppdraget uppgraderar från.
Värdet måste finnas i fältet.

```jsonc
"applicationFields": [
  {
    "name": "Ramverk",
    "lifecycle": [
      { "value": ".NET 8", "status": "Aktuell", "supportEndsOn": "2026-11-10" },  // blir Ej supporterad efter datumet
      { "value": ".NET Framework 4.8", "status": "Utgaende" }                      // Aktuell, Utgaende eller EjSupporterad
    ]
  }
],
"assignments": [
  { "name": "Migrering till .NET 10", "upgrade": { "field": "Ramverk", "value": ".NET 8" } }
]
```

`status` tål å/ä/ö och mellanslag ("Utgående", "Ej supporterad"). Ett tomt `supportEndsOn` tar bort datumet, och en
del som saknas lämnar livscykeln orörd. Exporten tar bara med värden som inte är aktuella eller som har ett datum.

### Koppling till endoflife.date (från v1.24)

Ett fält kan följa en produkt på [endoflife.date](https://endoflife.date) med `eol.product`, och då är varje värde en
version av den. Ett värde kan också kopplas för sig med `eol` i `lifecycle`. `paused` betyder att admin har tagit över
datumet (det hämtas inte), och `ignore` att värdet sätts för hand med flit och inte ska markeras som otolkat.

```jsonc
"applicationFields": [
  { "name": "Node-version", "eol": { "product": "nodejs" } },
  {
    "name": "Ramverk",
    "lifecycle": [
      { "value": ".NET 8", "eol": { "product": "dotnet", "release": "8.0" } },
      { "value": ".NET 10", "supportEndsOn": "2029-01-01", "eol": { "product": "dotnet", "release": "10.0", "paused": true } },
      { "value": "Eget ramverk", "eol": { "ignore": true } }
    ]
  }
]
```

En tom `product` tar bort kopplingen. Datumen hämtas inte vid importen, utan nästa gång någon trycker Hämta från
endoflife.date under Admin › Applikationsfält. Exporten tar med kopplade värden och värden som admin tagit över eller
markerat.

I Excel har uppdragsfilen kolumnerna Tidkod och Applikationer sist, med flera värden åtskilda av semikolon. Registret
laddas ner som en egen Excel-fil med en rad per applikation och uppdrag, och den kan klistras in igen under
Applikationer → Importera från Excel.

## Kontaktpersoner (från v1.14)

Delen `contacts` är kontaktregistret under Admin › Kontaktpersoner. Kontaktpersonerna kopplas på **namnet** till
teamledare (`lead`), objektägare (`owner`), beställare (`requester`), ansvariga (`responsible`) och applikationernas
kontaktpersoner (`contactsIt`, `contactsBusiness`), som fortfarande skrivs som text. `substitute` är ersättarens namn,
och ersättaren ska också finnas bland kontaktpersonerna, i filen eller redan i appen. Ordningen i filen spelar ingen roll.

```jsonc
"contacts": [
  { "name": "Maria Lund", "role": "Förvaltningsledare", "organization": "Verksamhetsstöd", "email": "maria.lund@exempel.se" },
  {
    "name": "Karin Holm", "role": "Objektägare", "organization": "Verksamhetsstöd",
    "email": "karin.holm@exempel.se", "phone": "010-123 45 67",
    "substitute": "Maria Lund"      // har ersättare; "" tar bort ersättaren
  }
]
```

Fält som saknas lämnas orörda och tom text tar bort värdet. En kontaktperson kan inte vara sin egen ersättare, och
ersättarna får inte gå i ring (A ersätts av B som ersätts av A).

## Sysselsättning i perioder (från v1.15)

En resurs kan ha `employmentPeriods`: perioder med en annan sysselsättningsgrad än `employmentPercent`, som är den
ordinarie graden. Finns listan med ersätter den resursens alla perioder, en tom lista tar bort dem och saknas den
lämnas perioderna orörda.

```jsonc
"resources": [
  {
    "name": "Kalle Anka",
    "employmentPercent": 100,                 // ordinarie grad, gäller utanför perioderna
    "employmentPeriods": [
      { "startDate": "2027-03-15", "endDate": "2027-08-31", "percent": 75, "note": "Föräldraledig 25 %" },
      { "startDate": "2028-01-01", "percent": 80 }  // utan endDate: tills vidare
    ]
  }
]
```

`startDate` och `percent` (0–100) krävs. `endDate` får inte vara före `startDate`. Perioderna får inte överlappa och
det får vara högst 20. `note` är valfri, högst 100 tecken, och syns bara för planerare, admin och personen själv.

## Kompetenskatalog (från v1.16)

Kompetenserna i `profile.skills` kopplas till kompetenskatalogen (Admin › Kompetenser). En annan stavning sparas
med katalogens namn, och en kompetens som inte finns läggs till. Delen `skills` beskriver själva katalogen: kategori
och andra stavningar.

```jsonc
"skills": [
  { "name": "Vue", "category": "Ramverk", "aliases": ["Vue.js"] },
  { "name": "SQL Server", "category": "Data", "aliases": ["MSSQL"] },
  { "name": "Kubernetes", "category": "" }   // "" tar bort kategorin
]
```

Kompetenserna matchas på namnet utan skillnad på versaler, mellanslag, punkt, bindestreck och understreck, och på
andra stavningar, så `Vue.js` och `VueJS` räknas som samma stavning. Skiljer sig bara skrivsättet, till exempel `vue` mot `Vue`, får katalogen filens skrivsätt och
personerna som har kompetensen får det nya namnet. `aliases` läggs till de andra stavningar som redan finns. En
stavning som används av en annan kompetens ger ett fel – slå ihop dem i Admin › Kompetenser i stället. Namn och
stavningar får vara högst 40 tecken och det får vara högst 20 stavningar per kompetens. En kompetens som ingen har
och som saknar kategori och andra stavningar sparas inte.

## Fokusområden (från v1.17)

Delen `focusAreas` beskriver fokusområdena och vilka som är områdesansvariga. Personernas egna val står i
`profile.focusAreas`.

```jsonc
"focusAreas": [
  { "name": "Frontend", "description": "Webbgränssnitt, komponenter och designsystem.", "responsible": ["Johan Ek"] },
  { "name": "Arkitektur", "description": "Helheten, riktlinjer och tekniska vägval." },
  { "name": "Mainframe", "isActive": false }   // finns kvar men kan inte väljas
]
```

- Områdena matchas på namnet utan skillnad på versaler. Finns det inte skapas det sist i listan. Namnet får vara
  högst 40 tecken och beskrivningen högst 200. `description` och `isActive` ändras bara när de finns med.
- `responsible` ersätter de områdesansvariga när den finns med. Namnen är resursernas namn, också resurser i samma
  fil. Den som inte längre är ansvarig behåller området som fokusområde. En resurs som inte finns ger ett fel.
- `profile.focusAreas` sätter personens egna fokusområden, i den ordningen, med namn eller adress (`ux-och-tillganglighet`).
  Områden personen är ansvarig för behålls och räknas in bland de tre. Okända eller inaktiva områden och fler än
  tre ger ett fel. Utelämnad lämnar personens fokusområden orörda, och `[]` tar bort de egna.
- Exporten skriver bara de egna i `profile.focusAreas`. Det personen är ansvarig för står i `focusAreas[].responsible`.

## Kompetensmatris (från v1.19)

Delen `competencyModel` beskriver kompetensmatrisens träd och kurser. Exporten skriver hela matrisen.
Kompetensplanerna (v1.20), planperioderna och Mina anteckningar ingår inte i JSON-exporten. De är personliga och finns bara i databasen och i säkerhetskopian.

```jsonc
"competencyModel": {
  "nodes": [   // i dokumentordning: området ovanför står alltid före
    { "id": "12", "title": "Utvecklare" },
    { "id": "13", "parentId": "12", "title": "Grunder i C#", "priority": "Hög", "keyCompetency": true,
      "competencyType": "Kärnkompetens", "skills": ["C#"], "focusArea": "Backend",
      "description": "<p>Språket och plattformen.</p>", "links": [{ "label": "Docs", "url": "https://learn.microsoft.com" }] }
  ],
  "courses": [
    { "id": "3", "nodeId": "13", "title": "Async/await", "start": "2026-12-15T13:00:00", "end": "2026-12-15T15:00:00",
      "url": "https://teams.microsoft.com/…", "teacherResource": "Kalle Anka" }
  ]
}
```

- `id` matchas mot det gamla id:t från importen och mot appens eget id. Finns det inte skapas området. Importen lägger
  till och uppdaterar, men tar inte bort något. Ordningen bland syskonen följer filen.
- `priority`: Hög, Medel, Låg, Ingen (eller 1, 2, 3, 0). Exporten skriver `Hog`, `Medel`, `Lag` och `Ingen`. `skills` är namn i kompetenskatalogen och `focusArea` ett
  fokusområdes namn. Okända namn ger ett fel. En okänd `competencyType` läggs till i inställningarna.
- `teacherResource` är en resurs namn, `teacher` en fritext. En nyckelkompetens får inte ligga under en annan.

## Två sätt att använda filen

**A. Fyll en befintlig installation (rekommenderas när du itererar).** Appen ska köra. Torrkörning först:

```powershell
.\scripts\local.ps1 import data-lokal\verksamhet.json
```

Ser det bra ut, spara på riktigt:

```powershell
.\scripts\local.ps1 import data-lokal\verksamhet.json apply
```

Skriptet frågar efter admin-inloggning. Samma sak finns i API:t: `POST /api/import/json?dryRun=false` (Admin).

**B. Börja från noll med din data istället för demodata.** Tar backup, raderar databasen och läser in filen:

```powershell
.\scripts\local.ps1 load data-lokal\verksamhet.json
```

Det första adminlösenordet blir `admin` (eller `$env:ADMIN_PASSWORD`) och måste bytas. I produktion används miljövariabeln
`SEED_FILE=/data/seed.json`: filen läses in bara när databasen är tom och ignoreras annars.

## Arbeta i gränssnittet och i JSON om vartannat

*Admin → Import/export → Exportera → Verksamhetsdata (JSON)* ger en fil i exakt samma format som importen läser
(alla team, resurser inkl. frånvaro, objekt, uppdrag och fördelning för alla år). Redigera den och läs in den igen under
*Importera JSON* (förhandsgranska, sedan Importera), eller med `local.ps1 import`. Via API: `GET /api/export/dataset.json`.

Tänk på att:

- **Byter du namn** på en resurs, ett uppdrag eller ett objekt i JSON skapas en *ny* post (matchningen sker på namn).
  Byt namn i gränssnittet istället, eller exportera på nytt efteråt.
- **Borttagna rader i JSON raderas inte** i appen. Vill du ta bort något gör du det i gränssnittet, eller sätter `"isActive": false`
  på team, resurser och objekt.
- Fördelning och ändringsloggens historik följer med som den är; importen loggar en rad i ändringsloggen.
- Ta en backup (`local.ps1 backup`) innan stora importer.

## Gott råd

- **Spara filen i git** (men inte persondata du inte får lägga där; håll då repot privat eller `data-lokal/` utanför versionshantering).
  `data-lokal/` är inte ignorerat av git, lägg till den i `.gitignore` om innehållet är känsligt.
- Du kan även lägga in data direkt i appens Admin-vyer eller klistra in från Excel (*Admin → Import*). JSON är bäst för
  grunddata (resurser, objekt, uppdrag, estimat); Excel-inklistring passar fördelningen.
- För att få ut befintlig data: *Admin → Export* (CSV) och *Säkerhetskopia* (hela databasen).
