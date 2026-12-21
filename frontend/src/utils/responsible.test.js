import { describe, expect, it } from 'vitest'
import { responsibleBody, responsibleKey, responsibleLabel, responsibleOf, responsibleOptions } from './responsible.js'

const teams = [
  { id: 1, name: 'Team 2', slug: 'integration', color: '#0f9d8a', isActive: true },
  { id: 2, name: 'Team 1', slug: 'plattform', color: '#4f6bed', isActive: true },
  { id: 3, name: 'Gamla teamet', isActive: false },
]
const resources = [
  { id: 5, name: 'Anna Svensson', slug: 'anna-svensson', isActive: true },
  { id: 6, name: 'Åke Slutat', isActive: false },
]

describe('ansvarig för objekt', () => {
  it('blir en nyckel och tillbaka', () => {
    expect(responsibleKey({ responsibleTeamId: 2 })).toBe('team:2')
    expect(responsibleKey({ responsibleResourceId: 5 })).toBe('resource:5')
    expect(responsibleKey({})).toBeNull()
    expect(responsibleBody('team:2')).toEqual({ responsibleTeamId: 2, responsibleResourceId: null })
    expect(responsibleBody('resource:5')).toEqual({ responsibleTeamId: null, responsibleResourceId: 5 })
    expect(responsibleBody(null)).toEqual({ responsibleTeamId: null, responsibleResourceId: null })
  })

  it('grupperar listan på team och resurser och visar inaktiva bara när de är valda', () => {
    const groups = responsibleOptions(teams, resources)
    expect(groups.map((g) => g.group)).toEqual(['Team', 'Resurser'])
    expect(groups[0].options.map((o) => o.label)).toEqual(['Team 1', 'Team 2'])
    expect(groups[1].options.map((o) => o.value)).toEqual(['resource:5'])
    const withOld = responsibleOptions(teams, resources, 'resource:6')
    expect(withOld[1].options.map((o) => o.label)).toEqual(['Anna Svensson', 'Åke Slutat (inaktiv)'])
  })

  it('slår upp namn och adress', () => {
    const t = new Map(teams.map((x) => [x.id, x]))
    const r = new Map(resources.map((x) => [x.id, x]))
    const team = responsibleOf({ responsibleTeamId: 1 }, t, r)
    expect(team).toMatchObject({ kind: 'team', name: 'Team 2', to: '/team/integration' })
    expect(responsibleLabel(team)).toBe('Ansvarigt team')
    const person = responsibleOf({ responsibleResourceId: 5 }, t, r)
    expect(person).toMatchObject({ kind: 'resource', name: 'Anna Svensson', to: '/person/anna-svensson' })
    expect(responsibleLabel(person)).toBe('Ansvarig resurs')
    expect(responsibleOf({}, t, r)).toBeNull()
  })
})
