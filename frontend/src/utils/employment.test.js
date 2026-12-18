import { describe, expect, it } from 'vitest'
import {
  capacityForYear,
  cleanPeriods,
  currentPercent,
  monthFactor,
  monthEmploymentNote,
  monthPercents,
  nextChange,
  nextDay,
  percentOn,
  periodText,
  validatePeriods,
  weekdays,
  yearRange,
} from './employment.js'

const settings = { standardCapacity: 160, planningCeilingPercent: 90, monthFactors: Array(12).fill(1) }
const P = (startDate, endDate, percent, note = null) => ({ startDate, endDate, percent, note })

describe('sysselsättning i perioder', () => {
  it('räknar vardagar', () => {
    expect(weekdays(2027, 3)).toHaveLength(23)
    expect(weekdays(2026, 3)).toHaveLength(22)
    expect(weekdays(2026, 3)[0]).toBe('2026-03-02') // 1 mars 2026 är en söndag
    expect(nextDay('2027-02-28')).toBe('2027-03-01')
  })

  it('viktar en period som börjar mitt i en månad på vardagar (exemplet i planen)', () => {
    const r = { employmentPercent: 100 }
    const periods = [P('2027-03-15', null, 75)]
    expect(monthFactor(r, periods, 2027, 3)).toBeCloseTo(1975 / 2300)
    const cap = capacityForYear(r, periods, settings, 2027)
    expect(cap[1]).toBe(144)
    expect(cap[2]).toBe(124)
    expect(cap[3]).toBe(108)
  })

  it('räknar som backend: ordinarie grad utanför perioderna, avvikelse först och anställningens start', () => {
    const r = { employmentPercent: 80 }
    const periods = [P('2027-02-01', '2027-04-30', 50), P('2027-09-01', '2027-09-30', 0)]
    const cap = capacityForYear(r, periods, settings, 2027, [{ month: 5, hours: 20 }])
    expect(cap.slice(0, 5)).toEqual([115, 72, 72, 72, 20])
    expect(cap[8]).toBe(0)

    const s = { ...settings, planningCeilingPercent: 100 }
    const started = capacityForYear({ employmentPercent: 100, startDate: '2026-03-15', endDate: '2026-10-01' }, [], s, 2026)
    expect([started[1], started[2], started[3], started[9], started[10]]).toEqual([0, 87, 160, 7, 0])
  })

  it('ger samma kapacitet som förut utan perioder', () => {
    const s = { standardCapacity: 160, planningCeilingPercent: 90, monthFactors: [1, 1, 1, 1, 1, 0.9, 0.25, 0.9, 1, 1, 1, 0.85] }
    for (const e of [100, 85, 80, 75, 60, 50, 33, 0]) {
      const r = { employmentPercent: e, capacityPerMonth: 152 }
      const before = s.monthFactors.map((f) => Math.round(152 * (e / 100) * (s.planningCeilingPercent / 100) * f))
      expect(capacityForYear(r, [], s, 2027)).toEqual(before)
    }
  })

  it('visar graden i dag, nästa ändring och graden per månad', () => {
    const periods = [P('2027-03-15', '2027-08-31', 75), P('2027-09-01', null, 100)]
    expect(percentOn(80, periods, '2027-03-14')).toBe(80)
    expect(currentPercent(80, periods, '2027-04-01')).toBe(75)
    expect(nextChange(80, periods, '2027-01-10')).toEqual({ date: '2027-03-15', percent: 75 })
    expect(nextChange(80, periods, '2027-04-01')).toEqual({ date: '2027-09-01', percent: 100 })
    expect(nextChange(80, periods, '2027-10-01')).toBeNull()
    expect(nextChange(100, [P('2027-01-01', '2027-01-31', 100)], '2026-12-01')).toBeNull()
    expect(monthPercents(80, periods, 2027).slice(0, 4)).toEqual([80, 80, 77, 75])
    expect(yearRange(80, periods, 2027)).toEqual({ min: 75, max: 100 })
  })

  it('skriver perioden och kontrollerar som backend', () => {
    expect(periodText(P('2027-03-15', null, 75))).toBe('75 % 15 mars 2027 – tills vidare')
    expect(validatePeriods([P('2027-06-01', null, 80), P('2027-01-01', '2027-05-31', 50)])).toBeNull()
    expect(validatePeriods([P('2027-01-01', null, 80), P('2027-06-01', '2027-06-30', 50)])).toMatch(/överlappar/)
    expect(validatePeriods([P('2027-05-01', '2027-04-30', 50)])).toMatch(/slutar före den börjar/)
    expect(validatePeriods([P('2027-05-01', null, 120)])).toMatch(/0–100/)
    expect(validatePeriods([P('', null, 50)])).toMatch(/från-datum/)
    expect(validatePeriods([P('2027-05-01', null, '')])).toMatch(/sysselsättningsgrad/)
    expect(cleanPeriods([{ startDate: '2027-01-01', endDate: '', percent: '60', note: '  Studier  ' }])).toEqual([
      { startDate: '2027-01-01', endDate: null, percent: 60, note: 'Studier' },
    ])
  })
})

describe('markering i planeringen', () => {
  it('ger ingen text när månaden har den ordinarie graden', () => {
    expect(monthEmploymentNote(100, [], 2027, 3, 'mars')).toBeNull()
    expect(monthEmploymentNote(100, [P('2027-05-01', '2027-05-31', 50)], 2027, 3, 'mars')).toBeNull()
  })

  it('beskriver månadens grad och perioderna som gäller', () => {
    const periods = [P('2027-03-15', null, 75, 'Föräldraledighet'), P('2026-01-01', '2026-12-31', 50)]
    expect(monthEmploymentNote(100, periods, 2027, 3, 'mars')).toBe(
      'Sysselsättning 86 % i mars (ordinarie 100 %)\n75 % 15 mars 2027 – tills vidare (Föräldraledighet)',
    )
    expect(monthEmploymentNote(100, periods, 2027, 4)).toBe(
      'Sysselsättning 75 % (ordinarie 100 %)\n75 % 15 mars 2027 – tills vidare (Föräldraledighet)',
    )
  })
})

describe('planerad frånvaro (v1.32)', () => {
  it('drar inte av semestern två gånger', () => {
    const s = { standardCapacity: 160, planningCeilingPercent: 100, monthFactors: [1, 1, 1, 1, 1, 1, 0.25, 1, 1, 1, 1, 1] }
    const cap = capacityForYear({ employmentPercent: 100 }, [], s, 2027, [], [{ month: 7, share: 0.1 }, { month: 8, share: 0.5 }])
    expect(cap[6]).toBe(40)
    expect(cap[7]).toBe(80)
    expect(cap[8]).toBe(160)
  })
})
