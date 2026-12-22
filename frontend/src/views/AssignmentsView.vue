<script setup>
// Uppdragssammanställning: per förvaltningsobjekt/projekt eller som platt lista,
// med estimat, fördelat, kvar och timmar per månad.
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { useRoute, RouterLink } from 'vue-router'
import { store, index, canEdit, assignmentAllocatedTotal, assignmentYearByMonth, usePref } from '../store.js'
import { MONTHS, sum, sumMonths } from '../utils/calc.js'
import { fmt, STATUS, STATUS_ORDER } from '../utils/format.js'
import Expander from '../components/Expander.vue'
import Icon from '../components/Icon.vue'
import AssignmentDialog from '../components/AssignmentDialog.vue'
import TimeCode from '../components/TimeCode.vue'
import { codesTable, copyText, defaultCode, inheritedCode } from '../utils/timecode.js'
import { responsibleOf } from '../utils/responsible.js'
import { saveBrowseList } from '../utils/browse.js'

const year = computed(() => store.planningYear ?? store.year)
const currentMonth = computed(() => (year.value === new Date().getFullYear() ? new Date().getMonth() : -1))
const statusFilter = ref(new Set(['Backlogg', 'Planerad', 'Pagaende', 'Pausad']))
const route = useRoute()
// Länk med sökning, t.ex. alla uppdrag i ett objekt från uppdragssidan: /uppdrag?q=Område A
const q = ref(String(route.query.q ?? ''))
watch(
  () => route.query.q,
  (v) => v !== undefined && (q.value = String(v)),
)
const SORTS = [
  { id: 'prio', label: 'Prioritet' },
  { id: 'namn', label: 'Namn' },
  { id: 'objekt', label: 'Objekt' },
  { id: 'kvar', label: 'Mest kvar' },
  { id: 'estimat', label: 'Störst estimat' },
]
// Visningsläge (per objekt eller lista) och sortering sparas, så att valet gäller nästa gång.
const view = usePref('uppdrag.visning', 'objekt', (v) => ['objekt', 'lista'].includes(v))
const sortBy = usePref('uppdrag.sortering', 'prio', (v) => SORTS.some((x) => x.id === v))
const flat = computed(() => view.value === 'lista')

// Ihopfällda objekt sparas i webbläsaren, så att vyn ser likadan ut när man kommer tillbaka från ett uppdrag.
// Nya objekt är utfällda. Id 0 = Utan objekt.
const COLLAPSED_KEY = 'rk-asg-collapsed'
const readCollapsed = () => {
  try {
    const v = JSON.parse(localStorage.getItem(COLLAPSED_KEY) ?? '[]')
    return Array.isArray(v) ? v.filter(Number.isInteger) : []
  } catch {
    return []
  }
}
const collapsedObjects = ref(new Set(readCollapsed()))
watch(collapsedObjects, (v) => {
  try {
    localStorage.setItem(COLLAPSED_KEY, JSON.stringify([...v]))
  } catch {
    /* privat läge m.m. */
  }
})
const openAsg = ref(new Set())
const asgDlg = reactive({ open: false, assignment: null })

// Refs packas upp i mallen, så funktionen tar id:t och byter ut mängden här.
function toggleAsg(id) {
  const s = new Set(openAsg.value)
  s.has(id) ? s.delete(id) : s.add(id)
  openAsg.value = s
}

// Ansvarigt team eller ansvarig resurs för objektet (v1.36).
const resp = (o) => (o ? responsibleOf(o, index.value?.teams, index.value?.resources) : null)
const respName = (o) => resp(o)?.name
const respTitle = (r) => `${r.kind === 'team' ? 'Ansvarigt team' : 'Ansvarig resurs'}: ${r.name}`

