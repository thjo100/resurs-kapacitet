<script setup>
// Kompetensmatrisen (/kompetensmatris, v1.19): träden som organisationskarta, lista eller Kod-vy (F7). Sök, zoom,
// kurser och panelen för ett område. Utbildningssamordnaren och admin ändrar träden, kurserna och inställningarna.
// v1.21: linserna Behov och täckning (alla) och Nivåer (planerare, samordnare och admin), Jag är intresserad på kurser,
// och adresserna ?omrade= och ?kurs= (från sökningen och översikten).
import { computed, nextTick, onBeforeUnmount, onMounted, provide, ref, watch } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { canEdit as isPlanner, isCoordinator, store, toast, toastError } from '../store.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'
import CompetencyBox from '../components/CompetencyBox.vue'
import CompetencyBranch from '../components/CompetencyBranch.vue'
import CompetencyAddInput from '../components/CompetencyAddInput.vue'
import CompetencyPanel from '../components/CompetencyPanel.vue'
import CompetencyNodeDialog from '../components/CompetencyNodeDialog.vue'
import CompetencyCode from '../components/CompetencyCode.vue'
import CompetencySettings from '../components/CompetencySettings.vue'
import CourseDialog from '../components/CourseDialog.vue'
import { confirmDialog } from '../components/dialogs.js'
import {
  buildIndex,
  byStart,
  courseIcs,
  courseStatus,
  formatWhen,
  levelsText,
  pathText,
  searchTree,
  subtree,
} from '../utils/competency.js'

const route = useRoute()
const router = useRouter()

const model = ref(null)
const loadError = ref(null)
const canEdit = computed(() => isCoordinator.value)
const index = computed(() => buildIndex(model.value?.nodes ?? []))
const courses = computed(() => model.value?.courses ?? [])
const skills = computed(() => new Map((model.value?.skills ?? []).map((s) => [s.id, s])))
const focusAreas = computed(() => new Map((model.value?.focusAreas ?? []).map((a) => [a.id, a])))
const coverage = computed(() => new Map(Object.entries(model.value?.coverage ?? {}).map(([k, v]) => [Number(k), v])))
const roots = computed(() => index.value.kidsOf(null))
const now = ref(new Date())
let clock = null

async function load() {
  try {
    model.value = await api.get('/api/competency/model')
    loadError.value = null
    // Kurslistan som är öppen visar de nya siffrorna för intresse.
    if (courseList.value) {
      const byId = new Map(model.value.courses.map((c) => [c.id, c]))
      courseList.value = { ...courseList.value, list: courseList.value.list.map((c) => byId.get(c.id) ?? c) }
    }
  } catch (e) {
    loadError.value = e.message
  }
}
// ?omrade= öppnar panelen och ?kurs= kursen, i rätt träd. Adressen rensas sedan, så att panelen går att stänga.
watch(
  () => [model.value, route.query.omrade, route.query.kurs],
  () => {
    if (!model.value) return
    const nodeId = Number(route.query.omrade)
    const courseId = Number(route.query.kurs)
    const course = courseId ? courses.value.find((c) => c.id === courseId) : null
    const target = nodeId || course?.nodeId
    if (!target || !index.value.byId.has(target)) return
    let rootId = target
    for (let n = index.value.byId.get(target); n?.parentId != null; n = index.value.byId.get(n.parentId)) rootId = n.parentId
    const { omrade, kurs, ...rest } = route.query
    router.replace({ query: { ...rest, trad: rootId } })
    if (nodeId) selectedId.value = nodeId
    if (course) cm.showCourses([course])
  },
)
onMounted(() => {
  load()
  clock = setInterval(() => (now.value = new Date()), 60_000)
  window.addEventListener('keydown', onGlobalKey)
  mqMobile.addEventListener?.('change', onMq)
})
onBeforeUnmount(() => {
  clearInterval(clock)
  window.removeEventListener('keydown', onGlobalKey)
  mqMobile.removeEventListener?.('change', onMq)
})

// ---------- Träd, läge och adress ----------

