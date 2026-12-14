<script setup>
// Lägg till eller ändra en kurs på ett område. Kursledaren är fritext eller en person, som då länkas till personsidan.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import Modal from './Modal.vue'
import { confirmDialog } from './dialogs.js'
import { toLocalInput } from '../utils/competency.js'

const props = defineProps({
  course: { type: Object, default: null },
  nodeId: { type: Number, required: true },
  nodes: { type: Array, required: true },
})
const emit = defineEmits(['close', 'saved'])

const c = props.course
const form = ref({
  nodeId: c?.nodeId ?? props.nodeId,
  title: c?.title ?? '',
  start: toLocalInput(c?.start),
  end: toLocalInput(c?.end),
  url: c?.url ?? '',
  teacherKind: c?.teacherResource ? 'person' : 'text',
  teacherResourceId: c?.teacherResource?.id ?? '',
  teacherName: c?.teacherName ?? '',
  description: c?.description ?? '',
})
const resources = ref([])
const people = computed(() =>
  resources.value.filter((r) => r.isActive !== false).slice().sort((a, b) => a.name.localeCompare(b.name, 'sv')),
)
const busy = ref(false)

onMounted(async () => {
  try {
    resources.value = await api.get('/api/resources')
  } catch {
    resources.value = c?.teacherResource ? [c.teacherResource] : []
  }
})

const iso = (local) => (local ? new Date(local).toISOString() : null)

async function save() {
  busy.value = true
  const f = form.value
  const body = {
    nodeId: Number(f.nodeId),
    title: f.title,
    start: iso(f.start),
    end: iso(f.end),
    url: f.url.trim() || null,
    teacherResourceId: f.teacherKind === 'person' && f.teacherResourceId ? Number(f.teacherResourceId) : null,
    teacherName: f.teacherKind === 'text' ? f.teacherName : null,
    description: f.description,
  }
  try {
    const saved = c ? await api.put(`/api/competency/courses/${c.id}`, body) : await api.post('/api/competency/courses', body)
    toast(c ? 'Kursen sparades.' : 'Kursen lades till.')
    emit('saved', saved)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function remove() {
  if (!(await confirmDialog({ title: `Ta bort ${c.title}?`, message: 'Kursen försvinner från kompetensmatrisen.', confirmLabel: 'Ta bort', danger: true })))
    return
  try {
    await api.del(`/api/competency/courses/${c.id}`)
    toast('Kursen togs bort.')
    emit('saved', null)
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <Modal :title="c ? `Redigera ${c.title}` : 'Ny kurs'" width="620px" @close="emit('close')">
    <form id="cm-course-form" class="form-grid" @submit.prevent="save">
      <label class="field full"><span>Kursnamn *</span><input v-model="form.title" class="input" required maxlength="200" autofocus /></label>
      <label class="field full">
        <span>Område</span>
        <select v-model="form.nodeId" class="input">
          <option v-for="n in nodes" :key="n.id" :value="n.id">{{ n.label }}</option>
        </select>
      </label>
      <label class="field"><span>Start *</span><input v-model="form.start" class="input" type="datetime-local" required /></label>
      <label class="field"><span>Slut</span><input v-model="form.end" class="input" type="datetime-local" :min="form.start" /></label>
      <label class="field full">
        <span>Möteslänk (Teams)</span>
        <input v-model="form.url" class="input" type="url" placeholder="https://teams.microsoft.com/…" maxlength="2000" />
      </label>
      <fieldset class="field full teacher">
        <legend>Kursledare</legend>
        <div class="segmented" role="group" aria-label="Kursledare">
          <button type="button" :aria-pressed="String(form.teacherKind === 'text')" @click="form.teacherKind = 'text'">Fritext</button>
          <button type="button" :aria-pressed="String(form.teacherKind === 'person')" @click="form.teacherKind = 'person'">En person här</button>
        </div>
        <input v-if="form.teacherKind === 'text'" v-model="form.teacherName" class="input" maxlength="200" aria-label="Kursledarens namn" placeholder="Namn" />
        <select v-else v-model="form.teacherResourceId" class="input" aria-label="Kursledare">
          <option value="">Välj person</option>
          <option v-for="p in people" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </fieldset>
      <label class="field full"><span>Beskrivning</span><textarea v-model="form.description" class="input" rows="4" maxlength="10000" /></label>
    </form>
    <template #footer>
      <button v-if="c" type="button" class="btn danger" @click="remove">Ta bort</button>
      <span class="spacer" />
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="submit" form="cm-course-form" class="btn primary" :disabled="busy">Spara</button>
    </template>
  </Modal>
</template>

<style scoped>
.teacher {
  border: 0;
  padding: 0;
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.teacher legend {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: var(--sp-1);
}
.teacher .segmented {
  align-self: flex-start;
}
</style>
