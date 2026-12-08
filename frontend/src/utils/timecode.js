// Tidkoder: ProjKod + VHTKod och ibland SpecKod (valfri). Samma regler som backend (Services/TimeCodes.cs).
// Alla delar kan ha siffror och bokstäver A–Z (994144IT · IT20) och sparas med versaler (VHTKod och SpecKod från v1.12.1).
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
 * Samma kod och samma benämning, utan hänsyn till versaler. En tidkod kan finnas flera gånger på ett uppdrag om
 * benämningen skiljer (v1.14.1), t.ex. Del 1 och Del 2, men inte två gånger med samma benämning eller utan benämning.
 */
export const sameRow = (a, b) => sameCode(a, b) && (a.label ?? '').toLowerCase() === (b.label ?? '').toLowerCase()

/** Felet när samma tidkod finns två gånger med samma benämning. */
export const duplicateError = (c) =>
  `Tidkoden finns två gånger${c.label ? ` med benämningen ${c.label}` : ''}. Ge raderna olika benämning om koden ska finnas flera gånger.`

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
  const empty = !cleanPart(code?.projKod) && !cleanPart(code?.vhtKod) && !cleanPart(code?.specKod)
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

/** En del av tidkoden med versaler, så att 994144it och 994144IT blir samma kod. Gäller ProjKod, VHTKod och SpecKod. */
export const cleanPart = (value) => String(value ?? '').trim().toUpperCase()

/** Samma som cleanPart. Kvar för applikationens projektkod. */
export const cleanProjKod = cleanPart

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
  if (!/^[0-9A-Z]+$/.test(value)) return `${name} får bara innehålla siffror och bokstäver A–Z.`
  if (value.length > PART_MAX) return `${name} får vara högst ${PART_MAX} tecken.`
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
      projKod: cleanPart(r.projKod),
      vhtKod: cleanPart(r.vhtKod),
      specKod: cleanPart(r.specKod),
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
      (codes.some((x) => sameRow(x, c)) ? duplicateError(c) : null) ??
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
 * Tidkoderna som en tabell med tabbar, en rad per tidkod: Uppdrag, ProjKod, VHTKod, SpecKod, Benämning (v1.14.1:
 * benämningen efter SpecKod, som i formuläret och på uppdragssidan).
 * Klistras in som kolumner i Excel och går att läsa som text. assignments: [{ name, timeCodes, inheritedCode }].
 * Standardkoden kommer först för varje uppdrag. Ett uppdrag utan egen tidkod får grund-tidkoden (v1.12), med
 * benämningen "från projektet …". Uppdrag utan någon tidkod hoppas över.
 */
export function codesTable(assignments) {
  const rows = [['Uppdrag', 'ProjKod', 'VHTKod', 'SpecKod', 'Benämning']]
  for (const a of assignments ?? []) {
    const codes = [...(a.timeCodes ?? [])].sort((x, y) => Number(!!y.isDefault) - Number(!!x.isDefault))
    for (const c of codes) rows.push([a.name, c.projKod, c.vhtKod, c.specKod ?? '', c.label ?? ''])
    const i = !codes.length && a.inheritedCode
    if (i) rows.push([a.name, i.projKod, i.vhtKod ?? '', i.specKod ?? '', `från ${objectWord(i.objectType)} ${i.objectName}`])
  }
  if (rows.length === 1) return ''
  // Tabbar och radbrytningar i namn skulle flytta kolumnerna.
  return rows.map((r) => r.map((v) => String(v ?? '').replace(/[\t\r\n]+/g, ' ')).join('\t')).join('\n')
}
