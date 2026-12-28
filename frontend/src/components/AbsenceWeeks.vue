<script setup>
// Kommande frånvaroperiod per vecka (v1.42), t.ex. Sommarsemester: vem som har planerat ledigt vilka veckor och hur
// få som som lägst är på plats under veckan. Används i rutan Frånvaro på Översikt innan perioden har börjat.
import { computed } from 'vue'
import { store } from '../store.js'
import { presence } from '../utils/absence.js'
import { weekCell, weeksOf } from '../utils/absenceToday.js'

const props = defineProps({
  from: { type: String, required: true },
  to: { type: String, required: true },
  resources: { type: Array, default: () => [] },
  teams: { type: Array, default: () => [] },
  absences: { type: Array, default: () => [] },
  minPresent: { type: Number, default: null },
})

const weeks = computed(() => (store.workdaysVersion, weeksOf(props.from, props.to)))
const groups = computed(() => {
  const order = [...props.teams.map((t) => t.id), 0]
  const by = new Map()
  for (const r of props.resources) {
    const t = r.teamId ?? 0
    if (!by.has(t)) by.set(t, [])
    by.get(t).push(r)
  }
  return [...by.entries()]
    .sort((a, b) => order.indexOf(a[0]) - order.indexOf(b[0]))
    .map(([id, people]) => ({
      id,
      team: props.teams.find((t) => t.id === id) ?? { name: 'Utan team', color: 'var(--text-faint)' },
      people: [...people].sort((a, b) => a.name.localeCompare(b.name, 'sv')),
    }))
})
const pres = computed(() => (store.workdaysVersion, presence(props.resources, props.absences, props.from, props.to)))
// Lägst antal på plats en arbetsdag under veckan.
function lowestIn(teamId, w) {
  const p = pres.value[teamId] ?? {}
  const vals = w.days.map((d) => p[d]?.present).filter((x) => x != null)
  return vals.length ? Math.min(...vals) : null
}
function level(n) {
  if (n == null || !props.minPresent) return 'n'
  if (n < props.minPresent) return 'r'
  if (n === props.minPresent) return 'y'
  return 'g'
}
</script>

<template>
  <div class="wk-wrap">
    <table class="wk">
      <thead>
        <tr>
          <th class="nm" />
          <th v-for="w in weeks" :key="w.start">{{ w.label }}</th>
        </tr>
      </thead>
      <tbody v-for="g in groups" :key="g.id">
        <tr v-if="groups.length > 1" class="team">
          <th class="nm" :colspan="weeks.length + 1"><span class="sw" :style="{ background: g.team.color }" />{{ g.team.name }}</th>
        </tr>
        <tr v-for="r in g.people" :key="r.id">
          <th class="nm" scope="row">
            <RouterLink v-if="r.slug" :to="`/person/${r.slug}`">{{ r.name }}</RouterLink>
            <span v-else>{{ r.name }}</span>
          </th>
          <td v-for="w in weeks" :key="w.start" :class="weekCell(absences, r.id, w)">
            <span v-if="weekCell(absences, r.id, w)" class="sr-only">{{ weekCell(absences, r.id, w) === 'ok' ? 'Ledig' : 'Väntar' }}</span>
          </td>
        </tr>
        <tr class="pres">
          <th class="nm" scope="row">På plats (lägst)</th>
          <td v-for="w in weeks" :key="w.start" :class="`lv-${level(lowestIn(g.id, w))}`">{{ lowestIn(g.id, w) ?? '–' }}</td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<style scoped>
.wk-wrap {
  overflow-x: auto;
}
.wk {
  border-collapse: collapse;
  width: 100%;
  font-size: var(--fs-sm);
}
.wk th,
.wk td {
  border: 1px solid var(--border);
  padding: 4px 6px;
  text-align: center;
  min-width: 44px;
  height: 28px;
}
.wk thead th {
  background: var(--surface-2);
  color: var(--text-muted);
  font-weight: 600;
}
.wk .nm {
  text-align: left;
  min-width: 160px;
  font-weight: 500;
  white-space: nowrap;
}
.wk tr.team th {
  background: var(--surface-2);
  font-weight: 650;
}
.sw {
  display: inline-block;
  width: 10px;
  height: 10px;
  border-radius: 3px;
  margin-right: 6px;
  vertical-align: -1px;
}
.wk td.ok {
  background: var(--abs);
}
.wk td.wait {
  background: repeating-linear-gradient(135deg, var(--abs-soft) 0 5px, var(--abs-stripe) 5px 10px);
}
.pres th,
.pres td {
  font-weight: 700;
}
.lv-r {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.lv-y {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.lv-g {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
</style>
