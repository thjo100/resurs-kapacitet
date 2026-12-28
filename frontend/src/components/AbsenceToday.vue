<script setup>
// Rutan Frånvaro på Översikt. Fliken I dag (v1.41) visar vilka som saknas i dag, i en tabell med kolumnen Team: Borta i
// dag (anmält samma dag) är orange och Ledig (planerad frånvaro) lila. Ingen typ och ingen orsak visas. Sedan v1.42 är
// frånvarovyerna (t.ex. Julledigt, Sommarsemester) flikar i samma ruta: en pågående period dag för dag, en kommande
// per vecka med hur många som har planerat. I mobilen blir tabellen en lista och flikarna knappar som går att svepa.
// Se docs/plan-franvaro-idag.md.
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { canEdit, loadAbsenceInbox, store, toast, toastError, usePref } from '../store.js'
import { dayAbsences, loadDayAbsences } from '../dayAbsences.js'
import { lowest, presence, shortDate } from '../utils/absence.js'
import {
  awayAsAbsences,
  minPresentFor,
  periodSub,
  periodTabs,
  plannedCount,
  presentByTeam,
  presentLevel,
  todayRows,
} from '../utils/absenceToday.js'
import { confirmDialog } from './dialogs.js'
import AbsenceCalendar from './AbsenceCalendar.vue'
import AbsenceDialog from './AbsenceDialog.vue'
import AbsenceWeeks from './AbsenceWeeks.vue'
import ReplanDialog from './ReplanDialog.vue'
import Icon from './Icon.vue'
import Modal from './Modal.vue'

// focus = valt team på Översikt, 0 = alla team.
const props = defineProps({ focus: { type: Number, default: 0 } })

const leaves = ref([])
const views = ref([])
const today = computed(() => dayAbsences.today)

async function load() {
  await loadDayAbsences()
  if (!today.value) return
  try {
    leaves.value = await api.get(`/api/absences?from=${today.value}&to=${today.value}`)
  } catch {
    leaves.value = []
  }
  try {
    views.value = await api.get('/api/absence-views')
  } catch {
    views.value = []
  }
  await Promise.all(tabs.value.map(loadPeriod))
}
// Frånvaron under en period, för flikarna.
const periodData = reactive({})
async function loadPeriod(v) {
  try {
    periodData[v.id] = await api.get(`/api/absences?from=${v.startDate}&to=${v.endDate}`)
  } catch {
    periodData[v.id] = []
  }
}
const refresh = () => document.visibilityState === 'visible' && load()
onMounted(() => {
  load()
  document.addEventListener('visibilitychange', refresh)
})
onBeforeUnmount(() => document.removeEventListener('visibilitychange', refresh))
watch(() => store.me?.id, (id) => id && load())

const teams = computed(() => store.planning?.teams ?? [])
const resources = computed(() => (store.planning?.resources ?? []).filter((r) => r.isActive))
const allRows = computed(() => (today.value ? todayRows(dayAbsences.items, leaves.value, teams.value, today.value) : []))
const rows = computed(() => (props.focus ? allRows.value.filter((r) => r.teamId === props.focus) : allRows.value))
const awayCount = computed(() => rows.value.filter((r) => r.kind === 'away').length)
const leaveCount = computed(() => rows.value.length - awayCount.value)

// På plats per team. Gränsen kommer från frånvarovyerna som gäller i dag.
const present = computed(() =>
  presentByTeam(resources.value, allRows.value, teams.value)
    .filter((t) => !props.focus || t.id === props.focus)
    .map((t) => ({ ...t, level: presentLevel(t.present, minPresentFor(views.value, t.id, today.value)) })),
)
const affected = computed(() => present.value.filter((t) => t.present < t.total))
const allPresent = computed(() => present.value.filter((t) => t.present === t.total).map((t) => t.name))

