<script setup>
// Kalendern (v1.43): rutan på Översikt. Den här veckan (mån–fre) med pilar bakåt och framåt. Teamvalet på Översikt
// filtrerar bara annan ort / tjänsteresa. Händelser visas alltid för alla. Se docs/plan-kalender.md.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { addDays, monday, weekNumber } from '../utils/holidays.js'
import { locationsInTeam, periodText, weekDays } from '../utils/calendar.js'
import CalendarWeek from './CalendarWeek.vue'
import CalendarDialog from './CalendarDialog.vue'
import Icon from './Icon.vue'

const props = defineProps({ focus: { type: Number, default: 0 } })

const data = ref(null)
const start = ref(null) // måndagen som visas
const dialog = ref(null) // { item } eller { item: null }

const days = computed(() => (start.value ? weekDays(start.value) : []))
const thisWeek = computed(() => data.value && start.value === monday(data.value.today))
const locations = computed(() => locationsInTeam(data.value?.locations, props.focus))
const canAdd = computed(() => !!data.value && (data.value.canAddEvent || data.value.people.length > 0))
const addKinds = computed(() => [data.value?.canAddEvent && 'event', data.value?.people?.length && 'location'].filter(Boolean))

async function load() {
  const q = start.value ? `?from=${start.value}&to=${addDays(start.value, 6)}` : ''
  try {
    const res = await api.get(`/api/calendar${q}`)
    data.value = res
    if (!start.value) start.value = res.from
  } catch {
    data.value = null
  }
}
watch(start, (v, old) => old && load())
load()

const move = (n) => (start.value = addDays(start.value, 7 * n))
const toToday = () => (start.value = monday(data.value.today))
</script>

<template>
  <section class="card cal" aria-labelledby="cal-title">
    <header class="card-head">
      <Icon name="calendar" :size="16" />
      <h2 id="cal-title">Kalender</h2>
      <span v-if="start" class="faint small">vecka {{ weekNumber(start) }} · {{ periodText(start, addDays(start, 4)) }}</span>
      <span class="spacer" />
      <div v-if="start" class="segmented nav" role="group" aria-label="Vecka">
        <button type="button" aria-label="Förra veckan" @click="move(-1)">‹</button>
        <button type="button" :aria-pressed="thisWeek" @click="toToday">Den här veckan</button>
        <button type="button" aria-label="Nästa vecka" @click="move(1)">›</button>
      </div>
      <button v-if="canAdd" type="button" class="btn primary sm" @click="dialog = { item: null }"><Icon name="plus" :size="14" /> Lägg till</button>
    </header>
    <div v-if="data" class="card-body">
      <CalendarWeek :days="days" :events="data.events" :locations="locations" :today="data.today" :can-add="canAdd" :kinds="addKinds" @open="(item) => (dialog = { item })" @add="(d, e, k) => (dialog = { item: null, date: d, endDate: e, kind: k })" />
      <div class="foot">
        <span class="legend">
          <span><span class="dot ev" aria-hidden="true" />Händelse för gruppen</span>
          <span><span class="dot loc" aria-hidden="true" />Annan ort eller tjänsteresa</span>
        </span>
        <span class="spacer" />
        <RouterLink to="/kalender" class="small">Öppna kalendern →</RouterLink>
      </div>
    </div>
    <CalendarDialog v-if="dialog && data" :item="dialog.item" :data="data" :date="dialog.date || (thisWeek ? data.today : start)" :end-date="dialog.endDate || ''" :kind="dialog.kind || ''" @close="dialog = null" @saved="load" />
  </section>
</template>

<style scoped>
.card-head {
  flex-wrap: wrap;
  gap: var(--sp-2);
}
.nav button {
  min-width: 32px;
}
.foot {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  margin-top: var(--sp-2);
  flex-wrap: wrap;
}
.legend {
  display: flex;
  gap: var(--sp-3);
  font-size: var(--fs-xs);
  color: var(--text-muted);
  flex-wrap: wrap;
}
.legend > span {
  display: inline-flex;
  align-items: center;
  gap: 5px;
}
.dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  display: inline-block;
}
.dot.loc {
  background: var(--accent);
}
.dot.ev {
  background: var(--event);
}
@media (max-width: 767px) {
  .nav button:nth-child(2) {
    display: none;
  }
}
</style>
