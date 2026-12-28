<script setup>
// Frånvaro (v1.32): planerad frånvaro i vecko-, månads- och årsvy, för mig, mitt team eller alla team. Teammedlemmar
// planerar sin egen frånvaro, planerare och admin allas. Se docs/plan-franvaro.md.
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { canEdit, hasRole, isAdmin, loadAbsenceInbox, store, toast, toastError, usePref } from '../store.js'
import { MONTH_NAMES } from '../utils/calc.js'
import { addDays, iso, monday, parseIso, weekNumber } from '../utils/holidays.js'
import { absenceTitle, fmtDays, statusClass, statusLabel } from '../utils/absence.js'
import AbsenceCalendar from '../components/AbsenceCalendar.vue'
import AbsenceDialog from '../components/AbsenceDialog.vue'
import AbsenceInbox from '../components/AbsenceInbox.vue'
import ReplanDialog from '../components/ReplanDialog.vue'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'

const route = useRoute()
const router = useRouter()
const mode = usePref('franvaro.visning', 'month', (v) => ['week', 'month', 'year'].includes(v))
const scopePref = usePref('franvaro.urval', 'team', (v) => ['mine', 'team', 'all'].includes(v))
const anchor = ref(iso(new Date()))
const absences = ref([])
const error = ref(null)
const dialog = ref(null) // { absence } eller { resourceId, start, end }
const replan = ref(null)

const me = computed(() => store.planning?.resources.find((r) => r.id === store.me?.resourceId) ?? null)
const myTeams = computed(() => {
  const ids = new Set()
  if (me.value?.teamId) ids.add(me.value.teamId)
  for (const t of store.planning?.teams ?? []) if (t.leadUserId === store.me?.id) ids.add(t.id)
  return ids
})
const scopes = computed(() =>
  [
    me.value && { key: 'mine', label: 'Mina' },
    myTeams.value.size && { key: 'team', label: 'Mitt team' },
    { key: 'all', label: 'Alla team' },
  ].filter(Boolean),
)
const scope = computed(() => (scopes.value.some((s) => s.key === scopePref.value) ? scopePref.value : scopes.value.at(-1).key))

const range = computed(() => {
  const a = anchor.value
  if (mode.value === 'week') {
    const from = monday(a)
    return { from, to: addDays(from, 6), label: `Vecka ${weekNumber(from)} · ${Number(from.slice(8))}–${Number(addDays(from, 6).slice(8))} ${MONTH_NAMES[Number(addDays(from, 6).slice(5, 7)) - 1].toLowerCase()} ${from.slice(0, 4)}` }
  }
  if (mode.value === 'year') return { from: `${a.slice(0, 4)}-01-01`, to: `${a.slice(0, 4)}-12-31`, label: a.slice(0, 4) }
  const from = `${a.slice(0, 7)}-01`
  const d = parseIso(from)
  d.setMonth(d.getMonth() + 1, 0)
  return { from, to: iso(d), label: `${MONTH_NAMES[d.getMonth()]} ${d.getFullYear()}` }
})

function step(n) {
  const d = parseIso(anchor.value)
  if (mode.value === 'week') d.setDate(d.getDate() + 7 * n)
  else if (mode.value === 'year') d.setFullYear(d.getFullYear() + n)
  else d.setMonth(d.getMonth() + n, 1)
  anchor.value = iso(d)
}

const resources = computed(() => {
  const all = (store.planning?.resources ?? []).filter((r) => r.isActive)
  if (scope.value === 'mine') return all.filter((r) => r.id === store.me?.resourceId)
  if (scope.value === 'team') return all.filter((r) => myTeams.value.has(r.teamId))
  return all
})
const shown = computed(() => {
  const ids = new Set(resources.value.map((r) => r.id))
  return absences.value.filter((a) => ids.has(a.resourceId))
})

