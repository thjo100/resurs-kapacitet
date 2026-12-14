<script setup>
// Redigera ett område i kompetensmatrisen: namn, prioritet, beskrivning, länkar, nyckelkompetens, kopplade kompetenser
// och fokusområde. Kräver Utbildningssamordnare eller Admin.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import Modal from './Modal.vue'
import RichEditor from './RichEditor.vue'
import LinksEditor from './LinksEditor.vue'
import SkillPicker from './SkillPicker.vue'
import { PRIORITIES, keyCompetencyConflict } from '../utils/competency.js'
import { cleanLinks, editableLinks, linkError } from '../utils/links.js'

const props = defineProps({
  node: { type: Object, required: true },
  index: { type: Object, required: true },
  types: { type: Array, required: true },
  path: { type: String, default: '' },
})
const emit = defineEmits(['close', 'saved'])

const catalog = ref([])
const focusAreas = ref([])
const form = ref({
  title: props.node.title,
  priority: props.node.priority ?? '',
  descriptionHtml: props.node.descriptionHtml ?? '',
  links: editableLinks((props.node.links ?? []).map((l) => ({ label: l.title, url: l.url }))),
  isKeyCompetency: props.node.isKeyCompetency,
  competencyType: props.node.competencyType ?? props.types[0] ?? '',
  skills: [],
  focusAreaId: props.node.focusAreaId ?? '',
})
const busy = ref(false)
const conflict = computed(() => (props.node.isKeyCompetency ? null : keyCompetencyConflict(props.index, props.node.id)))

onMounted(async () => {
  try {
    const [skills, areas] = await Promise.all([api.get('/api/skills'), api.get('/api/focus-areas')])
    catalog.value = skills
    focusAreas.value = areas
    const ids = new Set(props.node.skillIds ?? [])
    form.value.skills = skills.filter((s) => ids.has(s.id)).map((s) => s.name)
  } catch (e) {
    toastError(e)
  }
})

async function save() {
  const bad = form.value.links.find((l) => linkError(l))
  if (bad) return toast(linkError(bad), { type: 'error' })
  const byName = new Map(catalog.value.map((s) => [s.name.toLowerCase(), s.id]))
  busy.value = true
  try {
    const saved = await api.put(`/api/competency/nodes/${props.node.id}`, {
      title: form.value.title,
      priority: form.value.priority || null,
      descriptionHtml: form.value.descriptionHtml || null,
      links: cleanLinks(form.value.links).map((l) => ({ title: l.label, url: l.url })),
      isKeyCompetency: form.value.isKeyCompetency,
      competencyType: form.value.isKeyCompetency ? form.value.competencyType : null,
      skillIds: form.value.skills.map((n) => byName.get(n.toLowerCase())).filter(Boolean),
      focusAreaId: form.value.focusAreaId || null,
    })
    toast('Området sparades.')
    emit('saved', saved)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="`Redigera ${node.title}`" :subtitle="path" width="720px" @close="emit('close')">
    <form id="cm-node-form" class="form-grid" @submit.prevent="save">
      <label class="field full"><span>Namn *</span><input v-model="form.title" class="input" required maxlength="200" autofocus /></label>
      <label class="field">
        <span>Prioritet</span>
        <select v-model="form.priority" class="input">
          <option value="">Inte satt</option>
          <option v-for="p in PRIORITIES" :key="p.value" :value="p.value">{{ p.label }} (förväntad nivå {{ p.expected }})</option>
        </select>
      </label>
      <label class="field">
        <span>Fokusområde</span>
        <select v-model="form.focusAreaId" class="input">
          <option value="">Inget</option>
          <option v-for="a in focusAreas" :key="a.id" :value="a.id">{{ a.name }}</option>
        </select>
      </label>
      <div class="field full">
        <label class="checkbox">
          <input v-model="form.isKeyCompetency" type="checkbox" :disabled="!!conflict" />
          Nyckelkompetens – blir en rad i kompetensplanen
        </label>
        <p v-if="conflict" class="xs muted">Kan inte vara nyckelkompetens: {{ conflict }}</p>
      </div>
      <label v-if="form.isKeyCompetency" class="field">
        <span>Kompetenstyp</span>
        <select v-model="form.competencyType" class="input">
          <option v-for="t in types" :key="t" :value="t">{{ t }}</option>
        </select>
      </label>
      <div class="field full">
        <RichEditor v-model="form.descriptionHtml" label="Beskrivning" placeholder="Vad ingår, och hur lär man sig det?" />
      </div>
      <div class="field full">
        <SkillPicker
          v-model="form.skills"
          :catalog="catalog"
          :allow-new="false"
          label="Kopplade kompetenser"
          placeholder="Sök i kompetenskatalogen"
          empty-text="Inga kopplade kompetenser. Kopplingen visar hur många som har angett kompetensen."
        />
      </div>
      <div class="full">
        <LinksEditor v-model="form.links" hint="Till exempel dokumentation, kurser eller interna riktlinjer." />
      </div>
    </form>
    <template #footer>
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="submit" form="cm-node-form" class="btn primary" :disabled="busy">Spara</button>
    </template>
  </Modal>
</template>
