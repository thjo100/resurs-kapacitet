import { describe, expect, it } from 'vitest'
import { extraRoleChanges, extraRolesOf, matchesRole, roleLabel, userHasRole, userIsCoordinator, validateExtraRoles } from './roles.js'
import { ROLES } from './format.js'

const anna = { role: 'Planerare', extraRoles: ['Utbildningssamordnare'] }
const pia = { role: 'Planerare', extraRoles: [] }
const admin = { role: 'Admin' }
const kalle = { role: 'Teammedlem', extraRoles: ['Framtidsroll'] } // okänd roll från en nyare version

describe('Tilläggsroller', () => {
  it('räknar både grundroll och tilläggsroller', () => {
    expect(userHasRole(anna, 'Planerare')).toBe(true)
    expect(userHasRole(anna, 'Utbildningssamordnare')).toBe(true)
    expect(userHasRole(anna, 'Admin')).toBe(false)
    expect(userHasRole(null, 'Admin')).toBe(false)
    expect(userHasRole(kalle, 'Framtidsroll')).toBe(false)
    expect(extraRolesOf(kalle)).toEqual([])
  })

  it('samordnare och admin är samordnare, inte en vanlig planerare', () => {
    expect(userIsCoordinator(anna)).toBe(true)
    expect(userIsCoordinator(admin)).toBe(true)
    expect(userIsCoordinator(pia)).toBe(false)
    expect(userIsCoordinator(null)).toBe(false)
  })

  it('filtrerar på grundroll eller tilläggsroll', () => {
    const users = [anna, pia, admin]
    expect(users.filter((u) => matchesRole(u, 'Utbildningssamordnare'))).toEqual([anna])
    expect(users.filter((u) => matchesRole(u, 'Planerare'))).toEqual([anna, pia])
    expect(users.filter((u) => matchesRole(u, ''))).toHaveLength(3)
  })

  it('skriver roller och ändringar som i ändringsloggen', () => {
    expect(roleLabel(anna, ROLES)).toBe('Planerare + Utbildningssamordnare')
    expect(roleLabel(admin, ROLES)).toBe('Admin')
    expect(extraRoleChanges([], ['Utbildningssamordnare'])).toEqual(['fick tilläggsrollen Utbildningssamordnare'])
    expect(extraRoleChanges(['Utbildningssamordnare'], [])).toEqual(['har inte längre tilläggsrollen Utbildningssamordnare'])
    expect(extraRoleChanges(['Utbildningssamordnare'], ['Utbildningssamordnare'])).toEqual([])
  })

  it('rättar stavningen och stoppar okända roller', () => {
    expect(validateExtraRoles([' utbildningssamordnare', 'Utbildningssamordnare', ''])).toEqual({ roles: ['Utbildningssamordnare'] })
    expect(validateExtraRoles(undefined)).toEqual({ roles: [] })
    expect(validateExtraRoles(['Framtidsroll']).error).toBe('Okänd tilläggsroll: Framtidsroll. Det går att ge Utbildningssamordnare, Funktionschef.')
  })
})
