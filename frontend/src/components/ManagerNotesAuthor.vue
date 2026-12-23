<script setup>
// Din info till medarbetarna (v1.38): funktionschefens egen info på Översikt, med vilka som bekräftat.
// Schemalagd info (framtida startdatum) syns bara här tills dagen kommer. Se docs/plan-info-fran-chefen.md.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError, usePref } from '../store.js'
import { fmtDateTime } from '../utils/format.js'
import { shortDate } from '../utils/absence.js'
import { emptyNote } from '../utils/managerNotes.js'
import { todayIso } from '../utils/lifecycle.js'
import { confirmDialog } from './dialogs.js'
import ManagerNoteCard from './ManagerNoteCard.vue'
import ManagerNoteDialog from './ManagerNoteDialog.vue'
import PersonPhoto from './PersonPhoto.vue'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

const data = ref(null)
const choices = usePref('oversikt.info.egen', {}, (v) => v && typeof v === 'object' && !Array.isArray(v))
const edit = ref(null)
const pastOpen = ref(false)
const showAll = ref({})

async function load() {
  try {
    data.value = await api.get('/api/info/authored')
  } catch {
    data.value = null
  }
}
onMounted(load)

const active = computed(() => (data.value?.notes ?? []).filter((n) => n.state !== 'Tidigare'))
const past = computed(() => (data.value?.notes ?? []).filter((n) => n.state === 'Tidigare'))
// Aktuell info med bekräftelse är utfälld så att chefen ser vilka som läst, annan info är hopfälld.
const isOpen = (n) => (typeof choices.value[n.id] === 'boolean' ? choices.value[n.id] : false)
const toggle = (n) => (choices.value = { ...choices.value, [n.id]: !isOpen(n) })
const waiting = (n) => n.recipients.filter((r) => r.hasAccount && !r.ackAt)
const noAccount = (n) => n.recipients.filter((r) => !r.hasAccount)

function openNew() {
  edit.value = emptyNote(todayIso())
}
function openEdit(n) {
  edit.value = { ...n, teamIds: [...n.teamIds] }
}
async function remove(n) {
  if (!(await confirmDialog({ title: 'Ta bort infon?', message: `"${n.title}" försvinner för alla, också under Tidigare info.`, confirmLabel: 'Ta bort', danger: true })))
    return
  try {
    await api.del(`/api/info/${n.id}`)
    toast('Infon är borttagen.')
    await load()
  } catch (e) {
    toastError(e)
  }
}
async function saved() {
  edit.value = null
  await load()
}
</script>

