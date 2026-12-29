// Ledningsgruppens veckomöte (v1.45). Se docs/plan-ledningsgrupp.md.
// Förslagen från appen räknas här, av det som den inloggade redan får se: planeringen, frånvaron (bara Ledig, aldrig typen)
// och teknikens livscykel. Inget hamnar på agendan av sig självt: en medlem väljer Ta upp eller Inte nu.
import { addDays, isWorkday, monday, weekNumber } from './holidays.js'
import { MONTHS_LONG } from './calendar.js'

export const KINDS = [
  { id: 'Beslut', label: 'Beslut', hint: 'Gruppen behöver bestämma något' },
  { id: 'Diskussion', label: 'Diskussion', hint: 'Gruppen behöver prata om det' },
  { id: 'Info', label: 'Info', hint: 'Bara att ni ska veta' },
]
export const KIND_LABEL = Object.fromEntries(KINDS.map((k) => [k.id, k.label]))

export const WEEKDAYS = [
  { id: 1, label: 'Måndag' },
  { id: 2, label: 'Tisdag' },
  { id: 3, label: 'Onsdag' },
  { id: 4, label: 'Torsdag' },
  { id: 5, label: 'Fredag' },
]

export const LINK_TYPES = ['Uppdrag', 'Team', 'Person', 'Applikation']

const pad = (n) => String(n).padStart(2, '0')

/** "tisdag 5 januari", med år om det inte är samma år som i dag. */
export function meetingDay(date, today = '') {
  const [y, m, d] = date.split('-').map(Number)
  const wd = ['söndag', 'måndag', 'tisdag', 'onsdag', 'torsdag', 'fredag', 'lördag'][new Date(y, m - 1, d).getDay()]
  return `${wd} ${d} ${MONTHS_LONG[m - 1]}${today && today.slice(0, 4) !== String(y) ? ` ${y}` : ''}`
}

/** "5 jan" */
export const shortDay = (date) => {
  if (!date) return ''
  const [, m, d] = String(date).slice(0, 10).split('-').map(Number)
  return `${d} ${MONTHS_LONG[m - 1].slice(0, 3)}`
}

/** Tiden som 09.00–10.00. */
export const timeRange = (start, end) => `${start.replace(':', '.')}–${end.replace(':', '.')}`

/** Hur länge en åtgärd eller punkt har följt med, som text. */
export function carryText(n) {
  if (!n) return ''
  return n === 1 ? 'följer med från förra mötet' : `har följt med ${n} möten`
}

/** Den här och de kommande månaderna, som { year, month } (month 1–12). */
export function nextMonths(today, count = 3) {
  const [y, m] = today.split('-').map(Number)
  return Array.from({ length: count }, (_, i) => {
    const t = m - 1 + i // månaden räknat från 0
    return { year: y + Math.floor(t / 12), month: (t % 12) + 1 }
  })
}

const monthLabel = ({ month }) => MONTHS_LONG[month - 1]

/** Planerade timmar per resurs för en månad i en planering (allocations[].hours, 12 månader). */
function allocatedByResource(planning, month) {
  const out = new Map()
  for (const a of planning?.allocations ?? []) out.set(a.resourceId, (out.get(a.resourceId) ?? 0) + (a.hours[month - 1] || 0))
  return out
}

/**
 * Team som är belagda över gränsen någon av de kommande månaderna. Ett förslag per team, med den värsta månaden.
 * plannings: Map(år → svaret från /api/planning).
 */
