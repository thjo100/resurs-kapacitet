<script setup>
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { store, loadPlanning, toast, toastError, assignmentAllocatedTotal } from '../store.js'
import { STATUS, STATUS_ORDER, fmt } from '../utils/format.js'
import { checkTimeCodes, DESCRIPTION_MAX, objectWord } from '../utils/timecode.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import TimeCode from './TimeCode.vue'
import ContactInput from './ContactInput.vue'

const props = defineProps({
  assignment: { type: Object, default: null },
  defaults: { type: Object, default: () => ({}) },
})
const emit = defineEmits(['close', 'saved', 'removed'])

const isNew = computed(() => !props.assignment?.id)
const a = props.assignment ?? {}
const form = reactive({
  name: a.name ?? props.defaults.name ?? '',
  objectId: a.objectId ?? props.defaults.objectId ?? null,
  estimatedHours: a.estimatedHours ?? props.defaults.estimatedHours ?? 0,
  status: a.status ?? props.defaults.status ?? 'Backlogg',
  startDate: a.startDate ?? null,
  endDate: a.endDate ?? null,
  requester: a.requester ?? '',
  responsible: a.responsible ?? '',
  description: a.description ?? '',
})
// Tidkoder: oftast en, ibland flera. En tom rad visas för nya uppdrag.
// Beskrivningen (fältet label) är en del av tidkoden och är tom tills man skriver en (v1.14.2).
// Anteckningen (fältet description, v1.12) behövs sällan, så den visas bara när den finns eller när man klickar fram den.
const emptyCode = () => ({ projKod: '', vhtKod: '', specKod: '', label: '', description: '', showDescription: false, isDefault: false })
const codes = ref((a.timeCodes ?? []).map((c) => ({ ...c, label: c.label ?? '', description: c.description ?? '', showDescription: !!c.description })))
function toggleDescription(c) {
  c.showDescription = !c.showDescription
  if (!c.showDescription) c.description = ''
}
if (!codes.value.length) codes.value.push({ ...emptyCode(), isDefault: true })
const appIds = ref([...(a.applicationIds ?? props.defaults.applicationIds ?? [])])
const addApp = ref('')
const otherCodes = computed(() =>
  (store.planning?.assignments ?? [])
    .filter((x) => x.id !== props.assignment?.id)
    .flatMap((x) => (x.timeCodes ?? []).map((c) => ({ ...c, assignmentName: x.name }))),
)
const check = computed(() => checkTimeCodes(codes.value, otherCodes.value))
const shownCodes = computed(() => codes.value.filter((c) => c.projKod || c.vhtKod || c.specKod))
const preview = computed(() => (check.value.ok ? check.value.codes : []))
// Utan egen tidkod gäller grund-tidkoden från objektet (v1.12).
const objectCode = computed(() => {
  const o = (store.planning?.objects ?? []).find((x) => x.id === form.objectId)
  return o?.timeCode ? o : null
})
const apps = computed(() => store.planning?.applications ?? [])
// Förslag utöver kontaktpersonerna (v1.14): tidigare beställare och personerna (resurserna) som ansvariga.
const requesters = computed(() => (store.planning?.assignments ?? []).map((x) => x.requester).filter(Boolean))
const people = computed(() => (store.planning?.resources ?? []).filter((r) => r.isActive).map((r) => r.name))
const appName = (id) => apps.value.find((x) => x.id === id)?.name ?? '?'
const appSlug = (id) => apps.value.find((x) => x.id === id)?.slug
const addable = computed(() => apps.value.filter((x) => !appIds.value.includes(x.id) && x.isActive))
function setDefault(i) {
  codes.value.forEach((c, j) => (c.isDefault = i === j))
}
function removeCode(i) {
  const wasDefault = codes.value[i].isDefault
  codes.value.splice(i, 1)
  if (wasDefault && codes.value.length) codes.value[0].isDefault = true
}
function linkApp() {
  const id = Number(addApp.value)
  if (id && !appIds.value.includes(id)) appIds.value.push(id)
  addApp.value = ''
}
const busy = reactive({ saving: false })
const objects = computed(() => (store.planning?.objects ?? []).filter((o) => o.isActive || o.id === form.objectId))
const allocated = computed(() => (props.assignment?.id ? assignmentAllocatedTotal(props.assignment) : 0))

async function save() {
  if (!form.name.trim()) return toast('Ange ett namn.', { type: 'error' })
  if (!check.value.ok) return toast(check.value.errors.find(Boolean), { type: 'error' })
  busy.saving = true
  try {
    const body = {
      ...form,
      estimatedHours: Number(form.estimatedHours) || 0,
      startDate: form.startDate || null,
      endDate: form.endDate || null,
      timeCodes: check.value.codes,
      applicationIds: appIds.value,
    }
    const saved = isNew.value
      ? await api.post('/api/assignments', body)
      : await api.put(`/api/assignments/${props.assignment.id}`, body)
    await loadPlanning(store.planningYear ?? store.year, { silent: true })
    toast(isNew.value ? `Uppdraget ${saved.name} skapades.` : 'Uppdraget sparades.', { type: 'success' })
    emit('saved', saved)
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.saving = false
  }
}

