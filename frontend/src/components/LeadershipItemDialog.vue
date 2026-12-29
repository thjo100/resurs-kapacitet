<script setup>
// Ta upp i ledningsgruppen (v1.45): skicka in en ny punkt, eller ändra en befintlig. Används på sidan Ledningsgrupp och från
// uppdrag, team, personer och applikationer (då med kopplingen ifylld). Se docs/plan-ledningsgrupp.md.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { loadLeadership, store, toast, toastError } from '../store.js'
import { KINDS, meetingDay } from '../utils/leadership.js'
import { todayIso } from '../utils/lifecycle.js'
import Modal from './Modal.vue'

const props = defineProps({
  // Befintlig punkt att ändra. Null = ny.
  item: { type: Object, default: null },
  // Förifyllt för en ny punkt: { title, kind, background, link: { type, id, label }, suggestionKey }.
  preset: { type: Object, default: null },
})
const emit = defineEmits(['close', 'saved'])

const src = props.item ?? props.preset ?? {}
const form = reactive({
  title: src.title ?? '',
  kind: src.kind ?? 'Diskussion',
  background: src.background ?? '',
  minutes: src.minutes ?? null,
  private: !!src.private,
})
const link = src.link ?? null
const busy = ref(false)
const isOwner = computed(() => !!store.leadership?.isOwner)
const meeting = computed(() => store.leadership?.meeting)
const title = computed(() => (props.item ? 'Ändra punkten' : 'Ta upp i ledningsgruppen'))
const subtitle = computed(() =>
  props.item || !meeting.value ? '' : `Kommer med på nästa möte, ${meetingDay(meeting.value.date, todayIso())}.`,
)
// Den som skickat in en punkt till bara chefen kan göra den synlig, men inte göra en synlig punkt privat.
const canPrivate = computed(() => !isOwner.value && (!props.item || props.item.private))

async function save() {
  if (!form.title.trim()) return
  busy.value = true
  const body = {
    title: form.title,
    kind: form.kind,
    background: form.background,
    minutes: form.minutes ? Number(form.minutes) : null,
    linkType: link?.type ?? null,
    linkId: link?.id ?? null,
    private: canPrivate.value && form.private,
    suggestionKey: props.item ? null : (props.preset?.suggestionKey ?? null),
  }
  try {
    if (props.item) await api.put(`/api/leadership/items/${props.item.id}`, body)
    else {
      await api.post('/api/leadership/items', body)
      toast(body.private ? 'Skickat till chefen.' : 'Punkten finns nu på agendan.')
    }
    loadLeadership()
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
  <Modal :title="title" :subtitle="subtitle" width="540px" @close="emit('close')">
    <form class="stack" @submit.prevent="save">
      <label class="field">
        <span>Rubrik</span>
        <input v-model="form.title" class="input" maxlength="160" required placeholder="T.ex. Projekt Nova vill ha två utvecklare från februari" />
      </label>
      <div class="field">
        <span>Vad behövs?</span>
        <div class="segmented" role="group" aria-label="Vad behövs?">
          <button v-for="k in KINDS" :key="k.id" type="button" :aria-pressed="form.kind === k.id" :title="k.hint" @click="form.kind = k.id">{{ k.label }}</button>
        </div>
      </div>
      <label class="field">
        <span>Bakgrund (frivillig)</span>
        <textarea v-model="form.background" class="input" rows="3" maxlength="2000" placeholder="Vad gäller det, och vad vill du att ledningsgruppen gör?" />
      </label>
      <div class="two">
        <label class="field">
          <span>Tid som behövs (min)</span>
          <input v-model.number="form.minutes" class="input" type="number" min="0" max="240" step="5" placeholder="10" />
        </label>
        <div class="field">
          <span>Kopplat till</span>
          <p class="linked">{{ link ? `${link.type}: ${link.label ?? ''}` : 'Inget' }}</p>
        </div>
      </div>
      <div v-if="canPrivate" class="field">
        <span>Vem ser punkten</span>
        <div class="segmented" role="group" aria-label="Vem ser punkten">
          <button type="button" :aria-pressed="!form.private" @click="form.private = false">Ledningsgruppen</button>
          <button type="button" :aria-pressed="form.private" :disabled="item && !item.private" @click="form.private = true">Bara chefen (inför mötet)</button>
        </div>
        <p class="muted small">
          {{ form.private ? 'Bara chefen och du ser punkten. Chefen väljer om den ska tas upp i gruppen.' : 'Alla i ledningsgruppen ser punkten, ingen annan.' }}
        </p>
      </div>
      <p v-else class="muted small">Alla i ledningsgruppen ser punkten, ingen annan.</p>
    </form>
    <template #footer>
      <span class="spacer" />
      <button class="btn" type="button" @click="emit('close')">Avbryt</button>
      <button class="btn primary" type="button" :disabled="busy || !form.title.trim()" @click="save">{{ item ? 'Spara' : form.private ? 'Skicka till chefen' : 'Skicka in' }}</button>
    </template>
  </Modal>
</template>

<style scoped>
.two {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
.linked {
  padding: 8px 0;
  color: var(--text);
}
@media (max-width: 767px) {
  .two {
    grid-template-columns: 1fr;
  }
}
</style>