export function overloadSuggestions(plannings, months, percent) {
  if (!percent) return []
  const out = []
  const first = plannings.get(months[0]?.year)
  for (const team of first?.teams ?? []) {
    let worst = null
    for (const mo of months) {
      const p = plannings.get(mo.year)
      if (!p) continue
      const people = p.resources.filter((r) => r.isActive && r.teamId === team.id)
      if (!people.length) continue
      const alloc = allocatedByResource(p, mo.month)
      const cap = people.reduce((s, r) => s + (r.capacity[mo.month - 1] || 0), 0)
      const planned = people.reduce((s, r) => s + (alloc.get(r.id) ?? 0), 0)
      if (!cap) continue
      const pct = Math.round((planned / cap) * 100)
      const over = people.filter((r) => (alloc.get(r.id) ?? 0) > (r.capacity[mo.month - 1] || 0)).length
      if (pct >= percent && (!worst || pct > worst.pct)) worst = { mo, pct, over, size: people.length }
    }
    if (!worst) continue
    out.push({
      key: `over:${team.id}:${worst.mo.year}-${pad(worst.mo.month)}`,
      // Inte nu gäller tills beläggningen ändras med minst 5 procentenheter.
      fingerprint: String(Math.floor(worst.pct / 5) * 5),
      type: 'Beläggning',
      title: `${team.name} är överbelagt i ${monthLabel(worst.mo)} (${worst.pct} %)`,
      why: `${worst.over} av ${worst.size} har mer planerat än kapaciteten.`,
      kind: 'Beslut',
      link: { type: 'Team', id: team.id },
      weight: worst.pct,
    })
  }
  return out.sort((a, b) => b.weight - a.weight)
}

/**
 * Uppdrag som är planerade eller pågår, har timmar kvar att fördela, men inga timmar de kommande månaderna.
 * De tre med mest kvar.
 */
export function missingHoursSuggestions(plannings, months, limit = 3) {
  const first = plannings.get(months[0]?.year)
  if (!first || !months.length) return []
  const from = `${months[0].year}-${pad(months[0].month)}-01`
  const last = months[months.length - 1]
  const to = `${last.year}-${pad(last.month)}-31`
  const hoursIn = (id) =>
    months.reduce((s, mo) => {
      const p = plannings.get(mo.year)
      return s + (p?.allocations ?? []).filter((a) => a.assignmentId === id).reduce((x, a) => x + (a.hours[mo.month - 1] || 0), 0)
    }, 0)
  return first.assignments
    .filter((a) => ['Planerad', 'Pagaende'].includes(a.status))
    .filter((a) => (!a.startDate || a.startDate <= to) && (!a.endDate || a.endDate >= from))
    .map((a) => ({ a, left: a.estimatedHours - a.allocatedTotal }))
    .filter(({ a, left }) => left > 0 && hoursIn(a.id) === 0)
    .sort((x, y) => y.left - x.left)
    .slice(0, limit)
    .map(({ a, left }) => ({
      key: `hours:${a.id}`,
      fingerprint: String(left),
      type: 'Utan timmar',
      title: `${a.name} saknar timmar ${monthLabel(months[0])}–${monthLabel(last)}`,
      why: `${left.toLocaleString('sv-SE')} h kvar att fördela, men inget är planerat de kommande månaderna.`,
      kind: 'Beslut',
      link: { type: 'Uppdrag', id: a.id },
    }))
}

/** Arbetsdagar i veckan (mån–fre) som frånvaron täcker. */
function daysInWeek(absence, mon) {
  let n = 0
  for (let i = 0; i < 5; i++) {
    const d = addDays(mon, i)
    if (d >= absence.startDate && d <= absence.endDate && isWorkday(d)) n++
  }
  return n
}

/**
 * Team där fler än gränsen (procent av teamet, och minst två) är lediga samma vecka, de kommande veckorna.
 * Lediga = minst tre arbetsdagar den veckan. Bara antal, aldrig namn eller typ.
 */
export function absenceSuggestions(absences, planning, today, percent, weeks = 8) {
  if (!percent || !planning) return []
  const out = []
  const start = monday(today)
  for (const team of planning.teams) {
    const people = planning.resources.filter((r) => r.isActive && r.teamId === team.id).map((r) => r.id)
    if (people.length < 2) continue
    const ids = new Set(people)
    for (let w = 0; w < weeks; w++) {
      const mon = addDays(start, w * 7)
      const away = new Set(
        absences.filter((a) => ids.has(a.resourceId) && a.status !== 'InteGodkand' && daysInWeek(a, mon) >= 3).map((a) => a.resourceId),
      )
      if (away.size >= 2 && (away.size / people.length) * 100 > percent) {
        out.push({
          key: `abs:${team.id}:${mon}`,
          fingerprint: String(away.size),
          type: 'Frånvaro',
          title: `${away.size} av ${people.length} i ${team.name} är lediga vecka ${weekNumber(mon)}`,
          why: 'Räknat på dem som är lediga minst tre dagar den veckan. Bara Ledig visas, aldrig typen.',
          kind: 'Diskussion',
          link: { type: 'Team', id: team.id },
        })
        break
      }
    }
  }
  return out
}

