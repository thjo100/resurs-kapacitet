# Plan: teamsidor, personsidor, applikationsregister och tidkoder

Status 2026-12-04: **v1.7 (fas 1) och v1.8 (fas 2) är släppta, v1.9 (fas 3) är byggd** och väntar på test i PR-miljön. UX-skisserna är klara i version 3 och ska stämmas av med teamledarna.

Senaste release när planen skrevs: v1.6.0. Planen ger tre nya releaser, v1.7–v1.9, och **inga breaking changes**.

## Prototyp

UX-skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/DWpyLrAnbk2ppPfxbfVZk6**

Canvasen har tre sidor: **Skisser** (en rad per fas), **Införandeplan** och **Komponenter** (toppmeny och sidomeny). Tryck Play på en skiss för att klicka runt. Under Tweaks går det att växla tema och dölja de lila markeringarna.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1a | `Main.dc.html` | Alla team (`/team`) |
| 1b | `TeamSida.dc.html` | Teamsida (`/team/plattform`), medlemmar länkar till personsidan, uppdrag med tidkod |
| 1c | `TeamRedigera.dc.html` | Redigera teamsidan: adress, färg, länkar, synlighet |
| 1d | `Person.dc.html` | Personsida för Kalle Anka. Tweak: se som Kalle själv eller som kollega |
| 1e | `PersonRedigera.dc.html` | Redigera min sida: bild, omslag, status, Om mig (rich text), kompetenser, vad som visas |
| 1f | `Sok.dc.html` | Sök i allt, grupperat per område, tidkod med kopieringsknapp i träffen |
| 1g | `AdminAnvandare.dc.html` | Användare, rollmatris med Teammedlem, ny användare kopplad till resurs, konton för flera resurser |
| 2a | `Applikationer.dc.html` | Applikationsregistret med kolumnen Uppdrag och tidkod |
| 2b | `AppDetalj.dc.html` | En applikation: uppdrag med tidkoder, grunduppgifter, kontaktpersoner |
| 2c | `UppdragTidkoder.dc.html` | Redigera uppdrag med flera tidkoder (ovanligt fall), kontroller och förhandsvisning |
| 2d | `Import.dc.html` | Importera uppdragsmatrisen från Excel, matchning på tidkod |
| 2e | `AdminFalt.dc.html` | Admin: applikationsfält och livscykel |
| 2f | `ImportExport.dc.html` | Admin: import och export, exempel på ny JSON |
| 3a–3c | `Oversikt.dc.html`, `SkapaUppdrag.dc.html`, `Backlogg.dc.html` | Teknik att uppgradera, skapa uppgraderingsuppdrag, backloggen |
| Plan | `Plan.dc.html` | Införandeplanen |

## Bakgrund

Teamen har uppdragsmatriser med kolumnerna Applikation(Namn), Ramverk, JS-ramverk (Frontend), Node version, Länk till DevOps, Kontaktpersoner IT (personer utanför teamet), Kontaktpersoner Verksamheten, ProjKod, VHTKod, SpecKod och Container.

Önskemål:

- Matriserna hanteras i systemet som ett lätt applikationsregister.
- Varje team får en egen sida med egen adress.
- Varje teammedlem får en personsida som nås genom att klicka på personen och kan göras personlig.
- En ny roll, Teammedlem, som admin skapar.
- ProjKod, VHTKod och SpecKod syns på uppdragen under applikationerna och kan kopieras med en liten knapp.
- En sökruta överst som söker i allt.
- Import och export till JSON och Excel fungerar som förut.
- Inga breaking changes.

## Beslut och tolkningar

