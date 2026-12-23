<script setup>
// Ny eller ändrad info från funktionschefen (v1.38): rubrik, text med formatering, länkar och bilder, nivå,
// period, vilka team och om medarbetarna ska bekräfta. Se docs/plan-info-fran-chefen.md.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { LEVELS } from '../utils/managerNotes.js'
import { confirmDialog } from './dialogs.js'
import ManagerNoteCard from './ManagerNoteCard.vue'
import Modal from './Modal.vue'
import RichEditor from './RichEditor.vue'

const props = defineProps({
  note: { type: Object, required: true },
  teams: { type: Array, default: () => [] },
  employeeCount: { type: Number, default: 0 },
  /** Alla som infon kan gå till (v1.39.1), med lag och om de har konto. */
  employees: { type: Array, default: () => [] },
})
const emit = defineEmits(['close', 'saved', 'removed'])

const form = reactive({ ...props.note, teamIds: [...(props.note.teamIds ?? [])] })
const busy = ref(false)
const preview = ref(false)
const reached = computed(() => props.employees.filter((e) => !form.teamIds.length || form.teamIds.includes(e.teamId)))
const recipients = computed(() =>
  props.employees.length
    ? reached.value.length
    : form.teamIds.length
      ? props.teams.filter((t) => form.teamIds.includes(t.id)).reduce((s, t) => s + t.count, 0)
      : props.employeeCount,
)
const withoutAccount = computed(() => reached.value.filter((e) => !e.hasAccount))
const showWho = ref(false)

async function uploadImage(file) {
  if (file.size > 3 * 1024 * 1024) {
    toastError(new Error('Bilden är för stor (högst 3 MB).'))
    return null
  }
  try {
    const res = await api.post('/api/info/images', file)
    return res.url
  } catch (e) {
    toastError(e)
    return null
  }
}

