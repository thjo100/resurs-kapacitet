import { describe, expect, it } from 'vitest'
import { AUDIENCES, GUIDES, countFor, findGuide, rolesOf, stepApplies } from './guides.js'

const lasare = { role: 'Lasare', extraRoles: [] }
const kalle = { role: 'Teammedlem', extraRoles: [], resourceSlug: 'kalle-anka' }
const anna = { role: 'Planerare', extraRoles: ['Utbildningssamordnare'], resourceSlug: 'anna' }
const chef = { role: 'Teammedlem', extraRoles: ['Funktionschef'], resourceSlug: 'chef' }
const admin = { role: 'Admin', extraRoles: [] }

describe('Kom igång', () => {
  it('har guiderna med unika adresser och kända målgrupper, Börja här först', () => {
    expect(GUIDES.map((g) => g.slug)).toEqual(['start', 'planering', 'franvaro', 'kompetens', 'medarbetarsamtal', 'info', 'ledningsgrupp', 'checklistor', 'admin'])
    for (const g of GUIDES) {
      expect(g.steps.length).toBeGreaterThan(3)
      for (const s of g.steps) for (const k of s.who ?? []) expect(AUDIENCES[k], `${g.slug}: ${s.title}`).toBeDefined()
      expect(new Set(g.steps.map((s) => s.title)).size).toBe(g.steps.length)
      // Korta steg: en ny användare ska kunna läsa guiden snabbt.
      for (const s of g.steps) expect(s.text.length, `${g.slug}: ${s.title}`).toBeLessThanOrEqual(300)
    }
  })

  it('markerar steg efter roll', () => {
    const fordela = { who: ['planerare'] }
    expect(stepApplies(fordela, anna)).toBe(true)
    expect(stepApplies(fordela, admin)).toBe(true)
    expect(stepApplies(fordela, kalle)).toBe(false)
    expect(stepApplies({ who: ['samordnare'] }, admin)).toBe(true)
    expect(stepApplies({ who: ['sjalv', 'chef'] }, chef)).toBe(true)
    expect(stepApplies({ who: ['sjalv'] }, lasare)).toBe(false)
    expect(stepApplies({}, lasare)).toBe(true)
  })

  it('räknar stegen som gäller kontot', () => {
    const samtal = findGuide('medarbetarsamtal')
    expect(countFor(samtal, chef)).toBeGreaterThan(countFor(samtal, lasare))
    // Admin ser allt utom steget för funktionschefer (Frånvaro som chef, v1.44).
    const fr = findGuide('franvaro').steps
    expect(countFor(findGuide('franvaro'), admin)).toBe(fr.filter((s) => s.who?.join() !== 'chef').length)
    expect(countFor(findGuide('admin'), admin)).toBe(findGuide('admin').steps.length)
    // Börja här gäller alla nya användare: inget steg är bara för en viss roll.
    expect(countFor(findGuide('start'), kalle)).toBe(findGuide('start').steps.length)
    expect(findGuide('kapacitet').slug).toBe('planering')
    expect(findGuide('finns-inte').slug).toBe('start')
  })

  it('beskriver grundrollen och tilläggsrollerna', () => {
    expect(rolesOf(anna).map((r) => r.label)).toEqual(['Planerare', 'Utbildningssamordnare'])
    expect(rolesOf(chef).map((r) => r.label)).toEqual(['Teammedlem', 'Funktionschef'])
    expect(rolesOf(null)).toEqual([])
  })
})
