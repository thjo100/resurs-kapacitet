// Kompetenskatalogen (v1.16). Kompetenser jämförs på en nyckel: gemener, utan mellanslag, punkter, bindestreck och
// understreck, så att "Vue.js", "VueJS" och "vue js" blir samma. Samma regel finns i
// backend/src/ResursKapacitet.Api/Services/SkillCatalog.cs.

export const SKILL_MAX_LENGTH = 40
export const MAX_SKILLS = 30
/** Kategorierna som föreslås. Kategorin är fritext, så fler kan läggas till. */
export const SKILL_CATEGORIES = ['Språk', 'Ramverk', 'Plattform och moln', 'Data', 'Test', 'Metod', 'Verksamhet', 'Övrigt']

/** Nyckeln som kompetenser jämförs på. */
export const skillKey = (name) =>
  String(name ?? '')
    .normalize('NFC')
    .replace(/[\s._-]/g, '')
    .toLowerCase()

/** Trimmar och slår ihop mellanslag. Null när namnet saknar tecken som räknas, t.ex. bara punkter. */
export function cleanSkillName(name) {
  const n = String(name ?? '').trim().split(/\s+/).join(' ')
  return skillKey(n) ? n : null
}

/** Delar inklistrad eller inskriven text på komma, semikolon och radbrytning. */
export const splitSkills = (text) => String(text ?? '').split(/[,;\n]/).map(cleanSkillName).filter(Boolean)

/** Uppslag från nyckeln (namn och andra stavningar) till kompetensen. */
export function buildSkillIndex(catalog = []) {
  const byKey = new Map()
  for (const s of catalog) {
    for (const a of s.aliases ?? []) byKey.set(skillKey(a), s)
    byKey.set(skillKey(s.name), s)
  }
  return byKey
}

/** Kompetensen som namnet är, eller är en annan stavning av. Null om den inte finns. */
export const findSkill = (index, name) => index?.get(skillKey(name)) ?? null

/** "7 personer" */
export const peopleText = (n) => (n === 1 ? '1 person' : `${n ?? 0} personer`)

/**
 * Träffar i katalogen medan man skriver, i namn och andra stavningar: samma nyckel först, sedan början av namnet,
 * början av ett ord och sist en del av namnet (från tre tecken). Vanligast först inom varje nivå.
 * via: stavningen som matchade, när det inte var namnet. exclude: namn som redan är valda.
 */
export function searchSkills(catalog, q, { exclude = [], limit = 8 } = {}) {
  const key = skillKey(q)
  if (!key) return []
  const text = String(q).trim().toLowerCase()
  const taken = new Set(exclude.map(skillKey))
  const hits = []
  for (const s of catalog ?? []) {
    if (taken.has(skillKey(s.name))) continue
    let best = null
    for (const n of [s.name, ...(s.aliases ?? [])]) {
      const k = skillKey(n)
      // Del av namnet först från tre tecken, så att "re" inte hittar Azure.
      const rank =
        k === key ? 0 : k.startsWith(key) ? 1 : n.toLowerCase().split(/[\s._-]+/).some((w) => w.startsWith(text)) ? 2 : key.length >= 3 && k.includes(key) ? 3 : null
      if (rank !== null && (!best || rank < best.rank)) best = { rank, via: n === s.name ? null : n }
    }
    if (best) hits.push({ skill: s, ...best })
  }
  return hits
    .sort((a, b) => a.rank - b.rank || (b.skill.people ?? 0) - (a.skill.people ?? 0) || a.skill.name.localeCompare(b.skill.name, 'sv'))
    .slice(0, limit)
}

/**
 * Katalogen per kategori, vanligast först inom kategorin. Kategorierna i förslagslistans ordning, sedan andra
 * kategorier i bokstavsordning och sist kompetenser utan kategori. q filtrerar på namn och andra stavningar.
 */
