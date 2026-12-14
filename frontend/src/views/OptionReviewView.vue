<script setup>
// Admin › Applikationsfält › Se över värden (v1.24): namn som inte går att tolka, dubbletter, version som saknas,
// två tekniker i ett värde och okända produkter. Förslagen räknas fram av servern (Services/OptionReview.cs).
// Inget ändras förrän admin trycker Använd.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { KIND_NAMES } from '../utils/endoflife.js'
import Icon from '../components/Icon.vue'
import EndOfLifeDialog from '../components/EndOfLifeDialog.vue'

const items = ref(null)
const done = ref([])
const filter = ref('alla')
const choice = reactive({})
const custom = reactive({})
const versions = reactive({})
const busy = ref(false)
const dialog = ref(null)

async function load() {
  try {
    setItems(await api.get('/api/applications/fields/review'))
  } catch (e) {
    toastError(e)
    items.value = []
  }
}
function setItems(list) {
  items.value = list
  for (const it of list) {
    choice[it.optionId] ??= defaultChoice(it)
    versions[it.optionId] ??= Object.fromEntries(it.apps.map((a) => [a.id, '']))
  }
}
load()

const defaultChoice = (it) => (it.kind === 'version' ? 'split' : it.kind === 'okand' ? 'search' : 's0')

const KINDS = ['dubblett', 'namnet', 'version', 'tva', 'okand', 'koppla']
const tabs = computed(() => [
  { id: 'alla', label: 'Alla', count: items.value?.length ?? 0 },
  ...KINDS.map((k) => ({ id: k, label: k === 'koppla' ? 'Kan kopplas' : KIND_NAMES[k][0].toUpperCase() + KIND_NAMES[k].slice(1), count: (items.value ?? []).filter((i) => i.kind === k).length })).filter(
    (t) => t.count,
  ),
])
const shown = computed(() => (items.value ?? []).filter((i) => filter.value === 'alla' || i.kind === filter.value))
const summary = computed(() => {
  const list = items.value ?? []
  const issues = list.filter((i) => i.kind !== 'koppla').length
  const linkable = list.length - issues
  return `${issues} ${issues === 1 ? 'värde att se över' : 'värden att se över'}${linkable ? `, ${linkable} som kan kopplas direkt` : ''}.`
})
// Förslag som kan användas utan att admin väljer något: dubbletter, namn och koppling.
const simple = computed(() => (items.value ?? []).filter((i) => ['dubblett', 'namnet', 'koppla'].includes(i.kind) && i.suggestions.length))

const usedText = (n) => (n === 1 ? '1 applikation' : `${n} applikationer`)

function request(it) {
  const c = choice[it.optionId]
  if (c === 'ignore') return { optionId: it.optionId, action: 'ignore', ignore: true }
  if (c === 'custom') return { optionId: it.optionId, action: 'rename', value: custom[it.optionId] ?? '' }
  if (c === 'split') return { optionId: it.optionId, action: 'split', versions: versions[it.optionId] }
  const s = it.suggestions[Number(c.slice(1))]
  if (!s) return null
  if (s.intoOptionId) return { optionId: it.optionId, action: 'merge', intoOptionId: s.intoOptionId }
  if (s.value === it.value && s.product) return { optionId: it.optionId, action: 'link', product: s.product, release: s.release }
  return { optionId: it.optionId, action: 'rename', value: s.value, product: s.product ?? null, release: s.release ?? null }
}

