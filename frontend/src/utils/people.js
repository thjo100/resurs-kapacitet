// Utvecklare (/utvecklare): filtrera och sortera personerna. Rena funktioner så att de kan testas.
import { sum } from './calc.js'
import { skillKey } from './skills.js'

/** Text som sökningen matchar mot: namn, roll, team, status, kompetenser och fokusområden. */
function haystack(p) {
  return [p.name, p.role, p.team?.name, p.status, p.type === 'Intern' ? '' : p.type, ...(p.skills ?? []), ...focusNames(p)]
    .join(' ')
    .toLowerCase()
}

/** Personens fokusområden (v1.17): de som personen är områdesansvarig för först, som API:et skickar dem. */
export function focusNames(p) {
  return (p.focusAreas ?? []).map((f) => f.name)
}

/** Är personen områdesansvarig för fokusområdet (slug)? */
export function isResponsible(p, focus) {
  return (p.focusAreas ?? []).some((f) => f.slug === focus && f.isResponsible)
}

/** Rollen och fokusområdena på en rad, t.ex. "Systemutvecklare · Frontend, Backend". */
export function roleLine(p) {
  const focus = focusNames(p)
  return [p.role, focus.join(', ')].filter(Boolean).join(' · ')
}

/** Har personen alla kompetenserna? Jämförs på katalogens nyckel (v1.16), så "vuejs" hittar Vue.js. */
export function hasSkills(p, skills = []) {
  if (!skills.length) return true
  const own = new Set((p.skills ?? []).map(skillKey))
  return skills.every((s) => own.has(skillKey(s)))
}

/**
 * Filtrerar på fritext (alla ord måste finnas, t.ex. "vue team 3"), team, typ, kompetenser (v1.16, alla måste finnas)
 * och fokusområde (v1.17, slug). team: '' = alla, 'inget' = utan team, annars teamets id. Inaktiva visas bara när inactive är sant.
 */
export function filterPeople(people, { q = '', team = '', type = '', skills = [], focus = '', inactive = false } = {}) {
  const words = q.toLowerCase().split(/\s+/).filter(Boolean)
  return (people ?? []).filter(
    (p) =>
      (inactive || p.isActive) &&
      (!team || (team === 'inget' ? !p.team : String(p.team?.id) === String(team))) &&
      (!type || p.type === type) &&
      hasSkills(p, skills) &&
      (!focus || (p.focusAreas ?? []).some((f) => f.slug === focus)) &&
      (!words.length || words.every((w) => haystack(p).includes(w))),
  )
}

/**
 * Lediga timmar de kommande månaderna, månad för månad: en överbelagd månad gör inte nästa mer ledig.
 * Null när personen döljer sin beläggning.
 */
export function freeHours(p) {
  return p.capacity ? sum(p.capacity.map((c, i) => Math.max(0, c - (p.allocated?.[i] ?? 0)))) : null
}

const byName = (a, b) => a.name.localeCompare(b.name, 'sv')
export const PEOPLE_SORTS = [
  { id: 'namn', label: 'Namn' },
  { id: 'team', label: 'Team' },
  { id: 'ledig', label: 'Mest ledig tid' },
]

/**
 * Sorterar en kopia. Ledig tid: mest först, de som döljer beläggningen sist.
 * Med ett fokusområde valt (v1.17) kommer områdesansvariga först, sedan vald sortering.
 */
export function sortPeople(people, by = 'namn', focus = '') {
  const list = sortBy([...people], by)
  if (!focus) return list
  return [...list.filter((p) => isResponsible(p, focus)), ...list.filter((p) => !isResponsible(p, focus))]
}

function sortBy(list, by) {
  if (by === 'team')
    return list.sort((a, b) => (a.team?.name ?? '￿').localeCompare(b.team?.name ?? '￿', 'sv') || byName(a, b))
  if (by === 'ledig')
    return list.sort((a, b) => {
      const fa = freeHours(a)
      const fb = freeHours(b)
      if (fa === null || fb === null) return (fa === null) - (fb === null) || byName(a, b)
      return fb - fa || byName(a, b)
    })
  return list.sort(byName)
}
