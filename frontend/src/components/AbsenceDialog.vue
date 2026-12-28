<script setup>
// Planera frånvaro (v1.32): typ, period, halvdagar och benämning. Dialogen visar arbetsdagarna, vem som godkänner och
// uppdragen under perioden, där personen bockar Avstämt. Godkännarna godkänner här eller under Att hantera.
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { loadAbsenceInbox, loadPlanning, store, toast, toastError } from '../store.js'
import { MONTH_NAMES } from '../utils/calc.js'
import { fmtDays, statusClass, statusLabel } from '../utils/absence.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'

const props = defineProps({
  // Befintlig frånvaro (från listan eller Att hantera), eller null för ny.
  absence: { type: Object, default: null },
  resourceId: { type: Number, default: null },
  start: { type: String, default: '' },
  end: { type: String, default: '' },
})
const emit = defineEmits(['close', 'saved', 'replan'])

let kindsCache = null
const kinds = ref(['Semester', 'Föräldraledig', 'Annan frånvaro'])
const full = ref(null) // hela frånvaron med avstämningar och godkännare
const preview = ref(null)
const busy = ref(false)
const comment = ref('')
const form = reactive({
  resourceId: props.absence?.resourceId ?? props.resourceId ?? store.me?.resourceId ?? null,
  kind: 'Semester',
  startDate: props.start,
  endDate: props.end || props.start,
  halfDayStart: false,
  halfDayEnd: false,
  label: '',
  checks: {}, // assignmentId → { done, note }
})

const isNew = computed(() => !props.absence)
const editable = computed(() => isNew.value || !!full.value?.canEdit)
// Personerna man får lägga in frånvaro för (v1.44): sig själv, sina medarbetare som chef, alla som planerare.
const people = ref([])
const personName = computed(() => people.value.find((r) => r.id === form.resourceId)?.name ?? props.absence?.resourceName ?? '')

async function init() {
  try {
    kindsCache ??= api.get('/api/absences/settings')
    kinds.value = (await kindsCache).kinds
  } catch {
    /* standardlistan används */
  }
  if (isNew.value) {
    try {
      people.value = await api.get('/api/absences/people')
      if (!form.resourceId && people.value.length) form.resourceId = people.value[0].id
    } catch {
      /* bara sig själv */
    }
  }
  if (props.absence) {
    try {
      full.value = await api.get(`/api/absences/${props.absence.id}`)
    } catch (e) {
      toastError(e)
      return emit('close')
    }
    const a = full.value
    Object.assign(form, {
      resourceId: a.resourceId,
      kind: a.kind ?? 'Semester',
      startDate: a.startDate,
      endDate: a.endDate,
      halfDayStart: a.halfDayStart,
      halfDayEnd: a.halfDayEnd,
      label: a.label ?? '',
    })
    for (const c of a.checks ?? []) form.checks[c.assignmentId] = { done: c.done, note: c.note ?? '' }
  }
}
init()

const validDates = computed(() => form.startDate && form.endDate && form.endDate >= form.startDate)
let timer = null
watch(
  () => [form.resourceId, form.kind, form.startDate, form.endDate, form.halfDayStart, form.halfDayEnd],
  () => {
    clearTimeout(timer)
    if (!validDates.value || !form.resourceId || !editable.value) return (preview.value = null)
    timer = setTimeout(loadPreview, 250)
  },
  { immediate: true },
)
async function loadPreview() {
  try {
    const q = new URLSearchParams({
      resourceId: form.resourceId,
      kind: form.kind,
      start: form.startDate,
      end: form.endDate,
      halfDayStart: form.halfDayStart,
      halfDayEnd: form.halfDayEnd,
    })
    if (props.absence) q.set('excludeId', props.absence.id)
    preview.value = await api.get(`/api/absences/preview?${q}`)
    for (const c of preview.value.assignments) form.checks[c.assignmentId] ??= { done: c.done, note: c.note ?? '' }
  } catch (e) {
    preview.value = { error: e.message }
  }
}

