<script setup>
// Ledningsgruppens veckomöte (v1.45): agendan med uppföljning, läget, att prioritera och förslag från appen, mötesläget,
// beslutsloggen, åtgärderna och tidigare möten. Bara medlemmarna når sidan; servern lämnar inte ut något till andra,
// inte heller till admin. Se docs/plan-ledningsgrupp.md.
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { loadLeadership, store, toast, toastError } from '../store.js'
import { confirmDialog } from '../components/dialogs.js'
import { vSortableList } from '../utils/dnd.js'
import { todayIso } from '../utils/lifecycle.js'
import { addDays } from '../utils/holidays.js'
import {
  KIND_LABEL,
  absenceSuggestions,
  carryText,
  eolSuggestions,
  meetingDay,
  missingHoursSuggestions,
  nextMonths,
  overloadSuggestions,
  shortDay,
  snapshot,
  timeRange,
  visibleSuggestions,
} from '../utils/leadership.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'
import LeadershipItemDialog from '../components/LeadershipItemDialog.vue'
import LeadershipSettings from '../components/LeadershipSettings.vue'
import LeadershipMeeting from '../components/LeadershipMeeting.vue'

const route = useRoute()
const router = useRouter()
const TABS = [
  { id: 'mote', label: 'Nästa möte' },
  { id: 'beslut', label: 'Beslut' },
  { id: 'atgarder', label: 'Åtgärder' },
  { id: 'tidigare', label: 'Tidigare möten' },
]
const tab = computed(() => (TABS.some((t) => t.id === route.params.tab) ? route.params.tab : 'mote'))
const setTab = (t) => router.replace({ name: 'leadership', params: { tab: t === 'mote' ? undefined : t } })

const today = todayIso()
const data = ref(null)
const error = ref(null)
const busy = ref(false)
const canCreate = computed(() => !!store.leadership?.canCreate)

async function load() {
  try {
    data.value = await api.get('/api/leadership')
    error.value = null
  } catch (e) {
    data.value = null
    error.value = e.status === 404 ? null : e
  }
}
// Hämta också om man är med på nytt, så att en ny roll eller en ny medlem syns utan att sidan laddas om.
onMounted(() => {
  load()
  loadLeadership()
})
// Realtid (v1.45.1): servern säger till när något ändrats, och sidan hämtar då det man själv får se.
// Signalen bär inget innehåll. Fungerar inte kanalen hämtas sidan var 15:e sekund i stället.
let events
let refresh
let poll
function changed() {
  clearTimeout(refresh)
  refresh = setTimeout(() => {
    load()
    loadTab(tab.value)
  }, 250)
}
function connect() {
  if (events || typeof EventSource === 'undefined') return
  events = new EventSource('/api/leadership/events')
  events.addEventListener('changed', changed)
  events.addEventListener('hello', () => {
    // Igen efter ett avbrott: hämta det som kan ha ändrats under tiden.
    if (!poll) return
    clearInterval(poll)
    poll = null
    changed()
  })
  events.onerror = () => {
    if (!poll) poll = setInterval(changed, 15000)
  }
}
function disconnect() {
  events?.close()
  events = null
  clearInterval(poll)
  poll = null
  clearTimeout(refresh)
}
// Kanalen öppnas bara för medlemmar, som har en grupp att se.
watch(
  () => !!data.value?.group,
  (member) => (member ? connect() : disconnect()),
)
onBeforeUnmount(disconnect)

