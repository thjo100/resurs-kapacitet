<script setup>
// Inställningar för kompetensmatrisen: nivåtexterna 0–5 och kompetenstyperna. Ett namnbyte på en typ följer med till
// nyckelkompetenserna som har den. Från v1.21 också gränserna för Flera vill samma och Att följa upp.
import { ref, watch } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import Icon from './Icon.vue'

const props = defineProps({
  levels: { type: Array, required: true },
  types: { type: Array, required: true },
  canEdit: { type: Boolean, default: false },
  threshold: { type: Number, default: 3 },
  windowDays: { type: Number, default: 14 },
})
const emit = defineEmits(['saved'])

const levelTexts = ref([])
const typeRows = ref([])
const signals = ref({ threshold: 3, windowDays: 14 })
let seq = 0
function reset() {
  levelTexts.value = [...props.levels]
  typeRows.value = props.types.map((t) => ({ key: ++seq, name: t, previous: t }))
  signals.value = { threshold: props.threshold, windowDays: props.windowDays }
}
watch(() => [props.levels, props.types, props.threshold, props.windowDays], reset, { immediate: true })

const busy = ref(false)
async function save() {
  busy.value = true
  try {
    await api.put('/api/competency/settings', {
      levels: levelTexts.value,
      types: typeRows.value.filter((t) => t.name.trim()).map((t) => ({ name: t.name, previous: t.previous })),
      courseCandidateThreshold: Number(signals.value.threshold),
      followUpWindowDays: Number(signals.value.windowDays),
    })
    toast('Inställningarna sparades.')
    emit('saved')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <form class="settings" @submit.prevent="save">
    <section class="card">
      <header class="card-head"><h2>Nivåskalan</h2></header>
      <div class="card-body stack">
        <p class="small muted">Samma skala för alla nyckelkompetenser i kompetensplanen. Texterna visas när personen väljer Nu och Mål.</p>
        <label v-for="(t, i) in levelTexts" :key="i" class="level">
          <span class="lvl">{{ i }}</span>
          <input v-model="levelTexts[i]" class="input" maxlength="200" required :readonly="!canEdit" :aria-label="`Text för nivå ${i}`" />
        </label>
      </div>
    </section>
    <section class="card">
      <header class="card-head">
        <h2>Kompetenstyper</h2>
        <span class="spacer" />
        <button v-if="canEdit" type="button" class="btn sm" :disabled="typeRows.length >= 10" @click="typeRows.push({ key: ++seq, name: '', previous: null })">
          <Icon name="plus" :size="14" /> Lägg till typ
        </button>
      </header>
      <div class="card-body stack">
        <p class="small muted">Varje nyckelkompetens har en typ, t.ex. Kärnkompetens (det alla i rollen behöver) och Breddkompetens (det som breddar).</p>
        <div v-for="(t, i) in typeRows" :key="t.key" class="type-row">
          <input v-model="t.name" class="input" maxlength="40" :readonly="!canEdit" :aria-label="`Kompetenstyp ${i + 1}`" />
          <button v-if="canEdit" type="button" class="btn ghost icon sm" :aria-label="`Ta bort ${t.name || 'typen'}`" @click="typeRows.splice(i, 1)">
            <Icon name="trash" :size="14" />
          </button>
        </div>
      </div>
    </section>
    <section class="card">
      <header class="card-head"><h2>Översikten för utbildningssamordnaren</h2></header>
      <div class="card-body signals">
        <label class="field">
          <span>Flera vill samma från</span>
          <span class="with-unit">
            <input v-model.number="signals.threshold" type="number" min="1" max="50" class="input" :readonly="!canEdit" />
            personer
          </span>
          <small class="muted">Ett område blir en kurskandidat när så här många vill höja sig.</small>
        </label>
        <label class="field">
          <span>Att följa upp</span>
          <span class="with-unit">
            <input v-model.number="signals.windowDays" type="number" min="0" max="365" class="input" :readonly="!canEdit" />
            dagar framåt
          </span>
          <small class="muted">Uppföljningar som har passerat visas alltid.</small>
        </label>
      </div>
    </section>
    <div v-if="canEdit" class="row">
      <span class="spacer" />
      <button type="button" class="btn" @click="reset">Ångra</button>
      <button type="submit" class="btn primary" :disabled="busy">Spara inställningarna</button>
    </div>
  </form>
</template>

<style scoped>
.settings {
  display: flex;
  flex-direction: column;
  gap: var(--sp-4);
  max-width: 760px;
}
.level,
.type-row {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.level .input,
.type-row .input {
  flex: 1;
}
.lvl {
  display: inline-grid;
  place-items: center;
  width: 28px;
  height: 28px;
  border-radius: var(--r-full);
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 700;
  flex: none;
}
.signals {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
  gap: var(--sp-4);
}
.with-unit {
  display: flex;
  align-items: center;
  gap: 8px;
}
.with-unit .input {
  width: 90px;
}
</style>
