<script setup>
// Kompetensplaner (v1.20) för utbildningssamordnare och admin: planerna i en planperiod och planperioderna.
// Från v1.21 också översikten: Att följa upp, Flera vill samma, Sårbarheter, Matris och Hinder (?flik=).
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, loadPlanning, toast, toastError } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { sanitizeHtml } from '../utils/richtext.js'
import { PLAN_STATUS, priorityInfo, vulnerabilityText } from '../utils/competency.js'
import { confirmDialog } from '../components/dialogs.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'
import RichEditor from '../components/RichEditor.vue'
import PlanFollowUpList from '../components/PlanFollowUpList.vue'
import PlanCandidates from '../components/PlanCandidates.vue'
import PlanMatrixGrid from '../components/PlanMatrixGrid.vue'

const route = useRoute()
const router = useRouter()
const TABS = ['planer', 'uppfolj', 'flera', 'sarbar', 'matris', 'hinder', 'perioder']
const tab = computed(() => (TABS.includes(route.query.flik) ? route.query.flik : 'planer'))
const setTab = (t) => router.replace({ query: { ...route.query, flik: t === 'planer' ? undefined : t } })

const data = ref(null)
const error = ref(null)
const statusFilter = ref('')
const teamFilter = ref('')
const query = ref('')

