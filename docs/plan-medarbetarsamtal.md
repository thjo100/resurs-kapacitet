# Plan: medarbetarsamtal med funktionschef

Status 2026-12-16: **byggt i v1.28.** Alla följdfrågor är besvarade (se Följdfrågor). Koden: `Endpoints/ConversationEndpoints.cs`, `Services/Conversations.cs`, `Services/ConversationAccess.cs`, `Services/ConversationCrypto.cs`, `Services/SecurityAlerts.cs`, `frontend/src/views/Conversation*.vue`, `frontend/src/utils/conversation.js`. Chefen sätts på personsidan under Fakta (inte Redigera sidan, eftersom det är planerare och admin som sätter den). Tester: `backend/tests/ResursKapacitet.Tests/ConversationTests.cs`. Kravet att bara personen och chefen ser samtalet, inte admin, är beslutat. Planen bygger ut visionen i [plan-kompetensplaner.md](plan-kompetensplaner.md#vision-medarbetarsamtal-och-funktionschef). Följdfrågorna finns sist.

Senaste release när planen skrevs: v1.27.0. Planen ger fyra releaser, v1.28–v1.31, och **inga breaking changes**.

## Prototyp

Skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/HbSk1Y67aBzpnEo4uJjMzb**

Tryck Play på skiss 1, 2 och 4 för att klicka runt. All data i skisserna är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `Main.dc.html` | **Beslutat: b)** Alla. |
| 2 | `Chef.dc.html` | **Beslutat: b)** En, Hur gick det?. |
| 3 | `Samtal.dc.html` | **Beslutat: b)** Nej, bara samtalet. |
| 4 | `Export.dc.html` | **Beslutat: a)** Ja, med Uppdatera underlaget fram till samtalet. |

## Önskemål

- Skisser på medarbetarsamtal för kommande år, och en omvärldsspaning om vad man brukar ta upp.
- **Allt ska skjutas in automatiskt** från appen:
  - kompetensplanen
  - projekt och uppdrag som personen jobbat med, som en sammanställning, där personen bedömer hur det gick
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
| Arbetsinsats och resultat | Vilka uppgifter, mål och utmaningar hade du? Vad är du nöjd med? | ST, SLU, KTH | **Automatiskt:** uppdragen från tilldelningarna med timmar, period och applikationer. Personen bedömer hur det gick, 1–5. |
| Arbetsuppgifter och motivation | Vilka uppgifter motiverar dig mest och minst? Finns det hinder? | KTH | Reflektionsfrågor och Vill göra mer eller mindre från önskemålen. |
| Arbetssituation och arbetsbelastning | Är arbetsmängden rimlig? Hinner du återhämta dig? | AFS 2023:2 (organisatorisk och social arbetsmiljö), KTH, Suntarbetsliv | Skala 1–5 med kommentar. **Beläggningen per månad** visas som underlag. |
| Samarbete, information och delaktighet | Hur fungerar samarbetet? Får du den information du behöver? | KTH, AFS 2023:2 | Skala 1–5 med kommentar. |
| Ledarskap | Får du det stöd och den återkoppling du behöver från din chef? | KTH, ST | Skala 1–5 med kommentar. Chefen får återkoppling på sitt ledarskap. |
| Hälsa och balans | Balans mellan arbete och fritid, återhämtning | KTH, SLU | Skala 1–5 med kommentar. Inga hälsouppgifter (se Integritet). |
| Mjuka värden (beteenden) | Samarbete, kommunikation, kunskapsdelning, ansvar, flexibilitet | Lattice, Culture Amp, karriärstegar | Personens bild. Chefen tar upp sin syn i samtalet. |
| Kompetensutveckling | Vilken kompetens behöver du? Konkret, skriftlig plan. | ST, KTH, Culture Amp | **Automatiskt:** kompetensplanen visas och fylls inte i två gånger. |
| Vilja och karriär | Långsiktiga ambitioner. Vart vill du om 3–5 år? | KTH, Culture Amp | **Automatiskt:** önskemålen (Vill göra mer, mindre, inte, Roll jag vill utvecklas mot). **Vilja mot planerade uppdrag** visar om viljan får plats. |
| Mål och nästa steg | 1–2 mål, hinder, nästa steg med datum | Culture Amp (goals, obstacles, next steps) | Mina 1–3 mål och överenskommelser med ansvarig och datum. |
| Båda förbereder sig | Medarbetaren och chefen förbereder sig var för sig och delar före samtalet. | Simployer Dialog, ST | Svaren är dolda tills man väljer Dela. |
| Dokumentera och följ upp | Dokumentera, gå igenom anteckningarna tillsammans, avstämningspunkter | ST, KTH | Gemensamma anteckningar, Vi är överens och uppföljning efter ett halvår. |
| Arbetslogg ("brag document") | Utvecklare glömmer vad de gjort under året. En logg gör självvärderingen lättare. | Julia Evans, The Pragmatic Engineer | Uppdragslistan med timmar är loggen. Personen behöver inte minnas, bara kommentera. |
| Underlag från andra (360) | Kollegor eller uppdragsansvariga ger återkoppling. | Lattice, Culture Amp | Tas inte med (beslut 8). |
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
| **Uppdragsbedömning** | Hur gick det?, 1–5, plus en kommentar per uppdrag. Bara personen bedömer. |
| **Överenskommelse** | En åtgärd med ansvarig, datum och status. Kan kopplas till ett uppdrag, en förflyttning, en roll eller ett område som arbetsbelastning. |

