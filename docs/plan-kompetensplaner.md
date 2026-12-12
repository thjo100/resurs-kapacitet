# Plan: kompetensmatris, kompetensplaner och utbildningssamordnare

Status 2026-12-12: **förslag, inget är byggt.** Följdfrågorna längst ned ska besvaras innan bygget börjar. Svara med nummer och bokstav. En fråga utan svar gäller som förslaget.

Beslutat 2026-12-12: **ingen import från Excel.** Den första omgången i appen börjar från noll.

Senaste release när planen skrevs: v1.17.1. Planen ger fem releaser, v1.18–v1.22, och **inga breaking changes**. Medarbetarsamtal och rollen Funktionschef är en vision för senare och beskrivs sist.

## Prototyp

UX-skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/CRCrpWG8Vcfuc5VVLJQ8bQ**

Tryck Play på skiss 1–3 för att klicka runt: byt lins och välj område i matrisen, ändra Nu och Mål i planen och se hur förändring, antal förflyttningar och Förra målet räknas om. All data i skisserna är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `Main.dc.html` | Kompetensmatrisen i appen: trädet, kurser, Behov och täckning, panelen för ett område |
| 2 | `Plan.dc.html` | Min kompetensplan på personsidan: självskattning, mål, förflyttningar med uppföljningsdatum, önskemål och Mina anteckningar. Klickbar |
| 3 | `Samordnare.dc.html` | Utbildningssamordnarens översikt: omgången, Att följa upp, Flera vill samma, Sårbarheter och matrisen |
| 4 | `Anvandare.dc.html` | Admin › Användare med grundroll och tilläggsroller, och vem som ser vad |
| 5 | `Samtal.dc.html` | Vision: medarbetarsamtal med funktionschef |
| 6 | `Inforande.dc.html` | Införandeplanen |

## Bakgrund

Önskemål:

- Kompetensmatrisen, som i dag är en egen app ([thjo100/kompetensmatris](https://github.com/thjo100/kompetensmatris)), ska in i Resurs & Kapacitet på ett naturligt sätt. Den ska ge en översikt över de förmågor och kompetenser som funktionen behöver, kopplad till de kompetenser som personerna har angett.
- Varje utvecklare ska kunna göra sin egen kompetensplan på sin personsida. I dag görs den i ett Excel-ark per person, och arkitekten har en kort avstämning med var och en. Appen ska ha en motsvarande variant, inte en exakt kopia.
- En ny roll, **Utbildningssamordnare**, som får se allas kompetensplaner.
- En användare ska kunna ha flera roller, t.ex. Planerare och Utbildningssamordnare.
- Personen ska kunna skriva egna interna anteckningar.
- Varje förflyttning ska kunna ha ett uppföljningsdatum, som blir en signal till utbildningssamordnaren på översikten.
- Senare: medarbetarsamtal med frågor och svar mellan medarbetaren och en **funktionschef** (ny roll).
- Fråga: ska utbildningssamordnaren fylla på kompetenser här, eller ska de hanteras i grafen och synkas hit? Svaret finns under Beslut.

## Så fungerar det i dag

**Resurs & Kapacitet:**

- *Kompetenser* (v1.16) är en öppen katalog. Personerna skriver in sina kompetenser som taggar, t.ex. Vue och .NET, och planerare städar listan under Admin › Kompetenser. Det finns ingen nivå och inget mål.
- *Fokusområden* (v1.17) är en kort lista som admin håller, t.ex. Frontend och Test. Planerare utser **områdesansvariga**.
- *Roller:* varje konto har exakt en roll, `User.Role` = Läsare, Teammedlem, Planerare eller Admin. Rollen blir en claim i inloggningskakan, och policyerna `Planner` och `Admin` bygger på den.
- Ändringsloggen läses av alla som får läsa appen.

**Kompetensmatrisen** (egen app, .NET 10, all data i en JSON-fil):

- Ett eller flera **träd**, t.ex. Systemutvecklare, med kategorier som Grunder i C#, Frontend/klient, Backend/server, Test och GIS, och underområden som Async/await och GeoJSON.
- **Prioritet 1, 2 eller 3** per område, som röd, blå eller grön etikett. Beskrivning och länkar per område.
- **Kurser** med tid, kursledare och Teams-länk. Etikett på rutan, remsa överst, popup med *Anslut i Teams* och *Lägg till i kalender*.
- **Kod-vyn**: hela trädet som indenterad text, för att snabbt skriva in eller klistra in många rubriker.
- Läsning är öppen. Ändringar kräver ett gemensamt adminlösenord, så det går inte att se vem som ändrade vad.
- Noder som heter *Områdesansvarig* ligger som underområden under t.ex. Test och GIS.

**Kompetensplanen i Excel** (ett ark per person, en gång om året):

| Kolumn | Vem fyller i | Innehåll |
|---|---|---|
| A Område | arkitekten | Bas eller Bredda min bas |
| B Nyckelkompetenser | arkitekten | T.ex. Utvecklingsmodell, Arbetssätt, Test, UI/UX, Karttjänster, Säkerhet, Databas, AI |
| C Självskattning (0–5) | personen | Nivån i dag |
| D Vill till nivå (1–5) | personen | Målet |
| E Prioritet LST | arkitekten | Ingen, Låg, Medel eller Hög |
| F Motsvarar nivå | räknas | Ingen 0, Låg 1–2, Medel 3, Hög 4–5 |
| H Din kunskapsförändring | räknas | Ingen förändring, Liten/Medel/Stor ökad kunskap, Liten/Medel/Stor nedtrappning |
| I Kommentarer | personen | Hur personen ska nå målet (kurs, länk), eller varför personen vill trappa ned |
| J, K | räknas | Texten för nivån i C och D, t.ex. 4 = Självständig och trygg, kan göra allt utan stöd |

Ovanför tabellen finns frågor om inriktning, som teamledarna också får se:

- a–c. Nu (6 månader), Imorgon (1–2 år) och Framtid (5–10 år).
- d–h. Jag vill inte jobba med, Jag vill göra mindre, Jag vill göra mer, Vill gärna hjälpa till att bygga upp områden kring, Kan du tänka dig att hålla kurser.

Så går omgången till:

1. Förra årets ark ligger kvar. Det nya arket är tömt, utom förra årets mål, så att personen ser om förflyttningen lyckades ("upp till bevis").
2. Instruktionen säger att förflyttningarna ska vara få, balanserade och möjliga att nå.
3. Arkitekten har en kort avstämning med var och en från mitten av januari. Frågan är alltid "hur har du tänkt att nå dessa?".
4. Arkitekten och två kollegor letar efter förflyttningar som flera vill göra och tar fram kurser för dem.
5. Teamledarna tar hänsyn till önskemålen när de planerar uppdragen.
6. Det kan finnas krockar, t.ex. att någon vill lämna ett område som bara den personen kan.

## Omvärldsspaning

Vanliga mönster i verktyg för kompetensmatriser, karriärramverk och utvecklingssamtal, och vad vi tar med:

| Mönster | Exempel | Hos oss |
|---|---|---|
| Nivå per kompetens på en fast skala, plus en målnivå. Gapet mot målet styr utvecklingsplanen. | Skills Base, Mindtools, AIHR | Självskattning 0–5 och Vill till nivå, som i Excel. |
| Förväntad nivå per roll, så att gapet räknas ut. | Region Sörmlands kompetensmodell, Questbacks mall | Förväntad nivå räknas från Vår prioritet (Hög = 4–5). |
| Värmekarta, personer × kompetenser, och antal per nivå. | Skills Base (heat matrix, capability matrix), MuchSkills | Matrisen och Behov och täckning, för utbildningssamordnaren. |
| Intresse vid sidan av förmåga ("skill and will"). | Skills Base (interest level), Personio och Workhuman (skill-will matrix) | Målet och önskemålen (vill göra mer, mindre, inte) är viljan. Ingen extra intresseskala per rad. |
| Självskattning plus chefens eller en kollegas bedömning. Bevis för nivåer över 1. | Skills Base (supervisor assessment), Stack Overflows Developer Skill Matrix | Avstämningen ersätter en andra bedömning i början. "Hur når jag dit?" och Förra målet är beviset. En egen bedömning från samordnaren är en idé för senare. |
| Nivåbeskrivningar per kompetens och nivå (karriärstegar). | GitLab, Financial Times engineering-progression, Sourcegraph, Atlassian | En gemensam nivåskala nu. Egna texter per nyckelkompetens är en idé för senare. |
| Nyckelpersonsberoende (bus factor): områden där bara en person kan. | Bus factor, key person risk matrix | Sårbarheter: områden med hög prioritet där högst en person har nivå 4 eller mer, nu eller efter planerade förflyttningar. |
| Uppföljning är det som ger effekt. Båda förbereder sig och delar svaren före samtalet. Förra årets plan följs upp först. | Simployer Dialog, Omställningsfondens mall, ST:s råd om medarbetarsamtal | Uppföljningsdatum per förflyttning, Förra målet och visionen om medarbetarsamtal. |

Det vi medvetet inte gör:

- Ingen rangordning eller topplista över personer. Nivåerna är ett underlag för dialog, inte betyg.
- Ingen lärplattform. Kurser är tillfällen med tid och länk, och länkar till t.ex. Pluralsight skrivs i "Hur når jag dit?".
- Inget lönesamtal. Det hålls skilt från utvecklingen, som de flesta mallar rekommenderar.

Källor:

- [Skills gap analysis (Mindtools)](https://www.mindtools.com/develop/career-development/skills-gap-analysis/), [Create a skills matrix (AIHR)](https://www.aihr.com/blog/create-skills-matrix-competency-matrix/), [Skills matrix (Workhuman)](https://www.workhuman.com/blog/skills-matrix/)
- [Skills Base i CivicActions handbok](https://guidebook.civicactions.com/en/latest/common-practices-tools/skills-base/), [Skills Base-recensioner (G2)](https://g2.com/products/skills-base/reviews), [MuchSkills](https://www.muchskills.com/visualise-organisation-skills)
- [Skill will matrix (Personio)](https://www.personio.com/hr-lexicon/skill-will-matrix-defined/), [Skills matrix (Personio)](https://www.personio.com/hr-lexicon/skills-matrix/)
- [Measurable and meaningful skill levels for developers (Stack Overflow)](https://stackoverflow.blog/2022/07/28/measurable-and-meaningful-skill-levels-for-developers/), [Engineering Ladders](https://github.com/jorgef/engineeringladders), [GitLab Engineering Career Framework](https://handbook.gitlab.com/handbook/engineering/careers/), [Sourcegraph career ladder](https://sourcegraph.com/blog/software-engineer-career-ladder)
- [Region Sörmlands kompetensförsörjningsmodell](https://regionsormland.se/contentassets/d14056b653494adab1761f134f5ce802/region-sormlands-kompetensforsorjningsmodell.pdf), [Questback: mall för kompetenskartläggning](https://www.questback.com/wp-content/uploads/2026/08/Questback_Mall_Kompetenskartlaggning.pdf), [Omställningsfonden: mall för kompetensinventering](https://www.omstallningsfonden.se/media/mqopsh20/mallkompetensinventering.pdf)
- [Bus factor (Wikipedia)](https://en.wikipedia.org/wiki/Bus_factor), [Key person risk matrix (Tkxel)](https://tkxel.com/blog/key-person-risk-matrix-for-smb-leaders/)
- [Simployer Dialog, användarguide](https://support.simployer.com/media/wfgftbkk/användarguide-dialog-sv.pdf), [ST: Att hålla medarbetarsamtal](https://www.st.org/rad-och-stod/chef/halla-medarbetarsamtal)

## Begrepp

| Begrepp | Betyder | I Excel |
|---|---|---|
| **Kompetensmatrisen** | Trädet med de förmågor och kompetenser som funktionen behöver. Ett träd per roll, t.ex. Systemutvecklare. | (egen app i dag) |
| **Område** | En ruta i trädet, t.ex. Backend/server eller Async/await. | |
| **Nyckelkompetens** | Ett område som är en rad i kompetensplanen. Utbildningssamordnaren väljer vilka. | B Nyckelkompetenser |
| **Avsnitt** | Grupperingen i planen, t.ex. Bas och Bredda min bas. | A Område |
| **Vår prioritet** | Hur viktigt området är för verksamheten: Hög, Medel, Låg eller Ingen. | E Prioritet LST |
| **Förväntad nivå** | Räknas från prioriteten: Hög 4–5, Medel 3, Låg 1–2, Ingen 0. | F Motsvarar nivå |
| **Nu** | Personens självskattning, 0–5. | C Självskattning |
| **Mål** | Nivån personen vill nå, 0–5. | D Vill till nivå |
| **Förflyttning** | En rad där målet skiljer sig från Nu. Har Hur, uppföljningsdatum och status. | H och I |
| **Omgång** | En period med kompetensplaner, t.ex. Kompetensplan 2027. | Ett nytt ark per år |
| **Förra målet** | Målet från förra omgången, som jämförs med årets Nu. | Det som lämnas orört |
| **Önskemål** | Frågorna a–h om inriktning. | Frågorna i mejlet |
| **Kompetenser** | Katalogens taggar på personsidan (v1.16). Oförändrat. | |

## Beslut och tolkningar (förslag)

### En källa: kompetensmatrisen flyttar in

- **Rekommendation:** trädet flyttar in i Resurs & Kapacitet och redigeras bara här, av utbildningssamordnaren och admin. Den gamla appens data importeras en gång. Därefter stängs den gamla appen, och dess adress kan peka hit.
- **Ingen synkronisering.** Det är svaret på frågan om grafen och synk:
  - Två källor ger konflikter. Kod-vyn i den gamla appen tar bort noder som inte finns med, och då skulle planernas rader peka på något som försvunnit.
  - Den gamla appen har ett gemensamt lösenord, så ändringar där kan inte loggas per person, som `CLAUDE.md` kräver.
  - En synk är en driftfunktion till, och `CLAUDE.md` säger att driften ska vara enkel.
- Det personen själv saknar i trädet kan läggas som en **egen rad** i planen. Samordnaren kan flytta in den i trädet med en knapp.
- Importen kan köras igen tills den gamla appen stängs. Den känner igen sina egna noder och lägger bara till och uppdaterar.

### Kompetensmatrisen och katalogen: två saker som kopplas ihop

- **Matrisen** är uppifrån och ned. Den är kurerad och beskriver vad funktionen behöver.
- **Katalogen** (v1.16) är nedifrån och upp. Den består av det personerna skriver om sig själva.
- Ett område i matrisen kan kopplas till en eller flera kompetenser i katalogen. Till exempel kopplas Frontend/klient › JavaScript till JavaScript, TypeScript och Vue. Då visar matrisen hur många som har angett dem, och ett klick leder till Utvecklare med filtret. Detta är **Behov och täckning**.
- Ett område kan kopplas till ett **fokusområde** (v1.17). Då visas fokusområdets områdesansvariga på rutan. Noder som heter *Områdesansvarig* i den gamla appen blir sådana kopplingar vid importen.
- Katalogen får ingen nivå. Nivåer finns bara i kompetensplanen, på nyckelkompetenserna.

### Nyckelkompetenser blir raderna i planen

- Samordnaren markerar ett område som nyckelkompetens och väljer avsnitt. Avsnitten från start är **Bas** och **Bredda min bas**. Fler kan läggas till.
- En nyckelkompetens får inte ligga under en annan nyckelkompetens, så att raderna inte överlappar.
- Underområdena till en nyckelkompetens visas i planen under *Så kan du lära dig*, med prioritet, länkar och kommande kurser. Då hjälper trädet till att svara på frågan "hur har du tänkt att nå dit?".
- Nyckelkompetenser som saknas i dagens träd, t.ex. Utvecklingsmodell, Arbetssätt och Utvecklarhandbok, lägger samordnaren till. Det kan vara en egen gren, t.ex. Arbetssätt och process.
- En rad i planen sparar nyckelkompetensens namn. Om området byter namn eller tas bort finns planen kvar som den var.

### Prioritet och förväntad nivå

- **En prioritet per område:** Hög, Medel, Låg, Ingen eller inte satt. Den ersätter den gamla appens 1/2/3.
- Vid importen blir 1 Hög, 2 Medel och 3 Låg. Det måste bekräftas (fråga 3).
- Förväntad nivå räknas som i Excel: Hög 4–5, Medel 3, Låg 1–2, Ingen 0.
- Färgerna i Excel (Hög grön, Låg röd) och i den gamla appen (1 röd, 3 grön) säger olika saker. Appen visar prioriteten med text och en skala i accentfärgen, inte rött och grönt. Rött och grönt läses som bra och dåligt och går inte att skilja åt för alla.
- Prioriteten gäller för alla i trädet. Samordnaren kan ändra den för en person, i den personens plan, om det beslutas (fråga 7).

### Nivåskalan

En gemensam skala, 0–5. Samordnaren kan ändra texterna:

| Nivå | Text (från Excel) |
|---|---|
| 0 | Ingen erfarenhet eller vill lämna området |
| 1 | Väldigt lite erfarenhet, kan göra lite själv |
| 2 | Grundläggande förståelse, kan göra mer själv men behöver lite stöd |
| 3 | Kan använda i enklare projekt, mesta delen utan stöd |
| 4 | Självständig och trygg, kan göra allt utan stöd |
| 5 | Expert, kan stötta och lära ut till andra (*förslag, syns inte i skärmdumpen*) |

- Målet får vara 0–5. Excel säger 1–5, men 0 används i praktiken, t.ex. för AI.
- **Förändring** räknas som skillnaden mellan Mål och Nu: 0 Ingen förändring, +1 Liten ökad kunskap, +2 Medel ökad kunskap, +3 eller mer Stor ökad kunskap. Samma sak nedåt ger Liten, Medel eller Stor nedtrappning. Gränserna ska bekräftas.
- Samma regel finns i `Services/CompetencyPlans.cs` och `frontend/src/utils/competency.js`, med samma testfall, som `Employment.cs` och `employment.js`.

### Förflyttningar: få och möjliga att nå

- En förflyttning är en rad där Mål skiljer sig från Nu.
- Den har: *Hur når jag dit?* (text med länkar), **uppföljningsdatum**, status och en uppföljningslogg.
  - Statusarna är Planerad, Pågår, Klar, Pausad och Struken.
  - I uppföljningsloggen skriver personen eller samordnaren datum och en rad text, och kan ändra status.
- Uppföljningsdatumet föreslås från omgången, t.ex. 1 juni. Det kan ändras per rad.
- **Lagom många:** omgången har ett rekommenderat antal förflyttningar, 3 från start. Planen visar "2 förflyttningar · rekommenderat 1–3". Över det visas en mjuk varning med texten från instruktionen, men det går att spara. Det blockerar inget.
- Är *Hur når jag dit?* tom när personen lämnar in, visas en påminnelse. Det är frågan arkitekten alltid ställer.
- För en nedtrappning står det i stället *Varför vill du trappa ned?*, som i Excel.

### Omgångar och "upp till bevis"

- Samordnaren skapar en **omgång**, t.ex. Kompetensplan 2027. Den har:
  - datum för när den öppnar och sista dag
  - en instruktion, som kan vara texten i dagens mejl
  - rekommenderat antal förflyttningar
  - standarddatum för uppföljning
  - vilka som ingår, från start alla aktiva resurser av typen Intern
- Den nya planen fylls i så här:
  - **Raderna** kommer från nyckelkompetenserna i trädet.
  - **Förra målet** kommer från förra omgången i appen. Nu och Mål är tomma.
  - **Önskemålen** kopieras från förra omgången i appen, med en ruta *Fortfarande aktuellt* på varje.
- **Första omgången börjar från noll** (beslutat). Excel-arken importeras inte, så det finns inga förra mål och inga önskemål från förra året. "Upp till bevis" börjar i den andra omgången i appen.
- När personen fyller i Nu visas om förra målet nåddes: **Uppnått** (Nu är minst förra målet), **Delvis** (Nu är högre än förra årets Nu) eller **Inte uppnått**. Därför sparas också förra årets Nu på raden.
  - Om målet inte nåddes frågar planen *Vad hindrade?* med snabbval (Tiden räckte inte, Uppdragen gav inget tillfälle, Ingen passande kurs, Ändrade prioriteringar, Annat) och fritext.
  - Svaren sammanställs för samordnaren. Till exempel: "6 av 14 hann inte på grund av uppdragen" är en signal till planeringen.
- Status för planen: **Utkast**, **Inlämnad** (klar för avstämning) och **Avstämd** (samordnaren markerar efter samtalet, med datum).
  - Planen kan ändras även efter avstämningen. Ändringar därefter märks för samordnaren som *Ändrad efter avstämningen*.

### Önskemål (frågorna a–h)

- Tre horisonter med fritext: **Nu (6 månader)**, **Imorgon (1–2 år)** och **Framtid (5–10 år)**.
- Fyra listor: **Vill inte jobba med**, **Vill göra mindre**, **Vill göra mer** och **Vill hjälpa till att bygga upp**.
  - Varje lista har märken och en kommentar. Märkena väljs bland områden i matrisen, kompetenser i katalogen och applikationer, eller skrivs som fritext.
  - Med märken kan önskemålen räknas ihop, t.ex. "3 vill göra mer GIS", och matchas mot uppdrag.
- **Hålla kurser:** Gärna, Kan tänka mig eller Helst inte, inom vilka områden och en kommentar. Det ger förslag på kursledare när flera vill samma sak.
- Önskemålen syns för personen, utbildningssamordnare och **planerare (teamledare)**, som mejlet säger. Resten av planen syns inte för planerare.

### Anteckningar

- **Mina anteckningar:** en lista med daterade anteckningar som bara personen själv ser. Admin och samordnaren ser dem inte heller.
  - En anteckning kan kopplas till en förflyttning.
  - Anteckningarna kommer inte med i JSON-exporten och skrivs inte i ändringsloggen. Det är ett uttalat undantag från regeln i `CLAUDE.md`, eftersom loggen kan läsas av andra.
  - Den som har tillgång till databasfilen på servern kan tekniskt läsa dem. Det ska stå i texten "Vem ser vad".
- **Anteckningar från avstämningen:** samordnaren skriver, och personen ser dem. Inga hemliga anteckningar om en person. Personen har ändå rätt att få ut dem enligt GDPR.

### Roller: grundroll och tilläggsroller

- `User.Role` finns kvar som **grundroll**: Läsare, Teammedlem, Planerare eller Admin. Den styr som i dag vad man får läsa och planera.
- Nya **tilläggsroller** läggs i en ny kolumn, `User.ExtraRoles`, som text, t.ex. `Utbildningssamordnare`. Senare kommer `Funktionschef`.
  - De läggs inte i enumen `UserRole`. Då kan en äldre version läsa alla konton efter en rollback. Teammedlem i v1.7 krävde ett manuellt steg vid rollback, och det undviks här.
  - Exempel: Planerare + Utbildningssamordnare, eller Teammedlem + Utbildningssamordnare.
  - Tilläggsrollen kräver ingen viss grundroll.
- Varje roll blir en egen claim. Nya policyer:
  - `Utbildning`: Utbildningssamordnare. Läser och kommenterar kompetensplaner.
  - `Kompetensmodell`: Utbildningssamordnare eller Admin. Ändrar trädet, kurserna och nivåtexterna.
- **Admin ser inte kompetensplanerna** om kontot inte också har tilläggsrollen. Admin kan ge sig själv rollen, men det står i ändringsloggen.

### Vem ser vad

| Del | Personen | Utbildnings­samordnare | Planerare | Admin | Övriga |
|---|---|---|---|---|---|
| Kompetensmatrisen: träd, prioritet och kurser | läsa | ändra | läsa | ändra | läsa |
| Behov och täckning från katalogen | läsa | läsa | läsa | läsa | läsa |
| Nivåer sammanställda (antal, minst 3 personer) | – | läsa | läsa | – | – |
| Nu, Mål, Hur, förflyttningar, Förra målet | ändra | läsa och ändra | – | – | – |
| Önskemål (a–h) | ändra | läsa | läsa | – | – |
| Anteckningar från avstämningen | läsa | ändra | – | – | – |
| Mina anteckningar | ändra | – | – | – | – |

- "Läsare" och "Teammedlem" ser bara sin egen plan.
- Läs-API:erna för matrisen är öppna som de andra, om inte "Kräv inloggning" är på.
- Planer kräver alltid inloggning.

### Integritet

- Självskattningar och önskemål är personuppgifter. Planen har en ruta "Vem ser vad" med texten ovan, och ändamålet: kompetensutveckling och planering av uppdrag.
- **Ändringsloggen:** ändringar i planer loggas med neutrala rader utan innehåll, t.ex. "Kalle Anka lämnade in Kompetensplan 2027". Typen är Kompetensplan, och raderna visas bara för utbildningssamordnare och personen själv.
- Planerna kommer inte med i JSON-exporten, på samma sätt som profilbilderna. De finns i backupen av databasen.
- **Gallring:** förslaget är att behålla innevarande och förra omgången. Samordnaren tar bort äldre omgångar med en knapp. Inget jobb körs automatiskt. När en resurs tas bort försvinner personens planer och anteckningar.
- HR ska tillfrågas om information till medarbetarna och om facklig samverkan behövs innan första omgången.

## Faser

### Steg 0 · Förankra (december)

- Gå igenom skisserna med arkitekten, de två som tar fram kurserna och teamledarna.
- Hämta den gamla kompetensmatrisens export (`GET /api/data`) och ett tomt Excel-ark (mallen), så att nyckelkompetenserna och avsnitten kan läggas in i trädet. Personernas ifyllda ark behövs inte.
- Fråga HR om information, facklig samverkan och gallring.
- Bestäm när den första omgången körs i appen (fråga 23). I januari måste v1.18–v1.20 vara testade i början av januari. Annars körs januari i Excel en sista gång, och appen börjar från noll med nästa omgång.
- Ingen kod ändras.

### v1.18 · Tilläggsroller och Utbildningssamordnare (storlek: liten)

Innehåll:

- **Admin › Användare:**
  - Formuläret har Grundroll som förut och Tilläggsroller som kryssrutor, med en rad om vad rollen får.
  - Listan visar grundrollen och tilläggsrollerna som märken och kan filtreras på roll.
  - Rollmatrisen får raderna Kompetensmatris och Kompetensplaner.
- Inloggningen ger en claim per roll. En ändring gäller från nästa anrop, på samma sätt som när grundrollen ändras i dag.
- Ändringar loggas, t.ex. "Anna Svensson fick tilläggsrollen Utbildningssamordnare".
- Frontend: `hasRole(roll)` och `isCoordinator` i `store.js`. Menyn visar Kompetensplaner för samordnare från v1.20.

Datamodell, bara tillägg:

- `User.ExtraRoles` (text, valfri, kommaseparerad).
- Migrering `Tillaggsroller`.

API:

- `UserDto` och `MeDto` får `ExtraRoles` (lista) sist.
- `UserRequest` får en valfri `ExtraRoles`. Null lämnar dem orörda.
- Okända roller stoppas med ett tydligt fel.
- Policyerna `Utbildning` och `Kompetensmodell` (se Beslut).

Import och export: oförändrat. Användare finns inte i JSON.

Tester:

- Claims för flera roller.
- Policyerna.
- Admin utan tilläggsroll får 403 på planerna (från v1.20).
- Loggning.
- Okänd roll stoppas.

Rollback till v1.17 går bra. Den äldre versionen läser inte `ExtraRoles`, och kontona har kvar sin grundroll.

Att besluta: följdfrågorna 5, 17 och 20.

### v1.19 · Kompetensmatrisen flyttar in (storlek: stor)

Innehåll:

- **Ny sida `/kompetensmatris`** med menyval Kompetensmatris. Den gamla appens funktioner flyttas till Vue:
  - trädet som organisationskarta, sök, zoom, Expandera alla och Fäll ihop
  - flera träd med en meny
  - kurser: etikett på rutan, remsa överst, popup med *Anslut i Teams* och *Lägg till i kalender* (.ics), Tidigare kurser
  - **Kod-vyn** (F7) med Tab och Skift+Tab, förhandsvisning av ändringar och fråga innan något tas bort. Raden `[Hög] Async/await` sätter prioritet. `[1]`, `[2]` och `[3]` fungerar också och översätts.
- **Mobil och tillgänglighet:** under 768 px visas trädet som en indragen lista som kan fällas ut. Listan finns också som eget läge på dator, för skärmläsare.
- **Panelen för ett område** öppnas med ett klick på rutan. Den visar:
  - beskrivning, länkar och prioritet med förväntad nivå
  - om området är nyckelkompetens och i vilket avsnitt
  - kopplade kompetenser med antal personer
  - fokusområde och områdesansvariga
  - kommande kurser
- **Redigera** (Kompetensmodell):
  - `+` lägger till ett underområde direkt i trädet. Flytta med pilar eller dra.
  - ✎ öppnar dialogen med namn, prioritet, beskrivning (rich text, sanerad som Om mig), länkar, Nyckelkompetens med avsnitt, Kopplade kompetenser (`SkillPicker` utan Lägg till ny) och Fokusområde.
  - Ta bort frågar först och säger hur många planer som har en rad på området. Raderna finns kvar med sitt namn.
- **Lins: Behov och täckning.** Varje ruta visar prioritet och antal personer med kopplade kompetenser, t.ex. "7". Ett klick leder till `/utvecklare?kompetens=…`. Rutor med hög prioritet och få personer markeras.
- **Kurser** (Kompetensmodell): lägg till, ändra och ta bort. Kursledaren kan vara fritext eller en resurs, som då länkas till personsidan.
- **Import** under Admin › Import och export, *Kompetensmatris (JSON från den gamla appen)*:
  - Förhandsvisningen visar antal områden och kurser, hur prioriteterna översätts och noderna som heter Områdesansvarig, med förslag på fokusområde.
  - Importen kan köras igen. Den känner igen noderna på deras gamla id.
- **Sök:** nya grupper Kompetensmatris (områden) och Kurser.
- **Översikt** (KAN): kortet *Kommande kurser*.

Datamodell, bara tillägg:

- `CompetencyNode`: `Id`, `ParentId` (valfri, rot = träd), `Title`, `Priority` (Hog, Medel, Lag, Ingen eller null), `DescriptionHtml`, `SortOrder`, `IsKeyCompetency`, `Section` (valfri), `FocusAreaId` (valfri), `ExternalId` (den gamla appens id), `CreatedAt`.
- `CompetencyNodeLink`: `Id`, `NodeId`, `Title`, `Url`, `SortOrder`.
- `CompetencyNodeSkill`: `NodeId`, `SkillId`. Kopplingen till katalogen.
- `Course`: `Id`, `NodeId`, `Title`, `Start`, `End`, `Url`, `TeacherName`, `TeacherResourceId`, `Description`, `ExternalId`.
- `AppSettings.CompetencyLevels`: nivåtexterna som JSON, och `CompetencySections`: avsnitten.
- Migrering `Kompetensmatris`.
- Sammanslagning i katalogen (v1.16) flyttar kopplingarna till den kompetens som blir kvar.

API:

- `GET /api/competency/model`: träd, kurser, nivåtexter och antal per kopplad kompetens. Öppet för läsning. Antalet räknar bara personer som visar sina kompetenser.
- `POST`, `PUT`, `DELETE /api/competency/nodes…`, `POST /api/competency/nodes/{id}/move`, `PUT /api/competency/trees/{id}` (Kod-vyn) och `POST /api/competency/nodes/outline` (klistra in). Alla kräver Kompetensmodell.
- `POST`, `PUT`, `DELETE /api/competency/courses…` (Kompetensmodell) och `GET /api/competency/courses/{id}.ics` (öppen).
- `POST /api/competency/import/preview` och `POST /api/competency/import` (Admin).

Import och export:

- JSON: ny valfri del `competencyModel` med `nodes` (`id`, `parentId`, `title`, `priority`, `description`, `links`, `keyCompetency`, `section`, `skills` som namn, `focusArea` som namn) och `courses`. Importen lägger till och uppdaterar, men tar inte bort något.
- Excel: oförändrat.

Tester:

- Kod-vyn: namnbyte, flytt och borttag behåller id, beskrivning och kurser, som i den gamla appens tester.
- Ingen nyckelkompetens under en annan.
- Importen: prioriteter, Områdesansvarig, och att en andra körning inte ger dubbletter.
- Behörigheter och loggning.
- JSON fram och tillbaka.
- Vitest för trädets hjälpfunktioner, som tolkningen av listan och Kod-vyns diff.

Rollback till v1.18 går bra. Tabellerna läses inte av den äldre versionen. Den gamla appen ska inte stängas förrän v1.19 har körts en tid.

Att besluta: följdfrågorna 1–6.

### v1.20 · Min kompetensplan (storlek: stor)

Innehåll:

- **Omgångar** under Kompetensplaner › Omgångar (Utbildning): skapa, ändra och stänga, med fälten under Beslut.
- **Personsidan** får delen *Kompetensplan*. Den syns bara för personen själv och för samordnare. Planen redigeras på `/person/:slug/kompetensplan`:
  - **Huvudet** visar omgång, status, sista dag, hur många rader som är ifyllda, antal förflyttningar mot det rekommenderade, och knapparna *Lämna in* och *Skriv ut*.
  - **Raderna**, grupperade på avsnitt, har kolumnerna nyckelkompetens, Vår prioritet, förväntad nivå, Förra målet med Uppnått/Delvis/Inte, Nu (0–5), Mål (0–5), Förändring, Hur når jag dit och Uppföljning.
    - Nu och Mål väljs med knappar, och texten för nivån visas under.
    - En rad som fälls ut visar nivåtexterna, *Så kan du lära dig* (underområden och kurser), uppföljningsloggen och *Vad hindrade?* om förra målet inte nåddes.
    - På mobil blir varje rad ett kort.
  - **Egna rader:** högst fem, med fritext. Samordnaren kan flytta in dem i trädet.
  - **Önskemål** (a–h) som ett eget kort.
  - **Mina anteckningar** i en sidopanel med ett lås och "Bara du ser detta".
  - **Anteckningar från avstämningen** som ett kort som samordnaren skriver i.
  - Rutan **Vem ser vad**.
- **Samordnaren** ser en enkel lista över planerna i omgången: person, team, status, antal förflyttningar och nästa uppföljning. Samordnaren kan öppna, kommentera och markera en plan som avstämd. Resten av översikten kommer i v1.21.
- Samordnaren kan fylla i en plan åt någon som inte har ett konto, t.ex. under avstämningen. Planen visar vem som ändrade senast.
- Ändringar sparas automatiskt, som på Redigera min sida.

Datamodell, bara tillägg:

- `CompetencyRound`: `Id`, `Name`, `OpensOn`, `DueOn`, `ClosedAt`, `InstructionsHtml`, `RecommendedMoves`, `DefaultFollowUpOn`, `ResourceTypes`, `TeamIds`, `CreatedAt`.
- `CompetencyPlan`: `Id`, `ResourceId`, `RoundId` (unik tillsammans), `TreeId`, `Status` (Utkast, Inlamnad, Avstamd), `SubmittedAt`, `ReviewedAt`, `ReviewedBy`, `ReviewNotesHtml`, `GoalNow`, `GoalTomorrow`, `GoalFuture`, `TeachWillingness`, `TeachComment`, `UpdatedAt`, `UpdatedBy`.
- `CompetencyPlanRow`: `Id`, `PlanId`, `NodeId` (valfri, null = egen rad), `Title` (sparat namn), `Section`, `Current`, `Target`, `PreviousCurrent`, `PreviousTarget`, `HowText`, `Hindrance`, `HindranceText`, `FollowUpOn`, `MoveStatus`, `PriorityOverride`, `SortOrder`.
- `CompetencyPlanWish`: `Id`, `PlanId`, `Kind` (VillInte, Mindre, Mer, ByggaUpp, HallaKurs), `NodeId`, `SkillId`, `ApplicationId` (alla valfria), `Text`, `StillRelevant`, `SortOrder`.
- `CompetencyFollowUp`: `Id`, `RowId`, `Date`, `AuthorName`, `Text`, `StatusAfter`.
- `PrivateNote`: `Id`, `ResourceId`, `RowId` (valfri), `Text`, `CreatedAt`, `UpdatedAt`.
- Allt tas bort tillsammans med resursen.
- Migrering `Kompetensplaner`.

API:

- `GET`, `POST`, `PUT /api/competency/rounds…` (Utbildning). `GET /api/competency/rounds/current` för den inloggade.
- `GET /api/people/{id}/competency-plan?round=`:
  - personen själv och Utbildning får hela planen
  - Planner får bara önskemålen
  - alla andra får 404, så att det inte går att se om en plan finns
- `PUT /api/people/{id}/competency-plan` (personen själv eller Utbildning) sparar rader och önskemål.
- `POST …/submit` (personen själv eller Utbildning) och `POST …/review` (Utbildning).
- `POST /api/competency/rows/{id}/follow-ups` (personen själv eller Utbildning).
- `GET`, `POST`, `PUT`, `DELETE /api/me/notes`: bara den egna resursen. Det finns ingen adress med någon annans id.
- `GET /api/competency/plans?round=` (Utbildning): listan.

Import och export:

- JSON och Excel: planer och anteckningar kommer inte med (se Integritet).
- Utskrift: planen har en utskriftsvänlig layout, så att den kan sparas som PDF.

Tester:

- **Behörighetsmatrisen** för varje roll och del. Detta är det viktigaste:
  - Admin utan tilläggsroll får 404.
  - Planerare får bara önskemålen.
  - Anteckningar kan bara läsas av personen själv.
- Beräkningarna: förändring, förväntad nivå, Uppnått/Delvis/Inte och antal förflyttningar.
- Ny omgång: Förra målet och önskemålen följer med, Nu och Mål är tomma. Den första omgången har inga förra mål.
- Loggraderna innehåller inget innehåll och visas bara för rätt personer.
- Vitest för `utils/competency.js` med samma fall som backend.
- Demoläget: `mockApi.js` har en plan för Kalle Anka, och demoanvändaren är samordnare.

Rollback till v1.19 går bra. Tabellerna läses inte av den äldre versionen.

Att besluta: följdfrågorna 7–16, 18, 21 och 23.

### v1.21 · Uppföljning och översikt för utbildningssamordnaren (storlek: medel)

Innehåll:

- **Ny sida `/kompetensplaner`** (Utbildning) med flikarna:
  - **Omgången:** status per person och team, inlämnade, avstämda, ej påbörjade och dagar kvar till sista dag.
  - **Att följa upp:** förflyttningar vars uppföljningsdatum har passerat eller infaller inom 14 dagar. Sorterad på datum, med snabbknappen *Lägg till uppföljning*.
  - **Flera vill samma:** områden där minst 3 vill höja sig (inställning). Visar vilka, deras Nu och Mål, vem som vill hålla kurs i området, och knappen *Skapa kurs*, som öppnar kursdialogen för området.
  - **Sårbarheter:** områden med prioritet Hög eller Medel där högst en person har nivå 4 eller mer. Det räknas på nivån nu och på nivån efter de planerade förflyttningarna, t.ex. "GIS: bara Erik på 4, och Erik vill trappa ned".
  - **Matris:** personer × nyckelkompetenser som värmekarta. Varje cell visar Nu och en pil mot Mål. Den kan filtreras på team och avsnitt. Längst ned står antalet på nivå 4 eller mer och förväntad nivå. Matrisen kan exporteras till CSV för samordnaren.
  - **Hinder:** sammanställningen av *Vad hindrade?*.
- **Översikt:** kortet *Att hålla koll på* får raderna för samordnaren, t.ex. "3 uppföljningar har passerat", "5 planer är inte inlämnade, sista dag 15 januari" och "Säkerhet: 4 vill höja sig".
- **Kompetensmatrisen, linsen Nivåer:** för samordnare och planerare visar varje nyckelkompetens fördelningen av Nu och hur många som vill höja sig. Planerare ser bara antal när minst 3 personer har svarat.
- **Kurser:** knappen *Jag är intresserad* i kurspopupen, för den som är inloggad med en resurs. Samordnaren ser de intresserade. En kurs på ett område visas också i planen, på raden för området: "Kursen passar din förflyttning".

Datamodell, bara tillägg:

- `CourseInterest`: `CourseId`, `ResourceId`, `CreatedAt`.
- `AppSettings`: `CourseCandidateThreshold` (3) och `FollowUpWindowDays` (14).
- Migrering `Kompetensuppfoljning`.

API:

- `GET /api/competency/overview?round=` (Utbildning): status, uppföljningar, kurskandidater, sårbarheter och hinder.
- `GET /api/competency/matrix?round=&team=` (Utbildning).
- `POST` och `DELETE /api/competency/courses/{id}/interest`.

Tester:

- Signalerna: datumfönstret, tröskeln och Sårbarheter efter planerade förflyttningar.
- Anonymiteten för planerare under 3 personer.
- Behörigheter.

Rollback till v1.20 går bra.

Att besluta: följdfrågorna 19 och 24.

### v1.22 · Önskemål i planeringen (storlek: liten)

Innehåll:

- **Personsidan:** kortet *Önskemål* för planerare, samordnare och personen själv.
- **Bemanna ett uppdrag** (`AllocationDialog.vue`): bredvid varje person visas önskemål som matchar uppdragets applikationer, teknik (fälten i applikationsregistret) och kompetenser. Till exempel "Vill göra mer: Vue" eller "Vill inte jobba med: CMS". Matchningen kan också användas för att sortera. Det tar upp idén *Sortera på kompetens när man bemannar* från förra planen.
- **Teamsidan:** kortet *Teamets önskemål*, bara för planerare.
- **Utvecklare** (KAN): filtret *Vill göra mer av*, bara för planerare.

Datamodell: inget nytt.

API: `GET /api/people/wishes?team=` (Planner).

Tester: matchningen och att önskemål inte syns för Läsare och Teammedlem.

Rollback till v1.21 går bra.

Att besluta: följdfråga 25.

## Vision: medarbetarsamtal och funktionschef

Ingår inte i v1.18–v1.22, men datamodellen ovan ska inte stänga dörren:

- **Funktionschef** är en tilläggsroll till, med en koppling till de medarbetare chefen ansvarar för, t.ex. `Resource.ManagerUserId` eller en chef per team.
- **Samtalsmallar** har frågor i grupper, t.ex. Arbetssituation, Mål, Kompetens, Samarbete och Hälsa. Varje fråga har en typ: text, skala 1–5 eller val. Mallarna har versioner, så att gamla samtal visar de frågor som gällde då.
- **Samtalet**, ett per person och år:
  1. Båda förbereder sig och svarar på frågorna. Svaren är dolda för den andra tills man väljer *Dela*, som i Simployer Dialog.
  2. Under samtalet skriver man gemensamma anteckningar.
  3. Man kommer överens om åtgärder, med ansvarig och datum. En åtgärd kan kopplas till en förflyttning i kompetensplanen.
  4. Båda godkänner, "Vi är överens".
  5. Uppföljningssamtal efter ett halvår.
- Kompetensplanen visas som ett avsnitt i samtalet, så att den inte fylls i två gånger.
- Bara personen och dennes funktionschef ser samtalet.
- Lönesamtal hålls utanför appen.
- Samma regler gäller för gallring, logg och export som för kompetensplanerna.

Att besluta: följdfråga 26.

## Idéer för senare (ingår inte)

- Egna nivåtexter per nyckelkompetens, som i karriärstegar.
- Samordnarens eller en kollegas bedömning bredvid självskattningen.
- Boka tid för en förflyttning som en tilldelning på ett internt uppdrag, t.ex. Kompetensutveckling, så att den syns i kapaciteten.
- Kompetensbehov på uppdrag, som matchas mot nivåerna.
- Påminnelser via e-post. Kräver en e-posttjänst och är därför inte med nu.

## Därför blir det inga breaking changes

- **Databasen:** bara nya tabeller och kolumner. `User.Role` betyder samma sak som förut. Migreringarna körs med backup först, som i dag.
- **Roller:** tilläggsrollerna ligger utanför enumen, så en äldre version kan läsa alla konton.
- **API:** befintliga anrop svarar som förut. Nya fält läggs sist och är valfria. Utelämnade fält lämnar data orörda.
- **JSON:** gamla filer importeras som förut. Äldre versioner hoppar över `competencyModel`.
- **Excel:** samma kolumner.
- **Den gamla kompetensmatrisen** fortsätter att fungera tills den stängs, och importen kan köras igen.

## Följdfrågor

Svara med nummer och bokstav, t.ex. "1a, 3b, 8: Expert …". En fråga utan svar gäller som **förslaget**.

### Kompetensmatrisen

1. Var ska trädet ändras?
   - a) Bara i Resurs & Kapacitet. Den gamla appen importeras en gång och stängs sedan. **Förslag**
   - b) I den gamla appen, och synkas hit.
2. När stängs den gamla appen?
   - a) Direkt efter importen, och adressen pekar hit.
   - b) När v1.19 har fungerat några veckor. Till dess ändras trädet bara här. **Förslag**
3. Vad betyder prioritet 1, 2 och 3 i den gamla appen?
   - a) Hög, Medel och Låg. **Förslag**
   - b) Något annat, t.ex. i vilken ordning man lär sig. Då behålls siffrorna som en egen uppgift.
4. Vad ska menyvalet heta?
   - a) Kompetensmatris. **Förslag**
   - b) Kompetensmodell.
   - c) Annat: …