const treeId = computed(() => {
  const fromQuery = Number(route.query.trad)
  if (roots.value.some((r) => r.id === fromQuery)) return fromQuery
  return roots.value[0]?.id ?? null
})
const root = computed(() => index.value.byId.get(treeId.value) ?? null)
const MODES = [
  { value: 'karta', label: 'Karta', icon: 'tree' },
  { value: 'lista', label: 'Lista', icon: 'list' },
  { value: 'kod', label: 'Kod', icon: 'code' },
  { value: 'installningar', label: 'Inställningar', icon: 'settings' },
]
const mqMobile = window.matchMedia('(max-width: 767px)')
const mobile = ref(mqMobile.matches)
const onMq = () => (mobile.value = mqMobile.matches)
const mode = computed(() => {
  const m = String(route.query.vy ?? '')
  if (MODES.some((x) => x.value === m)) return m === 'karta' && mobile.value ? 'lista' : m
  // Under 768 px visas trädet som en indragen lista.
  return mobile.value ? 'lista' : 'karta'
})
// ---------- Linser (v1.21) ----------
const LENSES = computed(() => [
  { value: '', label: 'Ingen lins' },
  { value: 'tackning', label: 'Behov och täckning' },
  ...(isPlanner.value || isCoordinator.value ? [{ value: 'nivaer', label: 'Nivåer' }] : []),
])
const lens = computed(() => (LENSES.value.some((l) => l.value === route.query.lins) ? route.query.lins : ''))
const levels = ref(null)
const levelTeam = ref('')
const levelsBy = computed(() => new Map((levels.value?.nodes ?? []).map((n) => [n.nodeId, n])))
async function loadLevels() {
  if (lens.value !== 'nivaer') return
  try {
    levels.value = await api.get(`/api/competency/levels${levelTeam.value ? `?team=${levelTeam.value}` : ''}`)
  } catch (e) {
    levels.value = null
    toastError(e)
  }
}
watch([lens, levelTeam], loadLevels, { immediate: true })
const levelTeams = computed(() => (store.planning?.teams ?? []).filter((t) => t.isActive !== false))

function setQuery(patch) {
  router.replace({ query: { ...route.query, ...patch } })
}
const codeView = ref(null)
const codeDirty = ref(false)
async function leaveCode() {
  if (!codeDirty.value) return true
  return confirmDialog({ title: 'Lämna Kod-vyn?', message: 'Ändringarna i koden har inte sparats.', confirmLabel: 'Lämna utan att spara', danger: true })
}
async function setMode(m) {
  if (mode.value === 'kod' && m !== 'kod' && !(await leaveCode())) return
  codeDirty.value = false
  setQuery({ vy: m })
  if (m === 'kod') nextTick(() => codeView.value?.focus())
}
async function setTree(id) {
  if (mode.value === 'kod' && !(await leaveCode())) return
  codeDirty.value = false
  selectedId.value = null
  setQuery({ trad: id })
}
onBeforeRouteLeave(async () => (mode.value === 'kod' ? leaveCode() : true))

// F7 = Kod, Skift+F7 = Karta (som i den gamla appen).
function onGlobalKey(e) {
  if (e.key !== 'F7' || document.querySelector('[role="dialog"]')) return
  e.preventDefault()
  setMode(e.shiftKey ? (mobile.value ? 'lista' : 'karta') : 'kod')
}

// ---------- Fäll ut och ihop ----------

// Standard: rotens kategorier är utfällda, allt under dem ihopfällt. Avvikelserna sparas i webbläsaren.
const STORE_KEY = 'rk-kompetensmatris-toggled'
const toggled = ref(new Set(JSON.parse(localStorage.getItem(STORE_KEY) || '[]')))
const query = ref('')
const search = computed(() => searchTree(index.value, treeId.value, query.value))
const matches = computed(() => search.value.matches)
function isOpen(n, depth) {
  if (depth === 0 || search.value.open.has(n.id)) return true
  const byDefault = depth <= 1
  return toggled.value.has(n.id) ? !byDefault : byDefault
}
function saveToggled() {
  try {
    localStorage.setItem(STORE_KEY, JSON.stringify([...toggled.value]))
  } catch {
    /* privat läge */
  }
}
function setOpen(n, depth, open) {
  const next = new Set(toggled.value)
  if (open === depth <= 1) next.delete(n.id)
  else next.add(n.id)
  toggled.value = next
  saveToggled()
}
function depthOf(id) {
  let d = 0
  for (let n = index.value.byId.get(id); n?.parentId != null && d < 1000; n = index.value.byId.get(n.parentId)) d++
  return d
}
function setAllOpen(open) {
  if (!root.value) return
  const next = new Set(toggled.value)
  for (const n of subtree(index.value, root.value.id)) {
    const byDefault = depthOf(n.id) <= 1
    if (open === byDefault) next.delete(n.id)
    else next.add(n.id)
  }
  toggled.value = next
  saveToggled()
}
function firstMatch() {
  const id = matches.value[0]
  if (id) nextTick(() => document.querySelector(`.tree [data-id="${id}"]`)?.scrollIntoView({ block: 'center', inline: 'center', behavior: 'smooth' }))
}

