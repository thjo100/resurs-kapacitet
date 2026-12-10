# Plan: sysselsättning i perioder, kompetenskatalog och fokusområden

Status 2026-12-10: **förslag, inget är byggt.** Punkterna under Att besluta ska stämmas av innan bygget börjar.

Senaste release när planen skrevs: v1.14.2. Planen ger tre releaser, v1.15–v1.17, och **inga breaking changes**. Releaserna hänger inte ihop och kan byggas i en annan ordning.

## Bakgrund

Önskemål:

- Sysselsättningsgraden ska kunna variera under året, med en eller flera perioder med olika procent. Till exempel föräldraledig på 25 % mars–augusti, eller 80 % tills vidare från januari.
- Kompetenserna som personerna skriver in på sin sida ska lagras så att det går lätt att filtrera på dem. Andra ska snabbt kunna välja bland alla kompetenser som redan finns.
- Den som har ett expertområde inom utveckling ska kunna ange det. Arbetsnamn: inriktning, fokusområde eller områdesansvarig. Namnet är inte bestämt.

## Så fungerar det i dag

- **Sysselsättning:** `Resource.EmploymentPercent` är ett enda värde (0–100) för all tid. `CapacityCalculator.ForYear` räknar (egen kapacitet ?? standard) × sysselsättningsgrad × månadsfaktor × planeringstak. En kapacitetsavvikelse (`CapacityOverride`, frånvaro i timmar) ersätter värdet en viss månad. Är personen anställd någon dag i månaden räknas hela månaden.
- En period med annan grad går i dag bara att lägga in som frånvaro i timmar, månad för månad. Timmarna måste då räknas ut för hand och räknas inte om när inställningarna ändras. Dessutom syns perioden som frånvaro.
- **Kompetenser:** `Resource.Skills` är text med en kompetens per rad (högst 30 per person, högst 40 tecken). Dubbletter tas bara bort inom samma person, så "Vue", "Vue.js" och "vuejs" räknas som tre olika kompetenser. Förslagen på Redigera min sida visar högst sex vanliga kompetenser i det egna teamet. Utvecklare (`/utvecklare`) söker med fritext i allt, så "Java" hittar också "JavaScript". Taggarna på personsidan länkar till `/sok`.
- **Expertområde:** finns inte. Det närmaste är fältet Roll / kompetens på resursen (t.ex. Systemutvecklare).

## Beslut och tolkningar (förslag)

### Sysselsättning

- **Ordinarie grad och perioder.** `EmploymentPercent` finns kvar och betyder *ordinarie* sysselsättningsgrad. En period har från-datum, till-datum (tomt betyder tills vidare), procent och en valfri anteckning. Utanför perioderna gäller den ordinarie graden. En bestående ändring blir en period utan slutdatum. Fördelen är att befintliga data, API:t och JSON betyder samma sak som förut, och att en äldre version räknar med den ordinarie graden efter en rollback.
- Perioder får inte överlappa varandra. Backend kontrollerar det och ger ett tydligt felmeddelande.
- **Datum, inte bara månader.** En period kan börja mitt i en månad. Månadens grad blir ett medelvärde viktat på vardagar (måndag–fredag). Helgdagar ingår inte i beräkningen, eftersom de redan finns i månadsfaktorerna. I formuläret föreslås den 1:a och den sista i månaden, så de flesta perioder blir hela månader.
  - Exempel: ordinarie 100 % och 75 % från 15 mars 2027. Mars har 23 vardagar, varav 10 före den 15:e. Graden blir (10 × 100 + 13 × 75) / 23 ≈ 85,9 %. Kapaciteten blir 160 × 0,859 × 1,0 × 0,9 ≈ **124 h**, i stället för 144 h vid 100 % och 108 h vid 75 %.
- **Det här gäller först:** kapacitetsavvikelse (frånvaro i timmar), sedan period och sist ordinarie grad. Frånvaron fungerar som förut.
- Procenten är 0–100, som i dag. 0 % betyder tjänstledig. Timmar som planeras en sådan månad blir kraftigt överbelagda, som när kapacitet saknas i dag.
- Där sysselsättningsgraden visas (teamsidan, personsidan, planeringen) visas den grad som gäller i dag. En kommande ändring visas också, t.ex. "80 % · 100 % från 1 jan 2027".
- **Anteckningen kan vara känslig** (t.ex. föräldraledig eller sjukskriven på deltid). Den visas bara för planerare, admin och personen själv. Procenten visas för alla som i dag.

