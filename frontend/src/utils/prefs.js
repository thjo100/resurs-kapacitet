// Visningsval som sortering, gruppering, kolumner och visningsläge. Ett val man en gång gjort gäller nästa gång.
// Valen sparas alltid i webbläsaren. Den som är inloggad får dem också i sin profil på servern, så att de
// följer med till andra datorer och webbläsare. Utan inloggning stannar de i webbläsaren.
import { computed, reactive } from 'vue'

const same = (a, b) => JSON.stringify(a) === JSON.stringify(b)
const copy = (v) => (v === undefined ? undefined : JSON.parse(JSON.stringify(v)))
const isObject = (v) => !!v && typeof v === 'object' && !Array.isArray(v)

/**
 * storage: t.ex. localStorage. legacy: val som tidigare versioner sparade under egna nycklar,
 * { nyttNamn: { key, json } }. send(changes): sparar ändrade val i profilen (null = ta bort).
 */
export function createPrefs({ storage = null, storageKey = 'rk-prefs', legacy = {}, send = null, delay = 500 } = {}) {
  const values = reactive(read())
  let remote = false // inloggad: ändringar skickas också till profilen
  let queued = {}
  let timer = null

  function read() {
    let saved = null
    try {
      saved = JSON.parse(storage?.getItem(storageKey) ?? 'null')
    } catch {
      saved = null
    }
    if (isObject(saved)) return saved
    // Första gången: ta med valen som tidigare versioner sparade var för sig.
    const out = {}
    for (const [name, { key, json }] of Object.entries(legacy)) {
      try {
        const raw = storage?.getItem(key)
        if (raw != null) out[name] = json ? JSON.parse(raw) : raw
      } catch {
        /* trasigt värde hoppas över */
      }
    }
    return out
  }

  function persist() {
    try {
      storage?.setItem(storageKey, JSON.stringify(values))
    } catch {
      /* privat läge m.m. */
    }
  }

  function schedule() {
    clearTimeout(timer)
    timer = setTimeout(flush, delay)
  }

  /** Skicka väntande ändringar till profilen direkt (t.ex. före utloggning). */
  async function flush() {
    clearTimeout(timer)
    timer = null
    const changes = queued
    queued = {}
    if (!send || !Object.keys(changes).length) return
    try {
      await send(changes)
    } catch {
      // Valen finns kvar i webbläsaren och skickas med nästa ändring (nyare val går före).
      queued = { ...changes, ...queued }
    }
  }

  function set(key, value) {
    const next = value === null ? undefined : copy(value)
    if (same(values[key], next)) return
    if (next === undefined) delete values[key]
    else values[key] = next
    persist()
    if (remote && send) {
      queued[key] = next ?? null
      schedule()
    }
  }

  /**
   * Anropas när det står klart vem som är inloggad. profile = valen i profilen, eller null utan inloggning.
   * Profilens val gäller. Val som bara finns i webbläsaren sparas i profilen, så att inget man valt försvinner.
   */
  function sync(profile) {
    remote = isObject(profile)
    if (!remote) return
    const localOnly = Object.keys(values).filter((k) => !(k in profile))
    // Val som ännu inte hunnit skickas är nyare än profilens.
    for (const [k, v] of Object.entries(profile)) if (!(k in queued)) values[k] = copy(v)
    persist()
    if (send && localOnly.length) {
      for (const k of localOnly) queued[k] = copy(values[k])
      schedule()
    }
  }

  /**
   * Ett val som en ref, så att v-model fungerar direkt. Saknas valet, eller är det inte giltigt längre
   * (t.ex. en sortering som tagits bort), blir det standardvärdet.
   */
  function pref(key, fallback, valid = () => true) {
    return computed({
      get: () => (key in values && valid(values[key]) ? values[key] : fallback),
      set: (v) => set(key, v),
    })
  }

  return { values, get: (key) => values[key], set, pref, sync, flush }
}
