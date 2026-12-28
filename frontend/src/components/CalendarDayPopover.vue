<script setup>
// Allt en dag i kalendern (v1.44.4): öppnas från "+N till" i månaden, och i mobilen när man trycker på en dag. På
// datorn ligger rutan intill dagen, i mobilen kommer den underifrån. Escape eller klick utanför stänger.
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { dayLabel, onDay } from '../utils/calendar.js'
import { offDayName } from '../utils/holidays.js'

const props = defineProps({
  day: { type: String, required: true },
  events: { type: Array, default: () => [] },
  locations: { type: Array, default: () => [] },
  // { count, present, low } när Visa frånvaro är på, annars null.
  absence: { type: Object, default: null },
  absenceText: { type: Function, default: (c) => `${c.count} borta` },
  canAdd: { type: Boolean, default: false },
  // Dagens ruta i månaden, för att lägga rutan intill (datorn).
  rect: { type: Object, default: null },
})
const emit = defineEmits(['close', 'open', 'add', 'absence'])

const evs = computed(() => onDay(props.events, props.day, 'title'))
const locs = computed(() => onDay(props.locations, props.day))
const off = computed(() => offDayName(props.day))
const summary = computed(() => {
  const parts = []
  if (evs.value.length) parts.push(`${evs.value.length} ${evs.value.length === 1 ? 'händelse' : 'händelser'}`)
  if (locs.value.length) parts.push(`${locs.value.length} på annan ort`)
  return parts.join(' · ') || 'Inget inlagt'
})

const box = ref(null)
const pos = ref({})
function place() {
  const r = props.rect
  const el = box.value
  if (!r || !el) return
  const w = el.offsetWidth
  const h = el.offsetHeight
  const left = Math.max(8, Math.min(r.left, window.innerWidth - w - 8))
  const top = Math.max(8, Math.min(r.top, window.innerHeight - h - 8))
  pos.value = { left: `${left}px`, top: `${top}px` }
}
const key = (e) => e.key === 'Escape' && emit('close')
onMounted(() => {
  window.addEventListener('keydown', key)
  nextTick(() => {
    place()
    box.value?.focus()
  })
})
onBeforeUnmount(() => window.removeEventListener('keydown', key))
</script>

<template>
  <div class="dp-back" @click.self="emit('close')">
    <div ref="box" class="dp" :style="pos" role="dialog" :aria-label="dayLabel(day)" tabindex="-1">
      <span class="grab" aria-hidden="true" />
      <div class="dp-h">
        <div>
          <h3>{{ dayLabel(day) }}</h3>
          <div class="faint small">
            {{ summary }}<template v-if="absence?.count"> · <span class="abs-t">{{ absenceText(absence) }}</span></template>
          </div>
          <div v-if="off" class="faint small">{{ off }}</div>
        </div>
        <button type="button" class="x" aria-label="Stäng" @click="emit('close')">✕</button>
      </div>
      <div class="dp-b">
        <button v-for="e in evs" :key="`e${e.id}`" type="button" class="ev-b" @click="emit('open', { kind: 'event', ...e })">
          {{ e.title }}<span v-if="e.place" class="pl"> · {{ e.place }}</span>
        </button>
        <button v-for="l in locs" :key="`l${l.id}`" type="button" class="loc-b" @click="emit('open', { kind: 'location', ...l })">
          <b>{{ l.resourceName }}</b> · {{ l.place }}
        </button>
        <button v-if="absence?.count" type="button" class="abs-l" @click="emit('absence', day)">Öppna Frånvaro för dagen</button>
      </div>
      <div v-if="canAdd" class="dp-f">
        <button type="button" class="btn primary sm add" @click="emit('add', day)">+ Lägg till den här dagen</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.dp-back {
  position: fixed;
  inset: 0;
  z-index: 60;
}
.dp {
  position: fixed;
  width: 300px;
  max-height: calc(100vh - 16px);
  overflow: auto;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-3);
  padding: var(--sp-3);
  outline: none;
}
.grab {
  display: none;
}
.dp-h {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-2);
}
.dp-h > div {
  flex: 1;
  min-width: 0;
}
h3 {
  margin: 0;
  font-size: var(--fs-lg);
}
.x {
  border: 0;
  background: none;
  color: var(--text-muted);
  font-size: 16px;
  cursor: pointer;
  padding: 0 4px;
}
.abs-t {
  color: var(--abs);
  font-weight: 600;
}
.dp-b {
  display: flex;
  flex-direction: column;
  align-items: stretch;
  gap: 4px;
  margin-top: var(--sp-2);
}
.ev-b {
  text-align: left;
  background: var(--event-soft);
  color: var(--event);
  border: 0;
  border-left: 3px solid var(--event);
  border-radius: var(--r-sm);
  padding: 2px 6px;
  font: inherit;
  font-size: var(--fs-sm);
  font-weight: 600;
  cursor: pointer;
}
.ev-b .pl {
  font-weight: 400;
}
.loc-b {
  border: 0;
  background: none;
  padding: 1px 0;
  font: inherit;
  font-size: var(--fs-sm);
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
.abs-l:hover {
  text-decoration: underline;
}
.abs-l {
  border: 0;
  background: none;
  padding: 1px 0;
  font: inherit;
  font-size: var(--fs-sm);
  color: var(--abs);
  font-weight: 600;
  cursor: pointer;
  text-align: left;
}
.dp-f {
  margin-top: var(--sp-2);
  padding-top: var(--sp-2);
  border-top: 1px solid var(--border);
}
@media (max-width: 767px) {
  .dp-back {
    background: var(--shadow-edge);
  }
  .dp {
    left: 0 !important;
    right: 0;
    top: auto !important;
    bottom: 0;
    width: auto;
    max-height: 80vh;
    border-radius: var(--r-lg) var(--r-lg) 0 0;
    padding: var(--sp-3) var(--sp-4) var(--sp-4);
  }
  .grab {
    display: block;
    width: 40px;
    height: 4px;
    border-radius: 2px;
    background: var(--border-strong);
    margin: 0 auto var(--sp-2);
  }
  .add {
    width: 100%;
    justify-content: center;
  }
}
</style>
