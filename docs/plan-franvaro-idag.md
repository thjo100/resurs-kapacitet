# Plan: Borta idag – frånvaro som anmäls samma dag

Status 2026-12-24: **byggt i v1.41** med de rekommenderade svaren på följdfrågorna och tabellen med kolumnen Team (skiss 1). Koden: `Services/DayAbsences.cs`, `Endpoints/DayAbsenceEndpoints.cs`, `components/AbsenceToday.vue`, `components/DayAbsenceDialog.vue`, `dayAbsences.js` och `utils/absenceToday.js`. Tester: `backend/tests/ResursKapacitet.Tests/DayAbsenceTests.cs` och `frontend/src/utils/absenceToday.test.js`. Migreringen `BortaIdag` lägger bara till tabellen `DayAbsences`.

**Så blev det, där det skiljer sig från förslaget nedan:**

- Knappen Borta i dag finns på Översikt och i menyn under ditt namn (`/?borta=1`), inte på personsidan.
- Meddelandet till teamet sparas som ren text (en rad, högst 200 tecken) och visas som text, så `RichText.Sanitize` behövs inte.
- Raden i Att hantera är en vanlig notis med Sett. Tillbaka och Ta bort finns i rutan Frånvaro i dag för den som får ändra.
- Ingen historik lämnas ut i API:et, inte heller till chefen. Det enda som finns kvar efter dagen är raderna i ändringsloggen, som bara personen, chefen och admin ser, och de gallras efter 30 dagar.
- Påminnelsen efter fem arbetsdagar går till chefen, eller till teamledaren om chef saknas.
- Rutan finns på Översikt men ännu inte som ruta på teamsidan (`TeamLayout`).
- En halv dag räknas som borta i På plats, som i frånvarovyerna.

**En ruta i v1.42 (Thomas, 28 dec: "blir inte detta tårta på tårta?").** Frånvaro i dag och Frånvarovyerna är nu en ruta, Frånvaro, enligt skisserna i `franvaro-idag/skisser-en-ruta/`:

- Flikar: I dag (förvald) och en per pågående eller kommande period. Avslutade och arkiverade perioder syns inte. Vald flik sparas som visningsvalet `oversikt.franvaroflik`.
- Pågående period: `AbsenceCalendar` dag för dag med Borta i dag inräknat. Fliken visar en varning när ett team är under gränsen från i dag och framåt.
- Kommande period: `components/AbsenceWeeks.vue` per vecka (godkänd eller väntar) med På plats (lägst) per vecka, och "X av N har planerat".
- Påminn de som inte planerat: `POST /api/absence-views/{id}/remind` (bara planerare och admin). En notis i Att hantera till aktiva konton vars person inte har någon frånvaro (som inte är avslagen) i perioden. Den som redan har en oläst likadan notis får ingen till. Skrivs i ändringsloggen med antalet, utan namn.
- Rutan Frånvarovyer och `AbsenceViews.vue` är borttagna. Ny period, Ändra, Arkivera och Ta bort finns i rutan. Fältet Öppen från början används inte längre.
- I mobilen blir flikarna knappar som går att svepa i sidled.

## Önskemål (Thomas, 24 dec)

I dag mejlar chefen hela funktionen när någon anmäler frånvaro för dagen (sjuk, vård av barn, föräldraledig med mera), utan att skriva orsaken. Det ska i stället gå att visa i appen för chefen och eventuellt teamledaren, gärna högst upp på startsidan.

## Skisser

I projektfilerna under `franvaro-idag/skisser/` (PNG, skärmdumpar av det byggda under `franvaro-idag/v1.41/`) och som källa i `franvaro-idag.html`. All data är påhittad.

| Skiss | Innehåll |
|---|---|
| 1 | Översikt, Alla team: tabell med kolumnen Team, På plats per team (rekommenderas) |
| 2 | Samma dag som grupperad lista per team, att jämföra med |
| 3 | När frånvarovyn Julledigt 2026 också gäller i dag |
| 4 | Mobil: tabellen blir en lista |
| 5 | Anmäla Borta i dag i mobilen |
| 6 | Chefen och teamledaren: Att hantera ersätter mejlet |