const assignments = computed(() => preview.value?.assignments ?? full.value?.checks ?? [])
const doneCount = computed(() => assignments.value.filter((c) => form.checks[c.assignmentId]?.done).length)
// Stegen för den här frånvaron (v1.44): teamledaren över grundregeln, chefen enligt chefens egen regel.
const steps = computed(() => {
  const p = preview.value
  if (!p || p.error) return []
  const a = p.approvers ?? {}
  if (a.plannerFallback && (p.needsLead || p.needsManager)) return [{ who: 'Planerare', text: 'godkänner, eftersom teamledaren och chefen saknas eller är lediga', wait: true }]
  const out = []
  if (a.lead || a.leadMissing) {
    out.push(
      p.needsLead && a.lead
        ? { who: `Teamledaren ${a.lead}`, text: 'godkänner först', wait: true }
        : { who: `Teamledaren ${a.lead ?? a.leadMissing}`, text: a.lead ? 'får en notis' : 'har inget konto kopplat', wait: false },
    )
  }
  if (a.manager) {
    if (p.needsManager && p.byManager) out.push({ who: 'Du som chef', text: 'godkänd när du sparar', wait: false })
    else if (p.needsManager) out.push({ who: `Chefen ${a.manager}`, text: out.some((s) => s.wait) ? 'godkänner sedan' : 'godkänner', wait: true })
    else out.push({ who: `Chefen ${a.manager}`, text: p.managerRule ? `får en notis (din regel: ${p.managerRule})` : 'får en notis', wait: false })
  }
  return out
})
const monthsText = computed(() =>
  (preview.value?.months ?? []).map((m) => `${MONTH_NAMES[m.month - 1].toLowerCase()} ${fmtNum(m.days)} av ${m.workdays} dagar`).join(', '),
)
const fmtNum = (n) => String(n).replace('.', ',')

function payload() {
  return {
    resourceId: form.resourceId,
    kind: form.kind,
    startDate: form.startDate,
    endDate: form.endDate,
    halfDayStart: form.halfDayStart,
    halfDayEnd: form.halfDayEnd,
    label: form.label || null,
    checks: Object.entries(form.checks).map(([id, c]) => ({ assignmentId: Number(id), done: !!c.done, note: c.note || null })),
  }
}

async function after(message) {
  toast(message, { type: 'success' })
  loadAbsenceInbox()
  loadPlanning(store.year, { silent: true })
  emit('saved')
  emit('close')
}