async function apply(it) {
  if (choice[it.optionId] === 'search') {
    dialog.value = { option: { id: it.optionId, value: it.value }, field: { id: it.fieldId, name: it.fieldName } }
    return
  }
  const body = request(it)
  if (!body) return
  busy.value = true
  try {
    const res = await api.post('/api/applications/fields/review/apply', body)
    done.value.unshift({ key: `${it.optionId}-${Date.now()}`, field: it.fieldName, text: res.text })
    if (res.message) toast(res.message, { type: 'error' })
    setItems(res.items)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function applyAll() {
  busy.value = true
  let n = 0
  try {
    for (const it of [...simple.value]) {
      if (!items.value.some((x) => x.optionId === it.optionId && x.kind === it.kind)) continue
      choice[it.optionId] = 's0'
      const body = request(it)
      if (!body) continue
      const res = await api.post('/api/applications/fields/review/apply', body)
      done.value.unshift({ key: `${it.optionId}-${Date.now()}`, field: it.fieldName, text: res.text })
      setItems(res.items)
      n++
    }
    toast(`${n} ${n === 1 ? 'förslag användes' : 'förslag användes'}.`, { type: 'success' })
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function linked() {
  const it = dialog.value
  dialog.value = null
  done.value.unshift({ key: `${it.option.id}-${Date.now()}`, field: it.field.name, text: `${it.option.value} kopplades till endoflife.date` })
  await load()
}
</script>

<template>
  <div class="page review">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/admin/applikationsfalt">Applikationsfält</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>Se över värden</span>
    </nav>
    <div class="page-head">
      <div>
        <h1>Se över värden</h1>
        <p class="sub">Förslag för att städa namnen och koppla fler värden till endoflife.date. Inget ändras förrän du trycker Använd.</p>
      </div>
      <span class="spacer" />
      <button v-if="simple.length" type="button" class="btn" :disabled="busy" @click="applyAll">
        <Icon name="check" :size="14" /> Använd {{ simple.length }} enkla förslag
      </button>
    </div>

    <div v-if="items === null" class="skeleton" style="height: 200px" />
    <template v-else>
      <div class="row wrap">
        <div class="segmented" role="group" aria-label="Visa">
          <button v-for="t in tabs" :key="t.id" type="button" :aria-pressed="filter === t.id" @click="filter = t.id">{{ t.label }} ({{ t.count }})</button>
        </div>
        <span class="muted small">{{ summary }}</span>
      </div>

      <ul v-if="done.length" class="done small" aria-live="polite">
        <li v-for="d in done.slice(0, 5)" :key="d.key"><Icon name="check" :size="14" /> <strong>Klart.</strong> {{ d.field }}: {{ d.text }}.</li>
      </ul>

      <section class="card">
        <div v-if="!shown.length" class="card-body muted">Inget att se över här.</div>
        <div v-else class="r-table">
          <div class="r-row r-head xs">
            <span>Värde i dag</span>
            <span>Varför</span>
            <span>Förslag</span>
            <span />
          </div>
          <div v-for="it in shown" :key="it.optionId" class="r-row">
            <div class="r-value">
              <span class="faint xs">{{ it.fieldName }}</span>
              <strong>{{ it.value }}</strong>
              <span class="row tight">
                <span class="lc" :class="it.kind === 'koppla' ? 'lc-ok' : 'lc-warn'">{{ KIND_NAMES[it.kind] }}</span>
                <span class="faint xs">{{ usedText(it.apps.length) }}</span>
              </span>
            </div>
            <div class="small muted">{{ it.why }}</div>
            <div class="r-choices small" role="radiogroup" :aria-label="`Förslag för ${it.value}`">
              <template v-if="it.kind === 'version'">
                <span class="faint xs">Version per applikation</span>
                <label v-for="a in it.apps" :key="a.id" class="r-app">
                  <span>{{ a.name }}</span>
                  <select v-model="versions[it.optionId][a.id]" class="input sm">
                    <option value="">Vet inte än</option>
                    <option v-for="v in it.versions" :key="v" :value="v">{{ v }}</option>
                  </select>
                </label>
                <p v-if="!it.apps.length" class="faint xs">Ingen applikation använder värdet.</p>
              </template>
              <template v-else>
                <span v-if="it.kind === 'tva'" class="faint xs">Vilken teknik ska värdet följa?</span>
                <label v-for="(s, i) in it.suggestions" :key="i" class="radio">
                  <input v-model="choice[it.optionId]" type="radio" :value="`s${i}`" />
                  <span>{{ s.intoOptionId ? 'Slå ihop med' : s.value === it.value ? '' : 'Byt namn till' }} {{ s.text }}</span>
                </label>
                <label v-if="it.kind === 'okand'" class="radio">
                  <input v-model="choice[it.optionId]" type="radio" value="search" />
                  <span>Sök själv på endoflife.date…</span>
                </label>
                <label v-if="it.kind !== 'koppla'" class="radio">
                  <input v-model="choice[it.optionId]" type="radio" value="custom" />
                  <span>Byt namn till</span>
                  <input v-model="custom[it.optionId]" class="input sm" maxlength="100" :aria-label="`Nytt namn för ${it.value}`" @focus="choice[it.optionId] = 'custom'" />
                </label>
              </template>
              <label class="radio">
                <input v-model="choice[it.optionId]" type="radio" value="ignore" />
                <span>Sätts för hand med flit. Markeras inte längre som otolkat.</span>
              </label>
            </div>
            <div>
              <button type="button" class="btn sm primary" :disabled="busy" @click="apply(it)">Använd</button>
            </div>
          </div>
        </div>
      </section>

      <section class="card">
        <div class="card-body small muted">
          <strong>Så tolkas ett värde.</strong>
          Ett värde är tolkat när det träffar en produkt och version på endoflife.date, eller när fältet har en produkt och värdet är en version.
          Stora och små bokstäver, punkter, mellanslag och ett v före versionen räknas inte (Vue3, vue 3 och Vue 3 är samma). Kända andra
          stavningar finns i en lista (VueJS → Vue, .Net Core → .NET Core, Node.js → fältets produkt). Allt som slås ihop eller byter namn följer
          med på applikationerna och skrivs i ändringsloggen.
        </div>
      </section>
    </template>

    <EndOfLifeDialog v-if="dialog" :option="dialog.option" :field="dialog.field" @close="dialog = null" @saved="linked" />
  </div>
</template>

<style scoped>
.review {
  display: flex;
  flex-direction: column;
  gap: var(--sp-4);
}
.done {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 4px;
  color: var(--occ-ok-fg);
}
.r-row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.2fr) minmax(0, 1.6fr) auto;
  gap: var(--sp-3);
  align-items: start;
  padding: var(--sp-3) var(--sp-4);
  border-top: 1px solid var(--border);
}
.r-head {
  border-top: 0;
  font-weight: 600;
  color: var(--text-muted);
  padding-bottom: 0;
}
.r-value {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.r-choices {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
}
.radio {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
}
.radio .input {
  flex: 1 1 140px;
  min-width: 0;
}
.r-app {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: var(--sp-2);
  align-items: center;
}
.row.tight {
  gap: 6px;
}
@media (max-width: 900px) {
  .r-row {
    grid-template-columns: 1fr;
  }
  .r-head {
    display: none;
  }
}
</style>
