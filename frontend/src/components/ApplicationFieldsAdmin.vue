<script setup>
// Admin › Applikationsfält: fälten i applikationsregistret (t.ex. Ramverk, Node-version) och värdena i listfälten.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError, loadPlanning, store } from '../store.js'
import { confirmDialog } from './dialogs.js'
import Icon from './Icon.vue'

const TYPES = [
  { value: 'Lista', label: 'Lista', hint: 'Välj bland värden, nya värden läggs till' },
  { value: 'Text', label: 'Text', hint: 'Fri text' },
  { value: 'Lank', label: 'Länk', hint: 'Webbadress' },
]
const typeLabel = (t) => TYPES.find((x) => x.value === t)?.label ?? t

const fields = ref(null)
const selectedId = ref(null)
const form = reactive({ name: '', type: 'Lista', showInTable: true, options: [] })
const busy = ref(false)
let keySeq = 0

async function load(selectId = selectedId.value) {
  try {
    fields.value = await api.get('/api/applications/fields')
    const f = fields.value.find((x) => x.id === selectId) ?? fields.value[0]
    if (f) select(f)
    else selectedId.value = 'new'
  } catch (e) {
    toastError(e)
  }
}
load()

const selected = computed(() => fields.value?.find((f) => f.id === selectedId.value) ?? null)
function select(f) {
  selectedId.value = f.id
  Object.assign(form, {
    name: f.name,
    type: f.type,
    showInTable: f.showInTable,
    options: f.options.map((o) => ({ key: ++keySeq, id: o.id, value: o.value, used: o.used })),
  })
}
function startNew() {
  selectedId.value = 'new'
  Object.assign(form, { name: '', type: 'Lista', showInTable: true, options: [{ key: ++keySeq, id: null, value: '', used: 0 }] })
}
const addOption = () => form.options.push({ key: ++keySeq, id: null, value: '', used: 0 })

