# Plan: kompetensmatris, kompetensplaner och utbildningssamordnare

Status 2026-12-14: **beslutad. v1.18–v1.22 är byggda, och v1.23 bygger knappen Flytta in i trädet som sköts upp i v1.20.** Kvar är visionen om medarbetarsamtal och idéerna för senare. Alla 26 följdfrågor är besvarade. Svaren finns under Beslut och i tabellen [Svar på följdfrågorna](#svar-på-följdfrågorna).

- **Ingen import från Excel.** Den första planperioden i appen börjar från noll.
- **Första planperioden körs i appen i januari 2027.** v1.18–v1.20 ska vara klara och testade i början av januari. Se [Tidplan mot januari](#tidplan-mot-januari-2027).
- **Kompetensplanen kan exporteras till en snygg Excel-fil** (.xlsx). Det ska också gå med medarbetarsamtalet i visionen.

Senaste release när planen skrevs: v1.17.1. Planen ger fem releaser, v1.18–v1.22, och **inga breaking changes**. Medarbetarsamtal och rollen Funktionschef är en vision för senare och beskrivs sist.

## Prototyp

UX-skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/CRCrpWG8Vcfuc5VVLJQ8bQ**

Tryck Play på skiss 1–3 för att klicka runt: byt lins och välj område i matrisen, ändra Nu och Mål i planen och se hur förändring, antal förflyttningar och Förra målet räknas om, och öppna Exportera till Excel. All data i skisserna är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `Main.dc.html` | Kompetensmatrisen i appen: trädet, kurser, Behov och täckning, panelen för ett område |
| 2 | `Plan.dc.html` | Min kompetensplan på personsidan: självskattning, mål, förflyttningar med uppföljningsdatum, önskemål, Mina anteckningar och Exportera till Excel. Klickbar |
| 2b | `Excel.dc.html` | Så ser Excel-filen ut: fliken Kompetensplan, och flikarna i samordnarens och samtalets export |
| 3 | `Samordnare.dc.html` | Utbildningssamordnarens översikt: planperioden, Att följa upp, Flera vill samma, Sårbarheter och matrisen |
| 4 | `Anvandare.dc.html` | Admin › Användare med grundroll och tilläggsroller, och vem som ser vad |
| 5 | `Samtal.dc.html` | Vision: medarbetarsamtal med funktionschef |
| 6 | `Inforande.dc.html` | Införandeplanen, tidplanen mot januari och besluten |

## Bakgrund

Önskemål:

- Kompetensmatrisen, som i dag är en egen app ([thjo100/kompetensmatris](https://github.com/thjo100/kompetensmatris)), ska in i Resurs & Kapacitet på ett naturligt sätt. Den ska ge en översikt över de förmågor och kompetenser som funktionen behöver, kopplad till de kompetenser som personerna har angett.
- Varje utvecklare ska kunna göra sin egen kompetensplan på sin personsida. I dag görs den i ett Excel-ark per person, och arkitekten har en kort avstämning med var och en. Appen ska ha en motsvarande variant, inte en exakt kopia.
- En ny roll, **Utbildningssamordnare**, som får se allas kompetensplaner.
- En användare ska kunna ha flera roller, t.ex. Planerare och Utbildningssamordnare.
- Personen ska kunna skriva egna interna anteckningar.
- Varje förflyttning ska kunna ha ett uppföljningsdatum, som blir en signal till utbildningssamordnaren på översikten.
- Kompetensplanen ska kunna exporteras till Excel på ett snyggt sätt.
- Senare: medarbetarsamtal med frågor och svar mellan medarbetaren och en **funktionschef** (ny roll). Det ska också kunna exporteras till Excel.
- Fråga: ska utbildningssamordnaren fylla på kompetenser här, eller ska de hanteras i grafen och synkas hit? Svaret finns under Beslut: trädet flyttar in och redigeras bara här.

## Så fungerar det i dag

**Resurs & Kapacitet:**

- *Kompetenser* (v1.16) är en öppen katalog. Personerna skriver in sina kompetenser som taggar, t.ex. Vue och .NET, och planerare städar listan under Admin › Kompetenser. Det finns ingen nivå och inget mål.
- *Fokusområden* (v1.17) är en kort lista som admin håller, t.ex. Frontend och Test. Planerare utser **områdesansvariga**.
- *Roller:* varje konto har exakt en roll, `User.Role` = Läsare, Teammedlem, Planerare eller Admin. Rollen blir en claim i inloggningskakan, och policyerna `Planner` och `Admin` bygger på den.
- *Export:* Admin › Import och export ger CSV som Excel kan öppna (semikolon, UTF-8 med BOM) och JSON. Appen har inget bibliotek för riktiga Excel-filer.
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
| E Prioritet | arkitekten | Ingen, Låg, Medel eller Hög |
| F Motsvarar nivå | räknas | Ingen 0, Låg 1–2, Medel 3, Hög 4–5 |
| H Din kunskapsförändring | räknas | Ingen förändring, Liten/Medel/Stor ökad kunskap, Liten/Medel/Stor nedtrappning |
| I Kommentarer | personen | Hur personen ska nå målet (kurs, länk), eller varför personen vill trappa ned |
| J, K | räknas | Texten för nivån i C och D, t.ex. 4 = Självständig och trygg, kan göra allt utan stöd |

Ovanför tabellen finns frågor om inriktning, som teamledarna också får se:

- a–c. Nu (6 månader), Imorgon (1–2 år) och Framtid (5–10 år).
- d–h. Jag vill inte jobba med, Jag vill göra mindre, Jag vill göra mer, Vill gärna hjälpa till att bygga upp områden kring, Kan du tänka dig att hålla kurser.

Så går det till i dag:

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
| T-formad kompetens: djup i det rollen kräver och bredd i närliggande områden. | Rework, Martin Fowler (Expert Generalists) | Kompetenstyperna Kärnkompetens och Breddkompetens. |
| Utvecklingsplan mot en annan roll (karriärväg, omskolning). | Karriärstegar som GitLab och Engineering Ladders | Rader mot en annan roll: välj ett annat träd, t.ex. Testare. |
| Nyckelpersonsberoende (bus factor): områden där bara en person kan. | Bus factor, key person risk matrix | Sårbarheter: områden med hög prioritet där högst en person har nivå 4 eller mer, nu eller efter planerade förflyttningar. |
| Uppföljning är det som ger effekt. Båda förbereder sig och delar svaren före samtalet. Förra årets plan följs upp först. | Simployer Dialog, Omställningsfondens mall, ST:s råd om medarbetarsamtal | Uppföljningsdatum per förflyttning, Förra målet och visionen om medarbetarsamtal. |

**Ord från branschen** (svar på fråga 4, 10, 14 och 15):

| Branschen säger | Betyder | Hos oss |
|---|---|---|
| Kompetensmodell, kompetensramverk (competency framework) | Vad rollen eller funktionen behöver. Grunden som en matris byggs på. | Trädet. Policyn i koden heter `Kompetensmodell`. |
| Kompetensmatris (skills matrix, competency matrix) | Rutnätet personer × kompetenser, med nivåer. | Sidan heter **Kompetensmatris**, eftersom den har både trädet och matrisen, och namnet är känt sedan den gamla appen. |
| Core competencies och T-formad kompetens (djup och bredd) | Det alla i rollen behöver, och det som breddar. | **Kärnkompetens** (i dag Bas) och **Breddkompetens** (i dag Bredda min bas). Samordnaren kan lägga till **Spetskompetens** om ni vill skilja ut djupet. |
| Review cycle, cykel | Den återkommande perioden då planerna görs och följs upp. | **Planperiod**, t.ex. Kompetensplan 2027. Ersätter ordet omgång. |
| Taggar, etiketter | Korta ord som väljs från en lista eller skrivs in. | **Märken**, som kompetenserna på personsidan redan är. |

Det vi medvetet inte gör:

- Ingen rangordning eller topplista över personer. Nivåerna är ett underlag för dialog, inte betyg.
- Ingen lärplattform. Kurser är tillfällen med tid och länk, och länkar till t.ex. Pluralsight skrivs i "Hur når jag dit?".
- Inget lönesamtal. Det hålls skilt från utvecklingen, som de flesta mallar rekommenderar.

Källor:

- [Skills gap analysis (Mindtools)](https://www.mindtools.com/develop/career-development/skills-gap-analysis/), [Create a skills matrix (AIHR)](https://www.aihr.com/blog/create-skills-matrix-competency-matrix/), [Skills matrix (Workhuman)](https://www.workhuman.com/blog/skills-matrix/)
- [Skills Base i CivicActions handbok](https://guidebook.civicactions.com/en/latest/common-practices-tools/skills-base/), [Skills Base-recensioner (G2)](https://g2.com/products/skills-base/reviews), [MuchSkills](https://www.muchskills.com/visualise-organisation-skills)
- [Skill will matrix (Personio)](https://www.personio.com/hr-lexicon/skill-will-matrix-defined/), [Skills matrix (Personio)](https://www.personio.com/hr-lexicon/skills-matrix/)
- [Competency matrix vs skill matrix (Creately)](https://creately.com/guides/competency-matrix-vs-skill-matrix/), [Competency vs skill matrix (Zavvy)](https://www.zavvy.io/blog/competency-vs-skill-matrix)
- [T-shaped skills (Rework)](https://resources.rework.com/libraries/employee-competencies/t-shaped-skills), [Expert Generalists (Martin Fowler)](https://www.martinfowler.com/articles/expert-generalist.html)
- [Measurable and meaningful skill levels for developers (Stack Overflow)](https://stackoverflow.blog/2022/07/28/measurable-and-meaningful-skill-levels-for-developers/), [Engineering Ladders](https://github.com/jorgef/engineeringladders), [GitLab Engineering Career Framework](https://handbook.gitlab.com/handbook/engineering/careers/), [Sourcegraph career ladder](https://sourcegraph.com/blog/software-engineer-career-ladder)
- [Region Sörmlands kompetensförsörjningsmodell](https://regionsormland.se/contentassets/d14056b653494adab1761f134f5ce802/region-sormlands-kompetensforsorjningsmodell.pdf), [Questback: mall för kompetenskartläggning](https://www.questback.com/wp-content/uploads/2026/08/Questback_Mall_Kompetenskartlaggning.pdf), [Omställningsfonden: mall för kompetensinventering](https://www.omstallningsfonden.se/media/mqopsh20/mallkompetensinventering.pdf)
- [Bus factor (Wikipedia)](https://en.wikipedia.org/wiki/Bus_factor), [Key person risk matrix (Tkxel)](https://tkxel.com/blog/key-person-risk-matrix-for-smb-leaders/)
- [Simployer Dialog, användarguide](https://support.simployer.com/media/wfgftbkk/användarguide-dialog-sv.pdf), [ST: Att hålla medarbetarsamtal](https://www.st.org/rad-och-stod/chef/halla-medarbetarsamtal)

## Begrepp

| Begrepp | Betyder | I Excel |
|---|---|---|
| **Kompetensmatrisen** | Sidan med trädet över de förmågor och kompetenser som funktionen behöver, ett träd per roll, t.ex. Systemutvecklare. För samordnaren också matrisen personer × nyckelkompetenser. | (egen app i dag) |
| **Område** | En ruta i trädet, t.ex. Backend/server eller Async/await. | |
| **Nyckelkompetens** | Ett område som är en rad i kompetensplanen. Utbildningssamordnaren väljer vilka. | B Nyckelkompetenser |
| **Kompetenstyp** | Grupperingen i planen: **Kärnkompetens** och **Breddkompetens**. | A Område (Bas, Bredda min bas) |
| **Vår prioritet** | Hur viktigt området är för verksamheten: Hög, Medel, Låg eller Ingen. | E Prioritet |
| **Förväntad nivå** | Räknas från prioriteten: Hög 4–5, Medel 3, Låg 1–2, Ingen 0. | F Motsvarar nivå |
| **Nu** | Personens självskattning, 0–5. | C Självskattning |
| **Mål** | Nivån personen vill nå, 0–5. | D Vill till nivå |
| **Förflyttning** | En rad där målet skiljer sig från Nu. Har Hur, uppföljningsdatum och status. | H och I |
| **Planperiod** | En period med kompetensplaner, t.ex. Kompetensplan 2027. | Ett nytt ark per år |
| **Förra målet** | Målet från förra planperioden, som jämförs med årets Nu. | Det som lämnas orört |
| **Mot en annan roll** | Rader från ett annat träd, t.ex. Testare, för den som vill byta roll eller skola om sig. | |
| **Önskemål** | Frågorna a–h om inriktning, plus Roll jag vill utvecklas mot. | Frågorna i mejlet |
| **Märken** | Korta taggar i önskemålen, t.ex. GIS eller Vue. Väljs från en lista eller skrivs in. | |
| **Kompetenser** | Katalogens taggar på personsidan (v1.16). Oförändrat. | |

## Beslut och tolkningar

Siffrorna inom parentes är följdfrågornas nummer.

### En källa: kompetensmatrisen flyttar in

- Trädet flyttar in i Resurs & Kapacitet och **redigeras bara här**, av utbildningssamordnaren och admin (1a, 5a).
- **Ingen synkronisering.** Det är svaret på frågan om grafen och synk:
  - Två källor ger konflikter. Kod-vyn i den gamla appen tar bort noder som inte finns med, och då skulle planernas rader peka på något som försvunnit.
  - Den gamla appen har ett gemensamt lösenord, så ändringar där kan inte loggas per person, som `CLAUDE.md` kräver.
  - En synk är en driftfunktion till, och `CLAUDE.md` säger att driften ska vara enkel.
- Den gamla appens data importeras en gång. **Den gamla appen stängs direkt efter importen**, och dess adress pekar hit (2a):
  - Omdirigeringen görs där den gamla appen publiceras i dag, t.ex. i den omvända proxyn. Ingen kod i appen.
  - Den gamla appens JSON-fil sparas som backup, så att den kan startas igen om v1.19 måste rullas tillbaka.
  - Importen kan köras igen utan dubbletter, t.ex. först som prov i PR-miljön och sedan på riktigt.
- Det personen själv saknar i trädet kan läggas som en **egen rad** i planen. Samordnaren kan flytta in den i trädet med en knapp (efter januari).

### Kompetensmatrisen och katalogen: två saker som kopplas ihop

- **Matrisen** är uppifrån och ned. Den är kurerad och beskriver vad funktionen behöver.
- **Katalogen** (v1.16) är nedifrån och upp. Den består av det personerna skriver om sig själva.
- Ett område i matrisen kan kopplas till en eller flera kompetenser i katalogen. Till exempel kopplas Frontend/klient › JavaScript till JavaScript, TypeScript och Vue. Då visar matrisen hur många som har angett dem, och ett klick leder till Utvecklare med filtret. Detta är **Behov och täckning**.
- Ett område kan kopplas till ett **fokusområde** (v1.17). Då visas fokusområdets områdesansvariga på rutan. Noder som heter *Områdesansvarig* i den gamla appen blir sådana kopplingar vid importen.
- Katalogen får ingen nivå. Nivåer finns bara i kompetensplanen, på nyckelkompetenserna.
- Menyvalet heter **Kompetensmatris** (4a). Se Ord från branschen.

### Nyckelkompetenser och kompetenstyper

- Samordnaren markerar ett område som nyckelkompetens och väljer kompetenstyp. Det görs i appen när v1.19 är klar (6a).
- **Kompetenstyperna** från start är **Kärnkompetens** (det alla i rollen behöver, i dag Bas) och **Breddkompetens** (det som breddar, i dag Bredda min bas). Det följer modellen med T-formad kompetens (10a, med branschens ord). Samordnaren kan byta namn och lägga till fler, t.ex. Spetskompetens.
- En nyckelkompetens får inte ligga under en annan nyckelkompetens, så att raderna inte överlappar.
- Underområdena till en nyckelkompetens visas i planen under *Så kan du lära dig*, med prioritet, länkar och kommande kurser. Då hjälper trädet till att svara på frågan "hur har du tänkt att nå dit?".
- Nyckelkompetenser som saknas i dagens träd, t.ex. Utvecklingsmodell, Arbetssätt och Utvecklarhandbok, lägger samordnaren till. Det kan vara en egen gren, t.ex. Arbetssätt och process.
- En rad i planen sparar nyckelkompetensens namn och kompetenstyp. Om området byter namn eller tas bort finns planen kvar som den var.

### Prioritet och förväntad nivå

- **En prioritet per område:** Hög, Medel, Låg, Ingen eller inte satt. Den ersätter den gamla appens 1/2/3.
- Vid importen blir 1 Hög, 2 Medel och 3 Låg (3a).
- Förväntad nivå räknas som i Excel: Hög 4–5, Medel 3, Låg 1–2, Ingen 0.
- Färgerna i Excel (Hög grön, Låg röd) och i den gamla appen (1 röd, 3 grön) säger olika saker. Appen visar prioriteten med text och en skala i accentfärgen, inte rött och grönt. Rött och grönt läses som bra och dåligt och går inte att skilja åt för alla. Samma sak gäller Excel-exporten.
- **Prioriteten är samma för alla** och sätts i trädet (7a). Den kan inte ändras per person.

### Nivåskalan

En gemensam skala, 0–5. Samordnaren kan ändra texterna:

| Nivå | Text |
|---|---|
| 0 | Ingen erfarenhet eller vill lämna området |
| 1 | Väldigt lite erfarenhet, kan göra lite själv |
| 2 | Grundläggande förståelse, kan göra mer själv men behöver lite stöd |
| 3 | Kan använda i enklare projekt, mesta delen utan stöd |
| 4 | Självständig och trygg, kan göra allt utan stöd |
| 5 | Expert, kan stötta och lära ut till andra (8a) |

- Målet får vara 0–5. Excel säger 1–5, men 0 används i praktiken, t.ex. för AI.
- **Förändring** räknas som skillnaden mellan Mål och Nu (9a): 0 Ingen förändring, +1 Liten ökad kunskap, +2 Medel ökad kunskap, +3 eller mer Stor ökad kunskap. Samma sak nedåt ger Liten, Medel eller Stor nedtrappning.
- Samma regel finns i `Services/CompetencyPlans.cs` och `frontend/src/utils/competency.js`, med samma testfall, som `Employment.cs` och `employment.js`.

### Förflyttningar: få och möjliga att nå

- En förflyttning är en rad där Mål skiljer sig från Nu.
- Den har: *Hur når jag dit?* (text med länkar), **uppföljningsdatum**, status och en uppföljningslogg.
  - Statusarna är Planerad, Pågår, Klar, Pausad och Struken.
  - I uppföljningsloggen skriver personen eller samordnaren datum och en rad text, och kan ändra status.
- Uppföljningsdatumet föreslås från planperioden, t.ex. 1 juni, och kan ändras per rad (12a).
- **Lagom många:** planperioden har ett rekommenderat antal förflyttningar, **1–3** från start (11a). Planen visar "2 förflyttningar · rekommenderat 1–3". Över det visas en mjuk varning med texten från instruktionen, men det går att spara. Det blockerar inget.
- Är *Hur når jag dit?* tom när personen lämnar in, visas en påminnelse. Det är frågan arkitekten alltid ställer.
- För en nedtrappning står det i stället *Varför vill du trappa ned?*, som i Excel.

### Egna rader och rader mot en annan roll

Planen ska fungera även för individuella planer, t.ex. för den som vill bli testare eller projektledare eller skola om sig (13a):

- **Egna rader:** högst fem, med fritext. De ligger under *Egna rader*. Samordnaren kan flytta in en egen rad i trädet med en knapp.
- **Mot en annan roll:** knappen *Lägg till rader mot en annan roll* visar de andra träden i kompetensmatrisen, t.ex. Testare eller Projektledare. Personen väljer ett, och dess nyckelkompetenser läggs till under rubriken *Mot rollen Testare*, med trädets prioritet och förväntade nivå.
  - En plan kan ha rader mot högst en annan roll.
  - Träden för andra roller skapar samordnaren i kompetensmatrisen. Kod-vyn gör det snabbt. Finns inget träd ännu går det att använda egna rader under tiden.
- Önskemålen får fältet **Roll jag vill utvecklas mot** (fritext, eller ett träd). Det syns för samma personer som önskemålen.
- Alla rader räknas på samma sätt: Nu, Mål, Förändring och förflyttning.

### Planperioder och "upp till bevis"

- Ordet **planperiod** ersätter omgång (15a, med branschens ord).
- Samordnaren skapar en planperiod, t.ex. Kompetensplan 2027. Den har:
  - datum för när den öppnar och sista dag
  - en instruktion, som kan vara texten i dagens mejl
  - rekommenderat antal förflyttningar
  - standarddatum för uppföljning
  - vilka som ingår: **alla aktiva resurser av typen Intern, inte konsulter** (15a)
- Den nya planen fylls i så här:
  - **Raderna** kommer från nyckelkompetenserna i trädet.
  - **Förra målet** kommer från förra planperioden i appen. Nu och Mål är tomma.
  - **Önskemålen** kopieras från förra planperioden i appen, med en ruta *Fortfarande aktuellt* på varje.
  - **Rader mot en annan roll** och **egna rader** följer med, med förra målet.
- **Första planperioden börjar från noll.** Excel-arken importeras inte, så det finns inga förra mål och inga önskemål från förra året. "Upp till bevis" börjar i den andra planperioden i appen.
- När personen fyller i Nu visas om förra målet nåddes: **Uppnått** (Nu är minst förra målet), **Delvis** (Nu är högre än förra årets Nu) eller **Inte uppnått**. Därför sparas också förra årets Nu på raden.
  - Om målet inte nåddes frågar planen *Vad hindrade?* med snabbval (Tiden räckte inte, Uppdragen gav inget tillfälle, Ingen passande kurs, Ändrade prioriteringar, Annat) och fritext.
  - Svaren sammanställs för samordnaren. Till exempel: "6 av 14 hann inte på grund av uppdragen" är en signal till planeringen.
- Status för planen: **Utkast**, **Inlämnad** (klar för avstämning) och **Avstämd** (samordnaren markerar efter samtalet, med datum).
  - Planen kan ändras även efter avstämningen. Ändringar därefter märks för samordnaren som *Ändrad efter avstämningen*.
  - **Öppna igen (v1.34, byggt):** en inlämnad plan kan öppnas igen av personen, samordnaren eller admin (`POST .../competency-plan/reopen`). Den blir Utkast, och knappen heter *Lämna in igen*. En avstämd plan öppnas inte direkt: samordnaren ångrar avstämningen först. Rader från trädet som kommit in efter inlämningen (`CompetencyPlanRow.AddedAt` > `SubmittedAt`), t.ex. en ny kärn- eller breddkompetens, märks med *Ny* i en egen färg (`--new-*`), med en ruta överst och antal per kompetenstyp. Samordnarens lista visar *Öppnad igen* och antal nya. Märket försvinner när planen lämnas in igen.
- **Samordnaren får ändra Nu och Mål** i någons plan, t.ex. under avstämningen (16a). Planen visar vem som ändrade senast, och ändringen loggas.

### Önskemål (frågorna a–h)

- Tre horisonter med fritext: **Nu (6 månader)**, **Imorgon (1–2 år)** och **Framtid (5–10 år)**.
- **Roll jag vill utvecklas mot** (se ovan).
- Fyra listor: **Vill inte jobba med**, **Vill göra mindre**, **Vill göra mer** och **Vill hjälpa till att bygga upp**.
  - Varje lista har **märken** och en kommentar (14a). Ett märke är en kort tagg, som kompetenserna på personsidan. Märkena väljs bland områden i matrisen, kompetenser i katalogen och applikationer, eller skrivs som fritext.
  - Med märken kan önskemålen räknas ihop, t.ex. "3 vill göra mer GIS", och matchas mot uppdrag.
- **Hålla kurser:** Gärna, Kan tänka mig eller Helst inte, inom vilka områden och en kommentar. Det ger förslag på kursledare när flera vill samma sak.
- Önskemålen syns för personen, **alla planerare** (teamledare), utbildningssamordnare och admin, och i visionen för personens funktionschef (18a). Resten av planen syns inte för planerare.

### Anteckningar

- **Mina anteckningar:** en lista med daterade anteckningar som bara personen själv ser. Admin och samordnaren ser dem inte heller.
  - En anteckning kan kopplas till en förflyttning.
  - Anteckningarna kommer inte med i JSON-exporten och skrivs inte i ändringsloggen. Det är ett uttalat undantag från regeln i `CLAUDE.md`, eftersom loggen kan läsas av andra.
  - De kommer med i Excel-exporten bara när personen själv exporterar och kryssar i *Ta med mina anteckningar*.
  - Den som har tillgång till databasfilen på servern kan tekniskt läsa dem. Det ska stå i texten "Vem ser vad".
- **Anteckningar från avstämningen:** samordnaren skriver, och personen ser dem. Inga hemliga anteckningar om en person. Personen har ändå rätt att få ut dem enligt GDPR.

### Roller: grundroll och tilläggsroller

- `User.Role` finns kvar som **grundroll**: Läsare, Teammedlem, Planerare eller Admin. Den styr som i dag vad man får läsa och planera.
- Nya **tilläggsroller** läggs i en ny kolumn, `User.ExtraRoles`, som text, t.ex. `Utbildningssamordnare`. Senare kommer `Funktionschef`.
  - De läggs inte i enumen `UserRole`. Då kan en äldre version läsa alla konton efter en rollback. Teammedlem i v1.7 krävde ett manuellt steg vid rollback, och det undviks här.
  - Exempel: Planerare + Utbildningssamordnare, eller Teammedlem + Utbildningssamordnare.
  - Tilläggsrollen kräver ingen viss grundroll.
- Varje roll blir en egen claim. Nya policyer:
  - `Utbildning`: Utbildningssamordnare **eller Admin** (20b). Läser, kommenterar och stämmer av kompetensplaner. Admin ingår på samma sätt som Admin ingår i `Planner`.
  - `Kompetensmodell`: Utbildningssamordnare eller Admin (5a). Ändrar trädet, kurserna, nivåtexterna och kompetenstyperna.
- **Vilka som blir utbildningssamordnare** (17): admin ger rollen själv under Admin › Användare. Det går sedan v1.18 och gäller direkt. Ingen behöver bestämmas i förväg. Rollen ska bara vara utdelad innan planperioden öppnar.

### Vem ser vad

| Del | Personen | Utbildnings­samordnare | Admin | Planerare | Funktionschef (vision) | Övriga |
|---|---|---|---|---|---|---|
| Kompetensmatrisen: träd, prioritet och kurser | läsa | ändra | ändra | läsa | läsa | läsa |
| Behov och täckning från katalogen | läsa | läsa | läsa | läsa | läsa | läsa |
| Nivåer sammanställda (linsen Nivåer) | – | läsa | läsa | läsa, minst 3 svar | – | – |
| Nivåer per person (matrisen, Excel) | – | läsa | läsa | – | – | – |
| Nu, Mål, Hur, förflyttningar, Förra målet | ändra | ändra | ändra | – | läsa, egna medarbetare | – |
| Önskemål (a–h) | ändra | läsa | läsa | läsa | läsa, egna medarbetare | – |
| Anteckningar från avstämningen | läsa | ändra | ändra | – | – | – |
| Planen som Excel | sin egen | alla | alla | – | egna medarbetare | – |
| Mina anteckningar | ändra | – | – | – | – | – |

- **Planerare ser sammanställda nivåer när minst 3 har svarat** (19a), till exempel "Säkerhet: 2 på nivå 1, 4 på nivå 2, 1 på nivå 3, 3 vill höja sig". De ser aldrig en enskild persons nivå. Gränsen gäller per nyckelkompetens och per urval: filtrerar planeraren på ett team där färre än 3 har svarat syns inga siffror. Önskemålen ser planerare som förut.
- "Läsare" och "Teammedlem" ser bara sin egen plan.
- Läs-API:erna för matrisen är öppna som de andra, om inte "Kräv inloggning" är på.
- Planer kräver alltid inloggning.

### Integritet

- Självskattningar och önskemål är personuppgifter. Planen har en ruta "Vem ser vad" med tabellen ovan, och ändamålet: kompetensutveckling och planering av uppdrag.
- **Ingen särskild HR-förankring** före första planperioden (22b). Rutan "Vem ser vad" i appen räcker som information till medarbetarna.
- **Ändringsloggen:** ändringar i planer loggas med neutrala rader utan innehåll, t.ex. "Kalle Anka lämnade in Kompetensplan 2027". Typen är Kompetensplan, och raderna visas bara för utbildningssamordnare, admin och personen själv.
- Planerna kommer inte med i appens JSON- och CSV-export under Admin › Import och export, på samma sätt som profilbilderna. De finns i backupen av databasen. Excel-exporten av en plan är något annat: den görs från planen av den som får läsa planen.
- **Gallring:** innevarande och förra planperioden behålls (21a). Samordnaren tar bort äldre planperioder med en knapp. Inget jobb körs automatiskt. När en resurs tas bort försvinner personens planer och anteckningar.

### Export till Excel

Kompetensplanen ska kunna exporteras till Excel på ett snyggt sätt. Det blir en riktig Excel-fil (.xlsx) med formatering, inte CSV:

- **Bibliotek:** `DocumentFormat.OpenXml` (Microsofts Open XML SDK, MIT-licens), med en liten hjälpklass `Services/Xlsx/XlsxWriter.cs` för flikar, stilar, kolumnbredder, sammanslagna celler, låsta rubriker, filter och utskriftsinställningar.
  - ClosedXML ger kortare kod, men drar in sju paket till. Ett av dem är SixLabors.Fonts, där nyare versioner har en annan licens (Six Labors Split License). Det undviks.
  - Att bygga filen i webbläsaren skulle fungera i demoläget, men behörigheterna och testerna finns i backend. I demoläget döljs knappen, som de andra exporterna.
- **Filnamn:** `Kompetensplan 2027 – Kalle Anka.xlsx`.
- **Flikar i en plan:**
  1. **Kompetensplan:** rubrik med namn, team, planperiod, status och datum för inlämnad och avstämd, och raden "Bara för Kalle Anka, utbildningssamordnare och admin". Tabellen är grupperad på kompetenstyp, med kompetenstypen i en sammanslagen cell i första kolumnen, som i dagens ark. Kolumner: Kompetenstyp, Nyckelkompetens, Vår prioritet, Förväntad nivå, Förra målet, Resultat, Nu, Mål, Förändring, Hur når jag dit, Uppföljning, Status, Nivå nu (text), Nivå mål (text). Under tabellen: antal förflyttningar och det rekommenderade.
  2. **Önskemål:** horisonterna, Roll jag vill utvecklas mot, de fyra listorna med märken och kommentar, och Hålla kurser.
  3. **Uppföljning:** en rad per anteckning i uppföljningsloggen, med nyckelkompetens, datum, vem, text och status efter.
  4. **Avstämning:** anteckningarna från avstämningen som vanlig text, och vem som stämde av och när.
  5. **Nivåskala:** nivåtexterna 0–5, förväntad nivå per prioritet och reglerna för förändring.
  6. **Mina anteckningar:** bara när personen själv exporterar och kryssar i rutan. Annars finns fliken inte.
- **Snyggt:**
  - Rubrikraden i appens accentfärg med vit fet text. Tunna linjer och luft.
  - Nu och Mål som tal, centrerade, med en ljus skala i accentfärgen (0 vit, 5 mörkast). Mål som är en förflyttning är fetstil.
  - Prioriteten som text med en grå-blå skala, inte rött och grönt.
  - Radbrytning i långa texter och rimliga kolumnbredder.
  - Låsta rubriker och de två första kolumnerna, och filter på tabellen.
  - Utskrift: liggande A4, en sida bred, rubrikraden upprepas, sidfot med namn, planperiod och sidnummer.
  - Riktiga tal och datum, så att det går att sortera och räkna.
- **Behörighet:** samma som för hela planen. Andra får 404.
- Exporten är en läsning och loggas inte, som de andra exporterna.

I v1.21 blir samordnarens export av matrisen också en Excel-fil, och i visionen exporteras medarbetarsamtalet på samma sätt.

## Tidplan mot januari 2027

Första planperioden körs i appen i januari 2027 (23a). Det är tajt, så delar av v1.19 som inte behövs för planerna flyttas till februari.

| När | Vad |
|---|---|
| v. 51 (14–18 dec) | **v1.18** Tilläggsroller. Admin ger rollen Utbildningssamordnare. |
| v. 51–52 (till 23 dec) | **v1.19** Kompetensmatrisen, januariversionen: trädet, panelen, redigering, Kod-vyn, nyckelkompetenser och kompetenstyper, kurser och importen. Importen körs och den gamla appen stängs. |
| Mellandagarna och v. 1 (till 8 jan) | **v1.20** Min kompetensplan, med Excel-exporten. Testas i PR-miljön av samordnaren och en eller två utvecklare. Samordnaren lägger in nyckelkompetenserna i trädet. |
| 8 jan | **Beslutspunkt.** Är v1.20 inte klar flyttas öppningen en vecka. Räcker inte det körs januari i Excel en sista gång, och appen börjar från noll med nästa planperiod. |
| ca 11 jan | Samordnaren skapar och öppnar **Kompetensplan 2027**. |
| från ca 18 jan | Avstämningarna börjar när de första planerna är inlämnade. Det kan bli någon vecka senare än vanligt. Sista dag t.ex. 31 jan. |
| februari | **v1.21** Uppföljning och översikt, och det som flyttats från v1.19: linsen Behov och täckning, sökgrupperna och kortet Kommande kurser. De första uppföljningsdatumen (t.ex. 1 juni) ligger långt fram. |
| mars | **v1.22** Önskemål i planeringen. |

Det som kan vänta till februari om tiden inte räcker, i den här ordningen:

1. *Lägg till rader mot en annan roll*. Egna rader fungerar under tiden.
2. Samordnarens knapp *Flytta in i trädet* för egna rader.
3. Utskriftslayouten. Excel-exporten räcker för att dela och skriva ut.

## Faser

### Steg 0 · Förbered (december)

- Gå igenom skisserna med arkitekten, de två som tar fram kurserna och teamledarna.
- Admin ger rollen Utbildningssamordnare under Admin › Användare (17). Det går sedan v1.18.
- Hämta den gamla kompetensmatrisens export (`GET /api/data`) och ett tomt Excel-ark (mallen), så att nyckelkompetenserna och kompetenstyperna kan läggas in i trädet. Personernas ifyllda ark behövs inte.
- Bestäm var den gamla appens adress ska peka när den stängs.
- Ingen kod ändras.

### v1.18 · Tilläggsroller och Utbildningssamordnare (storlek: liten)

Innehåll:

- **Admin › Användare:**
  - Formuläret har Grundroll som förut och Tilläggsroller som kryssrutor, med en rad om vad rollen får.
  - Listan visar grundrollen och tilläggsrollerna som märken och kan filtreras på roll.
  - Rollmatrisen får raderna Kompetensmatris och Kompetensplaner.
- Inloggningen ger en claim per roll. En ändring gäller från nästa anrop, på samma sätt som när grundrollen ändras i dag.
- Ändringar loggas, t.ex. "Anna Svensson fick tilläggsrollen Utbildningssamordnare".
- Frontend: `hasRole(roll)` och `isCoordinator` (samordnare eller admin) i `store.js`. Menyn visar Kompetensplaner för samordnare och admin från v1.20.

Datamodell, bara tillägg:

- `User.ExtraRoles` (text, valfri, kommaseparerad).
- Migrering `Tillaggsroller`.

API:

- `UserDto` och `MeDto` får `ExtraRoles` (lista) sist.
- `UserRequest` får en valfri `ExtraRoles`. Null lämnar dem orörda.
- Okända roller stoppas med ett tydligt fel.
- Policyerna `Utbildning` och `Kompetensmodell`, båda med Admin.

Import och export: oförändrat. Användare finns inte i JSON.

Tester:

- Claims för flera roller.
- Policyerna, och att Admin ingår i båda.
- Loggning.
- Okänd roll stoppas.

Rollback till v1.17 går bra. Den äldre versionen läser inte `ExtraRoles`, och kontona har kvar sin grundroll.

**Så blev det (v1.18.0, 2026-12-12):**

- Som planerat: `User.ExtraRoles`, migreringen `Tillaggsroller`, en claim per roll, policyerna `Utbildning` och `Kompetensmodell` med Admin, `ExtraRoles` sist i `UserDto`, `MeDto` och `UserRequest`, och loggraderna.
- Logiken ligger i `Services/Roles.cs` och `frontend/src/utils/roles.js`. Admin › Användare och demoläget använder dem.
- **Rollen gäller från nästa anrop.** Tidigare gällde en ändrad roll först från nästa inloggning, eftersom rollen bara låg i cookien. Nu läser servern kontot vid varje anrop (`OnValidatePrincipal`) och byter claims när rollen eller namnet har ändrats. Ett konto som görs inaktivt eller tas bort loggas ut direkt. Det kostar en enkel uppslagning per anrop.
- Roller som versionen inte känner till (t.ex. Funktionschef från en senare version) ger ingen behörighet men behålls när admin sparar kontot. Då går det att gå tillbaka en version utan att roller försvinner.
- Rollmatrisen har en kolumn **+ Samordnare** för vad tilläggsrollen lägger till. Raderna för kompetensmatris och kompetensplaner är märkta *Kommer*.
- Användarmenyn visar alla roller, t.ex. "Planerare + Utbildningssamordnare".
- Demokontot `planerare` är också utbildningssamordnare.
- Inga endpoints använder de nya policyerna än. Menyn Kompetensplaner kommer med v1.20.

### v1.19 · Kompetensmatrisen flyttar in (storlek: stor)

Innehåll i januariversionen:

- **Ny sida `/kompetensmatris`** med menyval Kompetensmatris. Den gamla appens funktioner flyttas till Vue:
  - trädet som organisationskarta, sök, zoom, Expandera alla och Fäll ihop
  - flera träd med en meny
  - kurser: etikett på rutan, remsa överst, popup med *Anslut i Teams* och *Lägg till i kalender* (.ics), Tidigare kurser
  - **Kod-vyn** (F7) med Tab och Skift+Tab, förhandsvisning av ändringar och fråga innan något tas bort. Raden `[Hög] Async/await` sätter prioritet. `[1]`, `[2]` och `[3]` fungerar också och översätts.
- **Mobil och tillgänglighet:** under 768 px visas trädet som en indragen lista som kan fällas ut. Listan finns också som eget läge på dator, för skärmläsare.
- **Panelen för ett område** öppnas med ett klick på rutan. Den visar:
  - beskrivning, länkar och prioritet med förväntad nivå
  - om området är nyckelkompetens och vilken kompetenstyp
  - kopplade kompetenser med antal personer
  - fokusområde och områdesansvariga
  - kommande kurser
- **Redigera** (Kompetensmodell):
  - `+` lägger till ett underområde direkt i trädet. Flytta med pilar eller dra.
  - ✎ öppnar dialogen med namn, prioritet, beskrivning (rich text, sanerad som Om mig), länkar, Nyckelkompetens med kompetenstyp, Kopplade kompetenser (`SkillPicker` utan Lägg till ny) och Fokusområde.
  - Ta bort frågar först och säger hur många planer som har en rad på området. Raderna finns kvar med sitt namn.
  - Kompetenstyperna och nivåtexterna ändras under en flik *Inställningar* på sidan.
- **Kurser** (Kompetensmodell): lägg till, ändra och ta bort. Kursledaren kan vara fritext eller en resurs, som då länkas till personsidan.
- **Import** under Admin › Import och export, *Kompetensmatris (JSON från den gamla appen)*:
  - Förhandsvisningen visar antal områden och kurser, hur prioriteterna översätts (1 Hög, 2 Medel, 3 Låg) och noderna som heter Områdesansvarig, med förslag på fokusområde.
  - Importen kan köras igen. Den känner igen noderna på deras gamla id.

Flyttas till v1.21 (februari):

- **Lins: Behov och täckning.** Varje ruta visar prioritet och antal personer med kopplade kompetenser, t.ex. "7". Ett klick leder till `/utvecklare?kompetens=…`. Rutor med hög prioritet och få personer markeras.
- **Sök:** nya grupper Kompetensmatris (områden) och Kurser.
- **Översikt:** kortet *Kommande kurser*.

Datamodell, bara tillägg:

- `CompetencyNode`: `Id`, `ParentId` (valfri, rot = träd), `Title`, `Priority` (Hog, Medel, Lag, Ingen eller null), `DescriptionHtml`, `SortOrder`, `IsKeyCompetency`, `CompetencyType` (valfri), `FocusAreaId` (valfri), `ExternalId` (den gamla appens id), `CreatedAt`.
- `CompetencyNodeLink`: `Id`, `NodeId`, `Title`, `Url`, `SortOrder`.
- `CompetencyNodeSkill`: `NodeId`, `SkillId`. Kopplingen till katalogen.
- `Course`: `Id`, `NodeId`, `Title`, `Start`, `End`, `Url`, `TeacherName`, `TeacherResourceId`, `Description`, `ExternalId`.
- `AppSettings.CompetencyLevels`: nivåtexterna som JSON, och `CompetencyTypes`: kompetenstyperna, från start Kärnkompetens och Breddkompetens.
- Migrering `Kompetensmatris`.
- Sammanslagning i katalogen (v1.16) flyttar kopplingarna till den kompetens som blir kvar.

API:

- `GET /api/competency/model`: träd, kurser, nivåtexter, kompetenstyper och antal per kopplad kompetens. Öppet för läsning. Antalet räknar bara personer som visar sina kompetenser.
- `POST`, `PUT`, `DELETE /api/competency/nodes…`, `POST /api/competency/nodes/{id}/move`, `PUT /api/competency/trees/{id}` (Kod-vyn) och `POST /api/competency/nodes/outline` (klistra in). Alla kräver Kompetensmodell.
- `PUT /api/competency/settings` (Kompetensmodell): nivåtexter och kompetenstyper.
- `POST`, `PUT`, `DELETE /api/competency/courses…` (Kompetensmodell) och `GET /api/competency/courses/{id}.ics` (öppen).
- `POST /api/competency/import/preview` och `POST /api/competency/import` (Admin).

Import och export:

- JSON: ny valfri del `competencyModel` med `nodes` (`id`, `parentId`, `title`, `priority`, `description`, `links`, `keyCompetency`, `competencyType`, `skills` som namn, `focusArea` som namn) och `courses`. Importen lägger till och uppdaterar, men tar inte bort något.
- CSV: oförändrat.

Tester:

- Kod-vyn: namnbyte, flytt och borttag behåller id, beskrivning och kurser, som i den gamla appens tester.
- Ingen nyckelkompetens under en annan.
- Importen: prioriteter, Områdesansvarig, och att en andra körning inte ger dubbletter.
- Behörigheter och loggning.
- JSON fram och tillbaka.
- Vitest för trädets hjälpfunktioner, som tolkningen av listan och Kod-vyns diff.

Rollback till v1.18 går bra. Tabellerna läses inte av den äldre versionen. Den gamla appen startas igen från sin sparade JSON-fil om det behövs.

**Så blev det (v1.19.0, 2026-12-14):**

- Som planerat: sidan, panelen, redigeringen, Kod-vyn, kurserna, inställningarna, importen och `competencyModel` i JSON. Lins, sökgrupper och översiktskortet väntar till v1.21.
- Logiken ligger i `Services/Competency.cs` och `Services/CompetencyImport.cs` på servern och `frontend/src/utils/competency.js` i webbläsaren. Endpoints i `Endpoints/CompetencyEndpoints.cs`.
- **Ta bort** frågar först och tar bort allt under området och dess kurser. Det finns inga planer än, så dialogen säger att planerna (v1.20) kommer att behålla raderna med namnet.
- **Dra och släpp** lägger området sist under målet. Ordningen bland syskonen ändras med pilarna.
- Flera rader som klistras in i `+`-fältet läggs till som en lista med indrag (`POST /api/competency/nodes/outline`).
- Kod-vyn känner igen raderna på sitt id. Nya rader får nya områden, och sammanfattningen visas innan sparning.
- Importen gör Områdesansvarig till fokusområde bara när ett fokusområde väljs eller föreslås. Annars blir noden ett vanligt område, så att inget försvinner. Kurser på noden flyttas till området ovanför.
- JSON-importen matchar på `id` mot både det gamla id:t och appens eget id, så export och import fram och tillbaka ger inga dubbletter. Okända kompetenstyper läggs till i inställningarna.
- Kompetenser som är kopplade till matrisen rensas inte bort ur katalogen.

### v1.20 · Min kompetensplan (storlek: stor)

Innehåll:

- **Planperioder** under Kompetensplaner › Planperioder (Utbildning): skapa, ändra och stänga, med fälten under Beslut.
- **Personsidan** får delen *Kompetensplan*. Den syns för personen själv, samordnare och admin. Planen redigeras på `/person/:slug/kompetensplan`:
  - **Huvudet** visar planperiod, status, sista dag, hur många rader som är ifyllda, antal förflyttningar mot det rekommenderade, och knapparna *Lämna in*, *Exportera till Excel* och *Skriv ut*.
  - **Raderna**, grupperade på kompetenstyp, har kolumnerna nyckelkompetens, Vår prioritet, förväntad nivå, Förra målet med Uppnått/Delvis/Inte, Nu (0–5), Mål (0–5), Förändring, Hur når jag dit och Uppföljning.
    - Nu och Mål väljs med knappar, och texten för nivån visas under.
    - En rad som fälls ut visar nivåtexterna, *Så kan du lära dig* (underområden och kurser), uppföljningsloggen och *Vad hindrade?* om förra målet inte nåddes.
    - På mobil blir varje rad ett kort.
  - **Egna rader** (högst fem) och **Mot en annan roll** (ett annat träd), se Beslut.
  - **Önskemål** (a–h och Roll jag vill utvecklas mot) som ett eget kort.
  - **Mina anteckningar** i en sidopanel med ett lås och "Bara du ser detta".
  - **Anteckningar från avstämningen** som ett kort som samordnaren skriver i.
  - Rutan **Vem ser vad**.
- **Exportera till Excel:** en .xlsx enligt [Export till Excel](#export-till-excel). Personen själv får rutan *Ta med mina anteckningar*, som är urkryssad från början.
- **Samordnaren** ser en enkel lista över planerna i planperioden: person, team, status, antal förflyttningar och nästa uppföljning. Samordnaren kan öppna, kommentera, exportera och markera en plan som avstämd. Resten av översikten kommer i v1.21.
- Samordnaren kan fylla i en plan åt någon som inte har ett konto, t.ex. under avstämningen. Planen visar vem som ändrade senast.
- Ändringar sparas automatiskt, som på Redigera min sida.

Datamodell, bara tillägg:

- `CompetencyPeriod`: `Id`, `Name`, `OpensOn`, `DueOn`, `ClosedAt`, `InstructionsHtml`, `RecommendedMoves`, `DefaultFollowUpOn`, `ResourceTypes`, `TeamIds`, `CreatedAt`.
- `CompetencyPlan`: `Id`, `ResourceId`, `PeriodId` (unik tillsammans), `TreeId`, `OtherRoleTreeId` (valfri), `Status` (Utkast, Inlamnad, Avstamd), `SubmittedAt`, `ReviewedAt`, `ReviewedBy`, `ReviewNotesHtml`, `GoalNow`, `GoalTomorrow`, `GoalFuture`, `TargetRole`, `TeachWillingness`, `TeachComment`, `UpdatedAt`, `UpdatedBy`.
- `CompetencyPlanRow`: `Id`, `PlanId`, `NodeId` (valfri, null = egen rad), `Title` (sparat namn), `Group` (sparad rubrik: kompetenstypen, *Mot rollen Testare* eller *Egna rader*), `Current`, `Target`, `PreviousCurrent`, `PreviousTarget`, `HowText`, `Hindrance`, `HindranceText`, `FollowUpOn`, `MoveStatus`, `SortOrder`.
- `CompetencyPlanWish`: `Id`, `PlanId`, `Kind` (VillInte, Mindre, Mer, ByggaUpp, HallaKurs), `NodeId`, `SkillId`, `ApplicationId` (alla valfria), `Text`, `StillRelevant`, `SortOrder`.
- `CompetencyFollowUp`: `Id`, `RowId`, `Date`, `AuthorName`, `Text`, `StatusAfter`.
- `PrivateNote`: `Id`, `ResourceId`, `RowId` (valfri), `Text`, `CreatedAt`, `UpdatedAt`.
- Allt tas bort tillsammans med resursen.
- Migrering `Kompetensplaner`.
- Nytt NuGet-paket: `DocumentFormat.OpenXml`.

API:

- `GET`, `POST`, `PUT /api/competency/periods…` (Utbildning). `GET /api/competency/periods/current` för den inloggade.
- `GET /api/people/{id}/competency-plan?period=`:
  - personen själv och Utbildning (samordnare och admin) får hela planen
  - Planner får bara önskemålen
  - alla andra får 404, så att det inte går att se om en plan finns
- `PUT /api/people/{id}/competency-plan` (personen själv eller Utbildning) sparar rader och önskemål.
- `POST …/other-role` (personen själv eller Utbildning) lägger till eller tar bort rader mot en annan roll.
- `POST …/submit` (personen själv eller Utbildning) och `POST …/review` (Utbildning).
- `GET /api/people/{id}/competency-plan.xlsx?period=&notes=` (personen själv eller Utbildning). `notes=true` gäller bara för personen själv.
- `POST /api/competency/rows/{id}/follow-ups` (personen själv eller Utbildning).
- `GET`, `POST`, `PUT`, `DELETE /api/me/notes`: bara den egna resursen. Det finns ingen adress med någon annans id.
- `GET /api/competency/plans?period=` (Utbildning): listan.

Import och export:

- JSON och CSV under Admin › Import och export: planer och anteckningar kommer inte med (se Integritet).
- Excel-exporten av en plan finns på planen.
- Utskrift: planen har en utskriftsvänlig layout, så att den kan sparas som PDF (kan vänta till februari).

Tester:

- **Behörighetsmatrisen** för varje roll och del. Detta är det viktigaste:
  - Admin får samma åtkomst som samordnaren.
  - Planerare får bara önskemålen.
  - Läsare och Teammedlem får 404 på andras planer.
  - Anteckningar kan bara läsas av personen själv.
- Beräkningarna: förändring, förväntad nivå, Uppnått/Delvis/Inte och antal förflyttningar.
- Ny planperiod: Förra målet, önskemålen, egna rader och rader mot en annan roll följer med, Nu och Mål är tomma. Den första planperioden har inga förra mål.
- Rader mot en annan roll: bara ett annat träd, och de tas bort tillsammans.
- **Excel-exporten:**
  - Filen öppnas med Open XML SDK och `OpenXmlValidator` hittar inga fel.
  - Flikarnas namn och viktiga celler: namn, planperiod, en rads Nu och Mål.
  - Samma 404 som planen. Planerare får 404.
  - Fliken Mina anteckningar finns bara med `notes=true` när personen själv exporterar. En samordnare med `notes=true` får ingen sådan flik.
  - Å, ä, ö, `&` och `<`, långa texter och HTML i avstämningsanteckningarna (blir vanlig text).
  - Filnamnet med å, ä och ö.
- Loggraderna innehåller inget innehåll och visas bara för rätt personer.
- Vitest för `utils/competency.js` med samma fall som backend.
- Demoläget: `mockApi.js` har en plan för Kalle Anka, och demoanvändaren är samordnare. Knappen Exportera till Excel döljs.

Rollback till v1.19 går bra. Tabellerna läses inte av den äldre versionen.

**Så blev det (v1.20.0, 2026-12-14):**

- Som planerat: planperioder, planen på personsidan, förflyttningar med uppföljning, önskemål, Mina anteckningar, avstämning, samordnarens lista och Excel-exporten. Logiken ligger i `Services/CompetencyPlans.cs`, endpoints i `Endpoints/CompetencyPlanEndpoints.cs` och Excel i `Services/Xlsx/`.
- **Rekommenderat antal förflyttningar** sparas som ett tal (högsta), och visas som "1–N".
- Raderna har en typ (`Kind`: Trad, AnnanRoll, Egen) i stället för separata tabeller. Kommentarerna till önskemålen sparas som JSON på planen (`WishComments`).
- Planen skapas när personen eller en samordnare öppnar den, inte när perioden skapas. Listan visar Ej påbörjad för personer utan plan eller med en tom plan.
- Sparningar av samma person inom 30 minuter slås ihop till en rad i ändringsloggen.
- **Flytta in i trädet** (en egen rad blir ett område i matrisen) gjordes inte i v1.20. Den kom i v1.23, se nedan.
- Skriv ut använder webbläsarens utskrift med egen CSS. Excel-filen har eget utskriftsformat.
- Demoläget har samma regler och demodata som servern. Excel-exporten finns inte i demoläget.
- Planerna finns inte i JSON-exporten.

### v1.21 · Uppföljning och översikt för utbildningssamordnaren (storlek: medel)

Innehåll:

- **Ny sida `/kompetensplaner`** (Utbildning) med flikarna:
  - **Planperioden:** status per person och team, inlämnade, avstämda, ej påbörjade och dagar kvar till sista dag.
  - **Att följa upp:** förflyttningar vars uppföljningsdatum har passerat eller infaller inom 14 dagar. Sorterad på datum, med snabbknappen *Lägg till uppföljning*.
  - **Flera vill samma:** områden där minst 3 vill höja sig (inställning). Visar vilka, deras Nu och Mål, vem som vill hålla kurs i området, och knappen *Skapa kurs*, som öppnar kursdialogen för området. Här syns också hur många som vill mot en annan roll, t.ex. "2 vill mot rollen Testare".
  - **Sårbarheter:** områden med prioritet Hög eller Medel där högst en person har nivå 4 eller mer. Det räknas på nivån nu och på nivån efter de planerade förflyttningarna, t.ex. "GIS: bara Erik på 4, och Erik vill trappa ned".
  - **Matris:** personer × nyckelkompetenser som värmekarta. Varje cell visar Nu och en pil mot Mål. Den kan filtreras på team och kompetenstyp. Längst ned står antalet på nivå 4 eller mer och förväntad nivå.
  - **Hinder:** sammanställningen av *Vad hindrade?*.
- **Exportera till Excel** (Utbildning): `Kompetensmatris 2027.xlsx` med flikarna
  - *Sammanfattning:* status, sårbarheter, flera vill samma och hinder
  - *Matris:* personer × nyckelkompetenser, cellen "3 → 4" färgad efter Nu
  - *Planer:* en rad per person och nyckelkompetens med alla kolumner, med filter, så att den går att använda i en pivottabell
  - *Uppföljningar:* alla förflyttningar med uppföljningsdatum, sorterade på datum
- **Översikt:** kortet *Att hålla koll på* får raderna för samordnaren, t.ex. "3 uppföljningar har passerat", "5 planer är inte inlämnade, sista dag 31 januari" och "Säkerhet: 4 vill höja sig".
- **Kompetensmatrisen, linsen Nivåer:** varje nyckelkompetens visar fördelningen av Nu och hur många som vill höja sig. Samordnare och admin ser alltid siffrorna och kan klicka sig vidare till vilka det är. Planerare ser bara siffrorna, och bara när minst 3 har svarat på nyckelkompetensen i urvalet. Annars står det "Färre än 3 svar" (19a).
- **Kurser:** knappen *Jag är intresserad* i kurspopupen, för den som är inloggad med en resurs (24a). Samordnaren ser de intresserade. En kurs på ett område visas också i planen, på raden för området: "Kursen passar din förflyttning".
- **Från v1.19:** linsen Behov och täckning, sökgrupperna och kortet Kommande kurser.

Datamodell, bara tillägg:

- `CourseInterest`: `CourseId`, `ResourceId`, `CreatedAt`.
- `AppSettings`: `CourseCandidateThreshold` (3) och `FollowUpWindowDays` (14).
- Migrering `Kompetensuppfoljning`.

API:

- `GET /api/competency/overview?period=` (Utbildning): status, uppföljningar, kurskandidater, sårbarheter och hinder.
- `GET /api/competency/levels?period=&team=` (Planner eller Utbildning): fördelningen av Nu och antalet som vill höja sig, per nyckelkompetens. Utan namn. För planerare är siffrorna null när färre än 3 har svarat.
- `GET /api/competency/matrix?period=&team=` (Utbildning) och `GET /api/competency/matrix.xlsx?period=&team=` (Utbildning).
- `POST` och `DELETE /api/competency/courses/{id}/interest`.

Tester:

- Signalerna: datumfönstret, tröskeln och Sårbarheter efter planerade förflyttningar.
- Planerare får sammanställda nivåer först vid 3 svar per nyckelkompetens och urval, aldrig namn och aldrig matrisen eller Excel-exporten. Samordnare och admin får alltid siffrorna.
- Excel-exporten av matrisen: flikar, filter och behörighet.
- Behörigheter.

Rollback till v1.20 går bra.

**Så blev det (v1.21.0, 2026-12-14):**

- Som planerat: flikarna på `/kompetensplaner` (`?flik=uppfolj`, `flera`, `sarbar`, `matris`, `hinder`; Planperioden är startfliken och Planperioder ligger kvar), Excel-exporten av matrisen, raderna i Översikten, linserna, Jag är intresserad och raden i planen. Beräkningarna ligger i `Services/CompetencyInsights.cs`, endpoints i `Endpoints/CompetencyInsightEndpoints.cs` och Excel i `Services/Xlsx/CompetencyMatrixXlsx.cs`.
- Allt räknas på aktiva personer i planperioden. Personer utanför periodens urval räknas med när de har en plan. Med `?team=` räknas bara teamets personer.
- **Efter förflyttningarna** är Mål där det finns, annars Nu. En struken förflyttning räknas som Nu. Vill höja sig är Mål högre än Nu och inte struken.
- **Flera vill samma** och **Att följa upp** har inställningarna under Kompetensmatris › Inställningar (1–50 personer, 0–365 dagar). Kursledarna hämtas ur önskemålen *Kan hålla kurser i* med samma område eller samma namn.
- **Linserna** väljs i kompetensmatrisens verktygsrad (`?lins=tackning` eller `nivaer`). Nivåer kan filtreras på team. Panelen för ett område visar Nivåer i planerna och, för samordnare och admin, vilka. Behov och täckning leder till Utvecklare när området har en kopplad kompetens, annars till panelen.
- **Jag är intresserad** loggas i ändringsloggen ("Kalle Anka är intresserad av kursen …"). Antalet syns för alla, namnen bara för samordnare och admin. Kurser som har varit går inte att anmäla intresse till.
- Översikten visar samordnarens rader i en egen del, *Kompetensplaner*, överst i kortet, så att de inte göms bakom överbeläggningarna. Kortet *Kommande kurser* visar de fem närmaste för alla.
- Sökningen leder till `/kompetensmatris?omrade=` och `?kurs=`, som öppnar panelen eller kurspopupen i rätt träd. Kurser som var för högst 90 dagar sedan hittas också, märkta Har varit.
- Demodata: nyckelkompetenserna har fått prioriteter, och Anna Svensson (inlämnad, vill trappa ned i Backend/server) och Lisa Berg (avstämd, en uppföljning som har passerat och ett hinder) har planer. Då vill tre höja sig i Frontend/klient. Lisa är intresserad av kursen i async/await. Samma i demoläget, som saknar Excel-exporten.

### v1.22 · Önskemål i planeringen (storlek: liten)

Innehåll:

- **Personsidan:** kortet *Önskemål* för planerare, samordnare, admin och personen själv.
- **Bemanna ett uppdrag** (`AllocationDialog.vue`): bredvid varje person visas önskemål som matchar uppdragets applikationer, teknik (fälten i applikationsregistret) och kompetenser (25a). Till exempel "Vill göra mer: Vue" eller "Vill inte jobba med: CMS". Matchningen kan också användas för att sortera. Det tar upp idén *Sortera på kompetens när man bemannar* från förra planen.
- **Teamsidan:** kortet *Teamets önskemål*, bara för planerare.
- **Utvecklare** (KAN): filtret *Vill göra mer av*, bara för planerare.

Datamodell: inget nytt.

API: `GET /api/people/wishes?team=` (Planner).

Tester: matchningen och att önskemål inte syns för Läsare och Teammedlem.

Rollback till v1.21 går bra.

**Så blev det (v1.22.0, 2026-12-14):**

- Som planerat, med `GET /api/people/wishes?team=&assignment=` (Planner). Logiken ligger i `Services/Wishes.cs` och `frontend/src/utils/wishes.js`, med samma testfall.
- Önskemålen tas från varje aktiv persons senaste plan i en planperiod som har öppnat, utan dem som markerats som inte längre aktuella.
- **Matchningen** jämför märkets ord med uppdragets applikationer, teknikfälten och uppdragets namn, på samma sätt som kompetenser (Vue matchar Vue 3, Java matchar inte JavaScript). Kompetensernas andra stavningar och områdenas kopplade kompetenser räknas med. Teknikfälten: länkar räknas inte, Ja blir fältets namn (Container), och ett värde utan bokstäver får fältets namn före (Node-version 22). Kan hålla kurser i matchas inte.
- **Tilldela uppdrag** visar matchningarna i listan med resurser och i en ruta för den valda personen, och sorterar med de positiva först (kan stängas av).
- **Personsidan** hade redan kortet Önskemål för planerare sedan v1.20.
- **Teamsidan** visar också Vill utvecklas mot. Märkena under Vill göra mer leder till Utvecklare med filtret (`?villmer=`).
- Samordnare utan grundrollen Planerare får inte `/api/people/wishes`. De ser önskemålen i planerna.
- Demodata: Anna Svensson vill göra mindre .NET, och Lisa Berg vill göra mer Vue och hjälpa till att bygga upp Playwright. Samma i demoläget.

### v1.23 · Flytta in i trädet (storlek: liten)

Det sista som sköts upp från v1.20 (punkt 2 under Tidplan mot januari).

**Så blev det (v1.23.0, 2026-12-14):**

- Samordnare och admin (policy `Kompetensmodell`) har en knapp med trädikonen på en sparad egen rad i någons plan. Dialogen väljer *Nytt område* (plats i något av träden, prioritet, nyckelkompetens och kompetenstyp, namnet från raden) eller *Ett område som finns*.
- Blir området en nyckelkompetens i planens träd, eller i trädet för den andra rollen, blir raden en rad från trädet med samma id. Nu, Mål, Hur, uppföljningsdatum, status och uppföljningsloggen följer med. Annars står raden kvar under Egna rader, kopplad till området: den får områdets namn och prioritet, och namnet kan inte längre ändras i planen. Görs området till nyckelkompetens senare flyttar raden upp när planen öppnas, i stället för att en rad till läggs till.
- **Andra planer:** egna rader med samma namn (samma nyckel som kompetenser, så Säkerhets-granskning är samma som Säkerhetsgranskning) i planperioder som inte är stängda kopplas till samma område. Annars hade de fått en tom rad till för samma nyckelkompetens. Antalet visas i bekräftelsen, inte vilka.
- Finns ett område med samma namn på platsen blir det fel, med förslaget att koppla till det. Har planen redan en ifylld rad för området blir det också fel.
- Planens *Senast ändrad* rörs inte, eftersom det är trädet som ändras. Annars hade avstämda planer märkts som *Ändrad efter avstämningen*.
- Loggen: "Området Systemutvecklare › Säkerhetsgranskning lades till i kompetensmatrisen från en egen rad i en kompetensplan" (utan person, typen Kompetensmatris) och en neutral rad per plan, typen Kompetensplan.
- Rättning på köpet: kompetenstyperna i planen kommer i den ordning de först förekommer i trädet, så att en ny nyckelkompetens sist i trädet inte delar Kärnkompetens i två grupper.
- Samma i demoläget. Ingen migrering, och rollback till v1.22 går bra: en kopplad egen rad visas då som en vanlig egen rad.

## Vision: medarbetarsamtal och funktionschef

Ingår inte i v1.18–v1.22, men datamodellen ovan ska inte stänga dörren. Utbyggt förslag med skisser och faser: [plan-medarbetarsamtal.md](plan-medarbetarsamtal.md).

- **Funktionschef** är en tilläggsroll till. **Chefen sätts per person** (26c), med `Resource.ManagerUserId`. Det fungerar oavsett om det finns en chef för hela funktionen eller en per team.
- **Samtalsmallar** har frågor i grupper, t.ex. Arbetssituation, Mål, Kompetens, Samarbete och Hälsa. Varje fråga har en typ: text, skala 1–5 eller val. Mallarna har versioner, så att gamla samtal visar de frågor som gällde då.
- **Samtalet**, ett per person och år:
  1. Båda förbereder sig och svarar på frågorna. Svaren är dolda för den andra tills man väljer *Dela*, som i Simployer Dialog.
  2. Under samtalet skriver man gemensamma anteckningar.
  3. Man kommer överens om åtgärder, med ansvarig och datum. En åtgärd kan kopplas till en förflyttning i kompetensplanen.
  4. Båda godkänner, "Vi är överens".
  5. Uppföljningssamtal efter ett halvår.
- Kompetensplanen visas som ett avsnitt i samtalet, så att den inte fylls i två gånger. Funktionschefen ser därför planen och önskemålen för sina medarbetare.
- **Export till Excel:** `Medarbetarsamtal 2027 – Kalle Anka.xlsx` med flikarna *Samtal* (grupp, fråga, medarbetarens svar och chefens svar bredvid varandra, och den gemensamma anteckningen), *Åtgärder* (åtgärd, ansvarig, datum, status och kopplad förflyttning), *Kompetensplan* och *Önskemål*. Samma hjälpklass och stil som planen. Bara personen och dennes funktionschef kan exportera.
- Bara personen och dennes funktionschef ser samtalet.
- Lönesamtal hålls utanför appen.
- Samma regler gäller för gallring och logg som för kompetensplanerna.

## Backlogg efter medarbetarsamtalen

- **endoflife.date i applikationsfälten.** Livscykeln för tekniker som .NET, Node och Angular hämtas från [endoflife.date](https://endoflife.date/) (öppet API) i stället för att sättas för hand under Admin › Applikationsfält. Kommer efter medarbetarsamtalen. Innan bygget behövs prototyper och ett förslag på arbetsflöde, till exempel:
  - **Manuellt går som förut.** Livscykeln kan alltid sättas för hand. Kopplingen till endoflife.date är ett val per fältvärde, och den som ändrar ett hämtat datum för hand tar över det värdet.
  - **Hämtade värden markeras** på ett diskret sätt, t.ex. en liten ikon eller etiketten "Från endoflife.date" med datum för senaste hämtningen. Handsatta värden har ingen markering. Det ska synas i Admin › Applikationsfält, på applikationssidan och i Teknik som behöver uppgraderas. Prototypen visar hur.
  - koppla ett fältvärde till en produkt och version på endoflife.date
  - hur ofta datumen hämtas, och vad som händer när tjänsten inte svarar
  - vem som godkänner ett nytt datum, och hur det syns i Teknik som behöver uppgraderas på översikten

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
- **CSV:** samma kolumner. Excel-exporterna är nya adresser.
- **Den gamla kompetensmatrisen** stängs efter importen, men dess JSON-fil sparas så att den kan startas igen.

## Svar på följdfrågorna

Besvarade 2026-12-12.

| Nr | Fråga | Svar | Betyder |
|---|---|---|---|
| 1 | Var ändras trädet? | a | Bara i Resurs & Kapacitet. Ingen synk. |
| 2 | När stängs den gamla appen? | a | Direkt efter importen. Adressen pekar hit. |
| 3 | Prioritet 1, 2, 3? | a | Hög, Medel, Låg. |
| 4 | Menyvalets namn? | a | Kompetensmatris, som stämmer med branschens ord för sidan. |
| 5 | Vem ändrar trädet och kurserna? | a | Utbildningssamordnare och admin. |
| 6 | Vem lägger in nyckelkompetenserna? | a | Samordnaren, i appen. |
| 7 | Samma prioritet för alla? | a | Ja, sätts i trädet. |
| 8 | Nivå 5? | a | Expert, kan stötta och lära ut till andra. |
| 9 | Förändringens storlek? | a | 1 steg Liten, 2 Medel, 3 eller fler Stor. |
| 10 | Grupperna i planen? | a, med branschens ord | Kompetenstyp: Kärnkompetens (Bas) och Breddkompetens (Bredda min bas). |
| 11 | Rekommenderat antal förflyttningar? | a | 1–3. |
| 12 | Uppföljningsdatum? | a | Föreslås från planperioden, kan ändras per rad. |
| 13 | Egna rader? | a, utökat | Högst fem egna rader, och rader mot en annan roll från ett annat träd. |
| 14 | Önskemålens form? | a | Märken (taggar) och fritext. |
| 15 | Vilka ingår? | a, med branschens ord | Alla aktiva interna, inte konsulter. Omgång heter planperiod. |
| 16 | Får samordnaren ändra Nu och Mål? | a | Ja, och det syns vem som ändrade. |
| 17 | Vilka är samordnare från start? | Admin tilldelar | Admin ger rollen själv under Admin › Användare, när det behövs. |
| 18 | Vem ser önskemålen? | a, utökat | Alla planerare, samordnare, admin och funktionschef. |
| 19 | Får planerare se sammanställda nivåer? | a | Ja, när minst 3 har svarat. Aldrig en enskild persons nivå. |
| 20 | Får admin läsa planerna? | b | Ja. Admin ingår i policyn `Utbildning`. |
| 21 | Hur länge sparas planerna? | a | Innevarande och förra planperioden. |
| 22 | HR före första planperioden? | b | Behövs inte. |
| 23 | När körs första planperioden i appen? | a | Januari 2027. Se tidplanen. |
| 24 | Jag är intresserad på kurser? | a | Ja, i v1.21. |
| 25 | Önskemål vid bemanning? | a | Ja, i v1.22. |
| 26 | Koppling till funktionschef? | c | Chefen sätts per person. |

Nytt önskemål i samma svar: kompetensplanen och medarbetarsamtalet ska kunna exporteras till Excel på ett snyggt sätt. Se [Export till Excel](#export-till-excel).

## Fortsätta i en ny session

- Bygg i ordningen i [Tidplan mot januari](#tidplan-mot-januari-2027), en release per gren och PR, och följ `CLAUDE.md`:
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
- Excel-exporten: lägg `XlsxWriter` i `Services/Xlsx/` så att planen, matrisen och senare samtalet använder samma stilar. Färgerna hämtas från samma värden som `tokens.css` (accent och ytor), skrivna en gång i hjälpklassen.
- Gör samma ändringar i demoläget (`frontend/src/demo/mockApi.js`) som i backend.
- Uppdatera `docs/funktionsspec.md` (datamodell, roller, beräkning och export), `docs/egen-data.md` (JSON) och den här planen med ett avsnitt "Så blev det" per release.
- Låt agenterna `resursplanerare` (signalerna och önskemålen i planeringen) och `ux-designer` (planen, trädet, matrisen och Excel-layouten) granska innan PR.