async function load() {
  try {
    absences.value = await api.get(`/api/absences?from=${range.value.from}&to=${range.value.to}`)
    error.value = null
  } catch (e) {
    error.value = e
  }
}
watch(() => [range.value.from, range.value.to], load, { immediate: true })

const canCreate = (r) => canEdit.value || r.id === store.me?.resourceId
// Funktionschefen lägger in frånvaro åt sina medarbetare (v1.44).
const isManager = computed(() => hasRole('Funktionschef'))
const canPlan = computed(() => canEdit.value || !!store.me?.resourceId || isManager.value)

function openNew(resourceId = store.me?.resourceId ?? null, start = '') {
  dialog.value = { resourceId, start: start || iso(new Date()), end: start || iso(new Date()) }
}
// /franvaro?datum=2027-01-14 visar veckan med dagen (från Visa frånvaro i kalendern, v1.44.3). Med &vy=month
// visas månaden i stället, så att Frånvaro öppnas i samma vy som kalendern (v1.44.4).
watch(
  () => route.query.datum,
  (v) => {
    if (!v || !/^\d{4}-\d{2}-\d{2}$/.test(String(v))) return
    anchor.value = String(v)
    mode.value = route.query.vy === 'month' ? 'month' : 'week'
    router.replace({ query: { ...route.query, datum: undefined, vy: undefined } })
  },
  { immediate: true },
)
// /franvaro?ny=1 öppnar dialogen (från användarmenyn).
watch(
  () => route.query.ny,
  (v) => {
    if (!v) return
    openNew()
    router.replace({ query: { ...route.query, ny: undefined } })
  },
  { immediate: true },
)
function saved() {
  load()
  loadAbsenceInbox()
}

// Årsvyn: varje frånvaro som en stapel med läge och bredd i procent av året.
const yearDays = computed(() => (Number(range.value.from.slice(0, 4)) % 4 === 0 ? 366 : 365))
function pos(a) {
  const start = parseIso(range.value.from)
  const s = Math.max(0, (parseIso(a.startDate) - start) / 86400000)
  const e = Math.min(yearDays.value, (parseIso(a.endDate) - start) / 86400000 + 1)
  return { left: `${(s / yearDays.value) * 100}%`, width: `${Math.max(0.4, ((e - s) / yearDays.value) * 100)}%` }
}
const yearRows = computed(() =>
  [...resources.value]
    .sort((a, b) => (a.teamId ?? 0) - (b.teamId ?? 0) || a.name.localeCompare(b.name, 'sv'))
    .map((r) => ({ r, list: shown.value.filter((a) => a.resourceId === r.id) })),
)

const mine = computed(() => store.absenceInbox?.mine ?? [])

