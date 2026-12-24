import { describe, expect, it } from 'vitest'
import {
  OVERVIEW_SECTIONS,
  normalizeLayout,
  isDefaultLayout,
  moveSection,
  toggleSection,
  overviewRows,
  focusTeam,
  leadTeamIds,
  assignmentInTeam,
} from './overview.js'

const ids = OVERVIEW_SECTIONS.map((s) => s.id)

describe('anpassad översikt', () => {
  it('utan val gäller standardordningen', () => {
    expect(normalizeLayout(null)).toEqual({ order: ids, hidden: [] })
    expect(normalizeLayout('trasigt')).toEqual({ order: ids, hidden: [] })
    expect(isDefaultLayout(null)).toBe(true)
  })

  it('tar bort okända rutor och dubbletter, och lägger nya rutor efter sin föregångare', () => {
    const saved = { order: ['team', 'nyckeltal', 'borttagen', 'team', 'kapacitet'], hidden: ['borttagen', 'kurser'] }
    const l = normalizeLayout(saved)
    expect(l.hidden).toEqual(['kurser'])
    expect(l.order.indexOf('borjar-slutar')).toBe(l.order.indexOf('nyckeltal') + 1)
    expect(l.order).toHaveLength(ids.length)
    expect(new Set(l.order).size).toBe(ids.length)
    // Frånvaro i dag (v1.41) är först i standardordningen och hamnar först även i ett äldre val.
    expect(l.order[0]).toBe('franvaro-idag')
    // koll kommer efter kapacitet i standardordningen
    expect(l.order.indexOf('koll')).toBe(l.order.indexOf('kapacitet') + 1)
  })

  it('flyttar rutor upp och ner, men inte utanför listan', () => {
    const up = moveSection(null, 'team', -1)
    expect(up.order.indexOf('team')).toBe(ids.indexOf('team') - 1)
    expect(moveSection(null, 'franvaro-idag', -1).order).toEqual(ids)
    expect(moveSection(null, 'kurser', 1).order).toEqual(ids)
    expect(isDefaultLayout(moveSection(up, 'team', 1))).toBe(true)
  })

  it('döljer och visar rutor', () => {
    const l = toggleSection(null, 'teknik', false)
    expect(l.hidden).toEqual(['teknik'])
    expect(toggleSection(l, 'teknik', true).hidden).toEqual([])
    expect(overviewRows(l).flatMap((r) => r.ids)).not.toContain('teknik')
  })

  it('ställer två halva rutor bredvid varandra och låter en ensam halv ruta ta hela bredden', () => {
    const rows = overviewRows(null)
    expect(rows.map((r) => r.ids)).toEqual([
      ['franvaro-idag'],
      ['nyckeltal'],
      ['borjar-slutar'],
      ['franvarovyer'],
      ['teknik'],
      ['kapacitet', 'koll'],
      ['team'],
      ['backlogg', 'andringar'],
      ['kurser'],
    ])
    // Utan inloggning finns inte Senaste ändringar: backloggen och kurserna hamnar bredvid varandra.
    const out = overviewRows(null, (id) => id !== 'andringar')
    expect(out.at(-1).ids).toEqual(['backlogg', 'kurser'])
    // En halv ruta mellan två hela står ensam.
    const moved = moveSection(moveSection(null, 'koll', 1), 'koll', 1) // efter team
    expect(overviewRows(moved).map((r) => r.ids)).toContainEqual(['kapacitet'])
  })

  it('teamledaren ser sitt team tills hen väljer något annat', () => {
    const teams = [
      { id: 1, leadUserId: 7 },
      { id: 2, leadUserId: 9 },
      { id: 3, leadUserId: 9 },
    ]
    expect(leadTeamIds(teams, 9)).toEqual([2, 3])
    expect(leadTeamIds(teams, null)).toEqual([])
    expect(focusTeam(undefined, teams, 9)).toBe(2)
    expect(focusTeam(undefined, teams, 5)).toBe(0)
    expect(focusTeam(0, teams, 9)).toBe(0)
    expect(focusTeam(3, teams, 5)).toBe(3)
    // Ett team som har tagits bort gäller inte längre.
    expect(focusTeam(42, teams, 7)).toBe(1)
  })

  it('ett uppdrag hör till teamet via ansvarigt team eller timmar i teamet', () => {
    const team = new Set([1, 2])
    expect(assignmentInTeam(5, { responsibleTeamId: 5 }, [], team)).toBe(true)
    expect(assignmentInTeam(5, null, [{ resourceId: 2, hours: [0, 8] }], team)).toBe(true)
    expect(assignmentInTeam(5, null, [{ resourceId: 2, hours: [0, 0] }], team)).toBe(false)
    expect(assignmentInTeam(5, { responsibleTeamId: 6 }, [{ resourceId: 3, hours: [8] }], team)).toBe(false)
  })
})
