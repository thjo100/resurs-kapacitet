// Önskemål i planeringen (v1.22): matchningen av önskemål mot ett uppdrag och sammanställningen för teamsidan.
// Samma regler för matchningen som backend/src/ResursKapacitet.Api/Services/Wishes.cs, med samma testfall.
import { skillKey } from './skills.js'
import { wishKindLabel } from './competency.js'

const SEPARATORS = /[\s,;/()+:&-]+/

/** Delar en text i ord och jämför dem som kompetenser (utan skiftläge, punkter, bindestreck). */
export const wishWords = (text) =>
  String(text ?? '')
    .split(SEPARATORS)
    .map(skillKey)
    .filter(Boolean)

/** Sant när alla ord i märket finns i följd i texten. "Vue" matchar "Vue 3", men "Java" matchar inte "JavaScript". */
export function containsWords(text, term) {
  if (!term.length || term.length > text.length) return false
  for (let i = 0; i + term.length <= text.length; i++) {
    if (term.every((w, j) => text[i + j] === w)) return true
  }
  return false
}

export const isPositiveWish = (kind) => kind === 'Mer' || kind === 'ByggaUpp'
export const isNegativeWish = (kind) => kind === 'VillInte' || kind === 'Mindre'

/**
 * Texten som ett teknikfält matchas på. Länkar räknas inte. Ja blir fältets namn (Container: Ja ger Container) och
 * Nej räknas inte. Ett värde utan bokstäver får fältets namn före, så att Node-version 22 matchar Node.
 */
export function techText(fieldName, fieldType, value) {
  const v = String(value ?? '').trim()
  const f = String(fieldName ?? '').trim()
  if (!v || fieldType === 'Lank') return null
  if (v.toLowerCase() === 'ja') return f || null
  if (v.toLowerCase() === 'nej') return null
  return /\p{L}/u.test(v) || !f ? v : `${f} ${v}`
}

/**
 * Det ett uppdrag kan matchas mot. apps: [{ id, name, values: [{ field, type, value }] }] i fältens ordning.
 * Applikationerna sorteras på namn, som i backend.
 */
export function wishTarget(assignment, apps, upgradeFrom = null) {
  const target = { applications: new Map(), texts: [] }
  const add = (text, label) => {
    const words = wishWords(text)
    if (words.length) target.texts.push({ words, label })
  }
  for (const app of [...apps].sort((a, b) => a.name.localeCompare(b.name, 'sv'))) {
    target.applications.set(app.id, app.name)
    add(app.name, app.name)
    for (const v of app.values ?? []) {
      const tech = techText(v.field, v.type, v.value)
      if (tech) add(tech, `${tech} i ${app.name}`)
    }
  }
  if (upgradeFrom) add(upgradeFrom, `uppgraderar från ${upgradeFrom}`)
  add(assignment?.name, 'uppdragets namn')
  return target
}

/**
 * Märkets text och dess andra stavningar. skills: katalogen med aliases. nodeSkills: områdets id → kopplade
 * kompetensers id. nodeTitles: områdets id → namn.
 */
export function wishTerms(wish, { skills = [], nodeSkills = new Map(), nodeTitles = new Map() } = {}) {
  const byId = new Map(skills.map((s) => [s.id, s]))
  const byKey = new Map()
  for (const s of skills) {
    if (!byKey.has(skillKey(s.name))) byKey.set(skillKey(s.name), s)
    for (const a of s.aliases ?? []) if (!byKey.has(skillKey(a))) byKey.set(skillKey(a), s)
  }
  const terms = [wish.text]
  const found = []
  if (wish.skillId != null && byId.has(wish.skillId)) found.push(byId.get(wish.skillId))
  if (byKey.has(skillKey(wish.text))) found.push(byKey.get(skillKey(wish.text)))
  if (wish.nodeId != null) {
    if (nodeTitles.has(wish.nodeId)) terms.push(nodeTitles.get(wish.nodeId))
    for (const id of nodeSkills.get(wish.nodeId) ?? []) if (byId.has(id)) found.push(byId.get(id))
  }
  for (const s of found) terms.push(s.name, ...(s.aliases ?? []))
  const seen = new Set()
  return terms.filter((t) => {
    const k = skillKey(t)
    if (seen.has(k)) return false
    seen.add(k)
    return true
  })
}

