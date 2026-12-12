// Hjälpare för sökningen (toppmenyn och /sok).

/** Delar upp text i bitar där sökordet markeras. Visas utan v-html. */
export function highlight(text, q) {
  const s = String(text ?? '')
  const term = String(q ?? '').trim()
  if (!term) return [{ text: s }]
  const lower = s.toLowerCase()
  const t = term.toLowerCase()
  const out = []
  let i = 0
  for (let j = lower.indexOf(t); j >= 0; j = lower.indexOf(t, i)) {
    if (j > i) out.push({ text: s.slice(i, j) })
    out.push({ text: s.slice(j, j + t.length), mark: true })
    i = j + t.length
  }
  if (i < s.length) out.push({ text: s.slice(i) })
  return out
}

/** De första träffarna i grupperna, i gruppernas ordning (bästa gruppen först). */
export function topHits(result, n = 5) {
  const out = []
  for (const g of result?.groups ?? []) for (const it of g.items) out.push(it)
  return out.sort((a, b) => b.score - a.score).slice(0, n)
}

export const TYPE_LABELS = { person: 'Person', team: 'Team', applikation: 'Applikation', uppdrag: 'Uppdrag', objekt: 'Objekt', kompetens: 'Kompetens', fokus: 'Fokusområde' }
