import { describe, expect, it } from 'vitest'
import { isRelevant, matchOf, needBoxes, needsText, rankPeople, reasons, summary } from './match.js'

const needs = [
  { skillId: 1, name: '.NET', required: true },
  { skillId: 4, name: 'Vue', required: false },
  { skillId: 2, name: 'OpenID Connect', required: true },
  { skillId: 5, name: 'SQL Server', required: false },
]
const people = [
  { resourceId: 1, name: 'Maria Ek', skillIds: [1, 4, 5], free: 420, wishes: [] },
  { resourceId: 2, name: 'Johan Strand', skillIds: [1, 2, 5], free: 140, wishes: [{ kind: 'Mer', text: 'Vue', on: 'Vue 3 i X' }] },
  { resourceId: 3, name: 'Anna Lind', skillIds: [1, 2, 4], free: 310, wishes: [], experience: { hours: 220, assignment: 'Säkerhet', application: 'X' } },
  { resourceId: 4, name: 'Sara Berg', skillIds: [1, 2], free: -20, wishes: [{ kind: 'VillInte', text: 'Frontend', on: 'Vue 3 i X' }] },
  { resourceId: 5, name: 'Bo Ek', skillIds: [], free: 600, wishes: [] },
]

describe('needsText', () => {
  it('räknar Måste och Bra att ha', () => {
    expect(needsText(needs)).toBe('2 Måste · 2 Bra att ha')
    expect(needsText([{ skillId: 1, name: 'A', required: false }])).toBe('1 Bra att ha')
    expect(needsText([])).toBe('')
  })
})

describe('matchOf', () => {
  it('räknar det personen har och vilka Måste som saknas', () => {
    expect(matchOf(people[0], needs)).toEqual({ must: 1, mustTotal: 2, nice: 2, niceTotal: 2, hasAllMust: false, missing: ['OpenID Connect'], score: 0 })
    expect(matchOf(people[1], needs).score).toBe(1)
    expect(matchOf(people[3], needs).score).toBe(-1)
    // Utan Måste har alla "alla Måste".
    expect(matchOf(people[4], []).hasAllMust).toBe(true)
  })
})

describe('rankPeople', () => {
  it('Bäst matchning: alla Måste, flest Bra att ha, önskemål, ledig tid', () => {
    expect(rankPeople(people, needs).map((p) => p.name)).toEqual(['Johan Strand', 'Anna Lind', 'Sara Berg', 'Maria Ek', 'Bo Ek'])
  })
  it('Mest ledig tid och Namn', () => {
    expect(rankPeople(people, needs, { sort: 'free' }).map((p) => p.name)[0]).toBe('Bo Ek')
    expect(rankPeople(people, needs, { sort: 'name' }).map((p) => p.name)).toEqual(['Anna Lind', 'Bo Ek', 'Johan Strand', 'Maria Ek', 'Sara Berg'])
  })
  it('ledig tid kan räknas av anroparen', () => {
    const ranked = rankPeople(people, [], { sort: 'free', free: (p) => -p.free })
    expect(ranked[0].name).toBe('Sara Berg')
    expect(ranked[0].freeHours).toBe(20)
  })
  it('isRelevant: något behov, önskemål eller erfarenhet', () => {
    const ranked = rankPeople(people, needs)
    expect(ranked.filter(isRelevant).map((p) => p.name)).not.toContain('Bo Ek')
  })
})

describe('reasons och summary', () => {
  it('chips i ordning: kompetenser, saknade Måste, erfarenhet, fokus, önskemål', () => {
    const p = { ...people[0], focus: ['Frontend'], experience: { hours: 10, assignment: 'Y', application: 'X' }, wishes: [{ kind: 'Mer', text: 'Vue', on: 'Vue 3 i X' }, { kind: 'Mer', text: 'Vue', on: 'X' }] }
    expect(reasons(p, needs).map((r) => r.text)).toEqual(['.NET', 'Saknar OpenID Connect', 'Vue', 'SQL Server', 'Jobbat med appen', 'Fokus: Frontend', 'Vill mer: Vue'])
    expect(reasons(p, needs, { withSkills: false }).map((r) => r.kind)).toEqual(['experience', 'focus', 'wish-plus'])
  })
  it('rutorna och sammanfattningen', () => {
    expect(needBoxes(people[2], needs).map((b) => `${b.name}:${b.required ? 'M' : 'B'}:${b.has ? 1 : 0}`)).toEqual([
      '.NET:M:1',
      'OpenID Connect:M:1',
      'Vue:B:1',
      'SQL Server:B:0',
    ])
    expect(summary(people[2], needs)).toBe('Har .NET, OpenID Connect och Vue. Saknar SQL Server. Har haft 220 h på Säkerhet.')
  })
})
