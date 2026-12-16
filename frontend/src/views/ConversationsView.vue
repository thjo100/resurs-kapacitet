<script setup>
// Medarbetarsamtal (v1.28): Mina samtal för alla, Mina medarbetare för funktionschefen och Perioder för funktionschef
// och admin. Admin ser bara antal (beslut 13a). Se docs/plan-medarbetarsamtal.md.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, hasRole, toast, toastError } from '../store.js'
import { fmtDate, fmtDateTime } from '../utils/format.js'
import { confirmDialog } from '../components/dialogs.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'

const route = useRoute()
const router = useRouter()
const isManager = computed(() => hasRole('Funktionschef'))
const isAdmin = computed(() => store.me?.role === 'Admin')
const canPeriods = computed(() => isManager.value || isAdmin.value)

const TABS = computed(() => [
  'mina',
  ...(isManager.value ? ['medarbetare'] : []),
  ...(canPeriods.value ? ['perioder'] : []),
])
const LABELS = { mina: 'Mina samtal', medarbetare: 'Mina medarbetare', perioder: 'Samtalsperioder' }
const tab = computed(() => {
  const t = route.query.flik
  if (TABS.value.includes(t)) return t
  return isManager.value ? 'medarbetare' : 'mina'
})
const setTab = (t) => router.replace({ query: { ...route.query, flik: t } })

const mine = ref(null)
const team = ref(null)
const periods = ref([])
const templates = ref([])
const error = ref(null)

async function load() {
  error.value = null
  try {
    const period = route.query.period ? `?period=${route.query.period}` : ''
    const [m, t, p] = await Promise.all([
      api.get('/api/conversations/mine'),
      isManager.value ? api.get(`/api/conversations/team${period}`) : null,
      canPeriods.value ? api.get('/api/conversation-periods') : [],
    ])
    mine.value = m
    team.value = t
    periods.value = p ?? []
  } catch (e) {
    error.value = e
  }
}
watch(() => [route.query.period, store.me?.id], load, { immediate: true })

const asEmployee = computed(() => (mine.value ?? []).filter((c) => c.myRole === 'Medarbetare'))
const asManager = computed(() => (mine.value ?? []).filter((c) => c.myRole === 'Chef'))
const goPeriod = (id) => router.replace({ query: { ...route.query, period: id } })

// ---------- Starta samtal ----------
const selected = ref([])
const startable = computed(() =>
  (team.value?.members ?? []).filter((m) => m.hasAccount && !m.conversationId && !m.otherManagerConversation),
)
async function start(ids) {
  if (!team.value?.period) return
  try {
    const res = await api.post('/api/conversations/team/start', { periodId: team.value.period.id, resourceIds: ids })
    toast(res.created === 1 ? 'Ett samtal är startat.' : `${res.created} samtal är startade.`)
    selected.value = []
    await load()
  } catch (e) {
    toastError(e)
  }
}

// ---------- Perioder ----------
const editing = ref(null)
const form = reactive({})
async function openPeriod(p = null) {
  if (!templates.value.length) {
    try {
      templates.value = await api.get('/api/conversation-templates')
    } catch (e) {
      toastError(e)
      return
    }
  }
  const year = new Date().getFullYear() + (new Date().getMonth() >= 9 ? 1 : 0)
  Object.assign(form, {
    name: p?.name ?? `Medarbetarsamtal ${year}`,
    year: p?.year ?? year,
    opensOn: p?.opensOn ?? `${year}-01-11`,
    closesOn: p?.closesOn ?? `${year}-03-31`,
    followUpOn: p?.followUpOn ?? `${year}-09-30`,
    templateId: p?.templateId ?? templates.value[templates.value.length - 1]?.id,
  })
  editing.value = p ?? { id: null }
}
async function savePeriod() {
  try {
    const body = { ...form, followUpOn: form.followUpOn || null }
    if (editing.value.id) await api.put(`/api/conversation-periods/${editing.value.id}`, body)
    else await api.post('/api/conversation-periods', body)
    toast(editing.value.id ? 'Perioden är sparad.' : 'Perioden är skapad.')
    editing.value = null
    await load()
  } catch (e) {
    toastError(e)
  }
}
async function prune(p) {
  const ok = await confirmDialog({
    title: `Gallra ${p.name}?`,
    message: `${p.conversations} samtal tas bort, med svar, överenskommelser, historik och logg. Det går inte att ångra. Innevarande och förra perioden behålls alltid.`,
    confirmLabel: 'Gallra',
    danger: true,
  })
  if (!ok) return
  try {
    const res = await api.del(`/api/conversation-periods/${p.id}`)
    toast(`${res.removed} samtal är gallrade.`)
    await load()
  } catch (e) {
    toastError(e)
  }
}
const statusClass = (s) => `st-${s}`
</script>

