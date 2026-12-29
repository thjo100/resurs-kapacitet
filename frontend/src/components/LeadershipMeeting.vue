<script setup>
// Mötesläget (v1.45): en punkt i taget med fria anteckningar, beslut och åtgärder. Alla i ledningsgruppen kan skriva.
// Det som inte hinns med följer med till nästa möte när mötet avslutas. Se docs/plan-ledningsgrupp.md.
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { confirmDialog } from './dialogs.js'
import { KIND_LABEL, shortDay } from '../utils/leadership.js'
import Icon from './Icon.vue'

const props = defineProps({
  // Svaret från GET /api/leadership.
  data: { type: Object, required: true },
})
const emit = defineEmits(['reload'])

const meeting = computed(() => props.data.meeting)
const items = computed(() => props.data.items)
const current = computed(() => items.value.find((i) => i.id === meeting.value.currentItemId) ?? null)
const index = computed(() => items.value.findIndex((i) => i.id === current.value?.id))
const busy = ref(false)

const planned = computed(() => items.value.reduce((s, i) => s + (i.minutes || 0), 0))

async function call(fn) {
  busy.value = true
  try {
    await fn()
    emit('reload')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const go = (item) => call(() => saveNotes().then(() => api.put(`/api/leadership/meetings/${meeting.value.id}/current`, { itemId: item?.id ?? null })))

// Behandlad och vidare till nästa punkt som är kvar.
function doneAndNext() {
  const item = current.value
  if (!item) return
  const next = items.value.slice(index.value + 1).find((i) => i.status === 'Kvar') ?? items.value.find((i) => i.status === 'Kvar' && i.id !== item.id)
  call(async () => {
    await saveNotes()
    await api.put(`/api/leadership/items/${item.id}/status`, { status: 'Behandlad' })
    await api.put(`/api/leadership/meetings/${meeting.value.id}/current`, { itemId: next?.id ?? null })
  })
}
// Ny punkt mitt i mötet: bara en rubrik, hamnar sist på agendan.
const quick = ref('')
function addQuick() {
  const title = quick.value.trim()
  if (!title || busy.value) return
  call(async () => {
    const { id } = await api.post('/api/leadership/items', { title, kind: 'Diskussion' })
    quick.value = ''
    toast('Punkten lades till sist på agendan.')
    if (!current.value) await api.put(`/api/leadership/meetings/${meeting.value.id}/current`, { itemId: id })
  })
}
const reopen = (item) => call(() => api.put(`/api/leadership/items/${item.id}/status`, { status: 'Kvar' }))

async function end() {
  const left = items.value.filter((i) => i.status === 'Kvar').length
  const ok = await confirmDialog({
    title: 'Avsluta mötet?',
    message: left ? `${left} ${left === 1 ? 'punkt är' : 'punkter är'} kvar och följer med till nästa möte.` : 'Alla punkter är behandlade.',
    confirmLabel: 'Avsluta',
  })
  if (!ok) return
  await saveNotes()
  call(async () => {
    const r = await api.post(`/api/leadership/meetings/${meeting.value.id}/end`)
    toast(`Mötet är avslutat. Nästa möte är ${shortDay(r.nextDate)}.`)
  })
}

// ---- Anteckningar: sparas när man lämnar fältet, byter punkt eller efter en stunds paus ----
const notes = ref('')
const notesFocused = ref(false)
let notesTimer
watch(
  () => [current.value?.id, current.value?.notes],
  ([id], old) => {
    // Skriv inte över det man håller på med när andra sparar.
    if (notesFocused.value && old && old[0] === id) return
    notes.value = current.value?.notes ?? ''
  },
  { immediate: true },
)
async function saveNotes() {
  clearTimeout(notesTimer)
  const item = current.value
  if (!item || (notes.value || '') === (item.notes || '')) return
  await api.put(`/api/leadership/items/${item.id}/notes`, { notes: notes.value })
  item.notes = notes.value
}
function onNotesInput() {
  clearTimeout(notesTimer)
  notesTimer = setTimeout(() => saveNotes().catch(toastError), 2500)
}
onBeforeUnmount(() => saveNotes().catch(() => {}))

// ---- Beslut och åtgärder ----
const decision = ref('')
const addDecision = () =>
  decision.value.trim() &&
  call(async () => {
    await api.post('/api/leadership/decisions', { itemId: current.value.id, text: decision.value })
    decision.value = ''
  })
const removeDecision = (d) => call(() => api.del(`/api/leadership/decisions/${d.id}`))

const action = reactive({ title: '', assigneeUserId: null, dueDate: '' })
watch(
  () => current.value?.id,
  () => Object.assign(action, { title: '', assigneeUserId: current.value?.submittedByUserId ?? props.data.userId, dueDate: '' }),
  { immediate: true },
)
const addAction = () =>
  action.title.trim() &&
  call(async () => {
    await api.post('/api/leadership/actions', {
      itemId: current.value.id,
      title: action.title,
      assigneeUserId: action.assigneeUserId,
      dueDate: action.dueDate || null,
    })
    action.title = ''
    action.dueDate = ''
  })
const toggleAction = (a) => call(() => api.put(`/api/leadership/actions/${a.id}/done`, { done: !a.doneAt }))
const removeAction = (a) => call(() => api.del(`/api/leadership/actions/${a.id}`))
const postpone = () => call(() => saveNotes().then(() => api.post(`/api/leadership/items/${current.value.id}/postpone`)))
</script>

<template>
  <div class="meeting">
    <div class="live" role="status">
      <span class="dot" aria-hidden="true" />
      <strong>Pågår</strong>
      <span>{{ data.group.name }}</span>
      <span class="spacer" />
      <span class="small dim">{{ current ? `Punkt ${index + 1} av ${items.length}` : `${items.length} punkter` }} · {{ planned }} min planerat</span>
      <a v-if="data.group.meetingUrl" class="btn sm" :href="data.group.meetingUrl" target="_blank" rel="noopener noreferrer"><Icon name="external" :size="14" /> Teams</a>
      <button class="btn sm" type="button" :disabled="busy" @click="end">Avsluta mötet</button>
    </div>

    <div class="cols">
      <nav class="card steps" aria-label="Agendan">
        <button
          v-for="(i, n) in items"
          :key="i.id"
          type="button"
          class="step"
          :class="{ cur: i.id === current?.id, done: i.status === 'Behandlad' }"
          :aria-current="i.id === current?.id ? 'step' : undefined"
          @click="go(i)"
        >
          <Icon v-if="i.status === 'Behandlad'" name="check" :size="14" />
          <span v-else class="n">{{ n + 1 }}</span>
          <span class="t">{{ i.title }}</span>
          <span v-if="i.minutes" class="m">{{ i.minutes }}′</span>
        </button>
        <p v-if="!items.length" class="muted small">Inga punkter på agendan.</p>
        <form class="quick" @submit.prevent="addQuick">
          <input v-model="quick" class="input sm" maxlength="160" placeholder="Ny punkt …" aria-label="Ny punkt, skriv en rubrik och tryck Enter" />
          <button class="btn sm" type="submit" :disabled="!quick.trim() || busy">Lägg till</button>
        </form>
        <p class="faint small hint">Det som inte hinns med följer med till nästa möte.</p>
      </nav>

      <section v-if="current" class="card item" :aria-label="current.title">
        <header class="head">
          <span class="kind" :class="current.kind">{{ KIND_LABEL[current.kind] }}</span>
          <h2>{{ current.title }}</h2>
          <span class="spacer" />
          <span class="muted small">{{ current.submittedBy }}</span>
        </header>
        <p v-if="current.background" class="bg">{{ current.background }}</p>
        <p v-if="current.link" class="small">
          Kopplat: <RouterLink :to="current.link.url" target="_blank">{{ current.link.label }}</RouterLink>
        </p>

        <label class="field">
          <span>Anteckningar (frivilliga, syns för ledningsgruppen)</span>
          <textarea
            v-model="notes"
            class="input notes"
            rows="6"
            maxlength="10000"
            placeholder="Skriv det ni vill komma ihåg …"
            @focus="notesFocused = true"
            @blur="notesFocused = false; saveNotes().catch(toastError)"
            @input="onNotesInput"
          />
        </label>

        <div class="outcomes">
          <div class="box">
            <h3>Beslut</h3>
            <p v-for="d in current.decisions" :key="d.id" class="dec">
              {{ d.text }}
              <button type="button" class="btn ghost icon sm" :aria-label="`Ta bort beslutet`" @click="removeDecision(d)"><Icon name="x" :size="14" /></button>
            </p>
            <form class="add" @submit.prevent="addDecision">
              <input v-model="decision" class="input" maxlength="1000" placeholder="Vad bestämde ni?" aria-label="Nytt beslut" />
              <button class="btn" type="submit" :disabled="busy || !decision.trim()">Lägg till</button>
            </form>
          </div>
          <div class="box">
            <h3>Åtgärder</h3>
            <div v-for="a in current.actions" :key="a.id" class="act" :class="{ done: a.doneAt }">
              <label class="checkbox"><input type="checkbox" :checked="!!a.doneAt" @change="toggleAction(a)" /> {{ a.title }}</label>
              <span class="spacer" />
              <span class="muted small">{{ a.assigneeName }}{{ a.dueDate ? ` · ${shortDay(a.dueDate)}` : '' }}</span>
              <button type="button" class="btn ghost icon sm" aria-label="Ta bort åtgärden" @click="removeAction(a)"><Icon name="x" :size="14" /></button>
            </div>
            <form class="add act-form" @submit.prevent="addAction">
              <input v-model="action.title" class="input" maxlength="200" placeholder="Vad ska göras?" aria-label="Ny åtgärd" />
              <select v-model.number="action.assigneeUserId" class="input" aria-label="Ansvarig">
                <option v-for="m in data.members" :key="m.userId" :value="m.userId">{{ m.name }}</option>
              </select>
              <input v-model="action.dueDate" class="input" type="date" aria-label="Klart senast" />
              <button class="btn" type="submit" :disabled="busy || !action.title.trim()">Lägg till</button>
            </form>
          </div>
        </div>

        <footer class="foot">
          <RouterLink v-if="current.link" class="btn" :to="current.link.url" target="_blank"><Icon name="external" :size="14" /> Öppna {{ current.link.type.toLowerCase() }}</RouterLink>
          <button v-if="data.isOwner && current.status === 'Kvar'" class="btn ghost" type="button" :disabled="busy" @click="postpone">Skjut till nästa möte</button>
          <span class="spacer" />
          <button v-if="current.status === 'Behandlad'" class="btn" type="button" :disabled="busy" @click="reopen(current)">Inte klar ändå</button>
          <button v-else class="btn primary" type="button" :disabled="busy" @click="doneAndNext">Behandlad, nästa punkt <Icon name="arrow-right" :size="14" /></button>
        </footer>
      </section>
      <section v-else class="card empty pad">
        <p>{{ items.some((i) => i.status === 'Kvar') ? 'Välj en punkt i agendan.' : 'Alla punkter är behandlade. Avsluta mötet när ni är klara.' }}</p>
      </section>
    </div>
  </div>
</template>

<style scoped>
.live {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  background: var(--text);
  color: var(--surface);
  border-radius: var(--r-md);
  padding: 10px 16px;
  margin-bottom: var(--sp-4);
}
.live .dot {
  width: 10px;
  height: 10px;
  border-radius: 50%;
  background: var(--danger);
}
.live .dim {
  opacity: 0.75;
}
.cols {
  display: grid;
  grid-template-columns: 260px 1fr;
  gap: var(--sp-4);
  align-items: start;
}
.steps {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: var(--sp-2);
}
.quick {
  display: flex;
  gap: 6px;
  margin-top: var(--sp-2);
  padding: 0 4px;
}
.quick .input {
  flex: 1;
  min-width: 0;
}
.step {
  display: flex;
  align-items: center;
  gap: 8px;
  text-align: left;
  border: 0;
  background: none;
  font: inherit;
  color: var(--text);
  padding: 7px 10px;
  border-radius: 6px;
  cursor: pointer;
}
.step:hover {
  background: var(--surface-2);
}
.step.cur {
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}
.step.done {
  color: var(--text-faint);
}
.step .n {
  width: 18px;
  text-align: center;
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.step .t {
  flex: 1;
  min-width: 0;
}
.step .m {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.hint {
  padding: 8px 10px 4px;
}
.item {
  padding: var(--sp-4);
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.head {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.head h2 {
  margin: 0;
  font-size: var(--fs-xl);
}
.kind {
  font-size: var(--fs-xs);
  font-weight: 700;
  border-radius: 4px;
  padding: 1px 6px;
  background: var(--surface-3);
  color: var(--text-muted);
}
.kind.Beslut {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.kind.Diskussion {
  background: var(--accent-soft);
  color: var(--accent);
}
.bg {
  white-space: pre-wrap;
  margin: 0;
}
.notes {
  min-height: 120px;
  resize: vertical;
}
.outcomes {
  display: grid;
  grid-template-columns: 1fr 1.3fr;
  gap: var(--sp-3);
}
.box {
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  padding: var(--sp-3);
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.box h3 {
  margin: 0;
  font-size: var(--fs-base);
}
.dec {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin: 0;
  border-left: 3px solid var(--success);
  background: var(--occ-ok-bg);
  border-radius: 4px;
  padding: 6px 4px 6px 10px;
}
.dec .btn {
  margin-left: auto;
}
.act {
  display: flex;
  align-items: center;
  gap: 6px;
  border-top: 1px solid var(--border);
  padding-top: 6px;
}
.act.done .checkbox {
  text-decoration: line-through;
  color: var(--text-muted);
}
.add {
  display: flex;
  gap: 6px;
  flex-wrap: wrap;
}
.add .input:first-child {
  flex: 1;
  min-width: 160px;
}
.act-form select {
  max-width: 160px;
}
.act-form input[type='date'] {
  max-width: 150px;
}
.foot {
  display: flex;
  gap: var(--sp-2);
  align-items: center;
  flex-wrap: wrap;
}
.pad {
  padding: var(--sp-5);
}
@media (max-width: 1100px) {
  .outcomes {
    grid-template-columns: 1fr;
  }
}
@media (max-width: 767px) {
  .cols {
    grid-template-columns: 1fr;
  }
}
</style>
