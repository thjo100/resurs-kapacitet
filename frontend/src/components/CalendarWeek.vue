<script setup>
// Kalendern (v1.43): en vecka med en rad för händelser och en för annan ort / tjänsteresa. Används på Översikt och
// på sidan Kalender. I mobilen blir veckan en lista per dag.
import { computed, ref } from 'vue'
import { dayLabel, eventLanes, onDay } from '../utils/calendar.js'
import { offDayName } from '../utils/holidays.js'
import { inRange, useDayDrag } from '../utils/dayDrag.js'

const props = defineProps({
  days: { type: Array, required: true },
  events: { type: Array, default: () => [] },
  locations: { type: Array, default: () => [] },
  today: { type: String, default: '' },
  // Klick på en dag öppnar Lägg till med dagen ifylld (v1.44.3).
  canAdd: { type: Boolean, default: false },
  // Vilka typer man får lägga till (v1.44.6). En rad vars typ man inte får lägga till går inte att klicka på.
  kinds: { type: Array, default: () => ['event', 'location'] },
  // Visa frånvaro (v1.44.3): Map dag → { count, present, low }, eller null när det är av.
  absences: { type: Object, default: null },
  absenceText: { type: Function, default: (c) => `${c.count} borta` },
})
const emit = defineEmits(['open', 'add', 'absence'])
// Bara cellen man pekar på markeras, och raden avgör vad Lägg till öppnar med (v1.44.6): raden Händelser ger
// Händelse för gruppen, raden Annan ort ger Annan ort. Dagens rubrik och frånvaroraden har ingen typ.
const ROW_KIND = { event: 'event', location: 'location' }
// Dra över flera dagar (v1.44.4) håller sig till raden där man började.
let dragRow = null
const drag = useDayDrag((from, to) => emit('add', from, to, ROW_KIND[dragRow] ?? ''))
const sel = drag.sel
// Raden går att klicka på om man får lägga till något alls, och för typrader bara om man får lägga till den typen.
const rowOk = (row) => props.canAdd && (!ROW_KIND[row] || props.kinds.includes(ROW_KIND[row]))
const addOn = (d, row) => rowOk(row) && drag.clickOk() && emit('add', d, '', ROW_KIND[row] ?? '')
const hover = ref(null) // { day, row }
const enter = (d, row) => {
  if (!rowOk(row)) return
  hover.value = { day: d, row }
  drag.over(d)
}
const leave = () => (hover.value = null)
const down = (e, d, row) => {
  if (!rowOk(row)) return
  dragRow = row
  drag.down(e, d)
}
const hi = (d, row) => (sel.value ? dragRow === row && inRange(sel.value, d) : hover.value?.day === d && hover.value?.row === row)

const lanes = computed(() => eventLanes(props.days, props.events))
const eventRows = computed(() => Math.max(1, lanes.value.length))
const cols = computed(() => `minmax(96px, 120px) repeat(${props.days.length}, minmax(0, 1fr))`)
const perDay = computed(() =>
  props.days.map((d) => ({ day: d, off: offDayName(d), events: onDay(props.events, d, 'title'), locations: onDay(props.locations, d) })),
)
const empty = computed(() => !props.events.length && !props.locations.length && !props.absences)
const absOf = (d) => props.absences?.get(d) ?? null
</script>

