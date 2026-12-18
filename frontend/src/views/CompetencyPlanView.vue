<script setup>
// Kompetensplanen (v1.20) på /person/:slug/kompetensplan. Personen själv, utbildningssamordnare och admin ser och
// ändrar planen; planerare ser bara önskemålen. Ändringar sparas automatiskt.
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, toast, toastError } from '../store.js'
import { fmtDate, fmtDateTime } from '../utils/format.js'
import { sanitizeHtml } from '../utils/richtext.js'
import {
  HINDRANCES,
  MOVE_STATUSES,
  PLAN_STATUS,
  activeCourses,
  buildIndex,
  coursesFor,
  countMoves,
  filledRows,
  formatWhen,
  groupRows,
  movesText,
  priorityInfo,
  recalcRow,
  rowRequests,
  subtree,
} from '../utils/competency.js'
import { confirmDialog } from '../components/dialogs.js'
import Icon from '../components/Icon.vue'
import Expander from '../components/Expander.vue'
import Modal from '../components/Modal.vue'
import RichEditor from '../components/RichEditor.vue'
import PlanLevelPicker from '../components/PlanLevelPicker.vue'
import PlanWishes from '../components/PlanWishes.vue'
import PlanNotes from '../components/PlanNotes.vue'
import PlanRowToTree from '../components/PlanRowToTree.vue'

const isDemo = import.meta.env.VITE_DEMO === 'true'
const route = useRoute()
const router = useRouter()

const plan = ref(null)
const none = ref(false)
const error = ref(null)
const model = ref(null)
const state = reactive({ rows: [], wishes: [], wishComments: {} })
const open = ref(new Set())
const saveState = ref('idle') // idle | dirty | saving | saved | error
let timer = null
let lastSent = null

const slug = computed(() => String(route.params.slug))
const base = computed(() => `/api/people/${encodeURIComponent(slug.value)}/competency-plan`)
const periodQuery = computed(() => (route.query.period ? `?period=${route.query.period}` : ''))

async function load() {
  error.value = null
  none.value = false
  try {
    const [p, m] = await Promise.all([api.get(base.value + periodQuery.value), model.value ? model.value : api.get('/api/competency/model')])
    model.value = m
    if (!p) {
      none.value = true
      plan.value = null
      return
    }
    apply(p, true)
    document.title = `${p.period.name} · ${p.resourceName} · PULS`
  } catch (e) {
    plan.value = null
    error.value = e
  }
}
watch([() => route.params.slug, () => route.query.period], () => route.params.slug && load(), { immediate: true })

/** Läser in svaret. Första gången ersätts allt; efter en sparning bara det servern räknar fram. */
function apply(p, full) {
  plan.value = p
  if (full) {
    Object.assign(state, {
      rows: p.rows.map((r) => ({ ...r })),
      wishes: p.wishes.map((w) => ({ ...w })),
      wishComments: { ...p.wishComments },
      goalNow: p.goalNow ?? '',
      goalTomorrow: p.goalTomorrow ?? '',
      goalFuture: p.goalFuture ?? '',
      targetRole: p.targetRole ?? '',
      teachWillingness: p.teachWillingness ?? null,
      teachComment: p.teachComment ?? '',
      reviewNotesHtml: p.reviewNotesHtml ?? '',
    })
    lastSent = JSON.stringify(payload())
    saveState.value = 'idle'
    return
  }
  // Nya egna rader får sitt id, och nya förflyttningar periodens uppföljningsdatum.
  const ownLocal = state.rows.filter((r) => r.kind === 'Egen')
  const ownServer = p.rows.filter((r) => r.kind === 'Egen')
  ownLocal.forEach((r, i) => {
    if (!r.id && ownServer[i]) r.id = ownServer[i].id
  })
  for (const r of state.rows) {
    const s = p.rows.find((x) => x.id === r.id)
    if (!s) continue
    if (!r.followUpOn && s.followUpOn) r.followUpOn = s.followUpOn
    if (!r.moveStatus && s.moveStatus) r.moveStatus = s.moveStatus
    r.followUps = s.followUps
    r.isNew = s.isNew
  }
  lastSent = JSON.stringify(payload())
}

const canEdit = computed(() => !!plan.value?.canEdit)
const full = computed(() => plan.value?.access === 'full')
const levels = computed(() => plan.value?.levels ?? [])
const index = computed(() => (model.value ? buildIndex(model.value.nodes) : null))

// ---------- Spara automatiskt ----------
function payload() {
  const p = {
    goalNow: state.goalNow ?? '',
    goalTomorrow: state.goalTomorrow ?? '',
    goalFuture: state.goalFuture ?? '',
    targetRole: state.targetRole ?? '',
    teachWillingness: state.teachWillingness ?? '',
    teachComment: state.teachComment ?? '',
    wishComments: state.wishComments,
    wishes: state.wishes.map((w) => ({
      kind: w.kind,
      text: w.text,
      nodeId: w.nodeId,
      skillId: w.skillId,
      applicationId: w.applicationId,
      stillRelevant: w.stillRelevant,
    })),
  }
  if (full.value) p.rows = rowRequests(state.rows.filter((r) => r.kind !== 'Egen' || r.title.trim()))
  if (plan.value?.canReview) p.reviewNotesHtml = sanitizeHtml(state.reviewNotesHtml) ?? ''
  return p
}

watch(
  state,
  () => {
    state.rows.forEach(recalcRow)
    if (!canEdit.value) return
    const body = JSON.stringify(payload())
    if (body === lastSent) return
    saveState.value = 'dirty'
    clearTimeout(timer)
    timer = setTimeout(save, 800)
  },
  { deep: true },
)

