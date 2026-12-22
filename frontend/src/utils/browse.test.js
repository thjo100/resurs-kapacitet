import { describe, expect, it } from 'vitest'
import { browseNeighbours, readBrowseList, saveBrowseList } from './browse.js'

const memory = () => {
  const m = new Map()
  return { getItem: (k) => m.get(k) ?? null, setItem: (k, v) => m.set(k, v) }
}

describe('bläddra i listan (v1.37.3)', () => {
  it('sparar listan i ordning och utan dubbletter', () => {
    const s = memory()
    saveBrowseList('app', [{ key: 'b', name: 'B' }, { key: 'a', name: 'A' }, { key: 'b', name: 'B' }], s)
    expect(readBrowseList('app', s)).toEqual([{ key: 'b', name: 'B' }, { key: 'a', name: 'A' }])
    expect(readBrowseList('uppdrag', s)).toBeNull()
  })
  it('ger föregående och nästa i den sparade listan', () => {
    const list = [{ key: '1', name: 'Ett' }, { key: '2', name: 'Två' }, { key: '3', name: 'Tre' }]
    expect(browseNeighbours(2, list)).toEqual({ prev: list[0], next: list[2], pos: 2, total: 3 })
    expect(browseNeighbours('1', list)).toMatchObject({ prev: null, next: list[1], pos: 1 })
    expect(browseNeighbours('3', list)).toMatchObject({ prev: list[1], next: null, pos: 3 })
  })
  it('använder standardordningen när sidan inte finns i den sparade listan', () => {
    const saved = [{ key: 'x', name: 'X' }]
    const fallback = [{ key: 'a', name: 'A' }, { key: 'b', name: 'B' }]
    expect(browseNeighbours('b', saved, fallback)).toMatchObject({ prev: fallback[0], next: null, pos: 2, total: 2 })
    expect(browseNeighbours('z', saved, fallback)).toBeNull()
    expect(browseNeighbours('x', saved, fallback)).toBeNull()
  })
})
