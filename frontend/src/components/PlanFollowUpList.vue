<script setup>
// Att följa upp (v1.21): förflyttningar vars uppföljning har passerat eller infaller inom fönstret, sorterade på datum.
// Lägg till uppföljning skriver i radens logg, som i planen.
import { ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { MOVE_STATUSES, moveStatusLabel } from '../utils/competency.js'
import Icon from './Icon.vue'
import Modal from './Modal.vue'

const props = defineProps({
  items: { type: Array, required: true },
  windowDays: { type: Number, default: 14 },
  periodId: { type: Number, default: null },
})
const emit = defineEmits(['changed'])

const today = () => new Date().toISOString().slice(0, 10)
const adding = ref(null)
const form = ref({})
const busy = ref(false)
function open(item) {
  adding.value = item
  form.value = { date: today(), text: '', statusAfter: item.moveStatus === 'Planerad' ? 'Pagar' : '' }
}
async function save() {
  if (!form.value.text.trim()) return
  busy.value = true
  try {
    await api.post(`/api/competency/rows/${adding.value.rowId}/follow-ups`, {
      date: form.value.date || null,
      text: form.value.text,
      statusAfter: form.value.statusAfter || null,
    })
    toast(`Uppföljningen för ${adding.value.name} sparades.`)
    adding.value = null
    emit('changed')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const planLink = (i) => ({ path: `/person/${i.slug}/kompetensplan`, query: props.periodId ? { period: props.periodId } : {} })
const daysText = (i) => {
  const d = Math.round((new Date(i.followUpOn) - new Date(today())) / 86400000)
  if (d === 0) return 'i dag'
  return d < 0 ? `${-d} ${d === -1 ? 'dag' : 'dagar'} sedan` : `om ${d} ${d === 1 ? 'dag' : 'dagar'}`
}
</script>

<template>
  <section class="card">
    <header class="card-head">
      <Icon name="calendar" :size="16" />
      <h3>Att följa upp</h3>
      <span class="spacer" />
      <span class="muted small">Har passerat eller infaller inom {{ windowDays }} dagar</span>
    </header>
    <p v-if="!items.length" class="card-body muted">Inga uppföljningar just nu.</p>
    <ul v-else class="list">
      <li v-for="i in items" :key="i.rowId" class="item" :class="{ overdue: i.overdue }">
        <div class="when">
          <b>{{ fmtDate(i.followUpOn) }}</b>
          <span class="small" :class="i.overdue ? 'danger-text' : 'muted'">{{ daysText(i) }}</span>
        </div>
        <div class="what">
          <div>
            <RouterLink :to="planLink(i)" class="strong">{{ i.name }}</RouterLink>
            <span class="muted small"> · {{ i.teamName ?? 'Utan team' }}</span>
          </div>
          <div>
            {{ i.title }} <span class="num">{{ i.current }} → {{ i.target }}</span>
            <span class="badge">{{ moveStatusLabel(i.moveStatus) || 'Planerad' }}</span>
          </div>
          <p v-if="i.howText" class="small muted how">{{ i.howText }}</p>
          <p v-if="i.lastFollowUp" class="xs faint">Senast uppföljd {{ fmtDate(i.lastFollowUp) }}</p>
        </div>
        <button type="button" class="btn sm" @click="open(i)"><Icon name="plus" :size="14" /> Lägg till uppföljning</button>
      </li>
    </ul>

    <Modal v-if="adding" :title="`Uppföljning: ${adding.title} för ${adding.name}`" width="520px" @close="adding = null">
      <form class="stack" @submit.prevent="save">
        <label class="field">
          <span>Datum</span>
          <input v-model="form.date" type="date" class="input" />
        </label>
        <label class="field">
          <span>Vad har hänt?</span>
          <textarea v-model="form.text" class="input" rows="3" maxlength="2000" required placeholder="T.ex. Har gått kursen och parat två gånger." />
        </label>
        <label class="field">
          <span>Ny status</span>
          <select v-model="form.statusAfter" class="input">
            <option value="">Oförändrad ({{ moveStatusLabel(adding.moveStatus) || 'Planerad' }})</option>
            <option v-for="s in MOVE_STATUSES" :key="s.value" :value="s.value">{{ s.label }}</option>
          </select>
        </label>
        <p class="xs muted">Uppföljningen syns i planen för {{ adding.name }}, samordnare och admin.</p>
      </form>
      <template #footer>
        <button type="button" class="btn ghost" @click="adding = null">Avbryt</button>
        <button type="button" class="btn primary" :disabled="busy || !form.text.trim()" @click="save">Spara</button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
.list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.item {
  display: grid;
  grid-template-columns: 130px minmax(0, 1fr) auto;
  gap: var(--sp-3);
  align-items: start;
  padding: var(--sp-3) var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.item.overdue {
  box-shadow: inset 3px 0 0 var(--danger);
}
.when {
  display: flex;
  flex-direction: column;
}
.what {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.what .badge {
  margin-left: 6px;
}
.how {
  margin: 2px 0 0;
  overflow-wrap: anywhere;
}
.stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
@media (max-width: 767px) {
  .item {
    grid-template-columns: 1fr;
  }
}
</style>
