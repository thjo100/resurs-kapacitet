// Planerad frånvaro (v1.32): texter och hjälp för kalendern, dialogen och Att hantera. Se docs/plan-franvaro.md.
import { days, isWorkday } from './holidays.js'

export const STATUS_LABELS = { Vantar: 'Väntar på godkännande', Godkand: 'Godkänd', InteGodkand: 'Inte godkänd' }

export function statusLabel(a) {
  if (a.away) return 'anmält i dag'
  if (a.status === 'Godkand' && a.autoApproved) return 'Godkänd direkt'
  return STATUS_LABELS[a.status] ?? a.status
}

/** Badge-klass för statusen. */
export const statusClass = (a) => ({ Vantar: 'abs-wait', Godkand: 'abs-ok', InteGodkand: 'abs-no' })[a.status] ?? ''

/** Det som visas i kalendern: typen eller benämningen för den som får se, annars Ledig. */
export const absenceTitle = (a) => (a.away ? 'Borta' : a.details ? a.label || a.kind : 'Ledig')

/** Förkortning i cellen på Planering: S för semester, F föräldraledig osv. */
export function kindLetter(kind) {
  if (!kind) return 'L'
  return { Semester: 'S', Föräldraledig: 'F', Tjänstledig: 'T', 'Utbildning / kurs': 'U', Kompledig: 'K' }[kind] ?? 'L'
}

export const fmtDays = (d) => (d === 1 ? '1 arbetsdag' : `${String(d).replace('.', ',')} arbetsdagar`)

/** Är personen ledig den dagen enligt listan (inte Inte godkänd)? Returnerar frånvaron eller null. */
export function absenceOn(list, resourceId, day) {
  return list.find((a) => a.resourceId === resourceId && a.status !== 'InteGodkand' && a.startDate <= day && a.endDate >= day) ?? null
}

/**
 * Antal på plats per arbetsdag och team: { [teamId]: { [day]: { present, total } } }. Personer med väntande frånvaro
 * räknas som lediga, så att varningen kommer i tid.
 */
export function presence(resources, absences, from, to) {
  const out = {}
  const list = days(from, to).filter(isWorkday)
  for (const r of resources) {
    const t = r.teamId ?? 0
    out[t] ??= {}
    for (const d of list) {
      out[t][d] ??= { present: 0, total: 0 }
      out[t][d].total++
      if (!absenceOn(absences, r.id, d)) out[t][d].present++
    }
  }
  return out
}

/** Lägsta antal på plats i teamet under perioden, och första dagen det inträffar. */
export function lowest(teamPresence) {
  let best = null
  for (const [day, v] of Object.entries(teamPresence ?? {}).sort()) if (!best || v.present < best.present) best = { day, ...v }
  return best
}

/** Kort datum: '5 jul' eller '5 jul 2027' om året skiljer sig från innevarande. */
export function shortDate(s, withYear = false) {
  const m = ['jan', 'feb', 'mar', 'apr', 'maj', 'jun', 'jul', 'aug', 'sep', 'okt', 'nov', 'dec']
  const [y, mo, d] = s.split('-').map(Number)
  return `${d} ${m[mo - 1]}${withYear ? ` ${y}` : ''}`
}

/**
 * Kontot som teamledaren hittas via när inget konto är valt (v1.37.2), samma som Absences.MatchLead i backend:
 * kontot vars person heter som teamledaren, annars kontot med samma visningsnamn. Null vid ingen eller flera träffar.
 */
export function matchLead(lead, candidates) {
  const name = (lead ?? '').trim().toLocaleLowerCase('sv')
  if (!name) return null
  const same = (x) => x != null && x.trim().toLocaleLowerCase('sv') === name
  const byResource = [...new Set((candidates ?? []).filter((u) => same(u.resourceName)).map((u) => u.id))]
  if (byResource.length) return byResource.length === 1 ? byResource[0] : null
  const byName = [...new Set((candidates ?? []).filter((u) => same(u.name)).map((u) => u.id))]
  return byName.length === 1 ? byName[0] : null
}
