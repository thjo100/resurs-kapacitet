<script setup>
// Frånvaro i dag på Översikt (v1.41): vilka som saknas i dag, i en tabell med kolumnen Team. Borta i dag (anmält samma
// dag) är orange och Ledig (planerad frånvaro) lila. Ingen typ och ingen orsak visas. I mobilen blir tabellen en lista.
// Se docs/plan-franvaro-idag.md.
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { api } from '../api.js'
import { loadAbsenceInbox, store, toast, toastError } from '../store.js'
import { dayAbsences, loadDayAbsences } from '../dayAbsences.js'
import { activeViews, minPresentFor, presentByTeam, presentLevel, todayRows } from '../utils/absenceToday.js'
import { confirmDialog } from './dialogs.js'
import Icon from './Icon.vue'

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
const todayViews = computed(() => (today.value ? activeViews(views.value, today.value) : []))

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
      <h2 id="today-title">Frånvaro i dag</h2>
      <span v-if="awayCount" class="badge away"><span class="dot away" aria-hidden="true" />{{ awayCount }} borta i dag</span>
      <span v-if="leaveCount" class="badge leave"><span class="dot leave" aria-hidden="true" />{{ leaveCount }} {{ leaveCount === 1 ? 'ledig' : 'lediga' }}</span>
      <span class="spacer" />
      <span v-if="todayViews.length" class="muted small also">
        Gäller också
        <template v-for="(v, i) in todayViews" :key="v.id"><a :href="`#franvarovy-${v.id}`">{{ v.name }}</a><template v-if="i < todayViews.length - 1">, </template></template>
      </span>
    </header>

    <div v-if="!dayAbsences.loaded" class="card-body"><div class="skeleton" style="height: 40px" /></div>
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
@media (max-width: 720px) {
  .also {
    display: none;
  }
  .wide {
    display: none;
  }
  .narrow {
    display: block;
  }
}
</style>