// ---------- Zoom ----------

const zoom = ref(Number(localStorage.getItem('rk-kompetensmatris-zoom')) || 1)
function setZoom(v) {
  zoom.value = Math.round(Math.min(2, Math.max(0.4, v)) * 10) / 10
  try {
    localStorage.setItem('rk-kompetensmatris-zoom', String(zoom.value))
  } catch {
    /* privat läge */
  }
}

// ---------- Linjen mellan kategorierna ----------

const rootRow = ref(null)
const catsEl = ref(null)
const bar = ref({ left: 0, width: 0, hidden: true })
function drawBar() {
  const ul = catsEl.value
  const r = rootRow.value?.querySelector('.box')
  if (!ul || !r) return
  const heads = [...ul.querySelectorAll(':scope > .cat > .box'), r]
  const u = ul.getBoundingClientRect()
  if (heads.length < 2 || !u.width) return (bar.value = { hidden: true })
  const xs = heads.map((e) => {
    const b = e.getBoundingClientRect()
    return ((b.left + b.width / 2 - u.left) / u.width) * 100
  })
  const left = Math.min(...xs)
  bar.value = { left, width: Math.max(...xs) - left, hidden: false }
}
let ro = null
watch([catsEl, model, zoom, toggled, query], () => nextTick(drawBar), { flush: 'post' })
watch(catsEl, (el) => {
  ro?.disconnect()
  if (el && window.ResizeObserver) {
    ro = new ResizeObserver(() => drawBar())
    ro.observe(el)
  }
})
onBeforeUnmount(() => ro?.disconnect())

// ---------- Kartans höjd ----------
// Kartan fyller fönstret nedanför sig i stället för en fast höjd, så att den
// bara får egen rullning när trädet inte får plats (v1.44.5).
const canvasEl = ref(null)
const canvasTop = ref(0)
function measureCanvas() {
  const el = canvasEl.value
  if (el) canvasTop.value = Math.round(el.getBoundingClientRect().top + window.scrollY)
}
// Anpassa: zooma ut så att hela trädets bredd syns, men aldrig över 100 %.
function fitZoom() {
  const el = canvasEl.value
  const cats = catsEl.value
  if (!el || !cats) return
  // Kategoriraden är det bredaste i kartan; mät den utan nuvarande zoom.
  const pad = 2 * parseFloat(getComputedStyle(cats.parentElement).paddingLeft || 0)
  const natural = cats.getBoundingClientRect().width / zoom.value + pad
  const fit = Math.floor(Math.min(1, el.clientWidth / natural) * 10) / 10
  setZoom(fit)
}
let pageRo = null
watch(canvasEl, (el) => {
  pageRo?.disconnect()
  if (!el) return
  measureCanvas()
  // Det som står ovanför (lins, kursremsa, verktygsrad) kan ändra höjd.
  if (window.ResizeObserver && el.parentElement) {
    pageRo = new ResizeObserver(measureCanvas)
    for (const c of el.parentElement.children) if (c !== el) pageRo.observe(c)
  }
})
onMounted(() => window.addEventListener('resize', measureCanvas))
onBeforeUnmount(() => {
  pageRo?.disconnect()
  window.removeEventListener('resize', measureCanvas)
})

// ---------- Panel och dialoger ----------

const selectedId = ref(null)
const selected = computed(() => index.value.byId.get(selectedId.value) ?? null)
const editing = ref(null)
const courseList = ref(null) // { title, list, past }
const courseEdit = ref(null) // { course, nodeId }

const addingTo = ref(null)
const dragging = ref(null)
const dropTarget = ref(null)

function subtreeIds(id) {
  return subtree(index.value, id).map((n) => n.id)
}

