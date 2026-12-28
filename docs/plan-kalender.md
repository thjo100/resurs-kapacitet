# Plan: gemensam kalender för annan ort, tjänsteresor och händelser

Status 2026-12-28: **fas 1 byggd i v1.43.0.** Koden: `Services/Calendar.cs`, `Endpoints/CalendarEndpoints.cs`, `components/CalendarCard.vue`, `CalendarWeek.vue`, `CalendarDialog.vue`, `views/CalendarView.vue` och `utils/calendar.js`. Tester: `CalendarTests.cs` och `calendar.test.js`. Migreringen `Kalender` lägger bara till tabellerna `WorkLocations` och `CalendarEvents`. Thomas beslutade 28 dec att Teammedlem och högre får lägga till händelser. Ändrat samma dag: deltagare och Jag är med är borttagna (Thomas: "overkill"), och dialogen förklarar inte längre att man är i tjänst, eftersom det är underförstått. Valet heter Annan ort / tjänsteresa, och tjänsteresor läggs in som samma sorts post. Valet Visa för är borttaget: händelser visas alltid för alla inloggade. Upprepning är borttagen: varje post gäller en period och läggs in för sig. Skisserna finns i projektets filer under `kalender/skisser/` (PNG `1-…` till `5-…`, källan i `kalender.html`). Alla namn och händelser i skisserna är påhittade.

## Önskemålet

Thomas 28 dec: I dag skriver vi i en gemensam kalender (utanför appen) när en resurs jobbar från en annan ort, eller när någon vill lyfta något för hela gruppen, t.ex. en .NET-konferens som Microsoft Build. Det ska finnas i appen i stället.

## Två sorters poster

| | Annan ort / tjänsteresa | Händelse för gruppen |
|---|---|---|
| Exempel | Oskar jobbar från Göteborg mån–tis, Lena på tjänsteresa till kund i Luleå | DevDagarna, releasedag, teamdag, sista dag för tidrapport |
| Gäller | En person | Alla |
| Fält | Person, ort, från, till och med, kommentar (frivillig, högst 200 tecken) | Rubrik, från, till och med, plats eller länk, beskrivning (frivillig) |
| Kapacitet | Påverkar inte (personen är i tjänst) | Påverkar inte |

I texten nedan står *annan ort* kort för båda. Båda sorterna gäller hela dagar. Tider på dagen tas inte med i första versionen (se Senare).

## Hur det hänger ihop med det som finns

Thomas reagerade 28 dec på att två rutor om frånvaro blev "tårta på tårta". Därför håller kalendern sig helt utanför frånvaron:

- **Frånvaro** (ruta och sida) visar bara den som är borta eller ledig. Den ändras inte. Den som jobbar från annan ort är i tjänst och räknas som på plats i På plats.
- **Kalender** (ny ruta och ny sida) visar bara annan ort och händelser. Ingen frånvaro, så att samma sak aldrig finns på två ställen.
- **Info från chefen** är något att läsa och ibland bekräfta. Kalendern är något som händer ett visst datum. Vill chefen lyfta en händelse lägger hen in den i kalendern och kan länka till den i infon.
- **Kommande kurser** (kompetensmatrisen) är kurser att anmäla intresse för. En konferens som ska in i kompetensplanen läggs som kurs där. Kalendern är för att alla ska se vad som händer. Att koppla ihop dem är inte med nu.
- Planerad frånvaro ändras samtidigt i tråden om chefens godkännanderegler (PR 88). Kalendern rör inte frånvarotyperna, godkännandet eller `Absences`, så de krockar inte.

## Så ser det ut (skisser)

| Skiss | Innehåll |
|---|---|
| 1 | Översikt: ny ruta Kalender under Frånvaro, veckan med en rad för händelser och en för annan ort |
| 2 | Sidan Kalender i menyn: månad, vecka eller lista, filter för team och sort |
| 3 | Lägg till: samma dialog för båda sorterna |
| 4 | En händelse öppnad |
| 5 | Mobil: veckan som lista per dag, och raden på personsidan |

- **Översikt:** rutan `kalender` läggs i `OVERVIEW_SECTIONS` direkt efter `franvaro-idag`. Den visar den här veckan med pilar bakåt och framåt. Teamvalet på Översikt filtrerar annan ort på personens team. Händelser visas alltid. Går att dölja och flytta som andra rutor.
- **Sidan Kalender** (`/kalender`), nytt menyval under Frånvaro. Helgdagar och avvikande arbetsdagar visas från arbetskalendern (`WorkCalendar`, `utils/holidays.js`).
- **Teamsidan:** Kalender blir en ruta som teamledaren kan lägga till i upplägget (`TeamLayout`), med teamets annan ort och alla händelser.
- **Personsidan:** en rad om kommande annan ort, t.ex. "Jobbar från Göteborg 11–12 januari".
- **Mobil:** veckan blir en lista per dag.

## Behörigheter (minsta behörighet)

- **Läsa:** bara inloggade, även när "Kräv inloggning" är av, eftersom det handlar om var personer befinner sig. Samma princip som Borta i dag. Utloggade får 401 och rutan syns inte.
- **Annan ort, lägga till och ändra:** personen själv. Åt någon annan: teamledaren för personens team, chefen (`Resource.ManagerUserId`), planerare och admin. Samma regel som för Borta i dag.
- **Händelse, lägga till:** konton med grundrollen Teammedlem eller högre. Läsare kan bara läsa.
- **Händelse, ändra och ta bort:** den som skapade händelsen, planerare och admin.
- Deltagare och Jag är med finns inte (beslut 28 dec). Vill man berätta att man åker skriver man det i beskrivningen eller i teamets egna kanaler.
- Händelser visas alltid för alla inloggade (beslut 28 dec). Det finns inget val för vilka team som ser dem.
- Ingen adress sparas, bara ort. Kommentaren är ren text och visas som text.

