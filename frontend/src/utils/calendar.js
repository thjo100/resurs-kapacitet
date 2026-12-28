// Kalendern (v1.43): annan ort eller tjänsteresa, och händelser för gruppen. Hjälpfunktioner för veckan, månaden och
// listan. Samma periodtext som Services/Calendar.cs (PeriodText). Se docs/plan-kalender.md.
import { addDays, monday, parseIso } from './holidays.js'

export const MONTHS_LONG = ['januari', 'februari', 'mars', 'april', 'maj', 'juni', 'juli', 'augusti', 'september', 'oktober', 'november', 'december']
export const WEEKDAYS_SHORT = ['Mån', 'Tis', 'Ons', 'Tor', 'Fre', 'Lör', 'Sön']

export const KINDS = [
  { id: 'location', label: 'Annan ort / tjänsteresa' },
  { id: 'event', label: 'Händelse för gruppen' },
]

/** Veckodagens index, måndag = 0. */
export const weekdayIndex = (s) => (parseIso(s).getDay() + 6) % 7

/** Dagarna i veckan från måndagen: fem (mån–fre) eller sju. */
export const weekDays = (s, count = 5) => Array.from({ length: count }, (_, i) => addDays(monday(s), i))

/** Gäller posten dagen? */
export const covers = (item, day) => item.startDate <= day && item.endDate >= day

/** Månadens veckor (måndag till söndag), med dagarna före och efter månaden. */
export function monthWeeks(year, month) {
  const first = `${year}-${String(month).padStart(2, '0')}-01`
  const last = addDays(month === 12 ? `${year + 1}-01-01` : `${year}-${String(month + 1).padStart(2, '0')}-01`, -1)
  const weeks = []
  for (let d = monday(first); d <= last; d = addDays(d, 7)) weeks.push(Array.from({ length: 7 }, (_, i) => addDays(d, i)))
  return weeks
}

const dayMonth = (s) => {
  const d = parseIso(s)
  return `${d.getDate()} ${MONTHS_LONG[d.getMonth()]}`
}

/**
 * "11–12 januari 2027", "30 januari–2 februari 2027" eller "13 januari 2027". Året utelämnas när det är samma som
 * currentYear (om det ges).
 */
export function periodText(start, end, currentYear = null) {
  const a = parseIso(start)
  const b = parseIso(end)
  const year = (y) => (currentYear === y ? '' : ` ${y}`)
  if (start === end) return `${dayMonth(start)}${year(a.getFullYear())}`
  if (a.getFullYear() !== b.getFullYear()) return `${dayMonth(start)} ${a.getFullYear()}–${dayMonth(end)} ${b.getFullYear()}`
  if (a.getMonth() === b.getMonth()) return `${a.getDate()}–${dayMonth(end)}${year(b.getFullYear())}`
  return `${dayMonth(start)}–${dayMonth(end)}${year(b.getFullYear())}`
}

/** Annan ort för ett team (0 = alla). Händelser filtreras aldrig på team: de visas alltid för alla. */
export const locationsInTeam = (locations, teamId) => (teamId ? (locations ?? []).filter((l) => l.teamId === teamId) : (locations ?? []))

/** Posterna som gäller dagen, sorterade på namn eller rubrik. */
export function onDay(items, day, key = 'resourceName') {
  return (items ?? []).filter((x) => covers(x, day)).sort((a, b) => String(a[key]).localeCompare(String(b[key]), 'sv'))
}

/**
 * Händelserna i rader för veckovyn, så att en händelse över flera dagar blir ett block. Varje rad är en lista med
 * { event, start, span } där start är dagens index i days. Händelser som inte berör days kommer inte med.
 */