async function save() {
  if (!form.name.trim()) return toast('Fältet behöver en etikett.', { type: 'error' })
  busy.value = true
  try {
    const body = {
      name: form.name,
      type: form.type,
      showInTable: form.showInTable,
      // Byter ett textfält till lista skickas inga värden: servern gör de värden som redan finns till listans värden.
      options:
        form.type === 'Lista' && (selectedId.value === 'new' || selected.value?.type === 'Lista')
          ? form.options.filter((o) => o.value.trim()).map((o) => ({ id: o.id, value: o.value }))
          : null,
    }
    const saved = selectedId.value === 'new' ? await api.post('/api/applications/fields', body) : await api.put(`/api/applications/fields/${selectedId.value}`, body)
    toast(selectedId.value === 'new' ? `Fältet ${saved.name} lades till.` : 'Fältet är sparat.', { type: 'success' })
    await load(saved.id)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function remove() {
  const f = selected.value
  const ok = await confirmDialog({
    title: `Ta bort fältet ${f.name}?`,
    message: f.used
      ? `${f.used} ${f.used === 1 ? 'applikation har' : 'applikationer har'} ett värde i fältet. Värdena tas också bort. Det går inte att ångra.`
      : 'Inga applikationer har ett värde i fältet.',
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/applications/fields/${f.id}`)
    toast(`Fältet ${f.name} togs bort.`)
    selectedId.value = null
    await load(null)
  } catch (e) {
    toastError(e)
  }
}

async function move(f, d) {
  const ids = fields.value.map((x) => x.id)
  const i = ids.indexOf(f.id)
  const j = i + d
  if (j < 0 || j >= ids.length) return
  ;[ids[i], ids[j]] = [ids[j], ids[i]]
  try {
    await api.put('/api/applications/fields/order', ids)
    await load(selectedId.value)
    loadPlanning(store.planningYear ?? store.year, { silent: true })
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="fields-admin">
    <section class="card">
      <header class="card-head">
        <h3>Egna fält</h3>
        <span class="spacer" />
        <button class="btn sm" type="button" @click="startNew"><Icon name="plus" :size="14" /> Nytt fält</button>
      </header>
      <div v-if="!fields" class="card-body"><div class="skeleton" style="height: 120px" /></div>
      <ul v-else class="f-list" role="listbox" aria-label="Fält">
        <li v-for="(f, i) in fields" :key="f.id" role="option" :aria-selected="selectedId === f.id" class="f-item" :class="{ sel: selectedId === f.id }">
          <button type="button" class="f-main" @click="select(f)">
            <strong>{{ f.name }}</strong>
            <span class="muted small">{{ typeLabel(f.type) }} · {{ f.used }} {{ f.used === 1 ? 'applikation' : 'applikationer' }}{{ f.showInTable ? '' : ' · dold kolumn' }}</span>
          </button>
          <span class="f-move">
            <button type="button" class="btn ghost icon sm" :disabled="i === 0" :aria-label="`Flytta ${f.name} upp`" @click="move(f, -1)"><Icon name="arrow-up" :size="13" /></button>
            <button type="button" class="btn ghost icon sm" :disabled="i === fields.length - 1" :aria-label="`Flytta ${f.name} ner`" @click="move(f, 1)"><Icon name="arrow-down" :size="13" /></button>
          </span>
        </li>
        <li v-if="selectedId === 'new'" class="f-item sel"><span class="f-main"><strong>Nytt fält</strong></span></li>
      </ul>
      <div class="card-body faint xs fixed">
        <strong>Fasta fält:</strong> Namn, Team, Förvaltningsobjekt, DevOps-länk, Kontaktpersoner IT, Kontaktpersoner verksamheten och Beskrivning.
        Tidkoderna hämtas från applikationens uppdrag.
      </div>
    </section>

    <section v-if="selectedId" class="card">
      <header class="card-head">
        <h3>{{ selectedId === 'new' ? 'Nytt fält' : form.name || 'Fält' }}</h3>
        <span class="spacer" />
        <button v-if="selected" class="btn sm danger" type="button" @click="remove"><Icon name="trash" :size="14" /> Ta bort fältet</button>
      </header>
      <form class="card-body stack" @submit.prevent="save">
        <div class="form-grid">
          <label class="field"><span>Etikett *</span><input v-model="form.name" class="input" maxlength="60" required /></label>
          <label class="field">
            <span>Typ</span>
            <select v-model="form.type" class="input">
              <option v-for="t in TYPES" :key="t.value" :value="t.value">{{ t.label }} – {{ t.hint }}</option>
            </select>
          </label>
        </div>
        <label class="checkbox"><input v-model="form.showInTable" type="checkbox" /> Visas som kolumn i registret</label>
        <p v-if="selected && selected.type !== 'Lista' && form.type === 'Lista'" class="faint small">Värdena som applikationerna redan har blir listans värden.</p>

        <div v-if="form.type === 'Lista' && (selectedId === 'new' || selected?.type === 'Lista')" class="stack tight">
          <div class="opt-row opt-head">
            <span>Värde</span>
            <span class="num">Används av</span>
            <span />
          </div>
          <div v-for="(o, i) in form.options" :key="o.key" class="opt-row">
            <input v-model="o.value" class="input" maxlength="100" :aria-label="`Värde ${i + 1}`" />
            <span class="num muted small">{{ o.used }}</span>
            <button
              type="button"
              class="btn ghost icon sm"
              :disabled="o.used > 0"
              :title="o.used ? 'Används av applikationer. Byt värde på dem först, eller byt namn på värdet.' : 'Ta bort värdet'"
              :aria-label="`Ta bort ${o.value || 'värdet'}`"
              @click="form.options.splice(i, 1)"
            >
              <Icon name="x" :size="14" />
            </button>
          </div>
          <div><button type="button" class="btn sm" @click="addOption"><Icon name="plus" :size="14" /> Lägg till värde</button></div>
          <p class="faint xs">Byter du namn på ett värde ändras det på alla applikationer som har det.</p>
        </div>

        <div class="row">
          <button class="btn primary" type="submit" :disabled="busy">{{ selectedId === 'new' ? 'Lägg till' : 'Spara' }}</button>
          <button v-if="selected" class="btn" type="button" @click="select(selected)">Ångra ändringar</button>
        </div>
      </form>
    </section>
  </div>
</template>

<style scoped>
.fields-admin {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr);
  gap: var(--sp-4);
  align-items: start;
}
.f-list {
  list-style: none;
  margin: 0;
  padding: var(--sp-2);
}
.f-item {
  display: flex;
  align-items: center;
  border-radius: var(--r-md);
}
.f-item.sel {
  background: var(--accent-soft);
}
.f-main {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  padding: 8px 10px;
  border: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.f-move {
  display: flex;
}
.fixed {
  border-top: 1px solid var(--border);
}
.opt-row {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 90px 32px;
  gap: var(--sp-2);
  align-items: center;
}
.opt-head {
  font-size: var(--fs-xs);
  font-weight: 600;
  color: var(--text-muted);
}
@media (max-width: 900px) {
  .fields-admin {
    grid-template-columns: 1fr;
  }
}
</style>
