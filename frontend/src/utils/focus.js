// Fokusområden (v1.17): hjälpfunktioner för Admin › Fokusområden. Rena funktioner så att de kan testas.

/** Samma gränser som i API:et. */
export const FOCUS_MAX_PER_PERSON = 3
export const FOCUS_NAME_MAX = 40
export const FOCUS_DESCRIPTION_MAX = 200

/** Flyttar ett id ett steg upp (-1) eller ned (1). Returnerar en ny lista, eller null om det inte går. */
export function moveId(ids, id, dir) {
  const i = ids.indexOf(id)
  const j = i + dir
  if (i < 0 || j < 0 || j >= ids.length) return null
  const next = [...ids]
  ;[next[i], next[j]] = [next[j], next[i]]
  return next
}

/** Har personen fokusområdet (id)? */
export const hasFocus = (p, areaId) => (p.focusAreas ?? []).some((f) => f.id === areaId)

/**
 * Personer att välja som områdesansvariga: aktiva (och de som redan är ansvariga), filtrerade på namn, roll eller team.
 * De som har området som fokus kommer först, sedan i namnordning.
 */
export function responsibleCandidates(people, area, q = '') {
  const chosen = new Set((area?.responsible ?? []).map((r) => r.id))
  const words = q.toLowerCase().split(/\s+/).filter(Boolean)
  return (people ?? [])
    .filter((p) => p.isActive || chosen.has(p.id))
    .filter((p) => !words.length || words.every((w) => [p.name, p.role, p.team?.name].join(' ').toLowerCase().includes(w)))
    .sort((a, b) => hasFocus(b, area?.id) - hasFocus(a, area?.id) || a.name.localeCompare(b.name, 'sv'))
}

/** "1 person", "3 personer". */
export const peopleCount = (n) => `${n} ${n === 1 ? 'person' : 'personer'}`
