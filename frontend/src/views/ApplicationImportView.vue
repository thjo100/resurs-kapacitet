<script setup>
// Importera uppdragsmatrisen (/applikationer/importera): klistra in, koppla kolumner, granska och importera.
// Inget sparas förrän man klickar på Importera. Granskningen är en provkörning i API:t.
import { computed, reactive, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, isAdmin, loadPlanning, toast, toastError } from '../store.js'
import { parseTable, guessColumns, FIXED_TARGETS } from '../utils/matrix.js'
import Icon from '../components/Icon.vue'
import TimeCode from '../components/TimeCode.vue'
import { parseCodeText } from '../utils/timecode.js'

const router = useRouter()
const text = ref('')
const table = computed(() => parseTable(text.value))
const headers = computed(() => table.value[0] ?? [])
const dataRows = computed(() => table.value.slice(1))
const fields = ref([])
api.get('/api/applications/fields').then((f) => (fields.value = f))

const columns = ref([])
// Ny inklistring: föreslå kolumner på nytt.
watch([headers, fields], () => (columns.value = guessColumns(headers.value, fields.value)), { immediate: true })
const opts = reactive({ teamId: null, objectId: null })
const rowOptions = ref({})

const targets = computed(() => [
  ...FIXED_TARGETS,
  ...fields.value.map((f) => ({ key: `field:${f.id}`, label: f.name })),
])
const mapped = computed(() => columns.value.filter((c) => c !== 'skip').length)
const has = (key) => columns.value.includes(key)
const teams = computed(() => (store.planning?.teams ?? []).filter((t) => t.isActive))
const objects = computed(() => (store.planning?.objects ?? []).filter((o) => o.isActive))
const assignments = computed(() => store.planning?.assignments ?? [])
const columnProblem = computed(() => {
  if (!headers.value.length) return null
  const n = columns.value.filter((c) => c === 'name').length
  if (n !== 1) return 'Koppla en kolumn till Namn.'
  const dup = columns.value.filter((c) => c !== 'skip').find((c, i, arr) => arr.indexOf(c) !== i)
  if (dup) return `${targets.value.find((t) => t.key === dup)?.label ?? dup} är kopplat till två kolumner.`
  // Tidkoden: ProjKod och VHTKod behövs, SpecKod är valfri.
  if (['projKod', 'vhtKod', 'specKod'].some(has) && !(has('projKod') && has('vhtKod')))
    return 'Koppla kolumnerna för tidkoden: ProjKod och VHTKod, och SpecKod om den finns.'
  return null
})
const targetUsed = (key, i) => key !== 'skip' && columns.value.some((c, j) => c === key && j !== i)

// ---- Granskning (provkörning) ----
const review = ref(null)
const reviewError = ref(null)
const running = ref(false)
let seq = 0
let timer = null
const request = (dryRun) => ({
  columns: columns.value,
  rows: dataRows.value,
  teamId: opts.teamId,
  objectId: opts.objectId,
  rowOptions: rowOptions.value,
  dryRun,
})
async function dryRun() {
  if (!dataRows.value.length || columnProblem.value) {
    review.value = null
    return
  }
  const my = ++seq
  running.value = true
  try {
    const r = await api.post('/api/import/applications', request(true))
    if (my === seq) {
      review.value = r
      reviewError.value = null
    }
  } catch (e) {
    if (my === seq) {
      review.value = null
      reviewError.value = e.message
    }
  } finally {
    if (my === seq) running.value = false
  }
}
watch(
  [() => text.value, columns, () => opts.teamId, () => opts.objectId, rowOptions],
  () => {
    clearTimeout(timer)
    timer = setTimeout(dryRun, 300)
  },
  { deep: true },
)
watch(text, () => (rowOptions.value = {}))