- **Tidkod** = ProjKod + VHTKod + SpecKod. Visas som `71420 · 3120 · 0418`.
- Tidkoden sitter på **uppdraget**, inte på applikationen. Ett uppdrag har oftast en tidkod, i sällsynta fall flera. En av dem är standard och visas först. Varje tidkod kan ha en valfri beskrivning, t.ex. "Utveckling" (hette benämning före v1.14.2). Koderna sparas som text så att nollor först behålls.
- En liten **kopieringsknapp** finns överallt där en tidkod visas. Förslag på kopierat format: `71420 3120 0418`. Formatet ska bekräftas.
- Uppdrag och applikationer kopplas **många-till-många**. Oftast har en applikation ett uppdrag, men det kan vara flera (t.ex. förvaltning och vidareutveckling). Ett uppdrag kan gälla flera applikationer (t.ex. Kundportal 2.0 för Mina sidor och Bokning).
- **Teammedlem** = Läsare plus att redigera sin egen personsida. Kontot kopplas till en resurs. Admin skapar kontot, även för flera resurser på en gång. Rollen läggs sist i `UserRole`.
- **Tidrapporter och utfall ingår inte**. Det togs bort helt på användarens begäran. Tidkoderna gör att det kan läggas till senare utan ombyggnad.
- Behörigheter i dag (från koden): CSV-exporterna är öppna för läsning. JSON-export, JSON-import och planeringsimport kräver Admin. Rollmatrisen i skissen 1g följer det.

## Faser

### Steg 0 · Förankra (december–januari)

- Gå igenom skisserna med teamledarna och samla två eller tre riktiga uppdragsmatriser.
- Ingen kod ändras.
- Att besluta: konton med lösenord eller organisationens inloggning, format när tidkoden kopieras, om samma tidkod kan höra till flera uppdrag (i skisserna går det inte).
- Underlag till teamledarna: [`docs/teamledare/Resurs-och-Kapacitet-underlag-teamledare.pdf`](teamledare/Resurs-och-Kapacitet-underlag-teamledare.pdf). Del 1 visar appen (v1.10) med skärmbilder och förklaringar, del 2 är ett ifyllbart underlag: teamsidan, medlemmar, frånvaro, uppdrag med tidkoder, applikationer och frågorna ovan. Se [`docs/teamledare/README.md`](teamledare/README.md).

### v1.7 · Fas 1 · Team, personer och sök (storlek: medel)

Innehåll:

- Teamsidor med egen adress: `/team` och `/team/:slug`.
- Personsidor: `/person/:slug` med bild, omslag (färg och mönster), status ("Just nu"), Om mig med formatering, kompetenser, mina uppdrag med tidkoder, beläggning, fakta och senaste ändringar. Man kommer dit genom att klicka på en medlem.
- Redigera min sida. Personen själv eller admin kan välja vilka delar som visas.
- Sök i allt: sökruta i toppmenyn (Ctrl K), sidan `/sok`. Söker i personer, kontaktpersoner, team, applikationer, uppdrag, tidkoder (även delar), objekt och teknik. Träff i namnet först, sedan tidkoder och teknik, sist fritext. Bara det man har behörighet till.
- Rollen Teammedlem och användaradmin med koppling till resurs.

Datamodell, bara tillägg:

- `Team`: `Slug` (unik), text om teamet, länkar (ny tabell), synlighet.
- `Resource`: `Slug`, status och när den tas bort, Om mig (sanerad HTML), kompetenser, omslag. Bilden ligger i en egen tabell.
- `User`: `ResourceId` (valfri).
- `UserRole`: `Teammedlem` läggs sist. Enum lagras som text, så befintliga rader påverkas inte.

Import och export: valfri del `profile` på resurser i JSON. Profilbilder följer med i backupen men inte i JSON. Excel oförändrat.

Att besluta: får alla se beläggningen på teamsidan, är profilbild frivillig.

Så blev det i v1.7:

