// Samma fall som backend/tests/ResursKapacitet.Tests/WishTests.cs (WishMatchTests).
import { describe, expect, it } from 'vitest'
import { groupMatches, matchWish, moreTags, teamWishes, wantsMore, wishMatches, wishScore, wishTarget } from './wishes.js'

const target = wishTarget({ name: 'Byt CMS på webben' }, [
  {
    id: 10,
    name: 'Ärendehantering',
    values: [
      { field: 'Ramverk', type: 'Lista', value: '.NET 10' },
      { field: 'JS-ramverk', type: 'Lista', value: 'Vue 3' },
      { field: 'Node-version', type: 'Lista', value: '22' },
      { field: 'Container', type: 'Lista', value: 'Ja' },
      { field: 'Dokumentation', type: 'Lank', value: 'https://wiki/arende' },
    ],
  },
  {
    id: 11,
    name: 'Intranät',
    values: [
      { field: 'JS-ramverk', type: 'Lista', value: 'React 18' },
      { field: 'Container', type: 'Lista', value: 'Nej' },
    ],
  },
])

const lookup = {
  skills: [
    { id: 1, name: 'Vue', aliases: ['Vue.js'] },
    { id: 2, name: 'Kubernetes', aliases: ['Container'] },
    { id: 3, name: 'React', aliases: [] },
  ],
  nodeSkills: new Map([[100, [3]]]),
  nodeTitles: new Map([[100, 'Frontend/klient']]),
}

const match = (text, extra = {}) => matchWish({ kind: 'Mer', text, ...extra }, target, lookup)

describe('matchWish', () => {
  it.each([
    ['Vue', 'Vue 3 i Ärendehantering'],
    ['vue', 'Vue 3 i Ärendehantering'],
    ['.NET', '.NET 10 i Ärendehantering'],
    ['net 10', '.NET 10 i Ärendehantering'],
    ['Node', 'Node-version 22 i Ärendehantering'],
    ['Container', 'Container i Ärendehantering'],
    ['CMS', 'uppdragets namn'],
    ['Ärendehantering', 'Ärendehantering'],
    ['React', 'React 18 i Intranät'],
    ['Java', null],
    ['Vue 2', null],
    ['Ja', null],
    ['https', null],
  ])('%s → %s', (text, expected) => {
    expect(match(text)).toBe(expected)
  })

  it('räknar kompetensernas andra stavningar och områdenas kopplade kompetenser', () => {
    expect(match('Vue.js')).toBe('Vue 3 i Ärendehantering')
    expect(match('Något annat', { skillId: 1 })).toBe('Vue 3 i Ärendehantering')
    expect(match('Kubernetes')).toBe('Container i Ärendehantering')
    expect(match('Frontend/klient', { nodeId: 100 })).toBe('React 18 i Intranät')
  })

  it('matchar applikationen på id och räknar inte Kan hålla kurser i', () => {
    expect(match('Gamla namnet', { applicationId: 11 })).toBe('Intranät')
    expect(match('Gamla namnet', { applicationId: 99 })).toBeNull()
    const matches = wishMatches(
      [
        { kind: 'Mer', text: 'Vue' },
        { kind: 'ByggaUpp', text: 'React' },
        { kind: 'VillInte', text: 'CMS' },
        { kind: 'HallaKurs', text: 'Vue' },
        { kind: 'Mindre', text: 'Java' },
      ],
      target,
      lookup,
    )
    expect(matches.map((m) => m.text)).toEqual(['Vue', 'React', 'CMS'])
    expect(wishScore(matches)).toBe(1)
  })
})

describe('sammanställningar', () => {
  const people = [
    { resourceId: 1, name: 'Anna', slug: 'anna', wishes: [{ kind: 'Mer', text: 'Vue' }, { kind: 'VillInte', text: 'CMS' }] },
    { resourceId: 2, name: 'Bo', slug: 'bo', wishes: [{ kind: 'Mer', text: 'vue' }, { kind: 'Mer', text: 'GIS' }] },
    { resourceId: 3, name: 'Cecilia', slug: 'cecilia', wishes: [{ kind: 'Mindre', text: 'GIS' }] },
  ]

  it('grupperar teamets önskemål per lista med flest först', () => {
    const groups = teamWishes(people)
    expect(groups.map((g) => g.kind)).toEqual(['Mer', 'Mindre', 'VillInte'])
    expect(groups[0].tags.map((t) => [t.text, t.people.length])).toEqual([
      ['Vue', 2],
      ['GIS', 1],
    ])
  })

  it('ger märkena för filtret Vill göra mer av och vilka som har dem', () => {
    expect(moreTags(people).map((t) => [t.key, t.count])).toEqual([
      ['vue', 2],
      ['gis', 1],
    ])
    expect([...wantsMore(people, 'gis')]).toEqual([2])
  })

  it('grupperar matchningar med positiva först och utan dubbletter', () => {
    const groups = groupMatches([
      { kind: 'VillInte', text: 'CMS', on: 'uppdragets namn' },
      { kind: 'Mer', text: 'Vue', on: 'Vue 3 i X' },
      { kind: 'Mer', text: 'vue', on: 'Vue 3 i X' },
    ])
    expect(groups.map((g) => [g.kind, g.items.length])).toEqual([
      ['Mer', 1],
      ['VillInte', 1],
    ])
  })
})
