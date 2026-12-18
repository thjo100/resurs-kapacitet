import { describe, expect, it } from 'vitest'
import { easter, holidayName, isWorkday, weekNumber, workdays } from './holidays.js'
import { kindLetter, lowest, presence, statusLabel } from './absence.js'

describe('helgdagar', () => {
  it('räknar fram påsk och midsommar som Services/Holidays.cs', () => {
    expect(easter(2027)).toBe('2027-03-28')
    expect(easter(2026)).toBe('2026-04-05')
    expect(holidayName('2027-06-25')).toBe('Midsommarafton')
    expect(holidayName('2027-05-06')).toBe('Kristi himmelsfärds dag')
    expect(isWorkday('2026-12-24')).toBe(false)
    expect(isWorkday('2026-12-23')).toBe(true)
  })
  it('räknar arbetsdagar med halvdagar', () => {
    expect(workdays('2027-07-05', '2027-07-30')).toBe(20)
    expect(workdays('2026-12-21', '2027-01-08')).toBe(10)
    expect(workdays('2027-03-01', '2027-03-02', true)).toBe(1.5)
  })
  it('ger ISO-veckor', () => {
    expect(weekNumber('2027-07-05')).toBe(27)
    expect(weekNumber('2027-01-01')).toBe(53)
    expect(weekNumber('2026-12-28')).toBe(53)
  })
})

describe('frånvaro', () => {
  it('visar Godkänd direkt och bokstäver', () => {
    expect(statusLabel({ status: 'Godkand', autoApproved: true })).toBe('Godkänd direkt')
    expect(statusLabel({ status: 'Vantar' })).toBe('Väntar på godkännande')
    expect(kindLetter('Semester')).toBe('S')
    expect(kindLetter(null)).toBe('L')
  })
  it('räknar på plats per team och dag', () => {
    const people = [{ id: 1, teamId: 1 }, { id: 2, teamId: 1 }, { id: 3, teamId: 1 }]
    const abs = [{ resourceId: 1, startDate: '2027-07-05', endDate: '2027-07-09', status: 'Godkand' },
      { resourceId: 2, startDate: '2027-07-07', endDate: '2027-07-07', status: 'Vantar' },
      { resourceId: 3, startDate: '2027-07-05', endDate: '2027-07-09', status: 'InteGodkand' }]
    const p = presence(people, abs, '2027-07-05', '2027-07-11')
    expect(p[1]['2027-07-05']).toEqual({ present: 2, total: 3 })
    expect(p[1]['2027-07-10']).toBeUndefined()
    expect(lowest(p[1])).toEqual({ day: '2027-07-07', present: 1, total: 3 })
  })
})
