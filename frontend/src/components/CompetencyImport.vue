<script setup>
// Admin › Import och export: den gamla kompetensmatrisens JSON-fil. Förhandsvisningen visar antal, hur prioriteterna
// översätts och noderna som heter Områdesansvarig, med förslag på fokusområde. Importen kan köras igen utan dubbletter.
import { ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import Icon from './Icon.vue'

const data = ref(null)
const fileName = ref('')
const result = ref(null)
const busy = ref(false)
const areas = ref([])
const choice = ref({}) // gammalt id → fokusområdets id eller ''

async function pick(e) {
  const file = e.target.files?.[0]
  result.value = null
  if (!file) return
  fileName.value = file.name
  try {
    data.value = JSON.parse(await file.text())
  } catch {
    data.value = null
    toast('Filen är inte giltig JSON.', { type: 'error' })
    return
  }
  await preview()
}

const mapping = () =>
  Object.fromEntries(Object.entries(choice.value).map(([k, v]) => [k, v === '' || v == null ? null : Number(v)]))

async function preview() {
  busy.value = true
  try {
    if (!areas.value.length) areas.value = await api.get('/api/focus-areas')
    const first = !result.value
    result.value = await api.post('/api/competency/import/preview', { data: data.value, focusAreas: first ? null : mapping() })
    if (first) choice.value = Object.fromEntries(result.value.responsible.map((r) => [r.externalId, r.suggestedFocusAreaId ?? '']))
  } catch (e) {
    result.value = null
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function run() {
  busy.value = true
  try {
    result.value = await api.post('/api/competency/import', { data: data.value, focusAreas: mapping() })
    toast('Kompetensmatrisen importerades.')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <section class="card">
    <header class="card-head"><Icon name="tree" :size="16" /><h3>Kompetensmatris (JSON från den gamla appen)</h3></header>
    <div class="card-body stack">
      <p class="muted small">
        Exportera data i den gamla kompetensmatrisen och välj filen här. Prioriteterna 1, 2 och 3 blir Hög, Medel och Låg. Noder som heter
        Områdesansvarig blir en koppling till ett fokusområde på området ovanför. Importen känner igen områdena på deras gamla id, så den kan köras
        igen utan dubbletter. Inget tas bort.
      </p>
      <input type="file" accept=".json,application/json" aria-label="Välj JSON-filen från den gamla kompetensmatrisen" @change="pick" />
      <div v-if="result" class="result" :class="{ ok: result.applied }">
        <strong>{{ result.applied ? '✓ Importerat' : 'Förhandsgranskning' }}</strong>
        <span v-if="fileName" class="muted"> · {{ fileName }}</span>
        <ul>
          <li>{{ result.nodes }} områden ({{ result.newNodes }} nya, {{ result.nodes - result.newNodes }} uppdateras) i {{ result.trees.join(', ') }}</li>
          <li>{{ result.courses === 1 ? '1 kurs' : `${result.courses} kurser` }} ({{ result.newCourses }} {{ result.newCourses === 1 ? 'ny' : 'nya' }})</li>
          <li>Prioritet: {{ result.high }} Hög (1), {{ result.medium }} Medel (2), {{ result.low }} Låg (3), {{ result.noPriority }} utan</li>
        </ul>
        <div v-if="result.responsible.length" class="stack resp">
          <p class="small"><strong>Områdesansvarig</strong> – välj fokusområde, eller Inget för att importera noden som ett vanligt område:</p>
          <label v-for="r in result.responsible" :key="r.externalId" class="resp-row">
            <span class="small">{{ r.path }}<span v-if="r.description" class="muted"> · {{ r.description }}</span></span>
            <select v-model="choice[r.externalId]" class="input" :disabled="result.applied" @change="preview">
              <option value="">Inget</option>
              <option v-for="a in areas" :key="a.id" :value="a.id">{{ a.name }}{{ a.id === r.suggestedFocusAreaId ? ' (förslag)' : '' }}</option>
            </select>
          </label>
        </div>
        <ul v-if="result.warnings.length" class="errors">
          <li v-for="(w, i) in result.warnings" :key="i">{{ w }}</li>
        </ul>
      </div>
      <div class="row wrap">
        <button class="btn primary" :disabled="!result || result.applied || busy" @click="run">Importera</button>
        <RouterLink v-if="result?.applied" class="btn" to="/kompetensmatris">Visa kompetensmatrisen</RouterLink>
      </div>
    </div>
  </section>
</template>

<style scoped>
.result {
  padding: var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
  font-size: var(--fs-table);
}
.result.ok {
  background: var(--occ-ok-bg);
}
.result ul {
  margin: 6px 0 0;
  padding-left: 18px;
}
.errors {
  color: var(--danger);
}
.resp {
  margin-top: var(--sp-2);
}
.resp-row {
  display: grid;
  grid-template-columns: 1fr 200px;
  gap: var(--sp-2);
  align-items: center;
}
@media (max-width: 767px) {
  .resp-row {
    grid-template-columns: 1fr;
  }
}
</style>
