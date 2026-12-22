// Checklistor när någon börjar eller slutar (v1.39). Reglerna för vem som får göra vad finns i backend
// (Services/Onboarding.cs). Här finns bara det som behövs för att visa dem. Se docs/plan-onboarding.md.
import { shortDate } from './absence.js'

export const KINDS = { Borjar: 'Börjar', Slutar: 'Slutar' }

export const CHECK_ROLES = [
  { value: 'Personen', label: 'Personen själv' },
  { value: 'Chef', label: 'Chef' },
  { value: 'Teamledare', label: 'Teamledare' },
  { value: 'Planerare', label: 'Planerare' },
  { value: 'Admin', label: 'Admin' },
  { value: 'Utbildningssamordnare', label: 'Utbildningssamordnare' },
]
export const roleLabel = (role) => CHECK_ROLES.find((r) => r.value === role)?.label ?? role

/** '2027-02-01' plus ett antal dagar. */
export function addDays(iso, days) {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d + days)).toISOString().slice(0, 10)
}

/** '1 feb', eller '1 feb 2027' när året inte är i år. */
export const day = (iso, today) => shortDate(iso, iso.slice(0, 4) !== today.slice(0, 4))

/** Dagen i förhållande till datumet: '−14', '0' eller '+4'. */
export const offsetText = (n) => (n > 0 ? `+${n}` : n < 0 ? `−${-n}` : '0')

const GROUPS = {
  Borjar: [
    { title: 'Före första dagen', test: (o) => o < 0 },
    { title: 'Första veckan', test: (o) => o >= 0 && o < 7 },
    { title: 'Första månaden', test: (o) => o >= 7 && o <= 31 },
    { title: 'Senare', test: (o) => o > 31 },
  ],
  Slutar: [
    { title: 'Före sista dagen', test: (o) => o < 0 },
    { title: 'Sista dagen', test: (o) => o === 0 },
    { title: 'Efter sista dagen', test: (o) => o > 0 },
  ],
}

/** Uppgifterna i grupper efter tid. Tomma grupper är inte med. */
export const groupTasks = (kind, tasks) =>
  GROUPS[kind].map((g) => ({ title: g.title, tasks: tasks.filter((t) => g.test(t.offsetDays)) })).filter((g) => g.tasks.length)

export const isFinished = (t) => t.done || t.notNeeded

/** Personens egna uppgifter i en checklista: kvar, klara och hur långt hen har kommit. */
export function ownTasks(list) {
  const mine = list.tasks.filter((t) => t.role === 'Personen')
  const counted = mine.filter((t) => !t.notNeeded && !t.waiting)
  const left = mine.filter((t) => !isFinished(t))
  return {
    left,
    finished: mine.filter(isFinished),
    done: counted.filter((t) => t.done).length,
    total: counted.length,
    allDone: left.every((t) => t.waiting),
  }
}

/** Det som chefen och teamledaren ordnar åt den som börjar, närmast i tid först. */
export const othersDo = (list, max = 3) =>
  list.tasks.filter((t) => ['Chef', 'Teamledare'].includes(t.role) && !t.auto && !isFinished(t) && t.offsetDays >= 0).slice(0, max)

/**
 * Märket efter namnet: Börjar 1 feb, Ny i teamet (första 30 dagarna), Slutar 31 mar eller Har slutat. Bara datum som redan
 * står på personsidan används, så en Slutar som inte är berättad för teamet syns aldrig här.
 */
export function phase({ startDate, endDate, isActive = true }, today) {
  if (!isActive) return null
  if (endDate && endDate < today) return { key: 'left', text: 'Har slutat' }
  if (startDate && startDate > today) return { key: 'start', text: `Börjar ${day(startDate, today)}` }
  if (endDate && endDate <= addDays(today, 90)) return { key: 'end', text: `Slutar ${day(endDate, today)}` }
  if (startDate && startDate >= addDays(today, -30)) return { key: 'new', text: 'Ny i teamet', title: `Började ${day(startDate, today)}` }
  return null
}

/** Personerna i Starta checklista: sökningen, eller förslagen först när inget är skrivet. */
export function pickPeople(people, query) {
  const q = (query ?? '').trim().toLowerCase()
  if (q) return people.filter((p) => [p.name, p.role, p.teamName].some((x) => (x ?? '').toLowerCase().includes(q)))
  return [...people].sort((a, b) => b.suggested - a.suggested)
}

/** Mallen för anställningstypen: en egen mall för typen, annars en för alla typer, annars den första. */
export const templateFor = (templates, type) =>
  templates.find((t) => t.resourceType === type) ?? templates.find((t) => !t.resourceType) ?? templates[0] ?? null

/** Kontrollerna som inte redan är med i mallen. */
export const freeChecks = (checks, kind, tasks) => checks.filter((c) => c.kind === kind && !tasks.some((t) => t.checkKey === c.key))

/** Överlämningarna grupperade på vad det gäller, i ordningen de kommer. */
export function groupHandovers(rows) {
  const groups = new Map()
  for (const r of rows) {
    if (!groups.has(r.label)) groups.set(r.label, { label: r.label, rows: [] })
    groups.get(r.label).rows.push(r)
  }
  return [...groups.values()]
}

/** Det som personen inte har något av, för raden Inget att lämna över. */
export function nothingToHandOver(rows) {
  const all = { timmar: 'timmar', objekt: 'objekt', fokusomrade: 'fokusområden', uppdrag: 'uppdrag', kontakt: 'kontaktperson', team: 'teamledare', chef: 'chef', godkannande: 'frånvaro att godkänna', kurs: 'kurser' }
  const has = new Set(rows.map((r) => r.kind))
  return Object.entries(all).filter(([k]) => !has.has(k)).map(([, v]) => v)
}
