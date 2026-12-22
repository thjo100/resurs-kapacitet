<script setup>
// Starta checklista (v1.39): Börjar eller Slutar för en person som finns, eller Börjar för en ny person (admin). Det som redan
// är angivet på personen är låst, så att checklistan aldrig skriver över personsidan. Tomma fält går att fylla i.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { isAdmin, loadPlanning, store, toast, toastError } from '../store.js'
import { todayIso } from '../utils/lifecycle.js'
import { RESOURCE_TYPES } from '../utils/format.js'
import { KINDS, addDays, day, offsetText, pickPeople, roleLabel, templateFor } from '../utils/checklists.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'

const props = defineProps({
  kinds: { type: Array, default: () => ['Borjar'] },
  resourceId: { type: Number, default: null },
})
const emit = defineEmits(['close', 'started'])
const today = todayIso()

const kind = ref(props.kinds[0])
const options = ref(null)
const mode = ref('finns')
const personId = ref(props.resourceId)
const picking = ref(!props.resourceId)
const query = ref('')
const form = ref({ name: '', teamId: '', role: '', type: 'Intern', date: '', managerUserId: '', templateId: null })
const showAll = ref(false)
const busy = ref(false)

watch(
  kind,
  async (k) => {
    options.value = null
    try {
      options.value = await api.get(`/api/checklists/options?kind=${k}`)
    } catch (e) {
      toastError(e)
      emit('close')
    }
  },
  { immediate: true },
)

const slutar = computed(() => kind.value === 'Slutar')
const person = computed(() => (mode.value === 'finns' ? (options.value?.people.find((p) => p.id === personId.value) ?? null) : null))
const people = computed(() => pickPeople(options.value?.people ?? [], query.value))
const suggestedCount = computed(() => (query.value.trim() ? 0 : people.value.filter((p) => p.suggested).length))
const type = computed(() => person.value?.type ?? form.value.type)
// Startdatumet är låst när det finns på personen. För Slutar är personens slutdatum bara ett förslag.
const lockedDate = computed(() => (!slutar.value && person.value?.startDate) || null)
const date = computed(() => lockedDate.value ?? form.value.date)
const template = computed(() => options.value?.templates.find((t) => t.id === form.value.templateId) ?? null)
const rows = computed(() => [...(template.value?.tasks ?? [])].sort((a, b) => a.offsetDays - b.offsetDays))

watch([options, type], () => (form.value.templateId = templateFor(options.value?.templates ?? [], type.value)?.id ?? null))
watch([person, kind], () => (form.value.date = (slutar.value ? person.value?.endDate : person.value?.startDate) ?? ''))

function choose(p) {
  personId.value = p.id
  picking.value = false
  query.value = ''
}
const why = (p) => [p.role, p.teamName, p.startDate > today ? `börjar ${day(p.startDate, today)}` : null, slutar.value && p.endDate ? `slutar ${day(p.endDate, today)}` : null, !slutar.value && !p.hasAccount ? 'saknar konto' : null, p.hasOpen ? 'har en checklista' : null].filter(Boolean).join(' · ')

const ready = computed(() => !!template.value && !!date.value && (mode.value === 'ny' ? !!form.value.name.trim() : !!person.value && !person.value.hasOpen))