async function run(fn, ok) {
  try {
    const result = await fn()
    await load()
    if (ok) toast(ok)
    return result ?? true
  } catch (e) {
    toastError(e)
    return false
  }
}

const cm = {
  index,
  courses,
  skills,
  focusAreas,
  coverage,
  lens,
  levels,
  levelsBy,
  levelsText,
  isCoordinator,
  canEdit,
  now,
  matches,
  selectedId,
  addingTo,
  dragging,
  dropTarget,
  isOpen,
  setOpen,
  subtreeIds,
  when: (c) => formatWhen(c, now.value),
  select(id) {
    selectedId.value = id
  },
  edit(node) {
    editing.value = node
  },
  startAdding(node) {
    addingTo.value = node.id
    if (!isOpen(node, depthOf(node.id))) setOpen(node, depthOf(node.id), true)
  },
  stopAdding() {
    addingTo.value = null
  },
  async addChild(parent, title) {
    return run(() => api.post('/api/competency/nodes', { parentId: parent.id, title }))
  },
  async addOutline(parent, text) {
    const created = await run(() => api.post('/api/competency/nodes/outline', { parentId: parent.id, text }))
    if (created?.length) toast(`${created.length} områden lades till.`)
    return created
  },
  async move(node, parentId, idx) {
    await run(() => api.post(`/api/competency/nodes/${node.id}/move`, { parentId, index: idx }))
  },
  canDrop(id, targetId) {
    if (id === targetId) return false
    return !subtreeIds(id).includes(targetId) && index.value.byId.get(id)?.parentId !== targetId
  },
  async moveInto(id, targetId) {
    const node = index.value.byId.get(id)
    const target = index.value.byId.get(targetId)
    await run(
      () => api.post(`/api/competency/nodes/${id}/move`, { parentId: targetId, index: index.value.kidsOf(targetId).length }),
      `${node.title} flyttades till ${target.title}.`,
    )
    setOpen(target, depthOf(targetId), true)
  },
  async remove(node) {
    const below = subtree(index.value, node.id)
    const ids = new Set([node.id, ...below.map((n) => n.id)])
    const nCourses = courses.value.filter((c) => ids.has(c.nodeId)).length
    const parts = [
      below.length && `${below.length} ${below.length === 1 ? 'underområde' : 'underområden'}`,
      nCourses && `${nCourses} ${nCourses === 1 ? 'kurs' : 'kurser'}`,
    ].filter(Boolean)
    const ok = await confirmDialog({
      title: node.parentId == null ? `Ta bort hela trädet ${node.title}?` : `Ta bort ${node.title}?`,
      message:
        (parts.length ? `Med ${parts.join(' och ')}. ` : '') +
        'Kompetensplanerna behåller sina rader på området med namnet.',
      confirmLabel: 'Ta bort',
      danger: true,
    })
    if (!ok) return
    if (selectedId.value && ids.has(selectedId.value)) selectedId.value = null
    await run(() => api.del(`/api/competency/nodes/${node.id}`), `${node.title} togs bort.`)
  },
  /** Behov och täckning: med en kopplad kompetens leder klicket till Utvecklare, annars till panelen. */
  openCoverage(node) {
    const linked = (node.skillIds ?? []).map((id) => skills.value.get(id)).filter(Boolean)
    if (linked.length === 1) router.push({ path: '/utvecklare', query: { kompetens: linked[0].name } })
    else selectedId.value = node.id
  },
  showCourses(list) {
    courseList.value = { title: list.length === 1 ? list[0].title : `${list.length} kurser`, list, past: [] }
  },
  editCourse(course, nodeId) {
    courseList.value = null
    courseEdit.value = { course, nodeId: nodeId ?? course?.nodeId }
  },
}
provide('competency', cm)

async function newTree() {
  const title = window.prompt('Namn på det nya trädet, t.ex. en roll som Testare eller Projektledare:')
  if (!title?.trim()) return
  const created = await run(() => api.post('/api/competency/nodes', { parentId: null, title: title.trim() }))
  if (created?.id) setTree(created.id)
}

// ---------- Kurser ----------

