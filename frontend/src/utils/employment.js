// Sysselsättning i perioder (v1.15). Samma regel som Services/Employment.cs och Services/CapacityCalculator.cs.
//
// Resursens ordinarie grad (employmentPercent) gäller utanför perioderna. En period har startDate, endDate (null =
// tills vidare), percent och en valfri note. En månads grad är medelvärdet över månadens vardagar (måndag–fredag), så
// en period kan börja och sluta mitt i en månad. Dagar utanför anställningen räknas som 0 %.
// Datum är text, ÅÅÅÅ-MM-DD, och kan därför jämföras direkt. Rena funktioner – testas med vitest.

import { todayIso } from './lifecycle.js'
import { dayFactors, workdayFactor } from './holidays.js'

export const NOTE_MAX = 100
export const MAX_PERIODS = 20

const pad = (n) => String(n).padStart(2, '0')
const isoUtc = (d) => `${d.getUTCFullYear()}-${pad(d.getUTCMonth() + 1)}-${pad(d.getUTCDate())}`

/** Dagen efter, som ÅÅÅÅ-MM-DD. */
export function nextDay(iso) {
  const [y, m, d] = iso.split('-').map(Number)
  return isoUtc(new Date(Date.UTC(y, m - 1, d + 1)))
}

/** Dagen före, som ÅÅÅÅ-MM-DD. */
export function previousDay(iso) {
  const [y, m, d] = iso.split('-').map(Number)
  return isoUtc(new Date(Date.UTC(y, m - 1, d - 1)))
}

/** Månadens vardagar (måndag–fredag) som ÅÅÅÅ-MM-DD. month = 1–12. */
export function weekdays(year, month) {
  const out = []
  for (let d = new Date(Date.UTC(year, month - 1, 1)); d.getUTCMonth() === month - 1; d.setUTCDate(d.getUTCDate() + 1)) {
    const wd = d.getUTCDay()
    if (wd !== 0 && wd !== 6) out.push(isoUtc(d))
  }
  return out
}

const covers = (p, day) => p.startDate <= day && (!p.endDate || day <= p.endDate)
const employedOn = (r, day) => (!r.startDate || r.startDate <= day) && (!r.endDate || day <= r.endDate)

/** Graden som gäller en viss dag: periodens, annars den ordinarie. */
export function percentOn(ordinary, periods, day) {
  return (periods ?? []).find((p) => covers(p, day))?.percent ?? ordinary
}

/** Om resursen är anställd någon vardag i månaden (month = 1–12). */
export const isEmployedInMonth = (r, year, month) => weekdays(year, month).some((d) => employedOn(r, d))

/**
 * Andelen (0–1) av en heltidsmånad: medelvärdet av graden över månadens vardagar, där dagar utanför anställningen
 * räknas som 0. r = { employmentPercent, startDate, endDate }.
 */
export function monthFactor(r, periods, year, month) {
  const days = weekdays(year, month)
  let sum = 0
  for (const d of days) if (employedOn(r, d)) sum += percentOn(r.employmentPercent, periods, d)
  return days.length ? sum / (days.length * 100) : 0
}

/** Graden per månad (12 tal, avrundade), utan hänsyn till anställningens start och slut. */
export function monthPercents(ordinary, periods, year) {
  return Array.from({ length: 12 }, (_, i) => {
    const days = weekdays(year, i + 1)
    let sum = 0
    for (const d of days) sum += percentOn(ordinary, periods, d)
    return Math.round(sum / days.length)
  })
}

/**
 * Planeringsbar kapacitet per månad, som CapacityCalculator.ForYear. absences = [{ month (1–12), hours }] för året;
 * en avvikelse ersätter det beräknade värdet en månad då resursen är anställd. planned = resursens planerade frånvaro
 * (v1.32, [{ month, share }]): det lägsta av månadsfaktorn och andelen på plats används, som på servern.
 * days = avvikande arbetsdagar per månad (v1.35, 12 faktorer). Kända dagar och frånvaro multipliceras, och det lägsta
 * av det och månadsfaktorn används, så att inget dras av två gånger. Med settings.autoWorkdays (v1.47) multipliceras
 * arbetsdagsfaktorn in, och månadsfaktorn betyder bara semester och ledighet.
 */
export function capacityForYear(r, periods, settings, year, absences = [], planned = [], days = dayFactors(year)) {
  const full = r.capacityPerMonth ?? settings.standardCapacity
  const ceiling = settings.planningCeilingPercent / 100
  return Array.from({ length: 12 }, (_, i) => {
    const m = i + 1
    if (!isEmployedInMonth(r, year, m)) return 0
    const a = (absences ?? []).find((x) => x.month === m)
    if (a) return a.hours
    let factor = settings.monthFactors?.[i] ?? 1
    const share = (planned ?? []).find((x) => x.month === m)?.share ?? 0
    let known = days?.[i] ?? 1
    if (share > 0) known *= Math.max(0, 1 - share)
    if (known < 1) factor = Math.min(factor, Math.max(0, known))
    const workdays = settings.autoWorkdays ? workdayFactor(year, m) : 1
    return Math.round(full * monthFactor(r, periods, year, m) * ceiling * workdays * factor)
  })
}

