<script setup>
// En resurs i planeringsgriden: beläggningsrad + (expanderat) uppdragsrader med redigerbara timceller.
import { computed, onBeforeUnmount, ref } from 'vue'
import {
  store,
  index,
  thresholds,
  setCell,
  batch,
  undoAction,
  resourceAllocated,
  assignmentRemaining,
  allocationLabel,
  toast,
} from '../store.js'
import { MONTHS, MONTH_NAMES, sum, parseHours, parseClipboard, fillRight, initials } from '../utils/calc.js'
import { fmt } from '../utils/format.js'
import { monthEmploymentNote, monthPercents, periodText } from '../utils/employment.js'
import { move, caretAtStart, caretAtEnd, pasteTargets } from '../utils/gridNav.js'
import { vDropTarget } from '../utils/dnd.js'
import { absenceRow, absenceCellText, absenceDetails } from '../utils/absenceRow.js'
import { averageWorkdays, plainWorkdaysInMonth, workdayFactor } from '../utils/holidays.js'
import { factorText } from '../utils/monthFactors.js'
import OccCell from './OccCell.vue'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

const props = defineProps({
  resource: { type: Object, required: true },
  open: { type: Boolean, default: false },
  mode: { type: String, default: 'hours' },
  editable: { type: Boolean, default: false },
  currentMonth: { type: Number, default: -1 },
  flashAllocId: { type: Number, default: null },
  activeAllocId: { type: Number, default: null },
})
const emit = defineEmits(['toggle', 'drop', 'add', 'absence', 'row-menu', 'focus-cell', 'undo', 'redo'])

const rows = computed(() => {
  const list = index.value?.allocByResource.get(props.resource.id) ?? []
  return [...list].sort((a, b) => {
    const pa = index.value.assignments.get(a.assignmentId)?.priority ?? 0
    const pb = index.value.assignments.get(b.assignmentId)?.priority ?? 0
    return pa - pb
  })
})
const allocated = computed(() => resourceAllocated(props.resource.id))
const capacity = computed(() => props.resource.capacity)
const yearAllocated = computed(() => sum(allocated.value))
const yearCapacity = computed(() => sum(capacity.value))
const team = computed(() => (props.resource.teamId ? index.value?.teams.get(props.resource.teamId) : null))
const absenceBy = computed(() => new Map(props.resource.absences.map((a) => [a.month - 1, a])))
// Planerad frånvaro per månad (v1.32), bara för inloggade.
const plannedBy = computed(() => new Map((props.resource.plannedAbsences ?? []).map((a) => [a.month - 1, a])))

// Frånvaroraden (v1.46): godkänd frånvaro som en låst rad under uppdragen. Bara upplysning, kapaciteten är redan
// nedräknad, så raden räknas inte in i beläggningen.
const absRow = computed(() => absenceRow(props.resource.plannedAbsences))
const absHours = (m) => (absenceBy.value.has(m) ? 0 : absRow.value.months[m]?.deducted ?? 0)
const absPop = ref(null) // { m, left, top | bottom }
const absInfo = computed(() =>
  absPop.value
    ? absenceDetails(absRow.value.months[absPop.value.m], capacity.value[absPop.value.m], allocated.value[absPop.value.m], absenceBy.value.has(absPop.value.m))
    : null,
)
function absLabel(m) {
  const p = absRow.value.months[m]
  if (!p) return ''
  const parts = [`${absRow.value.label} ${MONTH_NAMES[m]}`]
  if (p.days) parts.push(`${p.hours ?? 0} timmar avräknade`)
  if (p.pendingDays) parts.push(`${p.pendingHours ?? 0} timmar väntar på godkännande`)
  return parts.join(', ')
}
function closeAbsPop() {
  absPop.value = null
  document.removeEventListener('pointerdown', onOutside, true)
  document.removeEventListener('keydown', onEsc, true)
  window.removeEventListener('scroll', closeAbsPop, true)
}
function onOutside(e) {
  if (!e.target.closest?.('.abs-pop, .abs-cell')) closeAbsPop()
}
function onEsc(e) {
  if (e.key === 'Escape') closeAbsPop()
}
function openAbsPop(m, e) {
  if (absPop.value?.m === m) return closeAbsPop()
  const r = e.currentTarget.getBoundingClientRect()
  const width = 320
  const left = Math.max(8, Math.min(window.innerWidth - width - 8, r.left + r.width / 2 - width / 2))
  // Under cellen om det får plats, annars ovanför (t.ex. långt ner på en mobil).
  const below = window.innerHeight - r.bottom > 360 || r.top < window.innerHeight - r.bottom
  absPop.value = below ? { m, left, top: r.bottom + 6 } : { m, left, bottom: window.innerHeight - r.top + 6 }
  document.addEventListener('pointerdown', onOutside, true)
  document.addEventListener('keydown', onEsc, true)
  window.addEventListener('scroll', closeAbsPop, true)
}
onBeforeUnmount(closeAbsPop)
const monthTitle = (m) => MONTH_NAMES[m].charAt(0).toUpperCase() + MONTH_NAMES[m].slice(1)

