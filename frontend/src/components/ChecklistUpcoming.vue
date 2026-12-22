<script setup>
// Börjar och slutar på Översikt (v1.39): öppna checklistor och datum de närmaste 60 dagarna. Planerare och admin ser alla,
// chefen sina medarbetare och teamledaren sitt team (Slutar först när det är berättat). Servern väljer raderna.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { todayIso } from '../utils/lifecycle.js'
import { KINDS, day } from '../utils/checklists.js'
import ChecklistStartDialog from './ChecklistStartDialog.vue'

const MAX = 6
const rows = ref([])
const all = ref(false)
const start = ref(null)
const today = todayIso()
const shown = computed(() => (all.value ? rows.value : rows.value.slice(0, MAX)))
async function load() {
  try {
    rows.value = await api.get('/api/checklists/upcoming')
  } catch {
    rows.value = []
  }
}
onMounted(load)
defineExpose({ load })
</script>

<template>
  <section v-if="rows.length" class="card upcoming" aria-labelledby="upcoming-title">
    <header class="card-head">
      <h2 id="upcoming-title">Börjar och slutar</h2>
      <span class="muted small">närmaste 60 dagarna</span>
      <span class="spacer" />
      <button v-if="rows.length > MAX" type="button" class="btn ghost sm" @click="all = !all">{{ all ? 'Visa färre' : `Visa alla (${rows.length})` }}</button>
    </header>
    <div class="table-wrap">
      <table class="table">
        <thead>
          <tr><th><span class="sr-only">Typ</span></th><th>Person</th><th class="hide-sm">Team</th><th>Datum</th><th class="hide-sm">Klart</th><th><span class="sr-only">Läge</span></th></tr>
        </thead>
        <tbody>
          <tr v-for="r in shown" :key="`${r.kind}-${r.resourceId}`">
            <td class="kind"><span class="badge" :class="`ck-${r.kind}`">{{ KINDS[r.kind] }}</span></td>
            <td><RouterLink :to="`/person/${r.slug}${r.checklistId ? '#checklista' : ''}`">{{ r.name }}</RouterLink></td>
            <td class="hide-sm">{{ r.teamName ?? '–' }}</td>
            <td class="nowrap">{{ day(r.date, today) }}</td>
            <td class="hide-sm">
              <div v-if="r.checklistId" class="row"><div class="progress done bar" aria-hidden="true"><div class="fill" :style="{ width: `${r.total ? (r.done / r.total) * 100 : 0}%` }" /></div><span class="muted small nowrap">{{ r.done }} av {{ r.total }}</span></div>
              <span v-else class="faint small">Ingen checklista</span>
            </td>
            <td class="state small">
              <button v-if="r.canStart" class="btn sm" type="button" @click="start = r">Starta checklista</button>
              <template v-else>
                <span v-if="!r.announced" class="warning-text">Inte berättat för teamet</span>
                <span v-if="r.overdue" class="danger-text">{{ r.overdue }} {{ r.overdue === 1 ? 'försenad' : 'försenade' }}</span>
                <span v-if="r.handovers" class="muted">{{ r.handovers }} att lämna över</span>
              </template>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
    <ChecklistStartDialog v-if="start" :kinds="[start.kind]" :resource-id="start.resourceId" @close="start = null" @started="load" />
  </section>
</template>

<style scoped>
.upcoming {
  margin-bottom: var(--sp-4);
}
.kind {
  width: 1%;
}
.bar {
  width: 120px;
}
.state {
  text-align: right;
}
.state span {
  display: block;
}
</style>
