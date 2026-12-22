import { describe, expect, it } from 'vitest'
import { emptyNote, isOpen, levelOf, periodText, searchNotes } from './managerNotes.js'

describe('info från chefen', () => {
  it('visar perioden kort', () => {
    expect(periodText('2026-12-15', '2026-12-28', 2026)).toBe('15 dec – 28 dec')
    expect(periodText('2026-12-22', '2027-01-06', 2026)).toBe('22 dec 2026 – 6 jan 2027')
    expect(periodText('2026-12-23', '2026-12-23', 2026)).toBe('23 dec')
  })
  it('är utfälld tills den bekräftats, och eget val vinner', () => {
    expect(isOpen({ id: 1, requireAck: true, ackAt: null })).toBe(true)
    expect(isOpen({ id: 1, requireAck: true, ackAt: '2026-12-22T10:00:00Z' })).toBe(false)
    expect(isOpen({ id: 1, requireAck: false }, { 1: false })).toBe(false)
  })
  it('söker i rubrik och text', () => {
    const notes = [{ title: 'Julfika', bodyHtml: '<p>glögg</p>' }, { title: 'Tidrapport', bodyHtml: '<p>stänger</p>' }]
    expect(searchNotes(notes, 'GLÖGG', (h) => h.replace(/<[^>]+>/g, ''))).toHaveLength(1)
  })
  it('har rimliga standardvärden', () => {
    expect(emptyNote('2026-12-22').endDate).toBe('2027-01-05')
    expect(levelOf('okänd').key).toBe('Info')
  })
})
