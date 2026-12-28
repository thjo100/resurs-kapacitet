# Plan: gemensam kalender för annan ort, tjänsteresor och händelser

Status 2026-12-28: **förslag, inget är byggt.** Ändrat samma dag: deltagare och Jag är med är borttagna (Thomas: "overkill"), och dialogen förklarar inte längre att man är i tjänst, eftersom det är underförstått. Valet heter Annan ort / tjänsteresa, och tjänsteresor läggs in som samma sorts post. Skisserna finns i projektets filer under `kalender/skisser/` (PNG `1-…` till `5-…`, källan i `kalender.html`). Alla namn och händelser i skisserna är påhittade.

## Önskemålet

Thomas 28 dec: I dag skriver vi i en gemensam kalender (utanför appen) när en resurs jobbar från en annan ort, eller när någon vill lyfta något för hela gruppen, t.ex. en .NET-konferens som Microsoft Build. Det ska finnas i appen i stället.

## Två sorters poster

| | Annan ort / tjänsteresa | Händelse för gruppen |
|---|---|---|
| Exempel | Oskar jobbar från Göteborg mån–tis, Lena på tjänsteresa till kund i Luleå | DevDagarna, releasedag, teamdag, sista dag för tidrapport |
| Gäller | En person | Gruppen, eventuellt vissa team |
| Fält | Person, ort, från, till och med, kommentar (frivillig, högst 200 tecken) | Rubrik, från, till och med, plats eller länk, beskrivning (frivillig), visa för |
| Upprepning | Varje vecka samma veckodagar till ett slutdatum | Nej |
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

- **Översikt:** rutan `kalender` läggs i `OVERVIEW_SECTIONS` direkt efter `franvaro-idag`. Den visar den här veckan med pilar bakåt och framåt. Teamvalet på Översikt filtrerar annan ort på personens team och händelser på Visa för. Går att dölja och flytta som andra rutor.
- **Sidan Kalender** (`/kalender`), nytt menyval under Frånvaro. Helgdagar och avvikande arbetsdagar visas från arbetskalendern (`WorkCalendar`, `utils/holidays.js`).
- **Teamsidan:** Kalender blir en ruta som teamledaren kan lägga till i upplägget (`TeamLayout`), med teamets annan ort och händelser för teamet eller alla.
- **Personsidan:** en rad om kommande annan ort, t.ex. "Jobbar från Göteborg mån–tis varje vecka till 31 mars".
- **Mobil:** veckan blir en lista per dag.

## Behörigheter (minsta behörighet)

- **Läsa:** bara inloggade, även när "Kräv inloggning" är av, eftersom det handlar om var personer befinner sig. Samma princip som Borta i dag. Utloggade får 401 och rutan syns inte.
- **Annan ort, lägga till och ändra:** personen själv. Åt någon annan: teamledaren för personens team, chefen (`Resource.ManagerUserId`), planerare och admin. Samma regel som för Borta i dag.
- **Händelse, lägga till:** konton med grundrollen Teammedlem eller högre. Läsare kan bara läsa.
- **Händelse, ändra och ta bort:** den som skapade händelsen, planerare och admin.
- Deltagare och Jag är med finns inte (beslut 28 dec). Vill man berätta att man åker skriver man det i beskrivningen eller i teamets egna kanaler.
- **Visa för** styr bara var en händelse dyker upp (Översikt och teamsidan). Händelser är inte hemliga, så alla inloggade ser alla på sidan Kalender. Det håller regeln enkel. Behövs dolda händelser senare får de en egen regel i `ChangeLogAccess`.
- Ingen adress sparas, bara ort. Kommentaren är ren text och visas som text.

## Loggning och gallring

- Att lägga till, ändra och ta bort en annan ort eller en händelse skrivs i ändringsloggen med `db.Log(...)`, t.ex. "Oskar Dahl jobbar från Göteborg 11–12 januari 2027". Raderna syns för alla inloggade, eftersom posterna gör det.
- Annan ort gallras 90 dagar efter slutdatumet, både posten och raderna i ändringsloggen. Det är uppgifter om var en person har varit, och de behövs inte efteråt. Händelser sparas och går att bläddra bakåt till.

## Datamodell och API

Nya tabeller, bara tillägg (bakåtkompatibelt). Migreringen `Kalender`.

- `WorkLocations`: Id, ResourceId, Place, StartDate, EndDate, RepeatWeekly (bool), RepeatUntil (datum, null utan upprepning), Comment, CreatedByUserId, CreatedAt.
- `CalendarEvents`: Id, Title, StartDate, EndDate, Place, Url, Description (ren text), TeamIds (tomt = alla), CreatedByUserId, CreatedAt.

| Anrop | Vem | Vad |
|---|---|---|
| `GET /api/calendar?from=&to=&team=` | inloggad | Händelser och annan ort i perioden, högst 93 dagar per anrop. Upprepningar räknas ut till dagar på servern |
| `POST/PUT/DELETE /api/calendar/locations[/{id}]` | se Behörigheter | Annan ort |
| `POST/PUT/DELETE /api/calendar/events[/{id}]` | se Behörigheter | Händelse |

Logiken i `Services/Calendar.cs` (vem som får ändra, upprepning till dagar, gallring) och samma upprepningsregel i `frontend/src/utils/calendar.js`. Tester i `CalendarTests.cs` och `calendar.test.js`, särskilt för behörigheterna och att utloggade inte får något.

## Faser

1. **Fas 1:** annan ort och händelser, rutan på Översikt, sidan Kalender, personsidan, ändringsloggen och gallringen. Demodata för januari 2027.
2. **Fas 2:** rutan Kalender på teamsidan, och import av den gamla gemensamma kalendern från en .ics-fil (admin, en gång).
3. **Senare, om det behövs:** prenumerera i Outlook (.ics-länk per person med hemlig nyckel, kräver egen säkerhetsöversyn), tider på dagen, notis i Att hantera när en händelse läggs till för ditt team.

## Frågor till Thomas (rekommendationen först)

1. **En egen ruta Kalender** under Frånvaro (rekommenderas), eller annan ort som en rad i Frånvaros flik I dag?
2. **Vem lägger till händelser:** Teammedlem och högre (rekommenderas), eller bara planerare, admin och funktionschef?
3. **Gallring av annan ort:** 90 dagar efter slutdatum (rekommenderas), 30 dagar som Borta i dag, eller aldrig?
4. **Orter:** fri text med förslag från tidigare orter (rekommenderas), eller en lista med kontor som admin håller?
5. Behövs **Outlook-prenumeration** redan i första versionen, eller räcker det att kalendern finns i appen?