5. Vem får ändra trädet och kurserna?
   - a) Utbildningssamordnare och admin. **Förslag**
   - b) Bara utbildningssamordnare.
   - c) Också planerare.
6. Vem lägger in nyckelkompetenserna (Utvecklingsmodell, Arbetssätt, Utvecklarhandbok …) i trädet?
   - a) Utbildningssamordnaren, i appen när v1.19 är klar. **Förslag**
   - b) Du skickar listan (kolumn A och B i ett tomt ark), så finns de från start.

### Kompetensplanen

7. Är Prioritet LST samma för alla utvecklare?
   - a) Ja, den sätts i trädet. **Förslag**
   - b) Nej, samordnaren kan ändra den per person.
8. Vad betyder nivå 5?
   - a) "Expert, kan stötta och lära ut till andra". **Förslag**
   - b) Annan text: …
9. Hur stor är en förändring?
   - a) 1 steg Liten, 2 steg Medel, 3 eller fler Stor, både uppåt och nedåt. **Förslag**
   - b) Annat: …
10. Vilka avsnitt finns i planen?
    - a) Bas och Bredda min bas. **Förslag**
    - b) Fler: …
11. Hur många förflyttningar rekommenderas?
    - a) 1–3. **Förslag**
    - b) Annat: …
12. Hur sätts uppföljningsdatumet?
    - a) Omgången föreslår ett datum, t.ex. 1 juni, som kan ändras per rad. **Förslag**
    - b) Personen väljer alltid själv.
