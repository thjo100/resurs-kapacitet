<script setup>
// Kalendern (v1.43): månad, vecka eller lista med annan ort / tjänsteresa och händelser för gruppen. Bara för
// inloggade. Team filtrerar bara annan ort, händelser visas alltid. Frånvaro visas inte här utan på sidan Frånvaro,
// så att samma sak inte finns på två ställen. Se docs/plan-kalender.md.
import { computed, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, usePref } from '../store.js'
import { addDays, isWorkday, monday, offDayName, parseIso, weekNumber } from '../utils/holidays.js'
import { MONTHS_LONG, WEEKDAYS_SHORT, absenceCounts, dayLabel, listDays, locationsInTeam, monthWeekLayout, monthWeeks, periodText, weekDays, weekdayIndex } from '../utils/calendar.js'
import { inRange, useDayDrag } from '../utils/dayDrag.js'
import CalendarWeek from '../components/CalendarWeek.vue'
import CalendarDialog from '../components/CalendarDialog.vue'
import CalendarDayPopover from '../components/CalendarDayPopover.vue'
import Icon from '../components/Icon.vue'

const MODES = [
  { id: 'manad', label: 'Månad' },
  { id: 'vecka', label: 'Vecka' },
  { id: 'lista', label: 'Lista' },
]
const mode = usePref('kalender.vy', 'manad', (v) => MODES.some((m) => m.id === v))
const team = ref(0)
const show = ref({ events: true, locations: true })
// Visa frånvaro (v1.44.3): av från början. Bara ett antal per vardag, utan namn och orsak. Inget sparas här:
// allt hämtas från Frånvaro, som redan lämnar ut Ledig till alla inloggade (och Borta i dag bara för i dag).
const showAbsence = usePref('kalender.franvaro', false, (v) => typeof v === 'boolean')
const absenceData = ref({ absences: [], dayAbsences: [], views: [] })
const router = useRouter()

const data = ref(null)
const anchor = ref(null) // en dag i perioden som visas
const dialog = ref(null)

const today = computed(() => data.value?.today)
const anchorDate = computed(() => (anchor.value ? parseIso(anchor.value) : null))
const weeks = computed(() => (anchorDate.value ? monthWeeks(anchorDate.value.getFullYear(), anchorDate.value.getMonth() + 1) : []))
const range = computed(() => {
  if (!anchor.value) return null
  if (mode.value === 'vecka') return { from: monday(anchor.value), to: addDays(monday(anchor.value), 6) }
  const w = weeks.value
  return { from: w[0][0], to: w.at(-1)[6] }
})
const title = computed(() => {
  if (!anchorDate.value) return ''
  if (mode.value === 'vecka') return `Vecka ${weekNumber(anchor.value)} · ${periodText(monday(anchor.value), addDays(monday(anchor.value), 4))}`
  const m = MONTHS_LONG[anchorDate.value.getMonth()]
  return `${m[0].toUpperCase()}${m.slice(1)} ${anchorDate.value.getFullYear()}`
})
const inMonth = (d) => anchorDate.value && parseIso(d).getMonth() === anchorDate.value.getMonth()

const teams = computed(() => store.planning?.teams ?? [])
const events = computed(() => (show.value.events ? (data.value?.events ?? []) : []))
const locations = computed(() => (show.value.locations ? locationsInTeam(data.value?.locations, team.value) : []))
const canAdd = computed(() => !!data.value && (data.value.canAddEvent || data.value.people.length > 0))
const addKinds = computed(() => [data.value?.canAddEvent && 'event', data.value?.people?.length && 'location'].filter(Boolean))
const list = computed(() => {
  if (!range.value || !anchorDate.value) return []
  const y = anchorDate.value.getFullYear()
  const m = String(anchorDate.value.getMonth() + 1).padStart(2, '0')
  const first = `${y}-${m}-01`
  const last = weeks.value.at(-1).filter(inMonth).at(-1)
  return listDays(first, last, events.value, locations.value)
})

