<script setup>
// Tilldela ett uppdrag till en resurs (efter drag-n-drop eller via "Tilldela"). Förhandsvisar fördelningen per månad.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import {
  store,
  canEdit,
  index,
  thresholds,
  resourceAllocated,
  assignmentAllocatedTotal,
  createAllocation,
  toast,
  toastError,
} from '../store.js'
import { MONTHS, distribute, sum, parseHours } from '../utils/calc.js'
import { fmt } from '../utils/format.js'
import { groupMatches } from '../utils/wishes.js'
import { needsText, orderedNeeds, rankPeople, summary } from '../utils/match.js'
import Modal from './Modal.vue'
import NeedBoxes from './NeedBoxes.vue'
import OccCell from './OccCell.vue'
import ReasonChips from './ReasonChips.vue'

const props = defineProps({
  assignmentId: { type: Number, default: null },
  resourceId: { type: Number, default: null },
})
const emit = defineEmits(['close', 'done'])

const resourceId = ref(props.resourceId)
const assignmentId = ref(props.assignmentId)
const resource = computed(() => index.value?.resources.get(resourceId.value))
const assignment = computed(() => index.value?.assignments.get(assignmentId.value))
const existing = computed(() =>
  store.planning?.allocations.find((a) => a.resourceId === resourceId.value && a.assignmentId === assignmentId.value),
)

// Önskemål i planeringen (v1.22): önskemålen från kompetensplanerna som matchar uppdragets applikationer, teknik och
// namn. Bara för planerare och admin. Utan behörighet eller planer blir listan tom.
const wishes = ref(null)
watch(
  assignmentId,
  async (id) => {
    wishes.value = null
    if (!id || !canEdit.value) return
    try {
      const dto = await api.get(`/api/people/wishes?assignment=${id}`)
      if (assignmentId.value === id) wishes.value = dto
    } catch {
      wishes.value = null
    }
  },
  { immediate: true },
)
const wishesFor = (rid) => wishes.value?.people.find((p) => p.resourceId === rid) ?? null

// Kompetensbehov (v1.37): behoven, vem som har dem, Jobbat med appen, fokus och önskemål per person.
const matches = ref(null)
watch(
  [assignmentId, () => store.planningYear ?? store.year],
  async ([id, y]) => {
    matches.value = null
    if (!id) return
    try {
      const dto = await api.get(`/api/assignments/${id}/matches?year=${y}`)
      if (assignmentId.value === id) matches.value = dto
    } catch {
      matches.value = null
    }
  },
  { immediate: true },
)
const needs = computed(() => matches.value?.needs ?? assignment.value?.skills ?? [])
const hasMust = computed(() => needs.value.some((n) => n.required))
const matchFor = (rid) => matches.value?.people.find((p) => p.resourceId === rid) ?? null

const sortBy = ref(null) // null = förval: Bäst matchning med behov, annars Mest ledig tid
const sortMode = computed(() => sortBy.value ?? (needs.value.length ? 'match' : 'free'))
const onlyMust = ref(true)
const showRest = ref(false)
const q = ref('')
const range = computed(() => {
  const a = Math.min(from.value, to.value)
  const b = Math.max(from.value, to.value)
  return { a, b, label: a === b ? MONTHS[a] : `${MONTHS[a]}–${MONTHS[b]}` }
})