- Byggt enligt ovan, med de här avgränsningarna. Tidkoder på personsidan, och applikationer, tidkoder och teknik i sökningen kommer i fas 2.
- Beläggningen visas på teamsidan för alla som får läsa. Planerare kan dölja den, och uppdragen, per team. Profilbilden är frivillig.
- Teamets adress väljs på teamsidan. En persons adress följer namnet. Gamla adresser sparas som alias.
- Planerare med ett konto kopplat till en resurs får redigera sin egen sida. Admin får redigera allas.
- JSON har valfria delar `page` på team och `profile` på resurser (se `docs/egen-data.md`).
- Rollback: en äldre version kan inte läsa konton med rollen Teammedlem. Ändra dem till Läsare innan du går tillbaka till v1.6.

### v1.8 · Fas 2 · Applikationer, uppdrag och tidkoder (storlek: stor)

Innehåll:

- Applikationsregistret med fält som admin styr (Ramverk, JS-ramverk, Node, Container …), filter, gruppering och sök.
- Applikationssida med uppdrag och tidkoder, grunduppgifter och kontaktpersoner IT och verksamheten.
- Tidkoder på uppdrag med kopieringsknapp. Redigering med standardkod, benämning och kontroller: bara siffror, alla tre koderna, inte samma tidkod på två uppdrag.
- Import av uppdragsmatrisen: klistra in, koppla kolumner, granska och provkör. Raden kopplas till det uppdrag som har samma tidkod. Har uppdraget flera tidkoder räcker det att en stämmer.

Datamodell, bara tillägg:

- `Application`: namn, team, objekt, DevOps-länk, beskrivning, aktiv.
- Fält och fältvärden för applikationer.
- Kontaktpersoner för applikationer.
- `ApplicationAssignment`: koppling mellan applikation och uppdrag.
- `AssignmentTimeCode`: `AssignmentId`, `ProjKod`, `VHTKod`, `SpecKod` (text), `Label`, `IsDefault`, `SortOrder`. Unik på de tre koderna.

Import och export:

- JSON: ny del `applications`. Uppdrag får valfria `timeCodes` (lista) och `applications`.
- Uppdrag-Excel (`assignments.csv`): kolumnerna Tidkod och Applikationer läggs sist. Flera värden skrivs med semikolon i samma cell.
- Ny Excel för applikationer med matrisens kolumner, som kan importeras igen.

Att besluta: vem håller registret aktuellt, vilka fält som ska finnas från start.

Så blev det i v1.8:

- Byggt enligt ovan. Registret finns på `/applikationer`, applikationssidan på `/applikationer/:slug` och importen på `/applikationer/importera`.
- Fälten från start är Ramverk, JS-ramverk (Frontend), Node-version och Container, alla listfält. Admin lägger till fler under Admin → Applikationsfält (lista, text eller länk), ändrar ordningen och väljer vilka som visas som kolumn.
- Planerare och admin ändrar applikationer och tidkoder och importerar matrisen. Bara admin kan skapa nya fält, också vid import. Läsare och teammedlemmar ser registret om läsning är öppen.
- Inaktiva (avvecklade) applikationer visas bara för planerare och admin, som inaktiva team och personer.
- Importen ändrar bara kopplade kolumner och tar inte bort något. Tomma celler lämnar värdet orört. Samma applikation på flera rader (en per uppdrag) läggs ihop. Finns inget uppdrag med tidkoden väljer man per rad: skapa uppdrag i backloggen (förval), koppla till ett befintligt uppdrag eller spara utan uppdrag.
- Tidkoden visas med standardkoden först. Har en applikation flera uppdrag visas det första och antalet övriga i registret.
- Excel för registret (`applications.csv`) har en rad per applikation och uppdrag och samma kolumner som importen förväntar sig, så filen kan klistras in igen.
- JSON: `applicationFields` och `applications`, och `timeCodes` och `applications` på uppdrag (se `docs/egen-data.md`).
- Rollback till v1.7 går bra: de nya tabellerna lämnas orörda och används inte av den äldre versionen.

### v1.9 · Fas 3 · Livscykel och uppgraderingar (storlek: liten)