const rows = computed(() => {
  const p = store.planning
  if (!p) return []
  const term = q.value.trim().toLowerCase()
  // Tidkoder hittas också i visningsformatet (71420 · 3120 · 0418).
  const codeTerm = term.replace(/[·.\-/]/g, ' ').replace(/\s+/g, ' ').trim()
  const appNames = new Map((p.applications ?? []).map((x) => [x.id, x.name]))
  const text = (a) =>
    [
      a.name,
      a.requester,
      a.responsible,
      index.value?.objects.get(a.objectId)?.name,
      respName(index.value?.objects.get(a.objectId)),
      ...(a.timeCodes ?? []).map((c) => `${c.text} ${c.label ?? ''}`),
      ...(a.applicationIds ?? []).map((id) => appNames.get(id)),
    ]
      .join(' ')
      .toLowerCase()
  return p.assignments
    .filter((a) => statusFilter.value.has(a.status))
    .filter((a) => !term || text(a).includes(term) || (!!codeTerm && (a.timeCodes ?? []).some((c) => c.text.includes(codeTerm))))
    .map((a) => {
      const allocated = assignmentAllocatedTotal(a)
      const months = assignmentYearByMonth(a.id)
      const people = (index.value.allocByAssignment.get(a.id) ?? []).map((al) => ({
        allocation: al,
        resource: index.value.resources.get(al.resourceId),
      }))
      const o = index.value.objects.get(a.objectId) ?? null
      return { a, o, allocated, remaining: a.estimatedHours - allocated, months, people, code: defaultCode(a.timeCodes) ?? inheritedCode(a, o) }
    })
})

const totals = (items) => ({
  estimate: sum(items.map((i) => i.a.estimatedHours)),
  allocated: sum(items.map((i) => i.allocated)),
  months: sumMonths(items.map((i) => i.months)),
})

const groups = computed(() => {
  const p = store.planning
  if (!p) return []
  const list = [...p.objects, { id: 0, name: 'Utan objekt', type: null, color: 'var(--text-faint)' }]
  return list
    .map((o) => {
      const items = rows.value.filter((r) => (r.a.objectId ?? 0) === o.id)
      return { o, items, ...totals(items) }
    })
    .filter((g) => g.items.length)
})

// Platt lista: alla uppdrag i en följd. Raderna kommer i prioritetsordning från servern.
const byName = (x, y) => x.a.name.localeCompare(y.a.name, 'sv')
const COMPARE = {
  prio: () => 0,
  namn: byName,
  objekt: (x, y) => (x.o?.name ?? '\uffff').localeCompare(y.o?.name ?? '\uffff', 'sv') || byName(x, y),
  kvar: (x, y) => y.remaining - x.remaining || byName(x, y),
  estimat: (x, y) => y.a.estimatedHours - x.a.estimatedHours || byName(x, y),
}
const sections = computed(() => {
  if (!flat.value) return groups.value
  if (!rows.value.length) return []
  const items = [...rows.value].sort(COMPARE[sortBy.value])
  return [{ o: { id: 'lista', name: 'Alla uppdrag' }, items, ...totals(items) }]
})
// Ordningen som visas sparas, så att uppdragssidan kan bläddra till föregående och nästa (v1.37.3).
watch(sections, (ss) => saveBrowseList('uppdrag', ss.flatMap((g) => g.items.map((r) => ({ key: r.a.id, name: r.a.name })))), { immediate: true })
const initials = (name) =>
  (name ?? '')
    .split(' ')
    .map((x) => x[0])
    .join('')
    .slice(0, 2)
const isOpen = (id) => flat.value || !collapsedObjects.value.has(id)
function toggleObject(id) {
  const s = new Set(collapsedObjects.value)
  s.has(id) ? s.delete(id) : s.add(id)
  collapsedObjects.value = s
}
// En knapp för alla objekt: visar "Fäll ihop" när alla som syns är utfällda, annars "Expandera".
const allOpen = computed(() => groups.value.every((g) => !collapsedObjects.value.has(g.o.id)))
function expandAll(open) {
  collapsedObjects.value = open ? new Set() : new Set([...(store.planning?.objects ?? []).map((o) => o.id), 0])
}

