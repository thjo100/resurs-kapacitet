<script setup>
// Planera om under frånvaron (v1.32): per uppdrag och månad, flytta timmarna till en annan månad eller till en kollega
// med ledig tid. Förslaget är kollegan i teamet med mest ledig tid, som Fördela efter ledig tid på Planering.
import { computed, ref } from 'vue'
import { api } from '../api.js'
import { loadPlanning, store, toast, toastError } from '../store.js'
import { MONTH_NAMES } from '../utils/calc.js'
import Modal from './Modal.vue'

const props = defineProps({ absence: { type: Object, required: true } })
const emit = defineEmits(['close', 'saved'])

const data = ref(null) // planeringen för frånvarons år
const rows = ref([])
const busy = ref(false)
const year = Number(props.absence.startDate.slice(0, 4))
const months = computed(() => {
  const set = new Set()
  for (let d = props.absence.startDate; d <= props.absence.endDate; ) {
    const [y, m] = d.split('-').map(Number)
    if (y === year) set.add(m)
    d = m === 12 ? `${y + 1}-01-01` : `${y}-${String(m + 1).padStart(2, '0')}-01`
  }
  return [...set]
})

const fmt = (n) => Math.round(n).toLocaleString('sv-SE')
const sum = (a) => a.reduce((x, y) => x + y, 0)

function allocated(resourceId, m) {
  return sum((data.value?.allocations ?? []).filter((a) => a.resourceId === resourceId).map((a) => a.hours[m - 1]))
}
function capacity(resourceId, m) {
  return data.value?.resources.find((r) => r.id === resourceId)?.capacity[m - 1] ?? 0
}
const me = computed(() => data.value?.resources.find((r) => r.id === props.absence.resourceId))
const colleagues = computed(() =>
  (data.value?.resources ?? []).filter((r) => r.isActive && r.id !== props.absence.resourceId),
)
function free(resourceId, m) {
  return capacity(resourceId, m) - allocated(resourceId, m) - sum(rows.value.filter((x) => x.action === 'person' && x.to === resourceId && x.month === m).map((x) => x.hours))
}
function suggestion(m) {
  const team = me.value?.teamId
  return [...colleagues.value].sort((a, b) => (b.teamId === team) - (a.teamId === team) || free(b.id, m) - free(a.id, m))[0]
}

async function load() {
  try {
    data.value = await api.get(`/api/planning?year=${year}`)
    const assignments = new Map(data.value.assignments.map((a) => [a.id, a]))
    rows.value = data.value.allocations
      .filter((a) => a.resourceId === props.absence.resourceId)
      .flatMap((a) =>
        months.value
          .filter((m) => a.hours[m - 1] > 0)
          .map((m) => ({
            allocationId: a.id,
            name: assignments.get(a.assignmentId)?.name ?? 'Uppdrag',
            month: m,
            current: a.hours[m - 1],
            action: 'keep',
            to: null,
            toMonth: m === 12 ? 12 : m + 1,
            hours: a.hours[m - 1],
          })),
      )
  } catch (e) {
    toastError(e)
    emit('close')
  }
}
load()

function setAction(row, action) {
  row.action = action
  if (action === 'person') row.to = suggestion(row.month)?.id ?? null
}

const after = computed(() =>
  months.value.map((m) => {
    const out = sum(rows.value.filter((r) => r.month === m && r.action !== 'keep').map((r) => r.hours))
    const into = sum(rows.value.filter((r) => r.action === 'month' && r.toMonth === m).map((r) => r.hours))
    return { m, allocated: allocated(props.absence.resourceId, m) - out + into, capacity: capacity(props.absence.resourceId, m) }
  }),
)
const moves = computed(() =>
  rows.value
    .filter((r) => r.action !== 'keep' && r.hours > 0 && (r.action === 'month' || r.to))
    .map((r) => ({
      allocationId: r.allocationId,
      year,
      month: r.month,
      hours: Math.min(r.hours, r.current),
      toResourceId: r.action === 'person' ? r.to : null,
      toYear: year,
      toMonth: r.action === 'month' ? r.toMonth : r.month,
    })),
)

