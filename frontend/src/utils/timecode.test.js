import { describe, expect, it, vi } from 'vitest'

vi.mock('../store.js', () => ({ toast: vi.fn() }))
const { appProjKodError, baseCodeError, baseCodeForm, checkTimeCodes, codeParts, codeShow, codeText, codesTable, defaultCode, descriptionPart, inheritedCode, objectWord, parseCodeText } =
  await import('./timecode.js')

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

  it('alla delar kan ha bokstäver och får versaler', () => {
    const r = checkTimeCodes([
      { projKod: ' 994144it ', vhtKod: ' it20 ', specKod: 'a1' },
      { projKod: '9941-44', vhtKod: '3120', specKod: '' },
      { projKod: '1234567890ABC', vhtKod: '3120', specKod: '' },
      { projKod: '71420', vhtKod: '3120', specKod: '04-8' },
      { projKod: '71420', vhtKod: '31 20', specKod: '' },
      { projKod: '71420', vhtKod: '3120', specKod: '1234567890ABC' },
    ])
    expect(r.errors[0]).toBeNull()
    expect(r.codes[0]).toMatchObject({ projKod: '994144IT', vhtKod: 'IT20', specKod: 'A1' })
    expect(r.errors[1]).toBe('ProjKod får bara innehålla siffror och bokstäver A–Z.')
    expect(r.errors[2]).toMatch(/högst 12 tecken/)
    expect(r.errors[3]).toBe('SpecKod får bara innehålla siffror och bokstäver A–Z.')
    expect(r.errors[4]).toBe('VHTKod får bara innehålla siffror och bokstäver A–Z.')
    expect(r.errors[5]).toBe('SpecKod får vara högst 12 tecken.')
    // Gemener och versaler är samma kod, i alla delar.
    expect(checkTimeCodes([{ projKod: '994144IT', vhtKod: '1' }, { projKod: '994144it', vhtKod: '1' }]).errors[1]).toMatch(/två gånger/)
    expect(checkTimeCodes([{ projKod: '1', vhtKod: 'IT', specKod: 'A' }, { projKod: '1', vhtKod: 'it', specKod: 'a' }]).errors[1]).toMatch(/två gånger/)
    const others = [{ projKod: '994144IT', vhtKod: 'IT20', specKod: '', assignmentName: 'UppdragX' }]
    expect(checkTimeCodes([{ projKod: '994144it', vhtKod: 'it20' }], others).errors[0]).toMatch(/UppdragX/)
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

  it('kräver ProjKod och VHTKod, utan skiljetecken', () => {
    const r = checkTimeCodes([
      { projKod: '71420', vhtKod: '3120', specKod: '0418' },
      { projKod: '71420', vhtKod: '312.0', specKod: '0418' },
      { projKod: '71420', vhtKod: '', specKod: '0419' },
      { projKod: '', vhtKod: '', specKod: '' },
    ])
    expect(r.errors[0]).toBeNull()
    expect(r.errors[1]).toMatch(/siffror och bokstäver/)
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

  it('tillåter samma tidkod flera gånger med olika beskrivning', () => {
    const r = checkTimeCodes([
      { projKod: '994169it', vhtKod: '990', specKod: 'q103', label: 'Del1' },
      { projKod: '994169IT', vhtKod: '990', specKod: 'Q103', label: 'Del2' },
      { projKod: '994169IT', vhtKod: '990', specKod: 'Q103' },
    ])
    expect(r.ok).toBe(true)
    expect(r.codes.map((c) => c.label)).toEqual(['Del1', 'Del2', null])
    // Samma beskrivning, också med andra versaler, eller ingen beskrivning två gånger går inte.
    const same = checkTimeCodes([
      { projKod: '1', vhtKod: '2', specKod: '3', label: 'Del1' },
      { projKod: '1', vhtKod: '2', specKod: '3', label: ' del1 ' },
      { projKod: '4', vhtKod: '5' },
      { projKod: '4', vhtKod: '5', label: ' ' },
    ])
    expect(same.errors[1]).toBe('Tidkoden finns två gånger med beskrivningen del1. Ge raderna olika beskrivning om koden ska finnas flera gånger.')
    expect(same.errors[3]).toBe('Tidkoden finns två gånger. Ge raderna olika beskrivning om koden ska finnas flera gånger.')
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

describe('grund-tidkod från objektet', () => {
  const nova = {
    id: 7,
    name: 'Projekt Nova',
    type: 'Projekt',
    timeCode: { projKod: '90210', vhtKod: '4100', specKod: '', description: 'Uppdrag utan egen kod.', text: '90210 4100' },
  }

  it('gäller för ett uppdrag utan egen tidkod', () => {
    expect(inheritedCode({ timeCodes: [] }, nova)).toEqual({
      projKod: '90210',
      vhtKod: '4100',
      specKod: '',
      description: 'Uppdrag utan egen kod.',
      objectId: 7,
      objectName: 'Projekt Nova',
      objectType: 'Projekt',
    })
    expect(codeShow(inheritedCode({}, nova))).toBe('90210 · 4100')
  })

  it('gäller inte när uppdraget har en egen tidkod eller objektet saknar kod', () => {
    expect(inheritedCode({ timeCodes: [{ projKod: '1', vhtKod: '2' }] }, nova)).toBeNull()
    expect(inheritedCode({ timeCodes: [] }, { ...nova, timeCode: null })).toBeNull()
    expect(inheritedCode({ timeCodes: [] }, null)).toBeNull()
  })

  it('säger varifrån koden kommer', () => {
    expect(objectWord('Projekt')).toBe('projektet')
    expect(objectWord('Forvaltning')).toBe('förvaltningsobjektet')
  })

  it('kontrolleras i formuläret med samma regler som en tidkod', () => {
    expect(baseCodeForm(null)).toEqual({ projKod: '', vhtKod: '', specKod: '', description: '' })
    expect(baseCodeForm(nova.timeCode)).toEqual({ projKod: '90210', vhtKod: '4100', specKod: '', description: 'Uppdrag utan egen kod.' })
    expect(baseCodeError(baseCodeForm(null))).toBeNull()
    expect(baseCodeError({ projKod: '994144it', vhtKod: '3120', specKod: '' })).toBeNull()
    expect(baseCodeError({ projKod: '90210', vhtKod: '', specKod: '' })).toBe('ProjKod och VHTKod behövs. SpecKod är valfri.')
    expect(baseCodeError({ projKod: '90210', vhtKod: '41oo', specKod: 'it' })).toBeNull()
    expect(baseCodeError({ projKod: '90210', vhtKod: '41-00', specKod: '' })).toBe('VHTKod får bara innehålla siffror och bokstäver A–Z.')
    expect(baseCodeError({ projKod: '', vhtKod: '', specKod: '', description: 'Text' })).toBe('Ange grund-tidkoden som anteckningen gäller.')
  })

  it('kommer med i tabellen för uppdrag utan egen tidkod, med tom beskrivning', () => {
    const inherited = inheritedCode({}, nova)
    expect(codesTable([{ name: 'Tillgänglighet', timeCodes: [], inheritedCode: inherited }]).split('\n')[1]).toBe('Tillgänglighet\t90210\t4100\t\t')
    // En egen tidkod gäller före grund-tidkoden.
    const own = codesTable([{ name: 'X', timeCodes: [{ projKod: '1', vhtKod: '2', specKod: '', isDefault: true }], inheritedCode: inherited }])
    expect(own.split('\n')).toEqual(['Uppdrag\tProjKod\tVHTKod\tSpecKod\tBeskrivning', 'X\t1\t2\t\t'])
  })
})

describe('beskrivningen som en del av tidkoden', () => {
  it('kopieras som de andra delarna och saknas när den är tom', () => {
    expect(descriptionPart({ projKod: '1', vhtKod: '2', label: ' IT-utveckling 1 ' })).toEqual({ key: 'label', name: 'Beskrivning', value: 'IT-utveckling 1' })
    expect(descriptionPart({ projKod: '1', vhtKod: '2', label: null })).toBeNull()
    expect(descriptionPart({ projKod: '1', vhtKod: '2', label: '  ' })).toBeNull()
    // Grund-tidkoden har ingen beskrivning, bara en anteckning.
    expect(descriptionPart({ projKod: '1', vhtKod: '2', description: 'Anteckning' })).toBeNull()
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
      'Uppdrag\tProjKod\tVHTKod\tSpecKod\tBeskrivning',
      'UppdragX\t71420\t3120\t0418\tUtveckling',
      'UppdragX\t80115\t3300\t\t',
      'Med tabb\t1\t2\t3\tA B',
    ])
  })

  it('är tom när inget uppdrag har tidkod', () => {
    expect(codesTable([{ name: 'X', timeCodes: [] }])).toBe('')
    expect(codesTable(null)).toBe('')
  })
})
