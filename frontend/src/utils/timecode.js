// Tidkoder: ProjKod + VHTKod och ibland SpecKod (valfri). Samma regler som backend (Services/TimeCodes.cs).
// ProjKod kan ha bokstäver (994144IT) och sparas med versaler. VHTKod och SpecKod är bara siffror.
import { toast } from '../store.js'

export const PART_MAX = 12
export const LABEL_MAX = 40
export const MAX_PER_ASSIGNMENT = 10

const PARTS = [
  ['projKod', 'ProjKod'],
  ['vhtKod', 'VHTKod'],
  ['specKod', 'SpecKod'],
]

/** Kodens delar som finns, i ordning: [{ key, name, value }]. SpecKod saknas ofta. */
export const codeParts = (c) => (c ? PARTS.filter(([k]) => c[k]).map(([key, name]) => ({ key, name, value: c[key] })) : [])

/** Visningsformatet: "71420 · 3120 · 0418" eller "71420 · 3120". */
export const codeShow = (c) => codeParts(c).map((p) => p.value).join(' · ')

/** Koden som text, som sökningen hittar: "71420 3120 0418" eller "71420 3120". */
export const codeText = (c) => (c ? c.text ?? codeParts(c).map((p) => p.value).join(' ') : '')

/** Delar en kod i textformat ("71420 3120 0418") i ProjKod, VHTKod och SpecKod. */
export const parseCodeText = (text) => {
  const [projKod = '', vhtKod = '', specKod = ''] = String(text ?? '').trim().split(/\s+/)
  return projKod && vhtKod ? { projKod, vhtKod, specKod, text: String(text).trim() } : null
}

export const sameCode = (a, b) => a.projKod === b.projKod && a.vhtKod === b.vhtKod && (a.specKod ?? '') === (b.specKod ?? '')

/** Standardkoden först, sedan i ordning. */
export const defaultCode = (codes) => (codes ?? []).find((c) => c.isDefault) ?? (codes ?? [])[0] ?? null

/** Kopierar en del av tidkoden. Varje fält kopieras för sig, eftersom de klistras in i olika fält. */
export async function copyCodePart(part) {
  try {
    await navigator.clipboard.writeText(part.value)
    toast(`${part.name} ${part.value} är kopierad.`, { type: 'success' })
    return true
  } catch {
    toast(`${part.name}: ${part.value}`, { timeout: 8000 })
    return false
  }
}

export const MISSING_PARTS = 'ProjKod och VHTKod behövs. SpecKod är valfri.'

/** ProjKod med versaler, så att 994144it och 994144IT blir samma kod. */
export const cleanProjKod = (value) => String(value ?? '').trim().toUpperCase()

function partError(name, value, required = true) {
  if (!value) return required ? MISSING_PARTS : null
  if (name === 'ProjKod') {
    if (!/^[0-9A-Z]+$/.test(value)) return 'ProjKod får bara innehålla siffror och bokstäver A–Z.'
    if (value.length > PART_MAX) return `ProjKod får vara högst ${PART_MAX} tecken.`
    return null
  }
  if (!/^[0-9]+$/.test(value)) return `${name} får bara innehålla siffror.`
  if (value.length > PART_MAX) return `${name} får vara högst ${PART_MAX} siffror.`
  return null
}

/**
 * Kontrollerar raderna i formuläret. Returnerar ett felmeddelande per rad (null = ok) och de rensade koderna.
 * others: tidkoder på andra uppdrag, [{ projKod, vhtKod, specKod, assignmentName }].
 */
export function checkTimeCodes(rows, others = []) {
  const errors = []
  const codes = []
  rows.forEach((r) => {
    const c = {
      projKod: cleanProjKod(r.projKod),
      vhtKod: (r.vhtKod ?? '').trim(),
      specKod: (r.specKod ?? '').trim(),
      label: (r.label ?? '').trim() || null,
      isDefault: !!r.isDefault,
    }
    if (!c.projKod && !c.vhtKod && !c.specKod && !c.label) return errors.push(null)
    const err =
      partError('ProjKod', c.projKod) ??
      partError('VHTKod', c.vhtKod) ??
      partError('SpecKod', c.specKod, false) ??
      (c.label && c.label.length > LABEL_MAX ? `Benämningen får vara högst ${LABEL_MAX} tecken.` : null) ??
      (codes.some((x) => sameCode(x, c)) ? 'Tidkoden finns två gånger.' : null) ??
      ((o) => (o ? `Används redan av ${o.assignmentName}. En tidkod kan bara höra till ett uppdrag.` : null))(others.find((o) => sameCode(o, c)))
    errors.push(err)
    if (!err) codes.push(c)
  })
  if (codes.length > MAX_PER_ASSIGNMENT) errors.push(`Högst ${MAX_PER_ASSIGNMENT} tidkoder per uppdrag.`)
  // Exakt en standardkod: den första markerade, annars den första.
  const first = codes.find((c) => c.isDefault) ?? codes[0]
  codes.forEach((c) => (c.isDefault = c === first))
  return { errors, codes, ok: errors.every((e) => !e) }
}

/** Kopierar en text och visar vad som kopierades. Går det inte visas texten så att den kan kopieras för hand. */
export async function copyText(text, what) {
  try {
    await navigator.clipboard.writeText(text)
    toast(`${what} är kopierad.`, { type: 'success' })
    return true
  } catch {
    toast(text, { timeout: 10000 })
    return false
  }
}

/**
 * Tidkoderna som en tabell med tabbar, en rad per tidkod: Uppdrag, Benämning, ProjKod, VHTKod, SpecKod.
 * Klistras in som kolumner i Excel och går att läsa som text. assignments: [{ name, timeCodes }].
 * Standardkoden kommer först för varje uppdrag. Uppdrag utan tidkod hoppas över.
 */
export function codesTable(assignments) {
  const rows = [['Uppdrag', 'Benämning', 'ProjKod', 'VHTKod', 'SpecKod']]
  for (const a of assignments ?? []) {
    const codes = [...(a.timeCodes ?? [])].sort((x, y) => Number(!!y.isDefault) - Number(!!x.isDefault))
    for (const c of codes) rows.push([a.name, c.label ?? '', c.projKod, c.vhtKod, c.specKod ?? ''])
  }
  if (rows.length === 1) return ''
  // Tabbar och radbrytningar i namn skulle flytta kolumnerna.
  return rows.map((r) => r.map((v) => String(v ?? '').replace(/[\t\r\n]+/g, ' ')).join('\t')).join('\n')
}
