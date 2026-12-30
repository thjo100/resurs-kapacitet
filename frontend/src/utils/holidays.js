// Svenska helgdagar och arbetsdagar (v1.32), samma regler som Services/Holidays.cs, och avvikande arbetsdagar (v1.35). Midsommarafton, julafton och
// nyårsafton räknas som lediga dagar. Datum hanteras som text 'YYYY-MM-DD' för att slippa tidszoner.

const cache = new Map()

/** Datum som text 'YYYY-MM-DD'. */
export const iso = (d) =>
  `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`

/** Text 'YYYY-MM-DD' som lokalt datum klockan 12, så att sommartid inte flyttar dagen. */
export const parseIso = (s) => {
  const [y, m, d] = String(s).split('-').map(Number)
  return new Date(y, m - 1, d, 12)
}

export function addDays(s, n) {
  const d = parseIso(s)
  d.setDate(d.getDate() + n)
  return iso(d)
}

/** Påskdagen (gregoriansk). */
export function easter(year) {
  const a = year % 19
  const b = Math.floor(year / 100)
  const c = year % 100
  const d = Math.floor(b / 4)
  const e = b % 4
  const f = Math.floor((b + 8) / 25)
  const g = Math.floor((b - f + 1) / 3)
  const h = (19 * a + b - d - g + 15) % 30
  const i = Math.floor(c / 4)
  const k = c % 4
  const l = (32 + 2 * e + 2 * i - h - k) % 7
  const m = Math.floor((a + 11 * h + 22 * l) / 451)
  const month = Math.floor((h + l - 7 * m + 114) / 31)
  const day = ((h + l - 7 * m + 114) % 31) + 1
  return iso(new Date(year, month - 1, day, 12))
}

/** Årets helgdagar och lediga aftnar: Map 'YYYY-MM-DD' → namn. */
export function holidays(year) {
  if (cache.has(year)) return cache.get(year)
  const e = easter(year)
  const first = (month, day, weekday) => {
    const d = new Date(year, month - 1, day, 12)
    while (d.getDay() !== weekday) d.setDate(d.getDate() + 1)
    return iso(d)
  }
  const midsummerEve = first(6, 19, 5)
  const list = new Map([
    [`${year}-01-01`, 'Nyårsdagen'],
    [`${year}-01-06`, 'Trettondedag jul'],
    [addDays(e, -2), 'Långfredagen'],
    [e, 'Påskdagen'],
    [addDays(e, 1), 'Annandag påsk'],
    [`${year}-05-01`, 'Första maj'],
    [addDays(e, 39), 'Kristi himmelsfärds dag'],
    [`${year}-06-06`, 'Sveriges nationaldag'],
    [midsummerEve, 'Midsommarafton'],
    [addDays(midsummerEve, 1), 'Midsommardagen'],
    [first(10, 31, 6), 'Alla helgons dag'],
    [`${year}-12-24`, 'Julafton'],
    [`${year}-12-25`, 'Juldagen'],
    [`${year}-12-26`, 'Annandag jul'],
    [`${year}-12-31`, 'Nyårsafton'],
  ])
  cache.set(year, list)
  return list
}

export const holidayName = (s) => holidays(Number(String(s).slice(0, 4))).get(s) ?? null
export const isWeekend = (s) => [0, 6].includes(parseIso(s).getDay())
/** Mån–fre som inte är helgdag, utan hänsyn till avvikande arbetsdagar. */
export const isPlainWorkday = (s) => !isWeekend(s) && !holidayName(s)

// ---------- Avvikande arbetsdagar (v1.35), samma som Services/WorkCalendar.cs ----------
// Klämdagar (0 h) och förkortade arbetsdagar som admin lägger in under Admin › Inställningar. Listan hämtas en gång
// när appen startar (store.loadWorkdays) och gäller hela organisationen.

const calendar = { normalHours: 8, days: new Map() }

/** Sätter listan: { normalHours, days: [{ date, hours, name }] }. */
export function setWorkdayExceptions({ normalHours = 8, days: list = [] } = {}) {
  calendar.normalHours = Math.min(24, Math.max(1, Number(normalHours) || 8))
  calendar.days = new Map(list.map((d) => [d.date, d]))
}
export const normalHours = () => calendar.normalHours

/** Den avvikande dagen ({ date, hours, name }) om dagen är en arbetsdag med avvikelse, annars null. */
export const workdayException = (s) => (isPlainWorkday(s) ? (calendar.days.get(s) ?? null) : null)
export const isBridgeDay = (s) => (workdayException(s)?.hours ?? 1) <= 0
/** En förkortad dag: { date, hours, name } eller null. */
export const shortenedDay = (s) => {
  const e = workdayException(s)
  return e && e.hours > 0 ? e : null
}
/** Mån–fre som inte är helgdag eller klämdag. */
export const isWorkday = (s) => isPlainWorkday(s) && !isBridgeDay(s)
/** Namnet på en ledig dag: helgdagen eller klämdagen. */
export const offDayName = (s) => holidayName(s) ?? (isBridgeDay(s) ? workdayException(s).name : null)

/** Hur mycket dagen väger: 0 ledig, timmar / normal arbetsdag för förkortad dag, annars 1. */
export function dayWeight(s) {
  if (!isWorkday(s)) return 0
  const e = workdayException(s)
  return e ? Math.min(1, e.hours / calendar.normalHours) : 1
}

