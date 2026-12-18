import { describe, expect, it } from 'vitest'
import { describeLifecycle, effectiveLifecycle, lifecycleIndex, lifecycleOf, optionLabel, optionsOf, sortValues, unsupportedText, valuesOf } from './lifecycle.js'

const today = '2026-12-04'

describe('livscykel', () => {
  it('blir strängare när supporten närmar sig slutet', () => {
    expect(effectiveLifecycle('Aktuell', null, today)).toBe('Aktuell')
    expect(effectiveLifecycle('Utgaende', null, today)).toBe('Utgaende')
    expect(effectiveLifecycle('Aktuell', '2028-11-14', today)).toBe('Aktuell')
    expect(effectiveLifecycle('Aktuell', '2027-04-30', today)).toBe('Utgaende')
    expect(effectiveLifecycle('Aktuell', '2027-12-04', today)).toBe('Utgaende')
    expect(effectiveLifecycle('Aktuell', '2027-12-05', today)).toBe('Aktuell')
    expect(effectiveLifecycle('Aktuell', '2026-11-10', today)).toBe('EjSupporterad')
    expect(effectiveLifecycle('Utgaende', today, today)).toBe('EjSupporterad')
    expect(effectiveLifecycle('EjSupporterad', '2030-01-01', today)).toBe('EjSupporterad')
  })

  it('beskrivs som i backend', () => {
    expect(describeLifecycle('EjSupporterad', '2026-11-10', today)).toBe('Ej supporterad sedan nov 2026')
    expect(describeLifecycle('Utgaende', '2027-04-30', today)).toBe('Utgående, support upphör apr 2027')
    expect(describeLifecycle('Utgaende', null, today)).toBe('Utgående enligt beslut')
    expect(describeLifecycle('EjSupporterad', '2030-01-01', today)).toBe('Ej supporterad')
    expect(describeLifecycle('Aktuell', '2028-11-14', today)).toBe('Aktuell, support till nov 2028')
  })

  it('namnger värden och skriver varningar', () => {
    expect(optionLabel('Node-version', '20')).toBe('Node-version 20')
    expect(optionLabel('Ramverk', '.NET 8')).toBe('.NET 8')
    expect(unsupportedText('E-tjänster', ['Vue 2', 'Node-version 20'])).toBe('E-tjänster kör Vue 2 och Node-version 20, som inte längre supporteras.')
    expect(unsupportedText('Ärendehantering', ['a', 'b', 'c'])).toBe('Ärendehantering kör tre tekniska val som inte längre supporteras.')
  })

  it('slår upp värdets livscykel per fält', () => {
    const idx = lifecycleIndex([
      { id: 1, name: 'Ramverk', type: 'Lista', options: [{ id: 5, value: '.NET 8', effective: 'EjSupporterad' }, { id: 6, value: '.NET 10', effective: 'Aktuell' }] },
      { id: 2, name: 'Beskrivning', type: 'Text', options: [] },
    ])
    expect(lifecycleOf(idx, 1, '.net 8')?.id).toBe(5)
    expect(lifecycleOf(idx, 1, '.NET 10')).toBeNull()
    expect(lifecycleOf(idx, 2, 'x')).toBeNull()
  })
})

describe('flera värden i ett fält (v1.31)', () => {
  const index = lifecycleIndex([
    {
      id: 1, name: 'Ramverk', type: 'Lista',
      options: [
        { value: '.NET 8', effective: 'Utgaende', supportEndsOn: '2026-11-10' },
        { value: '.NET 9', effective: 'Utgaende', supportEndsOn: '2026-05-12' },
        { value: '.NET 10', effective: 'Aktuell', supportEndsOn: '2028-11-14' },
        { value: '.NET Framework 4.8', effective: 'EjSupporterad' },
      ],
    },
  ])

  it('delar upp värdena per rad och sorterar versioner som tal', () => {
    expect(valuesOf(' .NET 8 \n\n.NET 10')).toEqual(['.NET 8', '.NET 10'])
    expect(valuesOf(null)).toEqual([])
    expect(sortValues(['.NET 10', '.NET 8', '.NET 9'])).toEqual(['.NET 8', '.NET 9', '.NET 10'])
  })

  it('larmet utgår från det värde som först når slutdatum', () => {
    expect(lifecycleOf(index, 1, '.NET 8\n.NET 9\n.NET 10').value).toBe('.NET 9')
    expect(lifecycleOf(index, 1, '.NET 8\n.NET Framework 4.8').value).toBe('.NET Framework 4.8')
    expect(lifecycleOf(index, 1, '.NET 10')).toBeNull()
    // Ett ensamt värde fungerar som förut.
    expect(lifecycleOf(index, 1, '.net 8').value).toBe('.NET 8')
  })

  it('ger varje värde sin option', () => {
    expect(optionsOf(index, 1, '.NET 8\nOkänt').map((x) => [x.value, x.option?.effective ?? null])).toEqual([
      ['.NET 8', 'Utgaende'],
      ['Okänt', null],
    ])
  })
})