// ---------- Flikarna: I dag och frånvaroperioderna (v1.42) ----------
const tabs = computed(() => (today.value ? periodTabs(views.value, today.value) : []))
// Fliken som var och en senast valde. I dag är förvald.
const tabPref = usePref('oversikt.franvaroflik', 'idag', (v) => v === 'idag' || Number.isInteger(v))
const tab = computed(() => tabs.value.find((t) => t.id === tabPref.value) ?? null)
const selectTab = (id) => (tabPref.value = id)
const peopleIn = (v) =>
  resources.value.filter((r) => (!v.teamIds.length || v.teamIds.includes(r.teamId)) && (!props.focus || r.teamId === props.focus))
const teamNames = (v) => (v.teamIds.length ? v.teamIds.map((id) => teams.value.find((t) => t.id === id)?.name).filter(Boolean).join(', ') : 'Alla team')
// Borta i dag räknas in i en pågående period: orange från i dag och bortdraget från På plats (v1.41).
function withAway(v) {
  const list = periodData[v.id]
  if (!list || !today.value || v.state !== 'pagar' || !dayAbsences.items.length) return list
  return [...awayAsAbsences(dayAbsences.items, today.value), ...list]
}
// Pågående: varningen om låg bemanning från i dag och framåt. Kommande: hur många som har planerat.
function pill(v) {
  const list = withAway(v)
  if (!list) return null
  const people = peopleIn(v)
  if (v.state === 'kommer') {
    const c = plannedCount(people, list, v.startDate, v.endDate)
    return { level: 'grey', text: `${c.planned} av ${c.total} har planerat` }
  }
  const from = today.value > v.startDate ? today.value : v.startDate
  const p = presence(people, list, from, v.endDate)
  const lows = Object.entries(p).map(([team, days]) => ({ team, ...lowest(days) })).filter((x) => x.day)
  if (!lows.length || !v.minPresent) return null
  const under = lows.filter((x) => x.present < v.minPresent)
  if (under.length > 1) return { level: 'no', text: `${under.length} team under ${v.minPresent}` }
  if (under.length === 1) {
    const name = teams.value.find((t) => String(t.id) === under[0].team)?.name
    return { level: 'no', text: `${name ?? 'Ett team'} under ${v.minPresent}` }
  }
  return null
}
const planned = computed(() =>
  tab.value?.state === 'kommer' ? plannedCount(peopleIn(tab.value), periodData[tab.value.id], tab.value.startDate, tab.value.endDate) : null,
)
const weeksLeft = (v) => Math.max(0, Math.ceil((new Date(v.startDate) - new Date(today.value)) / (7 * 86400000)))
const periodText = (v) => `${shortDate(v.startDate, true)} – ${shortDate(v.endDate, true)}`

// Lägga in och öppna frånvaro i kalendern.
const dialog = ref(null)
const replan = ref(null)
const canCreate = (r) => canEdit.value || r.id === store.me?.resourceId
function openAbsence(a) {
  if (!a.away) dialog.value = { absence: a }
}

// Skapa, ändra, arkivera och ta bort perioder (planerare och admin).
const edit = ref(null)
function newView() {
  const y = new Date().getFullYear() + (new Date().getMonth() >= 7 ? 1 : 0)
  edit.value = { id: null, name: `Sommarsemester ${y}`, startDate: `${y}-06-14`, endDate: `${y}-08-20`, teamIds: [], minPresent: 3, openByDefault: false }
}
function editView(v) {
  edit.value = { ...v, teamIds: [...v.teamIds], minPresent: v.minPresent ?? null }
}
async function saveView() {
  const v = edit.value
  try {
    const body = { ...v, minPresent: v.minPresent ? Number(v.minPresent) : null }
    const saved = v.id ? await api.put(`/api/absence-views/${v.id}`, body) : await api.post('/api/absence-views', body)
    toast(v.id ? 'Perioden är sparad.' : 'Perioden finns nu som flik i Frånvaro.', { type: 'success' })
    edit.value = null
    await load()
    if (saved?.id) selectTab(saved.id)
  } catch (e) {
    toastError(e)
  }
}
async function archive(v) {
  try {
    await api.put(`/api/absence-views/${v.id}`, { ...v, isArchived: true })
    toast(`${v.name} är arkiverad.`, { type: 'success' })
    selectTab('idag')
    load()
  } catch (e) {
    toastError(e)
  }
}
async function removeView(v) {
  if (!(await confirmDialog({ title: `Ta bort ${v.name}?`, message: 'Fliken försvinner. Frånvaron finns kvar.', confirmLabel: 'Ta bort', danger: true }))) return
  try {
    await api.del(`/api/absence-views/${v.id}`)
    selectTab('idag')
    load()
  } catch (e) {
    toastError(e)
  }
}
// Påminn dem som inte har lagt in någon frånvaro under en kommande period (en notis, inget mejl).
const reminding = ref(false)
async function remind(v) {
  reminding.value = true
  try {
    const res = await api.post(`/api/absence-views/${v.id}/remind`)
    toast(res.sent ? `Påminnelse skickad till ${res.sent} ${res.sent === 1 ? 'person' : 'personer'}.` : 'Alla som kan få en påminnelse har redan en.', {
      type: 'success',
    })
  } catch (e) {
    toastError(e)
  } finally {
    reminding.value = false
  }
}