const treeCourses = computed(() => {
  if (!root.value) return []
  const ids = new Set([root.value.id, ...subtreeIds(root.value.id)])
  return courses.value.filter((c) => ids.has(c.nodeId)).sort(byStart)
})
const upcoming = computed(() => treeCourses.value.filter((c) => courseStatus(c, now.value) !== 'past'))
const past = computed(() => treeCourses.value.filter((c) => courseStatus(c, now.value) === 'past').reverse())
const courseNodes = computed(() =>
  root.value ? [root.value, ...subtree(index.value, root.value.id)].map((n) => ({ id: n.id, label: pathText(index.value, n.id) })) : [],
)
function openAllCourses() {
  courseList.value = { title: `Kurser i ${root.value.title}`, list: upcoming.value, past: past.value }
}
const showPast = ref(false)
function downloadIcs(c) {
  const blob = new Blob([courseIcs(c)], { type: 'text/calendar' })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob)
  a.download = 'kurs.ics'
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 1000)
}
const nodeTitle = (id) => index.value.byId.get(id)?.title

// Jag är intresserad (v1.21): för den som är inloggad med en resurs.
const interestBusy = ref(false)
async function toggleInterest(c) {
  interestBusy.value = true
  try {
    if (c.interest) await api.del(`/api/competency/courses/${c.id}/interest`)
    else await api.post(`/api/competency/courses/${c.id}/interest`)
    toast(c.interest ? `Du är inte längre anmäld som intresserad av ${c.title}.` : `Du är intresserad av ${c.title}. Samordnaren ser det.`)
    await load()
  } catch (e) {
    toastError(e)
  } finally {
    interestBusy.value = false
  }
}

async function onSaved() {
  editing.value = null
  await load()
}
async function onCourseSaved() {
  courseEdit.value = null
  await load()
}
async function onCodeSaved(m) {
  model.value = m
  codeDirty.value = false
}
</script>

