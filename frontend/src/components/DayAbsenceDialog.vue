<script setup>
// Borta i dag (v1.41): anmäl att du, eller någon du är chef eller teamledare för, är borta i dag. Ingen orsak, bara
// del av dagen, när personen är tillbaka och ett frivilligt meddelande till teamet. Se docs/plan-franvaro-idag.md.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { loadAbsenceInbox, toast, toastError } from '../store.js'
import { dayAbsences, loadDayAbsences } from '../dayAbsences.js'
import { PARTS, longDate, nextWorkday } from '../utils/absenceToday.js'
import { addDays } from '../utils/holidays.js'
import Modal from './Modal.vue'

const emit = defineEmits(['close', 'saved'])

const today = computed(() => dayAbsences.today)
const people = computed(() => dayAbsences.reportable)
const busyIds = computed(() => new Set(dayAbsences.items.map((d) => d.resourceId)))
const form = reactive({
  resourceId: (people.value.find((p) => p.self) ?? (people.value.length === 1 ? people.value[0] : null))?.id ?? null,
  part: 'HelaDagen',
  back: 'tomorrow', // tomorrow | date | unknown
  date: '',
  message: '',
})
const busy = ref(false)
const tomorrow = computed(() => (today.value ? nextWorkday(today.value) : ''))
const minDate = computed(() => (today.value ? addDays(today.value, 1) : ''))
const maxDate = computed(() => (today.value ? addDays(today.value, 60) : ''))
const already = computed(() => busyIds.value.has(form.resourceId))
const returnDate = computed(() => (form.back === 'tomorrow' ? tomorrow.value : form.back === 'date' ? form.date : null))
const valid = computed(
  () => form.resourceId && !already.value && (form.back !== 'date' || (form.date >= minDate.value && form.date <= maxDate.value)),
)
const self = computed(() => people.value.find((p) => p.id === form.resourceId)?.self)

async function save() {
  if (!valid.value) return
  busy.value = true
  try {
    await api.post('/api/day-absences', {
      resourceId: form.resourceId,
      part: form.part,
      returnDate: returnDate.value,
      message: form.message.trim() || null,
    })
    const name = people.value.find((p) => p.id === form.resourceId)?.name
    toast(self.value ? 'Du är anmäld som borta i dag' : `${name} är anmäld som borta i dag`)
    await loadDayAbsences()
    loadAbsenceInbox()
    emit('saved')
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal title="Borta i dag" :subtitle="today ? longDate(today) : ''" width="520px" @close="emit('close')">
    <div class="stack">
      <label v-if="people.length > 1" class="field">
        <span>Vem</span>
        <select v-model="form.resourceId" class="input">
          <option v-if="!form.resourceId" :value="null" disabled>Välj person</option>
          <option v-for="p in people" :key="p.id" :value="p.id">{{ p.name }}{{ p.self ? ' (du)' : '' }}</option>
        </select>
      </label>
      <p v-if="already" class="note warn small">Personen är redan anmäld som borta i dag.</p>

      <div class="field">
        <span id="dab-part">Del av dagen</span>
        <div class="segmented" role="group" aria-labelledby="dab-part">
          <button v-for="p in PARTS" :key="p.id" type="button" :aria-pressed="form.part === p.id" @click="form.part = p.id">{{ p.label }}</button>
        </div>
      </div>

      <div class="field">
        <span id="dab-back">Åter</span>
        <div class="segmented" role="group" aria-labelledby="dab-back">
          <button type="button" :aria-pressed="form.back === 'tomorrow'" @click="form.back = 'tomorrow'">
            {{ form.part === 'Formiddag' ? 'I eftermiddag' : tomorrow === minDate ? 'I morgon' : `${longDate(tomorrow, today)}` }}
          </button>
          <button type="button" :aria-pressed="form.back === 'date'" @click="form.back = 'date'">Välj datum</button>
          <button type="button" :aria-pressed="form.back === 'unknown'" @click="form.back = 'unknown'">Vet inte än</button>
        </div>
        <input
          v-if="form.back === 'date'"
          v-model="form.date"
          class="input date"
          type="date"
          :min="minDate"
          :max="maxDate"
          aria-label="Första dagen tillbaka"
        />
      </div>

      <label class="field">
        <span>Meddelande till teamet (frivilligt)</span>
        <textarea v-model="form.message" class="input" rows="2" maxlength="200" placeholder="T.ex. Stäm av releasen med Erik" />
      </label>
      <p class="note warn small">Skriv inte varför du är borta. Alla inloggade ser meddelandet.</p>
      <p class="note small">
        Chefen och teamledaren får en notis. Sjukfrånvaro mejlar du enligt instruktionerna på intranätet. Vård av barn räcker det att anmäla här.
      </p>
    </div>
    <template #footer>
      <span class="spacer" />
      <button class="btn" @click="emit('close')">Avbryt</button>
      <button class="btn away-btn" :disabled="busy || !valid" @click="save">Anmäl</button>
    </template>
  </Modal>
</template>

<style scoped>
.date {
  margin-top: var(--sp-2);
  max-width: 200px;
}
.note {
  margin: 0;
  border-left: 3px solid var(--accent);
  background: var(--accent-soft);
  padding: var(--sp-2) var(--sp-3);
  border-radius: 4px;
}
.note.warn {
  border-color: var(--occ-near-bar);
  background: var(--occ-near-bg);
}
.away-btn {
  background: var(--away);
  border-color: var(--away);
  color: var(--on-away);
  font-weight: 600;
}
.away-btn:disabled {
  opacity: 0.5;
}
</style>