// Sysselsättning i perioder (v1.15): graden per månad det år som visas.
const planYear = computed(() => store.planningYear ?? store.year)
const periods = computed(() => props.resource.employmentPeriods ?? [])
const percents = computed(() => monthPercents(props.resource.employmentPercent, periods.value, planYear.value))
const empLabel = computed(() => {
  const min = Math.min(...percents.value)
  const max = Math.max(...percents.value)
  return min === max ? (min < 100 ? `${min} %` : '') : `${min}–${max} %`
})
const empTitle = computed(() =>
  [`Ordinarie sysselsättning ${props.resource.employmentPercent} %`, ...periods.value.map((p) => periodText(p) + (p.note ? ` (${p.note})` : ''))].join('\n'),
)
// Annan grad än den ordinarie i månaden m (0–11): text för verktygstipset, annars null (v1.27).
const empNotes = computed(() =>
  Array.from({ length: 12 }, (_, m) =>
    monthEmploymentNote(props.resource.employmentPercent, periods.value, planYear.value, m + 1, MONTH_NAMES[m]),
  ),
)
const empDiff = (m) => !!empNotes.value[m]
// Avvikande arbetsdagar per månad (0–11) från Planering (v1.35).
const wdBy = computed(() => new Map((store.planning?.workdayMonths ?? []).map((x) => [x.month - 1, x])))
function capTitle(m, c) {
  const parts = []
  const a = absenceBy.value.get(m)
  if (a) parts.push(`${a.reason || 'Avvikande kapacitet'}: ${c} h`)
  if (empDiff(m)) parts.push(empNotes.value[m])
  // Arbetsdagar automatiskt (v1.47): hur månadens arbetsdagar och semesterfaktorn påverkar.
  const s = store.planning?.settings
  if (s?.autoWorkdays && !a) {
    const y = planYear.value
    parts.push(
      `${plainWorkdaysInMonth(y, m + 1)} arbetsdagar i ${MONTH_NAMES[m]} (snittet ${factorText(averageWorkdays(y))}): × ${factorText(workdayFactor(y, m + 1))}` +
        `\nSemester och ledighet: × ${factorText(s.monthFactors?.[m] ?? 1)}`,
    )
  }
  // Avvikande arbetsdagar (v1.35): klämdagar och förkortade dagar, med signalen om månadsfaktorn också drar ner.
  const wd = wdBy.value.get(m)
  if (wd && !a) parts.push(wd.text)
  if (absHours(m)) parts.push(`Efter frånvaro: ${c + absHours(m)} − ${absHours(m)} = ${c} h`)
  if (!parts.length) return props.editable ? 'Klicka för att ange frånvaro/avvikande kapacitet' : ''
  return parts.join('\n')
}
const regionId = computed(() => `res-${props.resource.id}-rows`)

