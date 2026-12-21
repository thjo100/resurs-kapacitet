<script setup>
// Avvikande arbetsdagar (v1.35): klämdagar och förkortade arbetsdagar för hela organisationen, år för år.
// En klämdag = alla är lediga (0 h). En förkortad dag = färre timmar än en normal arbetsdag. Se docs/plan-klamdagar.md.
// Signalen: har en månad både en månadsfaktor under 1 och avvikande dagar räknar appen bara med det lägsta, och det
// visas här så att admin kan se om samma ledighet redan är inräknad i månadsfaktorn.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { store, loadWorkdays, toast, toastError } from '../store.js'
import { MONTH_NAMES } from '../utils/calc.js'
import { exceptionsInYear, holidayName, isWeekend, normalHours, parseIso, suggestWorkdays } from '../utils/holidays.js'
import { monthSummary } from '../utils/workdays.js'
import Icon from './Icon.vue'

const props = defineProps({
  /** Månadsfaktorerna som de står i formuläret ovanför, så att signalen följer med innan de sparas. */
  monthFactors: { type: Array, default: () => Array(12).fill(1) },
})
const year = defineModel('year', { type: Number, required: true })

const rows = ref([])
const normal = ref(8)
const busy = ref(false)
let seq = 0
const row = (d) => ({ key: ++seq, date: d.date, kind: d.hours > 0 ? 'short' : 'bridge', hours: d.hours > 0 ? d.hours : Math.floor(normal.value / 2), name: d.name })

function reset() {
  normal.value = normalHours()
  rows.value = exceptionsInYear(year.value).map(row)
}
watch([year, () => store.workdaysVersion], reset, { immediate: true })

const WD = ['sön', 'mån', 'tis', 'ons', 'tor', 'fre', 'lör']
const weekday = (s) => (s ? WD[parseIso(s).getDay()] : '')

// Hur raden räknas när den sparas.
const asDay = (r) => ({ date: r.date, hours: r.kind === 'bridge' ? 0 : Number(r.hours), name: r.name?.trim() ?? '' })

function rowError(r) {
  if (!r.date) return 'Välj ett datum.'
  if (!r.date.startsWith(`${year.value}-`)) return `Datumet hör inte till ${year.value}.`
  if (isWeekend(r.date)) return 'Lördag eller söndag.'
  const hol = holidayName(r.date)
  if (hol) return `Redan ledig (${hol}).`
  if (rows.value.filter((x) => x.date === r.date).length > 1) return 'Datumet finns två gånger.'
  if (r.kind === 'short' && !(Number(r.hours) >= 1 && Number(r.hours) < normal.value)) return `Timmarna ska vara 1–${normal.value - 1}.`
  return null
}
const hasErrors = computed(() => rows.value.some(rowError))

const months = computed(() =>
  monthSummary(rows.value.filter((r) => !rowError(r)).map(asDay), year.value, normal.value, props.monthFactors),
)
const overlapMonths = computed(() => months.value.filter((m) => m.overlap))
const overlapFor = (r) => r.date && months.value.find((m) => m.month === Number(r.date.slice(5, 7)) && m.overlap)

function add() {
  rows.value.push(row({ date: '', hours: 0, name: '' }))
}
function remove(r) {
  rows.value = rows.value.filter((x) => x !== r)
}
function suggest() {
  const have = new Set(rows.value.map((r) => r.date))
  const added = suggestWorkdays(year.value, normal.value).filter((d) => !have.has(d.date))
  rows.value = [...rows.value, ...added.map(row)].sort((a, b) => (a.date || '9').localeCompare(b.date || '9'))
  toast(added.length ? `${added.length} förslag lades till. Ta bort det som inte gäller hos er och spara.` : 'Alla förslag finns redan med.', { type: 'info' })
}

