import { reactive, computed } from 'vue'
import { api } from './api.js'
import { MONTHS, sum } from './utils/calc.js'
import { compareVersions } from './utils/format.js'
import { applyCellChanges, createHistory, mergeCellChanges } from './utils/history.js'
import { buildContactIndex, findContact, substituteFor } from './utils/contacts.js'
import { createPrefs } from './utils/prefs.js'
import { cleanPeriods } from './utils/employment.js'
import { userHasRole, userIsCoordinator } from './utils/roles.js'
import { setWorkdayExceptions } from './utils/holidays.js'

const readLS = (k, d = null) => {
  try {
    return localStorage.getItem(k) ?? d
  } catch {
    return d
  }
}
const writeLS = (k, v) => {
  try {
    localStorage.setItem(k, v)
  } catch {
    /* privat läge m.m. */
  }
}

export const store = reactive({
  me: null,
  meLoaded: false,
  version: null,
  releases: [],
  year: Number(readLS('rk-year')) || new Date().getFullYear(),
  planning: null,
  planningYear: null,
  loading: false,
  loadError: null,
  save: { state: 'idle', at: null, error: null },
  toasts: [],
  theme:
    document.documentElement.getAttribute('data-theme') ||
    (window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'),
  // Menyer: fästa (synliga) eller indragna. Sparas per webbläsare.
  ui: { sidebarPinned: readLS('rk-sidebar-pinned', '1') !== '0', topbarPinned: readLS('rk-topbar-pinned', '1') !== '0' },
  remoteChange: null,
  newVersion: null,
  lastSeenVersion: readLS('rk-last-seen-version', ''),
  focus: null, // { allocationId, month } – aktiv cell i planeringen
  history: { undo: null, redo: null, undoCount: 0, redoCount: 0 }, // ångra/gör om för aktuellt år
  feedbackNew: 0, // nya förslag (visas för admin vid Admin i menyn)
  // Säkerhetslarm (v1.28): larmen som den inloggade ser, och antal okvitterade. Visas på Översikt.
  security: { alerts: [], new: 0, chainOk: true, loaded: false },
  conversationsMine: 0, // samtal där den inloggade är medarbetare eller chef (visar Medarbetarsamtal i menyn)
  absenceInbox: null, // planerad frånvaro (v1.32): att godkänna, notiser och egen frånvaro framåt
  leadership: null, // ledningsgruppen (v1.45): GET /api/leadership/me
  checklistInbox: null, // checklistor (v1.39): egna uppgifter, andras uppgifter att hantera och påminnelser
  workdaysVersion: 0, // avvikande arbetsdagar (v1.35): räknas upp när listan har hämtats, så att kalendrarna ritas om
})

// ---------- Visningsval ----------
// Sortering, gruppering, kolumner och visningsläge: sparas i webbläsaren och, för den som är inloggad, i profilen.
const safeStorage = (() => {
  try {
    return window.localStorage
  } catch {
    return null
  }
})()
export const prefs = createPrefs({
  storage: safeStorage,
  // Val som tidigare versioner sparade i webbläsaren följer med.
  legacy: {
    'uppdrag.visning': { key: 'rk-asg-view' },
    'uppdrag.sortering': { key: 'rk-asg-sort' },
    'applikationer.kolumner': { key: 'rk.appColumns', json: true },
    'planering.visa': { key: 'rk-mode', json: true },
  },
  send: (changes) => api.put('/api/auth/preferences', changes),
})
/** Ett visningsval som ref (fungerar med v-model). valid avgör om ett sparat värde fortfarande går att använda. */
export const usePref = (key, fallback, valid) => prefs.pref(key, fallback, valid)
const syncPrefs = () => prefs.sync(store.me ? (store.me.preferences ?? {}) : null)

export const canEdit = computed(() => store.me?.role === 'Planerare' || store.me?.role === 'Admin')
export const isAdmin = computed(() => store.me?.role === 'Admin')
/** Har den inloggade rollen, som grundroll eller tilläggsroll (v1.18)? T.ex. hasRole('Utbildningssamordnare'). */
export const hasRole = (role) => userHasRole(store.me, role)
/** Utbildningssamordnare eller admin: ser allas kompetensplaner och ändrar kompetensmatrisen. */
export const isCoordinator = computed(() => userIsCoordinator(store.me))

// ---------- Toasts ----------
let toastId = 0
export function toast(message, opts = {}) {
  const t = { id: ++toastId, message, type: opts.type || 'info', action: opts.action || null }
  store.toasts.push(t)
  if (store.toasts.length > 3) {
    // Toasts med en åtgärd (t.ex. "Ångra") får stå kvar längst – ta bort äldsta utan åtgärd först.
    const i = store.toasts.slice(0, -1).findIndex((x) => !x.action)
    store.toasts.splice(Math.max(0, i), 1)
  }
  const timeout = opts.timeout ?? (t.type === 'error' ? 0 : t.action ? 6000 : 4000)
  if (timeout) setTimeout(() => dismissToast(t.id), timeout)
  return t.id
}
export function dismissToast(id) {
  const i = store.toasts.findIndex((t) => t.id === id)
  if (i >= 0) store.toasts.splice(i, 1)
}
export const toastError = (e) => toast(e?.message || String(e), { type: 'error' })

// ---------- Förslag ----------
/** Antal nya förslag, för markeringen vid Admin i menyn. Bara admin hanterar förslag. */
export async function loadFeedbackSummary() {
  if (store.me?.role !== 'Admin') {
    store.feedbackNew = 0
    return
  }
  try {
    store.feedbackNew = (await api.get('/api/feedback/summary')).new
  } catch {
    /* ignoreras */
  }
}

// ---------- Säkerhetslarm och medarbetarsamtal (v1.28) ----------
const isDemo = import.meta.env.VITE_DEMO === 'true'
const anchorKey = () => `rk-larmkvitto-${store.me?.id}`

/**
 * Hämtar larmen. Webbläsaren sparar senaste larmnumret och kontrollsumman (kvittot). Servern kontrollerar kvittot mot
 * sin kedja: saknas larmet eller har det en annan summa, har larm tagits bort eller ändrats utanför appen.
 */
export async function loadSecurityAlerts() {
  if (isDemo || !store.me) {
    store.security = { alerts: [], new: 0, chainOk: true, loaded: true }
    store.conversationsMine = 0
    return
  }
  try {
    const [data, mine] = await Promise.all([api.get('/api/security-alerts'), api.get('/api/conversations/mine')])
    store.conversationsMine = mine.length
    const saved = JSON.parse(readLS(anchorKey(), 'null'))
    if (saved?.lastId && (data.alerts.length || saved)) {
      const res = await api.post('/api/security-alerts/anchor', saved)
      if (!res.ok) {
        // Servern har larmat. Hämta igen så att larmet syns direkt.
        Object.assign(data, await api.get('/api/security-alerts'))
      }
    }
    if (data.lastId) writeLS(anchorKey(), JSON.stringify({ lastId: data.lastId, lastHash: data.lastHash }))
    store.security = { ...data, loaded: true }
  } catch {
    /* ignoreras: larmen hämtas igen vid nästa bevakning */
  }
}

export async function ackSecurityAlert(id, comment) {
  await api.post(`/api/security-alerts/${id}/ack`, { comment: comment || null })
  await loadSecurityAlerts()
}

// ---------- Planerad frånvaro (v1.32) ----------
/** Planerad frånvaro finns bara i den riktiga installationen, för inloggade. */
export const absencesEnabled = computed(() => !isDemo && !!store.me)

/** Att hantera: frånvaro att godkänna, notiser och den egna frånvaron framåt. Siffran syns vid Frånvaro i menyn. */
export async function loadAbsenceInbox() {
  if (isDemo || !store.me) {
    store.absenceInbox = null
    return
  }
  try {
    store.absenceInbox = await api.get('/api/absences/inbox')
  } catch {
    /* ignoreras: hämtas igen vid nästa ändring */
  }
}

/** Checklistor när någon börjar eller slutar (v1.39): Dina uppgifter och uppgifterna under Att hantera på Översikt. */
export async function loadChecklistInbox() {
  if (isDemo || !store.me) {
    store.checklistInbox = null
    return
  }
  try {
    store.checklistInbox = await api.get('/api/checklists/inbox')
  } catch {
    /* ignoreras: hämtas igen när Översikt öppnas */
  }
}

/** Ledningsgruppen (v1.45): är den inloggade med, nästa möte, påminnelsen och egna öppna åtgärder. */
export async function loadLeadership() {
  if (isDemo || !store.me) {
    store.leadership = null
    return
  }
  try {
    store.leadership = await api.get('/api/leadership/me')
  } catch {
    store.leadership = null
  }
}

/** Avvikande arbetsdagar (v1.35): klämdagar och förkortade dagar, för kalendrarna och kapaciteten. */
export async function loadWorkdays() {
  try {
    setWorkdayExceptions(await api.get('/api/workdays'))
    store.workdaysVersion++
  } catch {
    /* ignoreras: kalendrarna visar då bara helgdagarna */
  }
}

// ---------- Tema ----------
export function setTheme(theme) {
  store.theme = theme
  document.documentElement.setAttribute('data-theme', theme)
  writeLS('rk-theme', theme)
}

// ---------- Inloggning ----------
export async function loadMe() {
  try {
    store.me = await api.get('/api/auth/me')
  } catch {
    store.me = null
  } finally {
    store.meLoaded = true
    syncPrefs()
  }
}
export async function login(userName, password) {
  store.me = await api.post('/api/auth/login', { userName, password })
  syncPrefs()
  return store.me
}
// Vad inloggningssidan ska visa: om SSO är på och knappens text (v1.26).
export async function loadAuthConfig() {
  if (!store.authConfig) {
    try {
      store.authConfig = await api.get('/api/auth/config')
    } catch {
      return { sso: false }
    }
  }
  return store.authConfig
}
export async function logout() {
  const viaSso = store.me?.viaSso
  await flushSaves()
  await prefs.flush()
  // Inloggad med SSO: logga ut även hos identitetsleverantören (sidan lämnas och kommer tillbaka till /).
  if (viaSso && (await loadAuthConfig()).ssoSignOut) {
    window.location.href = '/api/auth/sso/logout'
    return
  }
  await api.post('/api/auth/logout')
  store.me = null
  syncPrefs()
  history.clear()
  toast('Du är utloggad.')
}

// ---------- Version & nyheter ----------
export async function loadVersion() {
  try {
    const [v, releases] = await Promise.all([api.get('/api/version'), api.get('/api/releases')])
    store.version = v
    store.releases = releases || []
  } catch {
    /* ignoreras */
  }
}
export const unseenReleases = computed(() =>
  store.releases.filter((r) => !store.lastSeenVersion || compareVersions(r.version, store.lastSeenVersion) > 0),
)
export function markReleasesSeen() {
  const latest = store.releases[0]?.version
  if (latest) {
    store.lastSeenVersion = latest
    writeLS('rk-last-seen-version', latest)
  }
}

// ---------- Planering ----------
export function setYear(y) {
  store.year = y
  writeLS('rk-year', String(y))
}

function prepareAllocation(a) {
  a._server = [...a.hours]
  return a
}

export async function loadPlanning(year = store.year, { silent = false } = {}) {
  if (!silent) store.loading = true
  store.loadError = null
  try {
    await flushSaves()
    const p = await api.get(`/api/planning?year=${year}`)
    p.allocations.forEach(prepareAllocation)
    // Behåll lokala osparade ändringar om sådana hunnit uppstå under laddningen.
    for (const [key, pend] of pending) {
      const a = p.allocations.find((x) => x.id === pend.allocationId)
      if (a && key) a.hours[pend.month - 1] = pend.hours
    }
    store.planning = p
    store.planningYear = year
    store.remoteChange = null
    syncHistory()
  } catch (e) {
    store.loadError = e.message
    if (!silent) toastError(e)
  } finally {
    store.loading = false
  }
}

export const index = computed(() => {
  const p = store.planning
  if (!p) return null
  const byId = (list) => new Map(list.map((x) => [x.id, x]))
  const allocByResource = new Map()
  const allocByAssignment = new Map()
  for (const a of p.allocations) {
    if (!allocByResource.has(a.resourceId)) allocByResource.set(a.resourceId, [])
    allocByResource.get(a.resourceId).push(a)
    if (!allocByAssignment.has(a.assignmentId)) allocByAssignment.set(a.assignmentId, [])
    allocByAssignment.get(a.assignmentId).push(a)
  }
  return {
    teams: byId(p.teams),
    resources: byId(p.resources),
    assignments: byId(p.assignments),
    objects: byId(p.objects),
    allocByResource,
    allocByAssignment,
  }
})

export const thresholds = computed(() => store.planning?.settings ?? undefined)

// ---------- Kontaktpersoner (v1.14) ----------
/** Kontaktregistret, uppslag på namn och id. Följer med planeringen. */
export const contactIndex = computed(() => buildContactIndex(store.planning?.contacts ?? []))
/** Kontaktpersonen med namnet, eller null. */
export const contactFor = (name) => findContact(contactIndex.value, name)
/** Ersättaren för kontaktpersonen med namnet, eller null. */
export const contactSubstitute = (name) => substituteFor(contactIndex.value, name)

/** Planerade timmar per månad för en resurs (live, inkl. osparade ändringar). */
export function resourceAllocated(resourceId) {
  const rows = index.value?.allocByResource.get(resourceId) ?? []
  const out = new Array(12).fill(0)
  for (const r of rows) for (let m = 0; m < 12; m++) out[m] += r.hours[m] || 0
  return out
}

/** Fördelat totalt (alla år) för ett uppdrag, live. */
export function assignmentAllocatedTotal(assignment) {
  const rows = index.value?.allocByAssignment.get(assignment.id) ?? []
  const liveYear = sum(rows.map((r) => sum(r.hours)))
  return assignment.allocatedTotal - assignment.allocatedYear + liveYear
}
export function assignmentYearByMonth(assignmentId) {
  const rows = index.value?.allocByAssignment.get(assignmentId) ?? []
  const out = new Array(12).fill(0)
  for (const r of rows) for (let m = 0; m < 12; m++) out[m] += r.hours[m] || 0
  return out
}
export const assignmentRemaining = (a) => a.estimatedHours - assignmentAllocatedTotal(a)

// ---------- Ångra / gör om ----------
// Varje användaråtgärd blir ett steg som ångras i ett svep (se utils/history.js).
const history = createHistory({ limit: 100, onChange: syncHistory })
let txn = null // pågående steg som samlar flera celler (batch)
let historyToast = null
const historyListeners = new Set()

function syncHistory() {
  store.history = history.peek(store.planningYear)
}

/** Läsbart namn på en uppdragsrad: "Uppdrag · Resurs". */
export function allocationLabel(allocation) {
  const idx = index.value
  return [idx?.assignments.get(allocation?.assignmentId)?.name, idx?.resources.get(allocation?.resourceId)?.name]
    .filter(Boolean)
    .join(' · ')
}
const findAllocation = (id) => store.planning?.allocations.find((x) => x.id === id)

function trackCell(allocation, month, old, hours) {
  const change = { allocationId: allocation.id, month, old: old || 0, hours: hours || 0 }
  if (txn) return txn.push(change)
  pushCells(() => `${allocationLabel(allocation)}, ${MONTHS[month]}: ${change.old} → ${change.hours} h`, [change])
}

// Ett nytt steg gör att "Gör om" i en tidigare toast inte längre gäller.
function recordStep(year, step) {
  if (historyToast) dismissToast(historyToast)
  historyToast = null
  return history.push(year, step)
}

function pushCells(label, changes) {
  const merged = mergeCellChanges(changes)
  const year = store.planningYear
  if (!merged.length || year == null) return null
  const apply = (direction) =>
    store.planningYear !== year
      ? { applied: 0, skipped: merged.length }
      : applyCellChanges(
          merged,
          direction,
          (id, m) => findAllocation(id)?.hours[m],
          (id, m, h) => setCell(findAllocation(id), m, h, { record: false }),
        )
  return recordStep(year, {
    label: typeof label === 'function' ? label(merged) : label,
    undo: () => apply('undo'),
    redo: () => apply('redo'),
  })
}

/**
 * Samla alla cellförändringar i fn till ett enda ångra-steg. Returnerar steget (för t.ex. en
 * "Ångra"-knapp i en toast), eller null om inget ändrades. label kan vara en funktion som anropas
 * efter fn.
 */
export function batch(label, fn) {
  if (txn) {
    fn() // nästlat anrop ingår i det yttre steget
    return null
  }
  txn = []
  let changes
  try {
    fn()
  } finally {
    changes = txn
    txn = null
  }
  return pushCells(label, changes)
}

/** Registrera ett eget steg (t.ex. kapacitet eller kommentar) i aktuellt års historik. */
function pushStep(step) {
  return store.planningYear == null ? null : recordStep(store.planningYear, step)
}

/** Lyssna på ångra/gör om (t.ex. för att markera ändrade celler). Returnerar avregistrering. */
export function onHistoryApplied(fn) {
  historyListeners.add(fn)
  return () => historyListeners.delete(fn)
}

const cellWord = (n) => (n === 1 ? '1 cell' : `${n} celler`)

async function runHistory(kind, id = null, year = store.planningYear) {
  if (txn || year == null) return null
  if (historyToast) dismissToast(historyToast)
  historyToast = null
  let res
  try {
    res = kind === 'undo' ? await history.undo(year, id) : await history.redo(year)
  } catch (e) {
    toastError(e)
    return null
  }
  if (res?.busy) return null
  // Toasts med "Ångra" för ett steg som nu är ångrat behövs inte längre.
  if (res && kind === 'undo') store.toasts.filter((t) => t.action?.stepId === res.step.id).forEach((t) => dismissToast(t.id))
  if (!res) {
    historyToast = toast(
      id != null ? 'Ändringen är redan ångrad.' : kind === 'undo' ? 'Inget att ångra.' : 'Inget att göra om.',
      { timeout: 1800 },
    )
    return null
  }
  const verb = kind === 'undo' ? 'Ångrade' : 'Gjorde om'
  if (!res.applied) {
    historyToast = toast(`Kunde inte ${kind === 'undo' ? 'ångra' : 'göra om'} "${res.step.label}" – värdena har ändrats sedan dess.`, {
      timeout: 6000,
    })
  } else {
    const note = res.skipped ? ` ${cellWord(res.skipped)} hade ändrats sedan dess och lämnades orörda.` : ''
    historyToast = toast(`${verb}: ${res.step.label}.${note}`, {
      timeout: res.skipped ? 7000 : 4000,
      action:
        kind === 'undo'
          ? { label: 'Gör om', fn: () => redo() }
          : { label: 'Ångra', fn: () => undo() },
    })
  }
  historyListeners.forEach((fn) => fn(res))
  return res
}

export const undo = () => runHistory('undo')
export const redo = () => runHistory('redo')

/** Åtgärd för en toast: "Ångra" för just det här steget. */
export const undoAction = (step) => (step ? { label: 'Ångra', fn: () => undoStep(step), stepId: step.id } : null)

/** Ångra ett visst steg (från en toast), även om nyare ändringar har gjorts efter det. */
export function undoStep(step) {
  if (!step) return null
  if (step.year !== store.planningYear) {
    toast(`Ändringen gjordes i planeringen för ${step.year}. Byt år för att ångra den.`, { timeout: 5000 })
    return null
  }
  return runHistory('undo', step.id, step.year)
}

// ---------- Sparkö för celler (debounce 600 ms) ----------
const pending = new Map()
let saveTimer = null
let saving = null

export function setCell(allocation, monthIndex, hours, { record = true } = {}) {
  const old = allocation.hours[monthIndex]
  if (old === hours) return
  if (record) trackCell(allocation, monthIndex, old, hours)
  allocation.hours[monthIndex] = hours
  pending.set(`${allocation.id}:${monthIndex + 1}`, {
    allocationId: allocation.id,
    month: monthIndex + 1,
    hours,
    expected: allocation._server?.[monthIndex] ?? 0,
  })
  store.save.state = 'pending'
  clearTimeout(saveTimer)
  saveTimer = setTimeout(flushSaves, 600)
}

/** Sätt en hel rad som ett ångra-steg. Returnerar steget, eller null om inget ändrades. */
export function setRow(allocation, hours, label) {
  return batch(label, () => hours.forEach((h, m) => setCell(allocation, m, h)))
}

// ---------- Kapacitet och kommentarer (sparas direkt, kan ångras) ----------
const sameCapacity = (a, b) => (a?.hours ?? null) === (b?.hours ?? null)

async function putCapacity(resourceId, year, monthIndex, value) {
  await api.put(`/api/resources/${resourceId}/absences`, {
    year,
    month: monthIndex + 1,
    hours: value ? value.hours : null,
    reason: value?.reason ?? null,
  })
  await loadPlanning(year, { silent: true })
}

/**
 * Sätt avvikande kapacitet för en månad. value = { hours, reason }, eller null för att återgå till
 * standardkapaciteten. Ändringen kan ångras.
 */
export async function setCapacity(resource, monthIndex, value) {
  const year = store.planningYear
  const ex = resource.absences.find((a) => a.month === monthIndex + 1)
  const before = ex ? { hours: ex.hours, reason: ex.reason ?? null } : null
  await putCapacity(resource.id, year, monthIndex, value)
  if (sameCapacity(before, value) && (before?.reason ?? null) === (value?.reason ?? null)) return null
  const apply = async (expect, next) => {
    const r = store.planningYear === year ? store.planning?.resources.find((x) => x.id === resource.id) : null
    const cur = r?.absences.find((a) => a.month === monthIndex + 1) ?? null
    if (!r || !sameCapacity(cur, expect)) return { applied: 0, skipped: 1 }
    await putCapacity(resource.id, year, monthIndex, next)
    return { applied: 1, skipped: 0 }
  }
  return pushStep({
    label: `Kapacitet ${MONTHS[monthIndex]} för ${resource.name}`,
    undo: () => apply(value, before),
    redo: () => apply(before, value),
  })
}

// ---------- Sysselsättning i perioder (v1.15, sparas direkt, kan ångras) ----------
const periodKey = (list) => JSON.stringify(cleanPeriods(list))

async function putEmployment(resourceId, year, periods) {
  await api.put(`/api/resources/${resourceId}/employment?year=${year}`, { periods: cleanPeriods(periods) })
  await loadPlanning(year, { silent: true })
}

/** Ersätt resursens sysselsättningsperioder. Returnerar ett ångra-steg, eller null om inget ändrades. */
export async function setEmployment(resource, periods) {
  const year = store.planningYear
  const before = cleanPeriods(resource.employmentPeriods)
  const after = cleanPeriods(periods)
  if (periodKey(before) === periodKey(after)) return null
  await putEmployment(resource.id, year, after)
  const apply = async (expect, next) => {
    const r = store.planning?.resources.find((x) => x.id === resource.id)
    if (!r || periodKey(r.employmentPeriods) !== periodKey(expect)) return { applied: 0, skipped: 1 }
    await putEmployment(resource.id, store.planningYear, next)
    return { applied: 1, skipped: 0 }
  }
  return pushStep({
    label: `Sysselsättning för ${resource.name}`,
    undo: () => apply(after, before),
    redo: () => apply(before, after),
  })
}

/** Spara kommentar på en uppdragsrad. Ändringen kan ångras. */
export async function setNote(allocation, text) {
  const before = allocation.note ?? null
  const after = String(text ?? '').trim() || null
  if (before === after) return null
  const put = async (id, note) => {
    await api.put(`/api/allocations/${id}/note`, { note: note ?? '' })
    const a = findAllocation(id)
    if (a) a.note = note
  }
  await put(allocation.id, after)
  const apply = async (expect, next) => {
    const a = findAllocation(allocation.id)
    if (!a || (a.note ?? null) !== expect) return { applied: 0, skipped: 1 }
    await put(a.id, next)
    return { applied: 1, skipped: 0 }
  }
  return pushStep({
    label: `Kommentar på ${allocationLabel(allocation)}`,
    undo: () => apply(after, before),
    redo: () => apply(before, after),
  })
}

export const hasPendingSaves = () => pending.size > 0 || !!saving

export async function flushSaves({ force = false, cells = null } = {}) {
  clearTimeout(saveTimer)
  if (saving) await saving
  if (!pending.size && !cells) return
  const batch = cells ?? [...pending.values()]
  if (!cells) pending.clear()
  const year = store.planningYear ?? store.year
  store.save.state = 'saving'
  saving = (async () => {
    try {
      const res = await api.put('/api/allocations/cells', { year, cells: batch, force })
      for (const u of res.updated) {
        const a = store.planning?.allocations.find((x) => x.id === u.id)
        if (!a) continue
        for (let m = 0; m < 12; m++) {
          a._server[m] = u.hours[m]
          if (!pending.has(`${a.id}:${m + 1}`)) a.hours[m] = u.hours[m]
        }
      }
      if (res.conflicts.length) handleConflicts(res.conflicts)
      store.save = { state: 'saved', at: new Date(), error: null }
    } catch (e) {
      // Lägg tillbaka i kön så att inget tappas bort.
      for (const c of batch) {
        const key = `${c.allocationId}:${c.month}`
        if (!pending.has(key)) pending.set(key, c)
      }
      store.save = { state: 'error', at: null, error: e.message }
      toast(`Kunde inte spara: ${e.message}`, {
        type: 'error',
        action: { label: 'Försök igen', fn: () => flushSaves() },
      })
    } finally {
      saving = null
    }
  })()
  await saving
}

function handleConflicts(conflicts) {
  const idx = index.value
  const names = conflicts
    .slice(0, 3)
    .map((c) => {
      const a = store.planning.allocations.find((x) => x.id === c.allocationId)
      const r = a && idx?.resources.get(a.resourceId)
      return `${r?.name ?? ''} ${['jan', 'feb', 'mar', 'apr', 'maj', 'jun', 'jul', 'aug', 'sep', 'okt', 'nov', 'dec'][c.month - 1]}`
    })
    .join(', ')
  const who = [...new Set(conflicts.map((c) => c.changedBy).filter(Boolean))].join(', ') || 'någon annan'
  // Servern vinner tills användaren väljer att skriva över.
  for (const c of conflicts) {
    const a = store.planning.allocations.find((x) => x.id === c.allocationId)
    if (a) {
      a.hours[c.month - 1] = c.current
      a._server[c.month - 1] = c.current
    }
  }
  toast(`${who} hann ändra samma cell (${names}). Deras värde visas nu.`, {
    type: 'error',
    action: {
      label: 'Använd mina värden',
      fn: () => {
        for (const c of conflicts) {
          const a = store.planning.allocations.find((x) => x.id === c.allocationId)
          if (a) a.hours[c.month - 1] = c.attempted
        }
        flushSaves({
          force: true,
          cells: conflicts.map((c) => ({ allocationId: c.allocationId, month: c.month, hours: c.attempted })),
        })
      },
    },
  })
}

// ---------- Strukturella ändringar ----------
export async function createAllocation(resourceId, assignmentId, hours = null) {
  const res = await api.post('/api/allocations', {
    resourceId,
    assignmentId,
    year: store.planningYear ?? store.year,
    hours,
  })
  await loadPlanning(store.planningYear ?? store.year, { silent: true })
  return res
}

export async function deleteAllocation(id) {
  await flushSaves()
  await api.del(`/api/allocations/${id}`)
  await loadPlanning(store.planningYear ?? store.year, { silent: true })
}

export async function moveAllocation(id, resourceId) {
  await flushSaves()
  const res = await api.put(`/api/allocations/${id}/move`, { resourceId })
  await loadPlanning(store.planningYear ?? store.year, { silent: true })
  return res
}

export async function reorderBacklog(ids) {
  const p = store.planning
  if (p) {
    const order = new Map(ids.map((id, i) => [id, i + 1]))
    let n = ids.length
    for (const a of [...p.assignments].sort((x, y) => x.priority - y.priority)) {
      a.priority = order.get(a.id) ?? ++n
    }
    p.assignments.sort((x, y) => x.priority - y.priority)
  }
  await api.put('/api/assignments/order', ids)
}

// ---------- Bevakning: nya ändringar och nya versioner ----------
let pollers = []
export function startPolling() {
  stopPolling()
  pollers.push(
    setInterval(async () => {
      if (document.hidden || !store.planning) return
      try {
        const latest = await api.get('/api/changes/latest')
        if (latest && latest.id > store.planning.lastChangeId) {
          const mine = latest.user === store.me?.displayName
          // Ett nytt förslag ändrar inget i planeringen: ingen omladdning eller notis, men admin ser att det finns nya.
          if (latest.entityType === 'Förslag' && latest.id === store.planning.lastChangeId + 1) {
            store.planning.lastChangeId = latest.id
            loadFeedbackSummary()
          } else if (mine) {
            store.planning.lastChangeId = latest.id
          } else if (!hasPendingSaves() && !store.focus) {
            await loadPlanning(store.planningYear, { silent: true })
            toast(`Uppdaterat: ${latest.user} – ${latest.summary}`, { timeout: 5000 })
          } else {
            store.remoteChange = latest
          }
        }
      } catch {
        /* nätverksfel ignoreras vid bevakning */
      }
    }, 20000),
  )
  // Säkerhetslarmen hämtas varje minut, så att ett nytt larm syns direkt på Översikt.
  pollers.push(
    setInterval(() => {
      if (!document.hidden && store.me) loadSecurityAlerts()
    }, 60000),
  )
  pollers.push(
    setInterval(async () => {
      if (document.hidden || !store.version) return
      try {
        const v = await api.get('/api/version')
        if (v.version !== store.version.version || v.startedAt !== store.version.startedAt) store.newVersion = v
      } catch {
        /* ignoreras */
      }
    }, 120000),
  )
}
export function stopPolling() {
  pollers.forEach(clearInterval)
  pollers = []
}

window.addEventListener('beforeunload', (e) => {
  if (pending.size) {
    flushSaves()
    e.preventDefault()
  }
})

export function toggleSidebarPinned() {
  store.ui.sidebarPinned = !store.ui.sidebarPinned
  writeLS('rk-sidebar-pinned', store.ui.sidebarPinned ? '1' : '0')
}
export function toggleTopbarPinned() {
  store.ui.topbarPinned = !store.ui.topbarPinned
  writeLS('rk-topbar-pinned', store.ui.topbarPinned ? '1' : '0')
}
