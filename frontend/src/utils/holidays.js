// Svenska helgdagar och arbetsdagar (v1.32), samma regler som Services/Holidays.cs. Midsommarafton, julafton och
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
export const isWorkday = (s) => !isWeekend(s) && !holidayName(s)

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
