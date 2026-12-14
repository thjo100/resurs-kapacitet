<script setup>
// Mina anteckningar (v1.20): bara personen själv ser dem, inte samordnaren och inte admin. De skrivs inte i
// ändringsloggen och kommer inte med i JSON-exporten.
import { onMounted, ref } from 'vue'
import { api } from '../api.js'
import { toastError } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { confirmDialog } from './dialogs.js'
import Icon from './Icon.vue'

const props = defineProps({
  // Raderna i planen som en anteckning kan kopplas till: { id, title }.
  rows: { type: Array, default: () => [] },
})

const notes = ref([])
const loading = ref(true)
const draft = ref('')
const draftRow = ref(null)
const editing = ref(null)
const busy = ref(false)

onMounted(async () => {
  try {
    notes.value = await api.get('/api/me/notes')
  } catch (e) {
    toastError(e)
  } finally {
    loading.value = false
  }
})

async function add() {
  if (!draft.value.trim()) return
  busy.value = true
  try {
    const n = await api.post('/api/me/notes', { text: draft.value, rowId: draftRow.value })
    notes.value = [n, ...notes.value]
    draft.value = ''
    draftRow.value = null
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function saveEdit() {
  const e = editing.value
  try {
    const n = await api.put(`/api/me/notes/${e.id}`, { text: e.text, rowId: e.rowId })
    notes.value = notes.value.map((x) => (x.id === n.id ? n : x))
    editing.value = null
  } catch (err) {
    toastError(err)
  }
}

async function remove(n) {
  if (!(await confirmDialog({ title: 'Ta bort anteckningen?', message: 'Den går inte att få tillbaka.', confirmLabel: 'Ta bort', danger: true }))) return
  try {
    await api.del(`/api/me/notes/${n.id}`)
    notes.value = notes.value.filter((x) => x.id !== n.id)
  } catch (e) {
    toastError(e)
  }
}
const rowTitle = (id) => props.rows.find((r) => r.id === id)?.title
</script>

<template>
  <section class="card notes">
    <header class="card-head">
      <Icon name="lock" :size="16" />
      <h2>Mina anteckningar</h2>
    </header>
    <div class="card-body stack">
      <p class="private small"><Icon name="eye" :size="14" /> Bara du ser detta. Inte samordnaren, inte admin.</p>
      <form class="add" @submit.prevent="add">
        <textarea v-model="draft" class="input" rows="3" maxlength="4000" placeholder="Skriv en anteckning…" aria-label="Ny anteckning" />
        <div class="add-row">
          <select v-if="rows.length" v-model="draftRow" class="input sm" aria-label="Koppla till en förflyttning">
            <option :value="null">Ingen förflyttning</option>
            <option v-for="r in rows" :key="r.id" :value="r.id">{{ r.title }}</option>
          </select>
          <button class="btn sm primary" :disabled="busy || !draft.trim()">Spara</button>
        </div>
      </form>
      <p v-if="loading" class="muted small">Laddar…</p>
      <p v-else-if="!notes.length" class="muted small">Inga anteckningar än.</p>
      <ul v-else class="list">
        <li v-for="n in notes" :key="n.id" class="note">
          <template v-if="editing?.id === n.id">
            <textarea v-model="editing.text" class="input" rows="3" maxlength="4000" aria-label="Anteckning" />
            <div class="add-row">
              <select v-if="rows.length" v-model="editing.rowId" class="input sm" aria-label="Koppla till en förflyttning">
                <option :value="null">Ingen förflyttning</option>
                <option v-for="r in rows" :key="r.id" :value="r.id">{{ r.title }}</option>
              </select>
              <button type="button" class="btn sm ghost" @click="editing = null">Avbryt</button>
              <button type="button" class="btn sm primary" @click="saveEdit">Spara</button>
            </div>
          </template>
          <template v-else>
            <div class="meta muted small">
              {{ fmtDate(n.createdAt) }}<template v-if="n.rowTitle || rowTitle(n.rowId)"> · {{ n.rowTitle || rowTitle(n.rowId) }}</template>
              <span class="actions">
                <button class="btn ghost icon sm" :aria-label="'Ändra anteckningen'" @click="editing = { id: n.id, text: n.text, rowId: n.rowId }">
                  <Icon name="edit" :size="14" />
                </button>
                <button class="btn ghost icon sm danger" aria-label="Ta bort anteckningen" @click="remove(n)"><Icon name="trash" :size="14" /></button>
              </span>
            </div>
            <p class="text">{{ n.text }}</p>
          </template>
        </li>
      </ul>
    </div>
  </section>
</template>

<style scoped>
.stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.private {
  display: flex;
  align-items: center;
  gap: 6px;
  margin: 0;
  padding: 6px 10px;
  border-radius: var(--r-md);
  background: var(--surface-2);
  color: var(--text-muted);
}
.add,
.note {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.add-row {
  display: flex;
  gap: 6px;
  justify-content: flex-end;
  align-items: center;
}
.add-row select {
  flex: 1;
}
.input.sm {
  height: 30px;
}
.list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.note + .note {
  border-top: 1px solid var(--border);
  padding-top: var(--sp-3);
}
.meta {
  display: flex;
  align-items: center;
  gap: 4px;
}
.actions {
  margin-left: auto;
  display: inline-flex;
}
.text {
  margin: 0;
  white-space: pre-wrap;
}
</style>
