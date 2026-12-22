<script setup>
// Checklistan på personsidan (v1.39): uppgifterna efter tid med ansvarig och datum. För Slutar visas också om det är berättat för
// teamet och vad som ska lämnas över. Vad den inloggade får göra kommer från servern (list.rights).
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { loadPlanning, store, toast, toastError } from '../store.js'
import { todayIso } from '../utils/lifecycle.js'
import { fmtDate } from '../utils/format.js'
import { CHECK_ROLES, KINDS, day, groupTasks } from '../utils/checklists.js'
import { confirmDialog } from './dialogs.js'
import ChecklistRow from './ChecklistRow.vue'
import Expander from './Expander.vue'
import HandoverList from './HandoverList.vue'
import Icon from './Icon.vue'

const props = defineProps({ list: { type: Object, required: true } })
const emit = defineEmits(['updated', 'reload'])
const today = todayIso()
const slutar = computed(() => props.list.kind === 'Slutar')
const groups = computed(() => groupTasks(props.list.kind, props.list.tasks))
const first = computed(() => props.list.name.split(' ')[0])
const open = ref(!props.list.closed)
const busy = ref(false)
const menu = ref(null) // uppgiften vars val är utfällda

async function run(fn, message) {
  busy.value = true
  try {
    const updated = await fn()
    if (updated) emit('updated', updated)
    if (message) toast(message, { type: 'success' })
    return true
  } catch (e) {
    toastError(e)
    emit('reload')
    return false
  } finally {
    busy.value = false
  }
}
const url = computed(() => `/api/checklists/${props.list.id}`)
const setTask = (t, body) => run(() => api.put(`/api/checklists/tasks/${t.id}`, body))
const removeTask = (t) => run(() => api.del(`/api/checklists/tasks/${t.id}`))

// ---------- Fadder ----------
const people = ref([])
const pickBuddy = ref(false)
async function openBuddy() {
  pickBuddy.value = !pickBuddy.value
  if (!people.value.length)
    try {
      people.value = (await api.get('/api/people')).people.filter((p) => p.isActive && p.id !== props.list.resourceId)
    } catch (e) {
      toastError(e)
    }
}
async function setBuddy(id) {
  if (await run(() => api.put(`${url.value}/buddy`, { resourceId: id ? Number(id) : null }))) pickBuddy.value = false
}

// ---------- Egen uppgift ----------
const add = reactive({ open: false, title: '', role: 'Teamledare', dueOn: '', link: '' })
const openAdd = () => Object.assign(add, { open: true, title: '', role: 'Teamledare', dueOn: props.list.date, link: '' })
async function saveAdd() {
  if (await run(() => api.post(`${url.value}/tasks`, { title: add.title, role: add.role, dueOn: add.dueOn, link: add.link || null }))) add.open = false
}

// ---------- Datum, berätta och avbryt ----------
const move = reactive({ open: false, date: '' })
async function saveDate() {
  if (await run(() => api.put(`${url.value}/date`, { date: move.date }), 'Datumet är flyttat, och uppgifterna följde med.')) {
    move.open = false
    emit('reload')
    loadPlanning(store.year, { silent: true })
  }
}
async function announce() {
  const ok = await confirmDialog({
    title: `Berätta att ${props.list.name} slutar ${day(props.list.date, today)}?`,
    message: 'Slutdatumet skrivs på personen. Alla som får se personsidan ser det då, kapaciteten räknas ner och teamledaren får sina uppgifter.',
    confirmLabel: 'Berätta för teamet',
  })
  if (!ok) return
  if (await run(() => api.post(`${url.value}/announce`), 'Nu syns slutdatumet för alla.')) {
    emit('reload')
    loadPlanning(store.year, { silent: true })
  }
}
async function cancel() {
  const ok = await confirmDialog({
    title: `Avbryt checklistan för ${props.list.name}?`,
    message: `Uppgifterna som är kvar tas bort.${slutar.value && props.list.announced ? ' Slutdatumet står kvar på personen tills admin ändrar det.' : ''}`,
    confirmLabel: 'Avbryt checklistan',
    danger: true,
  })
  if (ok && (await run(() => api.post(`${url.value}/cancel`), 'Checklistan är avbruten.'))) emit('reload')
}
</script>