// Uppdragskolumnens bredd: dra i kanten på rubriken (eller piltangenter), dubbelklicka för standardbredd.
// Sparas som visningsval. På smala skärmar har kolumnen fast bredd.
const NAME_W = { min: 200, max: 800, fallback: 340 }
const clampW = (w) => Math.round(Math.min(NAME_W.max, Math.max(NAME_W.min, w)))
const savedNameW = usePref('uppdrag.namnbredd', NAME_W.fallback, (v) => Number.isInteger(v) && v >= NAME_W.min && v <= NAME_W.max)
// Under dragningen ändras bara den lokala bredden; valet sparas när man släpper.
const dragW = ref(null)
const nameW = computed(() => dragW.value ?? savedNameW.value)
let drag = null
function startResize(e) {
  if (e.button !== 0) return
  e.preventDefault()
  e.currentTarget.setPointerCapture?.(e.pointerId)
  drag = { x: e.clientX, w: nameW.value }
  dragW.value = nameW.value
  document.body.classList.add('col-resizing')
}
function moveResize(e) {
  if (drag) dragW.value = clampW(drag.w + e.clientX - drag.x)
}
function endResize() {
  if (!drag) return
  drag = null
  document.body.classList.remove('col-resizing')
  if (dragW.value !== savedNameW.value) savedNameW.value = dragW.value
  dragW.value = null
}
function keyResize(e) {
  const step = e.shiftKey ? 80 : 20
  const next = { ArrowLeft: nameW.value - step, ArrowRight: nameW.value + step, Home: NAME_W.min, End: NAME_W.max }[e.key]
  if (next === undefined) return
  e.preventDefault()
  savedNameW.value = clampW(next)
}
const resetNameW = () => (savedNameW.value = null)
onBeforeUnmount(() => document.body.classList.remove('col-resizing'))
const progress = (r) => (r.a.estimatedHours ? Math.min(100, (r.allocated / r.a.estimatedHours) * 100) : r.allocated ? 100 : 0)
const state = (rem) => (rem < 0 ? 'over' : rem === 0 ? 'done' : '')
const kvarClass = (rem) => (rem < 0 ? 'neg' : rem === 0 ? 'zero' : 'pos')
// Alla tidkoder i listan som en tabell (Uppdrag, ProjKod, VHTKod, SpecKod, Beskrivning), i den ordning de visas.
// Uppdrag utan egen tidkod kommer med grund-tidkoden från objektet (v1.12).
const withCodes = computed(() =>
  sections.value
    .flatMap((g) => g.items)
    .map((r) => ({ ...r.a, inheritedCode: inheritedCode(r.a, r.o) }))
    .filter((a) => a.timeCodes?.length || a.inheritedCode),
)
const copyCodes = () => copyText(codesTable(withCodes.value), `Tidkoderna för ${withCodes.value.length} uppdrag`)
function toggleStatus(s) {
  const n = new Set(statusFilter.value)
  n.has(s) ? n.delete(s) : n.add(s)
  statusFilter.value = n
}
</script>