<template>
  <section v-if="data" class="mauthor" aria-labelledby="mauthor-title">
    <header class="mn-head">
      <h2 id="mauthor-title">Din info till medarbetarna</h2>
      <span class="muted small">{{ data.employeeCount }} medarbetare</span>
      <span class="spacer" />
      <button type="button" class="btn primary sm" :disabled="!data.employeeCount" @click="openNew"><Icon name="plus" :size="14" /> Ny info</button>
    </header>
    <p v-if="!data.employeeCount" class="muted small none">
      Du är inte satt som chef för någon än. Chefen sätts under Fakta på personsidan.
    </p>
    <p v-else-if="!active.length && !past.length" class="muted small none">
      Ingen info än. Det du skriver visas överst på Översikt för dina medarbetare.
    </p>

    <ManagerNoteCard v-for="n in active" :key="n.id" :note="n" :open="isOpen(n)" :dashed="n.state === 'Schemalagd'" @toggle="toggle(n)">
      <template v-if="n.state === 'Schemalagd'" #before-title><span class="chip">Schemalagd</span></template>
      <template #status>
        <span v-if="n.state !== 'Schemalagd' && !n.requireAck" class="muted small">Ingen bekräftelse</span>
      </template>
      <template #actions>
        <button type="button" class="btn ghost sm" @click="openEdit(n)">Ändra</button>
      </template>
      <template #extra>
        <p class="faint small to">Till {{ n.teamIds.length ? data.teams.filter((t) => n.teamIds.includes(t.id)).map((t) => t.name).join(', ') : 'alla dina medarbetare' }} ({{ n.recipientCount }})</p>
      </template>
      <template v-if="n.requireAck && n.state === 'Aktuell'" #footer>
        <div class="acks">
          <div class="ack-row">
            <b>{{ n.ackCount }} av {{ n.recipientCount - noAccount(n).length }} har bekräftat</b>
            <span class="bar" aria-hidden="true"><i :style="{ width: `${(n.ackCount / Math.max(1, n.recipientCount - noAccount(n).length)) * 100}%` }" /></span>
            <span class="spacer" />
            <span v-if="n.lastAckAt" class="muted">Senast: {{ n.lastAckName }} {{ fmtDateTime(n.lastAckAt) }}</span>
          </div>
          <div v-if="waiting(n).length" class="who">
            <span class="muted">Inte än:</span>
            <span v-for="r in showAll[n.id] ? waiting(n) : waiting(n).slice(0, 6)" :key="r.resourceId" class="person">
              <PersonPhoto :id="r.resourceId" :name="r.name" :version="r.photoVersion" :size="20" />
              <RouterLink :to="`/person/${r.slug}`">{{ r.name }}</RouterLink>
              <span v-if="r.absentUntil" class="chip away">Ledig till {{ shortDate(r.absentUntil) }}</span>
            </span>
            <button v-if="waiting(n).length > 6" type="button" class="link-btn" @click="showAll = { ...showAll, [n.id]: !showAll[n.id] }">
              {{ showAll[n.id] ? 'Visa färre' : `Visa alla ${waiting(n).length}` }}
            </button>
          </div>
          <div v-if="noAccount(n).length" class="muted">
            Saknar konto och kan inte bekräfta: {{ noAccount(n).map((r) => r.name).join(', ') }}
          </div>
        </div>
      </template>
    </ManagerNoteCard>

    <div v-if="past.length" class="past">
      <button type="button" class="past-toggle" :aria-expanded="pastOpen" aria-controls="mauthor-past" @click="pastOpen = !pastOpen">
        <Icon :name="pastOpen ? 'chevron-down' : 'chevron-right'" :size="16" />
        <b>Tidigare info</b>
        <span class="muted">{{ past.length }} st</span>
      </button>
      <Expander :open="pastOpen">
        <div id="mauthor-past" class="past-list">
          <ManagerNoteCard v-for="n in past" :key="n.id" :note="n" compact :open="isOpen(n)" @toggle="toggle(n)">
            <template #status>
              <span v-if="n.requireAck" class="muted small">{{ n.ackCount }} av {{ n.recipientCount }} bekräftade</span>
            </template>
            <template #actions>
              <button type="button" class="btn ghost sm" @click="openEdit(n)">Ändra</button>
              <button type="button" class="btn ghost icon sm" aria-label="Ta bort" title="Ta bort" @click="remove(n)"><Icon name="trash" :size="14" /></button>
            </template>
          </ManagerNoteCard>
        </div>
      </Expander>
    </div>

    <ManagerNoteDialog v-if="edit" :note="edit" :teams="data.teams" :employee-count="data.employeeCount" :employees="data.employees ?? []" @close="edit = null" @saved="saved" @removed="saved" />
  </section>
</template>

<style scoped>
.mauthor {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  margin-bottom: var(--sp-4);
}
.mn-head {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.mn-head h2 {
  font-size: var(--fs-lg);
  margin: 0;
}
.none {
  margin: 0;
}
.to {
  margin: 0;
  padding: 0 var(--sp-4) var(--sp-3);
}
.acks {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  width: 100%;
}
.ack-row {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.bar {
  width: 140px;
  height: 6px;
  border-radius: 3px;
  background: var(--surface-3);
  overflow: hidden;
}
.bar i {
  display: block;
  height: 100%;
  background: var(--occ-ok-bar);
}
.who {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
}
.person {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-full);
  padding: 2px 10px 2px 2px;
}
.away {
  background: var(--abs-soft);
  color: var(--abs);
}
.past {
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
}
.past-toggle {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  border: 0;
  background: transparent;
  padding: var(--sp-2) var(--sp-3);
  min-height: 44px;
  font: inherit;
  color: inherit;
  cursor: pointer;
}
.past-list {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  padding: 0 var(--sp-3) var(--sp-3);
}
</style>