export function groupSkills(catalog, q = '') {
  const key = skillKey(q)
  const groups = new Map()
  for (const s of catalog ?? []) {
    if (key && ![s.name, ...(s.aliases ?? [])].some((n) => skillKey(n).includes(key))) continue
    const c = s.category || ''
    if (!groups.has(c)) groups.set(c, [])
    groups.get(c).push(s)
  }
  const order = (c) => (c === '' ? 1000 : SKILL_CATEGORIES.includes(c) ? SKILL_CATEGORIES.indexOf(c) : 100)
  return [...groups.entries()]
    .sort(([a], [b]) => order(a) - order(b) || a.localeCompare(b, 'sv'))
    .map(([category, skills]) => ({
      category: category || 'Utan kategori',
      skills: skills.sort((a, b) => (b.people ?? 0) - (a.people ?? 0) || a.name.localeCompare(b.name, 'sv')),
    }))
}

/** De vanligaste kompetenserna bland personerna, t.ex. de som visas i Utvecklare: [{ name, count }]. */
export function topSkills(people, limit = 12, exclude = []) {
  const taken = new Set(exclude.map(skillKey))
  const counts = new Map()
  for (const p of people ?? [])
    for (const s of p.skills ?? []) {
      const k = skillKey(s)
      if (taken.has(k)) continue
      const c = counts.get(k) ?? { name: s, count: 0 }
      c.count++
      counts.set(k, c)
    }
  return [...counts.values()].sort((a, b) => b.count - a.count || a.name.localeCompare(b.name, 'sv')).slice(0, limit)
}

/** Antal ändringar för att gå från a till b, där två bokstäver som byter plats räknas som en. */
function editDistance(a, b) {
  const d = Array.from({ length: a.length + 1 }, (_, i) => [i, ...Array(b.length).fill(0)])
  for (let j = 1; j <= b.length; j++) d[0][j] = j
  for (let i = 1; i <= a.length; i++)
    for (let j = 1; j <= b.length; j++) {
      const cost = a[i - 1] === b[j - 1] ? 0 : 1
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + cost)
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) d[i][j] = Math.min(d[i][j], d[i - 2][j - 2] + 1)
    }
  return d[a.length][b.length]
}

/** Är nycklarna nästan samma? En version eller "js" efter (TypeScript 5, React 18, Node.js) eller ett stavfel (Agnular). */
export function isSimilarKey(a, b) {
  if (a === b) return false
  const [short, long] = a.length <= b.length ? [a, b] : [b, a]
  if (short.length >= 2 && long.startsWith(short) && /^(\d+(x|\d)*|js)$/.test(long.slice(short.length))) return true
  return short.length >= 5 && Math.abs(a.length - b.length) <= 1 && editDistance(a, b) <= 1
}

/**
 * Kompetenser med nästan samma namn, som par: keep är den som flest har (den andra slås ihop med den).
 * Antalet räknar alla (total) när det finns, annars de som syns.
 */
export function similarSkills(catalog) {
  const list = catalog ?? []
  const count = (s) => s.total ?? s.people ?? 0
  const pairs = []
  for (let i = 0; i < list.length; i++)
    for (let j = i + 1; j < list.length; j++) {
      const [a, b] = [list[i], list[j]]
      if (a.distinct?.includes(b.id) || b.distinct?.includes(a.id)) continue
      if (!isSimilarKey(skillKey(a.name), skillKey(b.name))) continue
      const aFirst = count(a) > count(b) || (count(a) === count(b) && a.name.length <= b.name.length)
      pairs.push(aFirst ? { keep: a, merge: b } : { keep: b, merge: a })
    }
  return pairs.sort((x, y) => x.keep.name.localeCompare(y.keep.name, 'sv'))
}

/**
 * Par som markerats som olika under Liknande namn (v1.16.1), t.ex. Java och JavaScript. Varje par en gång,
 * sorterat på namnen: [{ a, b }].
 */
export function distinctPairs(catalog) {
  const list = catalog ?? []
  const byId = new Map(list.map((s) => [s.id, s]))
  const pairs = []
  const seen = new Set()
  for (const a of list)
    for (const id of a.distinct ?? []) {
      const b = byId.get(id)
      const key = `${Math.min(a.id, id)}-${Math.max(a.id, id)}`
      if (!b || b === a || seen.has(key)) continue
      seen.add(key)
      pairs.push(a.name.localeCompare(b.name, 'sv') <= 0 ? { a, b } : { a: b, b: a })
    }
  return pairs.sort((x, y) => x.a.name.localeCompare(y.a.name, 'sv') || x.b.name.localeCompare(y.b.name, 'sv'))
}