/** Teknik som har gått ur support eller går ur support inom gränsen, och som används av applikationer. */
export function eolSuggestions(rows, today, months, max = 3) {
  if (!months) return []
  const [y, m, d] = today.split('-').map(Number)
  const limitDate = new Date(y, m - 1 + months, d)
  const limit = `${limitDate.getFullYear()}-${pad(limitDate.getMonth() + 1)}-${pad(limitDate.getDate())}`
  return (rows ?? [])
    .filter((r) => r.applications.length && (r.lifecycle === 'EjSupporterad' || (r.supportEndsOn && r.supportEndsOn <= limit)))
    // Det som berör flest applikationer först, sedan det som går ur support först.
    .sort((a, b) => b.applications.length - a.applications.length || (a.supportEndsOn ?? '0000').localeCompare(b.supportEndsOn ?? '0000'))
    .slice(0, max)
    .map((r) => {
      const passed = r.lifecycle === 'EjSupporterad' || (r.supportEndsOn && r.supportEndsOn < today)
      const names = r.applications.map((a) => a.name)
      return {
        key: `eol:${r.optionId}`,
        fingerprint: `${r.supportEndsOn ?? ''}:${names.length}`,
        type: 'Teknik',
        title: passed ? `${r.label} har gått ur support` : `${r.label} går ur support ${shortDay(r.supportEndsOn)} ${r.supportEndsOn.slice(0, 4)}`,
        why: `${names.length === 1 ? 'Används av' : `${names.length} applikationer:`} ${names.slice(0, 4).join(', ')}${names.length > 4 ? ' …' : ''}.`,
        kind: 'Diskussion',
        link: r.applications.length === 1 ? { type: 'Applikation', id: r.applications[0].id } : null,
      }
    })
}

/** Förslagen som ska visas: inte de som redan är på agendan, och inte de med Inte nu så länge läget är detsamma. */
export function visibleSuggestions(list, dismissals = [], items = []) {
  const taken = new Set(items.map((i) => i.suggestionKey).filter(Boolean))
  const dismissed = new Map(dismissals.map((d) => [d.key, d.fingerprint]))
  return list.filter((s) => !taken.has(s.key) && dismissed.get(s.key) !== s.fingerprint)
}

/**
 * Läget som fryses när mötet startar: beläggningen nästa månad, det mest belagda teamet, kvar att fördela och hur många som
 * är lediga den här veckan.
 */
export function snapshot(plannings, months, absences, today) {
  const mo = months[0]
  const p = plannings.get(mo?.year)
  if (!p) return null
  const people = p.resources.filter((r) => r.isActive)
  const alloc = allocatedByResource(p, mo.month)
  const cap = people.reduce((s, r) => s + (r.capacity[mo.month - 1] || 0), 0)
  const planned = people.reduce((s, r) => s + (alloc.get(r.id) ?? 0), 0)
  let worst = null
  for (const t of p.teams) {
    const tp = people.filter((r) => r.teamId === t.id)
    const c = tp.reduce((s, r) => s + (r.capacity[mo.month - 1] || 0), 0)
    if (!c) continue
    const pct = Math.round((tp.reduce((s, r) => s + (alloc.get(r.id) ?? 0), 0) / c) * 100)
    if (!worst || pct > worst.pct) worst = { team: t.name, pct }
  }
  const left = p.assignments.filter((a) => a.status !== 'Klar').reduce((s, a) => s + Math.max(0, a.estimatedHours - a.allocatedTotal), 0)
  const mon = monday(today)
  const ids = new Set(people.map((r) => r.id))
  const away = new Set((absences ?? []).filter((a) => ids.has(a.resourceId) && daysInWeek(a, mon) >= 1).map((a) => a.resourceId))
  return {
    month: monthLabel(mo),
    util: cap ? Math.round((planned / cap) * 100) : 0,
    worstTeam: worst?.team ?? null,
    worstPct: worst?.pct ?? null,
    unallocated: left,
    week: weekNumber(mon),
    away: away.size,
    people: people.length,
  }
}
