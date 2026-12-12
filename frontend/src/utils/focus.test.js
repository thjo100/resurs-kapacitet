import { describe, expect, it } from 'vitest'
import { moveId, peopleCount, responsibleCandidates } from './focus.js'

describe('Fokusområden', () => {
  it('flyttar ett område upp och ned', () => {
    expect(moveId([1, 2, 3], 2, -1)).toEqual([2, 1, 3])
    expect(moveId([1, 2, 3], 2, 1)).toEqual([1, 3, 2])
    expect(moveId([1, 2, 3], 1, -1)).toBeNull()
    expect(moveId([1, 2, 3], 3, 1)).toBeNull()
    expect(moveId([1, 2, 3], 9, 1)).toBeNull()
  })

  it('föreslår först de som har området som fokus, och visar inte inaktiva som inte redan är ansvariga', () => {
    const people = [
      { id: 1, name: 'Örjan Ek', role: 'Systemutvecklare', isActive: true, team: { name: 'Team 1' }, focusAreas: [] },
      { id: 2, name: 'Anna Svensson', role: 'Lösningsarkitekt', isActive: true, team: { name: 'Team 1' }, focusAreas: [] },
      { id: 3, name: 'Sara Nilsson', role: 'Testledare', isActive: true, team: { name: 'Team 2' }, focusAreas: [{ id: 7 }] },
      { id: 4, name: 'Bo Inaktiv', role: 'Systemutvecklare', isActive: false, focusAreas: [{ id: 7 }] },
      { id: 5, name: 'Cia Inaktiv', role: 'Systemutvecklare', isActive: false, focusAreas: [] },
    ]
    const area = { id: 7, responsible: [{ id: 5, name: 'Cia Inaktiv' }] }
    expect(responsibleCandidates(people, area).map((p) => p.id)).toEqual([3, 2, 5, 1])
    expect(responsibleCandidates(people, area, 'team 1').map((p) => p.id)).toEqual([2, 1])
    expect(responsibleCandidates(people, area, 'test').map((p) => p.id)).toEqual([3])
  })

  it('skriver antal personer', () => {
    expect(peopleCount(1)).toBe('1 person')
    expect(peopleCount(0)).toBe('0 personer')
  })
})
