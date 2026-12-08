import { describe, expect, it, vi } from 'vitest'

vi.mock('../store.js', () => ({ toast: vi.fn() }))
const { appProjKodError, checkTimeCodes, codeParts, codeShow, codeText, codesTable, defaultCode, inheritedCode, objectWord, parseCodeText } = await import('./timecode.js')

describe('tidkoder', () => {
  it('visas med punkter, som text med mellanslag och delas i fält', () => {
    const c = { projKod: '71420', vhtKod: '3120', specKod: '0418' }
    expect(codeShow(c)).toBe('71420 · 3120 · 0418')
    expect(codeText(c)).toBe('71420 3120 0418')
    expect(codeParts(c).map((p) => p.name)).toEqual(['ProjKod', 'VHTKod', 'SpecKod'])
  })

  it('klarar sig utan SpecKod', () => {
    const c = { projKod: '123456', vhtKod: '12300', specKod: '' }
    expect(codeShow(c)).toBe('123456 · 12300')
    expect(codeText(c)).toBe('123456 12300')
    expect(codeParts(c)).toEqual([
      { key: 'projKod', name: 'ProjKod', value: '123456' },
      { key: 'vhtKod', name: 'VHTKod', value: '12300' },
    ])
    expect(parseCodeText('123456 12300')).toMatchObject({ projKod: '123456', vhtKod: '12300', specKod: '' })
    expect(parseCodeText('71420 3120 0418')).toMatchObject({ specKod: '0418' })
    expect(parseCodeText('71420')).toBeNull()
    expect(checkTimeCodes([{ projKod: '123456', vhtKod: '12300', specKod: ' ' }]).ok).toBe(true)
  })

  it('ProjKod kan ha bokstäver och får versaler', () => {
    const r = checkTimeCodes([
      { projKod: ' 994144it ', vhtKod: '3120', specKod: '' },
      { projKod: '9941-44', vhtKod: '3120', specKod: '' },
      { projKod: '1234567890ABC', vhtKod: '3120', specKod: '' },
      { projKod: '71420', vhtKod: '3120', specKod: '04A8' },
    ])
    expect(r.errors[0]).toBeNull()
    expect(r.codes[0].projKod).toBe('994144IT')
    expect(r.errors[1]).toMatch(/siffror och bokstäver/)
    expect(r.errors[2]).toMatch(/högst 12 tecken/)
    expect(r.errors[3]).toMatch(/SpecKod får bara innehålla siffror/)
    // Gemener och versaler är samma kod.
    expect(checkTimeCodes([{ projKod: '994144IT', vhtKod: '1' }, { projKod: '994144it', vhtKod: '1' }]).errors[1]).toMatch(/två gånger/)
    const others = [{ projKod: '994144IT', vhtKod: '1', specKod: '', assignmentName: 'UppdragX' }]
    expect(checkTimeCodes([{ projKod: '994144it', vhtKod: '1' }], others).errors[0]).toMatch(/UppdragX/)
  })

  it('tidkoden kan ha en beskrivning', () => {
    const r = checkTimeCodes([
      { projKod: '1', vhtKod: '2', description: '  Bara fel och drift  ' },
      { projKod: '3', vhtKod: '4', description: ' ' },
      { projKod: '', vhtKod: '', description: 'Text utan kod' },
      { projKod: '5', vhtKod: '6', description: 'x'.repeat(501) },
    ])
    expect(r.codes[0].description).toBe('Bara fel och drift')
    expect(r.codes[1].description).toBeNull()
    // En rad med bara en beskrivning är ingen tom rad.
    expect(r.errors[2]).toMatch(/VHTKod behövs/)
    expect(r.errors[3]).toMatch(/högst 500 tecken/)
  })

  it('applikationens projektkod är valfri men följer reglerna för ProjKod', () => {
    expect(appProjKodError('')).toBeNull()
    expect(appProjKodError(' 994144it ')).toBeNull()
    expect(appProjKodError('9941-44')).toMatch(/siffror och bokstäver/)
    expect(appProjKodError('1234567890ABC')).toMatch(/högst 12 tecken/)
    expect(appProjKodError('', 'Beskrivning')).toMatch(/Ange projektkoden/)
    expect(appProjKodError('994144IT', 'Beskrivning')).toBeNull()
  })

  it('kräver siffror, ProjKod och VHTKod', () => {
    const r = checkTimeCodes([
      { projKod: '71420', vhtKod: '3120', specKod: '0418' },
      { projKod: '71420', vhtKod: '312O', specKod: '0418' },
      { projKod: '71420', vhtKod: '', specKod: '0419' },
      { projKod: '', vhtKod: '', specKod: '' },
    ])
    expect(r.errors[0]).toBeNull()
    expect(r.errors[1]).toMatch(/siffror/)
    expect(r.errors[2]).toMatch(/VHTKod behövs/)
    expect(r.errors[3]).toBeNull()
    expect(r.ok).toBe(false)
    expect(r.codes).toHaveLength(1)
  })

  it('hittar dubbletter och koder på andra uppdrag', () => {
    const others = [{ projKod: '1', vhtKod: '2', specKod: '3', assignmentName: 'UppdragX' }]
    const r = checkTimeCodes(
      [
        { projKod: '1', vhtKod: '2', specKod: '3' },
        { projKod: '4', vhtKod: '5', specKod: '6' },
        { projKod: '4', vhtKod: '5', specKod: '6' },
      ],
      others,
    )
    expect(r.errors[0]).toMatch(/används redan av UppdragX/i)
    expect(r.errors[2]).toMatch(/två gånger/)
  })

  it('har exakt en standardkod', () => {
    const r = checkTimeCodes([
      { projKod: '1', vhtKod: '2', specKod: '3' },
      { projKod: '4', vhtKod: '5', specKod: '6', isDefault: true },
      { projKod: '7', vhtKod: '8', specKod: '9', isDefault: true },
    ])
    expect(r.codes.map((c) => c.isDefault)).toEqual([false, true, false])
    expect(defaultCode(r.codes).projKod).toBe('4')
  })
})

