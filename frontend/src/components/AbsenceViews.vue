<script setup>
// Frånvarovyer på Översikt (v1.32): planerare och admin skapar en vy med namn i fritext (Julledigt 2026,
// Sommarsemester 2027), period och team. Vyn visar vilka som är lediga dag för dag och hur många som är på plats.
// Varje användare fäller ihop eller öppnar vyerna själv.
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { canEdit, store, toast, toastError, usePref } from '../store.js'
import { lowest, presence, shortDate } from '../utils/absence.js'
import { awayAsAbsences } from '../utils/absenceToday.js'
import { dayAbsences, loadDayAbsences } from '../dayAbsences.js'
import { confirmDialog } from './dialogs.js'
import AbsenceCalendar from './AbsenceCalendar.vue'
import AbsenceDialog from './AbsenceDialog.vue'
import ReplanDialog from './ReplanDialog.vue'
import Expander from './Expander.vue'
import Icon from './Icon.vue'
import Modal from './Modal.vue'

const views = ref([])
const data = reactive({}) // vyns id → frånvaron
const openPref = usePref('franvaro.vyer', {}, (v) => v && typeof v === 'object' && !Array.isArray(v))
const dialog = ref(null)
const replan = ref(null)
const edit = ref(null) // formuläret för ny eller ändrad vy

const resources = computed(() => (store.planning?.resources ?? []).filter((r) => r.isActive))
const teams = computed(() => store.planning?.teams ?? [])

async function load() {
  try {
    views.value = await api.get('/api/absence-views')
    await Promise.all(views.value.map(loadData))
  } catch {
    views.value = []
  }
}
async function loadData(v) {
  try {
    data[v.id] = await api.get(`/api/absences?from=${v.startDate}&to=${v.endDate}`)
  } catch {
    data[v.id] = []
  }
}
watch(() => store.me?.id, (id) => id && load(), { immediate: true })

// Borta i dag (v1.41) räknas in i vyerna som gäller i dag: orange i kalendern och bortdraget från På plats.
watch(() => store.me?.id, (id) => id && !dayAbsences.loaded && loadDayAbsences(), { immediate: true })
function withAway(v) {
  const list = data[v.id]
  const today = dayAbsences.today
  if (!list || !today || today < v.startDate || today > v.endDate || !dayAbsences.items.length) return list
  // Borta i dag först, så att den gäller före planerad frånvaro samma dag (absenceOn tar den första).
  return [...awayAsAbsences(dayAbsences.items, today), ...list]
}
function openAbsence(a) {
  if (!a.away) dialog.value = { absence: a }
}

const isOpen = (v) => openPref.value[v.id] ?? v.openByDefault
function toggle(v) {
  openPref.value = { ...openPref.value, [v.id]: !isOpen(v) }
}
const peopleIn = (v) => resources.value.filter((r) => !v.teamIds.length || v.teamIds.includes(r.teamId))
const teamNames = (v) => (v.teamIds.length ? v.teamIds.map((id) => teams.value.find((t) => t.id === id)?.name).filter(Boolean).join(', ') : 'Alla team')

// Varningen i rubriken: lägsta antal på plats i något team, eller antal team under gränsen.
function warning(v) {
  const list = withAway(v)
  if (!list) return null
  const p = presence(peopleIn(v), list, v.startDate, v.endDate)
  const lows = Object.entries(p).map(([team, days]) => ({ team, ...lowest(days) })).filter((x) => x.day)
  if (!lows.length) return null
  if (v.minPresent) {
    const under = lows.filter((x) => x.present < v.minPresent)
    if (under.length > 1) return { level: 'no', text: `${under.length} team under ${v.minPresent} på plats` }
    if (under.length === 1) {
      const name = teams.value.find((t) => String(t.id) === under[0].team)?.name
      return { level: 'no', text: `${name ? `${name}: ` : ''}lägst ${under[0].present} på plats ${shortDate(under[0].day)}` }
    }
  }
  const min = lows.reduce((a, b) => (b.present < a.present ? b : a))
  return { level: 'ok', text: `Lägst ${min.present} på plats ${shortDate(min.day)}` }
}

const period = (v) => `${shortDate(v.startDate, true)} – ${shortDate(v.endDate, true)}`