### Kompetenser

- **En gemensam katalog.** Kompetenserna sparas i tabellen `Skills` och kopplas till personerna (`ResourceSkills`). Listan är öppen. Den som skriver en ny kompetens lägger till den i katalogen, och planerare och admin städar listan genom att byta namn, slå ihop och sätta kategori. Önskemålet är att välja bland det som andra har skrivit, inte bland en lista som admin måste fylla i i förväg.
- **Olika stavningar blir samma kompetens.** Kompetenser jämförs på en nyckel: gemener, utan mellanslag, punkter, bindestreck och understreck. Då blir "Vue.js", "VueJS" och "vue js" samma kompetens. När två kompetenser slås ihop sparas den ena som **alias**. Skriver någon aliaset senare blir det rätt kompetens direkt. Samma nyckel finns i `Services/SkillCatalog.cs` och `frontend/src/utils/skills.js`, som `Contacts.Key` och `contactKey`.
- **Textkolumnen finns kvar.** `Resource.Skills` skrivs fortfarande, med katalogens namn, en per rad. Då fungerar en äldre version efter en rollback. Vid start jämför appen texten med kopplingarna och bygger om kopplingarna där de skiljer sig. Det tar hand om både första uppgraderingen och ändringar som gjorts i en äldre version. Texten vinner, eftersom den nya versionen alltid skriver båda.
- En kompetens som ingen längre har, och som saknar kategori och alias, tas bort automatiskt. Då växer katalogen inte med stavfel. Kompetenser som admin har ordnat finns kvar.
- **Filtret är exakt och går på katalogen, inte på fritext.** Fritextsökningen finns kvar.
- Den som döljer Kompetenser på sin sida visas inte i filter, antal eller sammanställningar för andra. Antalet under Admin › Kompetenser räknar alla, så att man ser vad en sammanslagning påverkar.

### Fokusområde (förslag på namn)

- **Rekommendation:** fältet heter **Fokusområde**. Den som formellt ansvarar för ett område märks som **Områdesansvarig**. Det är två olika saker:
  - *Fokusområde* är vad du är bäst på och kan få frågor om. Du väljer det själv, och det är frivilligt.
  - *Områdesansvarig* är ett uppdrag som planerare eller admin ger, t.ex. att ansvara för riktlinjerna inom Frontend.
- "Inriktning" låter som en utbildning, och "expertområde" passar inte alla som har ett fokus. Därför föreslås de inte. Namnet står bara i gränssnittets texter. I API:t och JSON heter fältet `focusAreas` och flaggan `isResponsible`, så namnet kan bytas senare utan migrering.
- Fokusområden är en **kort lista som admin håller**, t.ex. Frontend, Backend, Integration, Arkitektur, Säkerhet, Test, Data, DevOps och drift, UX och tillgänglighet. Skillnaden mot kompetenser är att fokusområdena är få, breda och stabila, medan kompetenserna är många och specifika.
- En person har 0–3 fokusområden. Ett område kan ha flera områdesansvariga, t.ex. en ordinarie och en ersättare.

## Faser

### Steg 0 · Förankra

- Gå igenom punkterna under Att besluta med teamledarna. Fråga HR om vem som får se anteckningarna om ledighet.
- Om det behövs: skisser i samma Design canvas som förra planen. Det gäller redigering av perioder, kompetensväljaren, filtret i Utvecklare och Admin › Kompetenser.
- Ingen kod ändras.

### v1.15 · Sysselsättning i perioder (storlek: liten–medel)

Innehåll:

- **Redigera perioderna** på två ställen. Båda använder samma komponent (`components/EmploymentEditor.vue`):
  - Admin › Resurser: under Sysselsättningsgrad, som byter namn till Ordinarie sysselsättningsgrad. Ny fälttyp `employment` i `CrudSection.vue`.
  - Planeringen: dialogen Kapacitet / frånvaro (klicka på kapacitetsraden) får länken *Ändra sysselsättningsgrad…*. För planerare.
