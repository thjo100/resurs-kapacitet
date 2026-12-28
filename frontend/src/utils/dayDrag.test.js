import { describe, expect, it } from 'vitest'
import { dragRange, inRange } from './dayDrag.js'

describe('Dra över dagar', () => {
  it('ger dagarna i ordning, även när man drar bakåt', () => {
    expect(dragRange('2027-01-04', '2027-01-08')).toEqual({ from: '2027-01-04', to: '2027-01-08' })
    expect(dragRange('2027-01-20', '2027-01-04')).toEqual({ from: '2027-01-04', to: '2027-01-20' })
    expect(dragRange('2027-01-04', null)).toEqual({ from: '2027-01-04', to: '2027-01-04' })
    expect(dragRange(null, '2027-01-04')).toBeNull()
  })
  it('markerar bara dagarna i intervallet', () => {
    const r = dragRange('2027-01-29', '2027-02-02')
    expect(inRange(r, '2027-01-31')).toBe(true)
    expect(inRange(r, '2027-02-03')).toBe(false)
    expect(inRange(null, '2027-01-31')).toBe(false)
  })
})
