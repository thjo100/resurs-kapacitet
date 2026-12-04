// Utvecklare (/utvecklare): filtrera och sortera personerna. Rena funktioner så att de kan testas.
import { sum } from './calc.js'

/** Text som sökningen matchar mot: namn, roll, team, status och kompetenser. */
function haystack(p) {
  return [p.name, p.role, p.team?.name, p.status, p.type === 'Intern' ? '' : p.type, ...(p.skills ?? [])].join(' ').toLowerCase()
}

/**
 * Filtrerar på fritext (alla ord måste finnas, t.ex. "vue team 3"), team och typ.
 * team: '' = alla, 'inget' = utan team, annars teamets id. Inaktiva visas bara när inactive är sant.
 */
export function filterPeople(people, { q = '', team = '', type = '', inactive = false } = {}) {
  const words = q.toLowerCase().split(/\s+/).filter(Boolean)
  return (people ?? []).filter(
    (p) =>
      (inactive || p.isActive) &&
      (!team || (team === 'inget' ? !p.team : String(p.team?.id) === String(team))) &&
      (!type || p.type === type) &&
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

/** Sorterar en kopia. Ledig tid: mest först, de som döljer beläggningen sist. */
export function sortPeople(people, by = 'namn') {
  const list = [...people]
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
