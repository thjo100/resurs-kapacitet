import { describe, expect, it } from 'vitest'
import { changedMonths, monthHours, suggestVacation } from './monthFactors.js'
import { averageWorkdays, plainWorkdaysInMonth, workdayFactor, workdayFactors } from './holidays.js'

describe('arbetsdagar automatiskt (v1.47)', () => {
  it('räknar arbetsdagarna 2027 och snittet', () => {
    expect(Array.from({ length: 12 }, (_, i) => plainWorkdaysInMonth(2027, i + 1))).toEqual([19, 20, 21, 22, 20, 21, 22, 22, 22, 21, 22, 21])
    expect(averageWorkdays(2027)).toBeCloseTo(253 / 12)
    expect(workdayFactor(2027, 1)).toBeCloseTo(19 / (253 / 12))
  })

  it('arbetsdagsfaktorerna summerar till 12, så årets timmar inte ändras', () => {
    for (const y of [2026, 2027, 2028]) expect(workdayFactors(y).reduce((a, b) => a + b, 0)).toBeCloseTo(12)
  })

  it('föreslår semester: bara januari 2027 räknas om', () => {
    const now = [0.85, 1, 1, 1, 1, 0.85, 0, 0.85, 1, 1, 1, 0.85]
    const s = suggestVacation(now, 2027)
    expect(s).toEqual([0.95, 1, 1, 1, 1, 0.85, 0, 0.85, 1, 1, 1, 0.85])
    expect(changedMonths(now, s)).toEqual([0])
  })

  it('timmarna: arbetsdagar gånger det lägsta av semester och kända dagar', () => {
    const f = [0.95, 1, 1, 1, 1, 0.85, 0, 0.85, 1, 1, 1, 0.85]
    const days = [0.974, 1, 0.964, 1, 1, 1, 1, 1, 1, 1, 1, 1]
    const h = monthHours(151.2, f, 2027, true, days)
    expect(h[0]).toBe(129) // 151,2 × 0,90 × 0,95 (klämdagen 0,974 är högre och används inte)
    expect(h[2]).toBe(145) // 151,2 × 0,996 × 0,964
    expect(h[6]).toBe(0)
    expect(monthHours(151.2, f, 2027, false, days)[1]).toBe(151)
  })
})
