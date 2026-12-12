import { describe, expect, it } from 'vitest'
import { filterPeople, freeHours, roleLine, sortPeople } from './people.js'

const t1 = { id: 1, name: 'Team 1' }
const t3 = { id: 3, name: 'Team 3' }
const people = [
  { id: 1, name: 'Kalle Anka', role: 'Systemutvecklare', type: 'Intern', isActive: true, team: t1, skills: ['.NET', 'Vue'], focusAreas: [{ id: 2, name: 'Backend', slug: 'backend', isResponsible: false }], status: null, allocated: [100, 100, 100], capacity: [140, 140, 140] },
  { id: 2, name: 'Erik Lindqvist', role: 'Systemutvecklare', type: 'Konsult', isActive: true, team: t1, skills: ['Angular'], status: 'Ledig i jul', allocated: [0, 0, 0], capacity: [140, 140, 140] },
  { id: 3, name: 'Lisa Berg', role: 'UX-designer', type: 'Intern', isActive: true, team: t3, skills: ['Figma', 'Vue'], focusAreas: [{ id: 9, name: 'UX och tillgänglighet', slug: 'ux', isResponsible: true }, { id: 2, name: 'Backend', slug: 'backend', isResponsible: true }], status: null, allocated: null, capacity: null },
  { id: 4, name: 'Åsa Ström', role: 'Testledare', type: 'Intern', isActive: false, team: null, skills: [], status: null, allocated: [0, 0, 0], capacity: [0, 0, 0] },
]
const names = (list) => list.map((p) => p.name)

describe('Utvecklare', () => {
  it('söker i namn, roll, team, status och kompetenser – alla ord måste finnas', () => {
    expect(names(filterPeople(people, { q: 'vue' }))).toEqual(['Kalle Anka', 'Lisa Berg'])
    expect(names(filterPeople(people, { q: 'vue team 3' }))).toEqual(['Lisa Berg'])
    expect(names(filterPeople(people, { q: 'konsult' }))).toEqual(['Erik Lindqvist'])
    expect(names(filterPeople(people, { q: 'jul' }))).toEqual(['Erik Lindqvist'])
  })

  it('filtrerar på kompetenser: alla valda måste finnas, och andra stavningar räknas lika (v1.16)', () => {
    expect(names(filterPeople(people, { skills: ['Vue'] }))).toEqual(['Kalle Anka', 'Lisa Berg'])
    expect(names(filterPeople(people, { skills: ['vue', 'Figma'] }))).toEqual(['Lisa Berg'])
    expect(names(filterPeople(people, { skills: ['.net', 'VUE'] }))).toEqual(['Kalle Anka'])
    expect(names(filterPeople(people, { skills: ['Vue', 'Angular'] }))).toEqual([])
    expect(names(filterPeople(people, { skills: ['Vue'], team: 1 }))).toEqual(['Kalle Anka'])
  })

  it('filtrerar på team, typ och inaktiva', () => {
    expect(names(filterPeople(people, { team: 3 }))).toEqual(['Lisa Berg'])
    expect(names(filterPeople(people, { team: 'inget' }))).toEqual([])
    expect(names(filterPeople(people, { team: 'inget', inactive: true }))).toEqual(['Åsa Ström'])
    expect(names(filterPeople(people, { type: 'Konsult' }))).toEqual(['Erik Lindqvist'])
  })

  it('räknar ledig tid och sorterar de som döljer beläggningen sist', () => {
    expect(freeHours(people[0])).toBe(120)
    expect(freeHours({ allocated: [180, 0, 0], capacity: [140, 140, 140] })).toBe(280)
    expect(freeHours(people[2])).toBeNull()
    expect(names(sortPeople(people.slice(0, 3), 'ledig'))).toEqual(['Erik Lindqvist', 'Kalle Anka', 'Lisa Berg'])
    expect(names(sortPeople(people, 'namn'))).toEqual(['Erik Lindqvist', 'Kalle Anka', 'Lisa Berg', 'Åsa Ström'])
    expect(names(sortPeople(people, 'team'))).toEqual(['Erik Lindqvist', 'Kalle Anka', 'Lisa Berg', 'Åsa Ström'])
  })

  it('filtrerar på fokusområde och visar områdesansvariga först (v1.17)', () => {
    expect(names(filterPeople(people, { focus: 'backend' }))).toEqual(['Kalle Anka', 'Lisa Berg'])
    expect(names(filterPeople(people, { focus: 'ux' }))).toEqual(['Lisa Berg'])
    expect(names(filterPeople(people, { focus: 'frontend' }))).toEqual([])
    expect(names(filterPeople(people, { q: 'tillgänglighet' }))).toEqual(['Lisa Berg'])
    const backend = filterPeople(people, { focus: 'backend' })
    expect(names(sortPeople(backend, 'namn', 'backend'))).toEqual(['Lisa Berg', 'Kalle Anka'])
    expect(names(sortPeople(backend, 'namn'))).toEqual(['Kalle Anka', 'Lisa Berg'])
    expect(roleLine(people[2])).toBe('UX-designer · UX och tillgänglighet, Backend')
    expect(roleLine(people[1])).toBe('Systemutvecklare')
  })
})
