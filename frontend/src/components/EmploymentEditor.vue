<script setup>
// Sysselsättning i perioder (v1.15): en rad per period (från, till, grad, anteckning) och en förhandsvisning av
// årets månader med grad, kapacitet och planerade timmar. Används i Admin › Resurser och i planeringen.
import { computed, ref, watch } from 'vue'
import Icon from './Icon.vue'
import { MONTHS, MONTH_NAMES, occLevel } from '../utils/calc.js'
import { MAX_PERIODS, NOTE_MAX, capacityForYear, cleanPeriods, monthPercents, nextDay, validatePeriods } from '../utils/employment.js'
import { todayIso } from '../utils/lifecycle.js'

const periods = defineModel({ type: Array, required: true })
const props = defineProps({
  // Ordinarie grad, som gäller utanför perioderna.
  ordinary: { type: Number, default: 100 },
  // { capacityPerMonth, startDate, endDate } för förhandsvisningen.
  resource: { type: Object, default: () => ({}) },
  settings: { type: Object, default: null },
  year: { type: Number, default: () => new Date().getFullYear() },
  // Frånvaro i timmar för året ([{ month, hours }]) och kapaciteten som gäller nu, för att visa vad som ändras.
  absences: { type: Array, default: () => [] },
  baseline: { type: Array, default: null },
  // Planerade timmar per månad, för att visa månader som blir överbelagda.
  planned: { type: Array, default: null },
  thresholds: { type: Object, default: null },
})

let seq = 0
const withKey = (p) => (p.key ? p : { ...p, key: `p${++seq}` })
watch(
  periods,
  (list) => {
    if (list.some((p) => !p.key)) periods.value = list.map(withKey)
  },
  { immediate: true },
)

function add() {
  const list = cleanPeriods(periods.value)
  const last = list[list.length - 1]
  const [y, m] = todayIso().split('-').map(Number)
  const firstNextMonth = `${m === 12 ? y + 1 : y}-${String((m % 12) + 1).padStart(2, '0')}-01`
  const startDate = last?.endDate ? nextDay(last.endDate) : firstNextMonth
  periods.value = [...periods.value, withKey({ startDate, endDate: null, percent: props.ordinary, note: null })]
}
const remove = (key) => (periods.value = periods.value.filter((p) => p.key !== key))

const error = computed(() => validatePeriods(periods.value))

// Förhandsvisning: ett år i taget, standard planeringsåret.
const previewYear = ref(props.year)
watch(
  () => props.year,
  (y) => (previewYear.value = y),
)
const sameYear = computed(() => previewYear.value === props.year)
const clean = computed(() => (error.value ? null : cleanPeriods(periods.value)))
const percents = computed(() => (clean.value ? monthPercents(props.ordinary, clean.value, previewYear.value) : null))
const capacity = computed(() =>
  clean.value && props.settings
    ? capacityForYear(
        { ...props.resource, employmentPercent: props.ordinary },
        clean.value,
        props.settings,
        previewYear.value,
        sameYear.value ? props.absences : [],
        sameYear.value ? props.resource.plannedAbsences : [],
      )
    : null,
)
const changed = (m) => sameYear.value && props.baseline && capacity.value && props.baseline[m] !== capacity.value[m]
const overbooked = (m) => {
  if (!sameYear.value || !props.planned || !capacity.value) return false
  const level = occLevel(props.planned[m], capacity.value[m], props.thresholds ?? undefined)
  return level === 'near' || level === 'over'
}
const overCount = computed(() => MONTHS.filter((_, m) => overbooked(m)).length)
</script>

