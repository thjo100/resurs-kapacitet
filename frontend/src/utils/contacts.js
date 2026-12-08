// Kontaktregistret (v1.14). Teamledare, objektägare, beställare, ansvariga och applikationernas kontaktpersoner
// sparas som text och kopplas till registret på namnet: stora och små bokstäver och extra mellanslag räknas lika.
// Samma regel finns i backend/src/ResursKapacitet.Api/Services/Contacts.cs.

/** Nyckeln som namn jämförs med. */
export const contactKey = (name) =>
  String(name ?? '')
    .trim()
    .split(/\s+/)
    .join(' ')
    .toLowerCase()

/** Uppslag på namn och id. */
export function buildContactIndex(contacts = []) {
  const byKey = new Map()
  const byId = new Map()
  for (const c of contacts) {
    byId.set(c.id, c)
    const key = contactKey(c.name)
    if (key && !byKey.has(key)) byKey.set(key, c)
  }
  return { byKey, byId }
}

/** Kontaktpersonen med namnet, eller null. */
export const findContact = (index, name) => index?.byKey.get(contactKey(name)) ?? null

/** Ersättaren för den med namnet, eller null om personen inte har någon (eller inte finns i registret). */
export function substituteFor(index, name) {
  const c = findContact(index, name)
  return c?.substituteId ? (index.byId.get(c.substituteId) ?? null) : null
}

/** "Förvaltningsledare · Ekonomi" */
export const contactDetails = (c) => [c?.role, c?.organization].filter(Boolean).join(' · ')

/**
 * Förslag till ett namnfält: kontaktpersonerna som matchar texten, sedan övriga namn (t.ex. personer) som inte
 * finns i registret. Träff i början av ett ord först.
 */
export function contactSuggestions(contacts, query, extra = [], limit = 50) {
  const q = contactKey(query)
  const rank = (text) => {
    const t = contactKey(text)
    if (!q) return 1
    if (t.startsWith(q)) return 0
    if (t.includes(` ${q}`)) return 1
    return t.includes(q) ? 2 : -1
  }
  const byName = (a, b) => a.name.localeCompare(b.name, 'sv')
  const known = new Set(contacts.map((c) => contactKey(c.name)))
  const list = contacts
    .map((c) => ({ ...c, rank: Math.min(...[rank(c.name), rank(c.role ?? ''), rank(c.organization ?? '')].map((r) => (r < 0 ? 9 : r))) }))
    .filter((c) => c.rank < 9)
    .sort((a, b) => a.rank - b.rank || byName(a, b))
  const others = [...new Set(extra.filter(Boolean))]
    .filter((n) => !known.has(contactKey(n)) && rank(n) >= 0)
    .map((name) => ({ name, rank: rank(name), extra: true }))
    .sort((a, b) => a.rank - b.rank || byName(a, b))
  // Exakt samma namn som redan står i fältet behöver inte föreslås.
  return [...list, ...others].filter((c) => !q || contactKey(c.name) !== q || list.length + others.length > 1).slice(0, limit)
}

/** Namn som används i systemet men saknas i registret, flest användningar först. */
export const missingContacts = (usage = []) =>
  usage.filter((u) => u.contactId == null).sort((a, b) => b.uses.length - a.uses.length || a.name.localeCompare(b.name, 'sv'))