## Beslut och tolkningar (förslag)

### Det som skjuts in automatiskt

| Del | Källa i appen | Hur |
|---|---|---|
| Uppdrag och projekt förra året | `AllocationMonth` för personen, året före samtalsperioden | Timmar per uppdrag, period (första och sista månad med timmar), objekt, typ (förvaltning, projekt, uppgradering) och kopplade applikationer. Alla uppdrag visas en och en (beslut 1). |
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

- Per uppdrag: en skala, **Hur gick det?**, 1–5, och en kommentar *Det här vill jag lyfta* (beslut 2).
- Skalan: 1 Gick inte som tänkt, 2 Delvis, 3 Som väntat, 4 Bra, 5 Över förväntan.
- Chefen gör ingen egen bedömning (beslut 3). Chefen ser personens bedömning när den delats och tar upp sin syn i samtalet.
- Bedömningarna syns bara för personen och chefen. De sammanställs aldrig per person, och de visas inte på uppdraget.

### Mjuka värden

- Fem förmågor från start: **Samarbete, Kommunikation, Kunskapsdelning, Ansvar och initiativ, Flexibilitet**. Varje förmåga har en kort beskrivning.
- De ligger i mallen som en grupp, så de går att byta namn på och ändra.
- Personen skattar, 1–5 med kommentar. Chefen skattar inte (beslut 3), utan tar upp sin syn i samtalet.

### Mående och arbetssituation

- Sex frågor från start, efter områdena i AFS 2023:2: **Arbetsbelastning, Trivsel med arbetsuppgifterna, Balans och återhämtning, Samarbete i teamet, Information och delaktighet, Stöd och återkoppling från chefen.**
- Skala 1–5 och kommentar. Chefen svarar inte på dessa, men kommenterar i samtalet.
- **Sammanställning för funktionen:** chefen ser snitt per fråga när **minst 3** har delat, samma gräns som för sammanställda nivåer i kompetensplanerna. Inga snitt per team om teamet har färre än 3 svar.

### Funktionschefens roll

