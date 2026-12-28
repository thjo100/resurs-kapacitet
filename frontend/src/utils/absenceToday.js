// Frånvaro i dag på Översikt (v1.41): Borta i dag (anmält samma dag, orange) och Ledig (planerad frånvaro, lila) i en
// tabell med kolumnen Team. Ingen typ och ingen orsak visas. Se docs/plan-franvaro-idag.md.
import { addDays, days, isWorkday, parseIso, weekNumber } from './holidays.js'
import { absenceOn, shortDate } from './absence.js'

const MONTHS = ['januari', 'februari', 'mars', 'april', 'maj', 'juni', 'juli', 'augusti', 'september', 'oktober', 'november', 'december']

export const PARTS = [
  { id: 'HelaDagen', label: 'Hela dagen' },
  { id: 'Formiddag', label: 'Förmiddag' },
  { id: 'Eftermiddag', label: 'Eftermiddag' },
]
export const partLabel = (p) => PARTS.find((x) => x.id === p)?.label ?? 'Hela dagen'

/** Nästa arbetsdag efter dagen. */
export function nextWorkday(day, workday = isWorkday) {
  let d = addDays(day, 1)
  for (let i = 0; i < 30 && !workday(d); i++) d = addDays(d, 1)
  return d
}

/** '7 januari', med året om det skiljer sig från i dag. */
export function longDate(s, today) {
  const [y, m, d] = s.split('-').map(Number)
  return `${d} ${MONTHS[m - 1]}${today && Number(today.slice(0, 4)) !== y ? ` ${y}` : ''}`
}

/**
 * Åter för Borta i dag: 'I eftermiddag' (förmiddag, tillbaka nästa dag), 'I morgon', ett datum eller 'Okänt'.
 * returnDate = första dagen tillbaka.
 */
export function returnLabel(returnDate, part, today, workday = isWorkday) {
  if (!returnDate) return 'Okänt'
  if (returnDate <= nextWorkday(today, workday)) return part === 'Formiddag' ? 'I eftermiddag' : 'I morgon'
  return longDate(returnDate, today)
}

/** Åter för planerad frånvaro: nästa arbetsdag efter sista dagen. */
export function leaveReturnLabel(absence, today, workday = isWorkday) {
  if (absence.endDate === today && absence.halfDayEnd) return 'I eftermiddag'
  const back = nextWorkday(absence.endDate, workday)
  return back <= nextWorkday(today, workday) ? 'I morgon' : longDate(back, today)
}

/** Del av dagen för planerad frånvaro i dag. */
export function leavePart(absence, today) {
  if ((absence.startDate === today && absence.halfDayStart) || (absence.endDate === today && absence.halfDayEnd)) return 'Halvdag'
  return 'Hela dagen'
}

/**
 * Raderna i tabellen. items = Borta i dag, leaves = frånvaro som berör i dag (bara godkänd räknas). En person som
 * finns i båda visas en gång, som Borta i dag. Sorterat på teamens ordning och sedan namn.
 */
export function todayRows(items, leaves, teams, today, workday = isWorkday) {
  const teamOrder = new Map((teams ?? []).map((t, i) => [t.id, i]))
  const teamName = (id) => (teams ?? []).find((t) => t.id === id)?.name ?? 'Utan team'
  const rows = (items ?? []).map((d) => ({
    key: `b${d.id}`,
    kind: 'away',
    resourceId: d.resourceId,
    name: d.resourceName,
    slug: d.resourceSlug,
    teamId: d.teamId ?? 0,
    teamName: teamName(d.teamId),
    part: partLabel(d.part),
    back: returnLabel(d.returnDate, d.part, today, workday),
    message: d.message ?? '',
    reportedBy: d.reportedBy && d.reportedBy !== d.resourceName ? d.reportedBy : null,
    item: d,
  }))
  const away = new Set(rows.map((r) => r.resourceId))
  for (const a of leaves ?? []) {
    if (a.status !== 'Godkand' || a.startDate > today || a.endDate < today || away.has(a.resourceId)) continue
    away.add(a.resourceId)
    rows.push({
      key: `l${a.id}`,
      kind: 'leave',
      resourceId: a.resourceId,
      name: a.resourceName,
      slug: a.resourceSlug,
      teamId: a.teamId ?? 0,
      teamName: teamName(a.teamId),
      part: leavePart(a, today),
      back: leaveReturnLabel(a, today, workday),
      message: '',
      reportedBy: null,
      item: a,
    })
  }
  const pos = (r) => teamOrder.get(r.teamId) ?? Number.MAX_SAFE_INTEGER
  return rows.sort((a, b) => pos(a) - pos(b) || a.name.localeCompare(b.name, 'sv'))
}