let saving = null
async function save() {
  clearTimeout(timer)
  if (!canEdit.value) return
  if (saving) await saving
  const body = payload()
  const text = JSON.stringify(body)
  if (text === lastSent) {
    if (saveState.value === 'dirty') saveState.value = 'saved'
    return
  }
  saveState.value = 'saving'
  saving = (async () => {
    try {
      const p = await api.put(base.value + periodQuery.value, body)
      lastSent = text
      apply(p, false)
      saveState.value = JSON.stringify(payload()) === lastSent ? 'saved' : 'dirty'
    } catch (e) {
      saveState.value = 'error'
      toastError(e)
    } finally {
      saving = null
    }
  })()
  await saving
}
const flush = () => save()
onBeforeUnmount(() => {
  clearTimeout(timer)
  if (saveState.value === 'dirty') save()
})
onBeforeRouteLeave(async () => {
  if (saveState.value === 'dirty') await save()
})
const saveText = computed(
  () =>
    ({
      dirty: 'Ändrat…',
      saving: 'Sparar…',
      saved: 'Sparat',
      error: 'Kunde inte spara',
    })[saveState.value] ?? '',
)

// ---------- Huvudet ----------
const moves = computed(() => countMoves(state.rows))
const movesInfo = computed(() => movesText(moves.value, plan.value?.period.recommendedMoves ?? 3))
const filled = computed(() => filledRows(state.rows))
const statusKey = computed(() => plan.value?.status ?? 'Utkast')
const daysLeft = computed(() => {
  if (!plan.value) return null
  const due = new Date(plan.value.period.dueOn + 'T23:59:59')
  return Math.ceil((due - new Date()) / 86400000)
})
const instructions = computed(() => sanitizeHtml(plan.value?.period.instructionsHtml))
const showInstructions = ref(false)
const otherTrees = computed(() => (plan.value?.trees ?? []).filter((t) => t.id !== plan.value?.tree?.id))

async function submit() {
  await flush()
  const missing = state.rows.filter((r) => r.isMove && !r.howText?.trim())
  if (missing.length) {
    const ok = await confirmDialog({
      title: 'Lämna in utan Hur?',
      message: `${missing.map((r) => r.title).join(', ')} saknar "Hur når jag dit?". Det är frågan som ställs på avstämningen. Vill du lämna in ändå?`,
      confirmLabel: 'Lämna in ändå',
    })
    if (!ok) return
  }
  if (movesInfo.value.over) {
    const ok = await confirmDialog({
      title: 'Fler förflyttningar än rekommenderat',
      message: `Planen har ${moves.value} förflyttningar. Rekommenderat är 1–${plan.value.period.recommendedMoves}: få, balanserade och möjliga att nå. Vill du lämna in ändå?`,
      confirmLabel: 'Lämna in ändå',
    })
    if (!ok) return
  }
  try {
    apply(await api.post(`${base.value}/submit${periodQuery.value}`), false)
    toast('Planen är inlämnad.')
  } catch (e) {
    toastError(e)
  }
}

// Öppna igen (v1.32): en inlämnad plan blir ett utkast, så att det som är nytt kan fyllas i och lämnas in igen.
async function reopen() {
  await flush()
  try {
    apply(await api.post(`${base.value}/reopen${periodQuery.value}`), false)
    toast(newRows.value.length ? 'Planen är öppnad igen. Det nya är märkt med Ny.' : 'Planen är öppnad igen. Lämna in när du är klar.')
  } catch (e) {
    toastError(e)
  }
}

// Nytt sedan inlämningen: rader från trädet som kom in efter att planen lämnades in.
const newRows = computed(() => state.rows.filter((r) => r.isNew))
const reopened = computed(() => plan.value?.status === 'Utkast' && !!plan.value?.reopenedAt && !!plan.value?.submittedAt)
function showRow(r) {
  const el = document.getElementById(`plan-row-${r.id}`)
  if (!el) return
  el.scrollIntoView({ behavior: 'smooth', block: 'center' })
  el.classList.remove('flash')
  void el.offsetWidth
  el.classList.add('flash')
}

async function review(reviewed = true) {
  await flush()
  try {
    apply(await api.post(`${base.value}/review${periodQuery.value}`, { reviewed }), false)
    toast(reviewed ? 'Planen är markerad som avstämd.' : 'Avstämningen är ångrad.')
  } catch (e) {
    toastError(e)
  }
}

async function changeTree(id) {
  if (!id || id === plan.value.tree?.id) return
  const ok = await confirmDialog({
    title: 'Byt roll för planen?',
    message: 'Raderna byts mot nyckelkompetenserna i det andra trädet. Rader som inte är ifyllda tas bort.',
    confirmLabel: 'Byt',
  })
  if (!ok) return
  await flush()
  try {
    apply(await api.put(base.value + periodQuery.value, { treeId: id }), true)
  } catch (e) {
    toastError(e)
  }
}

const otherRoleOpen = ref(false)
async function setOtherRole(treeId) {
  if (treeId === null) {
    const ok = await confirmDialog({
      title: `Ta bort raderna mot rollen ${plan.value.otherRoleTree?.title}?`,
      message: 'Det du har fyllt i på raderna tas bort.',
      confirmLabel: 'Ta bort',
      danger: true,
    })
    if (!ok) return
  }
  await flush()
  try {
    apply(await api.post(`${base.value}/other-role${periodQuery.value}`, { treeId }), true)
    otherRoleOpen.value = false
  } catch (e) {
    toastError(e)
  }
}

// ---------- Rader ----------
const groups = computed(() => groupRows(state.rows))
const ownCount = computed(() => state.rows.filter((r) => r.kind === 'Egen').length)
function toggle(row) {
  const key = row.id || row
  const next = new Set(open.value)
  next.has(key) ? next.delete(key) : next.add(key)
  open.value = next
}
const isOpen = (row) => open.value.has(row.id || row)
function addOwn() {
  const row = recalcRow({
    id: 0,
    kind: 'Egen',
    nodeId: null,
    title: '',
    group: 'Egna rader',
    priority: null,
    expectedLevel: null,
    current: null,
    target: null,
    previousCurrent: null,
    previousTarget: null,
    howText: '',
    followUps: [],
  })
  state.rows.push(row)
  requestAnimationFrame(() => document.querySelector('.own-title:last-of-type')?.focus())
}
async function removeOwn(row) {
  if (row.current != null || row.target != null || row.howText) {
    const ok = await confirmDialog({ title: `Ta bort ${row.title || 'raden'}?`, confirmLabel: 'Ta bort', danger: true })
    if (!ok) return
  }
  state.rows.splice(state.rows.indexOf(row), 1)
}
// Flytta in i trädet (v1.23): bara samordnare och admin, på en sparad egen rad som inte redan är kopplad.
const toTreeRow = ref(null)
const canMoveToTree = (r) =>
  plan.value?.canReview && canEdit.value && r.kind === 'Egen' && r.id && !(r.nodeId && nodeOf(r.nodeId)) && r.title.trim()