13. Får man lägga till egna rader som inte finns i trädet?
    - a) Ja, högst fem. Samordnaren kan flytta in dem i trädet. **Förslag**
    - b) Nej, bara rader från trädet.
14. Hur skrivs önskemålen (vill inte, mindre, mer, bygga upp)?
    - a) Märken från matrisen, kompetenserna och applikationerna, och fritext. **Förslag**
    - b) Bara fritext, som i Excel.
15. Vilka ingår i en omgång?
    - a) Alla aktiva interna, inte konsulter. **Förslag**
    - b) Alla, även konsulter.
    - c) Samordnaren väljer för varje omgång.
16. Får samordnaren ändra Nu och Mål i någon annans plan?
    - a) Ja, t.ex. under avstämningen. Det syns vem som ändrade. **Förslag**
    - b) Nej, bara kommentera.

### Roller och vem ser vad

17. Vilka är utbildningssamordnare från start?
    - a) Arkitekten och de två som tar fram kurserna. **Förslag**
    - b) Andra: …
18. Vem ser önskemålen (frågorna a–h)?
    - a) Alla planerare, som mejlet säger. **Förslag**
    - b) Bara personens egen teamledare.
19. Får planerare se sammanställda nivåer, t.ex. "4 vill höja sig i Säker utveckling", när minst 3 har svarat?
    - a) Ja. **Förslag**
    - b) Nej, bara önskemålen.