export function eventLanes(days, events) {
  if (!days.length) return []
  const first = days[0]
  const last = days[days.length - 1]
  const idx = (d) => {
    const i = days.indexOf(d)
    if (i >= 0) return i
    return d < first ? 0 : days.length - 1
  }
  const list = (events ?? [])
    .filter((e) => e.startDate <= last && e.endDate >= first)
    .map((e) => {
      // Första och sista dagen i days som händelsen täcker (helgen räknas inte när days är mån–fre).
      const inside = days.filter((d) => covers(e, d))
      if (!inside.length) return null
      const start = idx(inside[0])
      return { event: e, start, span: idx(inside[inside.length - 1]) - start + 1 }
    })
    .filter(Boolean)
    .sort((a, b) => a.start - b.start || b.span - a.span || a.event.title.localeCompare(b.event.title, 'sv'))
  const lanes = []
  for (const item of list) {
    const lane = lanes.find((l) => l.every((x) => x.start + x.span <= item.start || item.start + item.span <= x.start))
    if (lane) lane.push(item)
    else lanes.push([item])
  }
  return lanes
}

/** Kommande och pågående annan ort för en person, från och med today. */
export const upcomingFor = (locations, resourceId, today) =>
  (locations ?? []).filter((l) => l.resourceId === resourceId && l.endDate >= today).sort((a, b) => a.startDate.localeCompare(b.startDate))

/** Listvyn: dagar i ordning med det som gäller varje dag. Dagar utan något hoppas över. */
export function listDays(from, to, events, locations) {
  const out = []
  for (let d = from; d <= to; d = addDays(d, 1)) {
    const ev = onDay(events, d, 'title')
    const loc = onDay(locations, d)
    if (ev.length || loc.length) out.push({ day: d, events: ev, locations: loc })
  }
  return out
}

/** "Mån 11 jan". */
export function dayLabel(s) {
  const d = parseIso(s)
  return `${WEEKDAYS_SHORT[weekdayIndex(s)]} ${d.getDate()} ${MONTHS_LONG[d.getMonth()].slice(0, 3)}`
}

/**
 * Visa frånvaro (v1.44.3): antalet som är borta per vardag, utan namn och utan orsak. Planerad frånvaro (inte
 * avslagen) och Borta i dag (bara i dag, servern lämnar inte ut något annat) räknas ihop. En halv dag räknas som
 * borta, som På plats i rutan Frånvaro. Med ett team valt räknas bara teamet och På plats visas. low = något team har
 * färre på plats än gränsen i en frånvaroperiod. Helger och helgdagar får inget.
 * Returnerar en Map dag → { count, present, total, low }.
 */
export function absenceCounts(days, { absences = [], dayAbsences = [], today = '', resources = [], teamId = 0, views = [], workday }) {
  const active = resources.filter((r) => r.isActive !== false && (!teamId || r.teamId === teamId))
  const ids = new Set(active.map((r) => r.id))
  const teamOf = new Map(active.map((r) => [r.id, r.teamId ?? 0]))
  const out = new Map()
  for (const d of days) {
    if (workday && !workday(d)) continue
    const away = new Set()
    for (const a of absences) if (a.status !== 'InteGodkand' && a.startDate <= d && a.endDate >= d && ids.has(a.resourceId)) away.add(a.resourceId)
    if (d === today)
      for (const x of dayAbsences) if (x.startDate <= d && (!x.returnDate || x.returnDate > d) && ids.has(x.resourceId)) away.add(x.resourceId)
    // Gränsen per team: den lägsta bland perioderna som gäller dagen och tar med teamet.
    let low = false
    const teamIds = teamId ? [teamId] : [...new Set(active.map((r) => r.teamId ?? 0))]
    for (const t of teamIds) {
      const limits = views
        .filter((v) => !v.isArchived && v.minPresent && v.startDate <= d && v.endDate >= d && (!v.teamIds?.length || v.teamIds.includes(t)))
        .map((v) => v.minPresent)
      if (!limits.length) continue
      const people = active.filter((r) => (r.teamId ?? 0) === t)
      const present = people.filter((r) => !away.has(r.id)).length
      if (present < Math.min(...limits)) low = true
    }
    const total = active.length
    out.set(d, { count: [...away].filter((id) => teamOf.has(id)).length, total, present: total - away.size, low })
  }
  return out
}