<template>
  <div class="page">
    <header class="page-head">
      <div>
        <h1>Medarbetarsamtal</h1>
        <p class="sub">
          Förberedelse, samtal och överenskommelser. Bara du och din chef ser ert samtal.
          <RouterLink to="/medarbetarsamtal/sa-skyddas">Så skyddas samtalen</RouterLink>
        </p>
      </div>
    </header>

    <nav v-if="TABS.length > 1" class="tabs" aria-label="Visa">
      <button v-for="t in TABS" :key="t" type="button" class="tab" :aria-pressed="tab === t" @click="setTab(t)">
        {{ LABELS[t] }}
        <span v-if="t === 'medarbetare' && team?.members.some((m) => m.pendingMyApproval)" class="tab-count alert">!</span>
      </button>
    </nav>

    <div v-if="error" class="card empty"><p>{{ error.message }}</p></div>
    <div v-else-if="!mine" class="card empty"><p class="muted">Laddar…</p></div>

    <!-- Mina samtal -->
    <template v-else-if="tab === 'mina'">
      <section class="card">
        <header class="card-head"><h2>Mina samtal</h2></header>
        <div v-if="!asEmployee.length" class="card-body empty">
          <p class="muted">Du har inget medarbetarsamtal än. Din chef startar samtalet när perioden öppnar.</p>
        </div>
        <ul v-else class="list">
          <li v-for="c in asEmployee" :key="c.id">
            <RouterLink :to="`/medarbetarsamtal/${c.id}`" class="row-link">
              <span class="name">{{ c.periodName }}</span>
              <span class="muted small">med {{ c.otherName }}</span>
              <span class="spacer" />
              <span v-if="c.pendingManagerApproval" class="badge warn">Ny chef väntar på ditt svar</span>
              <span v-if="c.scheduledAt" class="muted small"><Icon name="calendar" :size="14" /> {{ fmtDateTime(c.scheduledAt) }}</span>
              <span class="badge" :class="statusClass(c.status)">{{ c.statusLabel }}</span>
            </RouterLink>
          </li>
        </ul>
      </section>
      <section v-if="asManager.length && !isManager" class="card">
        <header class="card-head"><h2>Samtal där du är chef</h2></header>
        <ul class="list">
          <li v-for="c in asManager" :key="c.id">
            <RouterLink :to="`/medarbetarsamtal/${c.id}`" class="row-link">
              <span class="name">{{ c.resourceName }}</span>
              <span class="muted small">{{ c.periodName }}</span>
              <span class="spacer" />
              <span class="badge" :class="statusClass(c.status)">{{ c.statusLabel }}</span>
            </RouterLink>
          </li>
        </ul>
      </section>
    </template>

    <!-- Mina medarbetare -->
    <template v-else-if="tab === 'medarbetare'">
      <div v-if="!team?.period" class="card empty">
        <h3>Ingen samtalsperiod än</h3>
        <p class="muted">Skapa en period, t.ex. Medarbetarsamtal {{ new Date().getFullYear() + 1 }}, så kan du starta samtalen.</p>
        <button class="btn primary" @click="(setTab('perioder'), openPeriod())"><Icon name="plus" :size="16" /> Ny period</button>
      </div>
      <template v-else>
        <section class="card summary">
          <div class="sum-head">
            <label class="field inline">
              <span>Period</span>
              <select class="input sm" :value="team.period.id" @change="goPeriod($event.target.value)">
                <option v-for="p in team.periods" :key="p.id" :value="p.id">{{ p.name }}</option>
              </select>
            </label>
            <span class="muted small">{{ fmtDate(team.period.opensOn) }} – {{ fmtDate(team.period.closesOn) }}</span>
            <span class="spacer" />
            <button v-if="selected.length" class="btn primary" @click="start(selected)">
              <Icon name="plus" :size="16" /> Starta {{ selected.length }} samtal
            </button>
            <button v-else-if="startable.length" class="btn" @click="start(startable.map((m) => m.resourceId))">
              <Icon name="plus" :size="16" /> Starta för alla ({{ startable.length }})
            </button>
          </div>
        </section>

        <section class="card">
          <header class="card-head">
            <h2>Mina medarbetare</h2>
            <span class="hint">{{ team.members.length }} personer · {{ team.sharedCount }} har delat sin förberedelse</span>
          </header>
          <div v-if="!team.members.length" class="card-body empty">
            <p class="muted">Ingen har dig som chef än. Planerare och admin sätter chefen på personsidan (Redigera person).</p>
          </div>
          <table v-else class="tbl">
            <thead>
              <tr>
                <th class="chk"><span class="sr-only">Välj</span></th>
                <th>Namn</th>
                <th>Team</th>
                <th>Kompetensplan</th>
                <th class="num">Beläggning i år</th>
                <th>Samtal</th>
                <th>Signaler</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="m in team.members" :key="m.resourceId">
                <td class="chk">
                  <input
                    v-if="m.hasAccount && !m.conversationId && !m.otherManagerConversation"
                    v-model="selected"
                    type="checkbox"
                    :value="m.resourceId"
                    :aria-label="`Välj ${m.name}`"
                  />
                </td>
                <td><RouterLink :to="`/person/${m.slug}`">{{ m.name }}</RouterLink></td>
                <td class="muted">{{ m.team ?? '–' }}</td>
                <td>
                  {{ m.planStatus ?? '–' }}<span v-if="m.wishes" class="muted small"> · {{ m.wishes }} önskemål</span>
                </td>
                <td class="num">{{ m.occupancy != null ? `${m.occupancy} %` : '–' }}</td>
                <td>
                  <RouterLink v-if="m.conversationId" :to="`/medarbetarsamtal/${m.conversationId}`" class="badge">
                    {{ m.conversationStatus }}
                  </RouterLink>
                  <span v-else-if="m.otherManagerConversation" class="muted small">Annan chef har samtalet</span>
                  <button v-else-if="m.hasAccount" class="btn sm" @click="start([m.resourceId])">Starta</button>
                  <span v-else class="muted small">–</span>
                  <span v-if="m.scheduledAt" class="muted small"> · {{ fmtDateTime(m.scheduledAt) }}</span>
                  <span v-if="m.pendingMyApproval" class="badge warn">Väntar på medarbetarens godkännande</span>
                </td>
                <td>
                  <ul v-if="m.signals.length" class="signals">
                    <li v-for="s in m.signals" :key="s"><Icon name="info" :size="14" /> {{ s }}</li>
                  </ul>
                  <span v-else class="muted small">–</span>
                </td>
              </tr>
            </tbody>
          </table>
        </section>

        <section class="card">
          <header class="card-head">
            <h2>Mående i funktionen</h2>
            <span class="hint">Snitt för dem som har delat. Visas först när minst tre har delat, så att ingen pekas ut.</span>
          </header>
          <div v-if="!team.moodSummary.length" class="card-body">
            <p class="muted small">Inte tillräckligt många har delat än ({{ team.sharedCount }} av minst 3).</p>
          </div>
          <ul v-else class="mood card-body">
            <li v-for="q in team.moodSummary" :key="q.question">
              <span>{{ q.question }}</span>
              <span class="bar"><span :style="{ width: `${(q.average / 5) * 100}%` }" /></span>
              <strong>{{ q.average.toFixed(1) }}</strong>
              <span class="muted small">{{ q.count }} svar</span>
            </li>
          </ul>
        </section>
      </template>
    </template>

    <!-- Perioder -->
    <template v-else-if="tab === 'perioder'">
      <section class="card">
        <header class="card-head">
          <h2>Samtalsperioder</h2>
          <span class="spacer" />
          <button class="btn primary sm" @click="openPeriod()"><Icon name="plus" :size="16" /> Ny period</button>
        </header>
        <p class="card-body muted small">
          Här syns bara antal samtal per period<template v-if="isAdmin && !isManager">: admin ser inte vilka samtal det är eller vad som står i dem</template>.
          Innevarande och förra perioden behålls. Äldre perioder kan gallras.
        </p>
        <table v-if="periods.length" class="tbl">
          <thead>
            <tr>
              <th>Period</th>
              <th>Öppen</th>
              <th>Uppföljning</th>
              <th>Mall</th>
              <th class="num">Samtal</th>
              <th />
            </tr>
          </thead>
          <tbody>
            <tr v-for="p in periods" :key="p.id">
              <td>{{ p.name }}</td>
              <td>{{ fmtDate(p.opensOn) }} – {{ fmtDate(p.closesOn) }}</td>
              <td>{{ p.followUpOn ? fmtDate(p.followUpOn) : '–' }}</td>
              <td class="muted">{{ p.templateName }}</td>
              <td class="num">{{ p.conversations }}</td>
              <td class="actions">
                <button class="btn ghost sm" @click="openPeriod(p)"><Icon name="edit" :size="14" /> Ändra</button>
                <button v-if="p.canPrune" class="btn ghost sm danger" @click="prune(p)"><Icon name="trash" :size="14" /> Gallra</button>
              </td>
            </tr>
          </tbody>
        </table>
        <p v-else class="card-body muted">Ingen period än.</p>
      </section>
    </template>

    <Modal v-if="editing" :title="editing.id ? `Ändra ${editing.name}` : 'Ny samtalsperiod'" @close="editing = null">
      <div class="form-grid">
        <label class="field wide"><span>Namn</span><input v-model="form.name" class="input" maxlength="100" /></label>
        <label class="field"><span>År som samtalet gäller</span><input v-model.number="form.year" type="number" class="input" /></label>
        <label class="field">
          <span>Mall</span>
          <select v-model="form.templateId" class="input" :disabled="editing.id && editing.conversations > 0">
            <option v-for="t in templates" :key="t.id" :value="t.id">{{ t.name }} v{{ t.version }} ({{ t.questions.length }} frågor)</option>
          </select>
        </label>
        <label class="field"><span>Öppnar</span><input v-model="form.opensOn" type="date" class="input" /></label>
        <label class="field"><span>Stänger</span><input v-model="form.closesOn" type="date" class="input" /></label>
        <label class="field"><span>Uppföljning</span><input v-model="form.followUpOn" type="date" class="input" /></label>
      </div>
      <template #footer>
        <button class="btn" @click="editing = null">Avbryt</button>
        <button class="btn primary" @click="savePeriod">Spara</button>
      </template>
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
  font-size: var(--fs-xs);
  text-align: center;
}
.tab-count.alert {
  background: var(--danger);
  color: var(--on-accent);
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
.card + .card,
.summary {
  margin-bottom: 12px;
}
.sum-head {
  display: flex;
  flex-wrap: wrap;
  gap: 12px;
  align-items: center;
  padding: 12px 16px;
}
.list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.list li + li {
  border-top: 1px solid var(--border);
}
.row-link {
  display: flex;
  gap: 10px;
  align-items: center;
  padding: 12px 16px;
  color: inherit;
  text-decoration: none;
}
.row-link:hover {
  background: var(--surface-2);
}
.row-link .name {
  font-weight: 600;
}
.tbl {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--fs-sm);
}
.tbl th,
.tbl td {
  text-align: left;
  padding: 8px 12px;
  border-top: 1px solid var(--border);
  vertical-align: top;
}
.tbl th {
  color: var(--text-muted);
  font-weight: 600;
}
.tbl .num {
  text-align: right;
}
.tbl .chk {
  width: 32px;
}
.tbl .actions {
  text-align: right;
  white-space: nowrap;
}
.signals {
  list-style: none;
  margin: 0;
  padding: 0;
  color: var(--text-muted);
}
.badge.warn {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.chip.ok {
  margin-left: 6px;
}
.mood {
  list-style: none;
  margin: 0;
  display: grid;
  gap: 8px;
}
.mood li {
  display: grid;
  grid-template-columns: minmax(160px, 1fr) 2fr auto auto;
  gap: 10px;
  align-items: center;
}
.bar {
  height: 8px;
  border-radius: 999px;
  background: var(--surface-2);
  overflow: hidden;
}
.bar span {
  display: block;
  height: 100%;
  background: var(--accent);
}
.form-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
}
.form-grid .wide {
  grid-column: 1 / -1;
}
.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
}
@media (max-width: 767px) {
  .tbl {
    display: block;
    overflow-x: auto;
  }
  .mood li {
    grid-template-columns: 1fr auto;
  }
  .mood .bar {
    grid-column: 1 / -1;
  }
}
</style>