/**
 * På plats i dag per team: [{ id, name, total, present }] för team med personer. Den som är borta eller ledig någon
 * del av dagen räknas inte, som i frånvarovyerna.
 */
export function presentByTeam(resources, rows, teams) {
  const absent = new Set(rows.map((r) => r.resourceId))
  return (teams ?? [])
    .map((t) => {
      const people = (resources ?? []).filter((r) => r.teamId === t.id)
      return { id: t.id, name: t.name, total: people.length, present: people.filter((r) => !absent.has(r.id)).length }
    })
    .filter((t) => t.total > 0)
}

/** Frånvarovyer som gäller i dag (inte arkiverade). */
export const activeViews = (views, today) => (views ?? []).filter((v) => !v.isArchived && v.startDate <= today && v.endDate >= today)

/** Gränsen för På plats i dag för teamet: den lägsta gränsen bland vyerna som gäller i dag och tar med teamet. */
export function minPresentFor(views, teamId, today) {
  const limits = activeViews(views, today)
    .filter((v) => v.minPresent && (!v.teamIds?.length || v.teamIds.includes(teamId)))
    .map((v) => v.minPresent)
  return limits.length ? Math.min(...limits) : null
}

/** Nivån för På plats: under gränsen (no), på gränsen (low) eller över (ok). Utan gräns: ok. */
export function presentLevel(present, min) {
  if (!min) return 'ok'
  if (present < min) return 'no'
  if (present === min) return 'low'
  return 'ok'
}

/**
 * Borta i dag som frånvaro i kalendern (frånvarovyerna): från i dag till dagen före återdatumet, eller bara i dag när
 * det är okänt. Tidigare dagar finns aldrig med, eftersom servern bara lämnar ut dagens anmälningar.
 */
export function awayAsAbsences(items, today) {
  return (items ?? []).map((d) => ({
    id: `b${d.id}`,
    away: true,
    resourceId: d.resourceId,
    resourceName: d.resourceName,
    startDate: today,
    endDate: d.returnDate ? (addDays(d.returnDate, -1) < today ? today : addDays(d.returnDate, -1)) : today,
    halfDayStart: d.part !== 'HelaDagen',
    status: 'Borta',
    period: 'i dag',
  }))
}

// ---------- Frånvaroperioder som flikar i rutan Frånvaro (v1.42) ----------

/**
 * Flikarna efter I dag: pågående perioder först, sedan kommande, båda i datumordning. Arkiverade och avslutade
 * perioder visas inte. state = 'pagar' eller 'kommer'.
 */
export function periodTabs(views, today) {
  return (views ?? [])
    .filter((v) => !v.isArchived && v.endDate >= today)
    .map((v) => ({ ...v, state: v.startDate <= today ? 'pagar' : 'kommer' }))
    .sort((a, b) => (a.state === b.state ? a.startDate.localeCompare(b.startDate) : a.state === 'pagar' ? -1 : 1))
}

/** Text bredvid fliken: 'pågår till 8 jan' eller 'från 14 juni'. */
export function periodSub(tab, today) {
  return tab.state === 'pagar' ? `pågår till ${shortDate(tab.endDate)}` : `från ${longDate(tab.startDate, today)}`
}

/** Veckor (måndag–fredag) som berör perioden, med arbetsdagarna inom perioden: [{ start, label, days }]. */
export function weeksOf(from, to, workday = isWorkday) {
  const out = []
  let monday = addDays(from, -((parseIso(from).getDay() + 6) % 7))
  while (monday <= to) {
    const inside = days(monday, addDays(monday, 6)).filter((d) => d >= from && d <= to && workday(d))
    out.push({ start: monday, label: `v ${weekNumber(monday)}`, days: inside })
    monday = addDays(monday, 7)
  }
  return out
}

/** Cellen för en person en vecka: 'ok' (godkänd), 'wait' (väntar) eller null. Godkänd går före väntande. */
export function weekCell(absences, resourceId, week) {
  let found = null
  for (const d of week.days) {
    const a = absenceOn(absences, resourceId, d)
    if (!a) continue
    if (a.status !== 'Vantar') return 'ok'
    found = 'wait'
  }
  return found
}

/** Hur många i perioden som har lagt in någon frånvaro (även väntande) under perioden. */
export function plannedCount(resources, absences, from, to) {
  const ids = new Set(
    (absences ?? []).filter((a) => a.status !== 'InteGodkand' && a.startDate <= to && a.endDate >= from).map((a) => a.resourceId),
  )
  const people = resources ?? []
  return { planned: people.filter((r) => ids.has(r.id)).length, total: people.length }
}