- **Editorn** har en rad per period: Från, Till (tomt = tills vidare), %, Anteckning och ta bort. Under raderna finns en förhandsvisning av årets tolv månader med grad, kapacitet före och efter, och planerade timmar. Månader som blir överbelagda av ändringen markeras.
- **Visning:**
  - Planeringen: i resursens rubrik står "75 %", eller "75–100 %" om graden varierar under året. Ett verktygstips listar perioderna. Kapacitetsceller med annan grad än den ordinarie får en egen markering, skild från frånvarons prick, och ett verktygstips: "Sysselsättning 75 % (föräldraledig)".
  - Admin › Resurser: kolumnen Syss. visar graden i dag och har en ikon med verktygstips när det finns perioder.
  - Personsidan (Fakta) och teamsidan visar graden i dag och nästa ändring.
- Ändringar loggas med typen Kapacitet och resursens id, så att de syns på personsidan, t.ex. "Kalle Anka: sysselsättning 75 % 2027-03-15 – tills vidare lades till". Anteckningen tas inte med i loggen. Ändringar och borttagningar loggas med före och efter.
- En ändring i planeringen kan ångras som en ändring av frånvaron (steg i `utils/history.js`).

Datamodell, bara tillägg:

- `EmploymentPeriod`: `Id`, `ResourceId` (tas bort med resursen), `StartDate`, `EndDate` (valfri), `Percent`, `Note` (valfri, högst 100 tecken). Index på `ResourceId`.
- Migrering `Sysselsattningsperioder`.

Beräkning:

- `Services/Employment.cs` och `frontend/src/utils/employment.js` har samma regel och samma testfall, som `Lifecycles.cs` och `lifecycle.js`. Funktionen tar ordinarie grad, perioder, år och månad och ger procent som decimaltal.
- `CapacityCalculator.ForYear` får perioderna som en valfri parameter, på samma sätt som avvikelserna. Formeln är annars oförändrad.
- De som anropar `ForYear` läser in perioderna: `PlanningService`, `LoadWindow` i `Pages.cs` och `MasterDataEndpoints`.
- `demo/mockApi.js` räknar likadant genom att importera `utils/employment.js`.

API:

- `ResourceDto` får `EmploymentPeriods` och `EmploymentByMonth` (12 heltal, avrundad procent per månad för året). Båda läggs sist.
- `PUT /api/resources/{id}/employment` (Planner) ersätter hela listan. Den kontrollerar procent, datum (till får inte vara före från) och överlapp.
- `ResourceRequest` får en valfri `EmploymentPeriods`. Null lämnar perioderna orörda, så att formuläret under Admin sparar i ett anrop och äldre klienter inte tar bort något.
- `TeamMemberDto` och `PersonPageDto` får `EmploymentNow` och `EmploymentPeriods`. `EmploymentPercent` betyder fortfarande den ordinarie graden. Anteckningen skickas bara till dem som får se den.

Import och export:

- JSON: valfri `employmentPeriods` på resurser, t.ex. `[{ "startDate": "2027-03-15", "endDate": "2027-08-31", "percent": 75, "note": "Föräldraledig" }]`. Finns den ersätter den personens perioder. Saknas den lämnas perioderna orörda. Den finns med i exporten.
- Excel: oförändrat. Kapaciteten är redan omräknad.
- Demodata: en person med en period, så att det syns i demoläget.

Tester:

- Enhetstester av beräkningen: period mitt i en månad, period utan slut, avvikelse före period, ordinarie grad utanför perioderna, 0 %.
- API: överlapp och ogiltiga datum stoppas, Läsare får inte ändra, ändringen loggas och anteckningen döljs för andra.
- JSON fram och tillbaka.
- Vitest för `utils/employment.js` med samma fall som backend.

Rollback till v1.14 går bra. Den äldre versionen läser inte `EmploymentPeriods`, så kapaciteten räknas med den ordinarie graden tills man uppgraderar igen. Perioderna finns kvar i databasen.

Att besluta:

- Datum eller bara hela månader? Förslaget är datum som viktas på vardagar.
- Ska anställningens start- och slutdatum också viktas på vardagar? I dag räknas hela månaden. Förslaget är ja, i samma release, eftersom det är samma beräkning och annars blir det olika regler för perioder och anställning. Det ändrar kapaciteten för personer som börjar eller slutar mitt i en månad, så det ska stå i Nyheter.
- Vem får ändra? Förslaget är planerare och admin, som för frånvaron. I dag får bara admin ändra sysselsättningsgraden.
- Vem får se anteckningen? Förslaget är planerare, admin och personen själv.

#### Så blev det i v1.15

Byggt enligt planen, med förslagen i Att besluta som beslut tills teamledarna har svarat på frågorna nedan:

- Datum som viktas på vardagar. Anställningens start- och slutdatum viktas också på vardagar, och det står i Nyheter. En person som börjar söndag 15 mars 2026 får 12 av 22 vardagar av marskapaciteten, i stället för hela månaden.
- Planerare och admin får ändra perioderna. Den ordinarie graden ändras bara av admin, under Admin › Resurser.
- Anteckningen visas för planerare, admin och personen själv. Den tas aldrig med i ändringsloggen, eftersom loggen kan läsas av fler.
- En avvikelse gäller bara en månad då personen är anställd någon vardag. Förut kunde en avvikelse ge kapacitet utanför anställningen.

Avvikelser från planen:

- JSON använder `startDate` och `endDate` i stället för `from` och `to`, som resursens egna datumfält.
- `ResourceDto` har ingen `EmploymentByMonth`. Webbläsaren räknar graden per månad med `utils/employment.js` från `EmploymentPeriods`, och kapaciteten kommer som förut från backend.
- `TeamMemberDto` fick bara `EmploymentNow`. Perioderna finns på personsidan (`PersonPageDto.EmploymentPeriods`).
- Högst 20 perioder per resurs.

### v1.16 · Kompetenskatalog och filter (storlek: medel)

Innehåll:

- **Kompetensväljaren** på Redigera min sida (`components/SkillPicker.vue`):
  - Medan man skriver visas träffar i hela katalogen, i namn och alias, med antal personer och kategori: "Vue · 7 personer". Enter väljer den markerade träffen. Finns ingen träff kan man välja *Lägg till "Blazor" som ny kompetens*.
  - Skriver man en annan stavning av en kompetens som finns (t.ex. "vuejs") väljs den som finns, och under fältet står "Sparas som Vue".
  - Man kan klistra in flera kompetenser med komma eller radbrytning, som i dag.
  - Under fältet: *Vanliga i teamet* (som i dag) och *Bläddra bland alla (84)*. Bläddra fäller ut hela katalogen grupperad på kategori och sorterad på hur vanliga kompetenserna är. Den har en egen sökruta, och man klickar på en kompetens för att välja den.
  - Högst 30 kompetenser och 40 tecken, som i dag.
- **Utvecklare** (`/utvecklare`):
  - Nytt filter Kompetens med flera val. Det använder samma väljare, men utan Lägg till ny. Den som visas måste ha alla valda kompetenser. Filtret ligger i adressen (`?kompetens=Vue&kompetens=.NET`), så att listan kan delas.
  - Raden *Vanligast i urvalet* visar de tolv vanligaste kompetenserna bland personerna som visas, med antal. Klickar man på en läggs den till i filtret.
  - Valda kompetenser markeras på korten och visas först.
- **Personsidan:** en klickad kompetens leder till `/utvecklare?kompetens=Vue` i stället för `/sok`.
- **Sök:** ny grupp Kompetenser, t.ex. "Vue · 7 personer", som leder till Utvecklare med filtret.
- **Admin › Kompetenser** (planerare och admin):
  - Tabell med namn, kategori, andra stavningar (alias) och antal personer, med länk till Utvecklare.
  - Byt namn, sätt kategori, slå ihop med en annan och ta bort. Den som tas bort försvinner från alla personer efter en fråga som säger hur många det gäller.
  - Överst listas *Liknande namn*, kompetenser med nästan samma nyckel (t.ex. "Typescript" och "TypeScript 5"). Varje par har en knapp för att slå ihop.
  - Allt loggas med typen Kompetens, t.ex. "Kompetensen VueJS slogs ihop med Vue (3 personer)".