async function loadAbsences() {
  if (!showAbsence.value || !range.value) return
  const { from, to } = range.value
  try {
    const [absences, day, views] = await Promise.all([
      api.get(`/api/absences?from=${from}&to=${to}`),
      api.get('/api/day-absences').catch(() => ({ items: [] })),
      api.get('/api/absence-views').catch(() => []),
    ])
    absenceData.value = { absences: absences ?? [], dayAbsences: day?.items ?? [], views: views ?? [] }
  } catch {
    absenceData.value = { absences: [], dayAbsences: [], views: [] }
  }
}
watch(() => [showAbsence.value, range.value?.from, range.value?.to], loadAbsences, { immediate: true })
const counts = computed(() => {
  if (!showAbsence.value || !range.value) return null
  const days = []
  for (let d = range.value.from; d <= range.value.to; d = addDays(d, 1)) days.push(d)
  return absenceCounts(days, {
    ...absenceData.value,
    today: today.value,
    resources: store.planning?.resources ?? [],
    teamId: team.value,
    workday: isWorkday,
  })
})
const countText = (c) => `${c.count} borta${team.value ? ` · ${c.present} på plats` : ''}`
// Frånvaro öppnas i samma vy som kalendern: veckan i Vecka, annars månaden (v1.44.4).
const absenceLink = (d) => ({ path: '/franvaro', query: { datum: d, vy: mode.value === 'vecka' ? 'week' : 'month' } })
const openAbsence = (d) => router.push(absenceLink(d))

async function load() {
  const q = range.value ? `?from=${range.value.from}&to=${range.value.to}` : ''
  try {
    const res = await api.get(`/api/calendar${q}`)
    data.value = res
    if (!anchor.value) anchor.value = res.today
  } catch {
    data.value = null
  }
}
watch(() => range.value && `${range.value.from}|${range.value.to}`, (v, old) => old && load())
load()