const asg = (a) => index.value?.assignments.get(a.assignmentId)
const obj = (a) => {
  const x = asg(a)
  return x?.objectId ? index.value.objects.get(x.objectId) : null
}
const kvar = (a) => {
  const x = asg(a)
  return x ? assignmentRemaining(x) : 0
}
const kvarClass = (v) => (v < 0 ? 'neg' : v === 0 ? 'zero' : 'pos')

// ---------- Cellredigering ----------
function container(el) {
  return el.closest('.grid')
}

function commit(a, m, input) {
  const v = parseHours(input.value)
  if (Number.isNaN(v)) {
    input.classList.add('invalid')
    toast('Ange ett heltal mellan 0 och 744.', { type: 'error', timeout: 3000 })
    input.value = a.hours[m] || ''
    setTimeout(() => input.classList.remove('invalid'), 1500)
    return
  }
  setCell(a, m, v)
  input.value = v || ''
}

function onFocus(a, m, e) {
  e.target.select()
  store.focus = { allocationId: a.id, month: m }
  emit('focus-cell', { allocation: a, month: m })
}
function onBlur(a, m, e) {
  commit(a, m, e.target)
  store.focus = null
}

function onKey(a, m, e) {
  const input = e.target
  const c = container(input)
  const go = (dr, dc) => {
    commit(a, m, input)
    move(c, input, dr, dc)
  }
  if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) {
    e.preventDefault()
    fillRow(a, m, input)
    return
  }
  // Ctrl+Z / Ctrl+Y (Ctrl+Skift+Z): medan du skriver i cellen gäller webbläsarens egen ångra
  // (eller Esc). När cellen är oförändrad ångras/görs om senaste steget i planeringen.
  const k = e.key.toLowerCase()
  if ((e.ctrlKey || e.metaKey) && !e.altKey && (k === 'z' || k === 'y')) {
    if (String(a.hours[m] || '') !== input.value) return
    e.preventDefault()
    e.stopPropagation()
    emit(k === 'y' || e.shiftKey ? 'redo' : 'undo')
    return
  }
  switch (e.key) {
    case 'Enter':
      e.preventDefault()
      go(e.shiftKey ? -1 : 1, 0)
      break
    case 'ArrowDown':
      e.preventDefault()
      go(1, 0)
      break
    case 'ArrowUp':
      e.preventDefault()
      go(-1, 0)
      break
    case 'ArrowLeft':
      if (caretAtStart(input) || input.selectionEnd - input.selectionStart === input.value.length) {
        e.preventDefault()
        go(0, -1)
      }
      break
    case 'ArrowRight':
      if (caretAtEnd(input) || input.selectionEnd - input.selectionStart === input.value.length) {
        e.preventDefault()
        go(0, 1)
      }
      break
    case 'Escape':
      // Ångra pågående inmatning: tillbaka till cellens sparade värde.
      input.value = a.hours[m] || ''
      input.select()
      break
  }
}

// Cellens värde och fyllningen blir ett enda ångra-steg.
function fillRow(a, m, input) {
  const step = batch(
    () => `Fyll höger ${MONTHS[m]} → DEC med ${a.hours[m] || 0} h (${allocationLabel(a)})`,
    () => {
      commit(a, m, input)
      fillRight(a.hours, m).forEach((h, i) => setCell(a, i, h))
    },
  )
  toast(`Fyllde ${MONTHS[m]} → DEC med ${a.hours[m] || 0} h.`, {
    timeout: 6000,
    action: undoAction(step),
  })
}