const MAX = 12
const showAll = ref(false)
const shown = computed(() => (showAll.value ? rows.value : rows.value.slice(0, MAX)))

async function back(r) {
  try {
    await api.post(`/api/day-absences/${r.item.id}/back`)
    toast(`${r.name} är tillbaka`)
    load()
  } catch (e) {
    toastError(e)
  }
}
async function remove(r) {
  const ok = await confirmDialog({
    title: 'Ta bort anmälan?',
    message: `${r.name} visas inte längre som borta i dag.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/day-absences/${r.item.id}`)
    load()
    loadAbsenceInbox()
  } catch (e) {
    toastError(e)
  }
}
defineExpose({ load })
</script>

<template>
  <section class="card today" aria-labelledby="today-title">
    <header class="card-head">
      <Icon name="calendar" :size="16" />
      <h2 id="today-title">Frånvaro</h2>
      <span v-if="awayCount" class="badge away"><span class="dot away" aria-hidden="true" />{{ awayCount }} borta i dag</span>
      <span v-if="leaveCount" class="badge leave"><span class="dot leave" aria-hidden="true" />{{ leaveCount }} {{ leaveCount === 1 ? 'ledig' : 'lediga' }}</span>
      <span class="spacer" />
      <button v-if="canEdit" type="button" class="btn ghost sm" @click="newView"><Icon name="plus" :size="14" /> Ny period</button>
    </header>

    <!-- Flikarna: I dag och en per pågående eller kommande period. Utan perioder syns inga flikar. -->
    <div v-if="tabs.length" class="tabs" role="tablist" aria-label="Frånvaro">
      <button type="button" role="tab" class="tab" :aria-selected="!tab" @click="selectTab('idag')">I dag</button>
      <button
        v-for="v in tabs"
        :key="v.id"
        type="button"
        role="tab"
        class="tab"
        :class="{ up: v.state === 'kommer' }"
        :aria-selected="tab?.id === v.id"
        @click="selectTab(v.id)"
      >
        <span class="tn">{{ v.name }}</span>
        <span class="ts">{{ periodSub(v, today) }}</span>
        <span v-if="pill(v)" class="pill" :class="`pl-${pill(v).level}`">{{ pill(v).text }}</span>
      </button>
    </div>

    <!-- En period: pågående dag för dag, kommande per vecka. -->
    <div v-if="tab" class="period">
      <div class="ph">
        <span class="muted small">
          {{ periodText(tab) }} · {{ teamNames(tab) }}<template v-if="tab.minPresent"> · varnar under {{ tab.minPresent }} på plats</template>
          <template v-if="tab.state === 'kommer'"> · börjar om {{ weeksLeft(tab) }} {{ weeksLeft(tab) === 1 ? 'vecka' : 'veckor' }}</template>
        </span>
        <span class="spacer" />
        <template v-if="planned">
          <span class="small nowrap">{{ planned.planned }} av {{ planned.total }} har planerat</span>
          <span class="progress thin pl-bar" aria-hidden="true"><span class="fill" :style="{ width: `${planned.total ? (planned.planned / planned.total) * 100 : 0}%` }" /></span>
          <button v-if="canEdit && planned.planned < planned.total" type="button" class="btn ghost sm" :disabled="reminding" @click="remind(tab)">
            Påminn de som inte planerat
          </button>
        </template>
        <template v-if="canEdit">
          <button class="btn ghost icon sm" :aria-label="`Ändra ${tab.name}`" title="Ändra" @click="editView(tab)"><Icon name="edit" :size="14" /></button>
          <button class="btn ghost icon sm" :aria-label="`Arkivera ${tab.name}`" title="Arkivera" @click="archive(tab)"><Icon name="folder" :size="14" /></button>
          <button class="btn ghost icon sm" :aria-label="`Ta bort ${tab.name}`" title="Ta bort" @click="removeView(tab)"><Icon name="trash" :size="14" /></button>
        </template>
      </div>
      <div v-if="!periodData[tab.id]" class="skeleton" style="height: 120px" />
      <AbsenceCalendar
        v-else-if="tab.state === 'pagar'"
        :from="tab.startDate"
        :to="tab.endDate"
        :resources="peopleIn(tab)"
        :teams="teams"
        :absences="withAway(tab)"
        :min-present="tab.minPresent"
        :can-create="canCreate"
        @open="openAbsence"
        @create="(x) => (dialog = { resourceId: x.resourceId, start: x.day })"
      />
      <AbsenceWeeks
        v-else
        :from="tab.startDate"
        :to="tab.endDate"
        :resources="peopleIn(tab)"
        :teams="teams"
        :absences="periodData[tab.id]"
        :min-present="tab.minPresent"
      />
      <footer class="foot">
        <span class="legend small muted">
          <span><span class="dot leave" aria-hidden="true" />{{ tab.state === 'pagar' ? 'Ledig' : 'Godkänd' }}</span>
          <span><span class="dot wait" aria-hidden="true" />Väntar på godkännande</span>
          <span v-if="tab.state === 'pagar'"><span class="dot away" aria-hidden="true" />Borta i dag</span>
        </span>
      </footer>
    </div>

    <div v-else-if="!dayAbsences.loaded" class="card-body"><div class="skeleton" style="height: 40px" /></div>
    <p v-else-if="!rows.length" class="card-body muted empty">Alla är på plats i dag.</p>
    <template v-else>
      <div v-if="affected.length" class="present" role="list" aria-label="På plats per team">
        <span class="muted small">På plats:</span>
        <span v-for="t in affected" :key="t.id" role="listitem" class="badge" :class="`pl-${t.level}`">
          {{ focus ? '' : `${t.name} ` }}{{ t.present }} av {{ t.total }}
        </span>
      </div>

      <!-- Tabell på stora skärmar -->
      <div class="table-wrap wide">
        <table class="table">
          <thead>
            <tr>
              <th v-if="!focus">Team</th>
              <th>Namn</th>
              <th>Frånvaro</th>
              <th>Del av dagen</th>
              <th>Åter</th>
              <th>Meddelande till teamet</th>
              <th><span class="sr-only">Ändra</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in shown" :key="r.key">
              <td v-if="!focus" class="nowrap">{{ r.teamName }}</td>
              <td>
                <RouterLink v-if="r.slug" :to="`/person/${r.slug}`">{{ r.name }}</RouterLink>
                <span v-else>{{ r.name }}</span>
                <span v-if="r.reportedBy" class="faint xs by">anmäld av {{ r.reportedBy }}</span>
              </td>
              <td>
                <span class="badge" :class="r.kind"><span class="dot" :class="r.kind" aria-hidden="true" />{{ r.kind === 'away' ? 'Borta i dag' : 'Ledig' }}</span>
              </td>
              <td class="nowrap">{{ r.part }}</td>
              <td class="nowrap">{{ r.back }}</td>
              <td class="muted msg">{{ r.message }}</td>
              <td class="act nowrap">
                <template v-if="r.kind === 'away' && r.item.canEdit">
                  <button type="button" class="btn ghost sm" @click="back(r)">Tillbaka</button>
                  <button type="button" class="btn ghost icon sm" :aria-label="`Ta bort anmälan för ${r.name}`" title="Ta bort" @click="remove(r)">
                    <Icon name="trash" :size="14" />
                  </button>
                </template>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- Lista i mobilen -->
      <ul class="list narrow">
        <li v-for="r in shown" :key="r.key">
          <span class="dot" :class="r.kind" aria-hidden="true" />
          <div class="grow">
            <div>
              <RouterLink v-if="r.slug" :to="`/person/${r.slug}`" class="nm">{{ r.name }}</RouterLink>
              <span v-else class="nm">{{ r.name }}</span>
              <span v-if="!focus" class="faint small"> · {{ r.teamName }}</span>
            </div>
            <div class="muted small">
              {{ r.kind === 'away' ? 'Borta i dag' : 'Ledig' }} · {{ r.part.toLowerCase() }} · åter {{ r.back.toLowerCase() }}
            </div>
            <div v-if="r.message" class="small">{{ r.message }}</div>
          </div>
          <button v-if="r.kind === 'away' && r.item.canEdit" type="button" class="btn ghost sm" @click="back(r)">Tillbaka</button>
        </li>
      </ul>

      <footer class="foot">
        <span class="legend small muted">
          <span><span class="dot away" aria-hidden="true" />Borta i dag = anmält samma dag</span>
          <span><span class="dot leave" aria-hidden="true" />Ledig = planerad frånvaro</span>
        </span>
        <span class="spacer" />
        <button v-if="rows.length > MAX" type="button" class="btn ghost sm" @click="showAll = !showAll">
          {{ showAll ? 'Visa färre' : `Visa alla ${rows.length}` }}
        </button>
        <span v-if="allPresent.length && !focus" class="faint small">Alla på plats: {{ allPresent.join(', ') }}</span>
      </footer>
    </template>

    <AbsenceDialog
      v-if="dialog"
      :absence="dialog.absence ?? null"
      :resource-id="dialog.resourceId ?? null"
      :start="dialog.start ?? ''"
      :end="dialog.start ?? ''"
      @close="dialog = null"
      @saved="load"
      @replan="(a) => ((dialog = null), (replan = a))"
    />
    <ReplanDialog v-if="replan" :absence="replan" @close="replan = null" @saved="load" />

    <Modal v-if="edit" :title="edit.id ? 'Ändra period' : 'Ny period i Frånvaro'" width="560px" @close="edit = null">
      <div class="stack">
        <label class="field"><span>Namn</span><input v-model="edit.name" class="input" maxlength="80" placeholder="T.ex. Sommarsemester 2027" /></label>
        <div class="two">
          <label class="field"><span>Från</span><input v-model="edit.startDate" class="input" type="date" /></label>
          <label class="field"><span>Till</span><input v-model="edit.endDate" class="input" type="date" :min="edit.startDate" /></label>
        </div>
        <fieldset class="field teams">
          <legend>Team (inget valt = alla team)</legend>
          <label v-for="t in teams.filter((x) => x.isActive)" :key="t.id" class="checkbox small">
            <input v-model="edit.teamIds" type="checkbox" :value="t.id" /> {{ t.name }}
          </label>
        </fieldset>
        <label class="field">
          <span>Varna när färre än så här många i ett team är på plats</span>
          <input v-model.number="edit.minPresent" class="input num" type="number" min="0" max="99" placeholder="Ingen varning" />
        </label>
        <p class="muted small">
          Perioden blir en flik i rutan Frånvaro på Översikt. Innan den börjar visas den per vecka med hur många som har planerat, under
          perioden dag för dag. När den är slut försvinner fliken. Alla inloggade ser den, och kollegor ser bara att någon är ledig, inte typen.
        </p>
      </div>
      <template #footer>
        <button class="btn" @click="edit = null">Avbryt</button>
        <button class="btn primary" @click="saveView">{{ edit.id ? 'Spara' : 'Skapa period' }}</button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