const monthDays = (year, month) => {
  const out = []
  for (let d = `${year}-${String(month).padStart(2, '0')}-01`; Number(d.slice(5, 7)) === month; d = addDays(d, 1)) out.push(d)
  return out
}

/** Andelen av månadens normala timmar som återstår efter de avvikande dagarna (month = 1–12). */
export function dayFactor(year, month) {
  const list = monthDays(year, month)
  const plain = list.filter(isPlainWorkday).length
  return plain === 0 ? 1 : list.reduce((n, d) => n + dayWeight(d), 0) / plain
}
export const dayFactors = (year) => Array.from({ length: 12 }, (_, i) => dayFactor(year, i + 1))

/** Mån–fre som inte är helgdag i månaden (month = 1–12), utan avvikande dagar. */
export const plainWorkdaysInMonth = (year, month) => monthDays(year, month).filter(isPlainWorkday).length

/**
 * Arbetsdagar automatiskt (v1.47), som CapacityCalculator.WorkdayFactor: månadens arbetsdagar delat med årets snitt per
 * månad (januari 2027 = 19 / 21,08 ≈ 0,90). Summan över året blir 12, så årets timmar ändras inte, bara fördelningen.
 */
export function workdayFactor(year, month) {
  let total = 0
  for (let m = 1; m <= 12; m++) total += plainWorkdaysInMonth(year, m)
  return total === 0 ? 1 : (plainWorkdaysInMonth(year, month) * 12) / total
}
export const workdayFactors = (year) => Array.from({ length: 12 }, (_, i) => workdayFactor(year, i + 1))
/** Årets arbetsdagar delat med 12, t.ex. 21,08 för 2027. */
export function averageWorkdays(year) {
  let total = 0
  for (let m = 1; m <= 12; m++) total += plainWorkdaysInMonth(year, m)
  return total / 12
}

/** Årets avvikande dagar som infaller på en arbetsdag, sorterade. */
export const exceptionsInYear = (year) =>
  [...calendar.days.values()].filter((d) => d.date.startsWith(`${year}-`) && isPlainWorkday(d.date)).sort((a, b) => a.date.localeCompare(b.date))

/**
 * Förslag på avvikande dagar för ett år, samma som WorkCalendar.Suggest: klämdag = vardag mellan helgdag och helg,
 * förkortad (halv dag) = vardagen före en helgdag.
 */
export function suggestWorkdays(year, normal = calendar.normalHours) {
  const out = new Map()
  const hol = [...holidays(year).entries()].sort(([a], [b]) => a.localeCompare(b))
  const lower = (n) => (n.startsWith('Sveriges') || n.startsWith('Kristi') ? n : n[0].toLowerCase() + n.slice(1))
  for (const [date, name] of hol) {
    const wd = parseIso(date).getDay()
    const bridge = wd === 4 ? addDays(date, 1) : wd === 2 ? addDays(date, -1) : null
    if (bridge && bridge.startsWith(`${year}-`) && isPlainWorkday(bridge))
      out.set(bridge, { date: bridge, hours: 0, name: `Klämdag ${bridge > date ? 'efter' : 'före'} ${lower(name)}` })
  }
  const skip = ['Midsommarafton', 'Julafton', 'Nyårsafton', 'Midsommardagen', 'Juldagen', 'Annandag jul', 'Påskdagen', 'Annandag påsk']
  const labels = { 'Trettondedag jul': 'Trettondagsafton', Långfredagen: 'Skärtorsdagen', 'Första maj': 'Valborgsmässoafton', 'Alla helgons dag': 'Allhelgonaafton' }
  for (const [date, name] of hol) {
    if (skip.includes(name)) continue
    const before = addDays(date, -1)
    if (!before.startsWith(`${year}-`) || !isPlainWorkday(before) || out.has(before)) continue
    out.set(before, { date: before, hours: Math.max(1, Math.floor(normal / 2)), name: labels[name] ?? `Dagen före ${lower(name)}` })
  }
  return [...out.values()].sort((a, b) => a.date.localeCompare(b.date))
}

/** Alla datum från och med from till och med to. */
export function days(from, to) {
  const out = []
  for (let d = from; d <= to; d = addDays(d, 1)) out.push(d)
  return out
}

/** Arbetsdagar i en period, halvdagar räknas som 0,5. */
export function workdays(from, to, halfStart = false, halfEnd = false) {
  let n = 0
  for (const d of days(from, to)) {
    if (!isWorkday(d)) continue
    n += (d === from && halfStart) || (d === to && halfEnd) ? 0.5 : 1
  }
  return n
}

/** ISO-veckonummer. */
export function weekNumber(s) {
  const d = parseIso(s)
  d.setDate(d.getDate() + 3 - ((d.getDay() + 6) % 7))
  const jan4 = new Date(d.getFullYear(), 0, 4, 12)
  return 1 + Math.round(((d - jan4) / 86400000 - 3 + ((jan4.getDay() + 6) % 7)) / 7)
}

/** Måndagen i veckan. */
export const monday = (s) => addDays(s, -((parseIso(s).getDay() + 6) % 7))
