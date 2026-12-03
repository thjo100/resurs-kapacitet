// Hjälpare för teamsidor och personsidor.
import { MONTHS } from './calc.js'
import { toast } from '../store.js'

// Färger att välja mellan för team och omslag (lagras som data, #rrggbb).
export const PAGE_COLORS = ['#4f6bed', '#0f9d8a', '#c2410c', '#7c3aed', '#be185d', '#334155']

/** "DEC", "JAN 2027" – året visas när månaden ligger ett annat år än innevarande. */
export function monthLabel(m, currentYear = new Date().getFullYear()) {
  return m.year === currentYear ? MONTHS[m.month - 1] : `${MONTHS[m.month - 1]} ${m.year}`
}

export async function copyLink(path) {
  const url = new URL(path, window.location.origin).href
  try {
    await navigator.clipboard.writeText(url)
    toast('Länken är kopierad.', { type: 'success' })
  } catch {
    toast(url, { timeout: 8000 })
  }
}

export const sumArr = (a) => (a ?? []).reduce((s, v) => s + (Number(v) || 0), 0)