<template>
  <div class="week" :style="{ gridTemplateColumns: cols }" role="table" aria-label="Kalendern, veckan">
    <div class="h corner" role="columnheader" />
    <div
      v-for="(d, i) in days"
      :key="d"
      class="h"
      :class="{ today: d === today, off: perDay[i].off, add: canAdd, hov: hi(d, 'head') }"
      role="columnheader"
      @mouseenter="enter(d, 'head')"
      @mouseleave="leave"
      @pointerdown="down($event, d, 'head')"
      :style="{ gridColumn: i + 2, gridRow: 1 }"
      @click="addOn(d, 'head')"
    >
      <button v-if="canAdd" type="button" class="dl" :title="`Lägg till ${dayLabel(d)}`" @click.stop="addOn(d, 'head')">{{ dayLabel(d) }}</button
      ><template v-else>{{ dayLabel(d) }}</template><span v-if="perDay[i].off" class="offname">{{ perDay[i].off }}</span>
    </div>

    <div class="rl" :style="{ gridRow: `2 / span ${eventRows}`, gridColumn: 1 }"><span class="dot ev" aria-hidden="true" />Händelser</div>
    <div v-for="(d, i) in days" :key="`bg-${d}`" class="bg" :class="{ off: perDay[i].off, add: rowOk('event'), hov: hi(d, 'event') }" @click="addOn(d, 'event')" @pointerdown="down($event, d, 'event')" @mouseenter="enter(d, 'event')" @mouseleave="leave" :style="{ gridColumn: i + 2, gridRow: `2 / span ${eventRows}` }" />
    <template v-for="(lane, li) in lanes" :key="`lane-${li}`">
      <button
        v-for="x in lane"
        :key="x.event.id"
        type="button"
        class="ev-b"
        :style="{ gridColumn: `${x.start + 2} / span ${x.span}`, gridRow: li + 2 }"
        :title="x.event.place ? `${x.event.title} · ${x.event.place}` : x.event.title"
        @click.stop="emit('open', { kind: 'event', ...x.event })"
      >
        {{ x.event.title }}<span v-if="x.event.place && x.span > 1" class="pl"> · {{ x.event.place }}</span>
      </button>
    </template>

    <div class="rl" :style="{ gridRow: eventRows + 2, gridColumn: 1 }"><span class="dot loc" aria-hidden="true" />Annan ort / tjänsteresa</div>
    <div v-for="(x, i) in perDay" :key="`loc-${x.day}`" class="cell" :class="{ off: x.off, add: rowOk('location'), hov: hi(x.day, 'location') }" :style="{ gridColumn: i + 2, gridRow: eventRows + 2 }" @click="addOn(x.day, 'location')" @pointerdown="down($event, x.day, 'location')" @mouseenter="enter(x.day, 'location')" @mouseleave="leave">
      <button v-for="l in x.locations" :key="l.id" type="button" class="loc-b" @click.stop="emit('open', { kind: 'location', ...l })">
        <b>{{ l.resourceName }}</b> · {{ l.place }}
      </button>
    </div>

    <template v-if="absences">
      <div class="rl" :style="{ gridRow: eventRows + 3, gridColumn: 1 }"><span class="dot abs" aria-hidden="true" />Frånvaro</div>
      <div v-for="(x, i) in perDay" :key="`abs-${x.day}`" class="cell" :class="{ off: x.off, add: canAdd, hov: hi(x.day, 'absence') }" :style="{ gridColumn: i + 2, gridRow: eventRows + 3 }" @click="addOn(x.day, 'absence')" @pointerdown="down($event, x.day, 'absence')" @mouseenter="enter(x.day, 'absence')" @mouseleave="leave">
        <button v-if="absOf(x.day)?.count" type="button" class="abs-b" :class="{ low: absOf(x.day).low }" :title="`Öppna Frånvaro för ${dayLabel(x.day).toLowerCase()}`" @click.stop="emit('absence', x.day)">
          {{ absenceText(absOf(x.day)) }}
        </button>
      </div>
    </template>
  </div>

  <!-- Mobil: en lista per dag. -->
  <ul class="mlist">
    <li v-for="x in perDay" :key="`m-${x.day}`" :class="{ today: x.day === today, add: canAdd }" @click="addOn(x.day)">
      <div class="md">
        <b>{{ dayLabel(x.day).split(' ')[0] }}</b>
        <span class="faint small">{{ dayLabel(x.day).split(' ').slice(1).join(' ') }}</span>
      </div>
      <div class="mi">
        <span v-if="x.off" class="faint small">{{ x.off }}</span>
        <button v-for="e in x.events" :key="`e${e.id}`" type="button" class="ev-chip" @click.stop="emit('open', { kind: 'event', ...e })">{{ e.title }}</button>
        <button v-for="l in x.locations" :key="`l${l.id}`" type="button" class="loc-b" @click.stop="emit('open', { kind: 'location', ...l })">
          <b>{{ l.resourceName }}</b> · {{ l.place }}
        </button>
        <span v-if="!x.off && !x.events.length && !x.locations.length" class="faint small">–</span>
      </div>
      <button v-if="absOf(x.day)?.count" type="button" class="abs-b mabs" :class="{ low: absOf(x.day).low }" @click.stop="emit('absence', x.day)">
        {{ absOf(x.day).count }} borta
      </button>
    </li>
  </ul>
  <p v-if="empty" class="faint small empty">Inget i kalendern den här veckan.</p>