- **Teamsidan** (KAN, om det finns tid): kortet *Kompetenser i teamet* med antal.

Datamodell, bara tillägg:

- `Skill`: `Id`, `Name` (unikt utan hänsyn till versaler), `Key` (unik), `Category` (valfri, högst 40 tecken), `CreatedAt`.
- `SkillAlias`: `Id`, `SkillId`, `Name`, `Key` (unik).
- `ResourceSkill`: `ResourceId`, `SkillId` (primärnyckel tillsammans), `SortOrder`.
- `Resource.Skills` finns kvar och hålls i takt med kopplingarna.
- Migrering `Kompetenskatalog`. Innehållet förs över vid start av `SkillCatalog.SyncAsync` (se Beslut), inte med SQL i migreringen, så att samma regel för nycklar används. Används flera stavningar av samma kompetens väljs den vanligaste. Överföringen loggas på en rad, t.ex. "Kompetenskatalogen skapades: 42 kompetenser från 18 personer".

API:

- `GET /api/skills`: namn, kategori, alias och antal. Öppet för läsning, som de andra läs-API:erna. Antalet räknar bara personer vars kompetenser den som frågar får se.
- `PUT /api/skills/{id}` (byt namn, kategori, alias), `POST /api/skills/{id}/merge` (`{ intoId }`) och `DELETE /api/skills/{id}`. Alla kräver Planner.
- `PUT /api/people/{id}/profile` är oförändrat. `skills` är fortfarande en lista med text, och servern kopplar texten till katalogen och lägger till nya kompetenser. Äldre klienter fungerar alltså.
- `PersonCardDto` och `PersonPageDto` är oförändrade och använder katalogens namn. Filtret i Utvecklare körs i webbläsaren, som i dag, eftersom hela listan redan hämtas.

Import och export:

- JSON: ny valfri del `skills` med `[{ "name": "Vue", "category": "Ramverk", "aliases": ["Vue.js", "VueJS"] }]`. `profile.skills` är oförändrad och kopplas till katalogen vid import. Importen tar inte bort något.
- Excel: oförändrat.

Tester:

- Nyckeln och kopplingen till katalogen: alias, versaler och skiljetecken.
- Synkroniseringen vid start, både första gången och efter ändringar i en äldre version.
- Sammanslagning: personer som har båda kompetenserna får en, och ordningen behålls.
- Dolda kompetenser räknas inte för andra.
- Behörigheter och loggning.
- JSON fram och tillbaka.
- Vitest för `utils/skills.js` och filtret i `utils/people.js`.

Rollback till v1.15 går bra. Den äldre versionen läser `Resource.Skills` som förut. Ändras kompetenser i den äldre versionen byggs kopplingarna om vid nästa uppgradering.

Att besluta:

- Öppen lista som städas (förslaget), eller en fast lista som bara admin fyller på?
- Ska filtret kräva *alla* valda kompetenser (förslaget) eller *någon av* dem?
- Vilka kategorier ska finnas från start? Förslag: Språk, Ramverk, Plattform och moln, Data, Test, Metod, Verksamhet och Övrigt.
- Behövs en nivå per kompetens, t.ex. Grund, Erfaren och Expert? Förslaget är inte nu. Den kan läggas till senare som en valfri kolumn i `ResourceSkills`.

#### Så blev det i v1.16

Byggt enligt planen, med förslagen i Att besluta som beslut tills teamledarna har svarat på frågorna nedan:

- En öppen lista. Den som skriver en kompetens som inte finns lägger till den, och planerare städar under Admin › Kompetenser.
- Filtret i Utvecklare kräver alla valda kompetenser.
- Kategorierna från start är förslaget: Språk, Ramverk, Plattform och moln, Data, Test, Metod, Verksamhet och Övrigt. Andra kategorier går att skriva in.
- Ingen nivå per kompetens.

Avvikelser från planen:

- Ingen endpoint för att skapa en kompetens under Admin. Kompetenser kommer från personsidorna och JSON-importen, och en kompetens som ingen har tas bort automatiskt, utom om den har en kategori eller andra stavningar.
- `GET /api/skills` ger `people`, aktiva som inte döljer sina kompetenser, till alla. Planerare får också `total`, alla som har kompetensen. Kompetenser utan personer, kategori och stavningar visas bara för planerare.
- Byter man namn så att bara skrivsättet ändras (`Typescript` till `TypeScript`) får alla personer det nya namnet. Det gäller också JSON-importen, där filens skrivsätt vinner. När nyckeln ändras kan det gamla namnet sparas som en annan stavning.
- Vid sammanslagning sparas den sammanslagna kompetensens namn som en annan stavning, så att den som skriver det gamla namnet hamnar rätt.
- Loggraden vid start är "Kompetenskatalogen skapades: …" när ingen person ännu är kopplad, och "Kompetenserna kopplades till katalogen igen för …" när texten har ändrats i en äldre version.
- `Vue.js` och `VueJS` har samma nyckel och är alltså samma stavning. Exemplet i JSON har därför bara `Vue.js`.
- Inte byggt i v1.16.0: teamsidans kort *Kompetenser i teamet* (KAN) och att kunna avfärda ett par i *Liknande namn*. Båda kom i v1.16.1:
  - Kortet visar medlemmarnas kompetenser med antal, vanligast först, och länkar till Utvecklare med teamet och kompetensen. Teamet kan dölja kortet.
  - *Inte samma* sparar paret i en egen tabell (`SkillDistinctPairs`, migrering `OlikaKompetenser`), så att det inte föreslås igen för någon. Det går att ångra. Paren följer med vid sammanslagning men inte i JSON.

### v1.17 · Fokusområden och områdesansvar (storlek: liten)

Innehåll:

- **Admin › Kompetenser** får en del Fokusområden: namn, kort beskrivning, ordning, aktiv och områdesansvariga. De ansvariga väljs bland resurserna.
- **Redigera min sida:** personen väljer 0–3 fokusområden som knappar. Områdesansvarig kan inte sättas här. Den är märkt och sätts av planerare eller admin.
- **Visning:**
  - Fokusområdet står efter rollen på personkorten i Utvecklare och på teamsidan, t.ex. "Systemutvecklare · Frontend".
  - Personsidan visar fokusområdena under Fakta. Områdesansvarig visas som ett märke, t.ex. "Områdesansvarig Frontend".
- **Utvecklare:** filter Fokusområde (`?fokus=frontend`). Med filtret visas de områdesansvariga först.
- **Sök:** ett fokusområde ger en träff, t.ex. "Frontend · områdesansvarig Anna Svensson · 4 personer".

Datamodell, bara tillägg:

- `FocusArea`: `Id`, `Name` (unik), `Slug`, `Description` (valfri), `SortOrder`, `IsActive`.
- `ResourceFocusArea`: `ResourceId`, `FocusAreaId`, `IsResponsible`, `SortOrder`.
- Migrering `Fokusomraden`. Inga fokusområden från start, utom i demodata.

API:

- `GET /api/focus-areas`: öppet för läsning.
- `POST`, `PUT` och `DELETE /api/focus-areas…` kräver Admin.
- `PUT /api/focus-areas/{id}/responsible` (Planner) tar en lista med resursernas id.
- `ProfileRequest` får en valfri `FocusAreas` med namn. Null lämnar dem orörda. `isResponsible` påverkas inte.
- `PersonCardDto`, `TeamMemberDto` och `PersonPageDto` får `FocusAreas` (namn och `isResponsible`).

Import och export:

- JSON: ny valfri del `focusAreas` med `[{ "name": "Frontend", "description": "…", "responsible": ["Anna Svensson"] }]` och `profile.focusAreas` med `["Frontend"]`.
- Excel: oförändrat.

Tester: behörigheter (personen kan inte göra sig själv ansvarig), högst tre per person, filtret och JSON.

Rollback till v1.16 går bra. De nya tabellerna läses inte av den äldre versionen.

Att besluta:

- Namnet. Förslaget är Fokusområde och Områdesansvarig. Alternativen är Inriktning och Expertområde.
- Väljer personen sina fokusområden själv (förslaget), eller sätter planeraren dem?
- Högst tre per person?
- Vilka områden ska finnas från start?

#### Så blev det i v1.17

Byggt enligt planen, med förslagen i Att besluta som beslut tills teamledarna har svarat på frågorna nedan:

