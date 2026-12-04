// Livscykel för tekniska val (v1.9). Samma regler som backend (Services/Lifecycles.cs): admin sätter Aktuell,
// Utgående eller Ej supporterad och när supporten upphör. Ett år innan blir värdet utgående och när datumet
// passerats ej supporterat.

export const WARN_MONTHS = 12

export const LIFECYCLES = [
  { value: 'Aktuell', label: 'Aktuell' },
  { value: 'Utgaende', label: 'Utgående' },
  { value: 'EjSupporterad', label: 'Ej supporterad' },
]
export const LC_NAMES = Object.fromEntries(LIFECYCLES.map((l) => [l.value, l.label]))
export const LC_CLASS = { Aktuell: 'lc-ok', Utgaende: 'lc-warn', EjSupporterad: 'lc-bad' }
export const LC_ICON = { Utgaende: 'clock', EjSupporterad: 'alert' }
const RANK = { Aktuell: 0, Utgaende: 1, EjSupporterad: 2 }
export const lcRank = (lc) => RANK[lc] ?? 0

const MONTHS = ['jan', 'feb', 'mar', 'apr', 'maj', 'jun', 'jul', 'aug', 'sep', 'okt', 'nov', 'dec']

const pad = (n) => String(n).padStart(2, '0')
const iso = (d) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`

/** Dagens datum som ÅÅÅÅ-MM-DD (lokal tid). */
export const todayIso = () => iso(new Date())

function addMonths(isoDate, months) {
  const [y, m, d] = isoDate.split('-').map(Number)
  const date = new Date(y, m - 1 + months, 1)
  // Som DateOnly.AddMonths: sista dagen i månaden om dagen inte finns.
  const last = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate()
  date.setDate(Math.min(d, last))
  return iso(date)
}

/** Livscykeln som gäller i dag: den som är satt, eller strängare om supportslutet är nära eller passerat. */
export function effectiveLifecycle(set, endsOn, today = todayIso()) {
  if (endsOn) {
    if (endsOn <= today) return 'EjSupporterad'
    if (endsOn <= addMonths(today, WARN_MONTHS) && (set ?? 'Aktuell') === 'Aktuell') return 'Utgaende'
  }
  return set ?? 'Aktuell'
}

/** "nov 2026" */
export const monthText = (endsOn) => {
  if (!endsOn) return ''
  const [y, m] = endsOn.split('-').map(Number)
  return `${MONTHS[m - 1]} ${y}`
}

/** Kort text: "Ej supporterad sedan nov 2026", "Utgående, support upphör apr 2027", "Utgående enligt beslut". */
export function describeLifecycle(effective, endsOn, today = todayIso()) {
  if (effective === 'EjSupporterad') return endsOn && endsOn <= today ? `Ej supporterad sedan ${monthText(endsOn)}` : 'Ej supporterad'
  if (effective === 'Utgaende') return endsOn ? `Utgående, support upphör ${monthText(endsOn)}` : 'Utgående enligt beslut'
  return endsOn ? `Aktuell, support till ${monthText(endsOn)}` : 'Aktuell'
}

/** Namnet på ett tekniskt val i varningar: "Node-version 20" när värdet bara är ett versionsnummer. */
export const optionLabel = (fieldName, value) => (/^[0-9]/.test(value ?? '') ? `${fieldName} ${value}` : value)

/** "A", "A och B", "A, B och C" */
export const listText = (items) =>
  items.length <= 1 ? items.join('') : `${items.slice(0, -1).join(', ')} och ${items[items.length - 1]}`

const NUMBER_WORDS = ['noll', 'ett', 'två', 'tre', 'fyra', 'fem', 'sex', 'sju', 'åtta', 'nio', 'tio']
export const numberWord = (n) => NUMBER_WORDS[n] ?? String(n)

/**
 * Livscykel per fält och värde ur /api/applications/fields: Map fältId → Map(värde i gemener → option).
 * Bara listfält. Option har effective och text från servern.
 */
export function lifecycleIndex(fields) {
  const map = new Map()
  for (const f of fields ?? []) {
    if (f.type !== 'Lista') continue
    map.set(f.id, new Map((f.options ?? []).map((o) => [o.value.toLowerCase(), { ...o, fieldName: f.name }])))
  }
  return map
}

/** Värdets option om den inte är aktuell, annars null. */
export function lifecycleOf(index, fieldId, value) {
  if (!value) return null
  const o = index.get(fieldId)?.get(String(value).toLowerCase())
  return o && o.effective && o.effective !== 'Aktuell' ? o : null
}

/**
 * Varningstext för en applikation med tekniska val som inte längre supporteras:
 * "E-tjänster kör Vue 2 och Node-version 20, som inte längre supporteras." eller, med fler än två,
 * "Ärendehantering kör tre tekniska val som inte längre supporteras."
 */
export function unsupportedText(appName, labels) {
  if (labels.length > 2) return `${appName} kör ${numberWord(labels.length)} tekniska val som inte längre supporteras.`
  return `${appName} kör ${listText(labels)}, som inte längre supporteras.`
}