function onPaste(a, m, e) {
  const text = e.clipboardData?.getData('text/plain') ?? ''
  if (!/[\t\n]/.test(text.trim())) return // enstaka värde – låt webbläsaren hantera
  e.preventDefault()
  const matrix = parseClipboard(text)
  const targets = pasteTargets(container(e.target), e.target, matrix)
  const invalid = matrix.flat().filter((v) => Number.isNaN(v)).length
  const step = batch(`Inklistring av ${targets.length} celler`, () => {
    for (const t of targets) {
      const alloc = store.planning.allocations.find((x) => x.id === t.allocId)
      if (!alloc) continue
      setCell(alloc, t.col, t.value)
      if (t.el) {
        t.el.classList.remove('flash')
        void t.el.offsetWidth
        t.el.classList.add('flash')
      }
    }
  })
  toast(`Klistrade in ${targets.length} celler${invalid ? ` (${invalid} ogiltiga hoppades över)` : ''}.`, {
    type: invalid ? 'error' : 'success',
    timeout: 6000,
    action: undoAction(step),
  })
}

const cellLabel = (a, m) => `${props.resource.name}, ${asg(a)?.name ?? ''}, ${MONTH_NAMES[m]}, timmar`
</script>

<template>
  <div class="res" :class="{ open }">
    <div
      v-drop-target="{ disabled: !editable, onDrop: (id) => emit('drop', id) }"
      class="g-row res-row"
      :data-drop-label="`Släpp för att tilldela ${resource.name}`"
    >
      <div class="c-name">
        <button class="res-toggle" :aria-expanded="open" :aria-controls="regionId" @click="emit('toggle')">
          <Icon name="chevron-right" :size="16" class="chev" />
          <span class="avatar" :style="{ '--c': team?.color }">{{ initials(resource.name) }}</span>
          <span class="nm">
            <strong class="ellipsis">{{ resource.name }}</strong>
            <span class="sub ellipsis">
              {{ resource.role || 'Resurs' }}<template v-if="empLabel"> · <span :title="empTitle">{{ empLabel }}</span></template>
              · {{ rows.length }} {{ rows.length === 1 ? 'uppdrag' : 'uppdrag' }}
            </span>
          </span>
        </button>
        <RouterLink
          v-if="resource.slug"
          :to="`/person/${resource.slug}`"
          class="btn ghost icon sm page-link"
          :aria-label="`Personsida för ${resource.name}`"
          title="Öppna personsidan"
        >
          <Icon name="user" :size="14" />
        </RouterLink>
        <span v-if="resource.type === 'Konsult'" class="chip" title="Konsult">K</span>
        <span v-if="resource.type === 'Praktikant'" class="chip" title="Praktikant">P</span>
        <span v-if="!resource.isActive" class="chip" title="Inaktiv">Inaktiv</span>
      </div>
      <div v-for="(c, m) in capacity" :key="m" class="c-occ">
        <OccCell
          :allocated="allocated[m]"
          :capacity="c"
          :month="m"
          :label="resource.name"
          :mode="mode"
          :thresholds="thresholds"
          :absence="absenceBy.get(m)?.reason || ''"
          :employment="empNotes[m] || ''"
          :current="m === currentMonth"
          :planned="plannedBy.get(m) ?? null"
        />
      </div>
      <div class="c-year">
        <OccCell :allocated="yearAllocated" :capacity="yearCapacity" :label="`${resource.name}, helår`" :mode="mode" :thresholds="thresholds" />
      </div>
    </div>

    <Expander :id="regionId" :open="open" role="region" :aria-label="`Uppdrag för ${resource.name}`">
      <div
        v-for="a in rows"
        :key="a.id"
        class="g-row asg-row"
        :class="{ flash: a.id === flashAllocId, active: a.id === activeAllocId }"
        :data-alloc="a.id"
      >
        <div class="c-name">
          <span class="indent" />
          <div class="asg">
            <RouterLink class="asg-name ellipsis" :to="`/uppdrag/${a.assignmentId}`" :title="`Visa ${asg(a)?.name}`">
              {{ asg(a)?.name }}
            </RouterLink>
            <span class="asg-meta">
              <span v-if="obj(a)" class="chip dot ellipsis" :style="{ '--chip-color': obj(a).color }">{{ obj(a).name }}</span>
              <span
                class="chip kvar"
                :class="kvarClass(kvar(a))"
                :title="`Kvar att fördela på uppdraget (estimat ${fmt(asg(a)?.estimatedHours)} h)`"
              >
                {{ kvar(a) === 0 ? '✓' : kvar(a) > 0 ? `kvar ${fmt(kvar(a))}` : `+${fmt(-kvar(a))} över` }}
              </span>
              <span v-if="a.note" class="chip" :title="a.note">💬</span>
            </span>
          </div>
          <button
            v-if="editable"
            class="btn ghost icon sm row-menu"
            :aria-label="`Åtgärder för ${asg(a)?.name}`"
            @click="emit('row-menu', { allocation: a, anchor: $event.currentTarget })"
          >
            <Icon name="more" :size="16" />
          </button>
        </div>
        <div v-for="m in 12" :key="m" class="c-cell" :class="{ current: m - 1 === currentMonth }">
          <input
            v-if="editable"
            class="hc num"
            inputmode="numeric"
            autocomplete="off"
            :data-col="m - 1"
            :value="a.hours[m - 1] || ''"
            :aria-label="cellLabel(a, m - 1)"
            @focus="onFocus(a, m - 1, $event)"
            @blur="onBlur(a, m - 1, $event)"
            @keydown="onKey(a, m - 1, $event)"
            @paste="onPaste(a, m - 1, $event)"
          />
          <span v-else class="ro num">{{ a.hours[m - 1] || '' }}</span>
        </div>
        <div class="c-year num strong">{{ fmt(sum(a.hours)) }}</div>
      </div>

      <div v-if="!rows.length" class="g-row empty-row">
        <div class="c-name span-all">
          <span class="indent" />
          <span class="faint small">Inga uppdrag. {{ editable ? 'Dra hit från backloggen eller använd “Lägg till uppdrag”.' : '' }}</span>
        </div>
      </div>

      <div v-if="absRow.show" class="g-row abs-row">
        <div class="c-name">
          <span class="indent" />
          <span class="abs-name">
            <strong><Icon name="lock" :size="12" /> {{ absRow.label }}</strong>
            <span class="ellipsis" :title="absRow.sub">{{ absRow.sub }}</span>
          </span>
        </div>
        <div v-for="m in 12" :key="m" class="c-cell" :class="{ current: m - 1 === currentMonth }">
          <button
            v-if="absRow.months[m - 1]"
            type="button"
            class="abs-cell num"
            :class="{ on: absRow.months[m - 1].days > 0, wait: !absRow.months[m - 1].days, also: absRow.months[m - 1].days > 0 && absRow.months[m - 1].pendingDays > 0, sel: absPop?.m === m - 1 }"
            :aria-label="absLabel(m - 1)"
            aria-haspopup="dialog"
            :aria-expanded="absPop?.m === m - 1"
            @click="openAbsPop(m - 1, $event)"
          >
            {{ absenceCellText(absRow.months[m - 1]) }}
          </button>
        </div>
        <div class="c-year num strong abs-year">{{ fmt(absRow.total) }}</div>
      </div>

      <div class="g-row cap-row">
        <div class="c-name">
          <span class="indent" />
          <span class="muted small">{{ absRow.show ? 'Kapacitet efter frånvaro' : 'Kapacitet' }} <span class="faint">(h)</span></span>
        </div>
        <div v-for="(c, m) in capacity" :key="m" class="c-cell">
          <button
            class="cap-cell num"
            :class="{ abs: absenceBy.has(m), emp: empDiff(m), absd: absHours(m) > 0 }"
            :disabled="!editable"
            :title="capTitle(m, c)"
            :aria-label="`Kapacitet ${MONTH_NAMES[m]}: ${c} timmar${absenceBy.get(m) ? `, ${absenceBy.get(m).reason || 'avvikelse'}` : ''}${empDiff(m) ? `, sysselsättning ${percents[m]} %` : ''}`"
            @click="emit('absence', m)"
          >
            {{ c }}<span v-if="absenceBy.has(m)" class="abs-dot" aria-hidden="true" /><span v-if="empDiff(m)" class="emp-bar" aria-hidden="true" /><span v-if="!absenceBy.has(m) && wdBy.get(m)" class="wd-mark" :class="{ overlap: wdBy.get(m).overlap }" aria-hidden="true" />
          </button>
        </div>
        <div class="c-year num muted">{{ fmt(yearCapacity) }}</div>
      </div>
      <div v-if="editable" class="g-row add-row">
        <div class="c-name">
          <span class="indent" />
          <button class="btn ghost sm add-btn" @click="emit('add')"><Icon name="plus" :size="14" /> Lägg till uppdrag</button>
        </div>
      </div>
    </Expander>

    <Teleport to="body">
      <div
        v-if="absPop && absInfo"
        class="abs-pop"
        role="dialog"
        :aria-label="`${absRow.label} ${MONTH_NAMES[absPop.m]} ${planYear}, ${resource.name}`"
        :style="{ left: absPop.left + 'px', ...(absPop.top != null ? { top: absPop.top + 'px' } : { bottom: absPop.bottom + 'px' }) }"
      >
        <h4>{{ monthTitle(absPop.m) }} {{ planYear }} · {{ resource.name }}</h4>
        <ul class="abs-lines">
          <li v-for="t in absInfo.lines" :key="t">{{ t }}</li>
        </ul>
        <div v-if="absInfo.days" class="ln muted"><span>{{ absInfo.days }} borta</span><span class="num">{{ fmt(absInfo.hours) }} h</span></div>
        <hr />
        <div class="ln"><span class="muted">Kapacitet utan frånvaro</span><span class="num">{{ fmt(absInfo.without) }} h</span></div>
        <div class="ln"><span class="muted">Avdrag för frånvaro</span><span class="num abs-txt">− {{ fmt(absInfo.deducted) }} h</span></div>
        <div class="ln"><strong>Kapacitet efter frånvaro</strong><strong class="num">{{ fmt(absInfo.capacity) }} h</strong></div>
        <div class="ln">
          <span class="muted">Planerat på uppdrag</span>
          <span class="num" :class="{ over: absInfo.over }">{{ fmt(absInfo.allocated) }} h<template v-if="absInfo.over"> · {{ fmt(absInfo.over) }} h för mycket</template></span>
        </div>
        <p v-if="absInfo.note" class="pop-note">{{ absInfo.note }}</p>
        <hr />
        <div class="pop-actions">
          <span class="faint small">Ändras i Frånvaro</span>
          <RouterLink
            class="btn sm"
            :to="{ path: '/franvaro', query: { datum: `${planYear}-${String(absPop.m + 1).padStart(2, '0')}-01`, vy: 'month' } }"
            @click="closeAbsPop"
          >
            Öppna i Frånvaro
          </RouterLink>
        </div>
      </div>
    </Teleport>
  </div>