## Hur det skiljer sig från planerad frånvaro (v1.33)

| | Planerad frånvaro (v1.33) | Borta idag (ny) |
|---|---|---|
| När | I förväg | Samma morgon |
| Typ | Semester, Tjänstledig m.fl. | **Ingen typ och ingen orsak.** Bara Borta. |
| Godkännande | Ja, över gränsen | Nej, det är en anmälan |
| Kapacitet | Dras av på Planering | Dras inte av (se nedan) |
| Sjukdom | Medvetet utanför | Får täckas, just för att ingen orsak sparas |

Att ingen orsak sparas är det viktiga. Sjukdom och vård av barn är känsliga uppgifter (hälsa och familj). Sparar appen bara "borta", som mejlet gör i dag, hanterar appen inga sådana uppgifter. Sjukfrånvaro mejlas som förut enligt instruktionerna på intranätet. För vård av barn räcker det att anmäla Borta i dag, men orsaken skrivs inte (Thomas, 28 dec).

## Så fungerar det

**Anmäla.** Knappen **Borta idag** i användarmenyn och på personsidan, lätt att nå i mobilen.

- Personen anmäler sig själv. Chefen, teamledaren, planerare och admin kan anmäla någon annan, t.ex. när personen har ringt.
- Val: Hela dagen, Förmiddag eller Eftermiddag. Åter: I morgon (standard), ett datum, eller Vet inte än.
- Inget fält för orsak. Ett frivilligt meddelande till teamet går att skriva, med en tydlig rad: "Skriv inte varför du är borta."
- Vet inte än: anmälan gäller tills personen, chefen eller teamledaren trycker **Tillbaka**. Efter 5 arbetsdagar får chefen en påminnelse att göra om den till planerad frånvaro eller en kapacitetsavvikelse.
- Anmälan kan tas bort samma dag om den blev fel.

**Startsidan (Översikt).** Ny ruta **Frånvaro i dag**, först i standardordningen bland rutorna (den går att flytta och dölja, som andra rutor från v1.40).

- Rutan heter **Frånvaro i dag** och samlar alla som saknas i dag i valt team, i två grupper med var sin färg (Thomas, 24 dec):
  - **Borta i dag** (anmält samma dag): ny färgtoken `--away`, varm orange, med en fylld prick. Visar Hela dagen, Förmiddag eller Eftermiddag och Åter i morgon eller Åter okänt.
  - **Ledig** (planerad frånvaro från Frånvaro, godkänd eller godkänd direkt): samma lila `--abs` som i Frånvaro och på Planering, så att färgen betyder samma sak överallt. Visar Åter den 7 januari. Typen syns inte, som i dag. Väntande frånvaro visas inte på startsidan.
  - Färgen står aldrig ensam: varje grupp har en rubrik och varje rad en text, så att det går att läsa utan färgseende och i mörkt tema.
- Varje namn leder till personsidan.
- **Som tabell med kolumnen Team (Thomas, 24 dec, rekommenderas, skiss 1).** En rad per person: Team, Namn, Frånvaro (Borta i dag eller Ledig), Del av dagen, Åter och Meddelande till teamet. Sorterad på Team så att teamen hamnar i följd, och sorterbar på varje kolumn. Ovanför tabellen en rad På plats per team. Väljer man ett team försvinner kolumnen Team. I mobilen blir tabellen en lista med teamet i liten text (skiss 4).
- **Alternativ: grupperad lista (skiss 2).** Används bara om tabellen blir för lång. Då gäller:
  - Rubrik per team: "Team Alfa · 2 borta, 1 ledig · 5 av 8 på plats". Under gränsen för På plats färgas raden som varning, som i frånvarovyerna.
  - Ditt eget team (eller teamet du leder) står först, sedan teamen med flest som saknas.
  - Team där alla är på plats tar ingen plats, de samlas i en rad: "Alla på plats: Beta, Gamma, Delta".
  - Med fler än 4 team som berörs är grupperna hopfällda (`Expander.vue`) och visar bara rubriken, så att rutan förblir kort i mobilen.
