<script setup>
// Arbetsdagar automatiskt (v1.47): förslaget med före och efter för varje månad innan admin slår på det.
// Semesterraden går att ändra direkt. Se docs/plan-arbetsdagar.md.
import { computed, ref } from 'vue'
import { MONTHS } from '../utils/calc.js'
import { averageWorkdays, plainWorkdaysInMonth, workdayFactor } from '../utils/holidays.js'
import { changedMonths, factorText, monthHours, suggestVacation } from '../utils/monthFactors.js'
import Modal from './Modal.vue'

const props = defineProps({
  factors: { type: Array, required: true },
  year: { type: Number, required: true },
  base: { type: Number, required: true },
  days: { type: Array, default: () => [] },
  busy: { type: Boolean, default: false },
})
const emit = defineEmits(['close', 'apply'])

const vacation = ref(suggestVacation(props.factors, props.year))
const changed = computed(() => new Set(changedMonths(props.factors, suggestVacation(props.factors, props.year))))
const workdays = computed(() => Array.from({ length: 12 }, (_, i) => plainWorkdaysInMonth(props.year, i + 1)))
const avg = computed(() => averageWorkdays(props.year))
const before = computed(() => monthHours(props.base, props.factors, props.year, false, props.days))
const after = computed(() => monthHours(props.base, vacation.value, props.year, true, props.days))
const sum = (a) => a.reduce((n, v) => n + v, 0)
const nf = new Intl.NumberFormat('sv-SE')
const diff = (i) => after.value[i] - before.value[i]
const valid = computed(() => vacation.value.every((v) => v !== '' && Number(v) >= 0 && Number(v) <= 2))
const changedNote = computed(() =>
  [...changed.value]
    .map((i) => `${MONTHS[i].toLowerCase()} ${factorText(props.factors[i])} → ${factorText(suggestVacation(props.factors, props.year)[i])}`)
    .join(', '),
)
</script>

<template>
  <Modal title="Räkna arbetsdagarna automatiskt" width="1080px" @close="emit('close')">
    <div class="stack">
      <p class="muted small">
        Arbetsdagarna räknas fram för varje år, med röda dagar och lediga aftnar. Månadsfaktorn blir bara
        <strong>semester och ledighet</strong>, och den är samma varje år. Årets timmar blir ungefär desamma, de fördelas
        bara efter hur många dagar månaden har.
      </p>
      <div class="awd-scroll">
        <div class="awd-grid">
          <span />
          <span v-for="m in MONTHS" :key="m" class="awd-mh">{{ m }}</span>

          <span class="awd-lbl">Arbetsdagar {{ year }}</span>
          <span v-for="(d, i) in workdays" :key="'d' + i" class="awd-ro num" :class="{ lo: d < avg - 0.5 }">{{ d }}</span>

          <span class="awd-lbl">Jämfört med snittet {{ factorText(avg) }}</span>
          <span v-for="(d, i) in workdays" :key="'w' + i" class="awd-c faint num">{{ factorText(workdayFactor(year, i + 1)) }}</span>

          <span class="awd-lbl">Din faktor i dag</span>
          <span v-for="(f, i) in factors" :key="'f' + i" class="awd-c muted num">{{ factorText(f) }}</span>

          <span class="awd-lbl"><strong>Semester och ledighet</strong></span>
          <input
            v-for="(f, i) in vacation"
            :key="'v' + i"
            v-model.number="vacation[i]"
            class="input num awd-in"
            :class="{ chg: changed.has(i) }"
            type="number"
            step="0.05"
            min="0"
            max="2"
            :aria-label="`Semester och ledighet ${MONTHS[i]}`"
          />

          <span class="awd-lbl">Timmar i dag</span>
          <span v-for="(h, i) in before" :key="'b' + i" class="awd-c faint num">{{ h }} h</span>

          <span class="awd-lbl">Timmar sedan</span>
          <strong v-for="(h, i) in after" :key="'a' + i" class="awd-c num">{{ h }} h</strong>

          <span class="awd-lbl">Skillnad</span>
          <span v-for="(h, i) in after" :key="'x' + i" class="awd-c num" :class="diff(i) > 0 ? 'up' : diff(i) < 0 ? 'down' : 'faint'">
            {{ diff(i) > 0 ? '+' : diff(i) === 0 ? '±' : '' }}{{ diff(i) }}
          </span>
        </div>
      </div>
      <p v-if="changed.size" class="note warn small">
        Förslaget ändrar {{ changedNote }}. Den månaden räknade troligen redan med de röda dagarna. Appen räknar nu dem
        själv, annars dras de av två gånger. Övriga värden behålls som de är.
      </p>
      <p class="muted small">
        Timmar för en heltid {{ year }}, med klämdagar och förkortade dagar. Hela året: {{ nf.format(sum(before)) }} h i dag →
        {{ nf.format(sum(after)) }} h.
      </p>
    </div>
    <template #footer>
      <span class="spacer" />
      <button class="btn" @click="emit('close')">Avbryt</button>
      <button class="btn primary" :disabled="busy || !valid" @click="emit('apply', vacation.map(Number))">Använd och spara</button>
    </template>
  </Modal>
</template>

<style scoped>
.awd-scroll {
  overflow-x: auto;
}
.awd-grid {
  display: grid;
  grid-template-columns: 160px repeat(12, minmax(58px, 1fr));
  gap: var(--sp-2) var(--sp-2);
  align-items: center;
  min-width: 860px;
}
.awd-mh {
  font-size: var(--fs-xs);
  font-weight: 700;
  color: var(--text-muted);
  text-align: center;
}
.awd-lbl {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.awd-ro {
  text-align: center;
  background: var(--surface-3);
  border-radius: var(--radius-sm, 6px);
  padding: 3px 0;
}
.awd-ro.lo {
  color: var(--warning);
}
.awd-c {
  text-align: center;
  font-size: var(--fs-sm);
}
.awd-in {
  text-align: center;
  padding-inline: 4px;
}
.awd-in.chg {
  border-color: var(--accent);
  box-shadow: 0 0 0 1px var(--accent);
}
.up {
  color: var(--success);
}
.down {
  color: var(--warning);
}
</style>
