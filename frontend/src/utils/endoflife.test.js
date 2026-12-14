import { describe, expect, it } from 'vitest'
import { canonicalValue, defaultRelease, linkOf, matchRelease, parseValue, reviewItems, syncShort, whenText } from './endoflife.js'

describe('tolkning av värden (som Services/EndOfLife.cs)', () => {
  it('känner igen produkt och version', () => {
    expect(parseValue('Vue3')).toMatchObject({ product: { slug: 'vue' }, version: '3', extra: '' })
    expect(parseValue('.net core 3.1')).toMatchObject({ product: { slug: 'dotnet' }, version: '3.1' })
    expect(parseValue('AngularJS')).toMatchObject({ product: { slug: 'angularjs' }, version: '1' })
    expect(parseValue('Angular 17').product.slug).toBe('angular')
    expect(parseValue('v20.x', 'nodejs')).toMatchObject({ version: '20', extra: '' })
    expect(parseValue('Java 21 (Spring Boot)').second.slug).toBe('spring-boot')
    expect(parseValue('JavaScript').product).toBeNull()
    expect(parseValue('Vue').version).toBeNull()
  })

  it('föreslår namn och versioner', () => {
    expect(canonicalValue(parseValue('.net8'), false)).toBe('.NET 8')
    expect(canonicalValue(parseValue('dotnet core 3.1'), false)).toBe('.NET Core 3.1')
    expect(canonicalValue(parseValue('v20.x', 'nodejs'), true)).toBe('20')
    expect(defaultRelease('dotnet', '8')).toBe('8.0')
    expect(matchRelease([{ name: '8.0' }, { name: '22' }], '8').name).toBe('8.0')
    expect(matchRelease([{ name: '22' }], '22.0').name).toBe('22')
    expect(linkOf({ value: '22' }, { eolProduct: 'nodejs' })).toEqual({ product: 'nodejs', release: '22' })
    expect(linkOf({ value: '.NET 8', eolProduct: 'dotnet', eolRelease: '8.0' }, {})).toEqual({ product: 'dotnet', release: '8.0' })
    expect(linkOf({ value: 'Vue 3' }, {})).toBeNull()
  })
})

describe('se över värden (som Services/OptionReview.cs)', () => {
  const field = {
    id: 1,
    name: 'Ramverk',
    type: 'Lista',
    options: ['.NET 8', '.net8', 'Vue', 'Java 21 (Spring Boot)', 'Hemmabygge', '.NET 10'].map((value, i) => ({ id: i + 1, value, sortOrder: i + 1 })),
  }
  field.options[5].eolProduct = 'dotnet'
  const items = reviewItems([field], [{ fieldId: 1, value: '.net8', appId: 7, appName: 'Kassan' }])
  const kind = (v) => items.find((i) => i.value === v)?.kind

  it('hittar dubbletter, saknad version, två tekniker och okända', () => {
    expect(kind('.net8')).toBe('dubblett')
    expect(items.find((i) => i.value === '.net8').suggestions[0].value).toBe('.NET 8')
    expect(kind('Vue')).toBe('version')
    expect(kind('Java 21 (Spring Boot)')).toBe('tva')
    expect(kind('Hemmabygge')).toBe('okand')
    expect(kind('.NET 8')).toBe('koppla')
    expect(kind('.NET 10')).toBeUndefined()
  })

  it('hoppar över fält utan teknik', () => {
    expect(reviewItems([{ id: 2, name: 'Container', type: 'Lista', options: [{ id: 1, value: 'Ja' }, { id: 2, value: 'Nej' }] }], [])).toEqual([])
  })
})

describe('texter', () => {
  it('sammanfattar en hämtning', () => {
    expect(syncShort({ newDates: 2, lifecycleChanged: 1, failed: 1 })).toBe('2 nya datum, 1 ändrad livscykel, 1 gick inte att hämta')
    expect(syncShort({ newDates: 0, lifecycleChanged: 0, failed: 0 })).toBe('inga ändringar')
  })
  it('visar när', () => {
    const now = new Date(2026, 11, 14, 12, 0)
    expect(whenText(new Date(2026, 11, 14, 9, 5).toISOString(), now)).toBe('i dag 09:05')
    expect(whenText(new Date(2026, 11, 13, 16, 40).toISOString(), now)).toBe('i går 16:40')
    expect(whenText(new Date(2026, 11, 3, 8, 0).toISOString(), now)).toBe('3 dec 2026')
  })
})
