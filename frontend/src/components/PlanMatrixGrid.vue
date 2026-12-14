<script setup>
// Matrisen (v1.21): personer × nyckelkompetenser som värmekarta. Cellen visar Nu och en pil mot Mål och är färgad
// efter Nu. Filter på team och kompetenstyp. Längst ned: antal på nivå 4 eller mer och förväntad nivå.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { PLAN_STATUS, STRONG, matrixCellText, priorityInfo } from '../utils/competency.js'
import Icon from './Icon.vue'

const props = defineProps({
  periodId: { type: Number, default: null },
  teams: { type: Array, default: () => [] },
})

const isDemo = import.meta.env.VITE_DEMO === 'true'
const team = ref('')
const type = ref('')
const data = ref(null)
const error = ref(null)

async function load() {
  error.value = null
  const q = new URLSearchParams()
  if (props.periodId) q.set('period', props.periodId)
  if (team.value) q.set('team', team.value)
  try {
    data.value = await api.get(`/api/competency/matrix?${q}`)
  } catch (e) {
    error.value = e
  }
}
watch([() => props.periodId, team], load, { immediate: true })

const types = computed(() => [...new Set((data.value?.columns ?? []).map((c) => c.competencyType).filter(Boolean))])
const columns = computed(() => (data.value?.columns ?? []).filter((c) => !type.value || c.competencyType === type.value))
const rows = computed(() => data.value?.rows ?? [])
const trees = computed(() => new Set(columns.value.map((c) => c.treeId)).size)
const xlsxUrl = computed(() => {
  const q = new URLSearchParams()
  if (props.periodId) q.set('period', props.periodId)
  if (team.value) q.set('team', team.value)
  return `/api/competency/matrix.xlsx?${q}`
})
const cellTitle = (r, c) => {
  const cell = r.cells[c.nodeId]
  if (!cell) return `${r.name}: ${c.title} – inte ifyllt`
  return `${r.name}: ${c.title} – Nu ${cell.current ?? '–'}, Mål ${cell.target ?? '–'}`
}
const up = (cell) => cell && cell.current != null && cell.target != null && cell.target !== cell.current
</script>

<template>
  <section class="card">
    <header class="card-head wrap">
      <Icon name="grid" :size="16" />
      <h3>Matris</h3>
      <span class="spacer" />
      <select v-model="team" class="input sm" aria-label="Team">
        <option value="">Alla team</option>
        <option v-for="t in teams" :key="t.id" :value="t.id">{{ t.name }}</option>
      </select>
      <select v-if="types.length > 1" v-model="type" class="input sm" aria-label="Kompetenstyp">
        <option value="">Alla kompetenstyper</option>
        <option v-for="t in types" :key="t" :value="t">{{ t }}</option>
      </select>
      <a v-if="!isDemo" class="btn sm" :href="xlsxUrl" download><Icon name="download" :size="14" /> Exportera till Excel</a>
    </header>
    <p v-if="error" class="card-body danger-text">{{ error.message }}</p>
    <p v-else-if="!data" class="card-body muted">Laddar…</p>
    <p v-else-if="!columns.length" class="card-body muted">Det finns inga nyckelkompetenser i trädet än.</p>
    <div v-else class="wrap-x">
      <table class="matrix">
        <thead>
          <tr>
            <th class="sticky">Person</th>
            <th v-for="c in columns" :key="c.nodeId" class="mcol" :title="`${c.tree} › ${c.title}`">
              <span class="col-title">{{ c.title }}</span>
              <span v-if="trees > 1" class="xs faint">{{ c.tree }}</span>
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="r in rows" :key="r.resourceId">
            <th class="sticky person" scope="row">
              <RouterLink :to="{ path: `/person/${r.slug}/kompetensplan`, query: periodId ? { period: periodId } : {} }">{{ r.name }}</RouterLink>
              <span class="xs faint">{{ r.teamName ?? 'Utan team' }} · {{ PLAN_STATUS[r.status] }}</span>
            </th>
            <td
              v-for="c in columns"
              :key="c.nodeId"
              class="cell"
              :class="r.cells[c.nodeId]?.current != null ? `lv${r.cells[c.nodeId].current}` : 'none'"
              :title="cellTitle(r, c)"
            >
              {{ matrixCellText(r.cells[c.nodeId]) }}<span v-if="up(r.cells[c.nodeId])" class="sr-only"> (vill ändra)</span>
            </td>
          </tr>
          <tr v-if="!rows.length">
            <td :colspan="columns.length + 1" class="muted">Inga personer i urvalet.</td>
          </tr>
        </tbody>
        <tfoot>
          <tr>
            <th class="sticky" scope="row">Nivå {{ STRONG }} eller mer</th>
            <td v-for="c in columns" :key="c.nodeId" class="num" :class="{ weak: c.atLeast4 <= 1 && ['Hog', 'Medel'].includes(c.priority) }">
              {{ c.atLeast4 }}
            </td>
          </tr>
          <tr>
            <th class="sticky" scope="row">Förväntad nivå</th>
            <td v-for="c in columns" :key="c.nodeId" class="num">
              {{ c.expectedLevel ?? '–' }}
              <span v-if="priorityInfo(c.priority)" class="xs faint">{{ priorityInfo(c.priority).label }}</span>
            </td>
          </tr>
          <tr>
            <th class="sticky" scope="row">Svar</th>
            <td v-for="c in columns" :key="c.nodeId" class="num muted">{{ c.answers }}</td>
          </tr>
        </tfoot>
      </table>
    </div>
    <p class="card-body xs muted legend">
      <span class="sw lv0" /> 0 <span class="sw lv1" /> 1 <span class="sw lv2" /> 2 <span class="sw lv3" /> 3 <span class="sw lv4" /> 4
      <span class="sw lv5" /> 5 · Cellen visar Nu → Mål och är färgad efter Nu. Bara för utbildningssamordnare och admin.
    </p>
  </section>