function newView() {
  const y = new Date().getFullYear() + (new Date().getMonth() >= 7 ? 1 : 0)
  edit.value = { id: null, name: `Sommarsemester ${y}`, startDate: `${y}-06-14`, endDate: `${y}-08-20`, teamIds: [], minPresent: 3, openByDefault: true }
}
function editView(v) {
  edit.value = { ...v, teamIds: [...v.teamIds], minPresent: v.minPresent ?? null }
}
async function saveView() {
  const v = edit.value
  try {
    const body = { ...v, minPresent: v.minPresent ? Number(v.minPresent) : null }
    if (v.id) await api.put(`/api/absence-views/${v.id}`, body)
    else await api.post('/api/absence-views', body)
    toast(v.id ? 'Vyn är sparad.' : 'Vyn finns nu på Översikt.', { type: 'success' })
    edit.value = null
    load()
  } catch (e) {
    toastError(e)
  }
}
async function archive(v) {
  try {
    await api.put(`/api/absence-views/${v.id}`, { ...v, isArchived: true })
    toast(`${v.name} är arkiverad.`, { type: 'success' })
    load()
  } catch (e) {
    toastError(e)
  }
}
async function removeView(v) {
  if (!(await confirmDialog({ title: `Ta bort ${v.name}?`, message: 'Vyn försvinner från Översikt. Frånvaron finns kvar.', confirmLabel: 'Ta bort', danger: true }))) return
  try {
    await api.del(`/api/absence-views/${v.id}`)
    load()
  } catch (e) {
    toastError(e)
  }
}
const canCreate = (r) => canEdit.value || r.id === store.me?.resourceId
defineExpose({ newView })
</script>

<template>
  <div v-if="views.length || canEdit" class="abs-views">
    <div v-if="canEdit && !views.length" class="row">
      <button class="btn sm" @click="newView"><Icon name="plus" :size="14" /> Ny frånvarovy</button>
      <span class="muted small">T.ex. Julledigt eller Sommarsemester: vilka som är lediga dag för dag, och hur många som är på plats.</span>
    </div>
    <section v-for="v in views" :id="`franvarovy-${v.id}`" :key="v.id" class="card view">
      <header class="vh">
        <button type="button" class="toggle" :aria-expanded="isOpen(v)" @click="toggle(v)">
          <Icon :name="isOpen(v) ? 'chevron-down' : 'chevron-right'" :size="16" />
          <h2>{{ v.name }}</h2>
        </button>
        <span class="muted small">{{ period(v) }} · {{ teamNames(v) }}</span>
        <span class="spacer" />
        <span v-if="warning(v)" class="badge" :class="warning(v).level === 'no' ? 'abs-no' : 'abs-ok'">{{ warning(v).text }}</span>
        <template v-if="canEdit">
          <button class="btn ghost icon sm" :aria-label="`Ändra ${v.name}`" title="Ändra" @click="editView(v)"><Icon name="edit" :size="14" /></button>
          <button class="btn ghost icon sm" :aria-label="`Arkivera ${v.name}`" title="Arkivera" @click="archive(v)"><Icon name="folder" :size="14" /></button>
          <button class="btn ghost icon sm" :aria-label="`Ta bort ${v.name}`" title="Ta bort" @click="removeView(v)"><Icon name="trash" :size="14" /></button>
        </template>
      </header>
      <Expander :open="isOpen(v)">
        <div class="vb">
          <AbsenceCalendar
            v-if="data[v.id]"
            :from="v.startDate"
            :to="v.endDate"
            :resources="peopleIn(v)"
            :teams="teams"
            :absences="withAway(v)"
            :min-present="v.minPresent"
            :can-create="canCreate"
            @open="openAbsence"
            @create="(x) => (dialog = { resourceId: x.resourceId, start: x.day })"
          />
        </div>
      </Expander>
    </section>
    <div v-if="canEdit && views.length" class="row">
      <button class="btn ghost sm" @click="newView"><Icon name="plus" :size="14" /> Ny frånvarovy</button>
    </div>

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

    <Modal v-if="edit" :title="edit.id ? 'Ändra frånvarovy' : 'Ny frånvarovy på Översikt'" width="560px" @close="edit = null">
      <div class="stack">
        <label class="field"><span>Namn</span><input v-model="edit.name" class="input" maxlength="80" placeholder="T.ex. Julledigt 2026" /></label>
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
        <label class="checkbox"><input v-model="edit.openByDefault" type="checkbox" /> Öppen från början</label>
        <p class="muted small">Alla inloggade ser vyn. Kollegor ser bara att någon är ledig, inte typen.</p>
      </div>
      <template #footer>
        <button class="btn" @click="edit = null">Avbryt</button>
        <button class="btn primary" @click="saveView">{{ edit.id ? 'Spara' : 'Skapa vy' }}</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.abs-views {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.vh {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-3) var(--sp-4);
  flex-wrap: wrap;
}
.toggle {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  border: 0;
  background: transparent;
  padding: 0;
  font: inherit;
  color: inherit;
  cursor: pointer;
}
.toggle h2 {
  font-size: var(--fs-lg);
  margin: 0;
}
.vb {
  padding: 0 var(--sp-3) var(--sp-3);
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
</style>