async function openToTree(row) {
  await flush()
  toTreeRow.value = state.rows.find((r) => r.id === row.id) ?? null
}
async function movedToTree(res) {
  toTreeRow.value = null
  model.value = await api.get('/api/competency/model').catch(() => model.value)
  apply(res.plan, true)
}

const hindranceShown = (r) => r.result === 'Inte uppnått' || r.result === 'Delvis'
const down = (r) => r.isMove && r.target < r.current

/** Så kan du lära dig: underområdena med prioritet och länkar, och kommande kurser. */
function learn(row) {
  if (!index.value || !row.nodeId || !index.value.byId.has(row.nodeId)) return null
  const subs = subtree(index.value, row.nodeId)
  const courses = activeCourses(model.value.courses, [row.nodeId, ...subs.map((s) => s.id)])
  return { subs: subs.filter((s) => s.parentId === row.nodeId || s.priority), courses }
}
const nodeOf = (id) => index.value?.byId.get(id)
/** Kursen passar din förflyttning (v1.21): den första kommande kursen på området för en rad som ska höjas. */
function fitCourse(row) {
  if (!row.isMove || down(row) || !index.value?.byId.has(row.nodeId)) return null
  return coursesFor(index.value, model.value?.courses, row.nodeId)[0] ?? null
}

// Uppföljningsloggen
// Utkasten hålls i en vanlig Map (inte reaktiv), så att ett nytt utkast inte skapas under renderingen.
const followDrafts = new Map()
function fd(row) {
  if (!followDrafts.has(row.id)) followDrafts.set(row.id, reactive({ date: '', text: '', status: undefined }))
  return followDrafts.get(row.id)
}
async function addFollowUp(row) {
  const d = fd(row)
  if (!d.text?.trim()) return
  await flush()
  try {
    const f = await api.post(`/api/competency/rows/${row.id}/follow-ups`, {
      date: d.date || null,
      text: d.text,
      statusAfter: d.status || null,
    })
    row.followUps = [...(row.followUps ?? []), f]
    if (f.statusAfter) row.moveStatus = f.statusAfter
    Object.assign(d, { date: '', text: '', status: undefined })
    lastSent = JSON.stringify(payload())
  } catch (e) {
    toastError(e)
  }
}

// ---------- Önskemål ----------
const suggestions = computed(() => {
  const m = model.value
  if (!m) return []
  const seen = new Set()
  const list = []
  for (const n of m.nodes)
    if (n.parentId != null && !seen.has(n.title.toLowerCase())) {
      seen.add(n.title.toLowerCase())
      list.push({ text: n.title, nodeId: n.id })
    }
  for (const s of m.skills ?? [])
    if (!seen.has(s.name.toLowerCase())) {
      seen.add(s.name.toLowerCase())
      list.push({ text: s.name, skillId: s.id })
    }
  return list
})
const roles = computed(() => (plan.value?.trees ?? []).map((t) => t.title))

// ---------- Export ----------
const exportOpen = ref(false)
const withNotes = ref(false)
const exportUrl = computed(() => {
  const params = new URLSearchParams()
  if (route.query.period) params.set('period', route.query.period)
  if (withNotes.value && plan.value?.isSelf) params.set('notes', 'true')
  const q = params.toString()
  return `/api/people/${encodeURIComponent(slug.value)}/competency-plan.xlsx${q ? `?${q}` : ''}`
})
async function openExport() {
  await flush()
  withNotes.value = false
  exportOpen.value = true
}
const print = async () => {
  await flush()
  window.print()
}
const goPeriod = (id) => router.push({ query: { ...route.query, period: id } })
const reviewNotes = computed(() => sanitizeHtml(plan.value?.reviewNotesHtml))
const moveRows = computed(() => state.rows.filter((r) => r.isMove && r.id))
</script>

