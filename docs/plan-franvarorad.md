# Frånvaroraden på Planering (v1.46)

Status 2026-12-30: **byggt i v1.46**. Thomas valde alternativ A (upplysningsrad) efter skisserna i projektmappen
`franvaro/skisser-planeringsrad/`. Skärmdumpar från appen: `franvaro/v1.46/`.

## Vad

En person med godkänd (eller väntande) frånvaro under året får en låst rad **Frånvaro** under sina uppdrag på Planering,
med timmar per månad. Raden kommer från Frånvaro och ändras där; den går inte att skriva i.

## Beslut

| Fråga | Beslut |
|---|---|
| Räknas raden i beläggningen? | **Nej (A).** Kapaciteten är redan nedräknad med godkänd frånvaro (`CapacityCalculator`), så raden är upplysning. Alternativ B (frånvaro som bokad tid mot full kapacitet) valdes bort, eftersom det ändrar beläggningen i hela appen. |
| Vilka timmar visas? | Frånvarons planeringsbara timmar: andelen av månadens arbetstid × kapacitet × sysselsättning × planeringstak, utan månadsfaktorn (`CapacityCalculator.AbsenceHours`). Alltså hur länge personen är borta. |
| Hur går det ihop med kapaciteten? | `Deducted` = kapaciteten utan frånvaro − kapaciteten med. Det kan vara mindre än timmarna när månadsfaktorn redan räknar med ledighet (juli) eller när en manuell kapacitet gäller. Detaljrutan förklarar det. Inget dras av två gånger. |
| Kapacitetsraden | Heter *Kapacitet efter frånvaro* när frånvaroraden syns. Månader med avdrag är lila. |
| Väntande frånvaro | Randig, inom parentes, räknas inte av. Bara för dem som får se detaljerna. |
| Vem ser vad | Typen och väntande frånvaro följer `Absences.DetailResourceIdsAsync` (personen, teamledaren, chefen, planerare och admin). Andra inloggade får bara godkänd frånvaro som *Ledig*, servern skickar inte ut mer. Utloggade får ingen frånvaro alls (som tidigare). |
| Planera om | Inte från detaljrutan i den här versionen, eftersom Planering inte har frånvarons id. Finns kvar från notisen och Frånvaro. |

## Koden

- Servern: `Services/Absences.cs` (`PlannedForYearAsync` med `detailsFor`, `PlannedMonthDto.Hours/PendingHours/Deducted/Kinds`, `SharesAsync(pending: true)`), `Services/PlanningService.cs` (`WithHours`), `Services/CapacityCalculator.cs` (`AbsenceHours`).
- Gränssnittet: `components/ResourceBlock.vue` (raden och detaljrutan), `utils/absenceRow.js`.
- Tester: `AbsenceTests.Franvaroraden_far_timmar_och_bara_behoriga_ser_typen_och_vantande`, `HolidayTests.Franvarotimmar_raknas_utan_manadsfaktorn`, `frontend/src/utils/absenceRow.test.js`.