- `Funktionschef` blir en tilläggsroll i `Services/Roles.cs`, som `Utbildningssamordnare` (v1.18). Ingen ändring i enumen `UserRole`.
- **Chefen sätts per person** med `Resource.ManagerUserId` (beslut 26c). Sätts av admin under Admin › Användare eller av planerare på personsidan.
- Ny policy `Funktionschef` för att skapa perioder och se Mina medarbetare. **Samtalen styrs inte av någon roll:** bara personen och samtalets chef kan öppna dem. Inte ens admin ser innehållet, deltagarna eller att ett samtal finns. Se [Bara du och din chef](#bara-du-och-din-chef-så-blir-det-pålitligt).
- Funktionschefen:
  - skapar samtalsperioder och mallar (eller admin)
  - ser listan Mina medarbetare med status och signaler
  - förbereder sin egen bild och håller samtalet
  - skriver överenskommelser, godkänner och följer upp
  - ser kompetensplan och önskemål för sina medarbetare, **aldrig Mina anteckningar**
- **Checklista för chefen** i samtalet (från organisationens befintliga mall, Thomas 2026-12-16). Bara chefen bockar i, och medarbetaren ser att det är gjort:
  - *Jag har informerat om riktlinjerna för bisysslor på intranätet.*
  - *Säkerhetssamtal:* Ej aktuellt, Hållet vid samtalet eller Hålls vid annat tillfälle (datum). Gäller medarbetare med säkerhetsklassad tjänst.
  - Punkterna ligger i mallen som en grupp med frågetypen Checklista (Audience Chef), så att de går att ändra. Ibockning loggas i åtkomstloggen som andra ändringar.
- Byter en person chef, får den nya chefen åtkomst till pågående samtal först när personen godkänner det. Den gamla chefen behåller åtkomst till samtal där hen var chef.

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
| **Mejl** | En **`mailto:`-länk med kort text** (beslut 6): Till = personen och chefen (adresserna från kontona, `User.Email` från SSO), ämne *Medarbetarsamtal 2027 – Sara Berg – sammanfattning*, och i texten överenskommelserna med ansvarig och datum, valda delar i korthet och kontrollsumman från åtkomstloggen. Den fullständiga sammanfattningen bifogas som Excel eller PDF. | **Ingen e-posttjänst behövs**, och appen skickar inget själv. Användaren ser och skickar mejlet. `mailto:` är bara text och har en längdgräns (cirka 2 000 tecken), så texten hålls kort och kortas med *…se bifogad fil* om den blir för lång. |
| **Excel** | `Medarbetarsamtal 2027 – Sara Berg.xlsx` med flikarna Samtal, Uppdrag, Åtgärder, Kompetensplan och Önskemål, med `XlsxWriter` och samma stil som kompetensplanen. | Beslutat i planen för kompetensplaner. |
| **PDF** | En utskriftsvy, A4 stående, som webbläsaren sparar som PDF. | Inget PDF-bibliotek. |
| **Kopiera** | Kopierar sammanfattningen som HTML och text till urklipp. | Klistra in i Teams eller Word. |

- Personen väljer vad som tas med. **Mående och mjuka värden är av som standard**, eftersom ett mejl kan vidarebefordras.
- Bara personen och chefen kan exportera. Exporten är en läsning och loggas inte.

### Bara du och din chef: så blir det pålitligt

Krav (Thomas 2026-12-15): **bara funktionschefen och personen ser samtalet. Inte ens admin.** Det ska vara byggt så, och det ska gå att lita på. Loggarna ska vara transparenta för de två, och skyddas lika väl som det som skrivs i samtalet.

Beslut (2026-12-15): **lager 1–6 med krypteringsnyckel på servern** (följdfråga 11a). End-to-end är en möjlighet senare.

**Vägar in i dag** som måste stängas, eftersom admin i v1.27 kan:

1. sätta ett nytt lösenord på personens konto och logga in som personen (Admin › Användare)
2. koppla ett annat konto till personens resurs (`User.ResourceId`) och bli "personen"
3. koppla om eller slå ihop SSO-konton (`/api/admin/users/{id}/sso-link`)
4. sätta sig själv som chef (`Resource.ManagerUserId`, ny i v1.28)
5. läsa databasfilen eller backupen, om admin också har åtkomst till servern

Skyddet byggs i sex lager:

| Lager | Vad | Stänger |
|---|---|---|
| **1 Behörighet utan undantag** | En enda kontroll, `ConversationAccess.CanOpen(user, samtal)`: kontot är samtalets medarbetare eller samtalets chef. Ingen roll ger åtkomst, inte heller Admin. Fel person får 404, så det går inte ens att se att samtalet finns. | Admin-rollen |
| **2 Låsta deltagare** | Samtalet sparar **kontona** (medarbetare och chef) när det skapas. Ändras chefen på personsidan, eller kontot som är kopplat till resursen, får den nya personen **ingen** åtkomst till befintliga samtal. En ny chef får åtkomst först när medarbetaren godkänner det i appen. | 2 och 4 |
| **3 Ändringar på kontot syns** | När admin ändrar lösenord, SSO-koppling eller resurskoppling på en deltagares konto, skrivs det i samtalets åtkomstlogg, och samtalet låses tills deltagaren loggat in och bekräftat: *Ditt konto ändrades av admin 12 mars 09:14. Var det du som bad om det?* Med inställningen **Samtal kräver SSO** öppnas samtal bara efter inloggning via SSO, där identiteten kommer från organisationens inloggning och inte kan sättas i appen. | 1 och 3 |
| **4 Åtkomstlogg som båda ser** | Varje öppning, delning, ändring och export loggas med vem, när och hur (SSO eller lösenord). Loggen visas i samtalet för båda. Raderna kan bara läggas till, och varje rad har en kontrollsumma som bygger på raden före (en hashkedja). Ändras eller tas en rad bort utanför appen, visar samtalet *Loggen har ändrats utanför appen*. Kontrollsumman står också i det exporterade mejlet, så att båda har ett kvitto utanför appen. | Gör intrång synliga |
| **4b Skyddad ändringshistorik** | Varje ändring av en text i samtalet (svar, bedömning, anteckning, överenskommelse) sparas som en version med vem och när, så att båda kan se vad som skrevs och ändrades, och av vem. Historiken och åtkomstloggen skyddas som innehållet: krypterade i databasen, i samma hashkedja, och bara de två ser dem. Rader går inte att ändra eller ta bort i appen, inte heller av admin. Gallringen tar bort samtal, historik och logg tillsammans. | Att innehåll ändras i efterhand utan att det syns, och att loggen läcker innehåll |
| **5 Krypterat i databasen** | Svar, bedömningar, anteckningar, överenskommelser och ögonblicksbilden krypteras med AES-256-GCM. Nyckeln läses som fil från `/run/secrets/samtal-nyckel`, som SSO-hemligheten, och hamnar aldrig i Git, loggen eller backupen. I databasfilen, backupen och verktyg som läser SQLite syns bara chiffertext. | 5, för den som bara har databasen eller backupen |
| **6 Inga sidovägar** | Samtalen skriver **ingenting** i appens ändringslogg, inte ens neutrala rader. Allt loggas i samtalets egen logg (lager 4 och 4b). Samtalen kommer inte heller med i sökningen, JSON- och CSV-exporten, felloggen eller demodata. Gallringen tar bort samtal utan att visa innehållet. | Läckor via andra funktioner |

**Ärligt om det som återstår:** den som har **både** databasen och nyckelfilen på servern kan tekniskt dekryptera. Det står i rutan "Vem ser vad": *Bara du och Maria kan öppna samtalet i appen. Ingen roll, inte heller admin, ger åtkomst. Innehållet är krypterat i databasen. Den som driftar servern och har krypteringsnyckeln skulle tekniskt kunna läsa det, och varje öppning via appen syns i loggen nedan.* Det minskas genom att nyckeln bara finns på servern och i en separat, offline-backup (t.ex. en lösenordshanterare), inte hos den som har admin-rollen i appen.

**Starkare, men inte nu: end-to-end-kryptering.** Nyckeln skapas och finns bara i de två deltagarnas webbläsare, så inte ens servern kan läsa. Nackdelar: SSO-konton har inget lösenord att skapa en nyckel från, en ny dator eller rensad webbläsare gör samtalet oläsbart utan en återställningsnyckel, och Excel och mejl måste byggas i webbläsaren. Det kan bli aktuellt med passkeys (WebAuthn PRF) när det fungerar i organisationens webbläsare. Datamodellen stänger inte dörren: innehållet är redan krypterade fält.

**Så går det att lita på:**

- **Tester som bevisar det.** Ett test går igenom alla adresser under `/api/conversations` och anropar dem som admin, planerare, utbildningssamordnare, en annan funktionschef och en tidigare chef. Alla ska få 404. Testet körs i CI på varje PR, så en ändring som öppnar en väg in stoppas.
- **Test för varje väg in i listan ovan:** nytt lösenord, ny resurskoppling, ny SSO-koppling och ny chef ger inte åtkomst och skrivs i åtkomstloggen.
- **Test att innehållet är krypterat:** databasfilen innehåller inte svarstexten i klartext, varken i samtalet, historiken eller loggen.
- **Test att loggarna inte läcker:** appens ändringslogg får inga rader alls från samtal, och serverns logg och felmeddelanden innehåller aldrig text från ett samtal.
- **Test av hashkedjan:** en ändrad eller borttagen rad i historiken eller loggen ger *Loggen har ändrats utanför appen*.
- **Sidan "Så skyddas medarbetarsamtalen"** i appen, med tabellen ovan i vanlig svenska och länk till koden och testerna.
- **Åtkomstloggen** som båda ser, och kontrollsumman i mejlet.

### Larm vid misstänkt intrång

Krav (Thomas 2026-12-16): de sex lagren räcker som skydd. Men **om något tyder på att någon försöker ta sig in i en medarbetares samtal, ska det synas direkt på Översikt**, framhävt för funktionschefen och separat för admin. **Larmen ska inte gå att ta bort.** Försöker någon ändå, skickas ett extra larm till funktionschefen.

Larmen är inget sjunde skyddslager. De gör försök **synliga för fler än de två i samtalet**, även när försöket misslyckas.

**Vad som larmar**

| Händelse | Allvar | Funktionschefen ser | Admin ser |
|---|---|---|---|
| Någon som inte deltar öppnar eller anropar ett samtal (svaret blir 404, lager 1) | Hög | Vem, när, vilken medarbetare | Vem och när, *ett samtal som kontot inte deltar i* |
| Admin ändrar lösenord, SSO-koppling eller resurskoppling på en deltagares konto (lager 3) | Hög | Vem, när, vilket konto, vad som ändrades | Samma |
| Någon sätter sig själv som chef för en person med pågående samtal (lager 2) | Hög | Vem och vilken medarbetare | Samma |
| Fem misslyckade inloggningar på 15 minuter på en deltagares konto | Medel | Vilket konto, antal, från vilken adress | Samma |
| Inloggning med lösenord på ett konto som brukar logga in med SSO, när Samtal kräver SSO är på | Medel | Vilket konto och när | Samma |
| Loggen har ändrats utanför appen (hashkedjan i lager 4 går inte ihop) | Kritisk | Vilket samtal | *Ett samtals logg har ändrats utanför appen* |
| **Försök att ta bort eller ändra ett larm** (se nedan) | Kritisk, extra larm | Vem, när, vilket larm | Samma |

- Admin ser aldrig **vilket samtal** eller vilken medarbetares samtal ett försök gällde, bara att ett försök gjordes och av vem. Annars skulle larmen visa admin att ett samtal finns, vilket lager 1 och 6 stänger. Undantaget är händelser på konton, som admin redan ser i Admin › Användare.
- Funktionschefen ser larm som gäller **sina egna medarbetare** (`Resource.ManagerUserId`). Larm som inte gäller någon viss person (till exempel ändrad larmlogg) går till alla med rollen Funktionschef.
- Medarbetaren ser larm om sitt eget konto och sina egna samtal på sin Översikt (beslut 17), och samma händelse i samtalets åtkomstlogg (lager 4).
- Larmet skriver **ingen text ur samtalet**, bara vem, när, vad och hur (SSO eller lösenord). Det följer lager 6.

**Så syns det på Översikt**

Skiss: `sakerhetslarm/skiss-oversikt-larm.png` i projektets filer (funktionschefen till vänster, admin till höger).

- Ett rött fält överst på Översikt för funktionschefen: *2 nya säkerhetslarm om dina medarbetare*. Under det raderna med allvar, vem, vad och när. Fältet ligger kvar tills funktionschefen kvitterat varje larm.
- Admin får ett eget fält på Översikt: *Säkerhetslarm*, med samma rader utan samtalsdetaljer.
- Larmen syns också med en röd prick i menyn, så att de märks även utanför Översikt.
- **Kvittera** ändrar inte larmet. Det lägger till en ny rad, *Kvitterat av Maria 16 dec 08:12*, med en valfri kommentar. Ett kvitterat larm flyttar ner till Tidigare larm, men finns kvar.
- Appen skickar inget mejl själv (samma princip som exporten). Larmen går inte som mejl (beslut 16).

**Larmen går inte att ta bort**

| Skydd | Hur |
|---|---|
| **Inga vägar i appen** | Det finns ingen adress som ändrar eller tar bort larm, inte heller för admin. Larmen kommer inte med i gallringen, importen eller Återställ demodata. |
| **Bara tillägg i databasen** | Tabellen `SecurityAlert` har SQLite-triggers som stoppar `UPDATE` och `DELETE` (`RAISE(ABORT)`). Kvitteringar är nya rader. Det stoppar misstag och vanliga verktyg som öppnar databasen. |
| **Hashkedja** | Varje larm har en kontrollsumma som bygger på raden före, som åtkomstloggen i lager 4. |
| **Kvitto utanför servern** | Funktionschefens webbläsare sparar senaste larmnumret och kontrollsumman. Är kedjan på servern kortare eller annorlunda vid nästa inloggning, har någon tagit bort eller ändrat larm. Det fångar också om hela tabellen töms eller en äldre backup läses in. |
| **Kontroll vid start och varje timme** | Appen går igenom kedjan när den startar och en gång i timmen. |

**Om någon ändå försöker ta bort larm**

- **I appen:** ett anrop som försöker ändra eller ta bort ett larm (till exempel `DELETE` eller `PUT` mot `/api/security-alerts`) stoppas med 405, och ger ett nytt larm, *Försök att ta bort larm*, med vem och när. Det går till **alla funktionschefer** och admin.
- **Utanför appen:** när triggern, kedjan eller kvittot i webbläsaren visar att rader saknas eller ändrats, skapas larmet *Larmloggen har ändrats utanför appen* till alla funktionschefer, med vilka nummer som saknas. Det larmet går inte att kvittera bort förrän en funktionschef har skrivit en kommentar.
- **Ärligt om det som återstår:** den som har full åtkomst till servern kan ta bort triggern och raderna. Det går inte att förhindra i en app på en server, men det **syns**: kedjan går inte ihop, och kvittot i funktionschefens webbläsare visar det vid nästa inloggning. Samma text står i sidan Så skyddas medarbetarsamtalen.

**Tester**

- Varje händelse i tabellen ovan ger ett larm till rätt funktionschef och till admin, och admin får aldrig samtalets id eller medarbetarens namn när det gäller ett samtal.
- Larm innehåller aldrig text ur ett samtal.
- `UPDATE` och `DELETE` på `SecurityAlert` stoppas av triggern, och anrop som försöker ändra larm ger 405 och ett nytt larm.
- En borttagen eller ändrad rad, och en tömd tabell, ger *Larmloggen har ändrats utanför appen*, både vid kontrollen på servern och mot kvittot i webbläsaren.
- Fem misslyckade inloggningar larmar, fyra gör det inte.

### Integritet

- Svaren är personuppgifter. Samma ruta "Vem ser vad" som i kompetensplanen.
- Frågorna om mående handlar om arbetssituationen. Hjälptexten säger: *Skriv inte om diagnoser eller sjukdomar här. Ta det med din chef direkt.* Då undviker vi känsliga uppgifter om hälsa (GDPR artikel 9).
- **Ändringsloggen:** samtalen syns inte alls i appens ändringslogg. Det är ett uttalat undantag från regeln i `CLAUDE.md` om `db.Log(...)`, som för Mina anteckningar. I stället har varje samtal en **egen ändringslogg** (åtkomstloggen och ändringshistoriken) som bara personen och chefen ser.
- Samtalen kommer inte med i JSON- och CSV-exporten under Admin › Import och export. De finns i backupen av databasen, krypterade.
- **Gallring:** innevarande och förra samtalsperioden behålls, som för kompetensplanerna. Äldre tas bort med en knapp som visar antal samtal, aldrig namn eller innehåll. När en resurs tas bort försvinner samtalen.

## Datamodell (bara tillägg)

| Tabell | Fält |
|---|---|
| `Resource` | `ManagerUserId` (int?, ny kolumn) |
| `ConversationTemplate` | Id, Name, Version, IsActive |
| `ConversationQuestion` | Id, TemplateId, Group, Text, Hint, Kind (Text, Skala, Val, Checklista, Uppdrag, Kompetensplan, Önskemål), Options, Audience (Båda, Medarbetare, Chef), SortOrder |
| `ConversationPeriod` | Id, Name, Year, OpensOn, ClosesOn, FollowUpOn, TemplateId |
| `Conversation` | Id, PeriodId, ResourceId, EmployeeUserId, ManagerUserId (båda låsta när samtalet skapas), PendingManagerUserId, ScheduledAt, Status (Förbereder, Delat, Genomfört, Överens, Uppföljt), SharedByEmployeeAt, SharedByManagerAt, AgreedByEmployeeAt, AgreedByManagerAt, SnapshotJson, JointNotes, HiddenItems |
| `ConversationAnswer` | Id, ConversationId, QuestionId, Author (Medarbetare, Chef), Value (int?), Text |
| `ConversationAssignmentRating` | Id, ConversationId, AssignmentId (int?), Title, Author, Rating (1–5, Hur gick det?), Comment. Bara medarbetaren skriver. |
| `ConversationAccessLog` | Id, ConversationId, UserId, At, Action (Öppnade, Delade, Ändrade, Exporterade, Kontot ändrat av admin, Ny chef godkänd), AuthMethod (SSO, Lösenord), PrevHash, Hash. Bara tillägg. |
| `ConversationRevision` | Id, ConversationId, Field (vilket svar, vilken anteckning eller åtgärd), UserId, At, OldValue och NewValue (krypterade), PrevHash, Hash. Bara tillägg. |
| `ConversationAction` | Id, ConversationId, Text, Owner, DueOn, Status, AssignmentId?, PlanRowId?, Topic |
| `SecurityAlert` | Id, At, Kind (Försök att öppna samtal, Konto ändrat av admin, Satt sig själv som chef, Misslyckade inloggningar, Lösenord i stället för SSO, Logg ändrad utanför appen, Försök att ta bort larm, Kvittering), Severity, ActorUserId?, SubjectResourceId? (bara för funktionschefen), ConversationId? (bara för funktionschefen), AckOfAlertId?, Comment, AuthMethod, RemoteAddress, PrevHash, Hash. Bara tillägg, skyddad av triggers. |

- Migreringarna `Funktionschef` (v1.28) och `Medarbetarsamtal` (v1.29).
- Fälten med innehåll (`Text`, `JointNotes`, `SnapshotJson`, `Comment` och åtgärdens text) sparas krypterade med en EF-värdeomvandlare (`Services/ConversationCrypto.cs`).
- Frågetyperna Uppdrag, Kompetensplan och Önskemål är **automatiska avsnitt** i mallen. De har inga svar, bara data från appen.

## Faser

### v1.28 · Funktionschef, mina medarbetare och säkerhetslarm (storlek: medel)

- Tilläggsrollen `Funktionschef` och policyn.
- `Resource.ManagerUserId`: fältet Chef på personsidan (planerare och admin sätter) och en kolumn i Admin › Användare.
- Sidan **Medarbetarsamtal › Mina medarbetare** (skiss 2) utan samtal: personerna, deras kompetensplan, önskemål och beläggning.
- Funktionschefen får läsa kompetensplan och önskemål för sina medarbetare (behörigheten i `CompetencyPlanEndpoints`).
- Stäng vägarna in: ändring av lösenord, SSO-koppling och resurskoppling på ett konto skrivs i en ny tabell som samtalen läser (lager 3), och inställningen Samtal kräver SSO.
- **Säkerhetslarm på Översikt** för funktionschef och admin, med tabellen `SecurityAlert`, triggers, hashkedja och kvittot i webbläsaren. I v1.28 larmar ändringar på konton, chefsbyten och misslyckade inloggningar. Se [Larm vid misstänkt intrång](#larm-vid-misstänkt-intrång).
- Tester: vem ser vad, byte av chef.

### v1.29 · Förberedelse med automatiskt underlag (storlek: stor)

- Samtalsperiod och mallen *Medarbetarsamtal 2027* med frågorna ovan som startmall.
- Larm för samtalen: försök att öppna samtal man inte deltar i och ändrad åtkomstlogg.
- `ConversationAccess`, låsta deltagare, åtkomstloggen med hashkedja och krypteringen (lager 1, 2, 4 och 5) byggs **först**, innan något innehåll sparas, med testerna i [Så går det att lita på](#bara-du-och-din-chef-så-blir-det-pålitligt). Nyckelfilen läggs till i `deploy/compose.yaml` som SSO-hemligheten.
- Ny tjänst `Services/Conversations.cs` som bygger underlaget: uppdrag med timmar, året i siffror, beläggning per månad, kompetensplanerna, önskemålen, vilja mot planerade uppdrag och förra årets överenskommelser. Samma regler i `frontend/src/utils/conversation.js` för demoläget, med samma testfall.
- Sidan **Mitt medarbetarsamtal** (skiss 1) med de fyra delarna, bedömning av uppdragen, mjuka värden och Dela. Ögonblicksbilden sparas vid Dela.
- Chefens förberedelse (skiss 2, högerspalten).

### v1.30 · Samtalet, överenskommelser och uppföljning (storlek: medel)

- Skiss 3: personens svar och chefens förberedelse, gemensamma anteckningar.
- Överenskommelser med koppling till uppdrag, förflyttning eller roll, Vi är överens och uppföljningsdatum.
- Checklistan för chefen (bisysslor och säkerhetssamtal).
- Status och signaler i Mina medarbetare, sammanställningen för funktionen (minst 3 svar).
- Överenskommelserna visas på personsidan för personen och chefen.

### v1.31 · Export (storlek: liten)

- `mailto:` med kort text, Excel via `XlsxWriter` (ny `Services/Xlsx/ConversationXlsx.cs`), utskriftsvy och Kopiera (skiss 4).
- Dold i demoläget, som de andra exporterna.

### Senare (ingår inte)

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

| Nr | Fråga | Svar (Thomas 2026-12-16) eller förslag |
|---|---|---|
| 1 | Vilka uppdrag visas en och en? | **Beslutat: b)** Alla. |
| 2 | Två skalor per uppdrag (Leveransen och Min insats) eller en? | **Beslutat: b)** En, Hur gick det?. |
| 3 | Ska chefen göra en egen bedömning av uppdrag och mjuka värden? | **Beslutat: b)** Nej, bara samtalet. |
| 4 | Ska underlaget frysas när personen delar? | **Beslutat: a)** Ja, med Uppdatera underlaget fram till samtalet. |
| 5 | Sammanställningen för funktionen? | **Beslutat: a)** Snitt per fråga, minst 3 svar. |
| 6 | Mejl? | **Beslutat: b)** `mailto:` med kort text. |
| 7 | Mående och mjuka värden i mejlet? | **Beslutat: a)** Av som standard, går att kryssa i. |
| 8 | Underlag från uppdragsansvariga? | **Beslutat: nej.** Tas inte med. |
| 9 | När körs första samtalsperioden? | **Beslutat: a)** Februari–mars 2027. |
| 10 | Vem skapar mallar och perioder? | **Beslutat: a)** Funktionschef och admin. |
| 11 | Hur starkt skydd? | **Beslutat: a)** Lager 1–6 med krypteringsnyckel på servern, och transparenta, skyddade loggar. |
| 12 | Samtal kräver SSO? | **Beslutat: a)** Ja, när SSO är på. |
| 13 | Får admin se att samtal finns (antal per period)? | **Beslutat: a)** Bara antal, för gallringen. |
| 14 | Ska admin se vilken medarbetare ett samtalslarm gäller? | **Beslutat: a)** Nej, bara vem som försökte och när. |
| 15 | Hur länge sparas larmen? | **Beslutat: a)** För alltid, de tas aldrig bort. |
| 16 | Ska larm också gå som mejl? | **Beslutat: a)** Nej, bara Översikt och röd prick i menyn. |
| 17 | Ska medarbetaren också se larm om sitt eget konto på Översikt? | **Beslutat: a)** Ja, samma rad som i åtkomstloggen. |
