// Förslag från användarna (v1.11): namn, ordning och text att kopiera. Samma namn som backend (Services/FeedbackRules.cs).

export const KINDS = { Funktion: 'Ny funktion', Forbattring: 'Förbättring', Fel: 'Fel' }
export const KIND_ORDER = ['Funktion', 'Forbattring', 'Fel']
export const KIND_ICONS = { Funktion: 'sparkles', Forbattring: 'arrow-up', Fel: 'alert' }

export const FB_STATUS = { Ny: 'Ny', Planerad: 'Planerad', Pagaende: 'Pågår', Klar: 'Klar', Avvisad: 'Avvisad' }
export const FB_STATUS_ORDER = ['Ny', 'Planerad', 'Pagaende', 'Klar', 'Avvisad']

export const TITLE_MAX = 120
export const DESCRIPTION_MAX = 4000
export const REPLY_MAX = 2000

/** Förslag som inte är klara eller avvisade. */
export const isOpen = (f) => ['Ny', 'Planerad', 'Pagaende'].includes(f.status)

const day = (iso) => (iso ? String(iso).slice(0, 10) : '')

/** Ett förslag som ett avsnitt i Markdown. */
function section(f) {
  const facts = [
    `- Typ: ${KINDS[f.kind] ?? f.kind}`,
    `- Status: ${FB_STATUS[f.status] ?? f.status}${f.doneInVersion ? ` (klar i ${f.doneInVersion})` : ''}`,
    `- Lämnat av: ${f.submittedBy || 'Anonym'}, ${day(f.createdAt)}`,
    f.page && `- Sida: ${f.page}`,
    f.appVersion && `- Version: ${f.appVersion}`,
  ].filter(Boolean)
  const parts = [`## Förslag #${f.id}: ${f.title}`, facts.join('\n')]
  if (f.description) parts.push(f.description)
  if (f.reply) parts.push(`Svar: ${f.reply}`)
  return parts.join('\n\n')
}

/**
 * Förslagen som Markdown, att klistra in i Claude Code, ett ärende eller ett mejl.
 * Med task: true får texten en inledning som beskriver uppgiften.
 */
export function feedbackMarkdown(list, { task = false } = {}) {
  const items = list ?? []
  if (!items.length) return ''
  const head = task
    ? items.length === 1
      ? 'Implementera förslaget nedan i Resurs & Kapacitet. Följ CLAUDE.md.'
      : `Förslag från användarna av Resurs & Kapacitet (${items.length} st). Implementera dem enligt CLAUDE.md, ett i taget.`
    : `# Förslag (${items.length} st)`
  return [head, ...items.map(section)].join('\n\n') + '\n'
}
