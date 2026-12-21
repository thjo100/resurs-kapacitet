<script setup>
// Kompetensbehov på uppdragssidan (v1.37): Måste och Bra att ha ur kompetenskatalogen, och förslag från kopplade
// applikationer, värdet uppdraget uppgraderar från och uppdragets namn. Planerare och admin ändrar, alla ser.
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { MAX_NEEDS, needsText, orderedNeeds } from '../utils/match.js'
import Icon from './Icon.vue'
import SkillPicker from './SkillPicker.vue'

const props = defineProps({
  assignmentId: { type: Number, required: true },
  needs: { type: Array, default: () => [] },
  canEdit: { type: Boolean, default: false },
})
const emit = defineEmits(['saved'])

const must = computed(() => orderedNeeds(props.needs).filter((n) => n.required))
const nice = computed(() => orderedNeeds(props.needs).filter((n) => !n.required))

const suggestions = ref([])
async function loadSuggestions() {
  suggestions.value = []
  if (!props.canEdit) return
  try {
    suggestions.value = await api.get(`/api/assignments/${props.assignmentId}/skills/suggestions`)
  } catch {
    suggestions.value = []
  }
}
watch(() => [props.assignmentId, props.canEdit, props.needs.length], loadSuggestions, { immediate: true })

const busy = ref(false)
async function save(list, message) {
  busy.value = true
  try {
    const saved = await api.put(`/api/assignments/${props.assignmentId}/skills`, list)
    emit('saved', saved)
    if (message) toast(message, { type: 'success' })
    return true
  } catch (e) {
    toastError(e)
    return false
  } finally {
    busy.value = false
  }
}
const current = () => props.needs.map((n) => ({ skillId: n.skillId, required: n.required }))

function add(list) {
  const names = list.map((s) => s.name)
  save([...current(), ...list.map((s) => ({ skillId: s.skillId, required: false }))],
    `${names.join(', ')} lades till som Bra att ha.`)
}
function remove(n) {
  save(current().filter((x) => x.skillId !== n.skillId), `${n.name} togs bort från behoven.`)
}

// ---- Ändra ----
const editing = ref(false)
const catalog = ref([])
const form = reactive({ must: [], nice: [] })
async function edit() {
  form.must = must.value.map((n) => n.name)
  form.nice = nice.value.map((n) => n.name)
  editing.value = true
  if (!catalog.value.length) {
    try {
      catalog.value = await api.get('/api/skills')
    } catch {
      catalog.value = []
    }
  }
}
const count = computed(() => form.must.length + form.nice.length)
async function submit() {
  if (count.value > MAX_NEEDS) return toast(`Högst ${MAX_NEEDS} kompetensbehov.`, { type: 'error' })
  const list = [
    ...form.must.map((name) => ({ name, required: true })),
    ...form.nice.filter((n) => !form.must.includes(n)).map((name) => ({ name, required: false })),
  ]
  if (await save(list, 'Kompetensbehoven sparades.')) editing.value = false
}
</script>

<template>
  <section class="card">
    <header class="card-head">
      <h2>Kompetensbehov</h2>
      <span v-if="needs.length" class="chip">{{ needsText(needs) }}</span>
      <span class="spacer" />
      <button v-if="canEdit && !editing" class="btn sm ghost" type="button" @click="edit">
        <Icon name="edit" :size="14" /> Ändra
      </button>
    </header>

    <form v-if="editing" class="card-body stack" @submit.prevent="submit">
      <span class="faint xs">Måste</span>
      <SkillPicker
        v-model="form.must"
        :catalog="catalog"
        :max="MAX_NEEDS"
        label="Måste"
        placeholder="Sök i kompetenskatalogen"
        empty-text="Kompetenser som den som bemannar uppdraget måste ha."
        :suggestions="suggestions.map((s) => s.name)"
        suggestions-label="Från applikationen:"
      />
      <span class="faint xs">Bra att ha</span>
      <SkillPicker
        v-model="form.nice"
        :catalog="catalog"
        :max="MAX_NEEDS"
        :browse="false"
        label="Bra att ha"
        placeholder="Sök i kompetenskatalogen"
        empty-text="Kompetenser som är en fördel."
      />
      <p class="faint xs">
        Andra stavningar blir samma kompetens, till exempel VueJS och Vue. Ett nytt namn läggs till i kompetenskatalogen.
      </p>
      <div class="row end">
        <button type="button" class="btn" @click="editing = false">Avbryt</button>
        <button type="submit" class="btn primary" :disabled="busy">Spara</button>
      </div>
    </form>

    <div v-else class="card-body stack">
      <p v-if="!needs.length" class="muted small">
        Inga kompetensbehov än.<template v-if="canEdit"> Med behov föreslår PULS personer som har kompetenserna och tid.</template>
      </p>
      <div v-if="must.length" class="group">
        <span class="faint xs">Måste</span>
        <span class="tags">
          <span v-for="n in must" :key="n.skillId" class="need must">
            {{ n.name }}
            <button v-if="canEdit" type="button" class="x" :aria-label="`Ta bort ${n.name}`" :disabled="busy" @click="remove(n)">×</button>
          </span>
        </span>
      </div>
      <div v-if="nice.length" class="group">
        <span class="faint xs">Bra att ha</span>
        <span class="tags">
          <span v-for="n in nice" :key="n.skillId" class="need">
            {{ n.name }}
            <button v-if="canEdit" type="button" class="x" :aria-label="`Ta bort ${n.name}`" :disabled="busy" @click="remove(n)">×</button>
          </span>
        </span>
      </div>
      <div v-if="canEdit && suggestions.length" class="suggest">
        <strong class="small">Förslag</strong>
        <span class="tags">
          <button
            v-for="s in suggestions"
            :key="s.skillId"
            type="button"
            class="need sugg"
            :title="`Hittades i ${s.on}`"
            :disabled="busy"
            @click="add([s])"
          >
            + {{ s.name }}
          </button>
          <button v-if="suggestions.length > 1" type="button" class="btn sm" :disabled="busy" @click="add(suggestions)">Lägg till alla</button>
        </span>
        <span class="faint xs">Från kopplade applikationers teknik och uppdragets namn. Inget läggs till förrän du väljer.</span>
      </div>
    </div>
  </section>
</template>

<style scoped>
.stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.group {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.tags {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  align-items: center;
}
.need {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border: 1px solid var(--border-strong);
  border-radius: var(--r-full);
  padding: 2px 10px;
  font-size: var(--fs-table);
  background: var(--surface);
  color: var(--text);
  font-family: inherit;
}
.need.must {
  border-color: var(--accent);
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}
.need.sugg {
  border-style: dashed;
  color: var(--text-muted);
  cursor: pointer;
}
.need.sugg:hover {
  border-color: var(--accent);
  color: var(--accent);
}
.x {
  border: 0;
  background: none;
  color: var(--text-faint);
  cursor: pointer;
  padding: 0 2px;
  font-size: var(--fs-base);
  line-height: 1;
}
.x:hover {
  color: var(--danger);
}
.suggest {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: var(--sp-3);
  border-left: 3px solid var(--accent);
  background: var(--accent-soft);
  border-radius: var(--r-md);
}
.row.end {
  display: flex;
  justify-content: flex-end;
  gap: var(--sp-2);
}
</style>
