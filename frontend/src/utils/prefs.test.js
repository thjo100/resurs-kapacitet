import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPrefs } from './prefs.js'

function memoryStorage(initial = {}) {
  const data = { ...initial }
  return {
    data,
    getItem: (k) => (k in data ? data[k] : null),
    setItem: (k, v) => (data[k] = String(v)),
  }
}

describe('visningsval', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('sparar valet i webbläsaren och läser det nästa gång', () => {
    const storage = memoryStorage()
    const a = createPrefs({ storage })
    const sort = a.pref('uppdrag.sortering', 'prio')
    expect(sort.value).toBe('prio')
    sort.value = 'namn'
    expect(JSON.parse(storage.data['rk-prefs'])).toEqual({ 'uppdrag.sortering': 'namn' })

    const b = createPrefs({ storage })
    expect(b.pref('uppdrag.sortering', 'prio').value).toBe('namn')
  })

  it('ger standardvärdet när det sparade inte är giltigt längre', () => {
    const storage = memoryStorage({ 'rk-prefs': JSON.stringify({ 'uppdrag.sortering': 'borttagen' }) })
    const p = createPrefs({ storage })
    expect(p.pref('uppdrag.sortering', 'prio', (v) => ['prio', 'namn'].includes(v)).value).toBe('prio')
  })

  it('tar med val som tidigare versioner sparade var för sig', () => {
    const storage = memoryStorage({ 'rk-asg-view': 'lista', 'rk.appColumns': '{"hidden":["devops"],"shown":[]}', 'rk-mode': 'trasig' })
    const p = createPrefs({
      storage,
      legacy: {
        'uppdrag.visning': { key: 'rk-asg-view' },
        'applikationer.kolumner': { key: 'rk.appColumns', json: true },
        'planering.visa': { key: 'rk-mode', json: true },
      },
    })
    expect(p.get('uppdrag.visning')).toBe('lista')
    expect(p.get('applikationer.kolumner')).toEqual({ hidden: ['devops'], shown: [] })
    expect(p.get('planering.visa')).toBeUndefined()
  })

  it('skickar inget till servern utan inloggning', () => {
    const send = vi.fn().mockResolvedValue({})
    const p = createPrefs({ storage: memoryStorage(), send })
    p.sync(null)
    p.set('uppdrag.sortering', 'namn')
    vi.runAllTimers()
    expect(send).not.toHaveBeenCalled()
  })

  it('sparar i profilen när man är inloggad, flera ändringar i ett anrop', () => {
    const send = vi.fn().mockResolvedValue({})
    const p = createPrefs({ storage: memoryStorage(), send })
    p.sync({})
    p.set('uppdrag.sortering', 'namn')
    p.set('uppdrag.visning', 'lista')
    p.set('uppdrag.visning', 'lista') // samma värde igen skickas inte en gång till
    expect(send).not.toHaveBeenCalled()
    vi.runAllTimers()
    expect(send).toHaveBeenCalledTimes(1)
    expect(send).toHaveBeenCalledWith({ 'uppdrag.sortering': 'namn', 'uppdrag.visning': 'lista' })
  })

  it('profilens val gäller vid inloggning, och val som bara finns i webbläsaren sparas i profilen', () => {
    const send = vi.fn().mockResolvedValue({})
    const storage = memoryStorage()
    const p = createPrefs({ storage, send })
    const sort = p.pref('uppdrag.sortering', 'prio')
    p.set('uppdrag.sortering', 'estimat')
    p.set('utvecklare.sortering', 'ledig')
    p.sync({ 'uppdrag.sortering': 'namn' })
    expect(sort.value).toBe('namn')
    expect(JSON.parse(storage.data['rk-prefs'])['uppdrag.sortering']).toBe('namn')
    vi.runAllTimers()
    expect(send).toHaveBeenCalledWith({ 'utvecklare.sortering': 'ledig' })
  })

  it('null tar bort valet, även i profilen', () => {
    const send = vi.fn().mockResolvedValue({})
    const p = createPrefs({ storage: memoryStorage(), send })
    p.sync({ 'applikationer.gruppering': 'team' })
    p.set('applikationer.gruppering', null)
    expect(p.pref('applikationer.gruppering', '').value).toBe('')
    vi.runAllTimers()
    expect(send).toHaveBeenCalledWith({ 'applikationer.gruppering': null })
  })

  it('försöker igen med nästa ändring om profilen inte kunde sparas', async () => {
    const send = vi.fn().mockRejectedValueOnce(new Error('nätverk')).mockResolvedValue({})
    const p = createPrefs({ storage: memoryStorage(), send })
    p.sync({})
    p.set('uppdrag.sortering', 'namn')
    await p.flush()
    p.set('uppdrag.visning', 'lista')
    await p.flush()
    expect(send).toHaveBeenLastCalledWith({ 'uppdrag.sortering': 'namn', 'uppdrag.visning': 'lista' })
  })

  it('lagrar en kopia, så att ändringar i objektet efteråt inte smiter förbi', () => {
    const p = createPrefs({ storage: memoryStorage() })
    const cols = { hidden: ['devops'], shown: [] }
    p.set('applikationer.kolumner', cols)
    cols.hidden.push('team')
    expect(p.get('applikationer.kolumner').hidden).toEqual(['devops'])
  })

  it('fungerar utan lagring (t.ex. privat läge)', () => {
    const p = createPrefs({
      storage: {
        getItem: () => {
          throw new Error('nekad')
        },
        setItem: () => {
          throw new Error('nekad')
        },
      },
    })
    const sort = p.pref('uppdrag.sortering', 'prio')
    sort.value = 'namn'
    expect(sort.value).toBe('namn')
  })
})
