import { describe, expect, it } from 'vitest'
import {
  DEFAULT_MAIN,
  DEFAULT_SIDE,
  normalizeTeamLayout,
  teamLayoutError,
  isDefaultTeamLayout,
  moveBlock,
  switchColumn,
  addBox,
  removeBox,
  MAX_BOXES,
} from './teamLayout.js'

describe('teamsidans upplägg', () => {
  it('utan upplägg gäller standard', () => {
    expect(normalizeTeamLayout(null)).toEqual({ main: DEFAULT_MAIN, side: DEFAULT_SIDE, boxes: [] })
    expect(isDefaultTeamLayout(undefined)).toBe(true)
  })

  it('samma regler som servern: nya rutor sist i sin spalt, okända och dubbletter bort', () => {
    const l = normalizeTeamLayout({ main: ['kontakt', 'okänd', 'kontakt'], side: ['medlemmar'], boxes: [{ id: 'egen-2', title: 'Rutiner' }, { id: 'trasig' }] })
    expect(l.main).toEqual(['kontakt', 'om-oss', 'uppdrag', 'applikationer', 'teknik', 'egen-2'])
    expect(l.side).toEqual(['medlemmar', 'kompetenser', 'onskemal', 'lankar', 'bestall'])
    expect(l.boxes).toHaveLength(1)
  })

  it('flyttar inom spalten och mellan spalterna', () => {
    expect(moveBlock(null, 'medlemmar', -1).main.slice(0, 2)).toEqual(['medlemmar', 'om-oss'])
    expect(moveBlock(null, 'om-oss', -1).main).toEqual(DEFAULT_MAIN)
    const s = switchColumn(null, 'kompetenser')
    expect(s.side).not.toContain('kompetenser')
    expect(s.main.at(-1)).toBe('kompetenser')
    expect(isDefaultTeamLayout(switchColumn(s, 'kompetenser'))).toBe(false) // hamnar sist i sidospalten
  })

  it('lägger till och tar bort egna rutor', () => {
    let l = addBox(null)
    expect(l.main[0]).toBe('egen-1')
    expect(teamLayoutError(l)).toMatch(/rubrik/)
    l.boxes[0].title = 'Veckans fokus'
    expect(teamLayoutError(l)).toBe('')
    l = addBox(l)
    expect(l.boxes.map((b) => b.id)).toEqual(['egen-1', 'egen-2'])
    l = removeBox(l, 'egen-1')
    expect(l.main).not.toContain('egen-1')
    expect(addBox(l).boxes.map((b) => b.id)).toEqual(['egen-2', 'egen-1'])
    const many = { boxes: Array.from({ length: MAX_BOXES + 1 }, (_, i) => ({ id: `egen-${i + 1}`, title: 'x' })) }
    expect(teamLayoutError(many)).toMatch(/Högst/)
  })
})