<template>
  <div class="page cm-page" :class="{ wide: mode === 'karta' }">
    <div class="page-head">
      <div>
        <h1>Kompetensmatris</h1>
        <p class="sub">Vad funktionen behöver kunna: områden, prioriteter, nyckelkompetenser och kurser.</p>
      </div>
      <span class="spacer" />
      <div class="segmented" role="group" aria-label="Visa som">
        <button
          v-for="m in MODES.filter((x) => x.value !== 'karta' || !mobile)"
          :key="m.value"
          type="button"
          :aria-pressed="String(mode === m.value)"
          :title="m.value === 'kod' ? 'Kod-vy (F7)' : m.label"
          @click="setMode(m.value)"
        >
          {{ m.label }}
        </button>
      </div>
    </div>

    <div v-if="loadError" class="card empty">
      <Icon name="alert" :size="28" />
      <h3>Kompetensmatrisen gick inte att läsa</h3>
      <p>{{ loadError }}</p>
    </div>
    <div v-else-if="!model" class="skeleton" style="height: 50dvh; border-radius: 10px" />

    <template v-else>
      <div class="toolbar">
        <label v-if="roots.length > 1" class="tree-pick">
          <span class="sr-only">Träd</span>
          <select class="input" :value="treeId" @change="setTree(Number($event.target.value))">
            <option v-for="r in roots" :key="r.id" :value="r.id">{{ r.title }}</option>
          </select>
        </label>
        <strong v-else-if="root" class="tree-name">{{ root.title }}</strong>
        <button v-if="canEdit" type="button" class="btn sm" @click="newTree"><Icon name="plus" :size="14" /> Nytt träd</button>
        <template v-if="root && (mode === 'karta' || mode === 'lista')">
          <label class="search">
            <Icon name="search" :size="14" />
            <span class="sr-only">Sök område</span>
            <input v-model="query" class="input" type="search" placeholder="Sök område…" @keydown.enter="firstMatch" />
          </label>
          <span v-if="query.trim()" class="small muted" role="status">
            {{ matches.length ? `${matches.length} träffar` : 'Inga träffar' }}
          </span>
          <span class="spacer" />
          <label class="lens-pick">
            <span class="sr-only">Lins</span>
            <select class="input sm" :value="lens" @change="setQuery({ lins: $event.target.value || undefined })">
              <option v-for="l in LENSES" :key="l.value" :value="l.value">{{ l.value ? `Lins: ${l.label}` : l.label }}</option>
            </select>
          </label>
          <label v-if="lens === 'nivaer' && levelTeams.length" class="lens-pick">
            <span class="sr-only">Team för nivåerna</span>
            <select v-model="levelTeam" class="input sm">
              <option value="">Alla team</option>
              <option v-for="t in levelTeams" :key="t.id" :value="t.id">{{ t.name }}</option>
            </select>
          </label>
          <button type="button" class="btn sm" @click="setAllOpen(true)"><Icon name="expand" :size="14" /> Expandera alla</button>
          <button type="button" class="btn sm" @click="setAllOpen(false)"><Icon name="collapse" :size="14" /> Fäll ihop</button>
          <div v-if="mode === 'karta'" class="zoom" role="group" aria-label="Zoom">
            <button type="button" class="btn ghost icon sm" aria-label="Zooma ut" @click="setZoom(zoom - 0.1)">−</button>
            <button type="button" class="btn ghost sm" title="Återställ zoom" @click="setZoom(1)">{{ Math.round(zoom * 100) }}%</button>
            <button type="button" class="btn ghost icon sm" aria-label="Zooma in" @click="setZoom(zoom + 0.1)">+</button>
            <button type="button" class="btn ghost sm" title="Anpassa trädet till skärmens bredd" @click="fitZoom">Anpassa</button>
          </div>
        </template>
      </div>

      <!-- Remsan med pågående och kommande kurser i trädet -->
      <div v-if="root && (mode === 'karta' || mode === 'lista') && (upcoming.length || past.length || canEdit)" class="course-strip">
        <Icon name="calendar" :size="14" />
        <span class="small strong">Kurser</span>
        <button v-for="c in upcoming.slice(0, 6)" :key="c.id" type="button" class="strip-item" :class="{ live: courseStatus(c, now) === 'live' }" @click="cm.showCourses([c])">
          <span class="small">{{ c.title }}</span>
          <span class="xs muted">{{ courseStatus(c, now) === 'live' ? 'Pågår nu' : formatWhen(c, now) }} · {{ nodeTitle(c.nodeId) }}</span>
        </button>
        <span v-if="!upcoming.length" class="small muted">Inga kommande kurser.</span>
        <span class="spacer" />
        <button type="button" class="btn ghost sm" @click="openAllCourses">Alla kurser{{ past.length ? ' och tidigare' : '' }}</button>
      </div>

      <p v-if="root && lens && (mode === 'karta' || mode === 'lista')" class="lens-hint small muted" role="status">
        <template v-if="lens === 'tackning'">
          Siffran är antalet personer som har någon av områdets kopplade kompetenser. Röd: prioritet Hög eller Medel och högst en
          person. Klicka för att se vilka.
        </template>
        <template v-else-if="levels">
          Nyckelkompetenserna visar fördelningen av Nu (0–5) i {{ levels.period?.name ?? 'planerna' }} och hur många som vill höja sig.
          <template v-if="!levels.names"> Siffrorna visas när minst {{ levels.minAnswers }} har svarat, och aldrig vem det är.</template>
        </template>
      </p>

      <div v-if="!root" class="card empty">
        <Icon name="tree" :size="28" />
        <h3>Det finns inget träd ännu</h3>
        <p v-if="canEdit">Skapa ett träd, eller importera den gamla kompetensmatrisen under Admin › Import och export.</p>
        <p v-else>Utbildningssamordnaren lägger upp kompetensmatrisen.</p>
        <button v-if="canEdit" type="button" class="btn primary" @click="newTree">Skapa ett träd</button>
      </div>

      <template v-else-if="mode === 'karta'">
        <div ref="canvasEl" class="canvas card" :style="{ '--canvas-top': canvasTop + 'px' }">
          <div class="tree chart" :style="{ zoom }">
            <div ref="rootRow" class="root-row" :class="{ 'has-kids': index.kidsOf(root.id).length || addingTo === root.id }">
              <CompetencyBox :node="root" :depth="0" />
            </div>
            <ul ref="catsEl" class="cats">
              <li class="bar" aria-hidden="true" :hidden="bar.hidden" :style="{ left: bar.left + '%', width: bar.width + '%' }" />
              <li v-for="c in index.kidsOf(root.id)" :key="c.id" class="cat">
                <CompetencyBox :node="c" :depth="1" />
                <CompetencyBranch :node="c" :depth="1" />
              </li>
              <li v-if="addingTo === root.id" class="cat adding"><CompetencyAddInput :parent="root" /></li>
            </ul>
          </div>
        </div>
      </template>

      <template v-else-if="mode === 'lista'">
        <div class="card list-view">
          <div class="tree list">
            <CompetencyBox :node="root" :depth="0" layout="list" />
            <CompetencyBranch :node="root" :depth="0" layout="list" />
          </div>
        </div>
      </template>

      <CompetencyCode
        v-else-if="mode === 'kod'"
        ref="codeView"
        :index="index"
        :root-id="root.id"
        :can-edit="canEdit"
        @dirty="codeDirty = $event"
        @saved="onCodeSaved"
      />

      <CompetencySettings
        v-else
        :levels="model.levels"
        :types="model.types"
        :threshold="model.courseCandidateThreshold"
        :window-days="model.followUpWindowDays"
        :can-edit="canEdit"
        @saved="load"
      />
    </template>

    <CompetencyPanel v-if="selected" :node="selected" @close="selectedId = null" />
    <CompetencyNodeDialog
      v-if="editing"
      :node="editing"
      :index="index"
      :types="model.types"
      :path="pathText(index, editing.id)"
      @close="editing = null"
      @saved="onSaved"
    />
    <CourseDialog
      v-if="courseEdit"
      :course="courseEdit.course"
      :node-id="courseEdit.nodeId"
      :nodes="courseNodes"
      @close="courseEdit = null"
      @saved="onCourseSaved"
    />

    <Modal v-if="courseList" :title="courseList.title" width="560px" @close="courseList = null">
      <div class="stack">
        <p v-if="!courseList.list.length" class="muted small">Inga kommande kurser.</p>
        <article v-for="c in courseList.list" :key="c.id" class="course-card">
          <header class="row">
            <h3>{{ c.title }}</h3>
            <span v-if="courseStatus(c, now) === 'live'" class="badge live">Pågår nu</span>
          </header>
          <p class="small">
            <Icon name="calendar" :size="13" /> {{ formatWhen(c, now) }}
            <span class="muted"> · {{ pathText(index, c.nodeId) }}</span>
          </p>
          <p v-if="c.teacherResource || c.teacherName" class="small">
            Kursledare:
            <RouterLink v-if="c.teacherResource?.slug" :to="`/person/${c.teacherResource.slug}`">{{ c.teacherResource.name }}</RouterLink>
            <template v-else>{{ c.teacherResource?.name || c.teacherName }}</template>
          </p>
          <p v-if="c.description" class="small desc">{{ c.description }}</p>
          <p v-if="c.interested || c.interestedPeople?.length" class="small muted">
            <Icon name="users" :size="13" /> {{ c.interested }} {{ c.interested === 1 ? 'intresserad' : 'intresserade' }}<template v-if="c.interestedPeople?.length">:
              <template v-for="(p, i) in c.interestedPeople" :key="p.id"><RouterLink :to="`/person/${p.slug}`">{{ p.name }}</RouterLink>{{ i < c.interestedPeople.length - 1 ? ', ' : '' }}</template>
            </template>
          </p>
          <div class="row wrap">
            <a v-if="c.url" class="btn primary sm" :href="c.url" target="_blank" rel="noopener noreferrer">
              <Icon name="external" :size="14" /> Anslut i Teams
            </a>
            <button type="button" class="btn sm" @click="downloadIcs(c)"><Icon name="calendar" :size="14" /> Lägg till i kalender</button>
            <button
              v-if="model.hasResource && courseStatus(c, now) !== 'past'"
              type="button"
              class="btn sm"
              :aria-pressed="String(!!c.interest)"
              :disabled="interestBusy"
              @click="toggleInterest(c)"
            >
              <Icon :name="c.interest ? 'check' : 'plus'" :size="14" /> {{ c.interest ? 'Du är intresserad' : 'Jag är intresserad' }}
            </button>
            <span class="spacer" />
            <button v-if="canEdit" type="button" class="btn ghost sm" @click="cm.editCourse(c)"><Icon name="edit" :size="14" /> Redigera</button>
          </div>
        </article>
        <template v-if="courseList.past.length">
          <button type="button" class="btn ghost sm past-toggle" :aria-expanded="String(showPast)" @click="showPast = !showPast">
            Tidigare kurser ({{ courseList.past.length }})
          </button>
          <ul v-if="showPast" class="past">
            <li v-for="c in courseList.past" :key="c.id" class="small">
              <strong>{{ c.title }}</strong> <span class="muted">· {{ formatWhen(c, now) }} · {{ nodeTitle(c.nodeId) }}</span>
              <button v-if="canEdit" type="button" class="btn ghost icon sm" :aria-label="`Redigera ${c.title}`" @click="cm.editCourse(c)">
                <Icon name="edit" :size="13" />
              </button>
            </li>
          </ul>
        </template>
      </div>
      <template v-if="canEdit && root" #footer>
        <button type="button" class="btn" @click="cm.editCourse(null, courseList.list[0]?.nodeId ?? root.id)"><Icon name="plus" :size="14" /> Ny kurs</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.lens-pick .input {
  height: 30px;
  width: auto;
}
.lens-hint {
  margin: 0 0 var(--sp-3);
}
.toolbar {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
  margin-bottom: var(--sp-3);
}
.tree-name {
  font-size: var(--fs-lg);
}
.tree-pick .input {
  min-width: 200px;
  font-weight: 600;
}
.search {
  position: relative;
  display: inline-flex;
  align-items: center;
}
.search :deep(svg) {
  position: absolute;
  left: 9px;
  color: var(--text-faint);
}
.search .input {
  padding-left: 28px;
  width: clamp(12rem, 20vw, 18rem);
}
.zoom {
  display: inline-flex;
  align-items: center;
}
.course-strip {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-3);
  margin-bottom: var(--sp-3);
  border: 1px dashed var(--border-strong);
  border-radius: var(--r-md);
  background: var(--surface);
  overflow-x: auto;
}
.strong {
  font-weight: 650;
}
.strip-item {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  flex: none;
  max-width: 260px;
  padding: 3px 10px;
  border: 1px solid var(--accent);
  border-radius: var(--r-md);
  background: var(--accent-soft);
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.strip-item.live {
  border-color: var(--success);
}
.strip-item > span {
  max-width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

/* ---------- Kartan ---------- */
.canvas {
  overflow: auto;
  /* Ned till fönstrets kant, men aldrig lägre än halva fönstret. */
  max-height: max(50dvh, calc(100dvh - var(--canvas-top, 0px) - var(--sp-5)));
}
.tree.chart {
  display: inline-flex;
  flex-direction: column;
  align-items: center;
  min-width: 100%;
  padding: var(--sp-5);
}
.root-row {
  position: relative;
  padding-bottom: 26px;
  display: flex;
  flex-direction: column;
  align-items: center;
}
.root-row.has-kids::after {
  content: '';
  position: absolute;
  left: 50%;
  bottom: 0;
  height: 26px;
  border-left: 2px solid var(--border-strong);
}
.cats {
  position: relative;
  display: flex;
  align-items: flex-start;
  list-style: none;
  margin: 0;
  padding: 0;
}
.cats > .bar {
  position: absolute;
  top: 0;
  height: 0;
  border-top: 2px solid var(--border-strong);
}
.cat {
  flex: none;
  position: relative;
  padding: 26px 14px 0;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
}
.cat > :deep(.box)::before {
  content: '';
  position: absolute;
  left: 50%;
  top: -28px;
  height: 26px;
  border-left: 2px solid var(--border-strong);
}
.cat.adding {
  padding-top: 26px;
}

/* ---------- Listan ---------- */
.list-view {
  padding: var(--sp-4);
  overflow-x: auto;
}

/* ---------- Kurser ---------- */
.course-card {
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  padding: var(--sp-3);
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.course-card h3 {
  margin: 0;
  font-size: var(--fs-base);
}
.course-card p {
  margin: 0;
  display: flex;
  align-items: center;
  gap: 4px;
  flex-wrap: wrap;
}
.course-card .desc {
  white-space: pre-line;
  display: block;
}
.badge.live {
  background: var(--surface-2);
  color: var(--success);
}
.row.wrap {
  flex-wrap: wrap;
}
.past {
  list-style: none;
  padding: 0;
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-1);
}
.past-toggle {
  align-self: flex-start;
}
@media (max-width: 767px) {
  .search {
    flex: 1 1 100%;
    order: 5;
  }
  .search .input {
    width: 100%;
  }
}
</style>