const overview = ref(null)
async function load() {
  error.value = null
  const q = route.query.period ? `?period=${route.query.period}` : ''
  try {
    const [plansData, ov] = await Promise.all([api.get(`/api/competency/plans${q}`), api.get(`/api/competency/overview${q}`)])
    data.value = plansData
    overview.value = ov
  } catch (e) {
    error.value = e
  }
}
async function reloadOverview() {
  try {
    overview.value = await api.get(`/api/competency/overview${route.query.period ? `?period=${route.query.period}` : ''}`)
  } catch (e) {
    toastError(e)
  }
}
const tabCount = computed(() => ({
  uppfolj: overview.value?.followUps.length ?? 0,
  flera: overview.value?.candidates.length ?? 0,
  sarbar: overview.value?.vulnerabilities.length ?? 0,
  hinder: overview.value?.hindrances.reduce((s, h) => s + h.count, 0) ?? 0,
}))
const TAB_LABELS = {
  planer: 'Planperioden',
  uppfolj: 'Att följa upp',
  flera: 'Flera vill samma',
  sarbar: 'Sårbarheter',
  matris: 'Matris',
  hinder: 'Hinder',
  perioder: 'Planperioder',
}
const matrixTeams = computed(() => (store.planning?.teams ?? []).filter((t) => t.isActive !== false))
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
        <p class="sub">Planerna, uppföljningen och vad planerna säger tillsammans. Bara för utbildningssamordnare och admin.</p>
      </div>
    </header>
    <nav class="tabs" aria-label="Visa">
      <button v-for="t in TABS" :key="t" type="button" class="tab" :aria-pressed="tab === t" @click="setTab(t)">
        {{ TAB_LABELS[t] }}
        <span v-if="tabCount[t]" class="tab-count" :class="{ alert: t === 'uppfolj' && overview?.overdue }">{{ tabCount[t] }}</span>
      </button>
    </nav>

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
          <table v-if="overview?.status?.teams.length > 1" class="team-status">
            <thead>
              <tr>
                <th>Team</th>
                <th v-for="k in ['notStarted', 'draft', 'submitted', 'reviewed']" :key="k" class="num">
                  {{ { notStarted: 'Ej påbörjad', draft: 'Utkast', submitted: 'Inlämnad', reviewed: 'Avstämd' }[k] }}
                </th>
                <th class="bar-col"><span class="sr-only">Andel inlämnade</span></th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="t in overview.status.teams" :key="t.teamId ?? 0">
                <td>
                  <button type="button" class="link-btn" @click="teamFilter = teamFilter === t.name ? '' : t.name">{{ t.name }}</button>
                </td>
                <td class="num">{{ t.notStarted }}</td>
                <td class="num">{{ t.draft }}</td>
                <td class="num">{{ t.submitted }}</td>
                <td class="num">{{ t.reviewed }}</td>
                <td class="bar-col">
                  <div class="progress thin" :title="`${t.submitted + t.reviewed} av ${t.total} inlämnade`">
                    <div class="fill" :style="{ width: (t.total ? ((t.submitted + t.reviewed) / t.total) * 100 : 0) + '%' }" />
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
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
                    <span v-if="p.reopened" class="badge reopened" title="Planen var inlämnad och har öppnats igen">Öppnad igen</span>
                    <span v-if="p.newRows" class="badge is-new" :title="`${p.newRows} ${p.newRows === 1 ? 'ny nyckelkompetens' : 'nya nyckelkompetenser'} sedan planen lämnades in`">
                      <Icon name="sparkles" :size="12" /> {{ p.newRows }} {{ p.newRows === 1 ? 'ny' : 'nya' }}
                    </span>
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

    <!-- Översikten (v1.21) -->
    <template v-else-if="tab !== 'perioder' && !overview?.period">
      <div class="card empty">
        <h3>Ingen planperiod än</h3>
        <p class="muted">Översikten fylls i när planerna i en planperiod börjar fyllas i.</p>
      </div>
    </template>
    <PlanFollowUpList
      v-else-if="tab === 'uppfolj'"
      :items="overview.followUps"
      :window-days="overview.windowDays"
      :period-id="overview.period.id"
      @changed="reloadOverview"
    />
    <PlanCandidates
      v-else-if="tab === 'flera'"
      :candidates="overview.candidates"
      :other-roles="overview.otherRoles"
      :threshold="overview.threshold"
      @changed="reloadOverview"
    />
    <section v-else-if="tab === 'sarbar'" class="card">
      <header class="card-head">
        <Icon name="alert" :size="16" />
        <h3>Sårbarheter</h3>
        <span class="spacer" />
        <span class="muted small">Prioritet Hög eller Medel där högst en person har nivå 4 eller mer</span>
      </header>
      <p v-if="!overview.vulnerabilities.length" class="card-body success-text">✓ Inga sårbarheter i planerna.</p>
      <ul v-else class="simple">
        <li v-for="v in overview.vulnerabilities" :key="v.nodeId">
          <div>
            <RouterLink :to="`/kompetensmatris?omrade=${v.nodeId}`" class="strong">{{ v.title }}</RouterLink>
            <span class="badge prio" :class="`p-${v.priority}`">{{ priorityInfo(v.priority)?.label }}</span>
            <span class="xs faint"> · {{ v.answers }} {{ v.answers === 1 ? 'svar' : 'svar' }}</span>
          </div>
          <div :class="v.now.length === 0 || v.leaving.length ? 'danger-text' : ''">{{ vulnerabilityText(v) }}</div>
          <div class="xs muted">
            Nu: {{ v.now.map((p) => `${p.name} ${p.current}`).join(', ') || 'ingen' }} · Efter förflyttningarna:
            {{ v.after.map((p) => `${p.name} ${p.target ?? p.current}`).join(', ') || 'ingen' }}
          </div>
        </li>
      </ul>
    </section>
    <PlanMatrixGrid v-else-if="tab === 'matris'" :period-id="overview.period.id" :teams="matrixTeams" />
    <section v-else-if="tab === 'hinder'" class="card">
      <header class="card-head">
        <Icon name="info" :size="16" />
        <h3>Hinder</h3>
        <span class="spacer" />
        <span class="muted small">Vad hindrade? från förflyttningarna</span>
      </header>
      <p v-if="!overview.hindrances.length" class="card-body muted">Ingen har angett något hinder.</p>
      <ul v-else class="simple">
        <li v-for="h in overview.hindrances" :key="h.kind">
          <div class="hind-head">
            <b>{{ h.label }}</b>
            <span class="chip">{{ h.count }}</span>
            <div class="progress thin grow"><div class="fill" :style="{ width: (h.count / Math.max(...overview.hindrances.map((x) => x.count))) * 100 + '%' }" /></div>
          </div>
          <ul class="hind-items">
            <li v-for="(i, n) in h.items" :key="n" class="small">
              <RouterLink :to="`/person/${i.slug}/kompetensplan`">{{ i.name }}</RouterLink> · {{ i.title }}
              <span v-if="i.text" class="muted">: {{ i.text }}</span>
            </li>
          </ul>
        </li>
      </ul>
    </section>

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
.tabs {
  display: flex;
  gap: 2px;
  overflow-x: auto;
  margin-bottom: var(--sp-3);
  border-bottom: 1px solid var(--border);
}
.tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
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
.tab-count {
  min-width: 20px;
  padding: 0 6px;
  border-radius: 10px;
  background: var(--surface-3);
  color: var(--text);
  font-size: var(--fs-xs);
  text-align: center;
}
.tab-count.alert {
  background: var(--danger);
  color: var(--on-accent);
}
.team-status {
  border-collapse: collapse;
  font-size: var(--fs-table);
  width: 100%;
  max-width: 720px;
}
.team-status th,
.team-status td {
  padding: 4px 8px;
  border-bottom: 1px solid var(--border);
  text-align: left;
}
.team-status th {
  font-size: var(--fs-sm);
  color: var(--text-muted);
  font-weight: 500;
}
.team-status .num {
  text-align: right;
}
.bar-col {
  width: 30%;
}
.link-btn {
  border: 0;
  background: none;
  padding: 0;
  color: var(--accent);
  font: inherit;
  cursor: pointer;
}
.simple {
  list-style: none;
  margin: 0;
  padding: 0;
}
.simple > li {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: var(--sp-3) var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.badge.prio {
  margin-left: 6px;
}
.hind-head {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.hind-head .grow {
  flex: 1;
  max-width: 240px;
}
.hind-items {
  margin: 0;
  padding-left: 18px;
}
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
.badge.reopened {
  margin-left: 6px;
  background: var(--surface-3);
  color: var(--text-muted);
}
.badge.is-new {
  margin-left: 6px;
  display: inline-flex;
  align-items: center;
  gap: 3px;
  background: var(--new-bg);
  color: var(--new-fg);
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