async function remove() {
  const ok = await confirmDialog({
    title: 'Ta bort uppdrag?',
    message: `${props.assignment.name} tas bort${allocated.value ? ` tillsammans med alla fördelade timmar (${fmt(allocated.value)} h)` : ''}. Det går inte att ångra.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/assignments/${props.assignment.id}`)
    await loadPlanning(store.planningYear ?? store.year, { silent: true })
    toast('Uppdraget togs bort.')
    emit('removed')
    emit('close')
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <Modal :title="isNew ? 'Nytt uppdrag' : 'Redigera uppdrag'" :subtitle="isNew ? '' : `Fördelat hittills: ${fmt(allocated)} h`" width="720px" @close="emit('close')">
    <form id="asg-form" class="form-grid" @submit.prevent="save">
      <label class="field full"><span>Namn *</span><input v-model="form.name" class="input" required autofocus maxlength="160" /></label>
      <label class="field">
        <span>Förvaltningsobjekt / projekt</span>
        <select v-model="form.objectId" class="input">
          <option :value="null">– Inget –</option>
          <option v-for="o in objects" :key="o.id" :value="o.id">{{ o.name }}</option>
        </select>
      </label>
      <label class="field"><span>Estimat (timmar att fördela)</span><input v-model.number="form.estimatedHours" class="input num" type="number" min="0" step="1" /></label>
      <label class="field">
        <span>Status</span>
        <select v-model="form.status" class="input">
          <option v-for="s in STATUS_ORDER" :key="s" :value="s">{{ STATUS[s] }}</option>
        </select>
      </label>
      <label class="field"><span>Beställare</span><ContactInput v-model="form.requester" :extra="requesters" extra-label="Tidigare beställare" /></label>
      <label class="field"><span>Ansvarig</span><ContactInput v-model="form.responsible" :extra="people" /></label>
      <label class="field"><span>Start</span><input v-model="form.startDate" class="input" type="date" /></label>
      <label class="field"><span>Slut</span><input v-model="form.endDate" class="input" type="date" /></label>
      <label class="field full"><span>Beskrivning</span><textarea v-model="form.description" class="input" rows="3" /></label>

      <fieldset class="full sect">
        <legend>
          Tidkoder <span v-if="shownCodes.length" class="chip">{{ shownCodes.length }}</span>
          <span class="muted small">ProjKod och VHTKod bildar en tidkod, ibland med SpecKod</span>
        </legend>
        <div class="tc-grid" role="table" aria-label="Tidkoder">
          <div class="tc-row tc-head" role="row">
            <span role="columnheader">Std</span>
            <span role="columnheader">ProjKod</span>
            <span role="columnheader">VHTKod</span>
            <span role="columnheader">SpecKod, valfri</span>
            <span role="columnheader">Beskrivning, valfri</span>
            <span />
            <span />
          </div>
          <template v-for="(c, i) in codes" :key="i">
            <div class="tc-row" role="row" :class="{ bad: check.errors[i] }">
              <input type="radio" name="tc-default" :checked="c.isDefault" :aria-label="`Standardkod rad ${i + 1}`" @change="setDefault(i)" />
              <input v-model="c.projKod" class="input mono upper" autocapitalize="characters" spellcheck="false" maxlength="12" :aria-label="`ProjKod rad ${i + 1}`" placeholder="71420" />
              <input v-model="c.vhtKod" class="input mono upper" autocapitalize="characters" spellcheck="false" maxlength="12" :aria-label="`VHTKod rad ${i + 1}`" placeholder="3120" />
              <input v-model="c.specKod" class="input mono upper" autocapitalize="characters" spellcheck="false" maxlength="12" :aria-label="`SpecKod rad ${i + 1}`" placeholder="–" />
              <input v-model="c.label" class="input" maxlength="40" :aria-label="`Beskrivning rad ${i + 1}`" />
              <button
                type="button"
                class="btn icon sm ghost"
                :class="{ on: c.showDescription }"
                :aria-label="c.showDescription ? `Ta bort anteckningen på rad ${i + 1}` : `Lägg till en anteckning på rad ${i + 1}`"
                :aria-expanded="c.showDescription"
                :title="c.showDescription ? 'Ta bort anteckningen' : 'Lägg till en anteckning (behövs sällan)'"
                @click="toggleDescription(c)"
              >
                <Icon name="edit" :size="14" />
              </button>
              <button type="button" class="btn icon sm ghost" :aria-label="`Ta bort tidkod rad ${i + 1}`" @click="removeCode(i)"><Icon name="x" :size="14" /></button>
            </div>
            <div v-if="c.showDescription" class="tc-desc">
              <textarea
                v-model="c.description"
                class="input"
                rows="2"
                :maxlength="DESCRIPTION_MAX"
                :aria-label="`Anteckning om tidkoden på rad ${i + 1}`"
                placeholder="Anteckning om tidkoden, t.ex. vad som ska rapporteras på den."
              />
            </div>
            <p v-if="check.errors[i]" class="tc-msg" role="alert">{{ check.errors[i] }}</p>
          </template>
        </div>
        <div class="row wrap">
          <button type="button" class="btn sm" :disabled="codes.length >= 10" @click="codes.push(emptyCode())"><Icon name="plus" :size="14" /> Lägg till tidkod</button>
          <span class="faint xs">Lägg bara till fler om tiden ska rapporteras på olika koder, eller på samma kod med olika beskrivning. Nollor först behålls.</span>
        </div>
        <div v-if="preview.length" class="row wrap tc-preview">
          <span class="muted small">Så visas den:</span>
          <TimeCode :code="preview.find((c) => c.isDefault)" :more="preview.length - 1" />
        </div>
        <div v-else-if="objectCode && !shownCodes.length" class="row wrap tc-preview">
          <span class="muted small">Utan egen tidkod gäller grund-tidkoden från {{ objectWord(objectCode.type) }} {{ objectCode.name }}:</span>
          <TimeCode :code="objectCode.timeCode" />
        </div>
      </fieldset>

      <fieldset class="full sect">
        <legend>Applikationer <span v-if="appIds.length" class="chip">{{ appIds.length }}</span></legend>
        <div class="row wrap">
          <span v-for="id in appIds" :key="id" class="chip app-chip">
            <RouterLink v-if="appSlug(id)" :to="`/applikationer/${appSlug(id)}`" @click="emit('close')">{{ appName(id) }}</RouterLink>
            <span v-else>{{ appName(id) }}</span>
            <button type="button" class="chip-x" :aria-label="`Ta bort kopplingen till ${appName(id)}`" @click="appIds = appIds.filter((x) => x !== id)"><Icon name="x" :size="12" /></button>
          </span>
          <select v-if="addable.length" v-model="addApp" class="input app-add" aria-label="Koppla applikation" @change="linkApp">
            <option value="">+ Koppla applikation</option>
            <option v-for="x in addable" :key="x.id" :value="x.id">{{ x.name }}</option>
          </select>
          <span v-if="!apps.length" class="faint xs">Det finns inga applikationer i registret än.</span>
        </div>
      </fieldset>
    </form>
    <template #footer>
      <button v-if="!isNew" class="btn danger" type="button" @click="remove">Ta bort</button>
      <span class="spacer" />
      <button class="btn" type="button" @click="emit('close')">Avbryt</button>
      <button class="btn primary" type="submit" form="asg-form" :disabled="busy.saving">{{ isNew ? 'Skapa' : 'Spara' }}</button>
    </template>
  </Modal>
</template>

<style scoped>
.sect {
  border: 0;
  border-top: 1px solid var(--border);
  margin: var(--sp-2) 0 0;
  padding: var(--sp-3) 0 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  min-width: 0;
}
.sect legend {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 0;
  font-weight: 650;
}
.tc-grid {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.tc-row {
  display: grid;
  grid-template-columns: 32px 1fr 1fr 1fr 1.4fr 30px 30px;
  gap: var(--sp-2);
  align-items: center;
}
.tc-head {
  font-size: var(--fs-xs);
  font-weight: 600;
  color: var(--text-muted);
}
.tc-row input[type='radio'] {
  justify-self: center;
  width: 16px;
  height: 16px;
  accent-color: var(--accent);
}
.mono {
  font-family: var(--mono);
  font-variant-numeric: tabular-nums;
}
/* ProjKod kan ha bokstäver och sparas med versaler, så fältet visar dem så direkt. */
.upper {
  text-transform: uppercase;
}
.tc-row.bad .mono {
  border-color: var(--danger);
}
.tc-row .btn.on {
  color: var(--accent);
}
/* Anteckningen hamnar under koderna, i linje med ProjKod. */
.tc-desc {
  margin-left: 40px;
}
.tc-desc textarea {
  width: 100%;
  resize: vertical;
}
.tc-msg {
  margin: 0 0 4px 40px;
  color: var(--danger);
  font-size: var(--fs-sm);
}
.tc-preview {
  padding: var(--sp-2) var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
}
.app-chip {
  height: 26px;
  padding-right: 2px;
  font-size: var(--fs-sm);
  color: var(--text);
}
.app-chip a {
  color: inherit;
}
.chip-x {
  display: inline-grid;
  place-items: center;
  width: 20px;
  height: 20px;
  border: 0;
  border-radius: 50%;
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
}
.chip-x:hover {
  background: var(--surface-3);
  color: var(--text);
}
.app-add {
  width: auto;
  height: 28px;
}
@media (max-width: 600px) {
  .tc-row {
    grid-template-columns: 24px 1fr 1fr 1fr 30px 30px;
  }
  .tc-desc {
    margin-left: 32px;
  }
  .tc-row > :nth-child(5) {
    grid-column: 2 / 5;
  }
  .tc-head > :nth-child(5) {
    display: none;
  }
}
</style>