20. Får admin läsa planerna?
    - a) Nej, bara den som också är utbildningssamordnare. **Förslag**
    - b) Ja.
21. Hur länge sparas planerna?
    - a) Innevarande och förra omgången. **Förslag**
    - b) Alla omgångar.
    - c) Annat: …
22. HR: information till medarbetarna och eventuell facklig samverkan före första omgången.
    - a) Du frågar HR. **Förslag**
    - b) Behövs inte hos er.

### Tidplan och senare delar

23. När körs den första omgången i appen? Den börjar från noll i båda fallen.
    - a) Redan i januari 2027. Då måste v1.18–v1.20 vara klara och testade i början av januari.
    - b) Januari körs i Excel en sista gång, och appen används från nästa omgång. **Förslag**, eftersom det ger tid för HR-frågan och test.
24. Ska man kunna anmäla intresse för en kurs ("Jag är intresserad")?
    - a) Ja, i v1.21. **Förslag**
    - b) Inte nu.
25. Ska önskemålen synas när en planerare bemannar ett uppdrag?
    - a) Ja, i bemanningsdialogen, i v1.22. **Förslag**
    - b) Bara på personsidan.
26. Vision: hur kopplas en medarbetare till sin funktionschef?
    - a) En funktionschef för hela funktionen.
    - b) En chef per team.
    - c) Chefen sätts per person. **Förslag**, eftersom det fungerar i alla fall.

