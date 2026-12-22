import { describe, expect, it } from 'vitest'
import { addDays, day, freeChecks, groupTasks, nothingToHandOver, offsetText, othersDo, ownTasks, phase, pickPeople, templateFor } from './checklists.js'

const task = (x) => ({ role: 'Personen', offsetDays: 0, done: false, notNeeded: false, waiting: false, auto: false, ...x })
const TODAY = '2027-02-10'

describe('checklistor', () => {
  it('räknar datum över månads- och årsskiften', () => {
    expect(addDays('2027-02-01', -14)).toBe('2027-01-18')
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01')
    expect(day('2027-02-01', TODAY)).toBe('1 feb')
    expect(day('2028-02-01', TODAY)).toBe('1 feb 2028')
    expect([offsetText(-14), offsetText(0), offsetText(4)]).toEqual(['−14', '0', '+4'])
  })

  it('grupperar efter tid och hoppar över tomma grupper', () => {
    const g = groupTasks('Borjar', [-3, 0, 6, 7, 28, 90].map((offsetDays) => task({ offsetDays })))
    expect(g.map((x) => [x.title, x.tasks.length])).toEqual([['Före första dagen', 1], ['Första veckan', 2], ['Första månaden', 2], ['Senare', 1]])
    expect(groupTasks('Slutar', [task({ offsetDays: 1 })]).map((x) => x.title)).toEqual(['Efter sista dagen'])
  })

  it('räknar personens egna uppgifter', () => {
    const list = { tasks: [task({ done: true }), task({}), task({ notNeeded: true }), task({ waiting: true }), task({ role: 'Chef' })] }
    expect(ownTasks(list)).toMatchObject({ done: 1, total: 2, allDone: false })
    list.tasks[1].done = true
    expect(ownTasks(list)).toMatchObject({ done: 2, total: 2, allDone: true })
  })

  it('visar vad chefen och teamledaren ordnar, inte kontroller eller klart', () => {
    const list = { tasks: [task({ role: 'Chef', title: 'A' }), task({ role: 'Teamledare', done: true }), task({ role: 'Planerare' }), task({ role: 'Teamledare', offsetDays: -3 })] }
    expect(othersDo(list).map((t) => t.title)).toEqual(['A'])
  })

  it('märker den som börjar, är ny, slutar eller har slutat', () => {
    expect(phase({ startDate: '2027-03-01' }, TODAY).text).toBe('Börjar 1 mar')
    expect(phase({ startDate: '2027-02-01' }, TODAY)).toMatchObject({ key: 'new', title: 'Började 1 feb' })
    expect(phase({ startDate: '2026-01-01' }, TODAY)).toBeNull()
    expect(phase({ endDate: '2027-02-10' }, TODAY).text).toBe('Slutar 10 feb')
    expect(phase({ endDate: '2027-02-09' }, TODAY).text).toBe('Har slutat')
    expect(phase({ endDate: '2027-12-31' }, TODAY)).toBeNull()
    expect(phase({ endDate: '2027-02-09', isActive: false }, TODAY)).toBeNull()
  })

  it('visar förslagen först och söker på namn, roll och team', () => {
    const people = [{ name: 'Anna', suggested: false, teamName: 'Webb' }, { name: 'Bo', suggested: true, role: 'Testare' }]
    expect(pickPeople(people, '').map((p) => p.name)).toEqual(['Bo', 'Anna'])
    expect(pickPeople(people, 'webb').map((p) => p.name)).toEqual(['Anna'])
    expect(pickPeople(people, 'TEST').map((p) => p.name)).toEqual(['Bo'])
  })

  it('väljer mallen för anställningstypen', () => {
    const t = [{ id: 1, resourceType: 'Intern' }, { id: 2, resourceType: 'Konsult' }, { id: 3, resourceType: null }]
    expect(templateFor(t, 'Konsult').id).toBe(2)
    expect(templateFor(t, 'Praktikant').id).toBe(3)
    expect(templateFor([], 'Intern')).toBeNull()
  })

  it('erbjuder bara kontroller av rätt typ som inte redan är med', () => {
    const checks = [{ key: 'chef', kind: 'Borjar' }, { key: 'konto', kind: 'Borjar' }, { key: 'overlamnat', kind: 'Slutar' }]
    expect(freeChecks(checks, 'Borjar', [{ checkKey: 'chef' }]).map((c) => c.key)).toEqual(['konto'])
  })

  it('säger vad som inte behöver lämnas över', () => {
    expect(nothingToHandOver([{ kind: 'timmar' }, { kind: 'team' }])).not.toContain('timmar')
    expect(nothingToHandOver([{ kind: 'timmar' }])).toContain('teamledare')
  })
})