const resources = computed(() => {
  const { a, b } = range.value
  const list = (store.planning?.resources ?? [])
    .filter((r) => r.isActive)
    .map((r) => {
      const used = resourceAllocated(r.id)
      let free = 0
      for (let m = a; m <= b; m++) free += r.capacity[m] - used[m]
      const m = matchFor(r.id)
      return { ...r, resourceId: r.id, free, skillIds: m?.skillIds ?? [], focus: m?.focus ?? [], experience: m?.experience ?? null, wishes: m?.wishes ?? wishesFor(r.id)?.matches ?? [], teamName: m?.teamName }
    })
  return rankPeople(list, needs.value, { sort: sortMode.value })
})
const filtered = computed(() => {
  const t = q.value.trim().toLowerCase()
  return t ? resources.value.filter((r) => [r.name, r.role, r.teamName].some((x) => x?.toLowerCase().includes(t))) : resources.value
})
// Filtret gäller bara när någon har alla Måste. Annars visas alla, så att listan aldrig blir tom.
const anyAllMust = computed(() => resources.value.some((r) => r.match.hasAllMust))
const visible = computed(() =>
  hasMust.value && anyAllMust.value && onlyMust.value && !showRest.value
    ? filtered.value.filter((r) => r.match.hasAllMust || r.id === resourceId.value)
    : filtered.value,
)
const hiddenCount = computed(() => filtered.value.length - visible.value.length)
const selectedPerson = computed(() => resources.value.find((r) => r.id === resourceId.value) ?? null)
const selectedSummary = computed(() => (selectedPerson.value && needs.value.length ? summary(selectedPerson.value, needs.value) : ''))
const freeClass = (h) => (h <= 0 ? 'over' : h < 40 ? 'near' : 'ok')
const selectedWishes = computed(() => {
  const p = wishesFor(resourceId.value)
  return p ? { person: p, groups: groupMatches(p.matches) } : null
})
// Uppdragen i bokstavsordning, så att det går att hitta rätt i listan (förslag #19).
const assignments = computed(() =>
  (store.planning?.assignments ?? [])
    .filter((a) => a.status !== 'Klar')
    .sort((a, b) => a.name.localeCompare(b.name, 'sv')),
)

const year = computed(() => store.planningYear ?? store.year)
const now = new Date()
const defaultFrom = () => {
  const a = assignment.value
  let from = year.value === now.getFullYear() ? now.getMonth() : year.value > now.getFullYear() ? 0 : 0
  if (a?.startDate) {
    const d = new Date(a.startDate)
    if (d.getFullYear() === year.value) from = Math.max(from, d.getMonth())
  }
  return from
}
const defaultTo = () => {
  const a = assignment.value
  if (a?.endDate) {
    const d = new Date(a.endDate)
    if (d.getFullYear() === year.value) return d.getMonth()
  }
  return 11
}

const mode = ref('free')
const from = ref(defaultFrom())
const to = ref(defaultTo())
const remaining = computed(() => (assignment.value ? assignment.value.estimatedHours - assignmentAllocatedTotal(assignment.value) : 0))
const hours = ref(new Array(12).fill(0))

const capacity = computed(() => resource.value?.capacity ?? new Array(12).fill(0))
const allocated = computed(() => (resource.value ? resourceAllocated(resource.value.id) : new Array(12).fill(0)))
const freeByMonth = computed(() => capacity.value.map((c, m) => Math.max(0, c - allocated.value[m])))
const freeInRange = computed(() => {
  let s = 0
  for (let m = Math.min(from.value, to.value); m <= Math.max(from.value, to.value); m++) s += freeByMonth.value[m]
  return s
})
// Standard: fyll resursens lediga tid i perioden, men aldrig mer än det som är kvar på uppdraget.
const suggestedTotal = () => {
  const kvar = Math.max(0, remaining.value)
  return resource.value && freeInRange.value > 0 ? Math.min(kvar, freeInRange.value) : kvar
}
const total = ref(suggestedTotal())

function recalc() {
  const months = []
  for (let m = Math.min(from.value, to.value); m <= Math.max(from.value, to.value); m++) months.push(m)
  if (mode.value === 'none') hours.value = new Array(12).fill(0)
  else if (mode.value === 'even') hours.value = distribute(total.value, months)
  else if (mode.value === 'capacity') hours.value = distribute(total.value, months, capacity.value)
  else hours.value = distribute(total.value, months, freeByMonth.value)
}
watch([mode, from, to, total, resourceId, assignmentId], recalc, { immediate: true })
watch(assignmentId, () => {
  from.value = defaultFrom()
  to.value = defaultTo()
  total.value = suggestedTotal()
})
watch(resourceId, () => (total.value = suggestedTotal()))

const totalPreview = computed(() => sum(hours.value))
const remainingAfter = computed(() => remaining.value - totalPreview.value)
// Utan vald resurs finns ingen kapacitet att jämföra mot – räkna då inga månader som överbelagda.
const overMonths = computed(() =>
  resource.value ? hours.value.filter((h, m) => h > 0 && allocated.value[m] + h > capacity.value[m]).length : 0,
)