## Fortsätta i en ny session

- Bygg en release per gren och PR och följ `CLAUDE.md`:
  - EF-migrering med namnet ovan.
  - Ny post i `ReleaseNotes.json`.
  - `db.Log(...)` för varje skrivning, utom Mina anteckningar (se Anteckningar).
  - Policyerna `Planner`, `Admin`, `Utbildning` och `Kompetensmodell`.
  - Designtokens i `tokens.css` och `Expander.vue` för det som fälls ut.
- Den gamla appens kod finns i [thjo100/kompetensmatris](https://github.com/thjo100/kompetensmatris):
  - `wwwroot/app.js` har trädet, kurserna och Kod-vyn.
  - `Outline.cs` tolkar listan.
  - `Models.cs` har `ReplaceTree` med reglerna för Kod-vyn.
  - Testerna i `tests/` kan flyttas med.
- Gör samma ändringar i demoläget (`frontend/src/demo/mockApi.js`) som i backend.
- Uppdatera `docs/funktionsspec.md` (datamodell, roller och beräkning), `docs/egen-data.md` (JSON) och den här planen med ett avsnitt "Så blev det" per release.
- Låt agenterna `resursplanerare` (signalerna och önskemålen i planeringen) och `ux-designer` (planen, trädet och matrisen) granska innan PR.
