// Tidkoder: ProjKod + VHTKod + SpecKod. Samma regler som backend (Services/TimeCodes.cs).
import { toast } from '../store.js'

export const PART_MAX = 12
export const LABEL_MAX = 40
export const MAX_PER_ASSIGNMENT = 10

/** Visningsformatet: "71420 · 3120 · 0418". */
export const codeShow = (c) => (c ? [c.projKod, c.vhtKod, c.specKod].join(' · ') : '')

/** Formatet som kopieras och som sökningen hittar: "71420 3120 0418". */
export const codeText = (c) => (c ? c.text ?? [c.projKod, c.vhtKod, c.specKod].join(' ') : '')

export const sameCode = (a, b) => a.projKod === b.projKod && a.vhtKod === b.vhtKod && a.specKod === b.specKod

/** Standardkoden först, sedan i ordning. */
export const defaultCode = (codes) => (codes ?? []).find((c) => c.isDefault) ?? (codes ?? [])[0] ?? null

export async function copyTimeCode(c) {
  const text = codeText(c)
  try {
    await navigator.clipboard.writeText(text)
    toast(`Tidkoden ${text} är kopierad.`, { type: 'success' })
  } catch {
    toast(text, { timeout: 8000 })
  }
}

function partError(name, value) {
  if (!value) return 'Alla tre koderna behövs: ProjKod, VHTKod och SpecKod.'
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
      projKod: (r.projKod ?? '').trim(),
      vhtKod: (r.vhtKod ?? '').trim(),
      specKod: (r.specKod ?? '').trim(),
      label: (r.label ?? '').trim() || null,
      isDefault: !!r.isDefault,
    }
    if (!c.projKod && !c.vhtKod && !c.specKod && !c.label) return errors.push(null)
    const err =
      partError('ProjKod', c.projKod) ??
      partError('VHTKod', c.vhtKod) ??
      partError('SpecKod', c.specKod) ??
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
