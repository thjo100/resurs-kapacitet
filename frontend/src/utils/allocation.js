// Fördelningsläge för ett uppdrag (v1.44.7), samma gränser som kvar-chipet på backloggkortet.
// none = inget fördelat, partial = delvis, full = fullt fördelat, over = mer än estimatet.

export const ALLOCATION_STATES = [
  { key: 'none', label: 'Inget fördelat' },
  { key: 'partial', label: 'Delvis fördelat' },
  { key: 'full', label: 'Fördelat' },
  { key: 'over', label: 'Överfördelat' },
]

/** Läget utifrån estimat och fördelade timmar. */
export function allocationState(estimated, allocated) {
  const remaining = estimated - allocated
  if (remaining < 0) return 'over'
  if (remaining === 0) return 'full'
  return allocated > 0 ? 'partial' : 'none'
}

/** Antal uppdrag per läge, för siffrorna på filterknapparna. */
export function countByState(states) {
  const out = { none: 0, partial: 0, full: 0, over: 0 }
  for (const s of states) out[s]++
  return out
}
