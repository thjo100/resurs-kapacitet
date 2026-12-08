// Tidkoder: ProjKod + VHTKod och ibland SpecKod (valfri). Samma regler som backend (Services/TimeCodes.cs).
// ProjKod kan ha bokstäver (994144IT) och sparas med versaler. VHTKod och SpecKod är bara siffror.
import { toast } from '../store.js'

export const PART_MAX = 12
export const LABEL_MAX = 40
// Beskrivningen av en tidkod, av ett objekts grund-tidkod och av en applikations projektkod (v1.12).
export const DESCRIPTION_MAX = 500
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

/**
 * Grund-tidkoden från förvaltningsobjektet eller projektet (v1.12), för ett uppdrag utan egen tidkod. Samma form
 * som InheritedCodeDto i backend: { projKod, vhtKod, specKod, description, objectId, objectName, objectType }.
 */
export const inheritedCode = (assignment, object) =>
  !assignment?.timeCodes?.length && object?.timeCode?.projKod
    ? {
        projKod: object.timeCode.projKod,
        vhtKod: object.timeCode.vhtKod ?? '',
        specKod: object.timeCode.specKod ?? '',
        description: object.timeCode.description ?? null,
        objectId: object.id,
        objectName: object.name,
        objectType: object.type,
      }
    : null

/** "projektet" eller "förvaltningsobjektet", för texten "från projektet AI-studio". */
export const objectWord = (type) => (type === 'Projekt' ? 'projektet' : 'förvaltningsobjektet')

/** Grund-tidkoden i formuläret (v1.12): ProjKod, VHTKod, SpecKod och beskrivning, tomma fält som tom text. */
export const baseCodeForm = (code) => ({
  projKod: code?.projKod ?? '',
  vhtKod: code?.vhtKod ?? '',
  specKod: code?.specKod ?? '',
  description: code?.description ?? '',
})

/** Fel i grund-tidkoden, eller null. Samma regler som en tidkod på ett uppdrag. Helt tom = ingen grund-tidkod. */
export function baseCodeError(code) {
  const empty = !cleanProjKod(code?.projKod) && !String(code?.vhtKod ?? '').trim() && !String(code?.specKod ?? '').trim()
  if (empty) return cleanDescription(code?.description) ? 'Ange grund-tidkoden som beskrivningen gäller.' : null
  return checkTimeCodes([{ ...code, label: '' }]).errors[0] ?? null
}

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

/** Fritext som beskrivning: trimmad, tom text blir null. */
export const cleanDescription = (value) => String(value ?? '').trim() || null

/**
 * Applikationens egen projektkod (v1.12): samma regler som ProjKod, men den är valfri. En beskrivning
 * kräver en projektkod. Null om det är rätt.
 */
export function appProjKodError(projKod, description = '') {
  const v = cleanProjKod(projKod)
  if (!v) return cleanDescription(description) ? 'Ange projektkoden som beskrivningen gäller.' : null
  if (!/^[0-9A-Z]+$/.test(v)) return 'Projektkoden får bara innehålla siffror och bokstäver A–Z.'
  if (v.length > PART_MAX) return `Projektkoden får vara högst ${PART_MAX} tecken.`
  if ((cleanDescription(description) ?? '').length > DESCRIPTION_MAX) return `Beskrivningen får vara högst ${DESCRIPTION_MAX} tecken.`
  return null
}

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
      description: cleanDescription(r.description),
      isDefault: !!r.isDefault,
    }
    if (!c.projKod && !c.vhtKod && !c.specKod && !c.label && !c.description) return errors.push(null)
    const err =
      partError('ProjKod', c.projKod) ??
      partError('VHTKod', c.vhtKod) ??
      partError('SpecKod', c.specKod, false) ??
      (c.label && c.label.length > LABEL_MAX ? `Benämningen får vara högst ${LABEL_MAX} tecken.` : null) ??
      (c.description && c.description.length > DESCRIPTION_MAX ? `Beskrivningen får vara högst ${DESCRIPTION_MAX} tecken.` : null) ??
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
 * Klistras in som kolumner i Excel och går att läsa som text. assignments: [{ name, timeCodes, inheritedCode }].
 * Standardkoden kommer först för varje uppdrag. Ett uppdrag utan egen tidkod får grund-tidkoden (v1.12), med
 * benämningen "från projektet …". Uppdrag utan någon tidkod hoppas över.
 */
export function codesTable(assignments) {
  const rows = [['Uppdrag', 'Benämning', 'ProjKod', 'VHTKod', 'SpecKod']]
  for (const a of assignments ?? []) {
    const codes = [...(a.timeCodes ?? [])].sort((x, y) => Number(!!y.isDefault) - Number(!!x.isDefault))
    for (const c of codes) rows.push([a.name, c.label ?? '', c.projKod, c.vhtKod, c.specKod ?? ''])
    const i = !codes.length && a.inheritedCode
    if (i) rows.push([a.name, `från ${objectWord(i.objectType)} ${i.objectName}`, i.projKod, i.vhtKod ?? '', i.specKod ?? ''])
  }
  if (rows.length === 1) return ''
  // Tabbar och radbrytningar i namn skulle flytta kolumnerna.
  return rows.map((r) => r.map((v) => String(v ?? '').replace(/[\t\r\n]+/g, ' ')).join('\t')).join('\n')
}