<template>
  <section id="checklista" class="card checklist" :aria-label="`Checklista: ${KINDS[list.kind]}`">
    <header class="card-head" :class="{ closed: !open }">
      <h2>{{ KINDS[list.kind] }} {{ day(list.date, today) }}</h2>
      <span v-if="list.closed" class="badge st-Pagaende">Klar</span>
      <span v-if="list.overdue" class="danger-text small">{{ list.overdue }} {{ list.overdue === 1 ? 'försenad' : 'försenade' }}</span>
      <span class="spacer" />
      <span class="muted small nowrap">{{ list.done }} av {{ list.total }} klara</span>
      <div class="progress done bar" aria-hidden="true"><div class="fill" :style="{ width: `${list.total ? (list.done / list.total) * 100 : 0}%` }" /></div>
      <button type="button" class="btn ghost icon sm" :aria-expanded="open" :aria-label="open ? 'Fäll ihop' : 'Fäll ut'" @click="open = !open"><Icon :name="open ? 'chevron-up' : 'chevron-down'" :size="16" /></button>
    </header>
    <Expander :open="open">
      <div v-if="slutar && !list.announced" class="secret">
        <span><strong>Inte berättat för teamet än.</strong> Datumet syns bara för {{ list.isSelf ? 'dig' : first }}, chefen, planerare och admin.</span>
        <span class="spacer" />
        <button v-if="list.rights.announce" class="btn sm" type="button" :disabled="busy" @click="announce">Berätta för teamet…</button>
      </div>

      <HandoverList v-if="slutar" :list="list" @updated="(l) => emit('updated', l)" />

      <template v-for="g in groups" :key="g.title">
        <h3 class="group">{{ g.title }}</h3>
        <template v-for="t in g.tasks" :key="t.id">
          <ChecklistRow :task="t.checkKey === 'fadder' || t.checkKey === 'overlamnat' ? { ...t, link: null } : t" show-who :busy="busy" @toggle="(v) => setTask(t, { done: v })">
            <template v-if="t.checkKey === 'fadder'" #title>
              <template v-if="list.buddy">: <RouterLink :to="`/person/${list.buddy.slug}`">{{ list.buddy.name }}</RouterLink></template>
              <button v-if="list.rights.setBuddy" class="btn sm" type="button" :aria-expanded="pickBuddy" @click="openBuddy">{{ list.buddy ? 'Byt' : 'Välj fadder' }}</button>
            </template>
            <template v-if="t.checkKey === 'fadder' && pickBuddy" #below>
              <select class="input buddy" :value="list.buddy?.id ?? ''" aria-label="Fadder" :disabled="busy" @change="setBuddy($event.target.value)">
                <option value="">Ingen fadder</option>
                <option v-for="p in people" :key="p.id" :value="p.id">{{ p.name }}{{ p.team ? ` · ${p.team.name}` : '' }}</option>
              </select>
            </template>
            <template v-if="menu === t.id" #below>
              <span class="row wrap opts">
                <button class="btn sm" type="button" :disabled="busy" @click="setTask(t, { notNeeded: !t.notNeeded }).then(() => (menu = null))">{{ t.notNeeded ? 'Behövs ändå' : 'Behövs inte' }}</button>
                <button v-if="t.isCustom && list.rights.addTask" class="btn sm danger" type="button" :disabled="busy" @click="removeTask(t)">Ta bort</button>
              </span>
            </template>
            <template #end>
              <button v-if="t.canTick" class="btn ghost icon sm" type="button" :aria-expanded="menu === t.id" :aria-label="`Fler val för ${t.title}`" title="Fler val" @click="menu = menu === t.id ? null : t.id"><Icon name="more" :size="15" /></button>
              <span v-else class="no-menu" />
            </template>
          </ChecklistRow>
        </template>
      </template>

      <form v-if="add.open" class="add" @submit.prevent="saveAdd">
        <div class="form-grid">
          <label class="field wide"><span>Uppgift *</span><input v-model="add.title" class="input" required maxlength="200" placeholder="T.ex. Beställ passerkort" /></label>
          <label class="field"><span>Ansvarig</span><select v-model="add.role" class="input"><option v-for="r in CHECK_ROLES" :key="r.value" :value="r.value">{{ r.label }}</option></select></label>
          <label class="field"><span>Senast *</span><input v-model="add.dueOn" class="input" type="date" required /></label>
          <label class="field"><span>Länk (valfri)</span><input v-model="add.link" class="input" maxlength="500" placeholder="https://…" /></label>
        </div>
        <p class="muted small">En påminnelse om något som görs i ett annat system. PULS skickar inget dit. Skriv inget känsligt här.</p>
        <div class="row"><button class="btn primary sm" type="submit" :disabled="busy">Lägg till</button><button class="btn sm" type="button" @click="add.open = false">Avbryt</button></div>
      </form>
      <form v-if="move.open" class="add" @submit.prevent="saveDate">
        <label class="field"><span>{{ slutar ? 'Ny sista dag' : 'Ny första dag' }}</span><input v-model="move.date" class="input date" type="date" required :min="slutar ? today : undefined" /></label>
        <div class="row"><button class="btn primary sm" type="submit" :disabled="busy || !move.date">Flytta</button><button class="btn sm" type="button" @click="move.open = false">Avbryt</button></div>
      </form>

      <footer class="foot">
        <button v-if="list.rights.addTask && !add.open" class="btn sm" type="button" @click="openAdd"><Icon name="plus" :size="14" /> Lägg till uppgift</button>
        <button v-if="list.rights.changeDate && !move.open" class="btn sm" type="button" @click="Object.assign(move, { open: true, date: list.date })">Flytta datumet</button>
        <button v-if="list.rights.cancel" class="btn ghost sm danger" type="button" :disabled="busy" @click="cancel">Avbryt checklistan</button>
        <span class="spacer" />
        <span class="faint xs">Startad av {{ list.startedBy }} {{ fmtDate(list.startedAt) }}</span>
      </footer>
      <p class="muted small info">
        <template v-if="slutar">Inget skäl till att någon slutar sparas. {{ first }} finns kvar i årets siffror.</template>
        <template v-else>Checklistan syns för {{ list.isSelf ? 'dig' : first }}, chefen, teamledaren, planerare och admin.</template>
      </p>
    </Expander>
  </section>
</template>

<style scoped>
.checklist {
  margin-bottom: var(--sp-4);
  overflow: hidden;
  scroll-margin-top: 80px;
}
.card-head.closed {
  border-bottom: 0;
}
.bar {
  width: 160px;
}
.group {
  margin: 0;
  padding: 6px var(--sp-4);
  background: var(--surface-2);
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.secret {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--sp-2);
  padding: var(--sp-3) var(--sp-4);
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.buddy {
  max-width: 320px;
}
.opts {
  padding: 4px 0;
}
.no-menu {
  width: 28px;
}
.add {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-4);
  border-top: 1px solid var(--border);
  background: var(--surface-2);
}
.add p {
  margin: 0;
}
.date {
  max-width: 200px;
}
.foot {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-3) var(--sp-4) 0;
  border-top: 1px solid var(--border);
}
.info {
  margin: 0;
  padding: var(--sp-2) var(--sp-4) var(--sp-3);
}
@media (max-width: 767px) {
  .bar,
  .secret .spacer,
  .no-menu {
    display: none;
  }
}
</style>
