// Frånvaroraden på Planering (v1.46): godkänd och väntande frånvaro per månad, under personens uppdrag.
// hours = frånvarons planeringsbara timmar (hur länge personen är borta), deducted = hur mycket kapaciteten faktiskt
// minskar. Månadsfaktorn kan redan räkna med ledighet (t.ex. juli), då dras bara skillnaden av, aldrig två gånger.
// Raden är bara upplysning och räknas inte in i beläggningen, eftersom kapaciteten redan är nedräknad. Servern lämnar bara ut typen och väntande frånvaro
// till dem som får se detaljerna om personen; andra får godkänd frånvaro som Ledig.

const days = (n) => String(n).replace('.', ',')

/** Månaderna 0–11 med frånvaro (null där ingen finns) och det som visas i radens namncell. */
export function absenceRow(planned) {
  const months = Array.from({ length: 12 }, () => null)
  for (const p of planned ?? []) {
    if (p.month >= 1 && p.month <= 12 && (p.days > 0 || p.pendingDays > 0)) months[p.month - 1] = p
  }
  const kinds = [...new Set(months.flatMap((p) => p?.kinds ?? []))]
  return {
    show: months.some(Boolean),
    months,
    kinds,
    label: kinds.length ? 'Frånvaro' : 'Ledig',
    sub: kinds.length ? `${kinds.join(', ')} · från Frånvaro` : 'Från Frånvaro',
    total: months.reduce((s, p) => s + (p?.hours ?? 0), 0),
    pendingTotal: months.reduce((s, p) => s + (p?.pendingHours ?? 0), 0),
  }
}

/** Texten i cellen: godkända timmar, eller väntande inom parentes. */
export function absenceCellText(p) {
  if (!p) return ''
  if (p.days > 0) return String(p.hours ?? 0)
  return `(${p.pendingHours ?? 0})`
}

/** Raderna i detaljrutan för en månad. capacity = kapaciteten efter frånvaro, allocated = planerat på uppdrag. */
export function absenceDetails(p, capacity, allocated, override = false) {
  if (!p) return null
  const hours = p.hours ?? 0
  const deducted = override ? 0 : p.deducted ?? 0
  const lines = (p.text ?? '').split('\n').filter(Boolean)
  const free = capacity - allocated
  let note = ''
  if (override) note = 'En manuell kapacitet gäller den här månaden, så frånvaron drar inte av något.'
  // Små skillnader beror bara på avrundning och månadsfaktorer nära 1, de förklaras inte.
  else if (p.days > 0 && deducted < hours * 0.9)
    note = deducted
      ? `Månadsfaktorn räknar redan med en del ledighet, så kapaciteten minskar med ${deducted} h. Inget dras av två gånger.`
      : 'Månadsfaktorn räknar redan med minst så mycket ledighet, så kapaciteten minskar inte mer. Inget dras av två gånger.'
  if (p.pendingDays > 0) note = [note, `${days(p.pendingDays)} arbetsdagar väntar på godkännande och dras inte av än${p.pendingHours ? ` (skulle bli −${p.pendingHours} h)` : ''}.`].filter(Boolean).join(' ')
  return {
    lines,
    days: p.days > 0 ? `${days(p.days)} ${p.days === 1 ? 'arbetsdag' : 'arbetsdagar'}` : '',
    without: capacity + deducted,
    hours,
    deducted,
    capacity,
    allocated,
    over: free < 0 ? -free : 0,
    note,
  }
}
