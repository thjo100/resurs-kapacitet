import { describe, expect, it } from 'vitest'
import { managerNeeds, ruleError, ruleExample, ruleText } from './absenceRules.js'

describe('chefens godkännanderegler', () => {
  it('följer grundregeln utan regel', () => {
    expect(managerNeeds(null, 3, 8, 3)).toBe(false)
    expect(managerNeeds({ mode: 'Grundregel' }, 4, 8, 3)).toBe(true)
  })
  it('räknar gränsen i dagar och timmar', () => {
    expect(managerNeeds({ mode: 'Grans', amount: 0, unit: 'Dagar' }, 0.5, 8, 3)).toBe(true)
    expect(managerNeeds({ mode: 'Grans', amount: 5, unit: 'Dagar' }, 5, 8, 3)).toBe(false)
    expect(managerNeeds({ mode: 'Grans', amount: 4, unit: 'Timmar' }, 0.5, 8, 3)).toBe(false)
    expect(managerNeeds({ mode: 'Grans', amount: 4, unit: 'Timmar' }, 1, 8, 3)).toBe(true)
    expect(managerNeeds({ mode: 'Automatiskt' }, 50, 8, 3)).toBe(false)
  })
  it('beskriver regeln i ord', () => {
    expect(ruleText({ mode: 'Grans', amount: 0, unit: 'Dagar' }, 3)).toBe('alltid ditt godkännande')
    expect(ruleText({ mode: 'Grans', amount: 4, unit: 'Timmar' }, 3)).toBe('automatiskt upp till 4 timmar')
    expect(ruleText(null, 3)).toBe('som grundregeln (3 arbetsdagar)')
    expect(ruleExample({ mode: 'Grans', amount: 4, unit: 'Timmar' }, 3)).toBe('Halvdag: automatiskt. Hel dag: du godkänner')
  })
  it('stoppar ogiltiga gränser', () => {
    expect(ruleError({ mode: 'Grans', amount: 1.3, unit: 'Dagar' })).toBe('Hela eller halva dagar.')
    expect(ruleError({ mode: 'Grans', amount: 2.5, unit: 'Timmar' })).toBe('Hela timmar.')
    expect(ruleError({ mode: 'Grans', amount: 1.5, unit: 'Dagar' })).toBeNull()
  })
})