function setRowOption(row, patch) {
  rowOptions.value = { ...rowOptions.value, [row]: { ...rowOptions.value[row], ...patch } }
}
const choice = (item) => rowOptions.value[item.row]?.assignment ?? (item.assignmentState === 'none' ? 'none' : item.assignmentState === 'existing' ? String(item.assignmentId) : 'create')
const canChoose = (item) => ['create', 'none', 'existing'].includes(item.assignmentState)
const STATE_TEXT = {
  linked: 'finns redan',
  link: 'kopplas',
  existing: 'kopplas, tidkoden läggs till på uppdraget',
}
const statusClass = { Ny: 'st-Planerad', Uppdateras: 'st-Pagaende', Oförändrad: 'st-Backlogg', Fel: 'st-fel' }
const toImport = computed(() => (review.value ? review.value.items.filter((i) => i.status !== 'Fel' && i.status !== 'Oförändrad').length : 0))
const hasChanges = computed(() => !!review.value && (review.value.new + review.value.updated > 0 || review.value.links > 0))

const busy = ref(false)
async function apply() {
  busy.value = true
  try {
    const r = await api.post('/api/import/applications', request(false))
    toast(
      `Importen är klar: ${r.new} nya och ${r.updated} uppdaterade applikationer` +
        (r.newAssignments.length ? `, ${r.newAssignments.length} nya uppdrag i backloggen.` : '.'),
      { type: 'success', timeout: 8000 },
    )
    await loadPlanning(store.planningYear ?? store.year, { silent: true })
    router.push('/applikationer')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const step = computed(() => (!headers.value.length ? 1 : review.value ? 3 : 2))
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/applikationer">Applikationer</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>Importera från Excel</span>
    </nav>
    <div class="page-head">
      <div>
        <h1>Importera uppdragsmatrisen</h1>
        <p class="sub">Markera tabellen i Excel eller Word, kopiera och klistra in här. Inget sparas förrän du klickar på Importera.</p>
      </div>
    </div>

    <ol class="steps-bar" aria-label="Steg">
      <li :class="{ done: step > 1, cur: step === 1 }"><span>{{ step > 1 ? '✓' : 1 }}</span> Klistra in</li>
      <li :class="{ done: step > 2, cur: step === 2 }"><span>{{ step > 2 ? '✓' : 2 }}</span> Koppla kolumner</li>
      <li :class="{ cur: step === 3 }"><span>3</span> Granska och importera</li>
    </ol>

    <section class="card">
      <header class="card-head">
        <h2>1. Klistra in</h2>
        <span class="spacer" />
        <span v-if="headers.length" class="hint">{{ dataRows.length }} rader och {{ headers.length }} kolumner hittades</span>
      </header>
      <div class="card-body">
        <textarea
          v-model="text"
          class="input paste"
          rows="6"
          spellcheck="false"
          aria-label="Klistra in tabellen"
          placeholder="Första raden ska vara rubrikerna, t.ex. Applikation(Namn), Ramverk, … , ProjKod, VHTKod, SpecKod"
        />
      </div>
    </section>

    <section v-if="headers.length" class="card">
      <header class="card-head">
        <h2>2. Koppla kolumner</h2>
        <span class="spacer" />
        <span class="hint">{{ mapped }} av {{ headers.length }} kopplade</span>
      </header>
      <div class="card-body cols-2">
        <div class="stack tight">
          <div v-for="(h, i) in headers" :key="i" class="map-row">
            <span class="map-col" :title="h">{{ h || `Kolumn ${i + 1}` }}</span>
            <Icon name="arrow-right" :size="14" class="faint" />
            <select v-model="columns[i]" class="input" :aria-label="`Fält för kolumnen ${h}`">
              <option value="skip">Hoppa över</option>
              <option v-for="t in targets" :key="t.key" :value="t.key" :disabled="targetUsed(t.key, i)">{{ t.label }}</option>
              <option v-if="isAdmin && h" :value="`newField:${h}`">Nytt fält: {{ h }}</option>
            </select>
          </div>
          <p v-if="columnProblem" class="danger-text small" role="alert">{{ columnProblem }}</p>
        </div>
        <div class="stack">
          <label v-if="!has('team')" class="field">
            <span>Team för alla rader</span>
            <select v-model="opts.teamId" class="input">
              <option :value="null">– Inget –</option>
              <option v-for="t in teams" :key="t.id" :value="t.id">{{ t.name }}</option>
            </select>
            <small class="faint">Matrisen har ingen kolumn för team. Applikationer som redan har ett team behåller det.</small>
          </label>
          <label v-if="!has('object')" class="field">
            <span>Förvaltningsobjekt</span>
            <select v-model="opts.objectId" class="input">
              <option :value="null">Välj per rad i granskningen</option>
              <option v-for="o in objects" :key="o.id" :value="o.id">{{ o.name }}</option>
            </select>
          </label>
          <div class="info-box small">
            <strong>Så matchas raderna</strong>
            <p>Finns en applikation med samma namn uppdateras den, annars skapas en ny. Tomma celler ändrar inget och inget tas bort.</p>
            <p>Nya värden i listfälten, t.ex. en ny Node-version, läggs till i listan. Kontaktpersoner kan skiljas med semikolon eller radbrytning.</p>
            <p>
              ProjKod och VHTKod (och SpecKod om den finns) bildar en tidkod, och tidkoden hör till uppdraget. Finns ett uppdrag med samma tidkod kopplas applikationen
              till det. Har uppdraget flera tidkoder räcker det att en stämmer. Andra uppdrag som applikationen redan har behålls.
            </p>
          </div>
        </div>
      </div>
    </section>

    <section v-if="headers.length" class="card">
      <header class="card-head">
        <h2>3. Granska</h2>
        <span v-if="running" class="spin" aria-label="Provkör" />
        <span class="spacer" />
        <template v-if="review">
          <span class="chip">{{ review.new }} nya</span>
          <span class="chip">{{ review.updated }} uppdateras</span>
          <span class="chip">{{ review.unchanged }} oförändrade</span>
          <span v-if="review.warnings" class="chip warn">{{ review.warnings }} varningar</span>
          <span v-if="review.errors" class="chip err">{{ review.errors }} fel</span>
        </template>
      </header>
      <div v-if="reviewError" class="card-body danger-text">{{ reviewError }}</div>
      <div v-else-if="!review" class="card-body muted">{{ columnProblem ? 'Koppla kolumnerna först.' : dataRows.length ? 'Provkör …' : 'Inga rader under rubrikerna.' }}</div>
      <div v-else class="table-wrap">
        <table class="table review">
          <thead>
            <tr>
              <th class="num">Rad</th>
              <th>Applikation</th>
              <th>Förvaltningsobjekt</th>
              <th>Resultat</th>
              <th>Uppdrag via tidkoden</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="it in review.items" :key="it.row" :class="{ err: it.status === 'Fel' }">
              <td class="num faint">{{ it.row }}</td>
              <td><strong>{{ it.name ?? '(tomt)' }}</strong></td>
              <td>
                <select v-if="it.isNew && !has('object')" class="input sm" :value="rowOptions[it.row]?.objectId ?? it.objectId ?? ''" :aria-label="`Objekt för rad ${it.row}`" @change="setRowOption(it.row, { objectId: Number($event.target.value) || null })">
                  <option value="">– Inget –</option>
                  <option v-for="o in objects" :key="o.id" :value="o.id">{{ o.name }}</option>
                </select>
                <span v-else-if="it.objectName">{{ it.objectName }}</span>
                <span v-else class="faint">–</span>
              </td>
              <td>
                <div class="result">
                <span class="badge" :class="statusClass[it.status]">{{ it.status }}</span>
                <span v-if="it.error" class="danger-text small">{{ it.error }}</span>
                <span v-for="(c, i) in it.changes" :key="`c${i}`" class="small">{{ c }}</span>
                <span v-for="(w, i) in it.warnings" :key="`w${i}`" class="small warn-text"><Icon name="alert" :size="12" /> {{ w }}</span>
                </div>
              </td>
              <td>
                <div class="via">
                <template v-if="it.timeCode">
                  <TimeCode v-if="parseCodeText(it.timeCode)" :code="parseCodeText(it.timeCode)" />
                  <span v-if="STATE_TEXT[it.assignmentState]" class="small">
                    <strong>{{ it.assignmentName }}</strong> · {{ STATE_TEXT[it.assignmentState] }}
                    <template v-if="it.keptAssignments.length"> · {{ it.keptAssignments.join(', ') }} behålls</template>
                  </span>
                  <template v-if="canChoose(it)">
                    <span v-if="it.assignmentState !== 'existing'" class="small warn-text">Inget uppdrag har tidkoden</span>
                    <select class="input sm" :value="choice(it)" :aria-label="`Uppdrag för rad ${it.row}`" @change="setRowOption(it.row, { assignment: $event.target.value })">
                      <option value="create">Skapa uppdrag i backloggen</option>
                      <option value="none">Spara utan uppdrag</option>
                      <optgroup label="Koppla till befintligt uppdrag">
                        <option v-for="a in assignments" :key="a.id" :value="String(a.id)">{{ a.name }}</option>
                      </optgroup>
                    </select>
                  </template>
                </template>
                <span v-else-if="it.status !== 'Fel'" class="faint small">Ingen tidkod</span>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <div v-if="review && (review.newValues.length || review.newFields.length || review.newAssignments.length)" class="card-body info-box small">
        <p v-if="review.newFields.length"><strong>Nya fält:</strong> {{ review.newFields.join(', ') }}</p>
        <p v-if="review.newValues.length"><strong>Nya värden i listorna:</strong> {{ review.newValues.join(', ') }}</p>
        <p v-if="review.newAssignments.length"><strong>Nya uppdrag i backloggen:</strong> {{ review.newAssignments.join(', ') }}</p>
      </div>
    </section>

    <div v-if="headers.length" class="row wrap actions">
      <span class="muted small">Importen loggas i ändringsloggen.</span>
      <span class="spacer" />
      <RouterLink class="btn" to="/applikationer">Avbryt</RouterLink>
      <button class="btn primary" type="button" :disabled="busy || running || !hasChanges" @click="apply">
        Importera {{ toImport }} {{ toImport === 1 ? 'rad' : 'rader' }}
      </button>
    </div>
  </div>
</template>

<style scoped>
.steps-bar {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-4);
  list-style: none;
  margin: 0 0 var(--sp-4);
  padding: 0;
  color: var(--text-muted);
  font-size: var(--fs-sm);
  font-weight: 600;
}
.steps-bar li {
  display: flex;
  align-items: center;
  gap: 8px;
}
.steps-bar li span {
  display: grid;
  place-items: center;
  width: 22px;
  height: 22px;
  border-radius: 50%;
  background: var(--surface-3);
  color: var(--text-muted);
  font-size: var(--fs-xs);
}
.steps-bar li.cur {
  color: var(--text);
}
.steps-bar li.cur span,
.steps-bar li.done span {
  background: var(--accent);
  color: var(--on-accent);
}
.card + .card {
  margin-top: var(--sp-4);
}
.paste {
  font-family: var(--mono);
  font-size: var(--fs-sm);
  white-space: pre;
}
.cols-2 {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr);
  gap: var(--sp-5);
}
.map-row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  gap: var(--sp-2);
  align-items: center;
}
.map-col {
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.info-box {
  padding: var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
  color: var(--text-muted);
}
.info-box p {
  margin: 6px 0 0;
}
.info-box strong {
  color: var(--text);
}
.chip.warn {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.chip.err {
  background: var(--danger-soft);
  color: var(--danger);
}
.warn-text {
  color: var(--warning);
}
.badge.st-fel {
  background: var(--danger-soft);
  color: var(--danger);
}
.review td {
  vertical-align: top;
}
.review tr.err td {
  background: color-mix(in srgb, var(--danger-soft) 40%, transparent);
}
.result,
.via {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 4px;
}
.input.sm {
  height: 28px;
  width: auto;
  max-width: 260px;
  font-size: var(--fs-sm);
}
.spin {
  width: 14px;
  height: 14px;
  border: 2px solid var(--border);
  border-top-color: var(--accent);
  border-radius: 50%;
  animation: spin 0.8s linear infinite;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
.actions {
  position: sticky;
  bottom: calc(var(--bottomnav-h) + var(--sp-3));
  margin-top: var(--sp-4);
  padding: var(--sp-3);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-2);
}
@media (max-width: 900px) {
  .cols-2 {
    grid-template-columns: 1fr;
  }
}
</style>
