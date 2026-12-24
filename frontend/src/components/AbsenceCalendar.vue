<script setup>
// Kalender för planerad frånvaro (v1.32): en rad per person och en kolumn per dag, grupperat per team. Raden På plats
// räknar personer på plats varje arbetsdag och färgas när teamet är under gränsen. Godkänd frånvaro är fylld och
// väntande är randig. Används på Frånvaro (vecka och månad) och i frånvarovyerna på Översikt.
import { computed } from 'vue'
import { store } from '../store.js'
import { days, iso, isWeekend, isWorkday, offDayName, parseIso, shortenedDay, weekNumber } from '../utils/holidays.js'
import { absenceOn, absenceTitle, presence, statusLabel } from '../utils/absence.js'

const props = defineProps({
  from: { type: String, required: true },
  to: { type: String, required: true },
  resources: { type: Array, default: () => [] },
  teams: { type: Array, default: () => [] },
  absences: { type: Array, default: () => [] },
  minPresent: { type: Number, default: null },
  // Kan den inloggade lägga in frånvaro för personen (klick på en tom dag)?
  canCreate: { type: Function, default: () => false },
})
const emit = defineEmits(['open', 'create'])

const WD = ['sö', 'må', 'ti', 'on', 'to', 'fr', 'lö']
const today = iso(new Date())
// workdaysVersion: dagarna räknas om när de avvikande arbetsdagarna har hämtats (v1.35).
const dayList = computed(() => (store.workdaysVersion, days(props.from, props.to)))
const cols = computed(() =>
  dayList.value.map((d) => ({
    d,
    wd: WD[parseIso(d).getDay()],
    n: Number(d.slice(8)),
    // Helgdag eller klämdag (v1.35) med namn, och förkortad arbetsdag med timmar.
    holiday: offDayName(d),
    short: shortenedDay(d),
    off: !isWorkday(d),
    weekend: isWeekend(d),
    week: parseIso(d).getDay() === 1 || d === props.from ? weekNumber(d) : null,
  })),
)

const groups = computed(() => {
  const byTeam = new Map()
  for (const r of props.resources) {
    const t = r.teamId ?? 0
    if (!byTeam.has(t)) byTeam.set(t, [])
    byTeam.get(t).push(r)
  }
  const order = [...props.teams.map((t) => t.id), 0]
  return [...byTeam.entries()]
    .sort((a, b) => order.indexOf(a[0]) - order.indexOf(b[0]))
    .map(([id, people]) => ({
      id,
      team: props.teams.find((t) => t.id === id) ?? { name: 'Utan team', color: 'var(--text-faint)' },
      people: [...people].sort((a, b) => a.name.localeCompare(b.name, 'sv')),
    }))
})
const showTeams = computed(() => groups.value.length > 1)
const pres = computed(() => (store.workdaysVersion, presence(props.resources, props.absences, props.from, props.to)))

function cell(r, c) {
  const a = absenceOn(props.absences, r.id, c.d)
  if (!a) return null
  const first = c.d === a.startDate || c.d === props.from || (parseIso(c.d).getDay() === 1 && c.d > a.startDate)
  return { a, first, last: c.d === a.endDate }
}
function level(p) {
  if (!props.minPresent) return 'n'
  if (p.present < props.minPresent) return 'r'
  if (p.present === props.minPresent) return 'y'
  return 'g'
}
function title(a) {
  return `${a.resourceName}: ${absenceTitle(a)} ${a.period} · ${statusLabel(a)}`
}
function clickEmpty(r, c) {
  if (c.off || !props.canCreate(r)) return
  emit('create', { resourceId: r.id, day: c.d })
}
</script>