async function save() {
  busy.value = true
  const f = form.value
  try {
    const list = await api.post('/api/checklists', {
      kind: kind.value,
      date: date.value,
      templateId: f.templateId,
      resourceId: person.value?.id ?? null,
      newName: mode.value === 'ny' ? f.name : null,
      teamId: f.teamId || null,
      role: f.role || null,
      type: mode.value === 'ny' ? f.type : null,
      managerUserId: f.managerUserId || null,
    })
    toast(`Checklistan ${KINDS[list.kind]} för ${list.name} är startad.`, { type: 'success' })
    loadPlanning(store.year, { silent: true })
    emit('started', list)
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="`Starta checklista: ${KINDS[kind]}`" :subtitle="slutar ? 'Uppgifterna får datum från sista dagen.' : 'Uppgifterna får datum från första dagen.'" width="860px" @close="emit('close')">
    <p v-if="!options" class="muted">Laddar…</p>
    <div v-else class="stack">
      <div v-if="kinds.length > 1 || options.canCreatePerson" class="row wrap">
        <div v-if="kinds.length > 1" class="segmented" role="group" aria-label="Typ av checklista">
          <button v-for="k in kinds" :key="k" type="button" :aria-pressed="kind === k" @click="kind = k">{{ KINDS[k] }}</button>
        </div>
        <div v-if="options.canCreatePerson && !resourceId" class="segmented" role="group" aria-label="Person">
          <button type="button" :aria-pressed="mode === 'finns'" @click="mode = 'finns'">Person som finns</button>
          <button type="button" :aria-pressed="mode === 'ny'" @click="mode = 'ny'">Ny person</button>
        </div>
      </div>

      <template v-if="mode === 'finns'">
        <div v-if="person && !picking" class="chosen">
          <div>
            <strong>{{ person.name }}</strong>
            <div class="muted small">{{ why(person) }}</div>
          </div>
          <span class="spacer" />
          <button v-if="!resourceId" class="btn sm" type="button" @click="picking = true">Byt person</button>
        </div>
        <div v-else class="picker">
          <label class="field">
            <span>Person</span>
            <input v-model="query" class="input" type="search" placeholder="Sök namn, roll eller team…" autocomplete="off" />
          </label>
          <ul class="plist" role="list">
            <li v-if="suggestedCount" class="hint">{{ slutar ? 'Har ett slutdatum men ingen checklista' : 'Börjar eller saknar konto, och har ingen checklista' }}</li>
            <template v-for="(p, i) in people" :key="p.id">
              <li v-if="suggestedCount && i === suggestedCount" class="hint">Övriga</li>
              <li><button type="button" @click="choose(p)"><strong>{{ p.name }}</strong> <span class="muted small">{{ why(p) }}</span></button></li>
            </template>
            <li v-if="!people.length" class="hint">Ingen matchar.</li>
          </ul>
        </div>
      </template>
      <label v-else class="field">
        <span>Namn *</span>
        <input v-model="form.name" class="input" maxlength="100" autocomplete="off" />
      </label>

      <template v-if="person || mode === 'ny'">
        <p v-if="person?.hasOpen" class="note warn small">
          {{ person.name }} har redan en öppen checklista. <RouterLink :to="`/person/${person.slug}#checklista`" @click="emit('close')">Öppna den</RouterLink>
        </p>
        <div class="form-grid">
          <label class="field">
            <span>{{ slutar ? 'Sista dagen *' : 'Första dagen *' }} <Icon v-if="lockedDate" name="lock" :size="12" /></span>
            <input v-if="lockedDate" class="input" :value="day(lockedDate, today)" disabled />
            <input v-else v-model="form.date" class="input" type="date" :min="slutar ? today : undefined" />
          </label>
          <template v-if="!slutar">
            <label class="field">
              <span>Team <Icon v-if="person?.teamId" name="lock" :size="12" /></span>
              <input v-if="person && (person.teamId || !isAdmin)" class="input" :value="person.teamName ?? 'Inget team'" disabled />
              <select v-else v-model="form.teamId" class="input"><option value="">Inget team</option><option v-for="t in options.teams" :key="t.id" :value="t.id">{{ t.name }}</option></select>
            </label>
            <label class="field">
              <span>Roll <Icon v-if="person?.role" name="lock" :size="12" /></span>
              <input v-if="person && (person.role || !isAdmin)" class="input" :value="person.role ?? 'Ingen roll'" disabled />
              <input v-else v-model="form.role" class="input" maxlength="100" placeholder="T.ex. Systemutvecklare" />
            </label>
            <label class="field">
              <span>Anställning <Icon v-if="person" name="lock" :size="12" /></span>
              <input v-if="person" class="input" :value="`${RESOURCE_TYPES[person.type]} · ${person.employmentPercent} %`" disabled />
              <select v-else v-model="form.type" class="input"><option v-for="(label, k) in RESOURCE_TYPES" :key="k" :value="k">{{ label }}</option></select>
            </label>
            <label class="field">
              <span>Chef <Icon v-if="person?.managerName" name="lock" :size="12" /></span>
              <input v-if="person?.managerName" class="input" :value="person.managerName" disabled />
              <select v-else v-model="form.managerUserId" class="input"><option value="">Välj senare</option><option v-for="m in options.managers" :key="m.id" :value="m.id">{{ m.name }}</option></select>
            </label>
          </template>
          <label class="field">
            <span>Checklista</span>
            <select v-model="form.templateId" class="input"><option v-for="t in options.templates" :key="t.id" :value="t.id">{{ t.name }} ({{ t.tasks.length }} uppgifter)</option></select>
          </label>
        </div>

        <p v-if="slutar" class="note small">
          Datumet syns först bara för {{ person?.name }}, chefen, planerare och admin. När du väljer Berätta för teamet på personsidan ser alla det.
          Kontot i PULS stängs av dagen efter sista dagen. Skriv inget skäl till att någon slutar.
        </p>
        <p v-else-if="person" class="note small">
          <Icon name="lock" :size="12" /> betyder att det redan är angivet på personsidan. Checklistan skriver inte över det.
          <template v-if="isAdmin">Ändra det under <RouterLink to="/admin/resurser" @click="emit('close')">Admin › Resurser</RouterLink>.</template>
          <template v-else-if="!lockedDate">Första dagen sparas bara i checklistan. Admin sätter startdatumet på personen.</template>
        </p>

        <div v-if="template" class="table-wrap">
          <table class="table">
            <thead><tr><th>Uppgift</th><th>Ansvarig</th><th class="num">Dag</th><th>Datum</th></tr></thead>
            <tbody>
              <tr v-for="t in showAll ? rows : rows.slice(0, 4)" :key="t.id">
                <td>{{ t.title }} <span v-if="t.checkKey" class="badge auto">Automatisk</span></td>
                <td>{{ roleLabel(t.role) }}</td>
                <td class="num">{{ offsetText(t.offsetDays) }}</td>
                <td class="nowrap">{{ date ? day(addDays(date, t.offsetDays), today) : '–' }}</td>
              </tr>
            </tbody>
          </table>
          <button v-if="rows.length > 4" type="button" class="btn ghost sm" @click="showAll = !showAll">{{ showAll ? 'Visa färre' : `Visa ${rows.length - 4} till` }}</button>
        </div>
      </template>
    </div>
    <template #footer>
      <button class="btn" type="button" @click="emit('close')">Avbryt</button>
      <button class="btn primary" type="button" :disabled="busy || !ready" @click="save">Starta checklistan</button>
    </template>
  </Modal>
</template>

<style scoped>
.chosen {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  padding: var(--sp-3);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.picker {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.plist {
  margin: 0;
  padding: 0;
  list-style: none;
  max-height: 260px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.plist button {
  width: 100%;
  min-height: 40px;
  padding: var(--sp-2) var(--sp-3);
  border: 0;
  background: none;
  font: inherit;
  color: inherit;
  text-align: left;
  cursor: pointer;
}
.plist button:hover,
.plist button:focus-visible {
  background: var(--accent-soft);
}
.hint {
  padding: var(--sp-2) var(--sp-3);
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.note {
  margin: 0;
  padding: var(--sp-2) var(--sp-3);
  border-left: 3px solid var(--accent);
  border-radius: var(--r-sm);
  background: var(--accent-soft);
}
.note.warn {
  border-color: var(--occ-near-bar);
  background: var(--occ-near-bg);
}
.badge.auto {
  background: var(--accent-soft);
  color: var(--accent);
}
.input:disabled {
  background: var(--surface-2);
  color: var(--text-muted);
}
</style>
