import { describe, expect, it } from 'vitest'
import {
  absenceSuggestions,
  eolSuggestions,
  meetingDay,
  missingHoursSuggestions,
  nextMonths,
  overloadSuggestions,
  snapshot,
  visibleSuggestions,
} from './leadership.js'

const cap = (h) => Array(12).fill(h)
const hours = (m, h) => Array.from({ length: 12 }, (_, i) => (i === m - 1 ? h : 0))

// Team 1: Anna och Erik (160 h var). I februari har de 200 + 160 h planerat = 112 %.
const planning = {
  teams: [
    { id: 1, name: 'Team 1' },
    { id: 2, name: 'Team 2' },
  ],
  resources: [
    { id: 1, name: 'Anna', teamId: 1, isActive: true, capacity: cap(160) },
    { id: 2, name: 'Erik', teamId: 1, isActive: true, capacity: cap(160) },
    { id: 3, name: 'Sara', teamId: 2, isActive: true, capacity: cap(160) },
    { id: 4, name: 'Maja', teamId: 2, isActive: true, capacity: cap(160) },
    { id: 5, name: 'Pelle', teamId: 2, isActive: true, capacity: cap(160) },
  ],
  allocations: [
    { resourceId: 1, assignmentId: 10, hours: hours(2, 200) },
    { resourceId: 2, assignmentId: 10, hours: hours(2, 160) },
  ],
  assignments: [
    { id: 10, name: 'Förvaltning', status: 'Pagaende', estimatedHours: 400, allocatedTotal: 360 },
    { id: 11, name: 'Projekt Nova', status: 'Planerad', estimatedHours: 1000, allocatedTotal: 390, startDate: '2027-01-01' },
    { id: 12, name: 'Klart uppdrag', status: 'Klar', estimatedHours: 100, allocatedTotal: 0 },
    { id: 13, name: 'Backlogg', status: 'Backlogg', estimatedHours: 100, allocatedTotal: 0 },
  ],
}
const plannings = new Map([[2027, planning]])
const months = [
  { year: 2027, month: 1 },
  { year: 2027, month: 2 },
  { year: 2027, month: 3 },
]

describe('ledningsgruppen', () => {
  it('räknar den här och de kommande månaderna, även över årsskiftet', () => {
    expect(nextMonths('2027-01-29')).toEqual(months)
    expect(nextMonths('2026-12-10', 2)).toEqual([
      { year: 2026, month: 12 },
      { year: 2027, month: 1 },
    ])
  })

  it('skriver mötesdagen på svenska', () => {
    expect(meetingDay('2027-01-05', '2027-01-01')).toBe('tisdag 5 januari')
    expect(meetingDay('2027-01-05', '2026-12-29')).toBe('tisdag 5 januari 2027')
  })

  it('föreslår team som är överbelagda, med den värsta månaden', () => {
    const [s, ...rest] = overloadSuggestions(plannings, months, 105)
    expect(rest).toEqual([])
    expect(s.key).toBe('over:1:2027-02')
    expect(s.title).toBe('Team 1 är överbelagt i februari (113 %)')
    expect(s.why).toBe('1 av 2 har mer planerat än kapaciteten.')
    expect(s.link).toEqual({ type: 'Team', id: 1 })
    expect(overloadSuggestions(plannings, months, 0)).toEqual([])
    expect(overloadSuggestions(plannings, months, 120)).toEqual([])
  })

  it('föreslår uppdrag med timmar kvar men inget planerat de kommande månaderna', () => {
    const list = missingHoursSuggestions(plannings, months)
    // Förvaltning har timmar i februari, Klart och Backlogg räknas inte.
    expect(list.map((s) => s.key)).toEqual(['hours:11'])
    expect(list[0].why).toContain('610 h kvar')
  })

  it('föreslår frånvaro som krockar, bara antal och aldrig typen', () => {
    const absences = [
      { resourceId: 3, startDate: '2027-02-15', endDate: '2027-02-19', status: 'Godkand', kind: 'Semester' },
      { resourceId: 4, startDate: '2027-02-15', endDate: '2027-02-17', status: 'Ansokt' },
      // Bara två dagar räknas inte.
      { resourceId: 5, startDate: '2027-02-18', endDate: '2027-02-19', status: 'Godkand' },
    ]
    const [s, ...rest] = absenceSuggestions(absences, planning, '2027-01-25', 34)
    expect(rest).toEqual([])
    expect(s.title).toBe('2 av 3 i Team 2 är lediga vecka 7')
    expect(s.title + s.why).not.toContain('Semester')
    // Ett avslag räknas inte.
    expect(absenceSuggestions(absences.map((a) => ({ ...a, status: 'InteGodkand' })), planning, '2027-01-25', 34)).toEqual([])
    expect(absenceSuggestions(absences, planning, '2027-01-25', 70)).toEqual([])
  })

  it('föreslår teknik som går ur support inom gränsen', () => {
    const rows = [
      { optionId: 1, label: 'Java 17', lifecycle: 'Utgaende', supportEndsOn: '2027-09-30', applications: [{ id: 5, name: 'Ärenden' }] },
      { optionId: 2, label: '.NET 6', lifecycle: 'EjSupporterad', supportEndsOn: '2024-11-12', applications: [{ id: 6, name: 'A' }, { id: 7, name: 'B' }] },
      { optionId: 3, label: 'Vue 3', lifecycle: 'Aktuell', supportEndsOn: '2030-01-01', applications: [{ id: 8, name: 'C' }] },
      { optionId: 4, label: 'Oanvänd', lifecycle: 'EjSupporterad', supportEndsOn: null, applications: [] },
    ]
    const list = eolSuggestions(rows, '2027-01-05', 9)
    expect(list.map((s) => s.title)).toEqual(['.NET 6 har gått ur support', 'Java 17 går ur support 30 sep 2027'])
    expect(list[1].link).toEqual({ type: 'Applikation', id: 5 })
    expect(list[0].link).toBeNull()
    expect(eolSuggestions(rows, '2027-01-05', 0)).toEqual([])
  })

  it('döljer förslag som är på agendan eller fått Inte nu, tills läget ändras', () => {
    const list = [
      { key: 'a', fingerprint: '110' },
      { key: 'b', fingerprint: '5' },
      { key: 'c', fingerprint: '1' },
    ]
    const shown = visibleSuggestions(list, [{ key: 'a', fingerprint: '110' }, { key: 'b', fingerprint: '4' }], [{ suggestionKey: 'c' }])
    expect(shown.map((s) => s.key)).toEqual(['b'])
  })

  it('fryser läget när mötet startar', () => {
    const s = snapshot(plannings, months, [{ resourceId: 1, startDate: '2027-01-04', endDate: '2027-01-04' }], '2027-01-05')
    expect(s).toMatchObject({ month: 'januari', util: 0, unallocated: 750, week: 1, away: 1, people: 5 })
  })
})