function setHour(m, e) {
  const v = parseHours(e.target.value)
  if (Number.isNaN(v)) return
  const next = [...hours.value]
  next[m] = v
  hours.value = next
}

const busy = ref(false)
async function submit() {
  if (!resource.value || !assignment.value) return toast('Välj resurs och uppdrag.', { type: 'error' })
  busy.value = true
  try {
    await createAllocation(resource.value.id, assignment.value.id, hours.value)
    toast(
      `${assignment.value.name} tilldelades ${resource.value.name}${totalPreview.value ? ` (${fmt(totalPreview.value)} h)` : ''}.`,
      { type: 'success' },
    )
    emit('done', { resourceId: resource.value.id, assignmentId: assignment.value.id })
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal
    title="Tilldela uppdrag"
    :subtitle="resource && assignment ? `${assignment.name} → ${resource.name} · ${year}` : `Planeringsår ${year}`"
    width="760px"
    @close="emit('close')"
  >
    <div class="stack">
      <div v-if="!props.assignmentId" class="form-grid pickers">
        <label v-if="!props.assignmentId" class="field">
          <span>Uppdrag</span>
          <select v-model="assignmentId" class="input">
            <option :value="null" disabled>Välj uppdrag…</option>
            <option v-for="a in assignments" :key="a.id" :value="a.id">{{ a.name }}</option>
          </select>
        </label>
      </div>

      <div v-if="!props.resourceId" class="picker">
        <div v-if="needs.length" class="needs small">
          <span class="muted">Behov:</span>
          <span v-for="n in orderedNeeds(needs)" :key="n.skillId" class="need" :class="{ must: n.required }">{{ n.name }}</span>
        </div>
        <div class="pick-tools">
          <input v-model="q" class="input" type="search" placeholder="Sök resurs, roll eller team" aria-label="Sök resurs" />
          <div class="segmented" role="group" aria-label="Sortera resurserna">
            <button type="button" :aria-pressed="sortMode === 'match'" :disabled="!needs.length" @click="sortBy = 'match'">Bäst matchning</button>
            <button type="button" :aria-pressed="sortMode === 'free'" @click="sortBy = 'free'">Mest ledig tid</button>
            <button type="button" :aria-pressed="sortMode === 'name'" @click="sortBy = 'name'">Namn</button>
          </div>
        </div>
        <label v-if="hasMust && anyAllMust" class="check small">
          <input v-model="onlyMust" type="checkbox" @change="showRest = false" />
          Bara de som har alla Måste
        </label>
        <p v-else-if="hasMust" class="faint small">Ingen har alla Måste. Alla visas, med flest behov först.</p>
        <div class="pick-wrap">
          <table class="table pick" aria-label="Resurser">
            <thead>
              <tr>
                <th class="sel-col" />
                <th>Resurs</th>
                <th v-if="needs.length">Matchning</th>
                <th class="num">Ledigt {{ range.label }}</th>
                <th>Varför</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="r in visible" :key="r.id" :class="{ chosen: r.id === resourceId }" @click="resourceId = r.id">
                <td class="sel-col">
                  <input type="radio" name="alloc-resource" :value="r.id" :checked="r.id === resourceId" :aria-label="r.name" @change="resourceId = r.id" />
                </td>
                <td>
                  <strong>{{ r.name }}</strong>
                  <span class="faint xs block">{{ [r.role, r.teamName].filter(Boolean).join(' · ') }}</span>
                </td>
                <td v-if="needs.length"><NeedBoxes :person="r" :needs="needs" /></td>
                <td class="num"><span class="free" :class="freeClass(r.free)">{{ fmt(r.free) }} h</span></td>
                <td><ReasonChips :person="r" :needs="needs" :with-skills="false" /></td>
              </tr>
              <tr v-if="hiddenCount" class="rest">
                <td :colspan="needs.length ? 5 : 4" class="faint small">
                  {{ hiddenCount }} till har inte alla Måste ·
                  <button type="button" class="link-btn" @click="showRest = true">visa</button>
                </td>
              </tr>
              <tr v-if="!visible.length && !hiddenCount">
                <td :colspan="needs.length ? 5 : 4" class="muted small">Ingen resurs matchar sökningen.</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
      <p v-if="selectedSummary" class="note"><strong>{{ selectedPerson.name }}</strong> · {{ selectedSummary }}</p>


      <div v-if="selectedWishes?.groups.length" class="wishes" aria-live="polite">
        <span class="muted small">Önskemål som matchar uppdraget · {{ selectedWishes.person.periodName }}</span>
        <ul>
          <li v-for="g in selectedWishes.groups" :key="g.kind" :class="`w-${g.kind}`">
            <strong>{{ g.label }}:</strong>
            <template v-for="(item, i) in g.items" :key="item.text">
              {{ i ? ', ' : ' ' }}{{ item.text }} <span class="muted">({{ item.on }})</span>
            </template>
          </li>
        </ul>
      </div>

      <div v-if="assignment" class="summary">
        <div>
          <span class="muted small">Estimat</span>
          <strong class="num">{{ fmt(assignment.estimatedHours) }} h</strong>
        </div>
        <div>
          <span class="muted small">Kvar att fördela</span>
          <strong class="num" :class="{ 'danger-text': remaining < 0 }">{{ fmt(remaining) }} h</strong>
        </div>
        <div>
          <span class="muted small">Efter tilldelning</span>
          <strong class="num" :class="remainingAfter < 0 ? 'danger-text' : remainingAfter === 0 ? 'success-text' : ''">
            {{ remainingAfter === 0 ? '✓ 0' : fmt(remainingAfter) }} h
          </strong>
        </div>
      </div>

      <p v-if="existing" class="note">
        {{ resource?.name }} har redan detta uppdrag – timmarna läggs till på befintlig rad.
      </p>

      <div class="controls">
        <div class="field">
          <span>Fördelning</span>
          <div class="segmented" role="group" aria-label="Fördelningssätt">
            <button type="button" :aria-pressed="mode === 'free'" @click="mode = 'free'">Efter ledig tid</button>
            <button type="button" :aria-pressed="mode === 'even'" @click="mode = 'even'">Jämnt</button>
            <button type="button" :aria-pressed="mode === 'capacity'" @click="mode = 'capacity'">Efter kapacitet</button>
            <button type="button" :aria-pressed="mode === 'none'" @click="mode = 'none'">Tom rad</button>
          </div>
        </div>
        <label v-if="mode !== 'none'" class="field total">
          <span>Timmar att fördela</span>
          <input v-model.number="total" class="input num" type="number" min="0" step="1" />
        </label>
        <label v-if="mode !== 'none'" class="field">
          <span>Från</span>
          <select v-model.number="from" class="input">
            <option v-for="(m, i) in MONTHS" :key="m" :value="i">{{ m }}</option>
          </select>
        </label>
        <label v-if="mode !== 'none'" class="field">
          <span>Till</span>
          <select v-model.number="to" class="input">
            <option v-for="(m, i) in MONTHS" :key="m" :value="i">{{ m }}</option>
          </select>
        </label>
      </div>

      <p v-if="mode !== 'none' && resource" class="quick small">
        <span class="muted">Snabbval:</span>
        <button type="button" class="chip" @click="total = freeInRange">Ledig tid i perioden ({{ fmt(freeInRange) }} h)</button>
        <button type="button" class="chip" @click="total = Math.max(0, remaining)">Hela kvarvarande ({{ fmt(Math.max(0, remaining)) }} h)</button>
      </p>

      <div class="preview-wrap">
        <div class="preview">
          <div class="lbl" />
          <div v-for="m in MONTHS" :key="m" class="mh">{{ m }}</div>
          <div class="mh">Σ</div>

          <div class="lbl">Timmar</div>
          <input
            v-for="(h, i) in hours"
            :key="i"
            class="cell-input num"
            inputmode="numeric"
            :value="h || ''"
            :aria-label="`${MONTHS[i]} timmar`"
            @change="setHour(i, $event)"
          />
          <div class="sum num">{{ fmt(totalPreview) }}</div>

          <template v-if="resource">
            <div class="lbl">Beläggning</div>
            <OccCell
              v-for="(c, i) in capacity"
              :key="'o' + i"
              :allocated="allocated[i] + hours[i]"
              :capacity="c"
              :month="i"
              :label="resource.name"
              :thresholds="thresholds"
              mode="free"
            />
            <div class="sum num muted small">ledigt</div>
          </template>
        </div>
      </div>
      <p v-if="overMonths" class="warning-text small">
        ▲ {{ overMonths }} {{ overMonths === 1 ? 'månad blir' : 'månader blir' }} överbelagd för {{ resource?.name }}.
      </p>
    </div>

    <template #footer>
      <button class="btn" @click="emit('close')">Avbryt</button>
      <button class="btn primary" :disabled="busy || !resource || !assignment" @click="submit">
        Tilldela{{ totalPreview ? ` ${fmt(totalPreview)} h` : '' }}
      </button>
    </template>
  </Modal>
</template>

<style scoped>
.picker {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.needs {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
  align-items: center;
}
.need {
  border: 1px solid var(--border-strong);
  border-radius: var(--r-full);
  padding: 1px 8px;
}
.need.must {
  border-color: var(--accent);
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}
.pick-tools {
  display: flex;
  gap: var(--sp-2);
  flex-wrap: wrap;
  align-items: center;
}
.pick-tools .input {
  flex: 1;
  min-width: 180px;
}
.pick-wrap {
  max-height: 280px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.pick {
  width: 100%;
}
.pick thead th {
  position: sticky;
  top: 0;
  background: var(--surface);
  z-index: 1;
}
.pick tbody tr {
  cursor: pointer;
}
.pick tbody tr:hover {
  background: var(--surface-2);
}
.pick tr.chosen {
  background: var(--accent-soft);
}
.pick tr.rest {
  cursor: default;
}
.sel-col {
  width: 28px;
}
.block {
  display: block;
}
.free {
  display: inline-block;
  min-width: 56px;
  border-radius: 4px;
  padding: 1px 6px;
}
.free.ok {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.free.near {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.free.over {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.link-btn {
  border: 0;
  background: none;
  color: var(--accent);
  cursor: pointer;
  padding: 0;
  font: inherit;
}
.pickers {
  grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
}
.summary {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: var(--sp-3);
  padding: var(--sp-3);
  background: var(--surface-2);
  border-radius: var(--r-md);
}
.summary > div {
  display: flex;
  flex-direction: column;
}
.summary strong {
  font-size: var(--fs-xl);
  text-align: left;
}
.check {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 6px;
  font-weight: 400;
}
.wishes {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 8px 12px;
  border-radius: var(--r-md);
  border-left: 3px solid var(--accent);
  background: var(--surface-2);
  font-size: var(--fs-sm);
}
.wishes ul {
  margin: 0;
  padding: 0;
  list-style: none;
}
.wishes .w-VillInte strong,
.wishes .w-Mindre strong {
  color: var(--text-muted);
}
.quick {
  display: flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
}
.note {
  padding: 8px 12px;
  border-radius: var(--r-md);
  background: var(--accent-soft);
  font-size: var(--fs-sm);
}
.controls {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-3);
  align-items: flex-end;
}
.controls .field {
  flex: 0 0 auto;
}
.controls .total {
  width: 140px;
}
.controls select {
  width: 90px;
}
.preview-wrap {
  overflow-x: auto;
  margin: 0 -4px;
  padding: 0 4px 4px;
}
.preview {
  display: grid;
  grid-template-columns: 72px repeat(12, minmax(40px, 1fr)) 50px;
  gap: 3px;
  align-items: stretch;
  min-width: 640px;
}
.mh {
  font-size: var(--fs-xs);
  font-weight: 700;
  color: var(--text-muted);
  text-align: right;
  padding: 0 6px;
}
.lbl {
  font-size: var(--fs-sm);
  color: var(--text-muted);
  font-weight: 600;
  display: flex;
  align-items: center;
}
.cell-input {
  width: 100%;
  height: 32px;
  border: 1px solid var(--border);
  border-radius: var(--r-sm);
  background: var(--surface);
  color: var(--text);
  font: inherit;
  font-size: var(--fs-table);
  padding: 0 6px;
}
.cell-input:focus {
  outline: none;
  border-color: var(--accent);
  box-shadow: inset 0 0 0 1px var(--accent);
}
.sum {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  font-weight: 700;
}
@media (max-width: 767px) {
  .summary strong {
    font-size: var(--fs-lg);
  }
}
</style>
