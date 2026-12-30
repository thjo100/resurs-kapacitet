# Arbetsdagar automatiskt och månadsfaktorn som semester (byggt i v1.47)

Status 2026-12-30: **byggt i v1.47.** Thomas valde att appen räknar arbetsdagarna. Skisser och skärmdumpar i projektmappen `manadsfaktorer/`. Koden: `CapacityCalculator.WorkdayFactor` och `ForYear`/`AbsenceHours`, `AppSettings.AutoWorkdays` (migrering `AutoWorkdays`, bara en ny kolumn), `frontend/src/utils/holidays.js` (`workdayFactor`), `utils/monthFactors.js` (förslaget och timmarna), `components/AutoWorkdaysDialog.vue`, `views/AdminView.vue`, verktygstipset i `components/ResourceBlock.vue`. Tester: `WorkdayTests.cs` och `utils/monthFactors.test.js`. JSON-exporten tar med `autoWorkdays`.

## Hur det fungerar i dag (koden)

- Månadsfaktorerna sparas **en gång för alla år** (`AppSettings.MonthFactors`, 12 värden, 0–2). Fyller man i dem för 2027 gäller de även 2026 och 2028.
- Kapacitet = (egen kapacitet ?? standard) × sysselsättning × tak × faktor (`CapacityCalculator.ForYear`). Röda dagar finns inte med alls, bara indirekt om man själv sänker faktorn. Standard 168 h × 90 % = 151 h varje månad, oavsett om månaden har 19 eller 23 arbetsdagar.
- Klämdagar och frånvaro är en andel av månadens arbetsdagar *efter* röda dagar (`WorkCalendar.DayFactor`). Appen tar det lägsta av faktorn och de kända dagarna.

## Varför en enkel knapp som fyller i faktorn inte räcker

Om faktorn börjar innehålla röda dagar (januari 2027 = 19/21,1 = 0,90) blir regeln "det lägsta vinner" fel: min(0,90, klämdag 0,974) = 0,90, och trettondagsaftonen försvinner. Dessutom skulle 2027 års värden skriva över alla andra år.

## Förslaget

- Appen räknar arbetsdagsfaktorn själv per år och månad: arbetsdagar / årets snitt (2027: 253/12 = 21,1). Den multipliceras in och sparas aldrig, så inget behöver göras vid årsskiftet. Årets totala timmar blir nästan desamma (2027: 1 555 → 1 560 h för heltid), de fördelas efter dagarna.
- Månadsfaktorn byter namn till **Semester och ledighet** och betyder bara det. Samma varje år.
- Kapacitet = full × sysselsättning × tak × arbetsdagsfaktor × min(semester, kända dagar × frånvaro). Klämdagar och frånvaro räknas fortfarande mot arbetsdagarna efter röda dagar, så inget dras av två gånger och inget glöms.
- Av från början (ny bool i AppSettings, bakåtkompatibel migrering). Admin slår på via **Visa förslag**, som visar före/efter per månad. Förslaget behåller dina värden, utom månader där du redan sänkt och som har färre dagar än snittet (2027: bara januari, 0,85 → 0,95).
- Samma räkning i frånvaroraden (`CapacityCalculator.AbsenceHours`), i frontendens timvisning i Inställningar och i verktygstipset på Planering.

## Beslut

1. Modell: appen räknar arbetsdagarna (Thomas, 2026-12-30).
2. Snittet: årets eget snitt, så att årets summa alltid är 12 × standard (rekommenderat, byggt så).
3. Stänga av: kryssrutan Räkna arbetsdagarna automatiskt i Inställningar. Värdena lämnas som de är.