async function save() {
  if (!validDates.value) return toast('Välj första och sista dagen.', { type: 'error' })
  busy.value = true
  try {
    const res = props.absence
      ? await api.put(`/api/absences/${props.absence.id}`, payload())
      : await api.post('/api/absences', payload())
    await after(res.status === 'Vantar' ? 'Frånvaron är skickad för godkännande.' : 'Frånvaron är sparad och godkänd.')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function saveChecks() {
  busy.value = true
  try {
    await api.put(`/api/absences/${props.absence.id}/checks`, payload().checks)
    await after('Avstämningarna är sparade.')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function remove() {
  if (!(await confirmDialog({ title: 'Ta bort frånvaron?', message: `${full.value.period} tas bort.`, confirmLabel: 'Ta bort', danger: true }))) return
  busy.value = true
  try {
    await api.del(`/api/absences/${props.absence.id}`)
    await after('Frånvaron är borttagen.')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function decide(approve) {
  busy.value = true
  try {
    const res = await api.post(`/api/absences/${props.absence.id}/decision`, { approve, comment: comment.value || null })
    await after(approve ? (res.status === 'Godkand' ? 'Frånvaron är godkänd.' : 'Ditt godkännande är sparat. Fler behöver godkänna.') : 'Frånvaron är markerad som inte godkänd.')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

const title = computed(() => (isNew.value ? 'Planera frånvaro' : editable.value ? 'Ändra frånvaro' : 'Frånvaro'))
const subtitle = computed(() => [personName.value, full.value && !editable.value ? full.value.period : ''].filter(Boolean).join(' · '))
const saveText = computed(() => {
  // Skickas bara för godkännande när någon behöver godkänna efter att man sparat (v1.44).
  if (!steps.value.some((s) => s.wait)) return 'Spara'
  return full.value?.status === 'Godkand' ? 'Spara' : 'Skicka för godkännande'
})
</script>

<template>
  <Modal :title="title" :subtitle="subtitle" width="680px" @close="emit('close')">
    <div class="stack abs-dialog">
      <div v-if="full" class="row wrap">
        <span class="badge" :class="statusClass(full)">{{ statusLabel(full) }}</span>
        <span v-for="a in full.approvals ?? []" :key="a.role" class="muted small">✓ {{ a.role }} {{ a.userName }}</span>
        <span v-if="full.decisionComment" class="small">{{ full.decidedBy }}: ”{{ full.decisionComment }}”</span>
      </div>

      <template v-if="editable">
        <label v-if="isNew && people.length > 1" class="field">
          <span>Person</span>
          <select v-model.number="form.resourceId" class="input">
            <option v-for="r in people" :key="r.id" :value="r.id">{{ r.self ? `${r.name} (du)` : r.team ? `${r.name}, ${r.team}` : r.name }}</option>
          </select>
        </label>
        <div class="field">
          <span>Typ</span>
          <div class="kinds" role="radiogroup" aria-label="Typ av frånvaro">
            <button
              v-for="k in kinds"
              :key="k"
              type="button"
              class="chip"
              role="radio"
              :aria-checked="form.kind === k"
              :aria-pressed="form.kind === k"
              @click="form.kind = k"
            >
              {{ k }}
            </button>
          </div>
        </div>
        <div class="form-grid two">
          <label class="field"><span>Första dagen</span><input v-model="form.startDate" class="input" type="date" required /></label>
          <label class="field"><span>Sista dagen</span><input v-model="form.endDate" class="input" type="date" :min="form.startDate" required /></label>
        </div>
        <div class="row wrap">
          <label class="checkbox"><input v-model="form.halfDayStart" type="checkbox" /> Halv dag första dagen</label>
          <label v-if="form.endDate !== form.startDate" class="checkbox"><input v-model="form.halfDayEnd" type="checkbox" /> Halv dag sista dagen</label>
        </div>
        <label class="field">
          <span>Benämning (valfri)</span>
          <input v-model="form.label" class="input" maxlength="80" placeholder="T.ex. Sommarsemester eller Julledigt" />
          <small class="muted">Kollegor ser bara att du är ledig. Typen och benämningen ser du, teamledaren, din chef och planerare.</small>
        </label>
      </template>
      <dl v-else-if="full" class="dl">
        <dt>Typ</dt><dd>{{ full.details ? full.kind : 'Ledig' }}<template v-if="full.label"> · {{ full.label }}</template></dd>
        <dt>Period</dt><dd>{{ full.period }} · {{ fmtDays(full.workdays) }}</dd>
      </dl>

      <p v-if="preview?.error" class="danger-text small">{{ preview.error }}</p>
      <p v-else-if="preview?.overlap" class="notice warn small">{{ preview.overlap }}</p>
      <div v-else-if="preview" class="row wrap">
        <span class="badge abs-ok">{{ fmtDays(preview.workdays) }}</span>
        <span class="muted small">{{ monthsText }}. Helger och helgdagar räknas bort.</span>
      </div>

      <section v-if="assignments.length" class="checks">
        <div class="row">
          <strong>Uppdrag under perioden</strong>
          <span class="spacer" />
          <span class="badge" :class="doneCount === assignments.length ? 'abs-ok' : 'abs-wait'">{{ doneCount }} av {{ assignments.length }} avstämda</span>
        </div>
        <div class="table-wrap">
          <table class="table">
            <thead>
              <tr><th>Uppdrag</th><th>Ansvarig</th><th class="num">Timmar</th><th>Avstämt</th></tr>
            </thead>
            <tbody>
              <tr v-for="c in assignments" :key="c.assignmentId">
                <td>
                  <RouterLink :to="`/uppdrag/${c.assignmentId}`" @click="emit('close')">{{ c.name }}</RouterLink>
                  <div class="muted xs">{{ c.months }}</div>
                </td>
                <td>{{ c.responsible ?? '–' }}</td>
                <td class="num">{{ c.hours }} h</td>
                <td>
                  <template v-if="form.checks[c.assignmentId]">
                    <label class="checkbox small">
                      <input v-model="form.checks[c.assignmentId].done" type="checkbox" :disabled="!editable" /> Avstämt
                    </label>
                    <input
                      v-if="editable"
                      v-model="form.checks[c.assignmentId].note"
                      class="input sm"
                      maxlength="200"
                      placeholder="Kommentar"
                      :aria-label="`Kommentar om ${c.name}`"
                    />
                    <div v-else-if="form.checks[c.assignmentId].note" class="muted xs">{{ form.checks[c.assignmentId].note }}</div>
                  </template>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <p v-if="editable && doneCount < assignments.length" class="notice warn small">
          Prata med de ansvariga innan du är ledig. Du kan spara nu och bocka av senare. Teamledaren ser vilka uppdrag som inte är avstämda.
        </p>
      </section>

      <div v-if="editable && preview && !preview.error" class="notice small steps">
        <p v-if="!steps.some((s) => s.wait)">Godkänns direkt när du sparar.</p>
        <ol>
          <li v-for="s in steps" :key="s.who" :class="s.wait ? 'wait' : 'ok'"><strong>{{ s.who }}</strong> {{ s.text }}</li>
        </ol>
      </div>

      <section v-if="full?.canApproveAs" class="decide stack">
        <strong>Godkänn som {{ full.canApproveAs.toLowerCase() }}</strong>
        <label class="field"><span>Kommentar (valfri)</span><input v-model="comment" class="input" maxlength="500" /></label>
      </section>
    </div>

    <template #footer>
      <button v-if="full?.canEdit" class="btn danger" :disabled="busy" @click="remove">Ta bort</button>
      <button v-if="full?.canReplan && assignments.length" class="btn" :disabled="busy" @click="emit('replan', full)">Planera om uppdragen…</button>
      <span class="spacer" />
      <button class="btn" @click="emit('close')">{{ editable || full?.canApproveAs ? 'Avbryt' : 'Stäng' }}</button>
      <template v-if="full?.canApproveAs">
        <button class="btn danger" :disabled="busy" @click="decide(false)">Inte godkänd</button>
        <button class="btn primary" :disabled="busy" @click="decide(true)">Godkänn</button>
      </template>
      <button v-else-if="editable" class="btn primary" :disabled="busy || !validDates || !!preview?.overlap" @click="save">{{ saveText }}</button>
      <button v-else-if="full?.checks?.length && full.canEdit" class="btn primary" :disabled="busy" @click="saveChecks">Spara avstämningar</button>
    </template>
  </Modal>
</template>

<style scoped>
.steps ol {
  margin: 0;
  padding-left: var(--sp-5);
}
.steps li.wait::marker {
  color: var(--warning);
}
.steps li.ok::marker {
  color: var(--success);
}
.abs-dialog {
  gap: var(--sp-4);
}
.kinds {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.kinds .chip {
  height: 28px;
  font-size: var(--fs-sm);
}
.kinds .chip[aria-pressed='true'] {
  background: var(--abs);
  border-color: var(--abs);
  color: var(--on-abs);
}
.wrap {
  flex-wrap: wrap;
  gap: var(--sp-2) var(--sp-3);
}
.form-grid.two {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
.checks {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.checks td {
  vertical-align: top;
}
.checks .input.sm {
  margin-top: 4px;
  height: 28px;
  width: 100%;
  min-width: 140px;
}
.decide {
  border-top: 1px solid var(--border);
  padding-top: var(--sp-3);
}
@media (max-width: 640px) {
  .form-grid.two {
    grid-template-columns: 1fr;
  }
}
</style>