</template>

<style scoped>
.res {
  border-bottom: 1px solid var(--border);
}
.res-row {
  position: relative;
  min-height: 44px;
  background: var(--surface);
}
.res-row > .c-occ,
.res-row > .c-year {
  padding: 4px 2px;
}
.res-toggle {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
  flex: 1;
  border: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  text-align: left;
  padding: 4px 4px 4px 0;
  cursor: pointer;
  border-radius: var(--r-sm);
}
.page-link {
  flex: none;
  color: var(--text-faint);
  opacity: 0;
  transition: opacity var(--dur-1);
}
.res-row:hover .page-link,
.page-link:focus-visible {
  opacity: 1;
}
.page-link:hover {
  color: var(--accent);
}
@media (pointer: coarse) {
  .page-link {
    opacity: 1;
  }
}
.res-toggle:hover strong {
  color: var(--accent);
}
.avatar {
  flex: none;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  display: grid;
  place-items: center;
  font-size: var(--fs-xs);
  font-weight: 700;
  color: var(--c, var(--accent));
  background: color-mix(in srgb, var(--c, var(--accent)) 15%, var(--surface));
  border: 1px solid color-mix(in srgb, var(--c, var(--accent)) 35%, transparent);
}
@media (max-width: 767px) {
  .avatar {
    display: none;
  }
}
.nm {
  display: flex;
  flex-direction: column;
  min-width: 0;
  line-height: 1.25;
}
.nm strong {
  font-weight: 600;
  transition: color var(--dur-1);
}
.sub {
  font-size: var(--fs-xs);
  color: var(--text-muted);
}

