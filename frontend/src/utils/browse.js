// Bläddra till föregående och nästa applikation eller uppdrag (v1.37.3, förslag #13). Listsidan sparar ordningen
// som den visas just nu (sökning, filter, gruppering och sortering) i fliken. Detaljsidan bläddrar i den ordningen,
// så att man slipper gå tillbaka till listan och leta upp var man var. Saknas listan används standardordningen.

const KEY = (kind) => `rk-bladdra-${kind}`

/** Sparar listans ordning. items: [{ key, name }]. Dubbletter (t.ex. i flera grupper) räknas en gång. */
export function saveBrowseList(kind, items, storage = globalThis.sessionStorage) {
  const seen = new Set()
  const list = items.filter((x) => x && !seen.has(String(x.key)) && seen.add(String(x.key))).map((x) => ({ key: String(x.key), name: x.name }))
  try {
    storage?.setItem(KEY(kind), JSON.stringify(list))
  } catch {
    /* privat läge m.m. */
  }
}

/** Den sparade listan, eller null. */
export function readBrowseList(kind, storage = globalThis.sessionStorage) {
  try {
    const v = JSON.parse(storage?.getItem(KEY(kind)) ?? 'null')
    return Array.isArray(v) ? v : null
  } catch {
    return null
  }
}

/**
 * Grannarna till key: { prev, next, pos, total }. Sparad lista först, annars fallback (samma form).
 * Finns key inte i någon av dem blir svaret null, och då visas inga knappar.
 */
export function browseNeighbours(key, saved, fallback = []) {
  const k = String(key)
  for (const list of [saved, fallback]) {
    const i = (list ?? []).findIndex((x) => String(x.key) === k)
    if (i < 0) continue
    if (list.length < 2) return null
    return { prev: list[i - 1] ?? null, next: list[i + 1] ?? null, pos: i + 1, total: list.length }
  }
  return null
}