/** Perioder som gäller någon dag i månaden (month = 1–12). */
export function periodsInMonth(periods, year, month) {
  const first = `${year}-${pad(month)}-01`
  const last = `${year}-${pad(month)}-31`
  return (periods ?? []).filter((p) => p.startDate <= last && (!p.endDate || p.endDate >= first))
}

/**
 * Om månadens grad skiljer sig från den ordinarie: texten för verktygstipset i planeringen, annars null.
 * T.ex. "Sysselsättning 50 % i mars (ordinarie 100 %)\n50 % 1 mars 2027 – tills vidare (Föräldraledighet)".
 * month = 1–12.
 */
export function monthEmploymentNote(ordinary, periods, year, month, monthName = '') {
  const percent = monthPercents(ordinary, periods, year)[month - 1]
  if (percent === ordinary) return null
  const head = `Sysselsättning ${percent} %${monthName ? ` i ${monthName}` : ''} (ordinarie ${ordinary} %)`
  const lines = periodsInMonth(periods, year, month).map((p) => periodText(p) + (p.note ? ` (${p.note})` : ''))
  return [head, ...lines].join('\n')
}

/** Graden som gäller i dag. */
export const currentPercent = (ordinary, periods, today = todayIso()) => percentOn(ordinary, periods, today)

/** Nästa ändring av graden efter i dag: { date, percent }, eller null. */
export function nextChange(ordinary, periods, today = todayIso()) {
  const now = percentOn(ordinary, periods, today)
  const dates = new Set()
  for (const p of periods ?? []) {
    if (p.startDate > today) dates.add(p.startDate)
    if (p.endDate && p.endDate >= today) dates.add(nextDay(p.endDate))
  }
  // Graden är densamma mellan två datum i listan, så den första som skiljer sig är nästa ändring.
  for (const date of [...dates].sort()) {
    const percent = percentOn(ordinary, periods, date)
    if (percent !== now) return { date, percent }
  }
  return null
}

/** Om graden varierar under året: { min, max } av månadernas grad. */
export function yearRange(ordinary, periods, year) {
  const all = monthPercents(ordinary, periods, year)
  return { min: Math.min(...all), max: Math.max(...all) }
}

const DF = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
/** T.ex. "15 mars 2027". */
export const dateText = (iso) => (iso ? DF.format(new Date(`${iso}T00:00:00Z`)) : '')

/** T.ex. "75 % 15 mars 2027 – tills vidare". */
export const periodText = (p) => `${p.percent} % ${dateText(p.startDate)} – ${p.endDate ? dateText(p.endDate) : 'tills vidare'}`

/** Rensar perioder från ett formulär: tomma fält blir null, graden ett tal, sorterat på från-datum. */
export function cleanPeriods(periods) {
  return (periods ?? [])
    .map((p) => ({
      startDate: p.startDate || null,
      endDate: p.endDate || null,
      percent: p.percent === '' || p.percent === null || p.percent === undefined ? null : Number(p.percent),
      note: String(p.note ?? '').trim().replace(/\s+/g, ' ') || null,
    }))
    .sort((a, b) => String(a.startDate ?? '').localeCompare(String(b.startDate ?? '')))
}

/** Samma kontroller som backend. Returnerar ett felmeddelande eller null. */
export function validatePeriods(periods) {
  const list = cleanPeriods(periods)
  if (list.length > MAX_PERIODS) return `Högst ${MAX_PERIODS} perioder.`
  for (const p of list) {
    if (!p.startDate) return 'Varje period måste ha ett från-datum.'
    if (p.percent === null || !Number.isInteger(p.percent)) return 'Varje period måste ha en sysselsättningsgrad i hela procent.'
    if (p.percent < 0 || p.percent > 100) return 'Sysselsättningsgraden måste vara 0–100 %.'
    if (p.endDate && p.endDate < p.startDate) return `Perioden som börjar ${dateText(p.startDate)} slutar före den börjar.`
    if (p.note && p.note.length > NOTE_MAX) return `Anteckningen får vara högst ${NOTE_MAX} tecken.`
  }
  for (let i = 1; i < list.length; i++) {
    const prev = list[i - 1]
    if (!prev.endDate || prev.endDate >= list[i].startDate) return `Perioderna ${periodText(prev)} och ${periodText(list[i])} överlappar.`
  }
  return null
}
