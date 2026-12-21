# Plan: klämdagar och förkortade arbetsdagar

Status 2026-12-21: **byggt i v1.35.** Samlingsnamnet är **Avvikande arbetsdagar** (Thomas). Kapaciteten: det lägsta av månadsfaktorn och de kända dagarna, med gul signal (Thomas). Övriga följdfrågor byggdes med de rekommenderade svaren. Koden: `Services/WorkCalendar.cs` (kalendern, dagfaktorn, förslagen), `Endpoints/WorkdayEndpoints.cs`, `CapacityCalculator.ForYear(dayFactors)`, `frontend/src/utils/holidays.js` (samma regler), `utils/workdays.js` (sammanställningen per månad), `components/WorkdaysSettings.vue`. Tester: `WorkdayTests.cs` och `utils/workdays.test.js`. Migreringen lägger bara till tabellen `WorkdayExceptions` och kolumnen `NormalWorkdayHours`.
Samlingsnamn: **Avvikande arbetsdagar** (beslutat).

## Önskemål (Thomas, 21 dec)

1. Admin lägger in årets klämdagar under Admin › Inställningar.
2. De ska synas på lämpliga ställen, bland annat under Frånvaro. En klämdag betyder att alla är lediga.
3. Förkortade arbetsdagar i samma vy, på timnivå: normalt 8 h, förkortad 4 h → man jobbar 4 h.
4. Varje år ser olika ut, så det är manuellt arbete varje år.
5. Ett samlingsnamn för klämdag och förkortad arbetsdag.

## Hur appen fungerar i dag (spaning i koden)

| Del | I dag | Fil |
|---|---|---|
| Helgdagar | Räknas fram per år (påsk, midsommar m.m.). Midsommar-, jul- och nyårsafton räknas som lediga. Ingen tabell, inget att ställa in. | `Services/Holidays.cs`, `frontend/src/utils/holidays.js` |
| Arbetsdagar | `IsWorkday` = mån–fre och inte helgdag. Används för frånvarons arbetsdagar, andelen per månad och På plats. | samma |
| Frånvaro-kalendern | Helger och helgdagar grå, namnet i verktygstipset. Raden På plats hoppar över dem. | `components/AbsenceCalendar.vue`, `utils/absence.js` |
| Kapacitet på Planering | Räknas **inte** från arbetsdagar: standardkapacitet × sysselsättning × tak × månadsfaktor. Helgdagarna finns alltså bara med indirekt via månadsfaktorn (t.ex. 0,85 i december). Godkänd frånvaro drar av sin andel av månadens arbetsdagar, men max ner till månadsfaktorn. | `Services/CapacityCalculator.cs` |
| Inställningar | Admin › Inställningar: organisation, standardkapacitet, tak, månadsfaktorer, trösklar. Frånvarons gräns för godkännande ligger under Frånvaro › Inställningar. | `views/AdminView.vue` |

Slutsats: klämdagar passar rakt in i `IsWorkday` (allt som räknar arbetsdagar följer med automatiskt). Förkortade dagar är nya: inget i appen räknar timmar per dag i dag.

## Förslag

### Data

Ny tabell **WorkdayException** (bara tillägg i migreringen):

| Fält | Betyder |
|---|---|
| Datum | En vardag. |
| Timmar | Arbetade timmar för heltid. **0 = klämdag**, 1–7 = förkortad arbetsdag. Heltal. |
| Benämning | Fritext, t.ex. "Klämdag efter Kristi himmelsfärd", "Trettondagsafton". |

Normal arbetsdag = 8 h (ny inställning, standard 8). Deltid räknas i proportion: 50 % på en 4 h-dag = 2 h.
Gäller hela organisationen. (Per team kan komma senare om det behövs.)

### Admin › Inställningar

Nytt kort **Avvikande arbetsdagar** med årsväljare. En rad per dag: datum, Klämdag / Förkortad, timmar, benämning. Lägg till, ändra, ta bort. Ändringarna skrivs i ändringsloggen.

Knappen **Föreslå för {år}** fyller i vanliga kandidater som admin sedan behåller eller tar bort (inget sparas förrän admin sparar):

- Klämdag: en vardag mellan en helgdag och helgen (t.ex. fredagen efter Kristi himmelsfärd, måndag före en helgdag på tisdag).
- Förkortad: dag före helgdag som är vardag (trettondagsafton, skärtorsdag, valborgsmässoafton, dagen före Kristi himmelsfärd, dagen före nationaldagen, dagen före alla helgons dag).

Exempel 2027 (förslaget, inte facit): klämdag **fre 7 maj**; förkortade **5 jan, 25 mars, 30 april, 5 maj, 5 nov**. Avtalen skiljer sig, därför är det bara ett förslag.

### Där det syns

