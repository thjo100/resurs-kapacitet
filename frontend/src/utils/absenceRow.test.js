import { describe, expect, it } from 'vitest'
import { absenceRow, absenceCellText, absenceDetails } from './absenceRow.js'

describe('frånvaroraden på Planering', () => {
  const planned = [
    { month: 2, days: 5, pendingDays: 0, hours: 35, deducted: 35, pendingHours: 0, text: 'Semester 15–19 februari 2027 · godkänd', kinds: ['Semester'] },
    { month: 4, days: 0, pendingDays: 2, hours: 0, pendingHours: 14, text: 'Annan frånvaro 1–2 april 2027 · väntar på godkännande', kinds: ['Annan frånvaro'] },
    { month: 7, days: 20, pendingDays: 0, hours: 140, deducted: 140, pendingHours: 0, text: 'Semester 5–30 juli 2027 · godkänd', kinds: ['Semester'] },
  ]

  it('visas bara när det finns frånvaro och summerar de godkända timmarna', () => {
    expect(absenceRow([]).show).toBe(false)
    const row = absenceRow(planned)
    expect(row.show).toBe(true)
    expect(row.total).toBe(175)
    expect(row.pendingTotal).toBe(14)
    expect(row.months[6].hours).toBe(140)
    expect(row.months[0]).toBeNull()
    expect(row.label).toBe('Frånvaro')
    expect(row.sub).toBe('Semester, Annan frånvaro · från Frånvaro')
  })

  it('heter Ledig utan typ när man inte får se detaljerna', () => {
    const row = absenceRow([{ month: 7, days: 20, pendingDays: 0, hours: 140, text: 'Ledig 5–30 juli 2027 · godkänd' }])
    expect(row.label).toBe('Ledig')
    expect(row.sub).toBe('Från Frånvaro')
  })

  it('cellen visar godkända timmar, väntande inom parentes', () => {
    expect(absenceCellText(planned[0])).toBe('35')
    expect(absenceCellText(planned[1])).toBe('(14)')
    expect(absenceCellText(null)).toBe('')
  })

  it('detaljerna går ihop med kapaciteten och visar för mycket planerat', () => {
    const d = absenceDetails(planned[2], 20, 40)
    expect(d.without).toBe(160)
    expect(d.hours).toBe(140)
    expect(d.deducted).toBe(140)
    expect(d.over).toBe(20)
    expect(d.days).toBe('20 arbetsdagar')
    expect(d.note).toBe('')
  })

  it('förklarar när frånvaron inte drar av något', () => {
    expect(absenceDetails({ ...planned[2], deducted: 0 }, 0, 30).note).toContain('minskar inte mer')
    const part = absenceDetails({ ...planned[2], deducted: 40 }, 0, 0)
    expect(part.note).toContain('minskar med 40 h')
    expect(part.without).toBe(40)
    expect(absenceDetails(planned[2], 100, 30, true).note).toContain('manuell kapacitet')
    expect(absenceDetails(planned[1], 140, 100).note).toContain('2 arbetsdagar väntar')
  })
})