</template>

<style scoped>
.card-head.wrap {
  flex-wrap: wrap;
}
.input.sm {
  height: 30px;
  width: auto;
}
.wrap-x {
  overflow-x: auto;
}
.matrix {
  border-collapse: separate;
  border-spacing: 0;
  font-size: var(--fs-table);
  min-width: 100%;
}
.matrix th,
.matrix td {
  border-bottom: 1px solid var(--border);
  padding: 6px 8px;
}
.matrix thead th {
  background: var(--surface-2);
  font-size: var(--fs-sm);
  color: var(--text-muted);
  text-align: center;
  vertical-align: bottom;
}
.mcol {
  min-width: 84px;
  max-width: 120px;
}
.col-title {
  display: block;
  white-space: normal;
  line-height: 1.2;
}
.sticky {
  position: sticky;
  left: 0;
  z-index: 1;
  background: var(--surface);
  text-align: left;
  min-width: 170px;
}
thead .sticky {
  background: var(--surface-2);
}
.person {
  font-weight: 500;
}
.person .xs {
  display: block;
  font-weight: 400;
}
.cell {
  text-align: center;
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  border-left: 1px solid var(--surface);
}
.lv0 {
  background: var(--surface-2);
}
.lv1 {
  background: color-mix(in srgb, var(--accent) 12%, var(--surface));
}
.lv2 {
  background: color-mix(in srgb, var(--accent) 24%, var(--surface));
}
.lv3 {
  background: color-mix(in srgb, var(--accent) 40%, var(--surface));
}
.lv4 {
  background: color-mix(in srgb, var(--accent) 62%, var(--surface));
  color: var(--on-accent);
}
.lv5 {
  background: var(--accent);
  color: var(--on-accent);
}
.none {
  color: var(--text-faint);
}
tfoot th,
tfoot td {
  background: var(--surface-2);
  font-size: var(--fs-sm);
}
tfoot td {
  text-align: center;
}
tfoot .xs {
  display: block;
}
.weak {
  color: var(--danger);
  font-weight: 700;
}
.legend {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
}
.sw {
  display: inline-block;
  width: 14px;
  height: 14px;
  border-radius: 3px;
  margin-left: 6px;
}
</style>
