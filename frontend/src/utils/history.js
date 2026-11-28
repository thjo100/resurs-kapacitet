// Ångra/gör om för inmatning i planeringen.
//
// Ett steg motsvarar en användaråtgärd (en cell, Fyll höger, Nollställ rad, Fördela, inklistring,
// kapacitet, kommentar) och ångras i ett svep. Historiken hålls per planeringsår, så att Ctrl+Z
// aldrig ändrar ett annat år än det som visas.
//
// Varje steg har egna undo()/redo() som returnerar { applied, skipped, cells? }. Stegen ansvarar
// själva för att bara röra värden som är oförändrade sedan steget gjordes (t.ex. om en kollega
// hunnit ändra samma cell). Ren logik utan Vue – testas med vitest.

export function createHistory({ limit = 100, onChange = () => {} } = {}) {
  const years = new Map()
  let seq = 0
  let busy = false

  const stacks = (year) => {
    if (!years.has(year)) years.set(year, { undo: [], redo: [] })
    return years.get(year)
  }

  /** Lägg till ett nytt steg. Tömmer gör om-listan, som i Excel. */
  function push(year, step) {
    const s = stacks(year)
    const entry = { ...step, id: ++seq, year }
    s.undo.push(entry)
    if (s.undo.length > limit) s.undo.shift()
    s.redo.length = 0
    onChange()
    return entry
  }

  async function run(year, from, to, method, id) {
    if (busy) return { busy: true }
    const s = stacks(year)
    const i = id == null ? s[from].length - 1 : s[from].findIndex((x) => x.id === id)
    if (i < 0) return null
    const step = s[from][i]
    busy = true
    try {
      const result = { applied: 0, skipped: 0, ...((await step[method]()) ?? {}) }
      s[from].splice(i, 1)
      // Ett steg som inte gick att tillämpa alls är inaktuellt och sparas inte för gör om.
      if (result.applied > 0) s[to].push(step)
      return { step, ...result }
    } finally {
      busy = false
      onChange()
    }
  }

  return {
    push,
    /** Ångra senaste steget, eller ett visst steg (id) även om nyare steg finns. */
    undo: (year, id = null) => run(year, 'undo', 'redo', 'undo', id),
    /** Gör om senast ångrade steget. */
    redo: (year) => run(year, 'redo', 'undo', 'redo', null),
    has: (year, id) => stacks(year).undo.some((x) => x.id === id),
    peek(year) {
      const s = stacks(year)
      return {
        undo: s.undo.at(-1)?.label ?? null,
        redo: s.redo.at(-1)?.label ?? null,
        undoCount: s.undo.length,
        redoCount: s.redo.length,
      }
    },
    clear() {
      years.clear()
      onChange()
    },
  }
}

/**
 * Slår ihop cellförändringar inom ett steg: samma cell flera gånger ger första gamla värdet och
 * sista nya. Celler som slutar där de började tas bort.
 */
export function mergeCellChanges(changes) {
  const byKey = new Map()
  for (const c of changes) {
    const key = `${c.allocationId}:${c.month}`
    const prev = byKey.get(key)
    if (prev) prev.hours = c.hours
    else byKey.set(key, { ...c })
  }
  return [...byKey.values()].filter((c) => (c.old || 0) !== (c.hours || 0))
}

/**
 * Tillämpar cellförändringar åt ett håll. direction 'undo' sätter tillbaka gamla värden, 'redo'
 * sätter de nya. En cell ändras bara om den fortfarande har värdet steget lämnade efter sig.
 * getHours(allocationId, month) ger nuvarande värde eller undefined om raden inte finns.
 */
export function applyCellChanges(changes, direction, getHours, setHours) {
  const [from, to] = direction === 'undo' ? ['hours', 'old'] : ['old', 'hours']
  const cells = []
  let skipped = 0
  for (const c of changes) {
    const current = getHours(c.allocationId, c.month)
    if (current === undefined || (current || 0) !== (c[from] || 0)) {
      skipped++
      continue
    }
    setHours(c.allocationId, c.month, c[to] || 0)
    cells.push({ allocationId: c.allocationId, month: c.month })
  }
  return { applied: cells.length, skipped, cells }
}