async function save() {
  busy.value = true
  const body = {
    title: form.title,
    bodyHtml: form.bodyHtml,
    level: form.level,
    startDate: form.startDate,
    endDate: form.endDate,
    teamIds: form.teamIds,
    requireAck: form.requireAck,
  }
  try {
    if (form.id) await api.put(`/api/info/${form.id}`, body)
    else await api.post('/api/info', body)
    toast(form.id ? 'Infon är sparad.' : 'Infon är publicerad.')
    emit('saved')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function remove() {
  if (!(await confirmDialog({ title: 'Ta bort infon?', message: `"${form.title}" försvinner för alla, också under Tidigare info.`, confirmLabel: 'Ta bort', danger: true })))
    return
  try {
    await api.del(`/api/info/${form.id}`)
    toast('Infon är borttagen.')
    emit('removed')
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <Modal :title="form.id ? 'Ändra info' : 'Ny info till dina medarbetare'" width="820px" @close="emit('close')">
    <div class="stack">
      <label class="field"><span>Rubrik</span><input v-model="form.title" class="input" maxlength="160" placeholder="T.ex. Ny rutin för driftstörningar under julen" /></label>
      <div class="field">
        <span>Text</span>
        <RichEditor v-model="form.bodyHtml" label="Text" :upload-image="uploadImage" placeholder="Skriv infon. Bilder kan läggas till med Bild eller klistras in." />
      </div>
      <fieldset class="field levels">
        <legend>Nivå</legend>
        <label v-for="l in LEVELS" :key="l.key" class="level" :class="[`lv-${l.key}`, { on: form.level === l.key }]">
          <input v-model="form.level" type="radio" name="mnote-level" :value="l.key" class="sr-only" />
          <span class="lvl" :class="`lvl-${l.key}`"><span aria-hidden="true">{{ l.mark }}</span> {{ l.label }}</span>
          <span class="small muted">{{ l.hint }}</span>
        </label>
      </fieldset>
      <div class="three">
        <label class="field"><span>Visas från</span><input v-model="form.startDate" class="input" type="date" /></label>
        <label class="field"><span>Visas till</span><input v-model="form.endDate" class="input" type="date" :min="form.startDate" /></label>
      </div>
      <fieldset v-if="teams.length > 1" class="field teams">
        <legend>Till (inget valt = alla dina medarbetare)</legend>
        <label v-for="t in teams" :key="t.id" class="checkbox small">
          <input v-model="form.teamIds" type="checkbox" :value="t.id" /> {{ t.name }} ({{ t.count }})
        </label>
      </fieldset>
      <div class="who small">
        <p class="muted to">
          Går till {{ recipients }} {{ form.teamIds.length ? 'medarbetare i valda team' : 'medarbetare, alla där du är satt som chef' }}.
          <button v-if="reached.length" type="button" class="link-btn" :aria-expanded="showWho" @click="showWho = !showWho">
            {{ showWho ? 'Dölj vilka' : 'Visa vilka' }}
          </button>
        </p>
        <p v-if="showWho" class="names">
          <template v-for="(e, i) in reached" :key="e.resourceId">
            <RouterLink :to="`/person/${e.slug}`" target="_blank">{{ e.name }}</RouterLink><span v-if="!e.hasAccount" class="faint"> (saknar konto)</span><span v-if="i < reached.length - 1">, </span>
          </template>
        </p>
        <p v-if="withoutAccount.length" class="faint to">
          {{ withoutAccount.length }} saknar konto som är kopplat till personen och ser inte infon förrän de har det.
        </p>
        <p class="faint to">Saknas någon? Chefen väljs på varje personsida under Fakta › Chef.</p>
      </div>
      <label class="checkbox ack">
        <input v-model="form.requireAck" type="checkbox" />
        <span><b>Be om bekräftelse</b> <span class="muted">Medarbetarna får knappen Jag har läst, och du ser vilka som läst.</span></span>
      </label>
      <div v-if="preview" class="preview">
        <p class="small muted">Så här ser medarbetarna infon:</p>
        <ManagerNoteCard :note="{ ...form, id: 0, title: form.title || 'Rubrik' }" open>
          <template v-if="form.requireAck" #footer>
            <span class="muted">Du vill att de bekräftar att de har läst.</span><span class="spacer" /><button type="button" class="btn primary sm" disabled>Jag har läst</button>
          </template>
        </ManagerNoteCard>
      </div>
    </div>
    <template #footer>
      <button v-if="form.id" type="button" class="btn danger ghost" @click="remove">Ta bort</button>
      <span class="spacer" />
      <span class="small muted hint">Ingen ser infon förrän Visas från.</span>
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="button" class="btn" :aria-pressed="preview" @click="preview = !preview">{{ preview ? 'Dölj förhandsvisning' : 'Förhandsgranska' }}</button>
      <button type="button" class="btn primary" :disabled="busy || !form.title.trim()" @click="save">{{ form.id ? 'Spara' : 'Publicera' }}</button>
    </template>
  </Modal>
</template>

<style scoped>
.levels {
  border: 0;
  padding: 0;
  margin: 0;
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: var(--sp-2);
}
.levels legend {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 4px;
}
.level {
  display: flex;
  flex-direction: column;
  gap: 4px;
  border: 1px solid var(--border-strong);
  border-radius: var(--r-md);
  padding: var(--sp-2) var(--sp-3);
  cursor: pointer;
}
.level:focus-within {
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.level.on {
  border: 2px solid var(--accent);
  background: var(--accent-soft);
}
.level.on.lv-Viktigt {
  border-color: var(--occ-near-bar);
  background: var(--occ-near-bg);
}
.level.on.lv-Kritiskt {
  border-color: var(--danger);
  background: var(--danger-soft);
}
.lvl {
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border-radius: var(--r-full);
  padding: 1px 8px;
  font-size: var(--fs-xs);
  font-weight: 700;
  background: var(--accent-soft);
  color: var(--accent);
}
.lvl-Viktigt {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.lvl-Kritiskt {
  background: var(--surface);
  color: var(--danger);
}
.three {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
.teams {
  border: 0;
  padding: 0;
  margin: 0;
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-2) var(--sp-4);
  flex-direction: row;
}
.teams legend {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 4px;
  width: 100%;
}
.to {
  margin: 0;
}
.who {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.names {
  margin: 0;
  line-height: 1.7;
}
.ack {
  background: var(--surface-2);
  padding: var(--sp-2) var(--sp-3);
  border-radius: var(--r-md);
  align-items: flex-start;
}
.preview {
  border-top: 1px dashed var(--border);
  padding-top: var(--sp-2);
}
.hint {
  margin-right: var(--sp-2);
}
@media (max-width: 640px) {
  .levels,
  .three {
    grid-template-columns: 1fr;
  }
  .hint {
    display: none;
  }
}
</style>
