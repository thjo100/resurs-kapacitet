<script setup>
// Admin › Fokusområden (v1.17): den korta listan som personerna väljer bland på sina sidor (högst tre var).
// Admin lägger till, ändrar, sorterar och tar bort. Planerare och admin utser områdesansvariga.
// I drift finns inga områden från början. Admin kan lägga till förslagen med ett klick.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { isAdmin, toast, toastError } from '../store.js'
import { FOCUS_DESCRIPTION_MAX, FOCUS_NAME_MAX, hasFocus, moveId, peopleCount, responsibleCandidates } from '../utils/focus.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'

const areas = ref(null)
const people = ref([])
const SUGGESTED = ['Frontend', 'Backend', 'Integration', 'Arkitektur', 'Säkerhet', 'Test', 'Data', 'DevOps och drift', 'UX och tillgänglighet']

async function load() {
  try {
    areas.value = await api.get('/api/focus-areas')
  } catch (e) {
    areas.value = []
    toastError(e)
  }
}
load()
api
  .get('/api/people')
  .then((d) => (people.value = d.people))
  .catch(() => (people.value = []))

const list = computed(() => areas.value ?? [])
const busy = ref(false)

async function addSuggested() {
  busy.value = true
  try {
    areas.value = await api.post('/api/focus-areas/suggested')
    toast('Förslagen lades till. Ändra, sortera eller ta bort dem som inte passar.', { type: 'success' })
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

// ---------- Lägg till och ändra (admin) ----------
const edit = reactive({ open: false, area: null, name: '', description: '', isActive: true, busy: false })
function openEdit(area = null) {
  Object.assign(edit, { open: true, area, name: area?.name ?? '', description: area?.description ?? '', isActive: area?.isActive ?? true, busy: false })
}
async function saveEdit() {
  const name = edit.name.trim().replace(/\s+/g, ' ')
  if (!name) return toast('Fokusområdet måste ha ett namn.', { type: 'error' })
  edit.busy = true
  const body = { name, description: edit.description.trim(), isActive: edit.isActive }
  try {
    if (edit.area) await api.put(`/api/focus-areas/${edit.area.id}`, body)
    else await api.post('/api/focus-areas', body)
    toast(edit.area ? `${name} är sparat.` : `${name} lades till.`, { type: 'success' })
    edit.open = false
    await load()
  } catch (e) {
    toastError(e)
  } finally {
    edit.busy = false
  }
}

async function move(area, dir) {
  const ids = moveId(
    list.value.map((a) => a.id),
    area.id,
    dir,
  )
  if (!ids) return
  try {
    areas.value = await api.put('/api/focus-areas/order', { ids })
  } catch (e) {
    toastError(e)
  }
}

async function remove(area) {
  const ok = await confirmDialog({
    title: `Ta bort ${area.name}?`,
    message: area.people
      ? `${area.name} tas bort från ${peopleCount(area.people)}. Vill du bara att ingen ska kunna välja det längre kan du göra det inaktivt i stället.`
      : `${area.name} tas bort ur listan.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/focus-areas/${area.id}`)
    toast(`${area.name} togs bort.`)
    edit.open = false
    await load()
  } catch (e) {
    toastError(e)
  }
}

// ---------- Områdesansvariga (planerare och admin) ----------
const resp = reactive({ open: false, area: null, ids: [], q: '', busy: false })
function openResponsible(area) {
  Object.assign(resp, { open: true, area, ids: area.responsible.map((r) => r.id), q: '', busy: false })
}
const candidates = computed(() => responsibleCandidates(people.value, resp.area, resp.q))
function toggle(id, on) {
  resp.ids = on ? [...new Set([...resp.ids, id])] : resp.ids.filter((x) => x !== id)
}
const chosenNames = computed(() => resp.ids.map((id) => people.value.find((p) => p.id === id)?.name).filter(Boolean))
async function saveResponsible() {
  resp.busy = true
  try {
    await api.put(`/api/focus-areas/${resp.area.id}/responsible`, { resourceIds: resp.ids })
    toast(
      resp.ids.length
        ? `${chosenNames.value.join(', ')} är ${resp.ids.length === 1 ? 'områdesansvarig' : 'områdesansvariga'} för ${resp.area.name}.`
        : `${resp.area.name} har ingen områdesansvarig.`,
      { type: 'success' },
    )
    resp.open = false
    await load()
    api.get('/api/people').then((d) => (people.value = d.people))
  } catch (e) {
    toastError(e)
  } finally {
    resp.busy = false
  }
}
</script>

<template>
  <div class="stack">
    <section class="card">
      <header class="card-head">
        <div>
          <h3>Fokusområden <span v-if="list.length" class="chip">{{ list.length }}</span></h3>
          <p class="muted small">
            Breda områden som personerna väljer bland på sina sidor, högst tre var. De visas under namnet och går att filtrera på i Utvecklare.
            Områdesansvarig är någon som håller ihop området. Det utses här och räknas in bland personens tre.
          </p>
        </div>
        <span class="spacer" />
        <button v-if="isAdmin" class="btn primary" type="button" @click="openEdit()"><Icon name="plus" :size="16" /> Lägg till fokusområde</button>
      </header>

      <div v-if="!areas" class="card-body"><div class="skeleton" style="height: 120px" /></div>
      <div v-else-if="!list.length" class="card-body empty-state">
        <Icon name="target" :size="28" />
        <p class="strong">Inga fokusområden ännu</p>
        <p v-if="isAdmin" class="muted small">
          Börja med förslagen och ändra sedan det som inte passar: {{ SUGGESTED.join(', ') }}.
        </p>
        <p v-else class="muted small">En administratör lägger till dem.</p>
        <button v-if="isAdmin" class="btn" type="button" :disabled="busy" @click="addSuggested"><Icon name="sparkles" :size="16" /> Lägg till förslagen</button>
      </div>
      <div v-else class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th v-if="isAdmin" class="order"><span class="sr-only">Ordning</span></th>
              <th>Fokusområde</th>
              <th>Områdesansvariga</th>
              <th class="num">Personer</th>
              <th v-if="isAdmin" class="actions"><span class="sr-only">Åtgärder</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="(a, i) in list" :key="a.id" :class="{ inactive: !a.isActive }">
              <td v-if="isAdmin" class="order">
                <button class="btn ghost icon sm" type="button" :disabled="i === 0" :aria-label="`Flytta upp ${a.name}`" title="Flytta upp" @click="move(a, -1)">
                  <Icon name="chevron-up" :size="14" />
                </button>
                <button class="btn ghost icon sm" type="button" :disabled="i === list.length - 1" :aria-label="`Flytta ned ${a.name}`" title="Flytta ned" @click="move(a, 1)">
                  <Icon name="chevron-down" :size="14" />
                </button>
              </td>
              <td>
                <span class="name">
                  <span class="strong">{{ a.name }}</span>
                  <span v-if="!a.isActive" class="chip">Inaktivt</span>
                </span>
                <span v-if="a.description" class="muted small desc">{{ a.description }}</span>
              </td>
              <td>
                <span class="resp-cell">
                  <span v-if="a.responsible.length" class="resp-list">
                    <RouterLink v-for="r in a.responsible" :key="r.id" :to="`/person/${r.slug}`">{{ r.name }}</RouterLink>
                  </span>
                  <span v-else class="faint">Ingen</span>
                  <button class="btn ghost icon sm" type="button" :aria-label="`Ändra områdesansvariga för ${a.name}`" title="Ändra områdesansvariga" @click="openResponsible(a)">
                    <Icon name="target" :size="14" />
                  </button>
                </span>
              </td>
              <td class="num">
                <RouterLink v-if="a.people && a.isActive" :to="{ path: '/utvecklare', query: { fokus: a.slug } }" title="Visa i Utvecklare">{{ a.people }}</RouterLink>
                <span v-else :class="{ faint: !a.people }">{{ a.people }}</span>
              </td>
              <td v-if="isAdmin" class="actions">
                <button class="btn ghost icon sm" type="button" :aria-label="`Ändra ${a.name}`" title="Ändra" @click="openEdit(a)"><Icon name="edit" :size="15" /></button>
                <button class="btn ghost icon sm danger" type="button" :aria-label="`Ta bort ${a.name}`" title="Ta bort" @click="remove(a)"><Icon name="trash" :size="15" /></button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <Modal v-if="edit.open" variant="drawer" width="460px" :title="edit.area ? 'Ändra fokusområde' : 'Nytt fokusområde'" :subtitle="edit.area?.name ?? ''" @close="edit.open = false">
      <form id="focus-form" class="stack" @submit.prevent="saveEdit">
        <label class="field">
          <span>Namn *</span>
          <input v-model="edit.name" class="input" required :maxlength="FOCUS_NAME_MAX" autocomplete="off" placeholder="T.ex. Frontend" />
          <small v-if="edit.area?.people" class="faint">Byter du namn ändras det för {{ peopleCount(edit.area.people) }}.</small>
        </label>
        <label class="field">
          <span>Beskrivning</span>
          <textarea v-model="edit.description" class="input" rows="3" :maxlength="FOCUS_DESCRIPTION_MAX" placeholder="Vad ingår? Visas när man väljer och filtrerar." />
          <small class="faint num">{{ edit.description.length }} / {{ FOCUS_DESCRIPTION_MAX }}</small>
        </label>
        <label class="checkbox">
          <input v-model="edit.isActive" type="checkbox" />
          Aktivt – kan väljas och visas på personsidorna
        </label>
        <small v-if="!edit.isActive" class="faint">Ett inaktivt område syns inte och går inte att välja, men personerna som har det behåller det om det blir aktivt igen.</small>
      </form>
      <template #footer>
        <button v-if="edit.area" class="btn danger" type="button" @click="remove(edit.area)">Ta bort</button>
        <span class="spacer" />
        <button class="btn" type="button" @click="edit.open = false">Avbryt</button>
        <button class="btn primary" type="submit" form="focus-form" :disabled="edit.busy">Spara</button>
      </template>
    </Modal>

    <Modal v-if="resp.open" variant="drawer" width="460px" title="Områdesansvariga" :subtitle="resp.area.name" @close="resp.open = false">
      <div class="stack">
        <p class="muted small">
          Den som är områdesansvarig får en märkning på sin sida och står först när man filtrerar på {{ resp.area.name }}. Området räknas in bland personens tre
          och kan inte väljas bort av personen själv.
        </p>
        <label class="search">
          <Icon name="search" :size="14" />
          <input v-model="resp.q" class="input" type="search" placeholder="Sök namn, roll eller team…" aria-label="Sök personer" />
        </label>
        <p class="small" aria-live="polite">
          <strong>Valda:</strong> {{ chosenNames.length ? chosenNames.join(', ') : 'ingen' }}
        </p>
        <ul class="people-list" role="list">
          <li v-for="p in candidates" :key="p.id">
            <label class="checkbox">
              <input type="checkbox" :checked="resp.ids.includes(p.id)" @change="toggle(p.id, $event.target.checked)" />
              <span class="pl">
                <span>{{ p.name }}<span v-if="!p.isActive" class="faint"> (inaktiv)</span></span>
                <span class="faint xs">{{ [p.role, p.team?.name].filter(Boolean).join(' · ') }}<template v-if="hasFocus(p, resp.area.id)"> · har {{ resp.area.name }} som fokus</template></span>
              </span>
            </label>
          </li>
          <li v-if="!candidates.length" class="muted small">Ingen matchar.</li>
        </ul>
      </div>
      <template #footer>
        <span class="spacer" />
        <button class="btn" type="button" @click="resp.open = false">Avbryt</button>
        <button class="btn primary" type="button" :disabled="resp.busy" @click="saveResponsible">Spara</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
h3 {
  display: flex;
  align-items: center;
  gap: 8px;
}
.card-head {
  flex-wrap: wrap;
}
.card-head > div:first-child {
  max-width: 680px;
}
.strong {
  font-weight: 600;
}
.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
}
.actions {
  white-space: nowrap;
  text-align: right;
}
.order {
  width: 1%;
  white-space: nowrap;
}
.name {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.desc {
  display: block;
  max-width: 460px;
}
tr.inactive td:not(.actions):not(.order) {
  opacity: 0.6;
}
.resp-cell {
  display: flex;
  align-items: center;
  gap: var(--sp-1);
}
.resp-list {
  display: flex;
  flex-wrap: wrap;
  gap: 2px var(--sp-2);
}
.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-6) var(--sp-4);
  text-align: center;
  color: var(--text-muted);
}
.empty-state p {
  margin: 0;
  max-width: 520px;
}
.empty-state .strong {
  color: var(--text);
}
.search {
  position: relative;
  display: flex;
  align-items: center;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
}
.people-list {
  margin: 0;
  padding: 0;
  list-style: none;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  max-height: 50vh;
  overflow: auto;
}
.people-list li {
  padding: var(--sp-2) var(--sp-3);
  border-top: 1px solid var(--border);
}
.people-list li:first-child {
  border-top: 0;
}
.people-list .checkbox {
  align-items: flex-start;
}
.pl {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
</style>