Innehåll:

- Livscykel per tekniskt val: Aktuell, Utgående och Ej supporterad, med slutdatum.
- Varningar på översikten och på applikationen.
- Skapa uppgraderingsuppdrag i backloggen.
- Filtrera backloggen på applikation.

Datamodell: livscykel och slutdatum på fältvärden. JSON: livscykel på fältvärden.

Att besluta: vem bestämmer livscykeln.

Ordning: Fas 3 bygger på applikationsregistret i fas 2.

Så blev det i v1.9:

- Beslut: admin bestämmer livscykeln, under Admin › Applikationsfält. Varje värde i ett listfält har livscykel (Aktuell, Utgående eller Ej supporterad) och ett valfritt datum när supporten upphör.
- Livscykeln som gäller i dag räknas fram: har datumet passerats är värdet ej supporterat, och inom ett år blir ett aktuellt värde utgående. Samma regel finns i `Services/Lifecycles.cs` och `frontend/src/utils/lifecycle.js`. Ett värde som bara är ett versionsnummer visas med fältets namn, till exempel Node-version 20.
- Översikten har kortet Teknik som behöver uppgraderas (bara aktiva applikationer, filter per team) och en rad per applikation under Att hålla koll på när den kör teknik som inte supporteras. Applikationssidan varnar och visar livscykeln i Teknik. Registret färgar värdena och har filtret Bara teknik som behöver uppgraderas (`?uppgradera=1`). Teamsidan visar Teknik att uppgradera.
- Uppgraderingsuppdrag skapas från översikten eller applikationssidan: ett per applikation, per team eller ett samlat, med förslag på vad man uppgraderar till (senaste aktuella värdet i samma familj). Uppdragen läggs i backloggen med status Backlogg, överst eller sist, och kopplas till applikationerna. Finns ett uppgraderingsuppdrag för samma objekt föreslås att applikationen kopplas dit. Toasten har Ångra.
- Uppdraget kommer ihåg vilket värde det uppgraderar (`UpgradeOptionId`). Det visas på backloggkortet, som också visar applikationerna. Backloggen filtreras på applikation (`?app=`).
- API: `GET /api/applications/lifecycle`, `POST /api/applications/upgrades` och `POST /api/applications/upgrades/undo`.
- JSON: `lifecycle` på listfält och `upgrade` på uppdrag (se `docs/egen-data.md`).
- I samma release: SpecKod är valfri, och tidkoden kopieras fält för fält.
- Rollback till v1.8 går bra: de nya kolumnerna är valfria och används inte av den äldre versionen.

### v1.10 · Önskemål efter fas 3 (storlek: liten)

Så blev det i v1.10:

- Menyvalet Utvecklare (`/utvecklare`) visar alla personer som kort med roll, team, Just nu, kompetenser och beläggning de tre kommande månaderna (`GET /api/people`). Sök, filter på team och typ och sortering på namn, team eller mest ledig tid; filtren ligger i adressen. Personsidorna hör till Utvecklare i menyn och brödsmulan.
- Beslut: ledig tid räknas månad för månad, så att en överbelagd månad inte gör nästa mer ledig. Det personen döljer på sin sida döljs också i listan.
- Egna länkar på personsidan (tabellen `PersonLinks`, högst 10). Samma kontroll av adresser som teamlänkarna, och samma redigering (`components/LinksEditor.vue`). `links` i profilen i JSON. Skickar en äldre klient inte med länkarna lämnas de orörda.
- Vyn Uppdrag kan visa en platt lista (Per objekt eller Lista, sparas i webbläsaren) med summa och sortering. Personerna i ett utfällt uppdrag och initialerna länkar till personsidan.
- Rollback till v1.9 går bra: `PersonLinks` är en ny tabell som den äldre versionen inte läser.

### v1.11 · Förslag och uppdragssidan (storlek: liten)

Så blev det i v1.11:

- Knappen Ge förslag i toppen (och i Mer-menyn på mobilen). Alla kan lämna ett förslag, även utan inloggning; typ (Ny funktion, Förbättring, Fel), rubrik, beskrivning, sidan och versionen sparas. Inloggade ser sina förslag med status och svar under Mina förslag. Tabellen `Feedback`, API:t `/api/feedback` (`POST` för alla med en egen gräns på 20 per kvart, `GET /mine` för inloggade, resten bara Admin).
- Admin › Förslag: status Ny → Planerad → Pågår → Klar/Avvisad, svar, Klar i version, ta bort. Kopiera som uppgift ger Markdown som kan klistras in i Claude Code (eller ett ärende) och implementeras direkt; alla öppna kan kopieras eller laddas ned som Markdown. Varje ändring loggas i ändringsloggen (typ Förslag).
- Uppdragssidan `/uppdrag/{id}` (`GET /api/assignments/{id}/page?year=`): nyckeltal, bemanning per månad, fakta, kopplingar (applikationer, team, förvaltningsobjekt), tidkoder och de senaste ändringarna. Visa är standard när man klickar på ett uppdrag; pennan eller Redigera öppnar formuläret.
- Tolkning: "alla tidrapporter som ska kunna kopieras" är uppdragets tidkoder, eftersom tidrapportering inte ingår (se Beslut). Hela koden kopieras som `71420 3120 0418`, Kopiera alla som tabb-separerad text med rubrikrad, så att den kan klistras in i Excel.
- Förslagen ingår inte i JSON-exporten; de följer med i databasbackupen.
- Rollback till v1.10 går bra: `Feedback` är en ny tabell som den äldre versionen inte läser.

### v1.12 · Projektkod på applikationer, grund-tidkod på objekt och projekt (storlek: liten)

Från förslag #1 och önskemål efter det. Så blev det i v1.12:

- ProjKod får ha bokstäver A–Z (`994144IT`) och sparas med versaler, i formuläret, i matrisimporten, i JSON och i sökningen. VHTKod och SpecKod är fortfarande bara siffror, så att ett O i stället för en nolla upptäcks där.
- En applikation kan ha en egen projektkod (`Application.ProjKod`) och en beskrivning av den (`ProjKodDescription`). Tolkning: tidkoden sitter fortfarande på uppdraget (se Beslut). Applikationens projektkod är en egen uppgift som inte kopplar till något uppdrag och inte behöver vara unik. Den visas på applikationssidan och på uppdragssidan under Kopplingar, bredvid förvaltande team.
- En tidkod kan ha en beskrivning (`AssignmentTimeCode.Description`, fritext, högst 500 tecken). Den behövs sällan, så i formuläret klickas den fram med pennan på raden. Ändringsloggen säger bara att en beskrivning ändrats.
- Förvaltningsobjekt och projekt kan ha en grund-tidkod: ProjKod, VHTKod, SpecKod och beskrivning (`WorkObject.ProjKod`, `VhtKod`, `SpecKod` och `CodeDescription`, som ligger i kolumnen `ProjKodDescription`). Samma regler som uppdragens tidkoder, men den behöver inte vara unik. Tolkning: den ärvs bara vid visning. Ett uppdrag utan egen tidkod visar objektets kod märkt "från projektet" eller "från objektet" (`InheritedCode` i sidornas svar). Inget kopieras till uppdraget, så en ändrad grund-tidkod slår igenom direkt, och en egen tidkod på uppdraget gäller alltid före. Kopiera tidkoder tar med den. Excel-exporten och matrisimporten använder bara uppdragens egna tidkoder, eftersom matrisimporten kopplar en tidkod till uppdraget som har den.
- Rubrikerna för sifferkolumner står till höger, ovanför siffrorna.
- Excel-exporten och matrisimporten är oförändrade: kolumnen ProjKod i matrisen är fortfarande tidkoden på uppdraget.
- Rollback till v1.11 går bra: migreringarna (`ProjektkodOchBeskrivning`, `GrundProjektkod`, `GrundTidkod`) lägger bara till valfria kolumner som den äldre versionen inte läser.

