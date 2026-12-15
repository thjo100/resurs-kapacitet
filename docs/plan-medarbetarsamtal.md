# Plan: medarbetarsamtal med funktionschef

Status 2026-12-15: **förslag, inte beslutat och inte byggt.** Planen bygger ut visionen i [plan-kompetensplaner.md](plan-kompetensplaner.md#vision-medarbetarsamtal-och-funktionschef). Följdfrågorna finns sist.

Senaste release när planen skrevs: v1.27.0. Planen ger fyra releaser, v1.28–v1.31, och **inga breaking changes**.

## Prototyp

Skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/HbSk1Y67aBzpnEo4uJjMzb**

Tryck Play på skiss 1, 2 och 4 för att klicka runt. All data i skisserna är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `Main.dc.html` | Mitt medarbetarsamtal: medarbetarens förberedelse i fyra delar. Tillbakablick (uppdrag med timmar och bedömning, kompetensplan 2026, förra årets överenskommelser, reflektion), Mående (arbetssituation och mjuka värden, med beläggningen som underlag), Framåtblick (kompetensplan 2027, vilja från önskemålen, vilja mot planerade uppdrag, mål) och Sammanfattning med Dela. Klickbar |
| 2 | `Chef.dc.html` | Funktionschefens översikt: samtalsperioden, status per medarbetare, signaler från appen och chefens egen förberedelse. Klickbar |
| 3 | `Samtal.dc.html` | Samtalet: båda bilderna sida vid sida, gemensamma anteckningar, överenskommelser kopplade till uppdrag, förflyttning eller roll, och Vi är överens |
| 4 | `Export.dc.html` | Exportera: mejl (Outlook-utkast), Excel, PDF och kopiera som text, med val av vad som tas med. Klickbar |

## Önskemål

- Skisser på medarbetarsamtal för kommande år, och en omvärldsspaning om vad man brukar ta upp.
- **Allt ska skjutas in automatiskt** från appen:
  - kompetensplanen
  - projekt och uppdrag som personen jobbat med, som en sammanställning, där personen bedömer leveransen och sin insats
  - viljan, från kompetensplanens önskemål
- **Mjuka värden** ska med.
- Både **blicka tillbaka och framåt**.
- **Funktionschefens roll.**
- **Export till mejl** eller motsvarande.
- Prototyper och en plan för implementering.

## Omvärldsspaning

Vad svenska mallar och verktyg brukar ta upp, och vad vi tar med:

| Område | Vanliga frågor | Källor | Hos oss |
|---|---|---|---|
| Uppföljning av förra året | Hur gick det med det vi kom överens om? Vad kvarstår, och varför? | KTH, ST, Culture Amp | **Automatiskt:** förra årets överenskommelser med status, och kompetensplanens Förra målet med Uppnått, Delvis eller Inte uppnått och Vad hindrade. |
| Arbetsinsats och resultat | Vilka uppgifter, mål och utmaningar hade du? Vad är du nöjd med? | ST, SLU, KTH | **Automatiskt:** uppdragen från tilldelningarna med timmar, period och applikationer. Personen bedömer leveransen och sin insats, 1–5. |
| Arbetsuppgifter och motivation | Vilka uppgifter motiverar dig mest och minst? Finns det hinder? | KTH | Reflektionsfrågor och Vill göra mer eller mindre från önskemålen. |
| Arbetssituation och arbetsbelastning | Är arbetsmängden rimlig? Hinner du återhämta dig? | AFS 2023:2 (organisatorisk och social arbetsmiljö), KTH, Suntarbetsliv | Skala 1–5 med kommentar. **Beläggningen per månad** visas som underlag. |
| Samarbete, information och delaktighet | Hur fungerar samarbetet? Får du den information du behöver? | KTH, AFS 2023:2 | Skala 1–5 med kommentar. |
| Ledarskap | Får du det stöd och den återkoppling du behöver från din chef? | KTH, ST | Skala 1–5 med kommentar. Chefen får återkoppling på sitt ledarskap. |
| Hälsa och balans | Balans mellan arbete och fritid, återhämtning | KTH, SLU | Skala 1–5 med kommentar. Inga hälsouppgifter (se Integritet). |
| Mjuka värden (beteenden) | Samarbete, kommunikation, kunskapsdelning, ansvar, flexibilitet | Lattice, Culture Amp, karriärstegar | Personens och chefens bild, var för sig, jämförs i samtalet. |
| Kompetensutveckling | Vilken kompetens behöver du? Konkret, skriftlig plan. | ST, KTH, Culture Amp | **Automatiskt:** kompetensplanen visas och fylls inte i två gånger. |
| Vilja och karriär | Långsiktiga ambitioner. Vart vill du om 3–5 år? | KTH, Culture Amp | **Automatiskt:** önskemålen (Vill göra mer, mindre, inte, Roll jag vill utvecklas mot). **Vilja mot planerade uppdrag** visar om viljan får plats. |
| Mål och nästa steg | 1–2 mål, hinder, nästa steg med datum | Culture Amp (goals, obstacles, next steps) | Mina 1–3 mål och överenskommelser med ansvarig och datum. |
| Båda förbereder sig | Medarbetaren och chefen förbereder sig var för sig och delar före samtalet. | Simployer Dialog, ST | Svaren är dolda tills man väljer Dela. |
| Dokumentera och följ upp | Dokumentera, gå igenom anteckningarna tillsammans, avstämningspunkter | ST, KTH | Gemensamma anteckningar, Vi är överens och uppföljning efter ett halvår. |
| Arbetslogg ("brag document") | Utvecklare glömmer vad de gjort under året. En logg gör självvärderingen lättare. | Julia Evans, The Pragmatic Engineer | Uppdragslistan med timmar är loggen. Personen behöver inte minnas, bara kommentera. |
| Underlag från andra (360) | Kollegor eller uppdragsansvariga ger återkoppling. | Lattice, Culture Amp | Senare: Be om underlag från uppdragsansvariga. |
| Lön | Lönesamtalet hålls skilt från utvecklingssamtalet. | ST, de flesta mallar | Lön hålls utanför appen. |

Det vi medvetet inte gör:

- **Inget betyg eller ranking av personer.** Bedömningarna är underlag för samtalet. Sammanställningar visar bara snitt när minst 3 har svarat.
- **Ingen automatisk prestationssiffra.** Timmar och beläggning är fakta, inte mått på prestation. Vi räknar aldrig fram en "poäng" per person.
- **Inget lönesamtal** och inga lönekriterier i appen.

Källor:

- [ST: Att hålla medarbetarsamtal](https://www.st.org/rad-och-stod/chef/halla-medarbetarsamtal), [ST: Utvecklingssamtal – så funkar det](https://www.st.org/rad-och-stod/anstallning/utvecklingssamtal-sa-funkar-det)
- [KTH: Guide och frågeformulär inför medarbetarsamtal](https://intra.kth.se/polopoly_fs/1.648696.1600428149!/guide-och-frageformular-infor-medarbetarsamtal.pdf), [SLU: Mall för medarbetarsamtal](https://internt.slu.se/globalassets/mw/stod-serv/hr-fragor/filer-hr/arbetsmiljo/medarbetarsamtal/mall-medarbetarsamtal-sv-251128.docx), [Mittuniversitetet: Mall för medarbetarsamtal 2025](https://www.miun.se/globalassets/forvaltning/hr/personalutveckling/mall-for-medarbetarsamtal-2025-sv.docx)
- [Arbetsmiljöverket: AFS 2023:2](https://av.se/globalassets/filer/publikationer/foreskrifter/planering-och-organisering-av-arbetsmiljoarbete-grundlaggande-skyldigheter-for-dig-med-arbetsgivaransvar-afs2023-2.pdf), [Vägledning om organisatorisk och social arbetsmiljö](https://www.av.se/globalassets/filer/publikationer/vagledning/vagledning-organisatorisk-och-social-arbetsmiljo.pdf), [Suntarbetsliv: Checklista OSA](https://www.suntarbetsliv.se/wp-content/uploads/2024/09/Checklista-Organisatorisk-och-social-arbetsmiljo.pdf)
- [Culture Amp: Developmental self reflection](https://support.cultureamp.com/en/articles/7048428-guide-to-the-developmental-self-reflection-template), [Lattice: performance review templates](https://lattice.com/articles/11-performance-review-templates), [Lattice: 360 review template](https://lattice.com/templates/360-performance-review-template)
- [Julia Evans: Get your work recognized: write a brag document](https://jvns.ca/blog/brag-documents/), [The Pragmatic Engineer: Work log template](https://blog.pragmaticengineer.com/work-log-template-for-software-engineers/)
- [Simployer Dialog, användarguide](https://support.simployer.com/media/wfgftbkk/användarguide-dialog-sv.pdf) (från planen för kompetensplaner)

## Begrepp

| Begrepp | Betyder |
|---|---|
| **Funktionschef** | Tilläggsroll. Chef för de personer där kontot är satt som chef på personsidan. |
| **Samtalsperiod** | T.ex. Medarbetarsamtal 2027: datum, mall och tid för uppföljning. Som planperioden för kompetensplaner. |
| **Mall** | Grupper med frågor. Varje fråga är text, skala 1–5 eller val. Mallar har versioner. |
| **Förberedelse** | Medarbetarens och chefens svar, var för sig, dolda tills man delar. |
| **Ögonblicksbild** | Det som skjuts in automatiskt, fryst när personen delar (se nedan). |
| **Uppdragsbedömning** | Leverans och Min insats, 1–5, plus en kommentar per uppdrag. Personen och chefen var för sig. |
| **Överenskommelse** | En åtgärd med ansvarig, datum och status. Kan kopplas till ett uppdrag, en förflyttning, en roll eller ett område som arbetsbelastning. |

## Beslut och tolkningar (förslag)

### Det som skjuts in automatiskt

| Del | Källa i appen | Hur |
|---|---|---|
| Uppdrag och projekt förra året | `AllocationMonth` för personen, året före samtalsperioden | Timmar per uppdrag, period (första och sista månad med timmar), objekt, typ (förvaltning, projekt, uppgradering) och kopplade applikationer. Uppdrag med minst 40 h visas en och en, resten samlas under Mindre uppdrag. |
| Året i siffror | Samma tilldelningar och `CapacityCalculator` | Totalt antal timmar, antal uppdrag och applikationer, beläggning i snitt och månader över 100 %. |
| Beläggning per månad | `CapacityCalculator`, med sysselsättningen i perioder | Visas vid frågan om arbetsbelastning. Samma nivåfärger som i planeringen. |
| Kompetensplan förra året | Förra planperioden | Förra målet, Nu, Resultat och Vad hindrade. |
| Kompetensplan i år | Innevarande planperiod | Förflyttningarna med Hur och uppföljningsdatum, och status (Utkast, Inlämnad, Avstämd). Länk till planen. |
| Vilja | Önskemålen i innevarande planperiod | Vill göra mer, mindre, inte, bygga upp, Roll jag vill utvecklas mot och Hålla kurser. |
| Vilja mot planerade uppdrag | Tilldelningar i samtalsperiodens första halvår och `Services/Wishes.cs` | Samma matchning som i Tilldela uppdrag (v1.22). En signal när ett Vill göra mer saknar planerade timmar, och när Vill göra mindre har många. |
| Förra årets överenskommelser | Förra samtalet | Åtgärd, ansvarig, datum och status. |
| Supportandel (valfritt) | Timmar på förvaltningsuppdrag delat med alla timmar | Bara om en överenskommelse handlar om det. |

- **Levande fram till Dela, sedan frysta.** Förberedelsen visar aktuella siffror medan personen förbereder sig. När personen delar sparas en **ögonblicksbild** (JSON) på samtalet. Då visar samtalet samma siffror som diskuterades, även om planeringen ändras efteråt. Knappen *Uppdatera underlaget* finns fram till samtalet.
- Personen kan **dölja en rad** (t.ex. ett uppdrag) innan delning och **lägga till egna** (något som inte syns i appen).
- Siffrorna är underlag, inte betyg. Vid beläggningen står det att den är planerad tid, inte uppmätt.

### Bedömning av uppdragen

- Per uppdrag: **Leveransen** (hur gick uppdraget) och **Min insats**, 1–5, och en kommentar *Det här vill jag lyfta*.
- Skalan: 1 Gick inte som tänkt, 2 Delvis, 3 Som väntat, 4 Bra, 5 Över förväntan.
- Chefen gör samma bedömning i sin förberedelse. I samtalet visas båda, och skillnader markeras med fetstil, eftersom det är där samtalet gör mest nytta.
- Bedömningarna syns bara för personen och chefen. De sammanställs aldrig per person, och de visas inte på uppdraget.

### Mjuka värden

- Fem förmågor från start: **Samarbete, Kommunikation, Kunskapsdelning, Ansvar och initiativ, Flexibilitet**. Varje förmåga har en kort beskrivning.
- De ligger i mallen som en grupp, så de går att byta namn på och ändra.
- Personen och chefen skattar var för sig, 1–5 med kommentar.

### Mående och arbetssituation

- Sex frågor från start, efter områdena i AFS 2023:2: **Arbetsbelastning, Trivsel med arbetsuppgifterna, Balans och återhämtning, Samarbete i teamet, Information och delaktighet, Stöd och återkoppling från chefen.**
- Skala 1–5 och kommentar. Chefen svarar inte på dessa, men kommenterar i samtalet.
- **Sammanställning för funktionen:** chefen ser snitt per fråga när **minst 3** har delat, samma gräns som för sammanställda nivåer i kompetensplanerna. Inga snitt per team om teamet har färre än 3 svar.

### Funktionschefens roll

- `Funktionschef` blir en tilläggsroll i `Services/Roles.cs`, som `Utbildningssamordnare` (v1.18). Ingen ändring i enumen `UserRole`.
- **Chefen sätts per person** med `Resource.ManagerUserId` (beslut 26c). Sätts av admin under Admin › Användare eller av planerare på personsidan.
- Ny policy `Funktionschef`: Funktionschef eller Admin. Men samtal kontrolleras alltid per person: **bara personen och den som är satt som personens chef** ser samtalet. Admin ser att ett samtal finns och dess status, inte innehållet.
- Funktionschefen:
  - skapar samtalsperioder och mallar (eller admin)
  - ser listan Mina medarbetare med status och signaler
  - förbereder sin egen bild och håller samtalet
  - skriver överenskommelser, godkänner och följer upp
  - ser kompetensplan och önskemål för sina medarbetare, **aldrig Mina anteckningar**
- Byter en person chef mitt i en period följer pågående samtal med till den nya chefen. Den gamla chefen ser bara avslutade samtal där hen var chef.

### Flödet

1. **Förbered:** båda svarar, var för sig.
2. **Dela:** personen delar, och chefen delar. Ögonblicksbilden sparas. Var och en ser den andras svar först när båda har delat (eller när samtalet startar).
3. **Samtal:** båda svaren sida vid sida, gemensamma anteckningar.
4. **Överens:** överenskommelser med ansvarig, datum och koppling. Båda klickar *Vi är överens*. Ändringar efteråt märks *Ändrad efter överenskommelsen*.
5. **Följ upp:** uppföljning efter ett halvår (datum från perioden). Överenskommelserna har status (Planerad, Pågår, Klar, Struken) och syns på personsidan för personen och chefen.

- En överenskommelse kopplad till en **förflyttning** visas också i kompetensplanen. En kopplad till ett **uppdrag** kan leda till *Tilldela uppdrag* för chefen om hen är planerare.

### Export till mejl och mer

| Format | Hur | Varför |
|---|---|---|
| **Mejl** | Appen gör en **.eml-fil** med HTML-sammanfattning (rubriker och tabeller), Till = personen och chefen (adresserna från kontona, `User.Email` från SSO), ämne *Medarbetarsamtal 2027 – Sara Berg – sammanfattning*. Filen öppnas som ett nytt mejl i Outlook. | **Ingen e-posttjänst behövs**, och appen skickar inget själv. Användaren ser och skickar mejlet. `mailto:` klarar inte tabeller och har en längdgräns. |
| **Excel** | `Medarbetarsamtal 2027 – Sara Berg.xlsx` med flikarna Samtal, Uppdrag, Åtgärder, Kompetensplan och Önskemål, med `XlsxWriter` och samma stil som kompetensplanen. | Beslutat i planen för kompetensplaner. |
| **PDF** | En utskriftsvy, A4 stående, som webbläsaren sparar som PDF. | Inget PDF-bibliotek. |
| **Kopiera** | Kopierar sammanfattningen som HTML och text till urklipp. | Klistra in i Teams eller Word. |

- Personen väljer vad som tas med. **Mående och mjuka värden är av som standard**, eftersom ett mejl kan vidarebefordras.
- Bara personen och chefen kan exportera. Exporten är en läsning och loggas inte.

### Integritet

- Svaren är personuppgifter. Samma ruta "Vem ser vad" som i kompetensplanen.
- Frågorna om mående handlar om arbetssituationen. Hjälptexten säger: *Skriv inte om diagnoser eller sjukdomar här. Ta det med din chef direkt.* Då undviker vi känsliga uppgifter om hälsa (GDPR artikel 9).
- **Ändringsloggen:** neutrala rader utan innehåll, t.ex. "Sara Berg delade sin förberedelse", som bara personen, chefen och admin ser. Gemensamma anteckningar och svar loggas aldrig i klartext.
- Samtalen kommer inte med i JSON- och CSV-exporten under Admin › Import och export. De finns i backupen av databasen.
- **Gallring:** innevarande och förra samtalsperioden behålls, som för kompetensplanerna. Äldre tas bort med en knapp. När en resurs tas bort försvinner samtalen.

## Datamodell (bara tillägg)

| Tabell | Fält |
|---|---|
| `Resource` | `ManagerUserId` (int?, ny kolumn) |
| `ConversationTemplate` | Id, Name, Version, IsActive |
| `ConversationQuestion` | Id, TemplateId, Group, Text, Hint, Kind (Text, Skala, Val, Uppdrag, Kompetensplan, Önskemål), Options, Audience (Båda, Medarbetare), SortOrder |
| `ConversationPeriod` | Id, Name, Year, OpensOn, ClosesOn, FollowUpOn, TemplateId |
| `Conversation` | Id, PeriodId, ResourceId, ManagerUserId, ScheduledAt, Status (Förbereder, Delat, Genomfört, Överens, Uppföljt), SharedByEmployeeAt, SharedByManagerAt, AgreedByEmployeeAt, AgreedByManagerAt, SnapshotJson, JointNotes, HiddenItems |
| `ConversationAnswer` | Id, ConversationId, QuestionId, Author (Medarbetare, Chef), Value (int?), Text |
| `ConversationAssignmentRating` | Id, ConversationId, AssignmentId (int?), Title, Author, Delivery (1–5), Effort (1–5), Comment |
| `ConversationAction` | Id, ConversationId, Text, Owner, DueOn, Status, AssignmentId?, PlanRowId?, Topic |

- Migreringarna `Funktionschef` (v1.28) och `Medarbetarsamtal` (v1.29).
- Frågetyperna Uppdrag, Kompetensplan och Önskemål är **automatiska avsnitt** i mallen. De har inga svar, bara data från appen.

## Faser

### v1.28 · Funktionschef och mina medarbetare (storlek: liten)

- Tilläggsrollen `Funktionschef` och policyn.
- `Resource.ManagerUserId`: fältet Chef på personsidan (planerare och admin sätter) och en kolumn i Admin › Användare.
- Sidan **Medarbetarsamtal › Mina medarbetare** (skiss 2) utan samtal: personerna, deras kompetensplan, önskemål och beläggning.
- Funktionschefen får läsa kompetensplan och önskemål för sina medarbetare (behörigheten i `CompetencyPlanEndpoints`).
- Tester: vem ser vad, byte av chef.

### v1.29 · Förberedelse med automatiskt underlag (storlek: stor)

- Samtalsperiod och mallen *Medarbetarsamtal 2027* med frågorna ovan som startmall.
- Ny tjänst `Services/Conversations.cs` som bygger underlaget: uppdrag med timmar, året i siffror, beläggning per månad, kompetensplanerna, önskemålen, vilja mot planerade uppdrag och förra årets överenskommelser. Samma regler i `frontend/src/utils/conversation.js` för demoläget, med samma testfall.
- Sidan **Mitt medarbetarsamtal** (skiss 1) med de fyra delarna, bedömning av uppdragen, mjuka värden och Dela. Ögonblicksbilden sparas vid Dela.
- Chefens förberedelse (skiss 2, högerspalten).

### v1.30 · Samtalet, överenskommelser och uppföljning (storlek: medel)

- Skiss 3: båda svaren sida vid sida, skillnader markerade, gemensamma anteckningar.
- Överenskommelser med koppling till uppdrag, förflyttning eller roll, Vi är överens och uppföljningsdatum.
- Status och signaler i Mina medarbetare, sammanställningen för funktionen (minst 3 svar).
- Överenskommelserna visas på personsidan för personen och chefen.

### v1.31 · Export (storlek: liten)

- `.eml` med HTML-sammanfattning, Excel via `XlsxWriter` (ny `Services/Xlsx/ConversationXlsx.cs`), utskriftsvy och Kopiera (skiss 4).
- Dold i demoläget, som de andra exporterna.

### Senare (ingår inte)

- **Be om underlag från uppdragsansvariga**: en kort fråga till den som är ansvarig för uppdraget (`Assignment.Responsible`), vars svar chefen ser.
- Påminnelser via e-post. Kräver en e-posttjänst.
- Halvårsuppföljning som eget kort samtal med samma överenskommelser.
- Koppla Mina 1–3 mål till uppdrag i planeringen.

## Tidplan (förslag)

Kompetensplanerna körs i januari 2027 och avstäms från mitten av januari. Samtalen passar därför i **februari–mars 2027**, när planerna är inlämnade:

| När | Vad |
|---|---|
| Januari | v1.28 och v1.29. Chef sätts på personerna. |
| Början av februari | v1.30. Samtalsperioden öppnar, alla förbereder sig. |
| Februari–mars | Samtalen. v1.31 när de första är överens. |
| September | Uppföljning. |

## Därför blir det inga breaking changes

- Bara nya tabeller och kolumner. `Resource.ManagerUserId` är valfri.
- `Funktionschef` ligger i `User.ExtraRoles`, så en äldre version kan läsa alla konton.
- Befintliga API:er svarar som förut. Nya adresser under `/api/conversations`.
- JSON-exporten ändras inte (samtalen kommer inte med).

## Följdfrågor

| Nr | Fråga | Förslag |
|---|---|---|
| 1 | Vilka uppdrag visas en och en? | a) Minst 40 h under året, resten under Mindre uppdrag. b) Alla. c) De fem största. |
| 2 | Två skalor per uppdrag (Leveransen och Min insats) eller en? | a) Två. b) En, Hur gick det?. |
| 3 | Ska chefen göra en egen bedömning av uppdrag och mjuka värden? | a) Ja, var för sig, jämförs i samtalet. b) Nej, bara samtalet. |
| 4 | Ska underlaget frysas när personen delar? | a) Ja, med Uppdatera underlaget fram till samtalet. b) Alltid levande. |
| 5 | Sammanställningen för funktionen? | a) Snitt per fråga, minst 3 svar. b) Ingen sammanställning. |
| 6 | Mejl? | a) .eml som öppnas i Outlook. b) `mailto:` med kort text. c) Riktig e-posttjänst (SMTP). |
| 7 | Mående och mjuka värden i mejlet? | a) Av som standard, går att kryssa i. b) Aldrig. c) Alltid. |
| 8 | Underlag från uppdragsansvariga? | a) Senare. b) I v1.30. |
| 9 | När körs första samtalsperioden? | a) Februari–mars 2027. b) Hösten 2027. |
| 10 | Vem skapar mallar och perioder? | a) Funktionschef och admin. b) Bara admin. |