describe('grund-projektkod från objektet', () => {
  const nova = { id: 7, name: 'Projekt Nova', type: 'Projekt', projKod: '90210', projKodDescription: 'Uppdrag utan egen kod.' }

  it('gäller för ett uppdrag utan egen tidkod', () => {
    expect(inheritedCode({ timeCodes: [] }, nova)).toEqual({
      projKod: '90210',
      description: 'Uppdrag utan egen kod.',
      objectId: 7,
      objectName: 'Projekt Nova',
      objectType: 'Projekt',
    })
    expect(codeShow(inheritedCode({}, nova))).toBe('90210')
  })

  it('gäller inte när uppdraget har en egen tidkod eller objektet saknar kod', () => {
    expect(inheritedCode({ timeCodes: [{ projKod: '1', vhtKod: '2' }] }, nova)).toBeNull()
    expect(inheritedCode({ timeCodes: [] }, { ...nova, projKod: null })).toBeNull()
    expect(inheritedCode({ timeCodes: [] }, null)).toBeNull()
  })

  it('säger varifrån koden kommer', () => {
    expect(objectWord('Projekt')).toBe('projektet')
    expect(objectWord('Forvaltning')).toBe('förvaltningsobjektet')
  })
})

describe('kopiera alla tidkoder', () => {
  it('ger en tabell med tabbar, standardkoden först och tomma fält där det saknas', () => {
    const table = codesTable([
      {
        name: 'UppdragX',
        timeCodes: [
          { projKod: '80115', vhtKod: '3300', specKod: '', label: null, isDefault: false },
          { projKod: '71420', vhtKod: '3120', specKod: '0418', label: 'Utveckling', isDefault: true },
        ],
      },
      { name: 'Utan kod', timeCodes: [] },
      { name: 'Med\ttabb', timeCodes: [{ projKod: '1', vhtKod: '2', specKod: '3', label: 'A\nB', isDefault: true }] },
    ])
    expect(table.split('\n')).toEqual([
      'Uppdrag\tBenämning\tProjKod\tVHTKod\tSpecKod',
      'UppdragX\tUtveckling\t71420\t3120\t0418',
      'UppdragX\t\t80115\t3300\t',
      'Med tabb\tA B\t1\t2\t3',
    ])
  })

  it('är tom när inget uppdrag har tidkod', () => {
    expect(codesTable([{ name: 'X', timeCodes: [] }])).toBe('')
    expect(codesTable(null)).toBe('')
  })
})
