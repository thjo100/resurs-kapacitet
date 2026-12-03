// Import av uppdragsmatrisen: tolka inklistrad tabell (Excel/Word) och föreslå vilka fält kolumnerna hör till.

/**
 * Delar upp inklistrad text i rader och celler. Tabbar skiljer cellerna (Excel och Word).
 * Celler inom citattecken kan innehålla radbrytningar och tabbar, som Excel skriver dem.
 * Finns inga tabbar men semikolon (CSV från Excel) används semikolon.
 */
export function parseTable(text) {
  const src = String(text ?? '').replace(/\r\n?/g, '\n').replace(/^﻿/, '')
  const firstLine = src.split('\n', 1)[0]
  const sep = firstLine.includes('\t') ? '\t' : firstLine.includes(';') ? ';' : '\t'
  const rows = []
  let row = []
  let cell = ''
  let quoted = false
  let i = 0
  while (i < src.length) {
    const ch = src[i]
    if (quoted) {
      if (ch === '"' && src[i + 1] === '"') {
        cell += '"'
        i += 2
        continue
      }
      if (ch === '"') {
        quoted = false
        i++
        continue
      }
      cell += ch
      i++
      continue
    }
    if (ch === '"' && cell === '') {
      quoted = true
    } else if (ch === sep) {
      row.push(cell)
      cell = ''
    } else if (ch === '\n') {
      row.push(cell)
      rows.push(row)
      row = []
      cell = ''
    } else {
      cell += ch
    }
    i++
  }
  if (cell !== '' || row.length) {
    row.push(cell)
    rows.push(row)
  }
  const clean = rows.map((r) => r.map((c) => c.trim())).filter((r) => r.some((c) => c !== ''))
  const width = Math.max(0, ...clean.map((r) => r.length))
  return clean.map((r) => [...r, ...Array(width - r.length).fill('')])
}

const norm = (s) =>
  String(s ?? '')
    .toLowerCase()
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/[^a-z0-9]/g, '')

/** Fasta fält i importen. Nyckeln är det som skickas till API:t. */
export const FIXED_TARGETS = [
  { key: 'name', label: 'Namn (applikation)' },
  { key: 'team', label: 'Team' },
  { key: 'object', label: 'Förvaltningsobjekt' },
  { key: 'devops', label: 'Länk till DevOps' },
  { key: 'description', label: 'Beskrivning' },
  { key: 'contactsIt', label: 'Kontaktpersoner IT' },
  { key: 'contactsBusiness', label: 'Kontaktpersoner verksamheten' },
  { key: 'projKod', label: 'ProjKod' },
  { key: 'vhtKod', label: 'VHTKod' },
  { key: 'specKod', label: 'SpecKod' },
]

const ALIASES = {
  name: ['applikation', 'applikationnamn', 'applikationsnamn', 'namn', 'system', 'systemnamn'],
  team: ['team', 'forvaltandeteam'],
  object: ['forvaltningsobjekt', 'objekt'],
  devops: ['lanktilldevops', 'devops', 'devopslank', 'lank'],
  description: ['beskrivning'],
  projKod: ['projkod', 'projektkod'],
  vhtKod: ['vhtkod', 'verksamhetskod'],
  specKod: ['speckod', 'specifikationskod'],
}

/** Föreslår ett fält för en kolumnrubrik: fast fält, "field:{id}" eller "skip". */
export function guessTarget(header, fields = []) {
  const h = norm(header)
  if (!h) return 'skip'
  if (h.startsWith('kontaktperson')) return h.includes('verksamhet') ? 'contactsBusiness' : 'contactsIt'
  for (const [key, names] of Object.entries(ALIASES)) if (names.includes(h)) return key
  const f = fields.find((x) => norm(x.name) === h) ?? fields.find((x) => norm(x.name).startsWith(h) || h.startsWith(norm(x.name)))
  return f ? `field:${f.id}` : 'skip'
}

/** Föreslår fält för alla kolumner. Samma fält kopplas bara till den första kolumnen. */
export function guessColumns(headers, fields = []) {
  const used = new Set()
  return headers.map((h) => {
    const t = guessTarget(h, fields)
    if (t === 'skip' || used.has(t)) return 'skip'
    used.add(t)
    return t
  })
}