async function save() {
  if (hasErrors.value) return toast('Rätta de markerade raderna först.', { type: 'error' })
  busy.value = true
  try {
    await api.put(`/api/workdays/${year.value}`, { normalHours: Number(normal.value), days: rows.value.map(asDay) })
    await loadWorkdays()
    emit('saved')
    toast(`Avvikande arbetsdagar ${year.value} sparades.`, { type: 'success' })
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const emit = defineEmits(['saved'])

const pct = (f) => `${String(Math.round((1 - f) * 1000) / 10).replace('.', ',')} %`
const factorText = (f) => String(f).replace('.', ',')
const overlapText = computed(() =>
  overlapMonths.value
    .map((m) => `${MONTH_NAMES[m.month - 1]} (månadsfaktor ${factorText(props.monthFactors[m.month - 1])}, avvikande dagar ${factorText(Math.round(m.factor * 1000) / 1000)})`)
    .join(', '),
)
</script>

<template>
  <section class="card">
    <header class="card-head">
      <Icon name="calendar" :size="16" /><h3>Avvikande arbetsdagar</h3>
      <span class="spacer" />
      <div class="yearnav" role="group" aria-label="År">
        <button class="btn ghost sm" type="button" aria-label="Föregående år" @click="year--">‹</button>
        <strong class="num">{{ year }}</strong>
        <button class="btn ghost sm" type="button" aria-label="Nästa år" @click="year++">›</button>
      </div>
    </header>
    <form class="card-body stack" @submit.prevent="save">
      <p class="muted small">
        <strong>Klämdagar</strong> (alla är lediga) och <strong>förkortade arbetsdagar</strong> (färre timmar) för hela
        organisationen. De syns under Frånvaro och i frånvarovyerna, räknas inte som arbetsdagar när någon planerar
        frånvaro, och drar ner kapaciteten på Planering. Varje år ser olika ut, så lägg in dem år för år.
      </p>
      <label class="field normal">
        <span>Normal arbetsdag (h)</span>
        <input v-model.number="normal" class="input num" type="number" min="1" max="12" />
      </label>

      <div v-if="rows.length" class="table-wrap">
        <table class="table wd-table">
          <thead>
            <tr><th>Datum</th><th>Typ</th><th>Timmar</th><th>Benämning</th><th /></tr>
          </thead>
          <tbody>
            <tr v-for="r in rows" :key="r.key" :class="{ bad: rowError(r) }">
              <td>
                <div class="date">
                  <input v-model="r.date" class="input" type="date" :min="`${year}-01-01`" :max="`${year}-12-31`" aria-label="Datum" />
                  <span class="faint small">{{ weekday(r.date) }}</span>
                </div>
                <small v-if="rowError(r)" class="err">{{ rowError(r) }}</small>
                <small v-else-if="overlapFor(r)" class="warn-text">Månadsfaktorn för {{ MONTH_NAMES[Number(r.date.slice(5, 7)) - 1] }} är också sänkt.</small>
              </td>
              <td>
                <select v-model="r.kind" class="input" aria-label="Typ">
                  <option value="bridge">Klämdag</option>
                  <option value="short">Förkortad arbetsdag</option>
                </select>
              </td>
              <td>
                <input v-if="r.kind === 'short'" v-model.number="r.hours" class="input num hrs" type="number" min="1" :max="normal - 1" aria-label="Timmar" />
                <span v-else class="muted small">0 (ledig)</span>
              </td>
              <td><input v-model="r.name" class="input" maxlength="80" :placeholder="r.kind === 'bridge' ? 'Klämdag' : 'Förkortad arbetsdag'" aria-label="Benämning" /></td>
              <td><button class="btn ghost sm" type="button" :aria-label="`Ta bort ${r.name || r.date}`" @click="remove(r)"><Icon name="trash" :size="14" /></button></td>
            </tr>
          </tbody>
        </table>
      </div>
      <p v-else class="muted small">Inga avvikande arbetsdagar för {{ year }} än. Använd Föreslå för {{ year }} eller lägg till dagarna själv.</p>

      <div v-if="months.length" class="months">
        <div v-for="m in months" :key="m.month" class="month" :class="{ overlap: m.overlap }">
          <strong class="cap">{{ MONTH_NAMES[m.month - 1] }}</strong>
          <span class="small">{{ m.text }}</span>
          <span class="small num muted">{{ m.normal - m.lost }} av {{ m.normal }} h (−{{ pct(m.factor) }})</span>
        </div>
      </div>

      <div v-if="overlapMonths.length" class="notice warn small" role="status">
        <Icon name="alert" :size="16" />
        <span>
          <strong>Kan vara inräknat två gånger:</strong> {{ overlapText }}. Appen räknar bara med det lägsta, så inget dras av två gånger. Om månadsfaktorn sänktes just för de här dagarna
          kan du sätta den till 1, så att kapaciteten bygger på de verkliga dagarna.
        </span>
      </div>

      <div class="actions">
        <button class="btn primary" type="submit" :disabled="busy">Spara avvikande arbetsdagar {{ year }}</button>
        <button class="btn" type="button" @click="add"><Icon name="plus" :size="14" /> Lägg till dag</button>
        <button class="btn ghost" type="button" @click="suggest"><Icon name="sparkles" :size="14" /> Föreslå för {{ year }}</button>
      </div>
    </form>
  </section>
</template>

<style scoped>
.yearnav {
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.normal {
  max-width: 200px;
}
.wd-table td {
  vertical-align: top;
}
.date {
  display: flex;
  align-items: center;
  gap: 6px;
}
.hrs {
  width: 72px;
}
tr.bad td {
  background: var(--occ-over-bg);
}
.err {
  display: block;
  color: var(--occ-over-fg);
}
.warn-text {
  display: block;
  color: var(--occ-near-fg);
}
.months {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(220px, 1fr));
  gap: 8px;
}
.month {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 8px 10px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.month.overlap {
  border-color: var(--occ-near-fg);
  background: var(--occ-near-bg);
}
.cap::first-letter {
  text-transform: uppercase;
}
.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
</style>