## Loggning och gallring

- Att lägga till, ändra och ta bort en annan ort eller en händelse skrivs i ändringsloggen med `db.Log(...)`, t.ex. "Oskar Dahl jobbar från Göteborg 11–12 januari 2027". Raderna syns för alla inloggade, eftersom posterna gör det.
- Annan ort gallras 90 dagar efter slutdatumet, både posten och raderna i ändringsloggen. Det är uppgifter om var en person har varit, och de behövs inte efteråt. Händelser sparas och går att bläddra bakåt till.

## Datamodell och API

Nya tabeller, bara tillägg (bakåtkompatibelt). Migreringen `Kalender`.

- `WorkLocations`: Id, ResourceId, Place, StartDate, EndDate, Comment, CreatedByUserId, CreatedAt.
- `CalendarEvents`: Id, Title, StartDate, EndDate, Place, Url, Description (ren text), CreatedByUserId, CreatedAt.

| Anrop | Vem | Vad |
|---|---|---|
| `GET /api/calendar?from=&to=&team=` (team filtrerar bara annan ort) | inloggad | Händelser och annan ort i perioden, högst 93 dagar per anrop |
| `POST/PUT/DELETE /api/calendar/locations[/{id}]` | se Behörigheter | Annan ort |
| `POST/PUT/DELETE /api/calendar/events[/{id}]` | se Behörigheter | Händelse |

Logiken i `Services/Calendar.cs` (vem som får ändra och gallring) och visningen per dag i `frontend/src/utils/calendar.js`. Tester i `CalendarTests.cs` och `calendar.test.js`, särskilt för behörigheterna och att utloggade inte får något.

## Faser

1. **Fas 1:** annan ort och händelser, rutan på Översikt, sidan Kalender, personsidan, ändringsloggen och gallringen. Demodata för januari 2027.
2. **Fas 2:** rutan Kalender på teamsidan, och import av den gamla gemensamma kalendern från en .ics-fil (admin, en gång).
3. **Senare, om det behövs:** prenumerera i Outlook (.ics-länk per person med hemlig nyckel, kräver egen säkerhetsöversyn), tider på dagen, notis i Att hantera när en händelse läggs till för ditt team.

## Visa frånvaro och klick på en dag (v1.44.3)

Thomas 28 dec: klick på en dag öppnar Lägg till med dagen ifylld, och dagen markeras under musen. Sidan säger att frånvaro läggs in under Frånvaro. Knappen *Visa frånvaro* (av från början, sparas som `kalender.franvaro`) visar antalet borta per vardag utan namn, enligt skisserna i `kalender/skisser-visa-franvaro/`. Antalet räknas i webbläsaren (`absenceCounts` i `utils/calendar.js`) ur det som `/api/absences`, `/api/day-absences` och `/api/absence-views` redan lämnar ut till inloggade, så servern lämnar inte ut något nytt. Klick på antalet öppnar `/franvaro?datum=…`. Rutan på Översikt har ingen knapp, eftersom rutan Frånvaro ligger ovanför.

## Dra över flera dagar (v1.44.4)

Håll ner musknappen på en dag, dra och släpp, så öppnas Lägg till med Från och Till och med ifyllda. Fungerar framåt och bakåt och över veckor i månaden. Startar inte på en post eller frånvarobrickan, och bara med mus, så att man kan rulla i mobilen. Escape avbryter. Logiken i `utils/dayDrag.js`. Länkarna till Frånvaro (rubriken och brickan) öppnar samma vy som kalendern med `?datum=…&vy=month|week`.

## Staplar, +N till och Lägg till i Outlook (v1.44.4)

Skisserna finns i projektets filer under `kalender/skisser-v1.44.4/`. Månaden lägger händelser som staplar per vecka (`monthWeekLayout` i `utils/calendar.js`), annan ort fyller resten av de tre raderna och det som inte får plats blir "+N till", som öppnar `components/CalendarDayPopover.vue`. Med Visa frånvaro får brickan en egen rad. I mobilen blir annan ort prickar och ett tryck på en dag öppnar dagen underifrån. Lägg till i Outlook bygger en .ics-fil i webbläsaren (`eventIcs`) av det som redan visas: ingen ny endpoint, inget sparas och filen uppdateras inte om händelsen ändras. Bara händelser, inte annan ort.

## Raden väljer typ i veckan (v1.44.6)

I veckan markeras bara cellen under muspekaren. Raden Händelser öppnar Lägg till med Händelse för gruppen, raden Annan ort med Annan ort (om man får lägga in den typen, annars den andra). Dra över flera dagar markerar bara i raden där man började. Dagens rubrik markeras med en linje i stället för fylld bakgrund, så att den inte ser ut som ett val. Månaden har inga rader per typ och fungerar som förut.

## Beslut (28 dec)

1. En egen ruta Kalender på Översikt, direkt under Frånvaro.
2. Teammedlem och högre lägger till händelser (Thomas: "Ja, låter bra!").
3. Annan ort gallras 90 dagar efter slutdatum.
4. Orten är fri text med förslag från tidigare orter.
5. Outlook-prenumeration väntar till senare.
