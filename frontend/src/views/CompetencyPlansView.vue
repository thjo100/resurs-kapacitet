<script setup>
// Kompetensplaner (v1.20) för utbildningssamordnare och admin: planerna i en planperiod och planperioderna.
// Översikten med uppföljning, Flera vill samma och sårbarheter kommer i v1.21.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, loadPlanning, toast, toastError } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { sanitizeHtml } from '../utils/richtext.js'
import { PLAN_STATUS } from '../utils/competency.js'
import { confirmDialog } from '../components/dialogs.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'
import RichEditor from '../components/RichEditor.vue'

const route = useRoute()
const router = useRouter()
const tab = computed(() => (route.query.flik === 'perioder' ? 'perioder' : 'planer'))
const setTab = (t) => router.replace({ query: { ...route.query, flik: t === 'planer' ? undefined : t } })

const data = ref(null)
const error = ref(null)
const statusFilter = ref('')
const teamFilter = ref('')
const query = ref('')

async function load() {
  error.value = null
  try {
    data.value = await api.get(`/api/competency/plans${route.query.period ? `?period=${route.query.period}` : ''}`)
  } catch (e) {
    error.value = e
  }
}
watch(() => route.query.period, load, { immediate: true })
if (!store.planning) loadPlanning().catch(() => {})

const period = computed(() => data.value?.period)
const plans = computed(() => data.value?.plans ?? [])
const counts = computed(() => {
  const c = { EjPaborjad: 0, Utkast: 0, Inlamnad: 0, Avstamd: 0 }
  for (const p of plans.value.filter((p) => p.inScope || p.planId)) c[p.status]++
  return c
})
const teams = computed(() => [...new Set(plans.value.map((p) => p.teamName).filter(Boolean))])
const shown = computed(() => {
  const q = query.value.trim().toLowerCase()
  return plans.value.filter(
    (p) =>
      (!statusFilter.value || p.status === statusFilter.value || (statusFilter.value === 'Andrad' && p.changedAfterReview)) &&
      (!teamFilter.value || p.teamName === teamFilter.value) &&
      (!q || p.name.toLowerCase().includes(q)),
  )
})
const daysLeft = computed(() => {
  if (!period.value) return null
  return Math.ceil((new Date(period.value.dueOn + 'T23:59:59') - new Date()) / 86400000)
})
const planLink = (p) => ({ path: `/person/${p.slug}/kompetensplan`, query: period.value ? { period: period.value.id } : {} })
const goPeriod = (id) => router.push({ query: { ...route.query, period: id } })