/** Det som matchade märket, eller null. */
export function matchWish(wish, target, lookup) {
  if (wish.applicationId != null && target.applications.has(wish.applicationId)) return target.applications.get(wish.applicationId)
  for (const term of wishTerms(wish, lookup)) {
    const words = wishWords(term)
    for (const t of target.texts) if (containsWords(t.words, words)) return t.label
  }
  return null
}

/** Önskemålen som matchar uppdraget, utom Kan hålla kurser i. */
export const wishMatches = (wishes, target, lookup) =>
  wishes
    .filter((w) => w.kind !== 'HallaKurs')
    .map((w) => ({ kind: w.kind, text: w.text, on: matchWish(w, target, lookup) }))
    .filter((m) => m.on)

/** Positivt tal när personen vill göra mer av det uppdraget har, negativt när personen hellre slipper. */
export const wishScore = (matches) =>
  (matches ?? []).reduce((s, m) => s + (isPositiveWish(m.kind) ? 1 : isNegativeWish(m.kind) ? -1 : 0), 0)

/**
 * Matchningarna grupperade på lista, för att visa dem kort: [{ kind, label, items: [{ text, on }] }].
 * Positiva listor först. Samma märke visas en gång per lista.
 */
export function groupMatches(matches) {
  const order = ['Mer', 'ByggaUpp', 'Mindre', 'VillInte']
  const groups = []
  for (const kind of order) {
    const seen = new Set()
    const items = (matches ?? []).filter((m) => m.kind === kind && !seen.has(skillKey(m.text)) && seen.add(skillKey(m.text)))
    if (items.length) groups.push({ kind, label: wishKindLabel(kind), items })
  }
  return groups
}

/**
 * Teamets önskemål: för varje lista märkena och vilka som har dem, flest först. people: svaret från
 * GET /api/people/wishes. Returnerar [{ kind, label, tags: [{ text, people: [{ name, slug }] }] }].
 */
export function teamWishes(people) {
  const kinds = ['Mer', 'ByggaUpp', 'Mindre', 'VillInte', 'HallaKurs']
  const result = []
  for (const kind of kinds) {
    const byKey = new Map()
    for (const p of people ?? []) {
      for (const w of p.wishes.filter((x) => x.kind === kind)) {
        const k = skillKey(w.text)
        if (!byKey.has(k)) byKey.set(k, { text: w.text, people: [] })
        const tag = byKey.get(k)
        if (!tag.people.some((x) => x.slug === p.slug)) tag.people.push({ name: p.name, slug: p.slug })
      }
    }
    const tags = [...byKey.values()].sort((a, b) => b.people.length - a.people.length || a.text.localeCompare(b.text, 'sv'))
    if (tags.length) result.push({ kind, label: wishKindLabel(kind), tags })
  }
  return result
}

/** Alla märken under Vill göra mer, för filtret under Utvecklare: [{ key, text, count }], flest först. */
export function moreTags(people) {
  const byKey = new Map()
  for (const p of people ?? []) {
    const keys = new Set()
    for (const w of p.wishes.filter((x) => x.kind === 'Mer')) {
      const k = skillKey(w.text)
      if (!k || keys.has(k)) continue
      keys.add(k)
      if (!byKey.has(k)) byKey.set(k, { key: k, text: w.text, count: 0 })
      byKey.get(k).count++
    }
  }
  return [...byKey.values()].sort((a, b) => b.count - a.count || a.text.localeCompare(b.text, 'sv'))
}

/** Personerna (id) som vill göra mer av märket med nyckeln key. */
export const wantsMore = (people, key) =>
  new Set((people ?? []).filter((p) => p.wishes.some((w) => w.kind === 'Mer' && skillKey(w.text) === key)).map((p) => p.resourceId))