<template>
  <div class="page plan-page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/utvecklare">Utvecklare</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <RouterLink :to="`/person/${slug}`">{{ plan?.resourceName ?? '…' }}</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>Kompetensplan</span>
    </nav>

    <div v-if="error" class="card empty">
      <h3>Planen finns inte</h3>
      <p class="muted">Planen finns inte, eller så får du inte se den. Kompetensplaner syns bara för personen själv, utbildningssamordnare och admin.</p>
      <RouterLink class="btn" :to="`/person/${slug}`">Till personsidan</RouterLink>
    </div>
    <div v-else-if="none" class="card empty">
      <h3>Ingen planperiod är öppen</h3>
      <p class="muted">När utbildningssamordnaren öppnar nästa planperiod kan du fylla i din kompetensplan här.</p>
      <RouterLink class="btn" :to="`/person/${slug}`">Till personsidan</RouterLink>
    </div>
    <div v-else-if="!plan" class="card empty"><p class="muted">Laddar…</p></div>

    <template v-else>
      <!-- Huvudet -->
      <section class="card head">
        <div class="head-main">
          <div class="titles">
            <h1>{{ plan.period.name }}</h1>
            <p class="sub">
              {{ plan.resourceName }}<template v-if="plan.teamName"> · {{ plan.teamName }}</template
              ><template v-if="plan.tree"> · {{ plan.tree.title }}</template>
            </p>
          </div>
          <div v-if="full" class="head-actions no-print">
            <span v-if="canEdit && saveText" class="save-state" :class="saveState" aria-live="polite">
              <Icon v-if="saveState === 'saved'" name="check" :size="14" />{{ saveText }}
            </span>
            <button v-if="canEdit && plan.status === 'Utkast'" class="btn primary" @click="submit">{{ plan.submittedAt ? 'Lämna in igen' : 'Lämna in' }}</button>
            <button v-if="canEdit && plan.status === 'Inlamnad'" class="btn" title="Planen blir ett utkast igen, så att du kan ändra och lämna in på nytt" @click="reopen">
              <Icon name="undo" :size="16" /> Öppna igen
            </button>
            <button v-if="plan.canReview && canEdit && plan.status !== 'Avstamd'" class="btn" @click="review(true)">
              <Icon name="check" :size="16" /> Markera som avstämd
            </button>
            <button v-if="plan.canReview && canEdit && plan.status === 'Avstamd'" class="btn ghost" @click="review(false)">Ångra avstämning</button>
            <button v-if="!isDemo" class="btn" @click="openExport"><Icon name="download" :size="16" /> Exportera till Excel</button>
            <button class="btn ghost" @click="print">Skriv ut</button>
          </div>
        </div>

        <div v-if="full" class="facts">
          <span class="badge plan-status" :class="`s-${statusKey}`">{{ PLAN_STATUS[statusKey] }}</span>
          <span v-if="plan.changedAfterReview" class="badge changed">Ändrad efter avstämningen</span>
          <span>
            Sista dag {{ fmtDate(plan.period.dueOn) }}
            <template v-if="!plan.period.closedAt && daysLeft !== null && daysLeft >= 0"> · {{ daysLeft === 0 ? 'i dag' : `${daysLeft} dagar kvar` }}</template>
            <template v-if="plan.period.closedAt"> · stängd</template>
          </span>
          <span>{{ filled }} av {{ state.rows.length }} rader ifyllda</span>
          <span :class="{ warn: movesInfo.over }"><Icon v-if="movesInfo.over" name="alert" :size="14" /> {{ movesInfo.text }}</span>
          <span v-if="plan.submittedAt" class="muted">{{ reopened ? 'Lämnades in' : 'Inlämnad' }} {{ fmtDate(plan.submittedAt) }}</span>
          <span v-if="reopened" class="muted">Öppnad igen {{ fmtDate(plan.reopenedAt) }}</span>
          <span v-if="plan.reviewedAt" class="muted">Avstämd {{ fmtDate(plan.reviewedAt) }} av {{ plan.reviewedBy }}</span>
          <span v-if="plan.updatedBy" class="muted">Senast ändrad av {{ plan.updatedBy }}, {{ fmtDateTime(plan.updatedAt) }}</span>
        </div>
        <p v-if="movesInfo.over && canEdit" class="hint small">
          Förflyttningarna ska vara få, balanserade och möjliga att nå. Det går att spara ändå.
        </p>
        <div v-if="full && (plan.periods.length > 1 || (canEdit && plan.trees.length > 1))" class="head-pickers no-print">
          <label v-if="plan.periods.length > 1" class="field inline">
            <span>Planperiod</span>
            <select class="input sm" :value="plan.period.id" @change="goPeriod($event.target.value)">
              <option v-for="p in plan.periods" :key="p.id" :value="p.id">{{ p.name }}{{ p.isOpen ? '' : ' (stängd)' }}</option>
            </select>
          </label>
          <label v-if="canEdit && plan.trees.length > 1" class="field inline">
            <span>Roll</span>
            <select class="input sm" :value="plan.tree?.id" @change="changeTree(Number($event.target.value))">
              <option v-for="t in plan.trees.filter((t) => t.id !== plan.otherRoleTree?.id)" :key="t.id" :value="t.id">{{ t.title }}</option>
            </select>
          </label>
        </div>
        <!-- Nytt sedan inlämningen (v1.32) -->
        <div v-if="full && newRows.length" class="news no-print" role="status">
          <Icon name="sparkles" :size="18" class="news-icon" />
          <div class="news-text">
            <b>
              {{ newRows.length === 1 ? 'En ny nyckelkompetens' : `${newRows.length} nya nyckelkompetenser` }} sedan
              {{ plan.isSelf ? 'du lämnade in' : 'planen lämnades in' }}
            </b>
            <span class="news-list">
              <button v-for="r in newRows" :key="r.id" type="button" class="news-chip" @click="showRow(r)">{{ r.title }}</button>
            </span>
            <span class="small">
              <template v-if="plan.status === 'Inlamnad' && canEdit">Öppna planen igen för att fylla i dem, och lämna in när du är klar.</template>
              <template v-else-if="plan.status === 'Utkast' && canEdit">De är märkta med Ny nedan. Märket försvinner när planen lämnas in igen.</template>
              <template v-else>De är märkta med Ny nedan.</template>
            </span>
          </div>
          <button v-if="plan.status === 'Inlamnad' && canEdit" class="btn primary sm" @click="reopen">
            <Icon name="undo" :size="14" /> Öppna igen
          </button>
        </div>
        <div v-if="instructions && full" class="instructions">
          <button class="btn ghost sm" :aria-expanded="showInstructions" @click="showInstructions = !showInstructions">
            <Icon :name="showInstructions ? 'chevron-down' : 'chevron-right'" :size="14" /> Instruktion
          </button>
          <Expander :open="showInstructions">
            <div class="rich small" v-html="instructions" />
          </Expander>
        </div>
      </section>

      <div v-if="full" class="plan-cols">
        <div class="col main-col">
          <!-- Raderna -->
          <section class="card rows-card">
            <header class="card-head">
              <h2>Nyckelkompetenser</h2>
              <span v-if="plan.previousPeriodName" class="muted small">Förra målet från {{ plan.previousPeriodName }}</span>
            </header>
            <div class="table" role="table" aria-label="Kompetensplanen">
              <div class="tr th" role="row">
                <span role="columnheader">Nyckelkompetens</span>
                <span role="columnheader">Prioritet</span>
                <span role="columnheader" title="Förra målet och om det nåddes">Förra målet</span>
                <span role="columnheader">Nu</span>
                <span role="columnheader">Mål</span>
                <span role="columnheader">Förändring</span>
                <span role="columnheader">Uppföljning</span>
                <span />
              </div>
              <template v-for="g in groups" :key="g.group">
                <div class="tr group-row" role="row">
                  <span role="cell" class="group-title">
                    {{ g.group }}
                    <span v-if="g.rows.some((x) => x.isNew)" class="group-new">
                      {{ g.rows.filter((x) => x.isNew).length }} {{ g.rows.filter((x) => x.isNew).length === 1 ? 'ny' : 'nya' }}
                    </span>
                  </span>
                  <button
                    v-if="g.rows[0].kind === 'AnnanRoll' && canEdit"
                    class="btn ghost sm no-print"
                    @click="setOtherRole(null)"
                  >
                    <Icon name="trash" :size="14" /> Ta bort raderna
                  </button>
                </div>
                <template v-for="r in g.rows" :key="r.id || r">
                  <div :id="r.id ? `plan-row-${r.id}` : null" class="tr" :class="{ open: isOpen(r), move: r.isMove, 'is-new': r.isNew }" role="row">
                    <span role="cell" class="c-title">
                      <span v-if="r.isNew" class="new-pill" title="Nyckelkompetensen kom in i planen efter att den lämnades in">
                        <Icon name="sparkles" :size="12" /> Ny
                      </span>
                      <Icon v-if="r.kind !== 'Egen'" name="key" :size="14" class="keymark" />
                      <span v-else-if="r.nodeId && nodeOf(r.nodeId)" class="keymark" title="Kopplad till kompetensmatrisen">
                        <Icon name="tree" :size="14" />
                      </span>
                      <input
                        v-if="r.kind === 'Egen' && canEdit && !(r.nodeId && nodeOf(r.nodeId))"
                        v-model="r.title"
                        class="input sm own-title"
                        maxlength="200"
                        placeholder="Namn på raden"
                        aria-label="Egen rad"
                      />
                      <span v-else class="t">{{ r.title }}</span>
                      <span v-if="r.nodeId && !nodeOf(r.nodeId)" class="chip" title="Området finns inte längre i kompetensmatrisen">borttagen</span>
                      <RouterLink
                        v-if="fitCourse(r)"
                        class="chip fit no-print"
                        :to="{ path: '/kompetensmatris', query: { kurs: fitCourse(r).id } }"
                        :title="`${fitCourse(r).title} · ${formatWhen(fitCourse(r))}`"
                      >
                        <Icon name="calendar" :size="12" /> Kursen passar din förflyttning
                      </RouterLink>
                      <span v-if="r.skills?.length" class="own-skills">
                        <span class="muted small">{{ plan.isSelf ? 'Dina kompetenser:' : 'Kompetenser:' }}</span>
                        <RouterLink v-for="s in r.skills" :key="s" class="tag sm" :to="{ path: '/utvecklare', query: { kompetens: s } }" :title="`Fler som kan ${s}`">{{ s }}</RouterLink>
                        <span v-if="canEdit && r.current == null" class="skills-hint small">
                          {{ plan.isSelf ? 'Ta hjälp av dem när du sätter Nu.' : 'Nu är inte satt.' }}
                        </span>
                      </span>
                    </span>
                    <span role="cell" class="c-prio">
                      <span v-if="priorityInfo(r.priority)" class="prio" :class="`p-${r.priority}`">{{ priorityInfo(r.priority).label }}</span>
                      <span v-if="r.expectedLevel" class="muted small" title="Förväntad nivå">nivå {{ r.expectedLevel }}</span>
                    </span>
                    <span role="cell" class="c-prev">
                      <template v-if="r.previousTarget != null">
                        <b>{{ r.previousTarget }}</b>
                        <span v-if="r.result" class="result" :class="`r-${r.result.split(' ')[0]}`">{{ r.result }}</span>
                      </template>
                      <span v-else class="muted">–</span>
                    </span>
                    <span role="cell" class="c-level">
                      <span class="m-label">Nu</span>
                      <PlanLevelPicker v-model="r.current" :label="`Nu för ${r.title}`" :levels="levels" :disabled="!canEdit" />
                      <small v-if="r.current != null" class="lvtext">{{ levels[r.current] }}</small>
                    </span>
                    <span role="cell" class="c-level">
                      <span class="m-label">Mål</span>
                      <PlanLevelPicker v-model="r.target" :label="`Mål för ${r.title}`" :levels="levels" :disabled="!canEdit" :strong="r.isMove" />
                      <small v-if="r.target != null" class="lvtext">{{ levels[r.target] }}</small>
                    </span>
                    <span role="cell" class="c-change" :class="{ strong: r.isMove }">{{ r.change ?? '–' }}</span>
                    <span role="cell" class="c-follow">
                      <template v-if="r.isMove">
                        <span>{{ r.followUpOn ? fmtDate(r.followUpOn) : '–' }}</span>
                        <span v-if="r.moveStatus" class="muted small">{{ MOVE_STATUSES.find((s) => s.value === r.moveStatus)?.label }}</span>
                      </template>
                      <span v-else class="muted">–</span>
                    </span>
                    <span role="cell" class="c-actions">
                      <button
                        v-if="canMoveToTree(r)"
                        class="btn ghost icon sm no-print"
                        :aria-label="`Flytta in ${r.title} i trädet`"
                        title="Flytta in i trädet"
                        @click="openToTree(r)"
                      >
                        <Icon name="tree" :size="14" />
                      </button>
                      <button v-if="r.kind === 'Egen' && canEdit" class="btn ghost icon sm danger no-print" :aria-label="`Ta bort ${r.title || 'raden'}`" @click="removeOwn(r)">
                        <Icon name="trash" :size="14" />
                      </button>
                      <button class="btn ghost icon sm no-print" :aria-expanded="isOpen(r)" :aria-label="`${isOpen(r) ? 'Fäll ihop' : 'Visa mer om'} ${r.title}`" @click="toggle(r)">
                        <Icon :name="isOpen(r) ? 'chevron-up' : 'chevron-down'" :size="16" />
                      </button>
                    </span>
                  </div>
                  <!-- Hur, uppföljning och Så kan du lära dig. Hur visas alltid för en förflyttning. -->
                  <div v-if="r.isMove" class="tr how-row" :class="{ 'is-new': r.isNew }" role="row">
                    <label class="field how" role="cell">
                      <span>{{ down(r) ? 'Varför vill du trappa ned?' : 'Hur når jag dit?' }}</span>
                      <textarea
                        v-if="canEdit"
                        v-model="r.howText"
                        class="input"
                        rows="2"
                        maxlength="4000"
                        :placeholder="down(r) ? 'T.ex. vill lämna området till kollegor' : 'Kurs, länk, uppdrag eller någon att lära av'"
                        :class="{ missing: !r.howText?.trim() }"
                      />
                      <p v-else class="text">{{ r.howText || '–' }}</p>
                    </label>
                  </div>
                  <Expander :open="isOpen(r)" tag="div" class="detail-wrap">
                    <div class="detail">
                      <div v-if="r.isMove" class="follow-edit">
                        <label class="field">
                          <span>Uppföljning</span>
                          <input v-model="r.followUpOn" type="date" class="input sm" :disabled="!canEdit" />
                        </label>
                        <label class="field">
                          <span>Status</span>
                          <select v-model="r.moveStatus" class="input sm" :disabled="!canEdit">
                            <option :value="null">–</option>
                            <option v-for="s in MOVE_STATUSES" :key="s.value" :value="s.value">{{ s.label }}</option>
                          </select>
                        </label>
                      </div>

                      <div v-if="hindranceShown(r)" class="hindrance">
                        <span class="lbl">Vad hindrade? <span class="muted small">Förra målet var {{ r.previousTarget }}.</span></span>
                        <div class="chips">
                          <button
                            v-for="h in HINDRANCES"
                            :key="h.value"
                            type="button"
                            class="chip"
                            :aria-pressed="r.hindrance === h.value"
                            :disabled="!canEdit"
                            @click="r.hindrance = r.hindrance === h.value ? null : h.value"
                          >
                            {{ h.label }}
                          </button>
                        </div>
                        <input v-if="canEdit" v-model="r.hindranceText" class="input sm" maxlength="4000" placeholder="Berätta gärna mer (valfritt)" />
                        <p v-else-if="r.hindranceText" class="text small">{{ r.hindranceText }}</p>
                      </div>

                      <div class="levels-ref">
                        <span class="lbl">Nivåerna</span>
                        <ol start="0">
                          <li v-for="(t, i) in levels" :key="i" :class="{ now: r.current === i, goal: r.target === i }">
                            <b>{{ i }}</b> {{ t }}
                          </li>
                        </ol>
                      </div>

                      <div v-if="learn(r)" class="learn">
                        <span class="lbl">Så kan du lära dig</span>
                        <p v-if="nodeOf(r.nodeId)?.descriptionHtml" class="rich small" v-html="sanitizeHtml(nodeOf(r.nodeId).descriptionHtml)" />
                        <ul v-if="learn(r).subs.length" class="subs">
                          <li v-for="s in learn(r).subs" :key="s.id">
                            <span v-if="priorityInfo(s.priority)" class="prio" :class="`p-${s.priority}`">{{ priorityInfo(s.priority).label }}</span>
                            {{ s.title }}
                            <a v-for="l in s.links" :key="l.url" :href="l.url" target="_blank" rel="noopener" class="small">{{ l.title }}</a>
                          </li>
                        </ul>
                        <ul v-if="learn(r).courses.length" class="courses">
                          <li v-for="c in learn(r).courses" :key="c.id">
                            <Icon name="calendar" :size="14" />
                            <RouterLink :to="{ path: '/kompetensmatris', query: { kurs: c.id } }"><b>{{ c.title }}</b></RouterLink> · {{ formatWhen(c) }}
                          </li>
                        </ul>
                        <RouterLink class="small" :to="{ path: '/kompetensmatris', query: { trad: plan.tree?.id } }">Öppna kompetensmatrisen</RouterLink>
                      </div>

                      <div v-if="r.isMove && r.id" class="followups">
                        <span class="lbl">Uppföljningslogg</span>
                        <ul v-if="r.followUps?.length">
                          <li v-for="f in r.followUps" :key="f.id">
                            <span class="muted small">{{ fmtDate(f.date) }} · {{ f.authorName }}<template v-if="f.statusAfter"> · {{ MOVE_STATUSES.find((s) => s.value === f.statusAfter)?.label }}</template></span>
                            <p class="text">{{ f.text }}</p>
                          </li>
                        </ul>
                        <p v-else class="muted small">Inga uppföljningar än.</p>
                        <form v-if="canEdit" class="follow-add" @submit.prevent="addFollowUp(r)">
                          <input v-model="fd(r).date" type="date" class="input sm" aria-label="Datum" />
                          <input v-model="fd(r).text" class="input sm" maxlength="4000" placeholder="Vad har hänt?" aria-label="Uppföljning" />
                          <select v-model="fd(r).status" class="input sm" aria-label="Status efter">
                            <option :value="undefined">Status oförändrad</option>
                            <option v-for="s in MOVE_STATUSES" :key="s.value" :value="s.value">{{ s.label }}</option>
                          </select>
                          <button class="btn sm">Lägg till</button>
                        </form>
                      </div>
                    </div>
                  </Expander>
                </template>
              </template>
              <p v-if="!state.rows.length" class="empty-rows muted">
                Det finns inga nyckelkompetenser i kompetensmatrisen än. Du kan lägga till egna rader under tiden.
              </p>
            </div>
            <footer v-if="canEdit" class="rows-foot no-print">
              <button class="btn sm" :disabled="ownCount >= 5" @click="addOwn">
                <Icon name="plus" :size="14" /> Egen rad
              </button>
              <span v-if="ownCount >= 5" class="muted small">Högst fem egna rader.</span>
              <template v-if="!plan.otherRoleTree && otherTrees.length">
                <button v-if="!otherRoleOpen" class="btn sm ghost" @click="otherRoleOpen = true">
                  <Icon name="plus" :size="14" /> Rader mot en annan roll
                </button>
                <select v-else class="input sm role-pick" aria-label="Välj roll" @change="setOtherRole(Number($event.target.value))">
                  <option value="">Välj roll…</option>
                  <option v-for="t in otherTrees" :key="t.id" :value="t.id">{{ t.title }}</option>
                </select>
              </template>
            </footer>
          </section>

          <PlanWishes :state="state" :editable="canEdit" :suggestions="suggestions" :roles="roles" />

          <section class="card">
            <header class="card-head"><h2>Anteckningar från avstämningen</h2></header>
            <div class="card-body">
              <RichEditor v-if="plan.canReview && canEdit" v-model="state.reviewNotesHtml" label="Anteckningar från avstämningen" placeholder="Vad kom ni fram till?" />
              <div v-else-if="reviewNotes" class="rich" v-html="reviewNotes" />
              <p v-else class="muted small">Samordnaren skriver här efter avstämningen.</p>
            </div>
          </section>
        </div>

        <aside class="col side-col">
          <PlanNotes v-if="plan.isSelf" :rows="moveRows" class="no-print" />
          <section class="card who">
            <header class="card-head"><h2>Vem ser vad</h2></header>
            <div class="card-body small">
              <dl class="dl">
                <dt>Hela planen</dt>
                <dd>{{ plan.isSelf ? 'Du' : plan.resourceName }}, utbildningssamordnare och admin</dd>
                <dt>Önskemålen</dt>
                <dd>Också planerare (teamledare)</dd>
                <dt>Mina anteckningar</dt>
                <dd>Bara {{ plan.isSelf ? 'du' : plan.resourceName }}</dd>
              </dl>
              <p class="muted">
                Ändamålet är kompetensutveckling och planering av uppdrag. Ändringsloggen visar bara att planen ändrades,
                inte vad, och raderna syns bara för samma personer. Den som sköter servern kan tekniskt läsa databasen.
              </p>
            </div>
          </section>
        </aside>
      </div>

      <!-- Planerare: bara önskemålen -->
      <template v-else>
        <p class="muted small">Du ser önskemålen. Resten av planen syns för personen, utbildningssamordnare och admin.</p>
        <PlanWishes :state="state" :editable="false" />
      </template>
    </template>

    <PlanRowToTree
      v-if="toTreeRow && model"
      :row="toTreeRow"
      :model="model"
      :tree-id="plan.tree?.id ?? null"
      :url="`${base}/rows/${toTreeRow.id}/to-tree${periodQuery}`"
      @close="toTreeRow = null"
      @done="movedToTree"
    />

    <Modal v-if="exportOpen" title="Exportera till Excel" @close="exportOpen = false">
      <div class="stack">
        <p>
          Filen har flikarna Kompetensplan, Önskemål, Uppföljning, Avstämning och Nivåskala.
          Tänk på vem du delar den med.
        </p>
        <label v-if="plan.isSelf" class="checkbox">
          <input v-model="withNotes" type="checkbox" /> Ta med mina anteckningar
        </label>
        <div class="actions">
          <button class="btn ghost" @click="exportOpen = false">Avbryt</button>
          <a class="btn primary" :href="exportUrl" download @click="exportOpen = false"><Icon name="download" :size="16" /> Ladda ned</a>
        </div>
      </div>
    </Modal>
  </div>
