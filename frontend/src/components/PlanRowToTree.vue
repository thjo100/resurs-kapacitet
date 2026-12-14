<script setup>
// Flytta in i trädet (v1.23): samordnaren gör en egen rad i en kompetensplan till ett område i kompetensmatrisen,
// eller kopplar den till ett område som finns. Egna rader med samma namn i andra planer kopplas också.
import { computed, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import Modal from './Modal.vue'
import { PRIORITIES, ancestors, buildIndex } from '../utils/competency.js'

const props = defineProps({
  row: { type: Object, required: true },
  model: { type: Object, required: true },
  treeId: { type: Number, default: null },
  url: { type: String, required: true },
})
const emit = defineEmits(['close', 'done'])

const index = computed(() => buildIndex(props.model.nodes))
const roots = computed(() => {
  const list = index.value.kidsOf(null).slice()
  // Planens träd först.
  return list.sort((a, b) => (a.id === props.treeId ? -1 : b.id === props.treeId ? 1 : 0))
})

/** Alla områden i trädordning, med indrag. */
const options = computed(() => {
  const out = []
  const walk = (n, depth) => {
    out.push({ id: n.id, depth, isRoot: depth === 0, label: `${' '.repeat(depth)}${n.title}` })
    index.value.kidsOf(n.id).forEach((c) => walk(c, depth + 1))
  }
  roots.value.forEach((r) => walk(r, 0))
  return out
})

const mode = ref('new') // new | existing
const form = ref({
  parentId: props.treeId ?? roots.value[0]?.id ?? null,
  nodeId: '',
  isKeyCompetency: true,
  competencyType: props.model.types?.[0] ?? '',
  priority: '',
})
const busy = ref(false)

const rootOf = (id) => ancestors(index.value, id)[0]?.id ?? id
/** Ett nytt område under en nyckelkompetens kan inte självt bli en. */
const keyBlocked = computed(() => {
  const p = index.value.byId.get(Number(form.value.parentId))
  if (!p) return null
  const above = [...ancestors(index.value, p.id), p].find((n) => n.isKeyCompetency)
  return above ? `Platsen ligger under nyckelkompetensen ${above.title}.` : null
})
const isKey = computed(() => form.value.isKeyCompetency && !keyBlocked.value)
const otherTree = computed(() => form.value.parentId && props.treeId && rootOf(Number(form.value.parentId)) !== props.treeId)

/** Vad som händer med raden, i en mening. */
const outcome = computed(() => {
  if (mode.value === 'existing') {
    const n = index.value.byId.get(Number(form.value.nodeId))
    if (!n) return ''
    return n.isKeyCompetency && rootOf(n.id) === props.treeId
      ? `Raden blir nyckelkompetensen ${n.title}, och det som är ifyllt följer med.`
      : `Raden står kvar under Egna rader, men får namnet ${n.title} och områdets prioritet.`
  }
  if (isKey.value && !otherTree.value) return 'Raden blir en nyckelkompetens i planen, och det som är ifyllt följer med. Alla planer med det här trädet får raden.'
  return 'Raden står kvar under Egna rader, men kopplas till området och får dess prioritet. Gör du området till nyckelkompetens senare flyttar raden upp.'
})

const canSave = computed(() =>
  mode.value === 'existing' ? !!form.value.nodeId : !!form.value.parentId && (!isKey.value || !!form.value.competencyType),
)

async function save() {
  busy.value = true
  const f = form.value
  const body =
    mode.value === 'existing'
      ? { nodeId: Number(f.nodeId) }
      : {
          parentId: Number(f.parentId),
          isKeyCompetency: isKey.value,
          competencyType: isKey.value ? f.competencyType : null,
          priority: f.priority || null,
        }
  try {
    const res = await api.post(props.url, body)
    const others = res.otherPlans
    toast(
      `${res.node.title} finns nu i kompetensmatrisen.` +
        (others ? ` Samma egna rad i ${others === 1 ? '1 annan plan' : `${others} andra planer`} kopplades också.` : ''),
    )
    emit('done', res)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="`Flytta in ${row.title} i trädet`" width="560px" @close="emit('close')">
    <form id="plan-to-tree-form" class="stack" @submit.prevent="save">
      <p class="muted small">
        Egna rader med samma namn i andra planer, i planperioder som inte är stängda, kopplas också. Personerna ser inte vem som hade raden.
      </p>
      <div class="segmented" role="group" aria-label="Nytt eller befintligt område">
        <button type="button" :aria-pressed="String(mode === 'new')" @click="mode = 'new'">Nytt område</button>
        <button type="button" :aria-pressed="String(mode === 'existing')" @click="mode = 'existing'">Ett område som finns</button>
      </div>

      <template v-if="mode === 'new'">
        <label class="field">
          <span>Placera under</span>
          <select v-model="form.parentId" class="input">
            <option v-for="o in options" :key="o.id" :value="o.id">{{ o.label }}</option>
          </select>
        </label>
        <label class="field">
          <span>Prioritet</span>
          <select v-model="form.priority" class="input">
            <option value="">Inte satt</option>
            <option v-for="p in PRIORITIES" :key="p.value" :value="p.label">{{ p.label }}</option>
          </select>
        </label>
        <label class="checkbox">
          <input v-model="form.isKeyCompetency" type="checkbox" :disabled="!!keyBlocked" /> Nyckelkompetens
        </label>
        <small v-if="keyBlocked" class="muted">{{ keyBlocked }}</small>
        <label v-if="isKey" class="field">
          <span>Kompetenstyp</span>
          <select v-model="form.competencyType" class="input">
            <option v-for="t in model.types" :key="t" :value="t">{{ t }}</option>
          </select>
        </label>
      </template>

      <label v-else class="field">
        <span>Område</span>
        <select v-model="form.nodeId" class="input">
          <option value="" disabled>Välj område</option>
          <option v-for="o in options" :key="o.id" :value="o.id" :disabled="o.isRoot">{{ o.label }}</option>
        </select>
      </label>

      <p v-if="outcome" class="outcome">{{ outcome }}</p>
    </form>
    <template #footer>
      <span class="spacer" />
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="submit" form="plan-to-tree-form" class="btn primary" :disabled="busy || !canSave">Flytta in</button>
    </template>
  </Modal>
</template>

<style scoped>
.outcome {
  margin: 0;
  padding: var(--sp-2) var(--sp-3);
  border-radius: var(--r-md);
  background: var(--accent-soft);
  font-size: var(--fs-sm);
}
</style>