// ---------- Planperioder ----------
const editing = ref(null)
const form = reactive({})
const TYPES = [
  { value: 'Intern', label: 'Interna' },
  { value: 'Konsult', label: 'Konsulter' },
  { value: 'Praktikant', label: 'Praktikanter' },
]
function openPeriod(p = null) {
  const year = new Date().getFullYear() + (new Date().getMonth() >= 9 ? 1 : 0)
  Object.assign(form, {
    name: p?.name ?? `Kompetensplan ${year}`,
    opensOn: p?.opensOn ?? `${year}-01-11`,
    dueOn: p?.dueOn ?? `${year}-01-31`,
    recommendedMoves: p?.recommendedMoves ?? 3,
    defaultFollowUpOn: p?.defaultFollowUpOn ?? `${year}-06-01`,
    resourceTypes: p?.resourceTypes ?? ['Intern'],
    teamIds: p?.teamIds ?? [],
    instructionsHtml: p?.instructionsHtml ?? '',
  })
  editing.value = p ?? { id: null }
}
async function savePeriod() {
  const body = { ...form, instructionsHtml: sanitizeHtml(form.instructionsHtml) ?? '' }
  try {
    if (editing.value.id) await api.put(`/api/competency/periods/${editing.value.id}`, body)
    else await api.post('/api/competency/periods', body)
    toast(editing.value.id ? 'Planperioden är sparad.' : 'Planperioden är skapad.')
    editing.value = null
    await load()
  } catch (e) {
    toastError(e)
  }
}
async function setClosed(p, closed) {
  const ok = await confirmDialog({
    title: closed ? `Stäng ${p.name}?` : `Öppna ${p.name} igen?`,
    message: closed ? 'Planerna går att läsa och exportera men inte ändra.' : 'Planerna går att ändra igen.',
    confirmLabel: closed ? 'Stäng' : 'Öppna',
  })
  if (!ok) return
  try {
    await api.put(`/api/competency/periods/${p.id}`, { ...p, closed })
    await load()
  } catch (e) {
    toastError(e)
  }
}
async function removePeriod(p) {
  const ok = await confirmDialog({
    title: `Ta bort ${p.name}?`,
    message: 'Planerna i planperioden tas bort, med rader, önskemål och uppföljning. Det går inte att ångra.',
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/competency/periods/${p.id}`)
    await load()
  } catch (e) {
    toastError(e)
  }
}
const toggleIn = (list, v) => (list.includes(v) ? list.filter((x) => x !== v) : [...list, v])
const allTeams = computed(() => (store.planning?.teams ?? []).filter((t) => t.isActive !== false))
</script>

<template>
  <div class="page">
    <header class="page-head">
      <div>
        <h1>Kompetensplaner</h1>
        <p class="sub">Planerna i planperioden och planperioderna. Bara för utbildningssamordnare och admin.</p>
      </div>
      <div class="segmented" role="group" aria-label="Visa">
        <button :aria-pressed="tab === 'planer'" @click="setTab('planer')">Planer</button>
        <button :aria-pressed="tab === 'perioder'" @click="setTab('perioder')">Planperioder</button>
      </div>
    </header>

    <div v-if="error" class="card empty"><p>{{ error.message }}</p></div>
    <div v-else-if="!data" class="card empty"><p class="muted">Laddar…</p></div>

    <!-- Planerna -->
    <template v-else-if="tab === 'planer'">
      <div v-if="!period" class="card empty">
        <h3>Ingen planperiod än</h3>
        <p class="muted">Skapa en planperiod, t.ex. Kompetensplan {{ new Date().getFullYear() + 1 }}, så kan alla fylla i sin plan.</p>
        <button class="btn primary" @click="(setTab('perioder'), openPeriod())"><Icon name="plus" :size="16" /> Ny planperiod</button>
      </div>
      <template v-else>
        <section class="card summary">
          <div class="sum-head">
            <label class="field inline">
              <span>Planperiod</span>
              <select class="input sm" :value="period.id" @change="goPeriod($event.target.value)">
                <option v-for="p in data.periods" :key="p.id" :value="p.id">{{ p.name }}{{ p.closedAt ? ' (stängd)' : p.isOpen ? '' : ' (inte öppen än)' }}</option>
              </select>
            </label>
            <span class="muted small">
              {{ fmtDate(period.opensOn) }} – {{ fmtDate(period.dueOn) }}
              <template v-if="!period.closedAt && daysLeft >= 0"> · {{ daysLeft }} dagar kvar till sista dag</template>
              <template v-if="period.closedAt"> · stängd</template>
            </span>
          </div>
          <div class="counts">
            <button
              v-for="k in ['EjPaborjad', 'Utkast', 'Inlamnad', 'Avstamd']"
              :key="k"
              class="count"
              :aria-pressed="statusFilter === k"
              @click="statusFilter = statusFilter === k ? '' : k"
            >
              <b>{{ counts[k] }}</b><span>{{ PLAN_STATUS[k] }}</span>
            </button>
          </div>
        </section>

        <div class="filters">
          <input v-model="query" class="input sm" placeholder="Sök person" aria-label="Sök person" />
          <select v-model="teamFilter" class="input sm" aria-label="Team">
            <option value="">Alla team</option>
            <option v-for="t in teams" :key="t" :value="t">{{ t }}</option>
          </select>
          <select v-model="statusFilter" class="input sm" aria-label="Status">
            <option value="">Alla statusar</option>
            <option v-for="(label, k) in PLAN_STATUS" :key="k" :value="k">{{ label }}</option>
            <option value="Andrad">Ändrad efter avstämningen</option>
          </select>
        </div>

        <section class="card">
          <div class="table-wrap">
            <table class="tbl">
              <thead>
                <tr>
                  <th>Person</th>
                  <th>Team</th>
                  <th>Status</th>
                  <th class="num">Ifyllda</th>
                  <th class="num">Förflyttningar</th>
                  <th>Nästa uppföljning</th>
                  <th>Inlämnad</th>
                  <th>Avstämd</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="p in shown" :key="p.resourceId">
                  <td>
                    <RouterLink :to="planLink(p)">{{ p.name }}</RouterLink>
                    <span v-if="!p.hasAccount" class="chip" title="Personen har inget konto. Du kan fylla i planen åt personen, t.ex. under avstämningen.">inget konto</span>
                    <span v-if="!p.inScope" class="chip" title="Ingår inte i planperioden, men har en plan">utanför</span>
                  </td>
                  <td>{{ p.teamName ?? '–' }}</td>
                  <td>
                    <span class="badge plan-status" :class="`s-${p.status}`">{{ PLAN_STATUS[p.status] }}</span>
                    <span v-if="p.changedAfterReview" class="badge changed">Ändrad efter avstämningen</span>
                  </td>
                  <td class="num">{{ p.planId ? `${p.filled} av ${p.total}` : '–' }}</td>
                  <td class="num" :class="{ warn: p.moves > period.recommendedMoves }">{{ p.planId ? p.moves : '–' }}</td>
                  <td>{{ p.nextFollowUp ? fmtDate(p.nextFollowUp) : '–' }}</td>
                  <td>{{ p.submittedAt ? fmtDate(p.submittedAt) : '–' }}</td>
                  <td>{{ p.reviewedAt ? fmtDate(p.reviewedAt) : '–' }}</td>
                </tr>
                <tr v-if="!shown.length">
                  <td colspan="8" class="muted">Inga planer matchar.</td>
                </tr>
              </tbody>
            </table>
          </div>
        </section>
      </template>
    </template>

    <!-- Planperioderna -->
    <template v-else>
      <div class="bar">
        <button class="btn primary" @click="openPeriod()"><Icon name="plus" :size="16" /> Ny planperiod</button>
        <span class="muted small">Innevarande och förra planperioden behålls. Äldre kan tas bort.</span>
      </div>
      <section class="card">
        <p v-if="!data.periods.length" class="card-body muted">Inga planperioder än.</p>
        <ul v-else class="periods">
          <li v-for="p in data.periods" :key="p.id" class="period">
            <div class="p-main">
              <b>{{ p.name }}</b>
              <span class="badge" :class="p.closedAt ? 'st-Klar' : p.isOpen ? 'st-Pagaende' : 'st-Planerad'">
                {{ p.closedAt ? 'Stängd' : p.isOpen ? 'Öppen' : 'Öppnar ' + fmtDate(p.opensOn) }}
              </span>
              <span class="muted small">
                {{ fmtDate(p.opensOn) }} – {{ fmtDate(p.dueOn) }} · rekommenderat 1–{{ p.recommendedMoves }} förflyttningar
                <template v-if="p.defaultFollowUpOn"> · uppföljning {{ fmtDate(p.defaultFollowUpOn) }}</template>
              </span>
            </div>
            <div class="p-actions">
              <button class="btn sm" @click="openPeriod(p)"><Icon name="edit" :size="14" /> Ändra</button>
              <button class="btn sm ghost" @click="setClosed(p, !p.closedAt)">{{ p.closedAt ? 'Öppna igen' : 'Stäng' }}</button>
              <button class="btn ghost icon sm danger" :aria-label="`Ta bort ${p.name}`" @click="removePeriod(p)"><Icon name="trash" :size="14" /></button>
            </div>
          </li>
        </ul>
      </section>
    </template>

    <Modal v-if="editing" :title="editing.id ? `Ändra ${editing.name}` : 'Ny planperiod'" width="640px" @close="editing = null">
      <form class="form-grid" @submit.prevent="savePeriod">
        <label class="field full">
          <span>Namn</span>
          <input v-model="form.name" class="input" maxlength="80" required />
        </label>
        <label class="field">
          <span>Öppnar</span>
          <input v-model="form.opensOn" type="date" class="input" required />
        </label>
        <label class="field">
          <span>Sista dag</span>
          <input v-model="form.dueOn" type="date" class="input" required />
        </label>
        <label class="field">
          <span>Rekommenderat antal förflyttningar (högst)</span>
          <input v-model.number="form.recommendedMoves" type="number" min="1" max="20" class="input" />
        </label>
        <label class="field">
          <span>Uppföljning (förslag)</span>
          <input v-model="form.defaultFollowUpOn" type="date" class="input" />
        </label>
        <fieldset class="field full">
          <span>Vilka ingår</span>
          <div class="checks">
            <label v-for="t in TYPES" :key="t.value" class="checkbox">
              <input type="checkbox" :checked="form.resourceTypes.includes(t.value)" @change="form.resourceTypes = toggleIn(form.resourceTypes, t.value)" />
              {{ t.label }}
            </label>
          </div>
          <div v-if="allTeams.length" class="checks">
            <label v-for="t in allTeams" :key="t.id" class="checkbox">
              <input type="checkbox" :checked="form.teamIds.includes(t.id)" @change="form.teamIds = toggleIn(form.teamIds, t.id)" />
              {{ t.name }}
            </label>
          </div>
          <small class="muted">Alla aktiva resurser av de valda typerna. Inget team valt = alla team.</small>
        </fieldset>
        <div class="field full">
          <span>Instruktion</span>
          <RichEditor v-model="form.instructionsHtml" label="Instruktion" placeholder="T.ex. texten i mejlet: få, balanserade och möjliga att nå." />
        </div>
        <div class="full actions">
          <button type="button" class="btn ghost" @click="editing = null">Avbryt</button>
          <button class="btn primary">{{ editing.id ? 'Spara' : 'Skapa' }}</button>
        </div>
      </form>
    </Modal>
  </div>
</template>

<style scoped>
.summary {
  padding: var(--sp-3) var(--sp-4);
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  margin-bottom: var(--sp-3);
}
.sum-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-3);
}
.field.inline {
  flex-direction: row;
  align-items: center;
  gap: 8px;
}
.input.sm {
  height: 30px;
  width: auto;
}
.counts {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-2);
}
.count {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  min-width: 110px;
  padding: 8px 12px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
  color: var(--text);
  font: inherit;
  cursor: pointer;
}
.count b {
  font-size: var(--fs-xl);
}
.count span {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.count[aria-pressed='true'] {
  border-color: var(--accent);
  background: var(--accent-soft);
}
.filters,
.bar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  margin-bottom: var(--sp-3);
}
.table-wrap {
  overflow-x: auto;
}
.tbl {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--fs-table);
}
.tbl th,
.tbl td {
  text-align: left;
  padding: 8px 12px;
  border-bottom: 1px solid var(--border);
  white-space: nowrap;
}
.tbl th {
  font-size: var(--fs-sm);
  color: var(--text-muted);
  background: var(--surface-2);
}
.tbl .num {
  text-align: right;
}
.tbl td .chip {
  margin-left: 6px;
}
.warn {
  color: var(--warning);
  font-weight: 600;
}
.plan-status {
  background: var(--surface-3);
}
.plan-status.s-EjPaborjad {
  background: var(--surface-2);
  color: var(--text-muted);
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
  margin-left: 6px;
  background: var(--mark-bg);
  color: var(--warning);
}
.periods {
  list-style: none;
  margin: 0;
  padding: 0;
}
.period {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-3);
  padding: var(--sp-3) var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.p-main {
  flex: 1;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.p-actions {
  display: flex;
  gap: 6px;
}
fieldset.field {
  border: 0;
  padding: 0;
  margin: 0;
}
.checks {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 16px;
}
.actions {
  display: flex;
  justify-content: flex-end;
  gap: var(--sp-2);
}
</style>