.asg-row,
.cap-row,
.add-row,
.empty-row {
  background: var(--surface-2);
  min-height: 40px;
}
.asg-row .c-name,
.cap-row .c-name,
.add-row .c-name,
.empty-row .c-name {
  background: var(--surface-2);
}
.asg-row.active .c-name {
  box-shadow: inset 3px 0 0 var(--accent);
}
.indent {
  flex: none;
  width: 22px;
  align-self: stretch;
  border-right: 2px solid var(--accent-soft);
  margin-right: 8px;
}
.asg {
  display: flex;
  flex-direction: column;
  min-width: 0;
  flex: 1;
  gap: 2px;
  padding: 4px 0;
}
.asg-name {
  font-size: var(--fs-table);
  font-weight: 550;
  color: var(--text);
  text-decoration: none;
}
.asg-name:hover {
  color: var(--accent);
  text-decoration: underline;
}
.asg-meta {
  display: flex;
  gap: 4px;
  min-width: 0;
}
.asg-meta .chip {
  height: 18px;
  font-size: 10px;
  padding: 0 6px;
}
.asg-meta .chip.dot {
  max-width: 110px;
}
.row-menu {
  opacity: 0.6;
}
.asg-row:hover .row-menu,
.row-menu:focus-visible {
  opacity: 1;
}

