// Kompetensbehov på uppdrag (v1.37): ordningen i Förslag på personer och i Tilldela. Underlaget kommer från
// GET /api/assignments/{id}/matches (backend/src/ResursKapacitet.Api/Services/SkillNeeds.cs). Inget procenttal:
// alla Måste först, sedan flest Bra att ha, sedan önskemålen och sist ledig tid i perioden.
import { isNegativeWish, isPositiveWish, wishScore } from './wishes.js'

export const MAX_NEEDS = 30

/** "2 Måste · 3 Bra att ha", eller tom text utan behov. */
export function needsText(needs) {
  const must = (needs ?? []).filter((n) => n.required).length
  const nice = (needs ?? []).length - must
  return [must ? `${must} Måste` : '', nice ? `${nice} Bra att ha` : ''].filter(Boolean).join(' · ')
}

/** Behoven i ordning: Måste först, sedan Bra att ha, i den ordning de valdes. */
export const orderedNeeds = (needs) => [...(needs ?? [])].sort((a, b) => Number(b.required) - Number(a.required))

/**
 * Det som matchar för en person: { must, nice, mustTotal, niceTotal, hasAllMust, missing, score }. missing: namnen på
 * de Måste som personen saknar.
 */
export function matchOf(person, needs) {
  const has = new Set(person?.skillIds ?? [])
  const list = needs ?? []
  const must = list.filter((n) => n.required)
  const nice = list.filter((n) => !n.required)
  const missing = must.filter((n) => !has.has(n.skillId)).map((n) => n.name)
  return {
    must: must.length - missing.length,
    mustTotal: must.length,
    nice: nice.filter((n) => has.has(n.skillId)).length,
    niceTotal: nice.length,
    hasAllMust: missing.length === 0,
    missing,
    score: wishScore(person?.wishes),
  }
}

/** Rutorna för behoven: [{ name, required, has }] i behovens ordning. */
export const needBoxes = (person, needs) => {
  const has = new Set(person?.skillIds ?? [])
  return orderedNeeds(needs).map((n) => ({ name: n.name, required: n.required, has: has.has(n.skillId) }))
}

const byName = (a, b) => a.name.localeCompare(b.name, 'sv')

/**
 * Personerna i ordning. sort: 'match' (Bäst matchning), 'free' (Mest ledig tid) eller 'name'. free(person) ger den
 * lediga tiden, som standard person.free. Varje person får match från matchOf.
 */
export function rankPeople(people, needs, { sort = 'match', free = (p) => p.free ?? 0 } = {}) {
  const list = (people ?? []).map((p) => ({ ...p, match: matchOf(p, needs), freeHours: free(p) }))
  const cmp = {
    name: byName,
    free: (a, b) => b.freeHours - a.freeHours || byName(a, b),
    match: (a, b) =>
      Number(b.match.hasAllMust) - Number(a.match.hasAllMust) ||
      b.match.must - a.match.must ||
      b.match.nice - a.match.nice ||
      b.match.score - a.match.score ||
      b.freeHours - a.freeHours ||
      byName(a, b),
  }[sort] ?? byName
  return list.sort(cmp)
}

/** Sant när personen har något av behoven, ett önskemål som matchar eller har jobbat med applikationen. */
export const isRelevant = (p) => !!(p.match?.must || p.match?.nice || p.experience || p.wishes?.length)

/**
 * Varför, som korta chips: [{ kind, text, title }]. kind: 'skill' (har), 'missing' (saknar ett Måste), 'focus',
 * 'experience', 'wish-plus' eller 'wish-minus'. withSkills: false när rutorna redan visar kompetenserna.
 */
export function reasons(person, needs, { withSkills = true } = {}) {
  const out = []
  if (withSkills)
    for (const b of needBoxes(person, needs)) {
      if (b.has) out.push({ kind: 'skill', text: b.name, title: b.required ? 'Måste' : 'Bra att ha' })
      else if (b.required) out.push({ kind: 'missing', text: `Saknar ${b.name}`, title: 'Måste' })
    }
  if (person?.experience) {
    const e = person.experience
    out.push({ kind: 'experience', text: 'Jobbat med appen', title: `${e.hours} h på ${e.assignment} (${e.application})` })
  }
  for (const f of person?.focus ?? []) out.push({ kind: 'focus', text: `Fokus: ${f}`, title: 'Fokusområde' })
  const seen = new Set()
  for (const w of person?.wishes ?? []) {
    const key = `${w.kind}:${w.text}`
    if (seen.has(key)) continue
    seen.add(key)
    if (isPositiveWish(w.kind)) out.push({ kind: 'wish-plus', text: `Vill mer: ${w.text}`, title: `Önskemål, matchar ${w.on}` })
    else if (isNegativeWish(w.kind)) out.push({ kind: 'wish-minus', text: `Vill inte: ${w.text}`, title: `Önskemål, matchar ${w.on}` })
  }
  return out
}

/** "Har .NET och Vue. Saknar OpenID Connect." för raden under tabellen i Tilldela. */
export function summary(person, needs) {
  const boxes = needBoxes(person, needs)
  const has = boxes.filter((b) => b.has).map((b) => b.name)
  const lacks = boxes.filter((b) => !b.has).map((b) => b.name)
  const list = (xs) => (xs.length > 1 ? `${xs.slice(0, -1).join(', ')} och ${xs.at(-1)}` : xs[0])
  const parts = []
  if (has.length) parts.push(`Har ${list(has)}.`)
  if (lacks.length) parts.push(`Saknar ${list(lacks)}.`)
  if (person?.experience) parts.push(`Har haft ${person.experience.hours} h på ${person.experience.assignment}.`)
  return parts.join(' ')
}