function move(n) {
  if (mode.value === 'vecka') return (anchor.value = addDays(anchor.value, 7 * n))
  const d = anchorDate.value
  const next = new Date(d.getFullYear(), d.getMonth() + n, 1)
  anchor.value = `${next.getFullYear()}-${String(next.getMonth() + 1).padStart(2, '0')}-01`
}
const toToday = () => (anchor.value = today.value)
const add = (date = '', endDate = '', kind = '') => (dialog.value = { item: null, date, endDate, kind })
// Dra över flera dagar i månaden (v1.44.4). Veckan har samma sak i CalendarWeek.
const drag = useDayDrag((from, to) => add(from, to))
const sel = drag.sel
const downDay = (e, d) => canAdd.value && drag.down(e, d)
const hover = ref(null)
const overDay = (d) => {
  hover.value = d
  drag.over(d)
}
const monthLayout = computed(() => weeks.value.map((days) => ({ days, ...monthWeekLayout(days, events.value, locations.value) })))
// Dagsrutan (v1.44.4): "+N till" i månaden, och i mobilen ett tryck på en dag.
const dayPop = ref(null)
const isPhone = () => window.matchMedia?.('(max-width: 767px)').matches
function openDay(d, e) {
  const cell = e?.target?.closest?.('.wk')?.querySelectorAll('.day')[weekdayIndex(d)]
  const r = cell?.getBoundingClientRect()
  dayPop.value = { day: d, rect: r ? { left: r.left, top: r.top } : null }
}
function clickDay(d, e) {
  if (!drag.clickOk()) return
  if (isPhone()) return openDay(d, e)
  if (canAdd.value) add(d)
}
function fromDay(fn) {
  dayPop.value = null
  fn()
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Kalender</h1>
        <p class="sub">Annan ort, tjänsteresor och händelser för gruppen. Frånvaro läggs in under <RouterLink :to="anchor ? absenceLink(anchor) : '/franvaro'">Frånvaro</RouterLink>.</p>
      </div>
      <span class="spacer" />
      <div class="segmented" role="group" aria-label="Visa">
        <button v-for="m in MODES" :key="m.id" type="button" :aria-pressed="mode === m.id" @click="mode = m.id">{{ m.label }}</button>
      </div>
      <button v-if="canAdd" type="button" class="btn primary" @click="add()"><Icon name="plus" :size="14" /> Lägg till</button>
    </div>

    <div v-if="data" class="bar">
      <div class="segmented" role="group" aria-label="Period">
        <button type="button" :aria-label="mode === 'vecka' ? 'Förra veckan' : 'Förra månaden'" @click="move(-1)">‹</button>
        <button type="button" @click="toToday">I dag</button>
        <button type="button" :aria-label="mode === 'vecka' ? 'Nästa vecka' : 'Nästa månad'" @click="move(1)">›</button>
      </div>
      <h2 class="period">{{ title }}</h2>
      <span class="spacer" />
      <label v-if="teams.length > 1" class="pick">
        <span class="sr-only">Team</span>
        <select v-model.number="team" class="input sm">
          <option :value="0">Alla team</option>
          <option v-for="t in teams" :key="t.id" :value="t.id">{{ t.name }}</option>
        </select>
      </label>
      <div class="segmented" role="group" aria-label="Sort">
        <button type="button" :aria-pressed="show.events" @click="show.events = !show.events"><span class="dot ev" aria-hidden="true" />Händelser</button>
        <button type="button" :aria-pressed="show.locations" @click="show.locations = !show.locations"><span class="dot loc" aria-hidden="true" />Annan ort</button>
      </div>
      <button type="button" class="abs-toggle" :class="{ on: showAbsence }" role="switch" :aria-checked="showAbsence" @click="showAbsence = !showAbsence">
        <span class="sw" aria-hidden="true" />Visa frånvaro
      </button>
    </div>

    <section v-if="data" class="card">
      <div class="card-body">
        <!-- Månad: händelser som staplar, högst tre rader per dag och "+N till" (v1.44.4) -->
        <div v-if="mode === 'manad'" class="month" :class="{ abs: !!counts }" role="grid" :aria-label="title">
          <div class="dhs" role="row">
            <div v-for="w in WEEKDAYS_SHORT" :key="w" class="dh" role="columnheader">{{ w }}</div>
          </div>
          <div v-for="wk in monthLayout" :key="wk.days[0]" class="wk" role="row">
            <div
              v-for="(d, i) in wk.days"
              :key="d"
              class="day"
              :class="{ out: !inMonth(d), we: i >= 5, off: offDayName(d), today: d === today, add: canAdd, sel: inRange(sel, d), dragging: !!sel, hov: hover === d }"
              :style="{ gridColumn: i + 1 }"
              role="gridcell"
              :aria-selected="inRange(sel, d) || undefined"
              @click="clickDay(d, $event)"
              @pointerdown="downDay($event, d)"
              @pointerenter="overDay(d)"
              @pointerleave="hover = null"
            />
            <div v-for="(d, i) in wk.days" :key="`n${d}`" class="dn" :class="{ out: !inMonth(d) }" :style="{ gridColumn: i + 1 }" @pointerenter="overDay(d)">
              <button v-if="canAdd" type="button" class="n" :title="`Lägg till ${dayLabel(d)}`" @click.stop="clickDay(d, $event)">{{ parseIso(d).getDate() }}</button>
              <span v-else class="n">{{ parseIso(d).getDate() }}</span>
              <span v-if="offDayName(d)" class="faint offn">{{ offDayName(d) }}</span>
            </div>
            <button
              v-for="x in wk.bars"
              :key="`e${x.event.id}`"
              type="button"
              class="ev-b"
              :class="{ cont: x.cont, goes: x.goes, desk: !x.mobile, mob: !x.visible }"
              :style="{ gridColumn: `${x.start + 1} / span ${x.span}`, gridRow: x.row + 2 }"
              :title="x.event.place ? `${x.event.title} · ${x.event.place}` : x.event.title"
              @click.stop="dialog = { item: { kind: 'event', ...x.event } }"
              @pointerenter="overDay(wk.days[x.start])"
            >
              {{ x.event.title }}<span v-if="x.event.place && x.span > 1" class="pl"> · {{ x.event.place }}</span>
            </button>
            <button
              v-for="x in wk.locs"
              :key="`l${x.loc.id}-${x.col}`"
              type="button"
              class="loc-b desk"
              :style="{ gridColumn: x.col + 1, gridRow: x.row + 2 }"
              @click.stop="dialog = { item: { kind: 'location', ...x.loc } }"
              @pointerenter="overDay(wk.days[x.col])"
            >
              <b>{{ x.loc.resourceName }}</b> · {{ x.loc.place }}
            </button>
            <template v-for="(d, i) in wk.days" :key="`f${d}`">
              <span v-if="wk.dots[i]" class="dots mob" :style="{ gridColumn: i + 1 }" aria-hidden="true"><i v-for="k in Math.min(wk.dots[i], 4)" :key="k" /></span>
              <button v-if="wk.more[i]" type="button" class="more desk" :style="{ gridColumn: i + 1 }" @click.stop="openDay(d, $event)" @pointerenter="overDay(d)">+{{ wk.more[i] }} till</button>
              <button v-if="wk.mobileMore[i]" type="button" class="more mob" :style="{ gridColumn: i + 1 }" @click.stop="openDay(d, $event)">+{{ wk.mobileMore[i] }}</button>
              <button
                v-if="counts?.get(d)?.count"
                type="button"
                class="abs-b"
                :class="{ low: counts.get(d).low }"
                :style="{ gridColumn: i + 1 }"
                :title="`Öppna Frånvaro för ${dayLabel(d).toLowerCase()}`"
                @click.stop="openAbsence(d)"
                @pointerenter="overDay(d)"
              >
                <span class="dot abs" aria-hidden="true" /><span class="desk-i">{{ countText(counts.get(d)) }}</span><span class="mob-i">{{ counts.get(d).count }}</span>
              </button>
            </template>
          </div>
        </div>

        <!-- Vecka -->
        <CalendarWeek v-else-if="mode === 'vecka'" :days="weekDays(anchor)" :events="events" :locations="locations" :today="today" :can-add="canAdd" :kinds="addKinds" :absences="counts" :absence-text="countText" @open="(item) => (dialog = { item })" @add="add" @absence="openAbsence" />

        <!-- Lista -->
        <template v-else>
          <ul v-if="list.length" class="list">
            <li v-for="x in list" :key="x.day" :class="{ today: x.day === today }">
              <div class="ld">{{ dayLabel(x.day) }}</div>
              <div class="li">
                <button v-for="e in x.events" :key="`e${e.id}`" type="button" class="ev-chip" @click="dialog = { item: { kind: 'event', ...e } }">
                  {{ e.title }}<span v-if="e.place" class="pl"> · {{ e.place }}</span>
                </button>
                <button v-for="l in x.locations" :key="`l${l.id}`" type="button" class="loc-b" @click="dialog = { item: { kind: 'location', ...l } }">
                  <b>{{ l.resourceName }}</b> · {{ l.place }}<span v-if="l.comment" class="faint"> · {{ l.comment }}</span>
                </button>
              </div>
            </li>
          </ul>
          <p v-else class="faint">Inget i kalendern den här månaden.</p>
        </template>
      </div>
    </section>

    <CalendarDayPopover
      v-if="dayPop && data"
      :day="dayPop.day"
      :rect="dayPop.rect"
      :events="events"
      :locations="locations"
      :absence="counts?.get(dayPop.day) ?? null"
      :absence-text="countText"
      :can-add="canAdd"
      @close="dayPop = null"
      @open="(item) => fromDay(() => (dialog = { item }))"
      @add="(d) => fromDay(() => add(d))"
      @absence="(d) => fromDay(() => openAbsence(d))"
    />
    <CalendarDialog v-if="dialog && data" :item="dialog.item" :data="data" :date="dialog.date || ''" :end-date="dialog.endDate || ''" :kind="dialog.kind || ''" @close="dialog = null" @saved="load" />
  </div>
</template>

<style scoped>
.bar {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  margin-bottom: var(--sp-3);
}
.period {
  margin: 0;
  font-size: var(--fs-lg);
}
.segmented .dot {
  margin-right: 5px;
}
.dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  display: inline-block;
  flex: none;
}
.dot.loc {
  background: var(--accent);
}
.dot.ev {
  background: var(--event);
}
.abs-toggle {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  border: 1px solid var(--border-strong);
  border-radius: var(--r-md);
  padding: 5px 10px;
  font: inherit;
  font-size: var(--fs-sm);
  background: var(--surface);
  color: var(--text);
  cursor: pointer;
}
.abs-toggle.on {
  background: var(--abs-soft);
  border-color: var(--abs);
  color: var(--abs);
  font-weight: 600;
}
.sw {
  width: 26px;
  height: 14px;
  border-radius: 7px;
  background: var(--border-strong);
  position: relative;
  display: inline-block;
  transition: background 0.15s var(--ease-out);
}
.sw::after {
  content: '';
  position: absolute;
  left: 2px;
  top: 2px;
  width: 10px;
  height: 10px;
  border-radius: 50%;
  background: var(--surface);
  transition: left 0.15s var(--ease-out);
}
.on .sw {
  background: var(--abs);
}
.on .sw::after {
  left: 14px;
}
.abs-b {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border: 1px solid var(--abs);
  background: var(--abs-soft);
  color: var(--abs);
  border-radius: var(--r-full);
  padding: 0 8px;
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 600;
  cursor: pointer;
}
.abs-b.low {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
  border-color: var(--occ-near-bar);
}
.abs-b:hover,
.abs-b:focus-visible {
  outline: 2px solid currentColor;
  outline-offset: 1px;
}
.dot.abs {
  background: currentColor;
}
.month {
  border-top: 1px solid var(--border);
  border-left: 1px solid var(--border);
  font-size: var(--fs-sm);
}
.dhs,
.wk {
  display: grid;
  grid-template-columns: repeat(7, minmax(0, 1fr));
}
.dh {
  background: var(--surface-2, var(--bg));
  color: var(--text-muted);
  font-weight: 600;
  text-align: center;
  padding: var(--sp-1);
  border-right: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
}
/* Dagnummer, tre rader, "+N till" och, med Visa frånvaro, en egen rad för brickan. Alla veckor blir lika höga. */
.wk {
  grid-template-rows: 24px repeat(3, 22px) 20px 6px;
  row-gap: 2px;
}
.month.abs .wk {
  grid-template-rows: 24px repeat(3, 22px) 20px 22px 4px;
}
.day {
  grid-row: 1 / -1;
  border-right: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
  min-width: 0;
}
.day.we,
.day.off {
  background: var(--holiday-bg);
}
.day.out {
  opacity: 0.55;
}
.dn.out {
  opacity: 0.55;
}
.day.add {
  cursor: pointer;
}
.day.add.hov:not(.dragging) {
  background: var(--accent-soft);
  box-shadow: inset 0 0 0 1px var(--accent);
}
.day.sel {
  background: var(--accent-soft);
  box-shadow: inset 0 0 0 2px var(--accent);
  user-select: none;
}
.day.today {
  outline: 2px solid var(--accent);
  outline-offset: -2px;
}
.dn {
  grid-row: 1;
  display: flex;
  gap: var(--sp-1);
  align-items: baseline;
  min-width: 0;
  padding: var(--sp-1) var(--sp-2) 0;
  pointer-events: none;
}
.dn .n {
  pointer-events: auto;
}
.wk .ev-b,
.wk .loc-b,
.wk .more,
.wk .abs-b,
.wk .dots {
  position: relative;
  z-index: 1;
  min-width: 0;
}
.wk .ev-b {
  margin: 0 var(--sp-1);
  align-self: stretch;
  display: block;
}
.wk .ev-b.cont {
  margin-left: 0;
  border-left: 0;
  border-top-left-radius: 0;
  border-bottom-left-radius: 0;
}
.wk .ev-b.goes {
  margin-right: 0;
  border-top-right-radius: 0;
  border-bottom-right-radius: 0;
}
.ev-b .pl {
  font-weight: 400;
}
.wk .loc-b {
  padding: 0 var(--sp-2);
  align-self: center;
}
.more {
  grid-row: 5;
  justify-self: start;
  align-self: center;
  border: 0;
  background: none;
  padding: 0 var(--sp-2);
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 600;
  color: var(--accent);
  text-decoration: underline;
  cursor: pointer;
}
.wk .abs-b {
  grid-row: 6;
  justify-self: start;
  align-self: center;
  margin: 0 var(--sp-2);
}
.dots {
  grid-row: 4;
  align-self: center;
  display: flex;
  gap: 2px;
  padding: 0 var(--sp-1);
  pointer-events: none;
}
.dots i {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--accent);
}
.mob,
.mob-i {
  display: none !important;
}
.n {
  font-weight: 600;
  color: var(--text-muted);
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  font-weight: 600;
}
button.n {
  cursor: pointer;
}
button.n:hover {
  color: var(--accent);
}
.offn {
  font-size: var(--fs-xs);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.ev-b {
  text-align: left;
  background: var(--event-soft);
  color: var(--event);
  border: 0;
  border-left: 3px solid var(--event);
  border-radius: var(--r-sm);
  padding: 1px 6px;
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 600;
  cursor: pointer;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.loc-b {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  font-size: var(--fs-xs);
  color: var(--accent);
  cursor: pointer;
  text-align: left;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.loc-b b {
  color: var(--text);
  font-weight: 600;
}
.ev-b:hover,
.loc-b:hover,
.ev-chip:hover {
  text-decoration: underline;
}
.list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.list li {
  display: flex;
  gap: var(--sp-4, 16px);
  padding: var(--sp-2) 0;
  border-top: 1px solid var(--border);
}
.list li:first-child {
  border-top: 0;
}
.list li.today .ld {
  color: var(--accent);
}
.ld {
  width: 96px;
  flex: none;
  font-weight: 600;
}
.li {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 3px;
  min-width: 0;
}
.li .loc-b {
  font-size: var(--fs-sm);
  white-space: normal;
}
.ev-chip {
  border: 0;
  background: var(--event-soft);
  color: var(--event);
  border-radius: var(--r-full);
  padding: 1px 10px;
  font: inherit;
  font-weight: 600;
  cursor: pointer;
}
.ev-chip .pl {
  font-weight: 400;
}
@media (max-width: 767px) {
  .wk,
  .month.abs .wk {
    grid-template-rows: 20px repeat(2, 16px) 12px 16px 2px;
  }
  .dn {
    padding: 2px 4px 0;
  }
  .offn {
    display: none;
  }
  .wk .ev-b {
    font-size: 10px;
    padding: 0 3px;
    margin: 0 2px;
    border-left-width: 2px;
  }
  .desk,
  .desk-i {
    display: none !important;
  }
  .mob {
    display: flex !important;
  }
  .mob-i {
    display: inline !important;
  }
  .wk .ev-b.mob {
    display: block !important;
  }
  .more {
    padding: 0 4px;
  }
  .wk .abs-b {
    grid-row: 5;
    justify-self: end;
    margin: 0 2px;
    padding: 0 4px;
    gap: 2px;
  }
  .wk .abs-b .dot {
    display: none;
  }
}
</style>
