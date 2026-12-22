// Info från funktionschefen (v1.38): nivåer, perioder och vad som är utfällt. Samma ordning som
// Services/ManagerNotes.cs (Kritiskt, Viktigt, Info). Se docs/plan-info-fran-chefen.md.
import { shortDate } from './absence.js'

export const LEVELS = [
  { key: 'Info', label: 'Info', mark: 'i', hint: 'Står sist bland infon' },
  { key: 'Viktigt', label: 'Viktigt', mark: '▲', hint: 'Står före Info, utfälld tills man läst den' },
  { key: 'Kritiskt', label: 'Kritiskt', mark: '●', hint: 'Står överst med röd kant, utfälld tills man läst den' },
]
export const levelOf = (key) => LEVELS.find((l) => l.key === key) ?? LEVELS[0]

/** "22 dec – 6 jan", med år när perioden går över årsskiftet eller inte gäller i år. */
export function periodText(start, end, thisYear = new Date().getFullYear()) {
  const ys = Number(start.slice(0, 4))
  const ye = Number(end.slice(0, 4))
  const withYear = ys !== thisYear || ye !== thisYear
  if (start === end) return shortDate(start, withYear)
  return `${shortDate(start, withYear && ys !== ye)} – ${shortDate(end, withYear)}`
}

/**
 * Om en info är utfälld. Användarens eget val vinner. Annars är infon utfälld tills den bekräftats
 * (när chefen bett om det), och Info utan bekräftelse är också utfälld.
 */
export function isOpen(note, choices = {}) {
  const own = choices[note.id]
  if (typeof own === 'boolean') return own
  return !(note.requireAck && note.ackAt)
}

/** Tidigare info som matchar sökningen, i rubrik eller text. */
export function searchNotes(notes, query, plain) {
  const q = (query ?? '').trim().toLowerCase()
  if (!q) return notes
  return notes.filter((n) => n.title.toLowerCase().includes(q) || plain(n.bodyHtml).toLowerCase().includes(q))
}

/** Tomt formulär för ny info: från i dag, två veckor framåt. */
export function emptyNote(today) {
  const d = new Date(`${today}T12:00:00`)
  d.setDate(d.getDate() + 14)
  const end = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  return { id: null, title: '', bodyHtml: '', level: 'Info', startDate: today, endDate: end, teamIds: [], requireAck: false }
}
