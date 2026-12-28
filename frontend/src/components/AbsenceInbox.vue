<script setup>
// Att hantera (v1.32): frånvaro som väntar på den inloggades godkännande, med uppdragen och hur många i teamet som är
// på plats, och notiser om frånvaro som godkänts direkt, ändrats eller tagits bort. Visas överst på Översikt och på
// Frånvaro. Se docs/plan-franvaro.md.
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { loadAbsenceInbox, loadChecklistInbox, loadPlanning, store, toast, toastError } from '../store.js'
import { absenceTitle, fmtDays, lowest, presence, shortDate } from '../utils/absence.js'
import { weekNumber } from '../utils/holidays.js'
import { day } from '../utils/checklists.js'
import { todayIso } from '../utils/lifecycle.js'
import ChecklistRow from './ChecklistRow.vue'
import AbsenceDialog from './AbsenceDialog.vue'
import ReplanDialog from './ReplanDialog.vue'
import PersonPhoto from './PersonPhoto.vue'
import Icon from './Icon.vue'

// Andras uppgifter i checklistor (v1.39) visas bara på Översikt, inte på Frånvaro.
const props = defineProps({ checklists: { type: Boolean, default: false } })

const inbox = computed(() => store.absenceInbox)
// Hämtas på nytt när vyn öppnas och när fliken får fokus igen (v1.37.2), annars syns inte det som kommit in
// sedan inloggningen, t.ex. när teamledarens konto just har kopplats.
function load() {
  loadAbsenceInbox()
  if (props.checklists) loadChecklistInbox()
}
const refresh = () => document.visibilityState === 'visible' && load()
onMounted(() => {
  load()
  document.addEventListener('visibilitychange', refresh)
})
onBeforeUnmount(() => document.removeEventListener('visibilitychange', refresh))
const toApprove = computed(() => inbox.value?.toApprove ?? [])
const notices = computed(() => inbox.value?.notices ?? [])
const tasks = computed(() => (props.checklists ? (store.checklistInbox?.tasks ?? []) : []))
const reminders = computed(() => (props.checklists ? (store.checklistInbox?.reminders ?? []) : []))
const taskCount = computed(() => tasks.value.length + reminders.value.length)
const absenceCount = computed(() => toApprove.value.length + notices.value.length)
const showAllTasks = ref(false)
const TASKS_SHOWN = 6
const shownTasks = computed(() => (showAllTasks.value ? tasks.value : tasks.value.slice(0, TASKS_SHOWN)))
const today = todayIso()
const dated = (t) => `${t.kind === 'Borjar' ? (t.date <= today ? 'började' : 'börjar') : t.date < today ? 'slutade' : 'slutar'} ${day(t.date, today)}`
const comments = reactive({})
const busy = ref(false)
const coverage = reactive({}) // absenceId → { lowest, others, weeks }
const open = ref(null)
const replan = ref(null)

const resources = computed(() => (store.planning?.resources ?? []).filter((r) => r.isActive))

// Hur många i teamet som är på plats under perioden, per vecka (lägst under veckan).
watch(
  toApprove,
  async (list) => {
    for (const a of list) {
      if (coverage[a.id] || !a.teamId) continue
      try {
        const team = resources.value.filter((r) => r.teamId === a.teamId)
        const abs = await api.get(`/api/absences?from=${a.startDate}&to=${a.endDate}&teamId=${a.teamId}`)
        const p = presence(team, abs, a.startDate, a.endDate)[a.teamId] ?? {}
        const weeks = new Map()
        for (const [d, v] of Object.entries(p).sort()) {
          const w = weekNumber(d)
          if (!weeks.has(w) || v.present < weeks.get(w).present) weeks.set(w, v)
        }
        const others = [...new Set(abs.filter((x) => x.resourceId !== a.resourceId).map((x) => x.resourceName.split(' ')[0]))]
        coverage[a.id] = { lowest: lowest(p), weeks: [...weeks.entries()].slice(0, 8), others }
      } catch {
        coverage[a.id] = { lowest: null, weeks: [], others: [] }
      }
    }
  },
  { immediate: true },
)

const level = (v) => (v.present / v.total < 0.5 ? 'r' : v.present / v.total < 0.75 ? 'y' : 'g')

