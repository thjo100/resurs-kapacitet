// Chefens godkännanderegler (v1.44). Samma regler som Absences.ManagerNeeds och Absences.RuleText i backend.

export const RULE_MODES = [
  { value: 'Grundregel', label: 'Som grundregeln' },
  { value: 'Grans', label: 'Automatiskt upp till' },
  { value: 'Automatiskt', label: 'Alltid automatiskt' },
]

/** Behöver chefen godkänna? workdays i arbetsdagar, hoursPerDay = personens arbetsdag (8 h på heltid). */
export function managerNeeds(rule, workdays, hoursPerDay, approvalDays) {
  if (!rule || rule.mode === 'Grundregel') return workdays > approvalDays
  if (rule.mode === 'Automatiskt') return false
  return rule.unit === 'Timmar' ? workdays * hoursPerDay > rule.amount : workdays > rule.amount
}

const num = (n) => String(n).replace('.', ',')

/** Regeln i ord, sett från chefen. */
export function ruleText(rule, approvalDays) {
  if (!rule || rule.mode === 'Grundregel') return `som grundregeln (${approvalDays} arbetsdagar)`
  if (rule.mode === 'Automatiskt') return 'bara notis'
  if (rule.amount <= 0) return 'alltid ditt godkännande'
  const unit = rule.unit === 'Timmar' ? 'timmar' : rule.amount === 1 ? 'dag' : 'dagar'
  return `automatiskt upp till ${num(rule.amount)} ${unit}`
}

/** Ett exempel för raden i Mina godkännanderegler. */
export function ruleExample(rule, approvalDays) {
  if (!rule || rule.mode === 'Grundregel') return `Över ${approvalDays} arbetsdagar godkänner du efter teamledaren`
  if (rule.mode === 'Automatiskt') return `Du får en notis. Teamledaren godkänner över ${approvalDays} arbetsdagar`
  if (rule.amount <= 0) return 'Du godkänner allt, även en halvdag'
  if (rule.unit === 'Timmar') {
    return rule.amount < 4 ? 'Du godkänner även en halvdag' : rule.amount < 8 ? 'Halvdag: automatiskt. Hel dag: du godkänner' : `Upp till ${num(rule.amount / 8)} dagar på heltid: automatiskt`
  }
  return `${num(rule.amount)} ${rule.amount === 1 ? 'dag' : 'dagar'} eller kortare: bara notis till dig`
}

/** Fel i en regel, eller null. */
export function ruleError(rule) {
  if (rule.mode !== 'Grans') return null
  const a = Number(rule.amount)
  if (!Number.isFinite(a) || a < 0) return 'Ange 0 eller mer.'
  if (rule.unit === 'Dagar' && (a > 366 || a * 2 !== Math.floor(a * 2))) return 'Hela eller halva dagar.'
  if (rule.unit === 'Timmar' && (a > 2928 || a !== Math.floor(a))) return 'Hela timmar.'
  return null
}
