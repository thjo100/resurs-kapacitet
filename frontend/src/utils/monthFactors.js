// Arbetsdagar automatiskt (v1.47): förslaget när admin slår på det, och timmarna per månad i Admin › Inställningar.
// Samma räkning som CapacityCalculator.ForYear. Se docs/plan-arbetsdagar.md.
import { workdayFactor } from './holidays.js'

const round05 = (v) => Math.round(v * 20) / 20

/**
 * Förslaget för semester och ledighet när arbetsdagarna börjar räknas automatiskt. En månad där faktorn redan är under 1
 * och som har färre arbetsdagar än snittet räknade troligen med de röda dagarna, så den räknas om (faktorn delad med
 * arbetsdagsfaktorn, avrundad till 0,05, högst 1). Övriga värden behålls. Januari 2027: 0,85 / 0,90 → 0,95.
 */
export function suggestVacation(factors, year) {
  return Array.from({ length: 12 }, (_, i) => {
    const f = Number(factors?.[i] ?? 1)
    const wf = workdayFactor(year, i + 1)
    return f < 1 && wf < 0.99 ? Math.min(1, round05(f / wf)) : f
  })
}

/** Månaderna som förslaget ändrar (0–11). */
export const changedMonths = (before, after) =>
  after.map((v, i) => (Number(before?.[i] ?? 1) !== v ? i : -1)).filter((i) => i >= 0)

/**
 * Timmar per månad för en heltid: base (standard × tak) × arbetsdagsfaktorn (bara med auto) × det lägsta av
 * månadsfaktorn och de kända dagarna (dagfaktorn för klämdagar och förkortade dagar).
 */
export function monthHours(base, factors, year, auto, days = []) {
  return Array.from({ length: 12 }, (_, i) => {
    let f = Number(factors?.[i] ?? 1) || 0
    const known = days?.[i] ?? 1
    if (known < 1) f = Math.min(f, Math.max(0, known))
    return Math.round(base * (auto ? workdayFactor(year, i + 1) : 1) * f)
  })
}

/** Talet med komma och högst två decimaler, t.ex. 0,95. */
export const factorText = (v) => String(Math.round(Number(v) * 100) / 100).replace('.', ',')