</template>

<style scoped>
.week {
  display: grid;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  overflow: hidden;
  font-size: var(--fs-sm);
  grid-auto-rows: minmax(30px, auto);
}
.h {
  background: var(--surface-2, var(--bg));
  color: var(--text-muted);
  font-weight: 600;
  padding: var(--sp-2);
  border-bottom: 1px solid var(--border);
  border-left: 1px solid var(--border);
  display: flex;
  flex-direction: column;
}
.add {
  cursor: pointer;
}
.week {
  user-select: none;
}
.week .bg.hov,
.week .cell.hov,
.week .cell.add:focus-within,
.mlist li.add:hover {
  background: var(--accent-soft);
  box-shadow: inset 0 0 0 1px var(--accent);
}
.dl {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  color: inherit;
  text-align: left;
  cursor: pointer;
}
.dl:hover {
  text-decoration: underline;
}
.h.hov {
  background: var(--accent-soft);
  color: var(--accent);
}
.h.corner {
  border-left: 0;
}
.h.today {
  color: var(--accent);
  box-shadow: inset 0 -3px 0 var(--accent);
}
.offname {
  font-weight: 400;
  font-size: var(--fs-xs);
}
.rl {
  background: var(--surface-2, var(--bg));
  color: var(--text-muted);
  font-weight: 600;
  font-size: var(--fs-xs);
  padding: var(--sp-2);
  border-bottom: 1px solid var(--border);
  display: flex;
  align-items: flex-start;
  gap: var(--sp-2);
}
.rl .dot {
  margin-top: 4px;
}
.bg,
.cell {
  border-left: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
}
.bg.off,
.cell.off {
  background: var(--holiday-bg);
}
.cell {
  padding: var(--sp-1) var(--sp-2);
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
}
.ev-b {
  margin: 4px 6px;
  text-align: left;
  background: var(--event-soft);
  color: var(--event);
  border: 0;
  border-left: 3px solid var(--event);
  border-radius: var(--r-sm);
  padding: 2px 6px;
  font: inherit;
  font-weight: 600;
  cursor: pointer;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  min-width: 0;
  align-self: start;
  z-index: 1;
}
.ev-b .pl {
  font-weight: 400;
}
.loc-b {
  border: 0;
  background: none;
  padding: 1px 0;
  font: inherit;
  color: var(--accent);
  cursor: pointer;
  text-align: left;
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
.abs-b {
  display: inline-flex;
  align-items: center;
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
.mabs {
  margin-left: auto;
  align-self: center;
}
.dot.abs {
  background: var(--abs);
}
.mlist {
  display: none;
  list-style: none;
  margin: 0;
  padding: 0;
}
.mlist li {
  display: flex;
  gap: var(--sp-3);
  padding: var(--sp-2) 0;
  border-top: 1px solid var(--border);
}
.mlist li:first-child {
  border-top: 0;
}
.mlist li.today .md b {
  color: var(--accent);
}
.md {
  width: 52px;
  flex: none;
  display: flex;
  flex-direction: column;
}
.mi {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  min-width: 0;
}
.ev-chip {
  border: 0;
  background: var(--event-soft);
  color: var(--event);
  border-radius: var(--r-full);
  padding: 1px 8px;
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 600;
  cursor: pointer;
}
.empty {
  margin: var(--sp-2) 0 0;
}
@media (max-width: 767px) {
  .week {
    display: none;
  }
  .mlist {
    display: block;
  }
}
</style>
