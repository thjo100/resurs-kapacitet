import { describe, expect, it, vi } from 'vitest'

vi.mock('../store.js', () => ({ toast: vi.fn() }))
const { checkTimeCodes, codeShow, codeText, defaultCode } = await import('./timecode.js')

describe('tidkoder', () => {
  it('visas med punkter och kopieras med mellanslag', () => {
    const c = { projKod: '71420', vhtKod: '3120', specKod: '0418' }
    expect(codeShow(c)).toBe('71420 · 3120 · 0418')
    expect(codeText(c)).toBe('71420 3120 0418')
  })

  it('kräver siffror och alla tre koderna', () => {
    const r = checkTimeCodes([
      { projKod: '71420', vhtKod: '3120', specKod: '0418' },
      { projKod: '7142A', vhtKod: '3120', specKod: '0418' },
      { projKod: '71420', vhtKod: '', specKod: '0419' },
      { projKod: '', vhtKod: '', specKod: '' },
    ])
    expect(r.errors[0]).toBeNull()
    expect(r.errors[1]).toMatch(/siffror/)
    expect(r.errors[2]).toMatch(/Alla tre/)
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