.today {
  margin-bottom: var(--sp-4);
}
.empty {
  margin: 0;
}
.dot {
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  flex: none;
}
.dot.away {
  background: var(--away);
}
.dot.leave {
  background: var(--abs);
}
.badge.away {
  background: var(--away-soft);
  color: var(--away);
  gap: 5px;
}
.badge.leave {
  background: var(--abs-soft);
  color: var(--abs);
  gap: 5px;
}
.badge.pl-ok {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.badge.pl-low {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.badge.pl-no {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.present {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  padding: 0 var(--sp-4) var(--sp-2);
}
.by {
  display: block;
}
.msg {
  max-width: 320px;
}
.act {
  text-align: right;
  width: 1%;
}
.foot {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-4) var(--sp-3);
}
.legend {
  display: inline-flex;
  flex-wrap: wrap;
  gap: var(--sp-3);
}
.legend > span {
  display: inline-flex;
  align-items: center;
  gap: 5px;
}
.list {
  list-style: none;
  margin: 0;
  padding: 0 var(--sp-4);
}
.list li {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-2);
  padding: var(--sp-2) 0;
  border-top: 1px solid var(--border);
}
.list li:first-child {
  border-top: 0;
}
.list .dot {
  margin-top: 6px;
}
.list .nm {
  font-weight: 600;
}
.grow {
  flex: 1;
  min-width: 0;
}
.narrow {
  display: none;
}
/* Flikarna (v1.42). I mobilen blir de knappar som går att svepa. */
.tabs {
  display: flex;
  gap: 2px;
  border-bottom: 1px solid var(--border);
  padding: 0 var(--sp-3);
  overflow-x: auto;
  scrollbar-width: thin;
}
.tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: var(--sp-2) var(--sp-3);
  border: 0;
  border-bottom: 2px solid transparent;
  margin-bottom: -1px;
  background: transparent;
  font: inherit;
  font-size: var(--fs-base);
  color: var(--text-muted);
  cursor: pointer;
  white-space: nowrap;
}
.tab[aria-selected='true'] {
  color: var(--accent);
  border-bottom-color: var(--accent);
  font-weight: 600;
}
.tab.up:not([aria-selected='true']) .tn {
  color: var(--text-faint);
}
.tab:focus-visible {
  outline: 2px solid var(--focus);
  outline-offset: -2px;
}
.ts {
  font-size: var(--fs-xs);
  color: var(--text-faint);
  font-weight: 400;
}
.pill {
  font-size: var(--fs-xs);
  font-weight: 600;
  border-radius: 9px;
  padding: 0 6px;
}
.pl-grey {
  background: var(--surface-3);
  color: var(--text-muted);
}
.pill.pl-no {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.period {
  padding: var(--sp-3) var(--sp-4) 0;
}
.ph {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  margin-bottom: var(--sp-3);
}
.pl-bar {
  width: 120px;
}
.period .foot {
  padding-left: 0;
}
.dot.wait {
  background: var(--abs-stripe);
}
.two {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
.teams {
  border: 0;
  padding: 0;
  margin: 0;
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-2) var(--sp-4);
  flex-direction: row;
}
.teams legend {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 4px;
  width: 100%;
}
@media (max-width: 720px) {
  .today > .card-head {
    flex-wrap: wrap;
    row-gap: var(--sp-2);
  }
  .tabs {
    border-bottom: 0;
    gap: var(--sp-2);
    padding: var(--sp-2) var(--sp-3);
  }
  .tab {
    border: 1px solid var(--border-strong);
    border-radius: 16px;
    padding: 4px 12px;
    margin: 0;
    font-size: var(--fs-sm);
  }
  .tab[aria-selected='true'] {
    background: var(--accent);
    border-color: var(--accent);
    color: var(--on-accent);
  }
  .tab .ts {
    display: none;
  }
  .period {
    padding: var(--sp-2) var(--sp-3) 0;
  }
  .wide {
    display: none;
  }
  .narrow {
    display: block;
  }
}
</style>