</template>

<style scoped>
.plan-page {
  max-width: 1400px;
}
.head {
  padding: var(--sp-4) var(--sp-5);
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  margin-bottom: var(--sp-4);
}
.head-main {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  gap: var(--sp-3);
}
.titles {
  flex: 1;
  min-width: 220px;
}
.titles h1 {
  margin: 0;
}
.sub {
  margin: 2px 0 0;
  color: var(--text-muted);
}
.head-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
}
.save-state {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.save-state.error {
  color: var(--danger);
}
.facts {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px 16px;
  font-size: var(--fs-table);
}
.facts .warn {
  color: var(--warning);
  font-weight: 600;
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.hint {
  margin: 0;
  color: var(--warning);
}
.plan-status {
  background: var(--surface-3);
}
.plan-status.s-Inlamnad {
  background: var(--accent-soft);
  color: var(--accent);
}
.plan-status.s-Avstamd {
  background: var(--accent);
  color: var(--on-accent);
}
.badge.changed {
  background: var(--mark-bg);
  color: var(--warning);
}

/* Nytt sedan inlämningen (v1.32): en egen färg, en remsa i kanten och märket Ny. */
.news {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  padding: var(--sp-3) var(--sp-4);
  background: var(--new-bg);
  color: var(--new-fg);
  border-left: 4px solid var(--new-bar);
  border-radius: var(--r-md);
}
.news-icon {
  flex: none;
}
.news-text {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.news-list {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
}
.news-chip {
  border: 1px solid var(--new-bar);
  background: var(--surface);
  color: var(--new-fg);
  border-radius: var(--r-full);
  padding: 1px 10px;
  font: inherit;
  font-size: var(--fs-sm);
  font-weight: 600;
  cursor: pointer;
  transition: background var(--dur-1) var(--ease-out);
}
.news-chip:hover {
  background: var(--new-bg);
}
.new-pill {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  padding: 1px 8px;
  border-radius: var(--r-full);
  background: var(--new-bar);
  color: var(--on-accent);
  font-size: var(--fs-xs);
  font-weight: 700;
  letter-spacing: 0.02em;
}
.group-new {
  margin-left: 8px;
  padding: 1px 8px;
  border-radius: var(--r-full);
  background: var(--new-bg);
  color: var(--new-fg);
  text-transform: none;
  letter-spacing: 0;
}
.tr.is-new {
  background: var(--new-bg);
  box-shadow: inset 4px 0 0 var(--new-bar);
}
.tr.is-new.flash {
  animation: new-flash 1.2s var(--ease-out);
}
@keyframes new-flash {
  0%,
  40% {
    box-shadow: inset 4px 0 0 var(--new-bar), inset 0 0 0 2px var(--new-bar);
  }
  100% {
    box-shadow: inset 4px 0 0 var(--new-bar), inset 0 0 0 2px transparent;
  }
}
@media (prefers-reduced-motion: reduce) {
  .tr.is-new.flash {
    animation: none;
  }
}
.head-pickers {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-3);
}
.field.inline {
  flex-direction: row;
  align-items: center;
  gap: 8px;
}
.input.sm {
  height: 30px;
}
.instructions .rich {
  padding: var(--sp-2) var(--sp-3);
  background: var(--surface-2);
  border-radius: var(--r-md);
}

.plan-cols {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 320px;
  gap: var(--sp-4);
  align-items: start;
}
/* Tabellen behöver bredden: sidokolumnen hamnar under när skärmen inte räcker till båda. */
@media (max-width: 1500px) {
  .plan-cols {
    grid-template-columns: minmax(0, 1fr);
  }
}

/* Tabellen: rader som grid, så att de kan bli kort på mobil. */
.table {
  display: flex;
  flex-direction: column;
  overflow-x: auto;
}
.tr {
  display: grid;
  grid-template-columns: minmax(130px, 1.4fr) 84px 84px 176px 176px minmax(100px, 0.8fr) 96px 36px;
  gap: 10px;
  align-items: start;
  padding: 10px var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.th {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  background: var(--surface-2);
  padding-top: 8px;
  padding-bottom: 8px;
}
.group-row {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  background: var(--surface-2);
  padding-top: 6px;
  padding-bottom: 6px;
}
.group-title {
  font-weight: 700;
  font-size: var(--fs-sm);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--text-muted);
  flex: 1;
}
.chip.fit {
  margin-left: 6px;
  color: var(--accent);
  border-color: var(--accent);
  background: var(--accent-soft);
  font-size: var(--fs-xs);
  text-decoration: none;
}
.tr.move {
  border-bottom-color: transparent;
}
.how-row {
  display: block;
  padding-top: 0;
}
.c-title {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  min-width: 0;
  font-weight: 600;
}
/* Personens kompetenser från katalogen som hör till raden (v1.25), som underlag för Nu och Mål. */
.own-skills {
  flex-basis: 100%;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  font-weight: 400;
}
.own-skills .tag.sm {
  height: 20px;
  font-size: var(--fs-xs);
}
.skills-hint {
  color: var(--occ-near-fg);
}
.c-title .t {
  overflow-wrap: anywhere;
}
.keymark {
  color: var(--accent);
  flex: none;
}
.c-prio,
.c-prev,
.c-follow {
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-size: var(--fs-table);
}
.c-level {
  display: flex;
  flex-direction: column;
  gap: 2px;
  max-width: 200px;
}
.m-label {
  display: none;
}
.lvtext {
  color: var(--text-muted);
  font-size: var(--fs-xs);
  line-height: 1.3;
}
.c-change {
  font-size: var(--fs-table);
}
.c-change.strong {
  font-weight: 600;
}
.c-actions {
  display: flex;
  justify-content: flex-end;
}
.prio {
  align-self: flex-start;
  padding: 0 6px;
  border-radius: var(--r-sm);
  font-size: var(--fs-xs);
  font-weight: 700;
  line-height: 18px;
  border: 1px solid var(--accent);
}
.prio.p-Hog {
  background: var(--accent);
  color: var(--on-accent);
}
.prio.p-Medel {
  background: var(--accent-soft);
  color: var(--accent);
}
.prio.p-Lag {
  background: var(--surface);
  color: var(--accent);
}
.prio.p-Ingen {
  background: var(--surface-2);
  color: var(--text-muted);
  border-color: var(--border);
}
.result {
  font-size: var(--fs-xs);
  font-weight: 600;
}
.result.r-Uppnått {
  color: var(--success);
}
.result.r-Delvis {
  color: var(--warning);
}
.result.r-Inte {
  color: var(--text-muted);
}
.how textarea.missing {
  border-color: var(--warning);
}
.text {
  margin: 0;
  white-space: pre-wrap;
}
.detail {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
  gap: var(--sp-4);
  padding: var(--sp-3) var(--sp-4) var(--sp-4);
  background: var(--surface-2);
  border-bottom: 1px solid var(--border);
}
.lbl {
  display: block;
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 6px;
}
.follow-edit {
  display: flex;
  gap: var(--sp-2);
  align-items: flex-end;
}
.chips {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  margin-bottom: 6px;
}
.chip[aria-pressed='true'] {
  background: var(--accent-soft);
  color: var(--accent);
  border-color: var(--accent);
}
.levels-ref ol {
  list-style: none;
  margin: 0;
  padding: 0;
  font-size: var(--fs-sm);
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.levels-ref li {
  padding: 2px 6px;
  border-radius: var(--r-sm);
}
.levels-ref li.now {
  background: var(--surface-3);
}
.levels-ref li.goal {
  background: var(--accent-soft);
}
.learn ul,
.followups ul {
  list-style: none;
  margin: 0 0 6px;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 4px;
  font-size: var(--fs-sm);
}
.subs li {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  align-items: center;
}
.courses li {
  display: flex;
  gap: 6px;
  align-items: center;
}
.follow-add {
  display: grid;
  grid-template-columns: 130px 1fr 140px auto;
  gap: 6px;
}
.rows-foot {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-3) var(--sp-4);
}
.role-pick {
  width: auto;
}
.empty-rows {
  padding: var(--sp-4);
  margin: 0;
}
.who .dl {
  grid-template-columns: 120px minmax(0, 1fr);
  margin-bottom: var(--sp-3);
}
.stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.actions {
  display: flex;
  justify-content: flex-end;
  gap: var(--sp-2);
}

/* Mobil: varje rad blir ett kort. */
@media (max-width: 767px) {
  .th {
    display: none;
  }
  .tr:not(.group-row):not(.how-row) {
    grid-template-columns: 1fr 1fr;
    gap: 8px 12px;
  }
  .c-title {
    grid-column: 1 / -1;
  }
  .c-level {
    grid-column: 1 / -1;
    max-width: none;
  }
  .m-label {
    display: block;
    font-size: var(--fs-sm);
    font-weight: 600;
    color: var(--text-muted);
  }
  .c-actions {
    grid-column: 1 / -1;
  }
  .follow-add {
    grid-template-columns: 1fr;
  }
}

/* Utskrift: bara planen, utan knappar. */
@media print {
  .no-print,
  .crumbs {
    display: none !important;
  }
  .plan-cols {
    grid-template-columns: 1fr;
  }
  .card {
    box-shadow: none;
    break-inside: avoid-page;
  }
  .tr {
    break-inside: avoid;
  }
}
</style>