.c-cell {
  padding: 3px 2px;
  display: flex;
}
.c-cell.current {
  background: color-mix(in srgb, var(--accent) 6%, transparent);
}
.hc {
  width: 100%;
  min-width: 0;
  height: 32px;
  border: 1px solid transparent;
  border-radius: var(--r-sm);
  background: var(--surface);
  color: var(--text);
  font: inherit;
  font-size: var(--fs-table);
  padding: 0 8px;
  text-align: right;
  transition:
    border-color var(--dur-1),
    box-shadow var(--dur-1);
}
.hc:hover {
  border-color: var(--border);
}
.hc:focus {
  outline: none;
  border-color: var(--accent);
  box-shadow: inset 0 0 0 1px var(--accent);
}
.hc.invalid {
  border-bottom: 2px solid var(--danger);
}
.ro {
  width: 100%;
  display: flex;
  align-items: center;
  justify-content: flex-end;
  padding: 0 8px;
  font-size: var(--fs-table);
}
.c-year.strong {
  font-weight: 650;
  font-size: var(--fs-table);
  display: flex;
  align-items: center;
  justify-content: flex-end;
  padding-right: 10px;
}
.cap-cell {
  position: relative;
  width: 100%;
  height: 28px;
  border: 1px dashed transparent;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--text-muted);
  font: inherit;
  font-size: var(--fs-sm);
  padding: 0 8px;
  text-align: right;
  cursor: pointer;
}
.cap-cell:not(:disabled):hover {
  border-color: var(--border-strong);
  color: var(--text);
}
.cap-cell:disabled {
  cursor: default;
}
.cap-cell.abs {
  color: var(--occ-near-fg);
  font-weight: 650;
}
.cap-cell.emp:not(.abs) {
  color: var(--accent);
}
/* Annan sysselsättningsgrad än den ordinarie (v1.15): ett streck under talet, skilt från frånvarons prick. */
.emp-bar {
  position: absolute;
  bottom: 3px;
  left: 30%;
  right: 30%;
  height: 2px;
  border-radius: 1px;
  background: var(--accent);
}
.abs-dot {
  position: absolute;
  top: 3px;
  left: 4px;
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--occ-near-bar);
}
/* Avvikande arbetsdagar (v1.35): en liten hake uppe till höger, gul när månadsfaktorn också drar ner. */
.wd-mark {
  position: absolute;
  top: 3px;
  right: 4px;
  width: 0;
  height: 0;
  border-top: 6px solid var(--text-faint);
  border-left: 6px solid transparent;
}
.wd-mark.overlap {
  border-top-color: var(--occ-near-bar);
}
.cap-row .c-year {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  padding-right: 10px;
  font-size: var(--fs-sm);
}
.add-btn {
  color: var(--accent);
}
/* Frånvaroraden (v1.46): låst, lila, räknas inte in i beläggningen. */
.abs-row {
  min-height: 40px;
  background: color-mix(in srgb, var(--abs-soft) 70%, var(--surface-2));
}
.abs-row .c-name {
  background: color-mix(in srgb, var(--abs-soft) 70%, var(--surface-2));
}
.abs-name {
  display: flex;
  flex-direction: column;
  min-width: 0;
  line-height: 1.25;
  padding: 4px 0;
}
.abs-name strong {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: var(--fs-table);
  font-weight: 600;
  color: var(--abs);
}
.abs-name > span {
  font-size: var(--fs-xs);
  color: var(--text-muted);
}
.abs-cell {
  width: 100%;
  height: 28px;
  border: 1px solid transparent;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--abs);
  font: inherit;
  font-size: var(--fs-table);
  font-weight: 600;
  padding: 0 8px;
  text-align: right;
  cursor: pointer;
  transition: box-shadow var(--dur-1);
}
.abs-cell.on {
  background: var(--abs-stripe);
}
.abs-cell.wait {
  font-weight: 500;
  border: 1px dashed var(--abs);
  background: repeating-linear-gradient(135deg, var(--surface) 0 4px, var(--abs-soft) 4px 8px);
}
.abs-cell.also {
  border: 1px dashed var(--abs);
}
.abs-cell:hover,
.abs-cell.sel {
  box-shadow: 0 0 0 2px var(--abs);
}
.abs-cell:focus-visible {
  outline: 2px solid var(--abs);
  outline-offset: 1px;
}
.abs-year {
  color: var(--abs);
}
.cap-cell.absd:not(.abs) {
  color: var(--abs);
  font-weight: 650;
}
.abs-pop {
  position: fixed;
  z-index: 60;
  width: 320px;
  max-width: calc(100vw - 16px);
  max-height: calc(100vh - 16px);
  overflow: auto;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-3);
  padding: 12px 14px;
  font-size: var(--fs-sm);
}
.abs-pop h4 {
  margin: 0 0 6px;
  font-size: var(--fs-base);
}
.abs-lines {
  margin: 0 0 4px;
  padding: 0;
  list-style: none;
}
.abs-lines li {
  margin: 2px 0;
}
.abs-pop .ln {
  display: flex;
  justify-content: space-between;
  gap: 8px;
  margin: 3px 0;
}
.abs-pop hr {
  border: 0;
  border-top: 1px solid var(--border);
  margin: 8px 0;
}
.abs-txt {
  color: var(--abs);
}
.abs-pop .over {
  color: var(--danger);
  font-weight: 600;
}
.pop-note {
  margin: 6px 0 0;
  color: var(--text-muted);
}
.pop-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
.span-all {
  grid-column: 1 / -1;
}
</style>