async function create() {
  busy.value = true
  try {
    await api.post('/api/leadership')
    await loadLeadership()
    await load()
    settingsOpen.value = true
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

const meeting = computed(() => data.value?.meeting)
const isOwner = computed(() => !!data.value?.isOwner)
const members = computed(() => data.value?.members ?? [])
const initials = (name) =>
  (name || '?')
    .split(/\s+/)
    .slice(0, 2)
    .map((p) => p[0]?.toUpperCase() ?? '')
    .join('')

// ---------- Underlaget för förslagen och läget: planeringen, frånvaron och teknikens livscykel ----------
const months = nextMonths(today)
const plannings = ref(new Map())
const absences = ref([])
const lifecycle = ref([])
async function loadBasis() {
  const years = [...new Set(months.map((m) => m.year))]
  const map = new Map()
  for (const y of years) {
    try {
      map.set(y, store.planningYear === y && store.planning ? store.planning : await api.get(`/api/planning?year=${y}`))
    } catch {
      /* utan planering blir det inga förslag om beläggning */
    }
  }
  plannings.value = map
  try {
    absences.value = await api.get(`/api/absences?from=${today}&to=${addDays(today, 62)}`)
  } catch {
    absences.value = []
  }
  try {
    lifecycle.value = (await api.get('/api/applications/lifecycle')).rows
  } catch {
    lifecycle.value = []
  }
}
watch(
  () => !!data.value,
  (has) => has && !plannings.value.size && loadBasis(),
)
const firstPlanning = computed(() => plannings.value.get(months[0].year))
const suggestions = computed(() => {
  const g = data.value?.group
  if (!g) return []
  const all = [
    ...overloadSuggestions(plannings.value, months, g.suggestOverPercent),
    ...(g.suggestMissingHours ? missingHoursSuggestions(plannings.value, months) : []),
    ...absenceSuggestions(absences.value, firstPlanning.value, today, g.suggestAbsencePercent),
    ...eolSuggestions(lifecycle.value, today, g.suggestEolMonths),
  ]
  return visibleSuggestions(all, data.value.dismissals, [...data.value.items, ...data.value.privateItems])
})
const showAllSuggestions = ref(false)
const situation = computed(() => snapshot(plannings.value, months, absences.value, today))
const shownSituation = computed(() => (meeting.value?.status === 'Planerat' ? situation.value : meeting.value?.snapshot))

const linkLabel = (link) => {
  if (!link) return null
  const p = firstPlanning.value
  if (link.type === 'Team') return p?.teams.find((t) => t.id === link.id)?.name
  if (link.type === 'Uppdrag') return p?.assignments.find((a) => a.id === link.id)?.name
  if (link.type === 'Applikation') return lifecycle.value.flatMap((r) => r.applications).find((a) => a.id === link.id)?.name
  return null
}

// ---------- Punkterna ----------
const dialog = ref(null) // { item } eller { preset }
const settingsOpen = ref(false)
const planned = computed(() => (data.value?.items ?? []).reduce((s, i) => s + (i.minutes || 0), 0))
const meetingMinutes = computed(() => {
  if (!meeting.value) return 0
  const [sh, sm] = meeting.value.startTime.split(':').map(Number)
  const [eh, em] = meeting.value.endTime.split(':').map(Number)
  return eh * 60 + em - (sh * 60 + sm)
})

async function act(fn, message) {
  busy.value = true
  try {
    await fn()
    if (message) toast(message)
    await load()
    loadLeadership()
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const reorder = (ids) => act(() => api.put('/api/leadership/items/order', { ids }))
function move(item, delta) {
  const ids = data.value.items.map((i) => i.id)
  const i = ids.indexOf(item.id)
  const j = i + delta
  if (j < 0 || j >= ids.length) return
  ;[ids[i], ids[j]] = [ids[j], ids[i]]
  reorder(ids)
}
// Snabb punkt: bara en rubrik behövs, när som helst före eller under mötet.
const quick = ref('')
function addQuick() {
  const title = quick.value.trim()
  if (!title || busy.value) return
  act(async () => {
    await api.post('/api/leadership/items', { title, kind: 'Diskussion' })
    quick.value = ''
  }, 'Punkten finns nu på agendan.')
}
async function remove(item) {
  if (!(await confirmDialog({ title: 'Ta bort punkten?', message: item.title, confirmLabel: 'Ta bort', danger: true }))) return
  act(() => api.del(`/api/leadership/items/${item.id}`))
}
const publish = (item) =>
  act(() => api.put(`/api/leadership/items/${item.id}`, { ...item, linkType: item.link?.type ?? null, linkId: item.link?.id ?? null, private: false }), 'Punkten finns nu på agendan.')
function takeUp(s) {
  dialog.value = {
    preset: { title: s.title, kind: s.kind, background: s.why, suggestionKey: s.key, link: s.link && { ...s.link, label: linkLabel(s.link) } },
  }
}
const dismiss = (s) => act(() => api.post('/api/leadership/dismissals', { key: s.key, fingerprint: s.fingerprint }))
const toggleAction = (a) => act(() => api.put(`/api/leadership/actions/${a.id}/done`, { done: !a.doneAt }))

async function start() {
  await act(() => api.post(`/api/leadership/meetings/${meeting.value.id}/start`, { snapshot: situation.value }))
}

// Chefen flyttar mötet en enstaka vecka.
const moveOpen = ref(false)
const moveForm = ref({ date: '', startTime: '', endTime: '' })
function openMove() {
  moveForm.value = { date: meeting.value.date, startTime: meeting.value.startTime, endTime: meeting.value.endTime }
  moveOpen.value = true
}
const saveMove = () =>
  act(async () => {
    await api.put(`/api/leadership/meetings/${meeting.value.id}`, moveForm.value)
    moveOpen.value = false
  })

const submittedRows = computed(() => (data.value?.submitted ?? []).map((s) => ({ ...s, member: members.value.find((m) => m.userId === s.userId) })))
const deadlinePassed = computed(() => meeting.value && new Date(meeting.value.deadline) < new Date())
const deadlineText = computed(() => {
  if (!meeting.value) return ''
  const d = new Date(meeting.value.deadline)
  const iso = `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
  const day = iso === meeting.value.date ? 'samma dag' : meetingDay(iso, today)
  return `${day} kl. ${d.toLocaleTimeString('sv-SE', { hour: '2-digit', minute: '2-digit' })}`
})

// ---------- Beslut, åtgärder och tidigare möten ----------
const decisions = ref(null)
const decisionQuery = ref('')
const actions = ref(null)
const actionFilter = ref('open')
const meetings = ref(null)
const protocol = ref(null)
async function loadTab(t) {
  try {
    if (t === 'beslut') decisions.value = await api.get('/api/leadership/decisions')
    if (t === 'atgarder') actions.value = await api.get('/api/leadership/actions')
    if (t === 'tidigare') meetings.value = await api.get('/api/leadership/meetings')
  } catch (e) {
    if (e.status !== 404) toastError(e)
  }
}
watch(tab, loadTab, { immediate: true })
const shownDecisions = computed(() => {
  const q = decisionQuery.value.trim().toLowerCase()
  return (decisions.value ?? []).filter((d) => !q || `${d.text} ${d.itemTitle ?? ''} ${d.link?.label ?? ''}`.toLowerCase().includes(q))
})
const shownActions = computed(() => (actions.value ?? []).filter((a) => actionFilter.value === 'all' || (actionFilter.value === 'mine' ? a.assigneeUserId === data.value?.userId && !a.doneAt : !a.doneAt)))
const toggleListAction = async (a) => {
  await toggleAction(a)
  loadTab('atgarder')
}
async function openProtocol(m) {
  try {
    protocol.value = await api.get(`/api/leadership/meetings/${m.id}`)
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="page">
    <!-- Ingen grupp än: funktionschefen kan skapa den. -->
    <div v-if="!data && canCreate" class="card empty start">
      <Icon name="list" :size="28" class="icon" />
      <h2>Ledningsgruppens veckomöte</h2>
      <p class="muted">
        Agenda, förslag från appen, beslut och åtgärder för dina veckomöten med teamledarna. Teamledarna kommer med från början, och du lägger till
        fler, t.ex. arkitekten. Bara de som är med ser något, inte heller admin.
      </p>
      <button class="btn primary" type="button" :disabled="busy" @click="create">Skapa ledningsgruppen</button>
    </div>
    <div v-else-if="error" class="card empty pad"><p>{{ error.message }}</p></div>
    <!-- Gruppen finns men leds från ett annat konto: funktionschefen får veta av vem (v1.45.2). -->
    <div v-else-if="!data && store.leadership?.ownerName" class="card empty start">
      <Icon name="lock" :size="28" class="icon" />
      <h2>Ledningsgruppen leds av {{ store.leadership.ownerName }}</h2>
      <p class="muted">
        Du är inte med i den än. Be {{ store.leadership.ownerName }} öppna Inställningar och lämna över ledningsgruppen till dig, eller lägga till dig som
        medlem. Allt som finns i gruppen är kvar.
      </p>
    </div>
    <div v-else-if="!data" class="card empty pad"><p class="muted">{{ store.leadership && !store.leadership.isMember ? 'Sidan är bara för ledningsgruppen.' : 'Laddar…' }}</p></div>

    <template v-else>
      <header class="page-head">
        <div>
          <h1>{{ data.group.name }}</h1>
          <p class="sub">
            Veckomöte {{ meetingDay(meeting.date, today) }}, {{ timeRange(meeting.startTime, meeting.endTime) }}
            <template v-if="data.group.meetingUrl"> · <a :href="data.group.meetingUrl" target="_blank" rel="noopener noreferrer">Länk till mötet</a></template>
            <template v-if="isOwner && meeting.status === 'Planerat'"> · <button type="button" class="link-btn" @click="openMove">Flytta mötet</button></template>
            <br />
            <span class="lock small" :title="members.map((m) => m.name).join(', ')"><Icon name="lock" :size="13" /> Syns bara för ledningsgruppen: {{ members.map((m) => m.name.split(' ')[0]).join(', ') }}</span>
          </p>
        </div>
        <span class="spacer" />
        <button v-if="isOwner" class="btn" type="button" @click="settingsOpen = true"><Icon name="settings" :size="14" /> Inställningar</button>
        <button v-if="meeting.status !== 'Avslutat'" class="btn" type="button" @click="dialog = { preset: null }"><Icon name="plus" :size="14" /> Lägg till punkt</button>
        <button v-if="meeting.status === 'Planerat'" class="btn primary" type="button" :disabled="busy" @click="start">Starta mötet</button>
      </header>

      <nav class="tabs" aria-label="Visa">
        <button v-for="t in TABS" :key="t.id" type="button" class="tab" :aria-pressed="tab === t.id" @click="setTab(t.id)">
          {{ t.id === 'mote' && meeting.status === 'Pagar' ? 'Pågående möte' : t.label }}
        </button>
      </nav>

      <!-- ================= Nästa möte ================= -->
      <template v-if="tab === 'mote'">
        <LeadershipMeeting v-if="meeting.status === 'Pagar'" :data="data" @reload="load" />
        <div v-else class="lg-grid">
          <div class="main-col">
            <h2 class="sec"><span class="num">1</span> Uppföljning från förra mötet <span class="t">{{ data.followUp.length ? `${data.followUp.filter((a) => !a.doneAt).length} kvar` : '' }}</span></h2>
            <p v-if="!data.followUp.length" class="muted small">Inga åtgärder att följa upp.</p>
            <div v-for="a in data.followUp" :key="a.id" class="item" :class="{ done: a.doneAt, carry: !a.doneAt && a.meetingsOpen > 1 }">
              <input type="checkbox" class="check" :checked="!!a.doneAt" :aria-label="`${a.title} klar`" @change="toggleAction(a)" />
              <div class="body">
                <div class="ttl">{{ a.title }}</div>
                <div class="meta">
                  <span>{{ a.assigneeName }}</span>
                  <span v-if="a.dueDate" :class="{ warn: !a.doneAt && a.dueDate < today }">Klart senast {{ shortDay(a.dueDate) }}</span>
                  <span v-if="a.doneAt">Klar {{ shortDay(a.doneAt) }}</span>
                  <span v-else-if="a.meetingsOpen > 1" class="warn">Från {{ shortDay(a.meetingDate) }} · {{ carryText(a.meetingsOpen) }}</span>
                </div>
              </div>
            </div>

            <h2 class="sec"><span class="num">2</span> Läget <span class="t">räknas fram nu och sparas med protokollet när mötet startar</span></h2>
            <div v-if="shownSituation" class="kpis">
              <div class="kpi">
                <span class="small muted">Beläggning {{ shownSituation.month }}</span>
                <b>{{ shownSituation.util }} %</b>
                <span v-if="shownSituation.worstTeam && shownSituation.worstPct" class="small muted">Högst: {{ shownSituation.worstTeam }} {{ shownSituation.worstPct }} %</span>
              </div>
              <div class="kpi">
                <span class="small muted">Kvar att fördela</span>
                <b>{{ shownSituation.unallocated.toLocaleString('sv-SE') }} h</b>
                <span class="small muted">i uppdrag som inte är klara</span>
              </div>
              <div class="kpi">
                <span class="small muted">Lediga vecka {{ shownSituation.week }}</span>
                <b>{{ shownSituation.away }} av {{ shownSituation.people }}</b>
                <span class="small muted">minst en dag</span>
              </div>
            </div>
            <p v-else class="muted small">Laddar läget …</p>

            <h2 class="sec"><span class="num">3</span> Att prioritera <span class="t">{{ isOwner ? 'dra punkterna i den ordning de ska tas, det viktigaste överst' : 'chefen ordnar punkterna, det viktigaste överst' }}</span></h2>
            <p v-if="!data.items.length" class="muted small">Inga punkter än. Skicka in en punkt, eller ta upp ett förslag från appen.</p>
            <div v-sortable-list="{ disabled: !isOwner, onReorder: reorder }" class="items">
              <div v-for="(i, n) in data.items" :key="i.id" class="item bl-card" :data-id="i.id" :class="{ carry: i.carryCount }">
                <span v-if="isOwner" class="grip" aria-hidden="true" title="Dra för att ändra ordning"><Icon name="grip" :size="14" /></span>
                <span class="pos">{{ n + 1 }}</span>
                <div class="body">
                  <div class="ttl">{{ i.title }}</div>
                  <div class="meta">
                    <span class="kind" :class="i.kind">{{ KIND_LABEL[i.kind] }}</span>
                    <span v-if="i.suggestionKey" class="kind sug">Från appen</span>
                    <span>{{ i.suggestionKey ? `Tagen upp av ${i.submittedBy}` : i.submittedBy }}</span>
                    <RouterLink v-if="i.link" :to="i.link.url">{{ i.link.label }}</RouterLink>
                    <span v-if="i.carryCount" class="warn">{{ carryText(i.carryCount) }}</span>
                  </div>
                  <p v-if="i.background" class="bg small">{{ i.background }}</p>
                </div>
                <span v-if="i.minutes" class="mins">{{ i.minutes }} min</span>
                <span class="tools no-drag">
                  <template v-if="isOwner">
                    <button type="button" class="btn ghost icon sm" :disabled="n === 0 || busy" aria-label="Flytta upp" @click="move(i, -1)"><Icon name="arrow-up" :size="14" /></button>
                    <button type="button" class="btn ghost icon sm" :disabled="n === data.items.length - 1 || busy" aria-label="Flytta ner" @click="move(i, 1)"><Icon name="arrow-down" :size="14" /></button>
                  </template>
                  <template v-if="i.canEdit">
                    <button type="button" class="btn ghost icon sm" aria-label="Ändra" @click="dialog = { item: i }"><Icon name="edit" :size="14" /></button>
                    <button type="button" class="btn ghost icon sm" aria-label="Ta bort" @click="remove(i)"><Icon name="trash" :size="14" /></button>
                  </template>
                </span>
              </div>
            </div>
            <div class="row foot small muted">
              <form class="quick" @submit.prevent="addQuick">
                <input v-model="quick" class="input sm" maxlength="160" placeholder="Ny punkt, skriv en rubrik och tryck Enter" aria-label="Ny punkt" />
                <button class="btn sm" type="submit" :disabled="!quick.trim() || busy">Lägg till</button>
                <button class="link-btn" type="button" @click="dialog = { preset: { title: quick.trim() } }">Fler val …</button>
              </form>
              <span class="spacer" />
              <span :class="{ 'warning-text': planned > meetingMinutes }">Planerat {{ planned }} av {{ meetingMinutes }} min</span>
            </div>

            <template v-if="data.privateItems.length">
              <h2 class="sec"><Icon name="lock" :size="13" /> {{ isOwner ? 'Bara till dig' : 'Du har skickat till bara chefen' }}</h2>
              <div v-for="i in data.privateItems" :key="i.id" class="item private">
                <div class="body">
                  <div class="ttl">{{ i.title }}</div>
                  <div class="meta">
                    <span class="kind" :class="i.kind">{{ KIND_LABEL[i.kind] }}</span>
                    <span>{{ i.submittedBy }}</span>
                    <RouterLink v-if="i.link" :to="i.link.url">{{ i.link.label }}</RouterLink>
                  </div>
                  <p v-if="i.background" class="bg small">{{ i.background }}</p>
                </div>
                <span class="tools">
                  <button v-if="isOwner" class="btn sm" type="button" :disabled="busy" @click="publish(i)">Ta upp i ledningsgruppen</button>
                  <button v-if="i.canEdit" type="button" class="btn ghost icon sm" aria-label="Ändra" @click="dialog = { item: i }"><Icon name="edit" :size="14" /></button>
                  <button v-if="i.canEdit" type="button" class="btn ghost icon sm" aria-label="Ta bort" @click="remove(i)"><Icon name="trash" :size="14" /></button>
                </span>
              </div>
            </template>
          </div>

          <aside class="side-col">
            <section class="card pad">
              <div class="row">
                <h2 class="h">Förslag från appen</h2>
                <span class="spacer" />
                <span v-if="suggestions.length" class="chip sugchip">{{ suggestions.length }}</span>
              </div>
              <p class="muted small">Sådant appen ser som ledningsgruppen kan behöva ta ställning till. Inget hamnar på agendan av sig självt.</p>
              <div v-for="s in showAllSuggestions ? suggestions : suggestions.slice(0, 5)" :key="s.key" class="inj">
                <div class="ttl">{{ s.title }}</div>
                <div class="why small muted">{{ s.why }}</div>
                <div class="row acts">
                  <button class="btn sm" type="button" @click="takeUp(s)">Ta upp</button>
                  <button class="btn ghost sm" type="button" :disabled="busy" @click="dismiss(s)">Inte nu</button>
                </div>
              </div>
              <button v-if="suggestions.length > 5" type="button" class="link-btn more" @click="showAllSuggestions = !showAllSuggestions">
                {{ showAllSuggestions ? 'Visa färre' : `Visa alla ${suggestions.length}` }}
              </button>
              <p v-if="!suggestions.length" class="muted small none">Inga förslag just nu.</p>
              <p class="faint small">Inte nu döljer förslaget tills läget ändras.</p>
            </section>
            <section class="card pad">
              <h2 class="h">Inskickat av ledningsgruppen</h2>
              <p class="small" :class="deadlinePassed ? 'warning-text' : 'muted'">Sista dag att skicka in: {{ deadlineText }}{{ deadlinePassed ? '. Det går fortfarande att lägga till punkter.' : '' }}</p>
              <ul class="sub-list">
                <li v-for="s in submittedRows" :key="s.userId">
                  <span class="av sm">{{ initials(s.member?.name) }}</span>
                  <span>{{ s.member?.name }}<span v-if="s.member?.role" class="muted small">, {{ s.member.role }}</span></span>
                  <span class="spacer" />
                  <span v-if="s.count" class="chip okchip">{{ s.count === 1 ? '1 punkt' : `${s.count} punkter` }}</span>
                  <span v-else class="faint small">Inget än</span>
                </li>
              </ul>
            </section>
          </aside>
        </div>
      </template>

      <!-- ================= Beslut ================= -->
      <template v-else-if="tab === 'beslut'">
        <div class="row bar">
          <input v-model="decisionQuery" class="input search" type="search" placeholder="Sök i beslut …" aria-label="Sök i beslut" />
        </div>
        <div class="card">
          <table class="table">
            <thead>
              <tr><th>Datum</th><th>Beslut</th><th>Punkt</th><th>Kopplat</th></tr>
            </thead>
            <tbody>
              <tr v-for="d in shownDecisions" :key="d.id">
                <td class="nowrap">{{ shortDay(d.meetingDate) }}</td>
                <td>{{ d.text }}</td>
                <td class="muted">{{ d.itemTitle }}</td>
                <td><RouterLink v-if="d.link" :to="d.link.url">{{ d.link.label }}</RouterLink></td>
              </tr>
              <tr v-if="decisions && !shownDecisions.length"><td colspan="4" class="muted">{{ decisionQuery ? 'Inga beslut matchar.' : 'Inga beslut än.' }}</td></tr>
            </tbody>
          </table>
        </div>
        <p class="muted small note">Besluten syns bara för ledningsgruppen. Vill du berätta ett beslut för teamen: skriv en info från chefen på Översikt.</p>
      </template>

      <!-- ================= Åtgärder ================= -->
      <template v-else-if="tab === 'atgarder'">
        <div class="row bar">
          <div class="segmented" role="group" aria-label="Visa">
            <button type="button" :aria-pressed="actionFilter === 'open'" @click="actionFilter = 'open'">Inte klara</button>
            <button type="button" :aria-pressed="actionFilter === 'mine'" @click="actionFilter = 'mine'">Mina</button>
            <button type="button" :aria-pressed="actionFilter === 'all'" @click="actionFilter = 'all'">Alla</button>
          </div>
        </div>
        <div class="card">
          <table class="table">
            <thead>
              <tr><th class="c"><span class="sr-only">Klar</span></th><th>Åtgärd</th><th>Ansvarig</th><th>Klart senast</th><th>Från mötet</th></tr>
            </thead>
            <tbody>
              <tr v-for="a in shownActions" :key="a.id" :class="{ done: a.doneAt }">
                <td class="c"><input type="checkbox" :checked="!!a.doneAt" :aria-label="`${a.title} klar`" @change="toggleListAction(a)" /></td>
                <td>{{ a.title }}<div v-if="a.itemTitle" class="muted small">{{ a.itemTitle }}</div></td>
                <td>{{ a.assigneeName }}</td>
                <td class="nowrap">{{ a.dueDate ? shortDay(a.dueDate) : '–' }}</td>
                <td class="nowrap">{{ shortDay(a.meetingDate) }}<span v-if="!a.doneAt && a.meetingsOpen" class="warn small"> · {{ carryText(a.meetingsOpen) }}</span></td>
              </tr>
              <tr v-if="actions && !shownActions.length"><td colspan="5" class="muted">Inga åtgärder.</td></tr>
            </tbody>
          </table>
        </div>
      </template>

      <!-- ================= Tidigare möten ================= -->
      <template v-else>
        <div class="card">
          <table class="table">
            <thead>
              <tr><th>Möte</th><th class="num">Behandlade punkter</th><th class="num">Beslut</th><th class="num">Åtgärder</th><th /></tr>
            </thead>
            <tbody>
              <tr v-for="m in meetings ?? []" :key="m.id">
                <td>{{ meetingDay(m.date, today) }}</td>
                <td class="num">{{ m.items }}</td>
                <td class="num">{{ m.decisions }}</td>
                <td class="num">{{ m.actions }}</td>
                <td><button type="button" class="btn sm" @click="openProtocol(m)">Protokoll</button></td>
              </tr>
              <tr v-if="meetings && !meetings.length"><td colspan="5" class="muted">Inga avslutade möten än.</td></tr>
            </tbody>
          </table>
        </div>
      </template>
    </template>

    <LeadershipItemDialog v-if="dialog" :item="dialog.item" :preset="dialog.preset" @close="dialog = null" @saved="load" />
    <LeadershipSettings v-if="settingsOpen && data" :data="data" @close="settingsOpen = false" @saved="load" />

    <Modal v-if="moveOpen" title="Flytta mötet" subtitle="Bara det här mötet. Veckodagen ändrar du under Inställningar." width="420px" @close="moveOpen = false">
      <div class="stack">
        <label class="field"><span>Dag</span><input v-model="moveForm.date" class="input" type="date" :min="today" /></label>
        <div class="row">
          <label class="field"><span>Börjar</span><input v-model="moveForm.startTime" class="input" type="time" step="300" /></label>
          <label class="field"><span>Slutar</span><input v-model="moveForm.endTime" class="input" type="time" step="300" /></label>
        </div>
      </div>
      <template #footer>
        <span class="spacer" />
        <button class="btn" type="button" @click="moveOpen = false">Avbryt</button>
        <button class="btn primary" type="button" :disabled="busy" @click="saveMove">Flytta</button>
      </template>
    </Modal>

    <Modal v-if="protocol" :title="`Protokoll ${meetingDay(protocol.meeting.date, today)}`" :subtitle="timeRange(protocol.meeting.startTime, protocol.meeting.endTime)" width="760px" @close="protocol = null">
      <div class="stack">
        <p v-if="protocol.meeting.snapshot" class="note-box small">
          Läget när mötet startade: beläggning {{ protocol.meeting.snapshot.month }} {{ protocol.meeting.snapshot.util }} %<template v-if="protocol.meeting.snapshot.worstTeam">
            (högst {{ protocol.meeting.snapshot.worstTeam }} {{ protocol.meeting.snapshot.worstPct }} %)</template
          >, kvar att fördela {{ protocol.meeting.snapshot.unallocated.toLocaleString('sv-SE') }} h, lediga vecka {{ protocol.meeting.snapshot.week }}:
          {{ protocol.meeting.snapshot.away }} av {{ protocol.meeting.snapshot.people }}.
        </p>
        <section v-for="(i, n) in protocol.items" :key="i.id" class="proto">
          <h3>
            {{ n + 1 }}. {{ i.title }} <span class="kind" :class="i.kind">{{ KIND_LABEL[i.kind] }}</span>
            <span v-if="i.meetingId !== protocol.meeting.id" class="muted small">följde med till nästa möte</span>
          </h3>
          <p v-if="i.notes" class="bg">{{ i.notes }}</p>
          <p v-for="d in i.decisions" :key="d.id" class="dec">Beslut: {{ d.text }}</p>
          <p v-for="a in i.actions" :key="a.id" class="small">Åtgärd: {{ a.title }} ({{ a.assigneeName }}{{ a.dueDate ? `, ${shortDay(a.dueDate)}` : '' }}){{ a.doneAt ? ' ✓' : '' }}</p>
        </section>
        <p v-if="!protocol.items.length" class="muted">Inga punkter behandlades.</p>
      </div>
    </Modal>
  </div>
</template>

<style scoped>
.quick {
  display: flex;
  gap: 6px;
  align-items: center;
  flex: 1 0 min(560px, 100%);
  max-width: 640px;
}
.quick .input {
  flex: 1;
  min-width: 0;
}
.start {
  max-width: 640px;
  margin: var(--sp-6, 48px) auto;
  padding: var(--sp-6, 40px);
}
.pad {
  padding: var(--sp-4);
}
.lock {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: var(--text-muted);
}
.tabs {
  display: flex;
  gap: 2px;
  overflow-x: auto;
  margin-bottom: var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.tab {
  padding: 8px 12px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: none;
  color: var(--text-muted);
  font: inherit;
  font-weight: 500;
  white-space: nowrap;
  cursor: pointer;
}
.tab:hover {
  color: var(--text);
}
.tab[aria-pressed='true'] {
  color: var(--accent);
  border-bottom-color: var(--accent);
}
.more {
  margin-top: var(--sp-2);
}
.lock {
  margin-top: 2px;
}
.av {
  display: inline-grid;
  place-items: center;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  background: var(--surface-3);
  color: var(--text-muted);
  font-size: var(--fs-xs);
  font-weight: 700;
  border: 2px solid var(--surface);
  margin-left: -6px;
}
.av.sm {
  width: 24px;
  height: 24px;
  margin-left: 0;
}
.lg-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 360px;
  gap: var(--sp-4);
  align-items: start;
}
.sec {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: var(--fs-sm);
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--text-muted);
  margin: var(--sp-4) 0 var(--sp-2);
}
.sec:first-child {
  margin-top: 0;
}
.sec .num {
  display: inline-grid;
  place-items: center;
  width: 20px;
  height: 20px;
  border-radius: 50%;
  background: var(--surface-3);
  color: var(--text);
}
.sec .t {
  text-transform: none;
  letter-spacing: 0;
  font-weight: 400;
  color: var(--text-faint);
}
.items {
  display: flex;
  flex-direction: column;
}
.item {
  display: flex;
  align-items: flex-start;
  gap: 10px;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-1);
  padding: 10px 12px;
  margin-top: 6px;
}
.item.carry {
  border-left: 4px solid var(--occ-near-bar);
}
.item.private {
  border-style: dashed;
}
.item.done .ttl {
  text-decoration: line-through;
  color: var(--text-muted);
}
.item .grip {
  color: var(--text-faint);
  cursor: grab;
  padding-top: 2px;
}
.item .pos {
  font-weight: 700;
  color: var(--text-muted);
  width: 16px;
  text-align: right;
}
.item .check {
  margin-top: 3px;
  width: 16px;
  height: 16px;
  accent-color: var(--accent);
}
.item .body {
  flex: 1;
  min-width: 0;
}
.ttl {
  font-weight: 600;
}
.meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 10px;
  font-size: var(--fs-sm);
  color: var(--text-muted);
  margin-top: 2px;
}
.warn {
  color: var(--occ-near-fg);
  font-weight: 600;
}
.bg {
  white-space: pre-wrap;
  margin: 4px 0 0;
  color: var(--text-muted);
}
.mins {
  font-size: var(--fs-sm);
  color: var(--text-muted);
  white-space: nowrap;
}
.tools {
  display: inline-flex;
  gap: 2px;
  opacity: 0.55;
}
.item:hover .tools,
.tools:focus-within {
  opacity: 1;
}
.kind {
  font-size: var(--fs-xs);
  font-weight: 700;
  border-radius: 4px;
  padding: 1px 6px;
  background: var(--surface-3);
  color: var(--text-muted);
}
.kind.Beslut {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.kind.Diskussion {
  background: var(--accent-soft);
  color: var(--accent);
}
.kind.sug {
  background: var(--new-bg);
  color: var(--new-fg);
}
.foot {
  margin-top: var(--sp-2);
}
.kpis {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: var(--sp-2);
}
.kpi {
  display: flex;
  flex-direction: column;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  padding: 8px 12px;
}
.kpi b {
  font-size: var(--fs-xl);
}
.side-col {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.h {
  font-size: var(--fs-lg);
  margin: 0;
}
.inj {
  border: 1px dashed var(--new-bar);
  background: var(--new-bg);
  border-radius: var(--r-md);
  padding: 10px 12px;
  margin-top: var(--sp-2);
}
.inj .ttl {
  font-size: var(--fs-table);
}
.inj .acts {
  margin-top: 8px;
  gap: 6px;
}
.sugchip {
  background: var(--new-bg);
  color: var(--new-fg);
}
.okchip {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.none {
  margin-top: var(--sp-2);
}
.sub-list {
  list-style: none;
  margin: var(--sp-2) 0 0;
  padding: 0;
}
.sub-list li {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 7px 0;
  border-top: 1px solid var(--border);
}
.sub-list li:first-child {
  border-top: 0;
}
.bar {
  margin-bottom: var(--sp-3);
}
.search {
  max-width: 420px;
}
tr.done td {
  color: var(--text-muted);
}
.note {
  margin-top: var(--sp-2);
}
.note-box {
  background: var(--surface-2);
  border-radius: var(--r-md);
  padding: 8px 12px;
}
.proto h3 {
  font-size: var(--fs-base);
  margin: 0 0 4px;
  display: flex;
  gap: 8px;
  align-items: center;
}
.proto .dec {
  border-left: 3px solid var(--success);
  background: var(--occ-ok-bg);
  border-radius: 4px;
  padding: 4px 10px;
  margin: 4px 0;
}
@media (max-width: 1100px) {
  .lg-grid {
    grid-template-columns: 1fr;
  }
}
@media (max-width: 767px) {
  .kpis {
    grid-template-columns: 1fr;
  }
  .lock {
    display: none;
  }
}
</style>
