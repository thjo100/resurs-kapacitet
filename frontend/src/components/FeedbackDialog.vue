<script setup>
// Ge förslag (v1.11): en ny funktion, en förbättring eller ett fel. Sidan man är på och versionen skickas med,
// så att admin ser sammanhanget. Inloggade ser sina egna förslag med status och svar under Mina förslag.
import { computed, onMounted, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api.js'
import { store, toast, toastError, loadFeedbackSummary } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { DESCRIPTION_MAX, FB_STATUS, KINDS, KIND_ICONS, KIND_ORDER, TITLE_MAX } from '../utils/feedback.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'

const emit = defineEmits(['close'])
const route = useRoute()

const tab = ref('ny')
const form = reactive({ kind: 'Funktion', title: '', description: '', name: '' })
const busy = ref(false)
const mine = ref(null)
const page = computed(() => route.fullPath)

const placeholders = {
  Funktion: 'Vad vill du kunna göra, och varför? Till exempel: Jag vill kunna se alla mina tidkoder på ett ställe när jag rapporterar tid.',
  Forbattring: 'Vad fungerar i dag, och vad skulle göra det bättre?',
  Fel: 'Vad hände, och vad hade du väntat dig? Skriv gärna vad du klickade på.',
}

async function loadMine() {
  if (!store.me) return
  try {
    mine.value = await api.get('/api/feedback/mine')
  } catch (e) {
    toastError(e)
  }
}
onMounted(loadMine)

async function send() {
  if (!form.title.trim()) return toast('Skriv en kort rubrik.', { type: 'error' })
  busy.value = true
  try {
    await api.post('/api/feedback', {
      kind: form.kind,
      title: form.title,
      description: form.description,
      page: page.value,
      name: store.me ? null : form.name,
    })
    toast('Tack! Förslaget är skickat.', { type: 'success' })
    Object.assign(form, { title: '', description: '' })
    loadFeedbackSummary()
    if (store.me) {
      await loadMine()
      tab.value = 'mina'
    } else emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal title="Ge förslag" subtitle="Tipsa om en ny funktion, en förbättring eller ett fel." width="600px" @close="emit('close')">
    <div v-if="store.me" class="segmented tabs" role="tablist" aria-label="Förslag">
      <button role="tab" :aria-selected="tab === 'ny'" :aria-pressed="tab === 'ny'" @click="tab = 'ny'"><Icon name="plus" :size="13" /> Nytt förslag</button>
      <button role="tab" :aria-selected="tab === 'mina'" :aria-pressed="tab === 'mina'" @click="tab = 'mina'">
        <Icon name="list" :size="13" /> Mina förslag<span v-if="mine?.length" class="count">{{ mine.length }}</span>
      </button>
    </div>

    <form v-if="tab === 'ny'" id="fb-form" class="stack" @submit.prevent="send">
      <div class="kinds" role="radiogroup" aria-label="Vad gäller det?">
        <label v-for="k in KIND_ORDER" :key="k" class="kind" :class="{ on: form.kind === k }">
          <input v-model="form.kind" type="radio" name="fb-kind" :value="k" class="sr-only" />
          <Icon :name="KIND_ICONS[k]" :size="16" />
          <span>{{ KINDS[k] }}</span>
        </label>
      </div>
      <label class="field">
        <span>Rubrik *</span>
        <input v-model="form.title" class="input" :maxlength="TITLE_MAX" required autofocus placeholder="Kort och tydligt, t.ex. Exportera uppdrag till PDF" />
      </label>
      <label class="field">
        <span>Beskrivning</span>
        <textarea v-model="form.description" class="input" rows="6" :maxlength="DESCRIPTION_MAX" :placeholder="placeholders[form.kind]" />
        <small v-if="form.description.length > DESCRIPTION_MAX - 400" class="faint xs">{{ form.description.length }} av {{ DESCRIPTION_MAX }} tecken</small>
      </label>
      <label v-if="!store.me" class="field">
        <span>Ditt namn, valfritt</span>
        <input v-model="form.name" class="input" maxlength="120" autocomplete="name" />
      </label>
      <p class="faint xs context">
        <Icon name="info" :size="12" />
        Skickas med: sidan du är på ({{ page }}) och version {{ store.version?.version ?? '–' }}.
        <template v-if="store.me"> Du följer förslaget under Mina förslag.</template>
        <template v-else> Logga in om du vill kunna följa förslaget.</template>
      </p>
    </form>

    <div v-else class="mine">
      <div v-if="mine === null" class="stack">
        <div v-for="i in 3" :key="i" class="skeleton" style="height: 56px" />
      </div>
      <div v-else-if="!mine.length" class="empty">
        <Icon name="lightbulb" :size="28" class="icon" />
        <h3>Inga förslag än</h3>
        <p>Dina förslag och svaren på dem visas här.</p>
      </div>
      <ul v-else class="mine-list">
        <li v-for="f in mine" :key="f.id" class="mine-item">
          <div class="mi-head">
            <span class="fb-st" :class="`fb-${f.status}`">{{ FB_STATUS[f.status] }}</span>
            <strong class="mi-title">{{ f.title }}</strong>
          </div>
          <span class="faint xs">
            {{ KINDS[f.kind] }} · {{ fmtDate(f.createdAt) }}<template v-if="f.doneInVersion"> · klar i version {{ f.doneInVersion }}</template>
          </span>
          <p v-if="f.reply" class="reply"><Icon name="message" :size="13" /> <span>{{ f.reply }}</span></p>
        </li>
      </ul>
    </div>

    <template #footer>
      <span class="spacer" />
      <button class="btn" type="button" @click="emit('close')">{{ tab === 'ny' ? 'Avbryt' : 'Stäng' }}</button>
      <button v-if="tab === 'ny'" class="btn primary" type="submit" form="fb-form" :disabled="busy"><Icon name="lightbulb" :size="16" /> Skicka förslaget</button>
    </template>
  </Modal>
</template>

<style scoped>
.tabs {
  margin-bottom: var(--sp-4);
}
.count {
  margin-left: 6px;
  padding: 0 6px;
  border-radius: var(--r-full);
  background: var(--surface-3);
  font-size: var(--fs-xs);
}
.kinds {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--sp-2);
}
.kind {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  min-height: 40px;
  padding: 6px 10px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
  color: var(--text-muted);
  font-weight: 600;
  cursor: pointer;
  transition:
    border-color var(--dur-1),
    background var(--dur-1),
    color var(--dur-1);
}
.kind:hover {
  border-color: var(--border-strong);
  color: var(--text);
}
.kind.on {
  border-color: var(--accent);
  background: var(--accent-soft);
  color: var(--accent);
}
.kind:has(:focus-visible) {
  outline: 2px solid var(--focus);
  outline-offset: 2px;
}
.context {
  display: flex;
  align-items: baseline;
  gap: 6px;
  margin: 0;
}
.mine-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.mine-item {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: var(--sp-3);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.mi-head {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  min-width: 0;
}
.mi-title {
  overflow-wrap: anywhere;
}
.reply {
  display: flex;
  gap: 6px;
  align-items: baseline;
  margin: 4px 0 0;
  padding: var(--sp-2) var(--sp-3);
  border-radius: var(--r-md);
  background: var(--accent-soft);
  white-space: pre-line;
}
.reply .icon {
  flex: none;
  color: var(--accent);
}
@media (max-width: 480px) {
  .kinds {
    grid-template-columns: 1fr;
  }
}
</style>