async function decide(a, approve) {
  busy.value = true
  try {
    const res = await api.post(`/api/absences/${a.id}/decision`, { approve, comment: comments[a.id] || null })
    toast(
      approve
        ? res.status === 'Godkand'
          ? `${a.resourceName}s frånvaro är godkänd.`
          : 'Ditt godkännande är sparat. Fler behöver godkänna.'
        : `${a.resourceName}s frånvaro är markerad som inte godkänd.`,
      { type: 'success' },
    )
    await loadAbsenceInbox()
    loadPlanning(store.year, { silent: true })
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function tick(t, done) {
  busy.value = true
  try {
    await api.put(`/api/checklists/tasks/${t.task.id}`, { done })
    toast(`${t.task.title} är klar.`, {
      type: 'success',
      action: { label: 'Ångra', fn: () => api.put(`/api/checklists/tasks/${t.task.id}`, { done: false }).then(loadChecklistInbox).catch(toastError) },
    })
  } catch (e) {
    toastError(e)
  } finally {
    await loadChecklistInbox()
    busy.value = false
  }
}

async function seen(n) {
  try {
    await api.post(`/api/absences/notices/${n.id}/seen`)
    await loadAbsenceInbox()
  } catch (e) {
    toastError(e)
  }
}
async function seenAll() {
  try {
    await api.post('/api/absences/notices/seen')
    await loadAbsenceInbox()
  } catch (e) {
    toastError(e)
  }
}
function stepState(a, role) {
  const done = a.approvals?.find((x) => x.role === role)
  if (done) return `godkänd ${shortDate(done.at.slice(0, 10))}`
  // Chefen godkänner efter teamledaren (v1.37.2).
  if (role === 'Chef' && a.approvers?.leadRequired && !a.approvals?.some((x) => x.role === 'Teamledare')) return 'efter teamledaren'
  return 'väntar'
}
</script>

<template>
  <section v-if="absenceCount || taskCount" class="card inbox" aria-labelledby="inbox-title">
    <header class="card-head">
      <h2 id="inbox-title">Att hantera</h2>
      <span v-if="absenceCount" class="badge abs-ok">{{ absenceCount }} frånvaro</span>
      <span v-if="taskCount" class="badge st-Backlogg">{{ taskCount }} {{ taskCount === 1 ? 'uppgift' : 'uppgifter' }}</span>
      <span class="spacer" />
      <RouterLink v-if="absenceCount" to="/franvaro" class="small">Visa alla på Frånvaro</RouterLink>
    </header>
    <div v-if="taskCount" class="cl-tasks">
      <div v-for="r in reminders" :key="`${r.kind}-${r.checklistId}`" class="reminder">
        <Icon name="alert" :size="16" />
        <span>{{ r.text }} · <RouterLink :to="`/person/${r.personSlug}#checklista`">{{ r.personName }}</RouterLink></span>
        <span class="spacer" />
        <RouterLink v-if="r.kind === 'berätta'" class="btn sm" :to="`/person/${r.personSlug}#checklista`">Öppna checklistan</RouterLink>
      </div>
      <ChecklistRow v-for="t in shownTasks" :key="t.task.id" :task="t.task" :busy="busy" @toggle="(v) => tick(t, v)">
        <template #below>
          <span class="muted small">
            <RouterLink v-if="t.canOpen" :to="`/person/${t.personSlug}#checklista`">{{ t.personName }}</RouterLink><template v-else>{{ t.personName }}</template>
            {{ dated(t) }}
          </span>
        </template>
      </ChecklistRow>
      <button v-if="tasks.length > TASKS_SHOWN" type="button" class="btn ghost sm more" @click="showAllTasks = !showAllTasks">{{ showAllTasks ? 'Visa färre' : `Visa ${tasks.length - TASKS_SHOWN} till` }}</button>
    </div>
    <div v-if="absenceCount" class="card-body stack">
      <article v-for="a in toApprove" :key="a.id" class="req">
        <div class="req-head">
          <PersonPhoto :name="a.resourceName" :id="a.resourceId" :size="36" />
          <div class="who">
            <strong>{{ a.resourceName }}</strong> · {{ absenceTitle(a) }} · <strong>{{ a.period }}</strong> · {{ fmtDays(a.workdays) }}
            <div class="muted small">{{ a.kind }} · inlagd {{ shortDate(a.createdAt.slice(0, 10)) }}<template v-if="a.createdBy && a.createdBy !== a.resourceName"> av {{ a.createdBy }}</template></div>
            <div v-if="a.managerReason" class="small reason">
              {{ a.managerReason }} <RouterLink to="/franvaro/regler">Ändra regeln</RouterLink>
            </div>
          </div>
          <span class="spacer" />
          <div class="steps small">
            <span v-if="a.approvers?.leadRequired" class="step" :class="a.approvals?.some((x) => x.role === 'Teamledare') ? 'ok' : 'wait'">
              Teamledare: {{ stepState(a, 'Teamledare') }}
            </span>
            <span v-if="a.approvers?.managerRequired" class="step" :class="a.approvals?.some((x) => x.role === 'Chef') ? 'ok' : 'wait'">
              Chef: {{ stepState(a, 'Chef') }}
            </span>
            <span v-if="a.approvers?.plannerFallback" class="step wait">Planerare godkänner</span>
            <span v-if="a.approvers?.leadMissing" class="step warn" :title="`Koppla kontot på teamsidan under Redigera sidan`">
              Teamledaren {{ a.approvers.leadMissing }} saknar konto
            </span>
          </div>
        </div>
        <div class="req-body">
          <div class="table-wrap">
            <table v-if="a.checks?.length" class="table">
              <thead>
                <tr><th>Uppdrag under perioden</th><th class="num">Timmar</th><th>Avstämt</th></tr>
              </thead>
              <tbody>
                <tr v-for="c in a.checks" :key="c.assignmentId">
                  <td><RouterLink :to="`/uppdrag/${c.assignmentId}`">{{ c.name }}</RouterLink></td>
                  <td class="num">{{ c.hours }} h</td>
                  <td>
                    <span class="badge" :class="c.done ? 'abs-ok' : 'abs-wait'">{{ c.done ? '✓ Avstämt' : 'Inte avstämt' }}</span>
                    <div v-if="c.note" class="muted xs">{{ c.note }}</div>
                  </td>
                </tr>
              </tbody>
            </table>
            <p v-else class="muted small">Inga uppdrag med timmar under perioden.</p>
          </div>
          <div class="side">
            <template v-if="coverage[a.id]?.weeks.length">
              <span class="muted small">Teamet på plats under perioden</span>
              <div class="weeks">
                <div v-for="[w, v] in coverage[a.id].weeks" :key="w" class="wk">
                  <span class="cnt" :class="`lv-${level(v)}`">{{ v.present }} / {{ v.total }}</span>
                  <span class="xs muted">v {{ w }}</span>
                </div>
              </div>
              <p v-if="coverage[a.id].lowest" class="small">
                Lägst <b>{{ coverage[a.id].lowest.present }} av {{ coverage[a.id].lowest.total }}</b> på plats {{ shortDate(coverage[a.id].lowest.day) }}.
                <template v-if="coverage[a.id].others.length">{{ coverage[a.id].others.join(', ') }} är också lediga.</template>
              </p>
            </template>
            <label class="field">
              <span>Kommentar till {{ a.resourceName.split(' ')[0] }} (valfri)</span>
              <input v-model="comments[a.id]" class="input" maxlength="500" />
            </label>
          </div>
        </div>
        <div class="req-foot">
          <button v-if="a.canReplan && a.checks?.length" class="btn" @click="replan = a">Planera om uppdragen…</button>
          <button class="btn ghost" @click="open = a">Detaljer</button>
          <span class="spacer" />
          <button class="btn danger" :disabled="busy" @click="decide(a, false)">Inte godkänd</button>
          <button class="btn primary" :disabled="busy" @click="decide(a, true)">Godkänn</button>
        </div>
      </article>

      <div v-if="notices.length" class="notices">
        <div class="row">
          <strong class="small">Notiser</strong>
          <span class="spacer" />
          <button v-if="notices.length > 1" class="btn ghost sm" @click="seenAll">Markera alla som sedda</button>
        </div>
        <div v-for="n in notices" :key="n.id" class="notice-row">
          <span>{{ n.text }}</span>
          <span class="spacer" />
          <button v-if="n.absenceId" class="btn ghost sm" @click="open = { id: n.absenceId }">Visa</button>
          <button class="btn sm" @click="seen(n)">Sett</button>
        </div>
      </div>
    </div>

    <AbsenceDialog v-if="open" :absence="open" @close="open = null" @replan="(a) => ((open = null), (replan = a))" />
    <ReplanDialog v-if="replan" :absence="replan" @close="replan = null" />
  </section>
</template>

<style scoped>
.inbox {
  margin-bottom: var(--sp-4);
  border-color: var(--abs);
}
.cl-tasks {
  border-bottom: 1px solid var(--border);
}
.cl-tasks:last-child {
  border-bottom: 0;
}
.cl-tasks > :first-child {
  border-top: 0;
}
.cl-tasks .more {
  margin: var(--sp-2) var(--sp-4);
}
.reminder {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-4);
  min-height: 46px;
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.req {
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  padding: var(--sp-3) var(--sp-4);
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.req-head {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
}
.steps {
  display: flex;
  gap: var(--sp-3);
  flex-wrap: wrap;
}
.step::before {
  content: '';
  display: inline-block;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  margin-right: 5px;
  background: var(--occ-near-bar);
}
.step.ok::before {
  background: var(--occ-ok-bar);
}
.step.warn::before {
  background: var(--warning);
}
.req-body {
  display: grid;
  grid-template-columns: 1.4fr 1fr;
  gap: var(--sp-4);
}
.side {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.weeks {
  display: flex;
  gap: 4px;
  flex-wrap: wrap;
}
.wk {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 2px;
}
.cnt {
  min-width: 52px;
  height: 26px;
  border-radius: var(--r-sm);
  display: grid;
  place-items: center;
  font-weight: 700;
  font-size: var(--fs-sm);
}
.lv-g {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.lv-y {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.lv-r {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.req-foot {
  display: flex;
  gap: var(--sp-2);
  align-items: center;
  flex-wrap: wrap;
}
.notices {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.notice-row {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-3);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  font-size: var(--fs-table);
}
@media (max-width: 860px) {
  .req-body {
    grid-template-columns: 1fr;
  }
}
</style>