**v1.12.1 (rättning):** VHTKod och SpecKod får också ha bokstäver A–Z och sparas med versaler, precis som ProjKod. Beslutet i v1.12 att hålla dem till siffror (för att upptäcka O i stället för 0) ändrades efter återkoppling: koderna är fritext i tidrapporteringen. Gäller formuläret, grund-tidkoden, matrisimporten, JSON-importen och sökningen. Ingen migrering (kolumnerna är redan text), så rollback till v1.12.0 går bra, men en kod med bokstäver i VHTKod eller SpecKod går då inte att spara om utan att ändras.

### v1.14 · Kontaktpersoner med ersättare (storlek: liten)

Önskemål: kontaktpersoner som hanteras på ett ställe, med ersättare som syns överallt. Så blev det i v1.14:

- Ny flik Admin › Kontaktpersoner (planerare och admin) med ett kontaktregister: namn, roll, organisation, e-post och telefon (`Contact`). Kryssrutan Har ersättare visar en lista där ersättaren väljs bland de andra kontaktpersonerna (`Contact.SubstituteId`). En person kan inte vara sin egen ersättare, och ersättarna kan inte gå i ring (A → B → A).
- Tolkning: teamledare, objektägare, beställare, ansvarig och applikationernas kontaktpersoner är fortfarande text och kopplas till registret på namnet (stora och små bokstäver och extra mellanslag räknas lika, `Contacts.Key` och `contactKey`). Inga nya kolumner på de befintliga tabellerna, inga namn behöver rättas först, och man kan fortfarande skriva ett namn som inte finns i registret. Byter man namn i registret ändras namnet överallt där det används.
- Fälten för namnen föreslår kontaktpersonerna (`ContactInput.vue`) och visar roll, organisation och ersättare under fältet. Teamledare och applikationernas kontaktpersoner föreslår också resurserna.
- Har kontaktpersonen en ersättare visas ersättningsikonen och ersättarens namn bredvid namnet (`SubstituteBadge.vue`, `ContactName.vue`): på team-, person-, uppdrags- och applikationssidorna, i tabellerna under Admin, i uppdragsformuläret och i sökningen. Registret skickas med i planeringen (`PlanningDto.Contacts`), så alla vyer kan slå upp ersättaren utan fler anrop.
- Applikationssidan hämtar e-post, telefon och roll från registret när de saknas på applikationen.
- Under registret listas namn som används men saknas bland kontaktpersonerna (`/api/contacts/usage`). De kan läggas till ett och ett eller alla på en gång (`/api/contacts/bulk`). Tas en kontaktperson bort står namnet kvar där det används, men utan ersättare.
- Sökningen hittar kontaktpersonerna i registret, även de som inte används någonstans, på roll, organisation, e-post, telefon och ersättare. JSON-exporten och -importen har en ny del `contacts` (se `docs/egen-data.md`).
- Rollback till v1.13 går bra: migreringen `Kontaktpersoner` lägger bara till tabellen `Contacts`, som den äldre versionen inte läser. Registret finns kvar i databasen och syns igen efter uppgradering.

**v1.14.1:** Samma tidkod kan finnas flera gånger på ett uppdrag om benämningen skiljer (t.ex. Del1 och Del2). Samma kod och samma benämning (utan hänsyn till versaler), eller två rader utan benämning, stoppas fortfarande, och en tidkod hör fortfarande bara till ett uppdrag. Indexet på ProjKod, VHTKod och SpecKod är därför inte unikt längre (migreringen `TidkodFleraGanger`); reglerna kontrolleras i `Services/TimeCodes.cs`. Rader som sparas om behåller sitt id: först paras samma kod och benämning ihop, sedan samma kod. Benämningen visas efter SpecKod på uppdragssidan, i verktygstipset och i Kopiera alla (kolumnerna Uppdrag, ProjKod, VHTKod, SpecKod, Benämning). Rollback till v1.14.0 går bra, den äldre versionen behöver inte det unika indexet, men ett uppdrag med samma kod två gånger går då inte att spara om utan att en rad tas bort.

