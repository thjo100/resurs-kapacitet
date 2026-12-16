// Medarbetarsamtal (v1.28): texter och export som görs i webbläsaren. Se docs/plan-medarbetarsamtal.md.

export const STATUS = {
  Forbereder: 'Förbereder',
  Delat: 'Delat',
  Genomfort: 'Genomfört',
  Overens: 'Överens',
  Uppfoljt: 'Uppföljt',
}

export const ACTION_STATUS = { Planerad: 'Planerad', Pagar: 'Pågår', Klar: 'Klar', Struken: 'Struken' }
export const OWNERS = ['Medarbetaren', 'Chefen', 'Båda']

/** Skalan för uppdragen: Hur gick det? */
export const RATING = { 1: 'Gick inte som tänkt', 2: 'Delvis', 3: 'Som väntat', 4: 'Bra', 5: 'Över förväntan' }

export const SEVERITY = { Medel: 'Medel', Hog: 'Hög', Kritisk: 'Kritisk' }

/** Grupper som inte tas med i mejl och export om personen inte väljer det (beslut 7a). */
export const SENSITIVE_GROUPS = ['Mående', 'Mjuka värden']

/** mailto: har en längdgräns i många mejlprogram. Texten kortas så att hela länken ryms. */
export const MAILTO_LIMIT = 2000

const fmtDay = (d) => (d ? String(d).slice(0, 10) : '')

/**
 * Den korta texten i mejlet (beslut 6b): överenskommelserna, valda delar i korthet och kontrollsumman.
 * include: { answers: bool, mood: bool }.
 */
export function mailBody(conv, include = {}) {
  const lines = []
  lines.push(`${conv.period.name} – ${conv.resourceName}`)
  lines.push(`Medarbetare: ${conv.employeeName}. Chef: ${conv.managerName}.`)
  if (conv.scheduledAt) lines.push(`Samtalet: ${fmtDay(conv.scheduledAt)}`)
  lines.push('')
  lines.push('Överenskommelser')
  const actions = conv.actions.filter((a) => a.status !== 'Struken')
  if (!actions.length) lines.push('- Inga överenskommelser.')
  for (const a of actions)
    lines.push(`- ${a.text} (${[a.owner, fmtDay(a.dueOn), ACTION_STATUS[a.status] ?? a.status].filter(Boolean).join(', ')})`)
  if (include.answers) {
    const byId = new Map(conv.questions.map((q) => [q.id, q]))
    const parts = []
    for (const ans of conv.answers) {
      const q = byId.get(ans.questionId)
      if (!q || (!include.mood && SENSITIVE_GROUPS.includes(q.group))) continue
      if (q.kind === 'Checklista' || q.audience === 'Chef') continue
      const value = ans.value != null && q.kind === 'Skala' ? `${ans.value}/5` : ''
      const text = [value, ans.text].filter(Boolean).join(' · ')
      if (text) parts.push(`- ${q.text}: ${text}`)
    }
    if (parts.length) lines.push('', 'I korthet', ...parts)
  }
  lines.push('', `Kontrollsumma: ${conv.checksumShort ?? '–'}`)
  lines.push('Hela sammanfattningen finns i den bifogade filen (Excel eller PDF).')
  return lines.join('\n')
}

/** mailto-länken. Texten kortas med "…se bifogad fil" om länken blir för lång. */
export function mailtoLink(to, subject, body, limit = MAILTO_LIMIT) {
  const make = (b) =>
    `mailto:${to.map(encodeURIComponent).join(',')}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(b)}`
  let link = make(body)
  if (link.length <= limit) return { link, shortened: false }
  const suffix = '\n…se bifogad fil'
  let lo = 0
  let hi = body.length
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2)
    if (make(body.slice(0, mid) + suffix).length <= limit) lo = mid
    else hi = mid - 1
  }
  link = make(body.slice(0, lo) + suffix)
  return { link, shortened: true }
}

export const mailSubject = (conv) => `${conv.period.name} – ${conv.resourceName} – sammanfattning`

/** Frågorna i grupper, i mallens ordning. */
export function groupQuestions(questions) {
  const groups = []
  for (const q of questions) {
    let g = groups.find((x) => x.name === q.group)
    if (!g) groups.push((g = { name: q.group, questions: [] }))
    g.questions.push(q)
  }
  return groups
}

/** Svaret från medarbetaren eller chefen på en fråga. */
export const answerOf = (conv, questionId, author) =>
  conv.answers.find((a) => a.questionId === questionId && a.author === author) ?? null

/** Var i flödet samtalet är, som steg 1–5. */
export const STEPS = ['Förbered', 'Dela', 'Samtal', 'Överens', 'Följ upp']
export function stepOf(conv) {
  if (conv.status === 'Uppfoljt') return 5
  if (conv.status === 'Overens') return 4
  if (conv.status === 'Genomfort') return 3
  if (conv.sharedByEmployeeAt || conv.sharedByManagerAt) return 2
  return 1
}