- Rutan visar inget om ingen är borta eller ledig i dag, bara raden "Alla är på plats i dag".
- En rad "8 av 11 på plats" per team, med samma gräns för På plats som i frånvarovyerna.
- Tom dag: rutan visar "Alla är på plats i dag" i en rad.

**När en frånvarovy också gäller i dag (Thomas, 24 dec).** Frånvarovyerna från v1.34 (t.ex. Julledigt 2026) visar en period dag för dag. Frånvaro i dag visar bara i dag, med namn. De gör olika saker och båda finns kvar, men de ska inte säga emot varandra eller visa samma sak två gånger:

- **Borta i dag räknas in i frånvarovyerna.** Dagens kolumn får orange markering för den som har anmält sig, och På plats räknar bort dem. Annars visar vyn fler på plats än det är.
- **Ingen dubblering.** Gäller en frånvarovy i dag får Frånvaro i dag en länk till den ("Se hela Julledigt 2026") och vyns dagskolumn markeras som I dag. Namnlistan finns bara i Frånvaro i dag.
- **Ordning.** Frånvaro i dag står före Frånvarovyer i standardordningen. Var och en kan byta ordning eller dölja någon av dem i Anpassa.
- **Vyns gräns gäller.** Har vyn en egen gräns för På plats används den i Frånvaro i dag under vyns period, annars teamets standard.
- Utanför en frånvarovys period påverkar Borta i dag inte vyn.

**Chefen och teamledaren.** När någon anmäler sig själv får chefen och teamledaren en rad i **Att hantera** att kvittera med Sett. Har personen uppdrag den här månaden visas de, så att teamledaren kan se om något behöver flyttas. Det ersätter mejlet.

**Frånvaro i menyn.** Borta idag syns i vecko- och månadsvyn som en egen markering, utan orsak.

**Kapaciteten.** En dag hit och dit dras inte av, eftersom planeringen räknas per månad i hela timmar och ändras för mycket av korta sjukdagar. Blir det längre gör chefen om det till planerad frånvaro eller en kapacitetsavvikelse på Planering, som i dag.

## Omvärldsspaning: rutan Borta i dag

| Verktyg | Hur det fungerar | Vad vi tar med oss |
|---|---|---|
| Homerun | Widgeten Who's out visar vilka som är borta i dag och när de är tillbaka, för semester, sjukdom och distansarbete. Orsaken syns aldrig i widgeten. | Samma: namn och åter-datum, aldrig orsak. |
| HR Locker | Kollegor ser sjukfrånvaro som "Approved Time Off". Personen, närmaste chef, godkännare och admin ser "Sick Leave" i en egen färg. | Kollegor ser bara Borta eller Ledig. Vi går längre och sparar inte orsaken alls. |
| Personio | Out today visar som standard bara den egna gruppen, med en länk till alla. Ett försök att ändra standarden backades efter klagomål. | Rutan följer teamvalet på Översikt (v1.40), med Alla team som ett val. |
| Timetastic | Wallchart per avdelning, färg per typ av ledighet, och ett mejl varje morgon om vem i avdelningen som är ledig i dag. | Två färger räcker hos oss, eftersom typen är privat. Morgonmejlet är en bra senare utbyggnad (följdfråga 6). |

| e-days | Who's in delar in personalen i In, On Leave och Out, med filter för att bara se en grupp. | Samma tanke som våra två grupper Borta och Ledig. |
| Simployer | Frånvarowidgetarna kan grupperas per avdelning och filtreras till vissa avdelningar. | Gruppering per team när många saknas. |

Ingen av de verktyg jag hittade beskriver hur dagens ruta och en periodvy samspelar. Förslaget ovan bygger därför på vår egen regel att samma siffra ska stämma överallt.

