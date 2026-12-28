import { describe, expect, it } from 'vitest'
import { allocationState, countByState } from './allocation.js'

describe('allocationState', () => {
  it('följer kvar-chipet', () => {
    expect(allocationState(40, 0)).toBe('none')
    expect(allocationState(40, 10)).toBe('partial')
    expect(allocationState(40, 40)).toBe('full')
    expect(allocationState(40, 50)).toBe('over')
  })
  it('uppdrag utan estimat räknas som fördelat, som på kortet', () => {
    expect(allocationState(0, 0)).toBe('full')
  })
  it('räknar per läge', () => {
    expect(countByState(['none', 'none', 'over'])).toEqual({ none: 2, partial: 0, full: 0, over: 1 })
  })
})