**v1.14.2:** Benämningen heter **Beskrivning** och är en del av tidkoden, som i tidrapporten där man filtrerar på den. Den står inne i tidkodens ruta efter SpecKod (`TimeCode.vue`, `descriptionPart` i `utils/timecode.js`) och kopieras med ett klick som ProjKod, VHTKod och SpecKod. Den är tom om man inte fyller i den: inget exempel i fältet, och grund-tidkodens rad i Kopiera alla har en tom Beskrivning. Standardkoden märks med en egen Standard-etikett när uppdraget har flera koder. Den längre texten från v1.12 heter nu **Anteckning**. Bara texter i gränssnittet och meddelanden ändras; fälten heter fortfarande `label` och `description` i API:t och i JSON, och sökningen hittar beskrivningen. Ingen migrering, rollback till v1.14.1 går bra.

## Därför blir det inga breaking changes

- **Databasen:** bara nya tabeller och valfria kolumner. Inget byter namn eller tas bort. Migreringen körs med backup först, som i dag.
- **API:** befintliga anrop svarar som förut. Nya fält är valfria.
- **JSON:** gamla filer importeras som förut, och delar som saknas lämnas orörda. Äldre versioner hoppar över okända delar (`JsonImport.Options` använder standardinställningen som ignorerar okända fält). Import tar aldrig bort något.
- **Excel:** planeringen har samma kolumner. Nya kolumner i uppdragsexporten läggs sist.
- **Roller:** alla behåller sin roll. Teammedlem är ny.
- **Adresser:** alla sidor finns kvar. Nytt: `/team/…`, `/person/…`, `/sok`, `/utvecklare` (v1.10) och `/uppdrag/{id}` (v1.11).

## Öppna frågor till teamledarna

1. Vad vill ni att andra ska hitta på teamsidan, och vilka länkar behövs?
2. Är det okej att beläggningen syns för alla? Ska teamsidan synas utan inloggning?
3. Vad ska alltid synas på en personsida, och vad väljer man själv? Är profilbild frivillig?
4. Ska Teammedlem kunna ändra något mer än sin egen sida? Vilka konton ska skapas först?
5. Finns applikationsuppgifterna redan någon annanstans (CMDB, wiki)? Har alla matriser samma kolumner?
6. Stämmer det att tidkoden sitter på uppdraget, oftast en och ibland flera?
7. Hur ska tidkoden se ut när den kopieras? Eller behövs en kod i taget?
8. Kan samma tidkod höra till flera uppdrag?
9. Vem håller registret aktuellt? Vem bestämmer livscykeln?

## Fortsätta i en ny session

- **Bygga:** börja med v1.7 och följ `CLAUDE.md`:
  - EF-migrering för databasändringar.
  - Ny post i `ReleaseNotes.json`.
  - `db.Log(...)` för varje skrivning.
  - Policyerna `Planner` och `Admin`.
  - Designtokens i `tokens.css`.
- **Ändra skisserna:**
  - Läs artefakten med Artifact-verktyget (`action: read`) och hämta filerna under `project/` med `path`.
  - Publicera tillbaka till samma länk.
  - Gemensam stil finns i `project/rk.css`, som speglar `tokens.css`.
  - Tidkod med kopieringsknapp görs med klasserna `tk` och `copy`.
  - Varje skiss har tweaks för tema och markeringar.
  - `project/canvas.json` styr placering, rubriker och lappar.
- Skisserna är inte incheckade i repot. Artefakten är originalet.