// Admin: gränsen för godkännande.
const settingsOpen = ref(false)
const approvalDays = ref(3)
async function openSettings() {
  try {
    approvalDays.value = (await api.get('/api/absences/settings')).approvalDays
    settingsOpen.value = true
  } catch (e) {
    toastError(e)
  }
}
async function saveSettings() {
  try {
    await api.put('/api/absences/settings', { approvalDays: Number(approvalDays.value) })
    toast('Gränsen är sparad.', { type: 'success' })
    settingsOpen.value = false
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="page">
    <header class="page-head">
      <div>
        <h1>Frånvaro</h1>
        <p class="sub">Planerad semester och annan frånvaro. Godkänd frånvaro drar ner kapaciteten på Planering.</p>
      </div>
      <span class="spacer" />
      <RouterLink v-if="isManager" to="/franvaro/regler" class="btn ghost"><Icon name="settings" :size="16" /> Mina godkännanderegler</RouterLink>
      <button v-if="isAdmin" class="btn ghost" @click="openSettings"><Icon name="settings" :size="16" /> Inställningar</button>
      <button v-if="canPlan" class="btn primary" @click="openNew()"><Icon name="plus" :size="16" /> Planera frånvaro</button>
    </header>

    <AbsenceInbox />

    <div class="toolbar">
      <div class="segmented" role="group" aria-label="Visa">
        <button :aria-pressed="mode === 'week'" @click="mode = 'week'">Vecka</button>
        <button :aria-pressed="mode === 'month'" @click="mode = 'month'">Månad</button>
        <button :aria-pressed="mode === 'year'" @click="mode = 'year'">År</button>
      </div>
      <button class="btn ghost icon sm" aria-label="Föregående" @click="step(-1)"><Icon name="chevron-left" :size="16" /></button>
      <strong class="range">{{ range.label }}</strong>
      <button class="btn ghost icon sm" aria-label="Nästa" @click="step(1)"><Icon name="chevron-right" :size="16" /></button>
      <button class="btn ghost sm" @click="anchor = iso(new Date())">I dag</button>
      <span class="spacer" />
      <div class="segmented" role="group" aria-label="Vilka">
        <button v-for="s in scopes" :key="s.key" :aria-pressed="scope === s.key" @click="scopePref = s.key">{{ s.label }}</button>
      </div>
    </div>

    <div v-if="error" class="card empty"><p>{{ error.message }}</p></div>
    <section v-else class="card cal-card">
      <AbsenceCalendar
        v-if="mode !== 'year'"
        :from="range.from"
        :to="range.to"
        :resources="resources"
        :teams="store.planning?.teams ?? []"
        :absences="shown"
        :min-present="3"
        :can-create="canCreate"
        @open="(a) => (dialog = { absence: a })"
        @create="(x) => openNew(x.resourceId, x.day)"
      />
      <div v-else class="yr">
        <div class="yr-row head">
          <span class="nm" />
          <div class="months">
            <span v-for="m in MONTH_NAMES" :key="m">{{ m.slice(0, 3).toUpperCase() }}</span>
          </div>
        </div>
        <div v-for="row in yearRows" :key="row.r.id" class="yr-row">
          <RouterLink class="nm" :to="`/person/${row.r.slug}`">{{ row.r.name }}</RouterLink>
          <div class="track-wrap">
            <div class="months track"><span v-for="m in 12" :key="m" class="mline" /></div>
            <div class="bars">
              <button
                v-for="a in row.list"
                :key="a.id"
                type="button"
                class="ybar"
                :class="a.status === 'Vantar' ? 'wait' : 'ok'"
                :style="pos(a)"
                :title="`${absenceTitle(a)} ${a.period} · ${statusLabel(a)}`"
                :aria-label="`${row.r.name}: ${absenceTitle(a)} ${a.period}`"
                @click="dialog = { absence: a }"
              />
            </div>
          </div>
        </div>
      </div>
      <div class="legend small muted">
        <span><i class="lg ok" /> Godkänd</span>
        <span><i class="lg wait" /> Väntar på godkännande</span>
        <span v-if="mode !== 'year'"><i class="lg hol" /> Helgdag eller klämdag</span>
        <span v-if="mode !== 'year'"><i class="lg short" /> Förkortad arbetsdag</span>
        <span v-if="mode !== 'year'"><i class="lg red" /> Färre än 3 på plats</span>
        <span class="spacer" />
        <span>Kollegor ser bara Ledig, inte typen.</span>
      </div>
    </section>

    <section v-if="mine.length" class="card">
      <header class="card-head"><h2>Min frånvaro framåt</h2></header>
      <ul class="list">
        <li v-for="a in mine" :key="a.id">
          <button type="button" class="row-btn" @click="dialog = { absence: a }">
            <span class="name">{{ absenceTitle(a) }}</span>
            <span class="muted">{{ a.period }} · {{ fmtDays(a.workdays) }}</span>
            <span class="spacer" />
            <span v-if="a.checks?.some((c) => !c.done)" class="badge abs-wait">{{ a.checks.filter((c) => !c.done).length }} uppdrag inte avstämda</span>
            <span class="badge" :class="statusClass(a)">{{ statusLabel(a) }}</span>
          </button>
        </li>
      </ul>
    </section>

    <AbsenceDialog
      v-if="dialog"
      :absence="dialog.absence ?? null"
      :resource-id="dialog.resourceId ?? null"
      :start="dialog.start ?? ''"
      :end="dialog.end ?? ''"
      @close="dialog = null"
      @saved="saved"
      @replan="(a) => ((dialog = null), (replan = a))"
    />
    <ReplanDialog v-if="replan" :absence="replan" @close="replan = null" @saved="saved" />

    <Modal v-if="settingsOpen" title="Frånvaro – inställningar" width="440px" @close="settingsOpen = false">
      <label class="field">
        <span>Kräver godkännande när frånvaron är längre än (arbetsdagar)</span>
        <input v-model.number="approvalDays" class="input num" type="number" min="0" max="60" />
        <small class="muted">Kortare frånvaro godkänns direkt, och teamledaren och chefen får en notis. 0 betyder att all frånvaro godkänns.</small>
      </label>
      <template #footer>
        <button class="btn" @click="settingsOpen = false">Avbryt</button>
        <button class="btn primary" @click="saveSettings">Spara</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.page {
  display: flex;
  flex-direction: column;
  gap: var(--sp-4);
}
.page-head {
  margin-bottom: 0;
}
.toolbar {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.range {
  min-width: 150px;
  text-align: center;
}
.cal-card {
  padding: var(--sp-2) var(--sp-3) var(--sp-3);
}
.legend {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-4);
  margin-top: var(--sp-3);
  align-items: center;
}
.legend span {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}
.lg {
  display: inline-block;
  width: 22px;
  height: 12px;
  border-radius: 3px;
}
.lg.ok {
  background: var(--abs);
}
.lg.wait {
  background: repeating-linear-gradient(135deg, var(--abs-soft) 0 4px, var(--abs-stripe) 4px 8px);
  box-shadow: inset 0 0 0 1px var(--abs);
}
.lg.hol {
  background: var(--holiday-bg);
}
.lg.short {
  box-shadow: inset 0 -3px 0 var(--warning);
  background: var(--surface-2);
}
.lg.red {
  background: var(--occ-over-bg);
}
.yr {
  display: flex;
  flex-direction: column;
}
.yr-row {
  display: grid;
  grid-template-columns: 170px 1fr;
  align-items: center;
  min-height: 32px;
  border-bottom: 1px solid var(--border);
}
.yr-row.head {
  color: var(--text-muted);
  font-size: var(--fs-xs);
  font-weight: 600;
}
.nm {
  padding-left: var(--sp-2);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  color: var(--text);
  text-decoration: none;
  font-size: var(--fs-table);
}
.months {
  display: grid;
  grid-template-columns: repeat(12, 1fr);
  text-align: center;
  position: relative;
  height: 100%;
}
.track {
  height: 32px;
}
.mline {
  border-left: 1px solid var(--border);
}
.track-wrap {
  position: relative;
}
.bars {
  position: absolute;
  inset: 0;
}
.ybar {
  position: absolute;
  top: 7px;
  height: 18px;
  border: 0;
  padding: 0;
  border-radius: 3px;
  background: var(--abs);
  cursor: pointer;
}
.ybar.wait {
  background: repeating-linear-gradient(135deg, var(--abs-soft) 0 4px, var(--abs-stripe) 4px 8px);
  box-shadow: inset 0 0 0 1px var(--abs);
}
.ybar:focus-visible {
  outline: 2px solid var(--focus);
}
.list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.list li + li {
  border-top: 1px solid var(--border);
}
.row-btn {
  display: flex;
  width: 100%;
  align-items: center;
  gap: var(--sp-3);
  padding: var(--sp-3) var(--sp-4);
  border: 0;
  background: transparent;
  font: inherit;
  color: inherit;
  text-align: left;
  cursor: pointer;
}
.row-btn:hover {
  background: var(--surface-2);
}
.row-btn .name {
  font-weight: 600;
}
</style>
