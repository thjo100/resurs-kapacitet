import { describe, expect, it } from 'vitest'
import { applyCellChanges, createHistory, mergeCellChanges } from './history.js'

// Enkel modell av planeringen: allokering-id → 12 månader.
function grid(rows) {
  const data = new Map(Object.entries(rows).map(([id, hours]) => [Number(id), [...hours]]))
  return {
    data,
    get: (id, m) => data.get(id)?.[m],
    set: (id, m, h) => (data.get(id)[m] = h),
  }
}
const zeros = () => new Array(12).fill(0)

function cellStep(g, label, changes) {
  return {
    label,
    undo: () => applyCellChanges(changes, 'undo', g.get, g.set),
    redo: () => applyCellChanges(changes, 'redo', g.get, g.set),
  }
}

describe('mergeCellChanges', () => {
  it('behåller första gamla och sista nya värdet per cell', () => {
    const out = mergeCellChanges([
      { allocationId: 1, month: 0, old: 10, hours: 20 },
      { allocationId: 1, month: 0, old: 20, hours: 30 },
      { allocationId: 1, month: 1, old: 5, hours: 0 },
    ])
    expect(out).toEqual([
      { allocationId: 1, month: 0, old: 10, hours: 30 },
      { allocationId: 1, month: 1, old: 5, hours: 0 },
    ])
  })
  it('tar bort celler som slutar där de började', () => {
    const out = mergeCellChanges([
      { allocationId: 1, month: 0, old: 10, hours: 0 },
      { allocationId: 1, month: 0, old: 0, hours: 10 },
    ])
    expect(out).toEqual([])
  })
})

describe('applyCellChanges', () => {
  it('ångrar och gör om', () => {
    const g = grid({ 1: zeros() })
    g.set(1, 2, 40)
    const ch = [{ allocationId: 1, month: 2, old: 0, hours: 40 }]
    expect(applyCellChanges(ch, 'undo', g.get, g.set)).toMatchObject({ applied: 1, skipped: 0 })
    expect(g.get(1, 2)).toBe(0)
    applyCellChanges(ch, 'redo', g.get, g.set)
    expect(g.get(1, 2)).toBe(40)
  })
  it('lämnar celler som ändrats sedan dess, och rader som inte finns, orörda', () => {
    const g = grid({ 1: [8, 8, ...new Array(10).fill(0)] })
    const ch = [
      { allocationId: 1, month: 0, old: 20, hours: 8 },
      { allocationId: 1, month: 1, old: 20, hours: 0 }, // har ändrats till 8 av någon annan
      { allocationId: 99, month: 0, old: 5, hours: 0 }, // raden är borttagen
    ]
    const res = applyCellChanges(ch, 'undo', g.get, g.set)
    expect(res).toMatchObject({ applied: 1, skipped: 2 })
    expect(res.cells).toEqual([{ allocationId: 1, month: 0 }])
    expect(g.data.get(1).slice(0, 2)).toEqual([20, 8])
  })
})

describe('createHistory', () => {
  it('ångrar en nollställd rad i ett svep och kan göra om', async () => {
    const g = grid({ 1: [10, 20, 30, ...new Array(9).fill(0)] })
    const h = createHistory()
    const changes = [0, 1, 2].map((m) => ({ allocationId: 1, month: m, old: g.get(1, m), hours: 0 }))
    changes.forEach((c) => g.set(1, c.month, 0))
    h.push(2026, cellStep(g, 'Nollställ rad', changes))

    const res = await h.undo(2026)
    expect(res.step.label).toBe('Nollställ rad')
    expect(g.data.get(1).slice(0, 3)).toEqual([10, 20, 30])
    expect(h.peek(2026)).toMatchObject({ undo: null, redo: 'Nollställ rad' })

    await h.redo(2026)
    expect(g.data.get(1).slice(0, 3)).toEqual([0, 0, 0])
    expect(h.peek(2026)).toMatchObject({ undo: 'Nollställ rad', redo: null })
  })

  it('håller historiken per år', async () => {
    const h = createHistory()
    const calls = []
    h.push(2025, { label: 'a', undo: () => (calls.push('a'), { applied: 1 }) })
    h.push(2026, { label: 'b', undo: () => (calls.push('b'), { applied: 1 }) })
    await h.undo(2026)
    expect(calls).toEqual(['b'])
    expect(h.peek(2025).undoCount).toBe(1)
    expect(await h.undo(2026)).toBeNull()
  })

  it('ett nytt steg tömmer gör om-listan', async () => {
    const h = createHistory()
    h.push(2026, { label: 'a', undo: () => ({ applied: 1 }), redo: () => ({ applied: 1 }) })
    await h.undo(2026)
    expect(h.peek(2026).redoCount).toBe(1)
    h.push(2026, { label: 'b', undo: () => ({ applied: 1 }) })
    expect(h.peek(2026)).toMatchObject({ undo: 'b', redo: null, redoCount: 0 })
  })

  it('kan ångra ett äldre steg (från en toast) utan att röra nyare steg', async () => {
    const g = grid({ 1: zeros(), 2: zeros() })
    const h = createHistory()
    g.set(1, 0, 50)
    const first = h.push(2026, cellStep(g, 'rad 1', [{ allocationId: 1, month: 0, old: 0, hours: 50 }]))
    g.set(2, 0, 7)
    h.push(2026, cellStep(g, 'rad 2', [{ allocationId: 2, month: 0, old: 0, hours: 7 }]))

    await h.undo(2026, first.id)
    expect(g.get(1, 0)).toBe(0)
    expect(g.get(2, 0)).toBe(7)
    expect(h.peek(2026)).toMatchObject({ undo: 'rad 2', undoCount: 1 })
    expect(h.has(2026, first.id)).toBe(false)
    expect(await h.undo(2026, first.id)).toBeNull()
  })

  it('sparar inte steg för gör om när inget gick att ångra', async () => {
    const h = createHistory()
    h.push(2026, { label: 'a', undo: () => ({ applied: 0, skipped: 3 }) })
    const res = await h.undo(2026)
    expect(res).toMatchObject({ applied: 0, skipped: 3 })
    expect(h.peek(2026)).toMatchObject({ undoCount: 0, redoCount: 0 })
  })

  it('behåller steget om ångra misslyckas (t.ex. nätverksfel)', async () => {
    const h = createHistory()
    h.push(2026, {
      label: 'kapacitet',
      undo: async () => {
        throw new Error('nätverksfel')
      },
    })
    await expect(h.undo(2026)).rejects.toThrow('nätverksfel')
    expect(h.peek(2026).undo).toBe('kapacitet')
  })

  it('begränsar antalet steg', () => {
    const h = createHistory({ limit: 3 })
    for (const l of ['a', 'b', 'c', 'd']) h.push(2026, { label: l, undo: () => ({ applied: 1 }) })
    expect(h.peek(2026)).toMatchObject({ undo: 'd', undoCount: 3 })
  })
})