- Namnen är **Fokusområde** och **Områdesansvarig**. I API:t och JSON heter fälten `focusAreas` och `isResponsible`.
- Personen väljer själv sina fokusområden, högst tre. Planerare och admin utser områdesansvariga.
- Inga fokusområden från start i drift. Demodatan har de nio förslagen, och admin kan lägga till dem med knappen Lägg till förslagen (`POST /api/focus-areas/suggested`, lägger bara till de som saknas).

Avvikelser från planen:

- Fokusområdena har en egen flik, Admin › Fokusområden, i stället för en del under Kompetenser. Planerare ser fliken och kan bara utse ansvariga. Admin lägger till, ändrar, sorterar (pilar upp och ned, `PUT /api/focus-areas/order`), gör inaktiva och tar bort.
- Ett område personen är ansvarig för räknas in bland de tre, men gränsen blir antalet ansvarsområden om de är fler. Den som slutar vara ansvarig behåller området som vanligt fokusområde.
- Ett inaktivt område syns inte för andra än planerare och admin och går inte att välja. Personernas kopplingar finns kvar och syns igen om området blir aktivt.
- Byter man namn får området en ny adress (`?fokus=`). Gamla adresser sparas inte, eftersom de bara används i filtret.
- Exporten skriver bara personens egna områden i `profile.focusAreas`. De områdesansvariga står i `focusAreas[].responsible`, så att en import av exporten ger samma resultat.
- Teamsidan märker områdesansvariga med en ikon efter namnet, och Utvecklare visar ansvarsområdet som ett märke på kortet.
- Migreringen heter `Fokusomraden` och lägger bara till tabellerna `FocusAreas` och `ResourceFocusAreas`.

## Idéer för senare (ingår inte)

- Sortera eller filtrera resurserna på kompetens när man bemannar ett uppdrag (`AllocationDialog.vue`).
- Kompetensbehov på uppdrag, som matchas mot personerna.
- Kortet *Att hålla koll på* på översikten visar när någons sysselsättning ändras nästa månad.

## Därför blir det inga breaking changes

- **Databasen:** bara nya tabeller. `EmploymentPercent` och `Skills` finns kvar och betyder samma sak, ordinarie grad respektive kompetenserna som text. Migreringarna körs med backup först, som i dag.
- **API:** befintliga anrop svarar som förut. Nya fält är valfria och läggs sist. Utelämnade fält i anrop lämnar data orörda.
- **JSON:** gamla filer importeras som förut. Äldre versioner hoppar över de nya delarna.
- **Excel:** samma kolumner.
- **Beräkningen:** utan perioder blir kapaciteten exakt som i dag, utom för start och slut mitt i en månad om det beslutas (se v1.15).

## Öppna frågor till teamledarna

1. Ändras sysselsättningsgraden oftast vid ett månadsskifte, eller mitt i månaden?
2. Vem ska se anledningen till en lägre grad, t.ex. föräldraledighet?
3. Ska teamledare (planerare) kunna ändra sysselsättningsgraden, eller bara admin?
4. Vill ni välja kompetenser från en lista som alla fyller på, eller från en fast lista?
5. Behövs nivåer på kompetenserna?
6. Vad ska fältet heta: Fokusområde, Inriktning eller Expertområde? Behövs Områdesansvarig som en egen markering?
7. Vilka fokusområden finns i dag, och vem är ansvarig för vilket?

## Fortsätta i en ny session

- Bygg en release per gren och PR och följ `CLAUDE.md`:
  - EF-migrering med namnet ovan.
  - Ny post i `ReleaseNotes.json`.
  - `db.Log(...)` för varje skrivning.
  - Policyerna `Planner` och `Admin`.
  - Designtokens i `tokens.css` och `Expander.vue` för det som fälls ut.
- Gör samma ändringar i demoläget (`frontend/src/demo/mockApi.js`) som i backend.
- Uppdatera `docs/funktionsspec.md` (datamodell och beräkning), `docs/egen-data.md` (JSON) och den här planen med ett avsnitt "Så blev det" per release.
- Låt agenterna `resursplanerare` (beräkningen i v1.15) och `ux-designer` (väljaren och filtret i v1.16) granska innan PR.
