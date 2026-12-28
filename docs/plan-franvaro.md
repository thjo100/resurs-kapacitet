# Plan: planerad frånvaro och semester

Status 2026-12-18: **byggt i v1.33** (alla tre faserna i en release). Thomas bad om att prodda förslaget innan följdfrågorna var besvarade, så de rekommenderade svaren gäller (se Följdfrågor). Koden: `Endpoints/AbsenceEndpoints.cs`, `Services/Absences.cs`, `Services/Holidays.cs`, kapaciteten i `Services/CapacityCalculator.cs`, `frontend/src/views/AbsencesView.vue`, `frontend/src/components/Absence*.vue`, `ReplanDialog.vue`, `frontend/src/utils/absence.js` och `holidays.js`. Tester: `backend/tests/ResursKapacitet.Tests/AbsenceTests.cs` och `frontend/src/utils/holidays.test.js`. Migreringen lägger bara till tabeller och kolumner.

## Skisser

Ligger i projektfilerna under `franvaro/skisser/` (PNG) och som klickbar källa i `franvaro/skisser/franvaro.html`. All data är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `1-planera-franvaro.png` | Teammedlemmen planerar frånvaro: typ, period, halvdagar, benämning i fritext, påverkade uppdrag med Avstämt. |
| 2 | `2-franvaro-manad.png` | Ny knapp **Frånvaro** i vänstermenyn. Månadsvy med rad per person och raden **På plats**. |
| 3 | `3-franvaro-ar.png` | Årsvyn. Visar också sysselsättningsperioder (t.ex. föräldraledig 50 %). |
| 4 | `4-teamledaren-godkanner.png` | Teamledaren får en notis under **Att hantera** på Översikt och godkänner. Chefen gör samma sak. |
| 5 | `5-planera-om.png` | Planera om uppdragen: flytta timmar till en kollega med ledig tid eller till en annan månad. |
| 6 | `6-planeringen.png` | Godkänd frånvaro drar ner kapaciteten på Planering och syns som en markering i cellen. |
| 7 | `7-oversikt-franvarovy.png` | Admin skapar en frånvarovy på Översikt med namn i fritext (Julledigt 2026) och period. Vyerna går att fälla ihop. |

## Önskemål (Thomas, 18 dec)

1. En teammedlem planerar själv olika typer av frånvaro.
2. Admin skapar egna vyer på Översikt med valfri period och namn i fritext (julledigt, sommarsemester). Vyerna kan fällas ihop.
3. Knappen **Frånvaro** i vänstermenyn med vecko-, månads- och årsvy.
4. Har personen uppdrag under frånvaron ska det synas om personen stämt av med uppdragen.
5. Teamledaren får en notis och kan planera om uppdragen.
6. Godkännande: längre än cirka 3 dagar kvitteras av teamledare och funktionschef. Kortare godkänns direkt, med en uppmaning att stämma av med uppdragen.
7. Godkänd frånvaro syns på Planering.
8. Omvärldsspaning: räcker det här?

## Omvärldsspaning

Jämfört med verktyg för resursplanering (Float, Runn), ledighetsverktyg (Timetastic, Personio) och svenska HR-system (Flex HRM med flera), och med semesterlagen.

| Område | Hur andra gör | Hos oss |
|---|---|---|
| Ansökan och godkännande | Medarbetaren ansöker, chefen godkänner i appen eller direkt från mejlet. Personio har godkännandekedjor i flera steg och regler per typ av frånvaro. Float och Personio kan godkänna vissa typer automatiskt. | **Med:** regel per typ och längd. Kort frånvaro godkänns direkt. Längre kräver teamledaren och chefen. |
| Väntande frånvaro | Float visar en väntande ansökan som **preliminär** (randig) i schemat tills den är godkänd. | **Med:** randig = väntar, fylld = godkänd (skiss 2 och 6). Väntande räknas inte av från kapaciteten men varnar. |
| Krock med planerat arbete | Float stoppar godkännandet om personen har planerat arbete som chefen inte får ändra. Projektägaren måste planera om först. | **Med, men mjukare:** uppdragen visas med Avstämt, och teamledaren kan planera om direkt (skiss 4–5). Vi stoppar inte. |
| Bemanning | Timetastic visar krockar med kollegornas ledighet innan godkännande och har lägsta bemanning per avdelning. | **Med:** raden **På plats** och en gräns per team, t.ex. färre än 3 (skiss 2, 4 och 7). |
| Ersättare när chefen är borta | Personio skickar ansökan vidare till en ersättare efter ett antal dagar. | **Med i fas 3:** om teamledaren själv är ledig går det till chefen, och tvärtom. |
| HR-systemet bestämmer | Runn och Float hämtar **bara godkänd** frånvaro från HR-systemet, i en riktning och skrivskyddat. Det formella beslutet ligger i HR-systemet. | **Viktigt att bestämma** (följdfråga 1). Finns semesteransökan redan i ett HR-system blir godkännandet hos oss en dubbel attest. |
| Semesterlagen | Huvudsemester är minst fyra sammanhängande veckor juni–augusti. Arbetsgivaren ska ge besked minst två månader innan om semestern läggs på annan tid än den anställde vill. Hos statliga arbetsgivare ska huvudsemestern vara planerad senast 31 mars. | **Med:** en frånvarovy för sommaren och en påminnelse i god tid. Godkännandet visar senaste dag för besked. |
| Delar av dagar och helgdagar | Ledighetsverktyg räknar arbetsdagar och tar bort helgdagar. Halvdagar är vanliga. | **Med:** arbetsdagar, halvdagar och svenska helgdagar. Timmarna räknas från personens sysselsättning. |
| Kalender | Timetastic synkar till Outlook och Google. | **Senare:** prenumerera på teamets frånvaro som kalender (iCal). |
| Sjukfrånvaro | HR-system hanterar sjukdom separat. | **Inte med.** Sjukdom är hälsouppgifter och ska inte planeras här. Den manuella avvikelsen på Planering finns kvar för det. |