<template>
  <div class="cal-wrap">
    <table class="cal" :style="{ '--days': cols.length }">
      <thead>
        <tr class="weeks">
          <th class="nm" />
          <th v-for="c in cols" :key="c.d" :class="{ wk: c.week }">{{ c.week ? `v ${c.week}` : '' }}</th>
        </tr>
        <tr>
          <th class="nm" />
          <th
            v-for="c in cols"
            :key="c.d"
            :class="{ off: c.off, hol: c.holiday, short: c.short, today: c.d === today }"
            :title="c.holiday ?? (c.short ? `${c.short.name}: ${c.short.hours} h` : undefined)"
          >
            <span class="wd">{{ c.wd }}</span><span class="dn">{{ c.n }}</span>
            <span v-if="c.short" class="sh">{{ c.short.hours }} h</span>
          </th>
        </tr>
      </thead>
      <tbody v-for="g in groups" :key="g.id">
        <tr v-if="showTeams" class="team">
          <th class="nm" :colspan="cols.length + 1"><span class="sw" :style="{ background: g.team.color }" />{{ g.team.name }}</th>
        </tr>
        <tr v-for="r in g.people" :key="r.id">
          <th class="nm" scope="row">
            <RouterLink v-if="r.slug" :to="`/person/${r.slug}`">{{ r.name }}</RouterLink>
            <span v-else>{{ r.name }}</span>
          </th>
          <td
            v-for="c in cols"
            :key="c.d"
            :class="{ off: c.off, hol: c.holiday, today: c.d === today, add: !c.off && canCreate(r) }"
            @click="!cell(r, c) && clickEmpty(r, c)"
          >
            <button
              v-if="cell(r, c) && !c.off"
              type="button"
              class="bar"
              :class="[cell(r, c).a.away ? 'away' : cell(r, c).a.status === 'Vantar' ? 'wait' : 'ok', { first: cell(r, c).first, last: cell(r, c).last }]"
              :title="title(cell(r, c).a)"
              :aria-label="title(cell(r, c).a)"
              @click.stop="emit('open', cell(r, c).a)"
            >
              <span v-if="cell(r, c).first" class="lbl">{{ absenceTitle(cell(r, c).a) }}</span>
            </button>
            <span v-else-if="cell(r, c)" class="bar thin" :class="cell(r, c).a.status === 'Vantar' ? 'wait' : 'ok'" aria-hidden="true" />
          </td>
        </tr>
        <tr class="pres">
          <th class="nm" scope="row">På plats</th>
          <td v-for="c in cols" :key="c.d" :class="[c.off ? 'off' : `lv-${level(pres[g.id]?.[c.d] ?? { present: 0 })}`, { hol: c.holiday }]">
            <template v-if="!c.off && pres[g.id]?.[c.d]">{{ pres[g.id][c.d].present }}</template>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>

<style scoped>
.cal-wrap {
  overflow-x: auto;
}
.cal {
  width: 100%;
  min-width: calc(170px + var(--days) * 26px);
  border-collapse: separate;
  border-spacing: 0;
  table-layout: fixed;
  font-size: var(--fs-sm);
}
.cal th,
.cal td {
  height: 30px;
  padding: 0;
  text-align: center;
  border-bottom: 1px solid var(--border);
}
.cal thead th {
  height: 34px;
  color: var(--text-muted);
  font-weight: 600;
  line-height: 1.1;
}
.cal thead tr.weeks th {
  height: 18px;
  border-bottom: 0;
  font-size: var(--fs-xs);
  color: var(--text-faint);
  text-align: left;
  white-space: nowrap;
  overflow: visible;
}
.wd,
.dn {
  display: block;
}
.wd {
  font-size: var(--fs-xs);
  font-weight: 500;
}
.nm {
  width: 170px;
  text-align: left !important;
  padding-left: var(--sp-2) !important;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  font-weight: 500;
  color: var(--text);
}
.nm a {
  color: inherit;
  text-decoration: none;
}
.nm a:hover {
  text-decoration: underline;
}
.off {
  background: var(--surface-2);
}
.hol {
  background: var(--holiday-bg);
}
.today {
  box-shadow: inset 2px 0 0 var(--danger);
}
/* Förkortad arbetsdag (v1.35): en tunn markering under datumet och timmarna. */
th.short {
  box-shadow: inset 0 -2px 0 var(--warning);
}
.sh {
  display: block;
  font-size: 9px;
  font-weight: 600;
  color: var(--warning);
}
td.add {
  cursor: pointer;
}
td.add:hover {
  background: var(--accent-soft);
}
.team th {
  height: 28px;
  background: var(--surface-2);
  font-weight: 650;
}
.sw {
  display: inline-block;
  width: 10px;
  height: 10px;
  border-radius: 3px;
  margin-right: 6px;
  vertical-align: -1px;
}
.bar {
  display: block;
  position: relative;
  width: calc(100% + 1px);
  height: 20px;
  margin: 0;
  padding: 0;
  border: 0;
  background: var(--abs);
  color: var(--on-abs);
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 650;
  text-align: left;
  cursor: pointer;
  overflow: visible;
}
.bar.first {
  border-top-left-radius: 4px;
  border-bottom-left-radius: 4px;
}
.bar.last {
  border-top-right-radius: 4px;
  border-bottom-right-radius: 4px;
}
.bar.wait {
  background: repeating-linear-gradient(135deg, var(--abs-soft) 0 5px, var(--abs-stripe) 5px 10px);
  color: var(--abs);
  box-shadow: inset 0 0 0 1px var(--abs);
}
.bar.away {
  background: var(--away);
  color: var(--on-away);
  cursor: default;
}
.bar.thin {
  height: 4px;
  opacity: 0.5;
  cursor: default;
}
.bar:focus-visible {
  outline: 2px solid var(--focus);
  outline-offset: 1px;
  z-index: 2;
}
.lbl {
  position: absolute;
  left: 4px;
  top: 0;
  line-height: 20px;
  white-space: nowrap;
  z-index: 1;
  pointer-events: none;
}
.pres th,
.pres td {
  font-weight: 700;
  font-size: var(--fs-sm);
}
.lv-g {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.lv-y {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.lv-r {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.lv-n {
  color: var(--text-muted);
}
</style>