**Slutsats:** att visa planerad och oplanerad frånvaro i samma ruta, med olika färg och utan orsak, är så de vanligaste verktygen gör. Ingen av dem låter kollegor se orsaken.

Källor: [Homerun: Who's out](https://intercom.help/homerun-hr/en/articles/10265160-what-information-can-i-see-in-the-who-s-out-widget), [HR Locker: sjukfrånvaro](https://knowledgebase.hrlocker.com/knowledge/how-sick-leave-is-displayed), [Personio: Out today](https://community.personio.com/other-topics-31/out-today-make-all-employees-as-default-2359), [Timetastic: e-postrapporter](https://timetastic.co.uk/features/email-reports), [Timetastic: Wallchart](https://help.timetastic.co.uk/en/articles/13193353-wallchart-and-calendar), [e-days: Who's in](https://e-days.freshdesk.com/support/solutions/articles/77000580273--who-s-in-widget-), [Simployer: Absence widgets](https://mysupport.simployer.com/en/support/solutions/articles/201000132212-absence-widgets).

## Vem ser vad (minsta behörighet)

| Vem | Ser |
|---|---|
| Alla inloggade | Namn, Borta eller Ledig, del av dagen, åter-datum, meddelandet till teamet. Bara för i dag och framåt. |
| Personen själv | Sina egna anmälningar, även tidigare. |
| Chefen, teamledaren, planerare, admin | Som ovan, plus vem som anmälde och kvitteringen. Följer `Absences.DetailResourceIdsAsync`. |
| Utloggade läsare | Ingenting, även när Kräv inloggning är av. Servern lämnar inte ut listan. |

- **Historiken** (hur ofta någon har varit borta) är det känsligaste, eftersom ett mönster av korta frånvarotillfällen säger något om hälsan. Den lämnas bara ut till personen och chefen, aldrig till teamledaren eller planerare.
- **Gallring:** anmälningar raderas automatiskt 30 dagar efter att personen kom tillbaka.
- **Ändringsloggen:** "Ny anmälan: Borta idag för Anna" utan orsak och utan meddelandet, synlig enligt samma regel som frånvaro i `ChangeLogAccess.VisibleAsync`.
- Meddelandet till teamet sparas och visas som ren text.

## Teknik i korthet

- Ny färgtoken `--away` (och `--away-soft`) i `tokens.css`, även för mörkt tema.
- Ny tabell `DayAbsence`: ResourceId, StartDate, EndDate (null = Vet inte än), Part (hel, fm, em), Message, ReportedByUserId, ReportedAt, SeenBy. Migreringen lägger bara till.
- Ny endpoint `GET /api/absences/today?team=` (bara inloggade), `POST`, `PATCH .../back` och `DELETE` samma dag. Varje skrivning loggas med `db.Log(...)`.
- Daglig gallring när appen startar och en gång per dygn, inget eget driftskript.
- Ny ruta `franvaro-idag` i `OVERVIEW_SECTIONS` och i `TeamLayout` så att teamsidan också kan visa den.
- `AbsenceViews.vue` räknar in Borta i dag i På plats för dagens datum.
- Tester: gruppering och ordning i en ny `utils/absenceToday.js`, behörigheter (utloggad, kollega, teamledare, chef), gallringen, att ingen orsak går att spara.

## Följdfrågor

Rekommenderat svar i fetstil.

1. **Vem ser vem som är borta?** **Alla inloggade i funktionen ser namnet** (som mejlet i dag), eller bara chefen och teamledaren.
2. **Vem anmäler?** **Personen själv, plus chefen, teamledaren, planerare och admin för någon annan**, eller bara chefen.
3. **Meddelande till teamet?** **Ja, frivilligt och utan orsak**, eller inget fritextfält alls (säkrast).
4. **Gallring.** **30 dagar**, eller längre.
5. **Ska teamledaren kvittera?** **Ja, både chefen och teamledaren får en rad i Att hantera**, eller bara chefen.
6. **Mejl.** Appen skickar inte mejl i dag. **Räcker det att det syns på startsidan**, eller behövs mejl senare (via adressen från SSO)?
