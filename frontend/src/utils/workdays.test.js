import { afterEach, describe, expect, it } from 'vitest'
import { dayFactor, dayWeight, isWorkday, offDayName, setWorkdayExceptions, shortenedDay, suggestWorkdays, workdays } from './holidays.js'
import { capacityForYear } from './employment.js'
import { monthSummary } from './workdays.js'

// Avvikande arbetsdagar (v1.35), samma fall som WorkdayTests.cs.
const may2027 = {
  normalHours: 8,
  days: [
    { date: '2027-05-07', hours: 0, name: 'Klämdag' },
    { date: '2027-05-05', hours: 4, name: 'Dagen före Kristi himmelsfärds dag' },
  ],
}
afterEach(() => setWorkdayExceptions())

describe('avvikande arbetsdagar', () => {
  it('klämdag är ingen arbetsdag och förkortad dag väger hälften', () => {
    setWorkdayExceptions(may2027)
    expect(isWorkday('2027-05-07')).toBe(false)
    expect(offDayName('2027-05-07')).toBe('Klämdag')
    expect(isWorkday('2027-05-05')).toBe(true)
    expect(shortenedDay('2027-05-05').hours).toBe(4)
    expect(dayWeight('2027-05-05')).toBe(0.5)
    expect(dayFactor(2027, 5)).toBeCloseTo(148 / 160)
    expect(dayFactor(2027, 6)).toBe(1)
  })

  it('semester över klämdagen tar en dag mindre', () => {
    expect(workdays('2027-05-03', '2027-05-07')).toBe(4)
    setWorkdayExceptions(may2027)
    expect(workdays('2027-05-03', '2027-05-07')).toBe(3)
  })

  it('kapaciteten drar inte av två gånger', () => {
    setWorkdayExceptions(may2027)
    const r = { id: 1, employmentPercent: 100 }
    const full = { standardCapacity: 160, planningCeilingPercent: 100, monthFactors: Array(12).fill(1) }
    expect(capacityForYear(r, [], full, 2027)[4]).toBe(148)
    const lowered = { ...full, monthFactors: [1, 1, 1, 1, 0.9, 1, 1, 1, 1, 1, 1, 1] }
    expect(capacityForYear(r, [], lowered, 2027)[4]).toBe(144)
    expect(capacityForYear(r, [], full, 2027, [], [{ month: 5, share: 0.5 }])[4]).toBe(74)
  })

  it('sammanställer månaden och signalerar när månadsfaktorn också drar ner', () => {
    const [may] = monthSummary(may2027.days, 2027, 8, [1, 1, 1, 1, 0.9])
    expect(may).toMatchObject({ month: 5, bridges: 1, shortened: 1, lost: 12, normal: 160, overlap: true, text: '1 klämdag, 1 förkortad dag' })
    expect(monthSummary(may2027.days, 2027, 8, Array(12).fill(1))[0].overlap).toBe(false)
  })

  it('föreslår samma dagar som servern för 2027', () => {
    const s = suggestWorkdays(2027, 8)
    expect(s.map((d) => `${d.date}:${d.hours}`)).toEqual([
      '2027-01-05:4', '2027-03-25:4', '2027-04-30:4', '2027-05-05:4', '2027-05-07:0', '2027-11-05:4',
    ])
    expect(s.find((d) => d.hours === 0).name).toBe('Klämdag efter Kristi himmelsfärds dag')
  })
})
