// Avvikande arbetsdagar (v1.35): sammanställning per månad för Admin › Inställningar, samma som WorkCalendar.Months.
import { isPlainWorkday } from './holidays.js'

const daysIn = (year, month) => new Date(year, month, 0).getDate()
const plainWorkdays = (year, month) => {
  let n = 0
  for (let d = 1; d <= daysIn(year, month); d++)
    if (isPlainWorkday(`${year}-${String(month).padStart(2, '0')}-${String(d).padStart(2, '0')}`)) n++
  return n
}

/**
 * Månaderna med avvikande dagar. days = [{ date, hours, name }] (hours 0 = klämdag). factor = månadens timmar efter
 * dagarna / timmarna utan dem. overlap = månadsfaktorn är också under 1, så att samma ledighet kan vara inräknad två
 * gånger (appen använder då det lägsta).
 */
export function monthSummary(days, year, normal = 8, monthFactors = []) {
  const out = []
  for (let m = 1; m <= 12; m++) {
    const list = days.filter((d) => d.date?.startsWith(`${year}-${String(m).padStart(2, '0')}-`) && isPlainWorkday(d.date))
    if (!list.length) continue
    const bridges = list.filter((d) => d.hours <= 0).length
    const shortened = list.length - bridges
    const lost = list.reduce((n, d) => n + Math.max(0, normal - Math.min(d.hours, normal)), 0)
    const total = plainWorkdays(year, m) * normal
    const factor = total ? (total - lost) / total : 1
    const parts = []
    if (bridges) parts.push(bridges === 1 ? '1 klämdag' : `${bridges} klämdagar`)
    if (shortened) parts.push(shortened === 1 ? '1 förkortad dag' : `${shortened} förkortade dagar`)
    out.push({ month: m, bridges, shortened, lost, normal: total, factor, overlap: (monthFactors[m - 1] ?? 1) < 1 && factor < 1, text: parts.join(', ') })
  }
  return out
}
