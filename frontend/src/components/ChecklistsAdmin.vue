<script setup>
// Admin › Checklistor (v1.39): en mall per typ (Börjar, Slutar) och anställningstyp, med uppgifter, ansvarig roll och dag i
// förhållande till datumet. En ändrad mall påverkar bara nya checklistor.
import { computed, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { RESOURCE_TYPES } from '../utils/format.js'
import { CHECK_ROLES, KINDS, freeChecks } from '../utils/checklists.js'
import { confirmDialog } from './dialogs.js'
import Icon from './Icon.vue'

const templates = ref(null)
const checks = ref([])
const form = ref(null)
const saved = ref('')
const old = ref(0)
const busy = ref(false)
let seq = 0

const edit = (t) => {
  form.value = { ...t, resourceType: t.resourceType ?? '', tasks: t.tasks.map((x) => ({ ...x, key: ++seq })) }
  saved.value = JSON.stringify(form.value)
}
const dirty = computed(() => !!form.value && JSON.stringify(form.value) !== saved.value)
const available = computed(() => freeChecks(checks.value, form.value?.kind, form.value?.tasks ?? []))

async function load(id = form.value?.id) {
  try {
    const data = await api.get('/api/checklist-templates')
    templates.value = data.templates
    checks.value = data.checks
    edit(data.templates.find((t) => t.id === id) ?? data.templates[0])
    old.value = (await api.get('/api/checklists/old')).count
  } catch (e) {
    templates.value ??= []
    toastError(e)
  }
}
load()

async function leave() {
  return !dirty.value || confirmDialog({ title: 'Lämna utan att spara?', message: 'Ändringarna i mallen sparas inte.', confirmLabel: 'Lämna', danger: true })
}
async function select(t) {
  if (t.id !== form.value?.id && (await leave())) edit(t)
}
async function create(kind) {
  if (await leave()) edit({ id: null, kind, resourceType: null, name: `${KINDS[kind]} – ny mall`, isActive: true, tasks: [] })
}

const addTask = () => form.value.tasks.push({ key: ++seq, id: null, title: '', description: null, role: 'Chef', offsetDays: 0, link: null, checkKey: null })
function addCheck(key) {
  const c = checks.value.find((x) => x.key === key)
  if (c) form.value.tasks.push({ key: ++seq, id: null, title: c.title, description: null, role: c.role, offsetDays: c.offsetDays, link: null, checkKey: c.key })
}
function move(i, dir) {
  const list = form.value.tasks
  ;[list[i], list[i + dir]] = [list[i + dir], list[i]]
}

async function save() {
  busy.value = true
  const f = form.value
  const body = { kind: f.kind, resourceType: f.resourceType || null, name: f.name, isActive: f.isActive, tasks: f.tasks.map(({ key, ...t }) => ({ ...t, offsetDays: Number(t.offsetDays) || 0 })) }
  try {
    const t = f.id ? await api.put(`/api/checklist-templates/${f.id}`, body) : await api.post('/api/checklist-templates', body)
    toast(`${t.name} är sparad.`, { type: 'success' })
    await load(t.id)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
async function remove() {
  if (!(await confirmDialog({ title: `Ta bort ${form.value.name}?`, message: 'Checklistor som redan är startade påverkas inte.', confirmLabel: 'Ta bort', danger: true }))) return
  try {
    await api.del(`/api/checklist-templates/${form.value.id}`)
    await load(null)
  } catch (e) {
    toastError(e)
  }
}
async function prune() {
  if (!(await confirmDialog({ title: 'Ta bort gamla checklistor?', message: `${old.value} avslutade checklistor som är äldre än ett år tas bort. Det går inte att ångra.`, confirmLabel: 'Ta bort', danger: true }))) return
  try {
    const res = await api.del('/api/checklists/old')
    toast(`${res.removed} checklistor togs bort.`)
    old.value = 0
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="admin-cl">
    <aside class="card side">
      <h3 class="card-head">Mallar</h3>
      <div v-if="!templates" class="skeleton" style="height: 160px" />
      <ul v-else role="list">
        <li v-for="t in templates" :key="t.id">
          <button type="button" :aria-current="form?.id === t.id" @click="select(t)">
            <span :class="{ faint: !t.isActive }">{{ t.name }}</span><span class="chip">{{ t.tasks.length }}</span>
          </button>
        </li>
      </ul>
      <div class="new row wrap">
        <button class="btn sm" type="button" @click="create('Borjar')"><Icon name="plus" :size="14" /> Börjar</button>
        <button class="btn sm" type="button" @click="create('Slutar')"><Icon name="plus" :size="14" /> Slutar</button>
      </div>
      <div class="old">
        <p class="muted small">Avslutade checklistor sparas ett år efter datumet.</p>
        <button v-if="old" class="btn sm" type="button" @click="prune">Ta bort {{ old }} äldre</button>
        <p v-else class="faint small">Inga är äldre än så.</p>
      </div>
    </aside>

    <section v-if="form" class="card main">
      <header class="card-head">
        <span class="badge" :class="`ck-${form.kind}`">{{ KINDS[form.kind] }}</span>
        <h3>{{ form.name || 'Ny mall' }}</h3>
        <span class="spacer" />
        <span v-if="dirty" class="warning-text small">Inte sparad</span>
        <button v-if="form.id" class="btn sm danger" type="button" @click="remove">Ta bort</button>
        <button class="btn primary sm" type="button" :disabled="busy || !dirty" @click="save">Spara</button>
      </header>
      <div class="card-body stack">
        <div class="form-grid">
          <label class="field"><span>Namn *</span><input v-model="form.name" class="input" maxlength="80" /></label>
          <label class="field"><span>Anställning</span><select v-model="form.resourceType" class="input"><option value="">Alla</option><option v-for="(label, k) in RESOURCE_TYPES" :key="k" :value="k">{{ label }}</option></select></label>
          <label class="checkbox"><input v-model="form.isActive" type="checkbox" /> Går att välja</label>
        </div>
        <div class="table-wrap">
          <table class="table tasks">
            <thead><tr><th><span class="sr-only">Ordning</span></th><th>Uppgift</th><th>Ansvarig roll</th><th>Dag</th><th>Länk</th><th><span class="sr-only">Ta bort</span></th></tr></thead>
            <tbody>
              <tr v-for="(t, i) in form.tasks" :key="t.key">
                <td class="order">
                  <button class="btn ghost icon sm" type="button" :disabled="i === 0" :aria-label="`Flytta upp ${t.title}`" @click="move(i, -1)"><Icon name="chevron-up" :size="14" /></button>
                  <button class="btn ghost icon sm" type="button" :disabled="i === form.tasks.length - 1" :aria-label="`Flytta ned ${t.title}`" @click="move(i, 1)"><Icon name="chevron-down" :size="14" /></button>
                </td>
                <td class="t-title">
                  <input v-model="t.title" class="input" maxlength="200" aria-label="Uppgift" />
                  <span v-if="t.checkKey" class="badge auto" title="PULS bockar av uppgiften när den är klar">Bockas av automatiskt</span>
                </td>
                <td><select v-model="t.role" class="input role" aria-label="Ansvarig roll"><option v-for="r in CHECK_ROLES" :key="r.value" :value="r.value">{{ r.label }}</option></select></td>
                <td><input v-model.number="t.offsetDays" class="input num" type="number" min="-366" max="366" aria-label="Dag i förhållande till datumet" /></td>
                <td class="link"><input v-if="!t.checkKey" v-model="t.link" class="input" maxlength="500" placeholder="https://… eller /team" aria-label="Länk" /><span v-else class="faint small nowrap">Rätt sida i PULS</span></td>
                <td><button class="btn ghost icon sm danger" type="button" :aria-label="`Ta bort ${t.title}`" @click="form.tasks.splice(i, 1)"><Icon name="trash" :size="15" /></button></td>
              </tr>
              <tr v-if="!form.tasks.length"><td colspan="6" class="muted">Inga uppgifter än.</td></tr>
            </tbody>
          </table>
        </div>
        <div class="row wrap">
          <button class="btn" type="button" @click="addTask"><Icon name="plus" :size="16" /> Uppgift</button>
          <select v-if="available.length" class="input check" value="" aria-label="Lägg till en kontroll" @change="(addCheck($event.target.value), ($event.target.value = ''))">
            <option value="">+ Kontroll som bockas av automatiskt…</option>
            <option v-for="c in available" :key="c.key" :value="c.key">{{ c.title }}</option>
          </select>
        </div>
        <p class="muted small">
          Dag räknas från {{ form.kind === 'Slutar' ? 'sista' : 'första' }} dagen: −14 är två veckor före. Rollen blir en person i checklistan. Saknas chefen eller teamledarens konto går uppgiften till planerarna.
          Uppgifter för andra system är bara påminnelser. En ändrad mall påverkar bara nya checklistor.
        </p>
      </div>
    </section>
  </div>
</template>

<style scoped>
.admin-cl {
  display: grid;
  grid-template-columns: 220px minmax(0, 1fr);
  gap: var(--sp-4);
  align-items: start;
}
.side h3 {
  margin: 0;
}
.side ul {
  margin: 0;
  padding: var(--sp-2);
  list-style: none;
}
.side li button {
  width: 100%;
  min-height: 38px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 var(--sp-3);
  border: 0;
  border-radius: var(--r-md);
  background: none;
  font: inherit;
  color: inherit;
  text-align: left;
  cursor: pointer;
}
.side li button:hover {
  background: var(--surface-2);
}
.side li button[aria-current='true'] {
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}
.new,
.old {
  padding: var(--sp-3);
  border-top: 1px solid var(--border);
}
.old p {
  margin: 0 0 var(--sp-2);
}
.order {
  width: 1%;
  white-space: nowrap;
}
.t-title {
  min-width: 300px;
}
.t-title .badge {
  margin-top: 4px;
}
.badge.auto {
  background: var(--accent-soft);
  color: var(--accent);
}
.role {
  width: 150px;
}
.tasks .num {
  width: 68px;
}
.link {
  min-width: 120px;
}
.check {
  width: auto;
}
@media (max-width: 900px) {
  .admin-cl {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