<template>
  <div class="page wide">
    <div class="page-head">
      <div>
        <h1>Uppdrag {{ year }}</h1>
        <p class="sub">{{ flat ? 'Alla uppdrag i en lista' : 'Sammanställning per förvaltningsobjekt och projekt' }} – estimat, fördelat och kvar att fördela.</p>
      </div>
      <span class="spacer" />
      <button class="btn" type="button" :disabled="!withCodes.length" title="Kopiera tidkoderna för uppdragen i listan, för Excel eller tidrapporten" @click="copyCodes"><Icon name="copy" :size="16" /> Kopiera tidkoder</button>
      <a class="btn" :href="`/api/export/assignments.csv?year=${year}`"><Icon name="download" :size="16" /> Excel</a>
      <button v-if="canEdit" class="btn primary" @click="Object.assign(asgDlg, { open: true, assignment: null })"><Icon name="plus" :size="16" /> Nytt uppdrag</button>
    </div>

    <div class="filters">
      <div class="search">
        <Icon name="search" :size="14" />
        <input v-model="q" class="input" type="search" placeholder="Sök uppdrag, tidkod, applikation…" aria-label="Sök uppdrag" />
      </div>
      <div class="row wrap" role="group" aria-label="Filtrera på status">
        <button v-for="s in STATUS_ORDER" :key="s" class="chip" :aria-pressed="statusFilter.has(s)" @click="toggleStatus(s)">{{ STATUS[s] }}</button>
      </div>
      <span class="spacer" />
      <label v-if="flat" class="sort">
        <span class="faint small">Sortera</span>
        <select v-model="sortBy" class="input">
          <option v-for="o in SORTS" :key="o.id" :value="o.id">{{ o.label }}</option>
        </select>
      </label>
      <button
        v-else
        class="btn sm"
        type="button"
        :disabled="!groups.length"
        :title="allOpen ? 'Fäll ihop alla objekt' : 'Expandera alla objekt'"
        :aria-label="allOpen ? 'Fäll ihop alla objekt' : 'Expandera alla objekt'"
        @click="expandAll(!allOpen)"
      >
        <Icon :name="allOpen ? 'collapse' : 'expand'" :size="14" />{{ allOpen ? 'Fäll ihop' : 'Expandera' }}
      </button>
      <div class="segmented" role="group" aria-label="Visa uppdragen">
        <button :aria-pressed="!flat" @click="view = 'objekt'"><Icon name="layers" :size="13" /> Per objekt</button>
        <button :aria-pressed="flat" @click="view = 'lista'"><Icon name="list" :size="13" /> Lista</button>
      </div>
    </div>

    <div class="grid-wrap">
      <div class="grid asg-grid" :class="{ resizing: dragW !== null }" :style="{ '--asg-name-w': `${nameW}px` }">
        <div class="g-row g-head">
          <div class="c-name">
            Uppdrag
            <span
              class="col-resize"
              role="separator"
              tabindex="0"
              aria-orientation="vertical"
              aria-label="Bredd på kolumnen Uppdrag"
              :aria-valuenow="nameW"
              :aria-valuemin="NAME_W.min"
              :aria-valuemax="NAME_W.max"
              :aria-valuetext="`${nameW} pixlar`"
              title="Dra för att ändra bredden. Dubbelklicka för standardbredd."
              @pointerdown="startResize"
              @pointermove="moveResize"
              @pointerup="endResize"
              @pointercancel="endResize"
              @lostpointercapture="endResize"
              @dblclick="resetNameW"
              @keydown="keyResize"
            />
          </div>
          <div class="mh">Estimat</div>
          <div class="mh">Fördelat</div>
          <div class="mh">Kvar</div>
          <div v-for="(m, i) in MONTHS" :key="m" class="mh" :class="{ current: i === currentMonth }">{{ m }}</div>
        </div>

        <template v-for="g in sections" :key="g.o.id">
          <div class="g-row team-row" :class="{ 'sum-row': flat }">
            <div class="c-name">
              <span v-if="flat" class="team-toggle static">
                <span class="ellipsis">Summa</span>
                <span class="chip">{{ g.items.length }} uppdrag</span>
              </span>
              <button v-else class="team-toggle" :aria-expanded="isOpen(g.o.id)" @click="toggleObject(g.o.id)">
                <Icon name="chevron-right" :size="16" class="chev" />
                <span class="team-swatch" :style="{ background: g.o.color }" />
                <span class="ellipsis">{{ g.o.name }}</span>
                <span v-if="g.o.type === 'Projekt'" class="chip">Projekt</span>
                <span class="chip">{{ g.items.length }}</span>
                <span v-if="resp(g.o)" class="resp ellipsis" :title="respTitle(resp(g.o))"><Icon :name="resp(g.o).kind === 'team' ? 'users' : 'user'" :size="12" />{{ resp(g.o).name }}</span>
              </button>
            </div>
            <div class="num v strong">{{ fmt(g.estimate) }}</div>
            <div class="num v strong">{{ fmt(g.allocated) }}</div>
            <div class="num v strong" :class="{ 'danger-text': g.estimate - g.allocated < 0 }">{{ fmt(g.estimate - g.allocated) }}</div>
            <div v-for="(h, m) in g.months" :key="m" class="num v strong" :class="{ cur: m === currentMonth }">{{ h ? fmt(h) : '' }}</div>
          </div>
          <Expander :open="isOpen(g.o.id)">
            <template v-for="r in g.items" :key="r.a.id">
              <div class="g-row a-row">
                <div class="c-name">
                  <button class="exp" :aria-expanded="openAsg.has(r.a.id)" :aria-label="`Visa resurser för ${r.a.name}`" :disabled="!r.people.length" @click="toggleAsg(r.a.id)">
                    <Icon name="chevron-right" :size="14" class="chev" />
                  </button>
                  <div class="a-info">
                    <span class="a-line">
                      <RouterLink class="a-name ellipsis" :to="`/uppdrag/${r.a.id}`" :title="`Visa ${r.a.name}`">{{ r.a.name }}</RouterLink>
                      <button v-if="canEdit" class="a-edit" type="button" :aria-label="`Redigera ${r.a.name}`" title="Redigera" @click="Object.assign(asgDlg, { open: true, assignment: r.a })"><Icon name="edit" :size="13" /></button>
                      <span v-if="flat" class="a-obj ellipsis" :title="r.o?.name ?? 'Utan objekt'">
                        <span class="dot" :style="{ background: r.o?.color ?? 'var(--text-faint)' }" />{{ r.o?.name ?? 'Utan objekt' }}
                      </span>
                      <span v-if="flat && resp(r.o)" class="resp ellipsis" :title="respTitle(resp(r.o))"><Icon :name="resp(r.o).kind === 'team' ? 'users' : 'user'" :size="12" />{{ resp(r.o).name }}</span>
                    </span>
                    <span class="a-meta">
                      <span class="badge" :class="`st-${r.a.status}`">{{ STATUS[r.a.status] }}</span>
                      <TimeCode v-if="r.code" :code="r.code" :more="Math.max(0, r.a.timeCodes.length - 1)" />
                      <span v-if="r.people.length" class="people">
                        <template v-for="pp in r.people.slice(0, 4)" :key="pp.allocation.id">
                          <RouterLink v-if="pp.resource?.slug" class="pp" :to="`/person/${pp.resource.slug}`" :title="pp.resource.name" :aria-label="pp.resource.name">{{ initials(pp.resource.name) }}</RouterLink>
                          <span v-else class="pp" :title="pp.resource?.name">{{ initials(pp.resource?.name) }}</span>
                        </template>
                        <button v-if="r.people.length > 4" class="pp more" type="button" :title="`Visa alla ${r.people.length}`" :aria-label="`Visa alla ${r.people.length} resurser`" @click="toggleAsg(r.a.id)">+{{ r.people.length - 4 }}</button>
                      </span>
                    </span>
                  </div>
                </div>
                <div class="num v">{{ fmt(r.a.estimatedHours) }}</div>
                <div class="v prog">
                  <span class="num">{{ fmt(r.allocated) }}</span>
                  <div class="progress thin" :class="state(r.remaining)"><div class="fill" :style="{ width: progress(r) + '%' }" /></div>
                </div>
                <div class="v kv"><span class="chip kvar" :class="kvarClass(r.remaining)">{{ r.remaining === 0 ? '✓' : fmt(r.remaining) }}</span></div>
                <div v-for="(h, m) in r.months" :key="m" class="num v" :class="{ cur: m === currentMonth }">{{ h ? fmt(h) : '' }}</div>
              </div>
              <Expander :open="openAsg.has(r.a.id)">
                <div v-for="pp in r.people" :key="pp.allocation.id" class="g-row p-row">
                  <div class="c-name">
                    <span class="indent" />
                    <RouterLink v-if="pp.resource?.slug" class="p-link ellipsis" :to="`/person/${pp.resource.slug}`" :title="`Visa ${pp.resource.name}`">{{ pp.resource.name }}</RouterLink>
                    <span v-else class="ellipsis">{{ pp.resource?.name }}</span>
                  </div>
                  <div class="num v faint" />
                  <div class="num v">{{ fmt(sum(pp.allocation.hours)) }}</div>
                  <div class="num v faint" />
                  <div v-for="(h, m) in pp.allocation.hours" :key="m" class="num v" :class="{ cur: m === currentMonth }">{{ h ? fmt(h) : '' }}</div>
                </div>
              </Expander>
            </template>
          </Expander>
        </template>
        <div v-if="!sections.length" class="empty">
          <Icon name="briefcase" :size="36" class="icon" />
          <h3>Inga uppdrag</h3>
          <p>Justera filtren eller skapa ett nytt uppdrag.</p>
        </div>
      </div>
    </div>
    <AssignmentDialog v-if="asgDlg.open" :assignment="asgDlg.assignment" @close="asgDlg.open = false" />
  </div>