async function save() {
  busy.value = true
  try {
    const res = await api.post(`/api/absences/${props.absence.id}/replan`, { moves: moves.value })
    toast(`${res.moved} h är omplanerade.`, { type: 'success' })
    loadPlanning(store.year, { silent: true })
    emit('saved')
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="`Planera om under ${absence.resourceName}s frånvaro`" :subtitle="absence.period" width="860px" @close="emit('close')">
    <div class="stack">
      <p v-if="!data" class="muted">Laddar planeringen…</p>
      <p v-else-if="!rows.length" class="muted">{{ absence.resourceName }} har inga timmar de månader frånvaron berör.</p>
      <div v-else class="table-wrap">
        <table class="table">
          <thead>
            <tr><th>Uppdrag</th><th>Månad</th><th class="num">Planerat</th><th>Gör så här</th><th>Till</th><th class="num">Timmar</th></tr>
          </thead>
          <tbody>
            <tr v-for="r in rows" :key="`${r.allocationId}-${r.month}`">
              <td>{{ r.name }}</td>
              <td>{{ MONTH_NAMES[r.month - 1] }}</td>
              <td class="num">{{ r.current }} h</td>
              <td>
                <select class="input sm" :value="r.action" :aria-label="`Gör så här med ${r.name}`" @change="setAction(r, $event.target.value)">
                  <option value="keep">Behåll</option>
                  <option value="person">Flytta till kollega</option>
                  <option value="month">Flytta till annan månad</option>
                </select>
              </td>
              <td>
                <select v-if="r.action === 'person'" v-model.number="r.to" class="input sm" aria-label="Kollega">
                  <option v-for="c in colleagues" :key="c.id" :value="c.id">{{ c.name }} · {{ fmt(free(c.id, r.month)) }} h ledigt</option>
                </select>
                <select v-else-if="r.action === 'month'" v-model.number="r.toMonth" class="input sm" aria-label="Månad">
                  <option v-for="(n, i) in MONTH_NAMES" :key="n" :value="i + 1" :disabled="i + 1 === r.month">
                    {{ n }} · {{ fmt(capacity(absence.resourceId, i + 1) - allocated(absence.resourceId, i + 1)) }} h ledigt
                  </option>
                </select>
                <span v-else class="faint">–</span>
              </td>
              <td class="num">
                <input v-model.number="r.hours" class="input sm num" type="number" min="0" :max="r.current" :disabled="r.action === 'keep'" aria-label="Timmar" />
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <div v-if="rows.length" class="kpis">
        <div v-for="x in after" :key="x.m" class="kpi">
          <span class="muted small">{{ absence.resourceName }} {{ MONTH_NAMES[x.m - 1].toLowerCase() }} efter</span>
          <b :class="x.allocated > x.capacity ? 'danger-text' : 'success-text'">{{ fmt(x.allocated) }} av {{ fmt(x.capacity) }} h</b>
        </div>
      </div>
      <p class="notice small">Timmarna flyttas inom samma uppdrag. Allt skrivs i ändringsloggen och går att ändra på Planering.</p>
    </div>
    <template #footer>
      <button class="btn" @click="emit('close')">Avbryt</button>
      <button class="btn primary" :disabled="busy || !moves.length" @click="save">Spara omplaneringen</button>
    </template>
  </Modal>
</template>

<style scoped>
.input.sm {
  height: 30px;
  min-width: 120px;
}
td .input.num {
  width: 80px;
  min-width: 0;
}
.kpis {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-2);
}
.kpi {
  flex: 1;
  min-width: 180px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  padding: var(--sp-2) var(--sp-3);
  display: flex;
  flex-direction: column;
}
.kpi b {
  font-size: var(--fs-lg);
}
</style>