<template>
  <div class="emp stack">
    <p class="muted small">
      Ordinarie sysselsättningsgrad {{ ordinary }} % gäller utanför perioderna. En period utan slutdatum gäller tills vidare. Börjar eller slutar
      perioden mitt i en månad räknas månaden på vardagarna.
    </p>
    <div v-for="p in periods" :key="p.key" class="emp-row">
      <label class="field">
        <span>Från</span>
        <input v-model="p.startDate" class="input" type="date" required />
      </label>
      <label class="field">
        <span>Till <span class="faint">(tomt = tills vidare)</span></span>
        <input v-model="p.endDate" class="input" type="date" :min="p.startDate || undefined" />
      </label>
      <label class="field pct">
        <span>Grad %</span>
        <input v-model.number="p.percent" class="input num" type="number" min="0" max="100" step="1" required />
      </label>
      <label class="field note">
        <span>Anteckning <span class="faint">(valfri)</span></span>
        <input v-model="p.note" class="input" :maxlength="NOTE_MAX" />
      </label>
      <button type="button" class="btn ghost icon sm danger" :aria-label="`Ta bort perioden från ${p.startDate || 'okänt datum'}`" @click="remove(p.key)">
        <Icon name="trash" :size="15" />
      </button>
    </div>
    <div class="row">
      <button type="button" class="btn sm" :disabled="periods.length >= MAX_PERIODS" @click="add"><Icon name="plus" :size="14" /> Lägg till period</button>
      <small v-if="periods.length" class="faint">Anteckningen visas bara för planerare, admin och personen själv.</small>
    </div>
    <small v-if="error && periods.length" class="danger-text" role="alert">{{ error }}</small>

    <div v-if="percents && settings" class="preview">
      <div class="preview-head">
        <span class="small muted">Förhandsvisning</span>
        <span class="spacer" />
        <button type="button" class="btn ghost icon sm" :aria-label="`Visa ${previewYear - 1}`" @click="previewYear--"><Icon name="chevron-left" :size="14" /></button>
        <strong class="small">{{ previewYear }}</strong>
        <button type="button" class="btn ghost icon sm" :aria-label="`Visa ${previewYear + 1}`" @click="previewYear++"><Icon name="chevron-right" :size="14" /></button>
      </div>
      <div class="table-wrap">
        <table class="table preview-table">
          <thead>
            <tr>
              <th />
              <th v-for="m in MONTHS" :key="m" class="num">{{ m }}</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <th scope="row">Grad</th>
              <td v-for="(v, m) in percents" :key="m" class="num" :class="{ diff: v !== ordinary }">{{ v }}</td>
            </tr>
            <tr>
              <th scope="row">Kapacitet</th>
              <td
                v-for="(c, m) in capacity"
                :key="m"
                class="num"
                :class="{ changed: changed(m), over: overbooked(m) }"
                :title="changed(m) ? `${MONTH_NAMES[m]}: ${baseline[m]} → ${c} h` : `${MONTH_NAMES[m]}: ${c} h`"
              >
                {{ c }}
              </td>
            </tr>
            <tr v-if="planned && sameYear">
              <th scope="row">Planerat</th>
              <td v-for="(h, m) in planned" :key="m" class="num muted" :class="{ over: overbooked(m) }">{{ h || '' }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <small v-if="overCount" class="warn-text">
        <Icon name="alert" :size="12" /> {{ overCount }} {{ overCount === 1 ? 'månad blir' : 'månader blir' }} överbelagd med den här sysselsättningen.
      </small>
    </div>
  </div>
</template>

<style scoped>
.emp {
  container-type: inline-size;
}
.emp-row {
  display: grid;
  grid-template-columns: minmax(0, 1.1fr) minmax(0, 1.1fr) 76px minmax(0, 1.4fr) auto;
  gap: var(--sp-2);
  align-items: end;
}
.emp-row > .btn {
  margin-bottom: 3px;
}
/* Smalt (t.ex. i panelen under Admin): grad och anteckning på en egen rad. */
@container (max-width: 640px) {
  .emp-row {
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) auto;
    padding-bottom: var(--sp-2);
    border-bottom: 1px dashed var(--border);
  }
  .emp-row .pct {
    grid-column: 1 / 2;
  }
  .emp-row > .btn {
    grid-column: 3;
    grid-row: 1;
  }
  .emp-row .note {
    grid-column: 2 / 4;
  }
}
.row {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
}
.preview {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  padding-top: var(--sp-2);
  border-top: 1px solid var(--border);
}
.preview-head {
  display: flex;
  align-items: center;
  gap: var(--sp-1);
}
.preview-table th,
.preview-table td {
  padding: 4px 3px;
  font-size: var(--fs-xs);
}
.preview-table tbody th {
  font-weight: 600;
  color: var(--text-muted);
  text-align: left;
}
.preview-table td.diff {
  color: var(--accent);
  font-weight: 650;
}
.preview-table td.changed {
  font-weight: 650;
}
.preview-table td.over {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.warn-text {
  display: inline-flex;
  align-items: center;
  gap: var(--sp-1);
  color: var(--warning);
}
</style>
