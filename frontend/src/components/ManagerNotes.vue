<script setup>
// Info från din chef (v1.38): överst på Översikt för personerna där ett konto med tilläggsrollen Funktionschef är
// satt som chef. Kritiskt först, sedan Viktigt, sedan Info. Jag har läst finns bara när chefen bett om det.
// Info vars slutdatum passerat ligger kvar under Tidigare info. Se docs/plan-info-fran-chefen.md.
import { computed, onMounted, ref, watch } from 'vue'
import { api } from '../api.js'
import { store, toastError, usePref } from '../store.js'
import { fmtDateTime } from '../utils/format.js'
import { plainText } from '../utils/richtext.js'
import { isOpen, searchNotes } from '../utils/managerNotes.js'
import ManagerNoteCard from './ManagerNoteCard.vue'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

const data = ref(null)
const choices = usePref('oversikt.info', {}, (v) => v && typeof v === 'object' && !Array.isArray(v))
const pastOpen = ref(false)
const query = ref('')
const busy = ref(null)

async function load() {
  if (!store.me) return
  try {
    data.value = await api.get('/api/info/mine')
  } catch {
    data.value = null
  }
}
onMounted(load)
watch(() => store.me?.id, load)

const current = computed(() => data.value?.current ?? [])
const past = computed(() => searchNotes(data.value?.past ?? [], query.value, plainText))
const pastCount = computed(() => data.value?.past.length ?? 0)

function toggle(note) {
  choices.value = { ...choices.value, [note.id]: !isOpen(note, choices.value) }
}

async function ack(note) {
  busy.value = note.id
  try {
    const res = await api.post(`/api/info/${note.id}/ack`)
    note.ackAt = res.ackAt
    // Bekräftad info fälls ihop, om man inte själv valt något annat.
    const { [note.id]: _, ...rest } = choices.value
    choices.value = rest
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = null
  }
}
</script>

<template>
  <section v-if="current.length || pastCount" class="mnotes" aria-labelledby="mnotes-title">
    <header class="mn-head">
      <h2 id="mnotes-title">Från din chef</h2>
      <span v-if="data.managerName" class="muted small">{{ data.managerName }}, funktionschef</span>
    </header>

    <ManagerNoteCard
      v-for="n in current"
      :key="n.id"
      :note="n"
      :open="isOpen(n, choices)"
      @toggle="toggle(n)"
    >
      <template v-if="n.requireAck" #footer>
        <span v-if="n.ackAt" class="acked"><Icon name="check" :size="14" /> Du bekräftade {{ fmtDateTime(n.ackAt) }}</span>
        <template v-else>
          <span class="muted">{{ data.managerName ?? 'Chefen' }} vill att du bekräftar att du har läst.</span>
          <span class="spacer" />
          <button type="button" class="btn primary sm" :disabled="busy === n.id" @click="ack(n)">Jag har läst</button>
        </template>
      </template>
    </ManagerNoteCard>

    <div v-if="pastCount" class="past">
      <div class="past-head">
        <button type="button" class="past-toggle" :aria-expanded="pastOpen" aria-controls="mnotes-past" @click="pastOpen = !pastOpen">
          <Icon :name="pastOpen ? 'chevron-down' : 'chevron-right'" :size="16" />
          <b>Tidigare info</b>
          <span class="muted">{{ pastCount }} st</span>
        </button>
        <span class="spacer" />
        <input v-if="pastOpen" v-model="query" class="input sm search" type="search" placeholder="Sök i tidigare info …" aria-label="Sök i tidigare info" />
      </div>
      <Expander :open="pastOpen">
        <div id="mnotes-past" class="past-list">
          <ManagerNoteCard
            v-for="n in past"
            :key="n.id"
            :note="n"
            compact
            :open="choices[n.id] === true"
            @toggle="choices = { ...choices, [n.id]: !(choices[n.id] === true) }"
          >
            <template #status>
              <span v-if="n.requireAck && n.ackAt" class="acked small"><Icon name="check" :size="14" /> Bekräftad</span>
              <span v-else-if="n.requireAck" class="not-acked small">Inte bekräftad</span>
            </template>
            <template v-if="n.requireAck && !n.ackAt" #footer>
              <span class="muted">{{ data.managerName ?? 'Chefen' }} bad dig bekräfta att du har läst.</span>
              <span class="spacer" />
              <button type="button" class="btn primary sm" :disabled="busy === n.id" @click="ack(n)">Jag har läst</button>
            </template>
          </ManagerNoteCard>
          <p v-if="!past.length" class="muted small none">Ingen tidigare info matchar sökningen.</p>
        </div>
      </Expander>
    </div>
  </section>
</template>

<style scoped>
.mnotes {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  margin-bottom: var(--sp-4);
}
.mn-head {
  display: flex;
  align-items: baseline;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.mn-head h2 {
  font-size: var(--fs-lg);
  margin: 0;
}
.acked {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: var(--success);
  font-weight: 600;
}
.not-acked {
  color: var(--danger);
  font-weight: 600;
}
.past {
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
}
.past-head {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-3);
  min-height: 44px;
}
.past-toggle {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  border: 0;
  background: transparent;
  padding: 0;
  font: inherit;
  color: inherit;
  cursor: pointer;
}
.search {
  width: 220px;
  max-width: 50%;
}
.past-list {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  padding: 0 var(--sp-3) var(--sp-3);
}
.none {
  margin: 0;
}
</style>