</template>

<style scoped>
.filters {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  margin-bottom: var(--sp-3);
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 260px;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
  height: 30px;
}
.grid-wrap {
  max-height: calc(100dvh - var(--topbar-h) - var(--bottomnav-h) - 190px);
  min-height: 300px;
}
/* Bredden på uppdragskolumnen går att dra (--asg-name-w sätts från visningsvalet). */
.asg-grid {
  --name-w: var(--asg-name-w, 340px);
  --cell-w: 56px;
  min-width: calc(var(--name-w) + 15 * var(--cell-w) + 60px);
}
.asg-grid .g-row {
  grid-template-columns: var(--name-w) 70px 86px 76px repeat(12, minmax(var(--cell-w), 1fr));
}
/* Det som inte får plats i uppdragskolumnen klipps vid kanten i stället för att ritas över nästa kolumn.
   clip (inte hidden), så att kolumnen aldrig scrollar i sidled när något i den får fokus. */
.asg-grid .g-row:not(.g-head) > .c-name {
  overflow: clip;
}
.asg-grid.resizing .c-name {
  border-right-color: var(--accent);
}
.v {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  padding: 0 10px;
  font-size: var(--fs-table);
}
.v.strong {
  font-weight: 650;
}
.v.cur {
  background: color-mix(in srgb, var(--accent) 6%, transparent);
}
.prog {
  flex-direction: column;
  align-items: stretch;
  justify-content: center;
  gap: 3px;
}
.prog .num {
  text-align: right;
}
.kv {
  justify-content: flex-end;
}
.a-row {
  min-height: 48px;
  border-bottom: 1px solid var(--border);
}
.a-row:hover,
.a-row:hover .c-name {
  background: var(--surface-2);
}
.p-row {
  min-height: 34px;
  background: var(--surface-2);
  border-bottom: 1px solid var(--border);
}
.p-row .c-name {
  background: var(--surface-2);
  font-size: var(--fs-table);
}
.exp {
  flex: none;
  width: 24px;
  height: 24px;
  display: grid;
  place-items: center;
  border: 0;
  background: transparent;
  color: var(--text-muted);
  border-radius: var(--r-sm);
  cursor: pointer;
}
.exp:disabled {
  opacity: 0.3;
  cursor: default;
}
.exp:not(:disabled):hover {
  background: var(--surface-3);
}
.a-info {
  display: flex;
  flex-direction: column;
  gap: 3px;
  min-width: 0;
}
.a-name {
  font-weight: 600;
  color: var(--text);
  text-decoration: none;
  font-size: var(--fs-table);
}
.a-name:hover,
.a-name:focus-visible {
  color: var(--accent);
  text-decoration: underline;
}
/* Pennan syns när man pekar på raden (alltid på pekskärm). */
.a-edit {
  flex: none;
  align-self: center;
  width: 22px;
  height: 22px;
  display: grid;
  place-items: center;
  padding: 0;
  border: 0;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  opacity: 0;
}
.a-row:hover .a-edit,
.a-edit:focus-visible {
  opacity: 1;
}
.a-edit:hover {
  background: var(--surface-3);
  color: var(--text);
}
@media (hover: none) {
  .a-edit {
    opacity: 1;
  }
}
.a-meta {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
/* I en smal kolumn kortas tidkodens beskrivning först (hela texten finns i tooltip); status och personer behåller sin plats. */
.a-meta > .badge,
.a-meta > .people {
  flex: none;
}
.a-meta > .tc {
  min-width: 0;
}
.a-line {
  display: flex;
  align-items: baseline;
  gap: 8px;
  min-width: 0;
}
.a-line .a-name {
  flex: 0 1 auto;
  min-width: 0;
}
.a-obj {
  flex: 0 10 auto;
  min-width: 40px;
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
/* Ansvarigt team eller ansvarig resurs (v1.36). */
.resp {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  flex: 0 10 auto;
  min-width: 40px;
  font-size: var(--fs-xs);
  font-weight: 500;
  color: var(--text-muted);
}
.resp :deep(svg) {
  flex: none;
}
.a-obj .dot {
  display: inline-block;
  width: 7px;
  height: 7px;
  border-radius: 50%;
  margin-right: 5px;
  vertical-align: 1px;
}
.sort {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.sort .input {
  height: 30px;
  width: auto;
}
.team-toggle.static {
  cursor: default;
}
.p-link {
  color: var(--accent);
  text-decoration: none;
}
.p-link:hover,
.p-link:focus-visible {
  color: var(--accent);
  text-decoration: underline;
}
.people {
  display: flex;
}
.pp {
  width: 20px;
  height: 20px;
  padding: 0;
  border-radius: 50%;
  display: grid;
  place-items: center;
  font: inherit;
  font-size: 9px;
  font-weight: 700;
  background: var(--accent-soft);
  color: var(--accent);
  border: 2px solid var(--surface);
  margin-left: -5px;
  text-decoration: none;
  position: relative;
}
a.pp:hover,
a.pp:focus-visible,
button.pp:hover {
  z-index: 1;
  background: var(--accent);
  color: var(--on-accent);
}
button.pp {
  cursor: pointer;
}
.pp:first-child {
  margin-left: 0;
}
.pp.more {
  background: var(--surface-3);
  color: var(--text-muted);
}
.indent {
  width: 30px;
  align-self: stretch;
  border-right: 2px solid var(--accent-soft);
  margin-right: 8px;
  flex: none;
}
@media (max-width: 767px) {
  .asg-grid {
    --name-w: 170px;
  }
  .col-resize {
    display: none;
  }
  .search {
    width: 100%;
  }
  /* Smal kolumn: metaraden radbryts i stället för att flyta ut i nästa kolumn, objektet visas som en prick. */
  .a-meta {
    flex-wrap: wrap;
    row-gap: 3px;
    padding-bottom: 4px;
  }
  .a-obj {
    flex: none;
    min-width: 0;
    font-size: 0;
  }
  .a-obj .dot {
    margin-right: 0;
  }
}
</style>