**Räcker förslaget?** Ja, för att planera och se frånvaro, med fem tillägg från spaningen: (1) bestäm hur det förhåller sig till HR-systemet, (2) halvdagar och helgdagar, (3) väntande frånvaro som preliminär, (4) bemanning per team, (5) sjukfrånvaro hålls utanför. Det som saknas helt i appen idag är **notiser** och att **teamledaren har ett konto**. Teamledare är idag bara ett namn på teamet.

Källor:

- [Arbetsgivarverket: Semester](https://www.arbetsgivarverket.se/arbetsgivarguiden/semester), [Semesterlag (1977:480)](https://data.riksdagen.se/dokument/sfs-1977-480.html)
- [Float: Time off approvals](https://support.float.com/en/articles/6702104-time-off-approvals), [Float: Tentative time off](https://www.float.com/whats-new/tentative-time-off-and-mention-notes)
- [Runn: HR-integrationer, bara godkänd frånvaro](https://help.runn.io/en/articles/8288544-runn-integrations-hr-tools-overview)
- [Timetastic: Features](https://timetastic.co.uk/features)
- [Personio: Approval rules](https://support.personio.de/hc/en-us/articles/26385271786653-Set-up-time-off-approval-rules)
- [Flex HRM: Tips inför semester](https://knowledge.flexhrm.com/en/tips-infor-semester)

## Begrepp

| Begrepp | Betyder |
|---|---|
| **Frånvaro** | En period då personen är ledig: typ, från, till, halvdagar, benämning i fritext. |
| **Typ** | Semester, Föräldraledig, Annan frånvaro (Kompledig, Tjänstledig och Utbildning / kurs togs bort i v1.42.1 och blev Annan frånvaro). Admin kan ändra listan. Ingen typ för sjukdom. |
| **Godkänd direkt** | Frånvaro upp till gränsen, standard 3 arbetsdagar. Admin ställer in gränsen per typ. |
| **Godkännare** | Teamledaren (konto kopplat till teamet) och funktionschefen (chefen på personsidan, finns sedan v1.28). Båda ska godkänna, teamledaren först och chefen sedan (v1.37.2). Är det samma person räcker ett godkännande. Är inget konto valt på teamet används kontot som hör till personen med teamledarens namn (`Absences.LeadUsersAsync`). Hittas inget visas en varning. |
| **Avstämt** | Personen bockar för varje uppdrag under perioden att det är avstämt med den ansvariga, med en kort kommentar. |
| **Frånvarovy** | En vy på Översikt som admin skapar: namn, period, team, gräns för På plats. Kan fällas ihop. |

## Så fungerar det

**Teammedlemmen (skiss 1).** Planera frånvaro finns på Frånvaro, på personsidan och i användarmenyn. Dialogen räknar arbetsdagarna och hur mycket kapaciteten minskar. Under perioden listas personens uppdrag med timmar, från tilldelningarna. Personen bockar Avstämt per uppdrag nu eller senare. Planerare och admin kan lägga in frånvaro för andra.

**Godkännande (skiss 4).**

- Statusar: **Väntar**, **Godkänd**, **Godkänd direkt**, **Inte godkänd** (med kommentar), **Återtagen**.
- Upp till gränsen: Godkänd direkt. Teamledaren får ändå en notis att kvittera med Sett, och personen får en påminnelse om uppdrag som inte är avstämda.
- Över gränsen: Väntar tills både teamledaren och chefen har godkänt. Ett Inte godkänd räcker för att stoppa.
- Ändras en godkänd frånvaro så att den blir längre går den tillbaka till Väntar. Blir den kortare, eller tas bort, behövs inget nytt godkännande, men godkännarna får en notis.
- Saknas teamledare eller chef godkänner den som finns. Saknas båda godkänner planerare eller admin.

**Notiser.** Ny ruta **Att hantera** överst på Översikt och en siffra på Frånvaro i menyn. Notiserna finns i appen. Mejl kan komma senare via adressen från SSO (följdfråga 4).

**Frånvaro i menyn (skiss 2–3).** Vecka, Månad och År. Filter Mina, Mitt team, Alla team. Raden På plats räknar personer på plats per arbetsdag och färgas när teamet är under gränsen. Helgdagar och helger är gråmarkerade. Årsvyn visar också sysselsättningsperioder.

**Planera om (skiss 5).** Från notisen eller från Planering. Per uppdrag: flytta timmarna till en annan månad, till en kollega med ledig tid, eller behåll. Förslagen använder samma logik som Fördela efter ledig tid. Alla ändringar skrivs i ändringsloggen.

**Planering (skiss 6).** Godkänd frånvaro drar ner kapaciteten med andelen frånvarande arbetsdagar i månaden. Cellen får en liten markering, och verktygstipset visar perioden och uträkningen. Väntande frånvaro visas randig och räknas inte av. En manuell kapacitetsavvikelse för månaden går fortfarande före, som idag.

**Frånvarovyer på Översikt (skiss 7).** Admin (och planerare, följdfråga 5) skapar en vy med namn i fritext, period, team och gräns för På plats. Vyn visar personerna dag för dag och raden På plats, och kan fällas ihop. Varje användare minns själv om vyn är öppen eller stängd, som andra visningsval. En vy kan arkiveras när perioden är slut.

## Integritet

- Kollegor och läsare ser bara **Ledig**. Typen, kommentarer och avstämningar syns för personen, godkännarna, planerare och admin.
- Ingen sjukfrånvaro och inga orsaker utöver typen.
- Ändringsloggen skriver att frånvaro lagts in eller godkänts, med period men utan typ.
- Frånvaro äldre än ett år efter periodens slut gallras eller avidentifieras (följdfråga 6).

## Faser och releaser

| Release | Innehåll | Skisser |
|---|---|---|
| **v1.32 Planera frånvaro** | Ny tabell för frånvaro, dialogen, Frånvaro i menyn med vecka, månad och år, svenska helgdagar och halvdagar. Godkänd frånvaro drar ner kapaciteten på Planering. Allt godkänns direkt i den här releasen. | 1, 2, 3, 6 |
| **v1.33 Avstämning, notiser och godkännande** | Teamledaren kopplas till ett konto (ny kolumn på teamet, namnet finns kvar). Avstämt per uppdrag, Att hantera på Översikt, godkännande med gräns per typ, ersättare när en godkännare är ledig. | 1, 4 |
| **v1.34 Frånvarovyer och planera om** | Admin skapar frånvarovyer på Översikt med gräns för På plats. Planera om uppdragen. Påminnelse om att planera sommaren. Senare: kalender (iCal) och mejl. | 5, 7 |

Varje release: ny post i ReleaseNotes.json, Kom igång och lathunden uppdateras, tester i backend och frontend, migreringar som bara lägger till.

## Följdfrågor

Byggt med de rekommenderade svaren: 1) godkännandet heter Godkänd och gäller planeringen, 2) samma gräns för alla typer (admin ändrar den under Frånvaro › Inställningar), 3) både teamledaren och chefen, 4) bara notiser i appen, 5) planerare och admin skapar frånvarovyer, 6) ingen gallring än, 7) bara inloggade ser frånvaron. Dessutom: månadsfaktorn och personens egen frånvaro dras inte av två gånger, det lägsta av dem används.

1. **HR-systemet.** Söker ni semester formellt i ett HR- eller lönesystem idag? Om ja föreslår jag att godkännandet här heter **Avstämd** och gäller planeringen, inte semesterbeslutet. Annars blir det två attester.
2. **Gränsen.** Längre än 3 arbetsdagar kräver godkännande. Ska det gälla alla typer, eller ska t.ex. Utbildning alltid godkännas direkt?
3. **Två godkännare.** Både teamledaren och chefen, eller räcker en av dem?
4. **Mejl.** Räcker notiser i appen till en början?
5. **Vem skapar frånvarovyer?** Bara admin, eller även planerare?
6. **Gallring.** Hur länge ska gammal frånvaro sparas?
7. **Vad ser läsare?** Ska läsare utan inloggning se Ledig, eller bara inloggade?