| Ställe | Klämdag | Förkortad dag |
|---|---|---|
| Frånvaro (vecka, månad, år) | Grå som helgdag, benämningen i verktygstipset | Liten markering "4 h" i kolumnhuvudet, verktygstips |
| Frånvarovyer på Översikt (t.ex. Julledigt) | Samma som ovan | Samma |
| Raden På plats | Räknas inte (ingen ska vara på plats) | Räknas som vanlig dag |
| Planera frånvaro (dialogen) | Räknas inte som arbetsdag, alltså tar en semester över Kristi himmelsfärd en dag mindre. Dialogen skriver "Klämdagen 7 maj ingår inte". | Räknas som en arbetsdag i antalet dagar, men kapaciteten minskar bara med 4 h |
| Planering, kapacitet | Minskar månadens kapacitet (se följdfråga 2) | Minskar med de förlorade timmarna |
| Planering, verktygstips | "Maj: 1 klämdag, 1 förkortad dag (−12 h)" | samma |
| Kom igång, lathund, release notes | Ny rad | |

### Kapaciteten (beslutat 21 dec: ja, men aldrig dubbelt)

Thomas: "Appen behöver säkerställa så man inte drar ner på två ställen, dvs om man dragit ner redan månadsfaktorn. Någon signal behöver highlightas till användaren om man kan misstänka man dragit ner på två ställen."

**Regeln: det lägsta vinner.** Samma princip som frånvaron redan har sedan v1.33. Månadsfaktorn är ett antagande, avvikande dagar och personens frånvaro är kända fakta. Appen använder det lägsta av:

- månadsfaktorn, och
- dagfaktorn × andelen på plats, där dagfaktorn = månadens timmar efter avvikande dagar / månadens timmar utan dem.

Maj 2027: 20 arbetsdagar × 8 = 160 h, minus 8 h klämdag och 4 h förkortad = 148 h → dagfaktor 0,925. Med månadsfaktor 1,0 blir det 0,925. Med månadsfaktor 0,9 blir det 0,9, så klämdagen dras inte av en gång till.

**Signalen.**

- Admin › Inställningar, månadsfaktorerna: under varje månad visas dagfaktorn ("Avvikande dagar −7,5 %"). Om en månad både har en månadsfaktor under 1 och avvikande dagar får rutan en gul markering: "Juni: månadsfaktor 0,90 och 1 klämdag. Appen räknar bara det lägsta (0,90). Räknade månadsfaktorn redan med klämdagen behöver du inget göra, annars sänk den."
- Kortet Avvikande arbetsdagar: när admin lägger till en dag i en sådan månad visas samma text direkt vid raden.
- Planering, verktygstipset i cellen: vilken faktor som gäller och varför, t.ex. "Maj: 148 h efter klämdag och förkortad dag (0,925). Månadsfaktorn 1,0 används inte."
- Det går fortfarande att skriva en manuell kapacitetsavvikelse, som går före allt, som idag.

## Samlingsnamn

| Förslag | Kommentar |
|---|---|
| **Avvikande arbetsdagar** (rekommenderas) | Täcker både 0 h och 4 h, neutralt. |
| Klämdagar och kortdagar | Tydligt men två ord, inget samlingsnamn. |
| Särskilda dagar | Kort men vagt. |
| Lokala lediga dagar | Passar klämdag, sämre för förkortad dag. |

## Följdfrågor (rekommenderat svar först)

1. **Samlingsnamn.** Beslutat: Avvikande arbetsdagar.
2. **Kapacitet.** Beslutat: ja, det lägsta av månadsfaktorn och de kända dagarna, med gul signal när båda drar ner samma månad (se Kapaciteten).
3. **Förslagsknappen.** Vill du ha Föreslå för året, eller bara skriva in dagarna? Rekommenderat: ja.
4. **Normal arbetsdag.** 8 h för alla, eller räkna fram ur standardkapaciteten (160 h / 20 dagar)? Rekommenderat: egen inställning, 8 h.
5. **Någon som jobbar klämdagen?** Ska en person kunna markera att hen jobbar och tar ledigt en annan dag? Rekommenderat: inte nu, det löses med vanlig frånvaro.

## Release

v1.35: tabell + migrering (bara tillägg), endpoints (läs öppen, skriv Admin, `db.Log`), kortet i Inställningar, `Holidays`/`holidays.js` läser de avvikande dagarna, kapaciteten, kalendern, tester i backend och frontend, ReleaseNotes, Kom igång och lathunden.

Källor: [Uppsala universitet: Röda dagar och klämdagar 2027](https://www.uu.se/medarbetare/anstallning/anstallningsvillkor/arbetstid/roda-dagar-och-klamdagar/roda-dagar-och-klamdagar-2027), [Högskolan Dalarna: Holidays and the Klämdag](https://www.du.se/en/medarbetarwebb/employee-information/working-hours-and-absence/arbetstid/holidays-and-the-klamdag/), [EFN: Röda dagar 2027](https://efn.se/roda-dagar-2027)
