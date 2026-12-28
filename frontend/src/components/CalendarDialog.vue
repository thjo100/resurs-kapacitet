<script setup>
// Kalendern (v1.43): visa, lägga till, ändra och ta bort annan ort / tjänsteresa eller en händelse för gruppen.
// Servern bestämmer vem som får vad (canEdit, canAddEvent och people). Se docs/plan-kalender.md.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { confirmDialog } from './dialogs.js'
import { KINDS, eventIcs, icsFileName, periodText } from '../utils/calendar.js'
import { addDays } from '../utils/holidays.js'
import Modal from './Modal.vue'
import LinkText from './LinkText.vue'
import Icon from './Icon.vue'

const props = defineProps({
  // Befintlig post: { kind: 'location' | 'event', ...dto }. Null = ny.
  item: { type: Object, default: null },
  // Svaret från GET /api/calendar: people, places, canAddEvent, today.
  data: { type: Object, required: true },
  // Förvalt datum för en ny post.
  date: { type: String, default: '' },
  // Förvald sista dag när man har dragit över flera dagar (v1.44.4).
  endDate: { type: String, default: '' },
  // Förvald typ för en ny post, från raden man klickade på i veckan (v1.44.6): 'event' eller 'location'.
  kind: { type: String, default: '' },
})
const emit = defineEmits(['close', 'saved'])

const people = computed(() => props.data.people ?? [])
const canLocation = computed(() => people.value.length > 0)
const canEvent = computed(() => !!props.data.canAddEvent)
const kinds = computed(() => KINDS.filter((k) => (k.id === 'location' ? canLocation.value : canEvent.value)))

const editing = ref(!props.item)
const start = props.item?.startDate ?? (props.date || props.data.today)
const form = reactive({
  kind: props.item?.kind ?? (kinds.value.find((k) => k.id === props.kind) ?? kinds.value[0])?.id ?? 'location',
  resourceId: props.item?.resourceId ?? (people.value.find((p) => p.self) ?? people.value[0])?.id ?? null,
  place: props.item?.place ?? '',
  startDate: start,
  endDate: props.item?.endDate ?? (props.endDate && props.endDate >= start ? props.endDate : start),
  comment: props.item?.comment ?? '',
  title: props.item?.title ?? '',
  url: props.item?.url ?? '',
  description: props.item?.description ?? '',
})
const busy = ref(false)

const isLocation = computed(() => form.kind === 'location')
const maxEnd = computed(() => (form.startDate ? addDays(form.startDate, 91) : ''))
const datesOk = computed(() => !!form.startDate && !!form.endDate && form.endDate >= form.startDate && form.endDate <= maxEnd.value)
const urlOk = computed(() => !form.url.trim() || /^https?:\/\/\S+$/i.test(form.url.trim()))
const valid = computed(() =>
  isLocation.value ? !!form.resourceId && !!form.place.trim() && datesOk.value : !!form.title.trim() && datesOk.value && urlOk.value,
)
const title = computed(() => {
  if (!props.item) return 'Lägg till i kalendern'
  if (editing.value) return props.item.kind === 'location' ? 'Ändra annan ort / tjänsteresa' : 'Ändra händelse'
  return props.item.kind === 'location' ? props.item.resourceName : props.item.title
})
const subtitle = computed(() => (props.item && !editing.value ? periodText(props.item.startDate, props.item.endDate) : ''))
const otherPlaces = computed(() => (props.data.places ?? []).filter((p) => p !== form.place.trim()).slice(0, 6))

function onStart() {
  if (!form.endDate || form.endDate < form.startDate) form.endDate = form.startDate
}

async function save() {
  if (!valid.value || busy.value) return
  busy.value = true
  try {
    if (isLocation.value) {
      const body = {
        resourceId: form.resourceId,
        place: form.place.trim(),
        startDate: form.startDate,
        endDate: form.endDate,
        comment: form.comment.trim() || null,
      }
      if (props.item) await api.put(`/api/calendar/locations/${props.item.id}`, body)
      else await api.post('/api/calendar/locations', body)
    } else {
      const body = {
        title: form.title.trim(),
        startDate: form.startDate,
        endDate: form.endDate,
        place: form.place.trim() || null,
        url: form.url.trim() || null,
        description: form.description.trim() || null,
      }
      if (props.item) await api.put(`/api/calendar/events/${props.item.id}`, body)
      else await api.post('/api/calendar/events', body)
    }
    toast(props.item ? 'Ändringen är sparad' : 'Tillagt i kalendern')
    emit('saved')
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

// Lägg till i Outlook (v1.44.4): en .ics-fil byggs här i webbläsaren av det som redan visas. Inget skickas och inget
// sparas, och filen uppdateras inte om händelsen ändras senare.
function toOutlook() {
  const it = props.item
  const blob = new Blob([eventIcs(it, new Date(), location.hostname || 'puls')], { type: 'text/calendar;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = icsFileName(it.title)
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
  toast(`Filen ${a.download} är nedladdad. Öppna den för att lägga in händelsen i din kalender.`)
}

async function remove() {
  const it = props.item
  const what = it.kind === 'location' ? `${it.resourceName} i ${it.place}` : it.title
  if (!(await confirmDialog({ title: 'Ta bort ur kalendern?', message: `${what}, ${periodText(it.startDate, it.endDate)}.`, confirmLabel: 'Ta bort', danger: true })))
    return
  busy.value = true
  try {
    await api.del(`/api/calendar/${it.kind === 'location' ? 'locations' : 'events'}/${it.id}`)
    toast('Borttaget ur kalendern')
    emit('saved')
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="title" :subtitle="subtitle" width="520px" @close="emit('close')">
    <!-- Visa en befintlig post. -->
    <div v-if="item && !editing" class="stack view">
      <template v-if="item.kind === 'location'">
        <p class="kind"><span class="dot loc" aria-hidden="true" />Annan ort / tjänsteresa</p>
        <p class="big">{{ item.place }}</p>
        <p v-if="item.comment">{{ item.comment }}</p>
        <p v-if="item.resourceSlug"><RouterLink :to="`/person/${item.resourceSlug}`" @click="emit('close')">Till personsidan</RouterLink></p>
      </template>
      <template v-else>
        <p class="kind"><span class="dot ev" aria-hidden="true" />Händelse</p>
        <p v-if="item.place || item.url" class="muted">
          {{ item.place }}<template v-if="item.place && item.url"> · </template>
          <a v-if="item.url" :href="item.url" target="_blank" rel="noopener noreferrer">{{ item.url.replace(/^https?:\/\//i, '') }}</a>
        </p>
        <p v-if="item.description" class="desc"><LinkText :text="item.description" /></p>
      </template>
      <p class="faint small">Lagt till av {{ item.createdBy }}</p>
    </div>

    <!-- Ny eller ändra. -->
    <div v-else class="stack">
      <div v-if="!item && kinds.length > 1" class="segmented" role="group" aria-label="Vad vill du lägga till?">
        <button v-for="k in kinds" :key="k.id" type="button" :aria-pressed="form.kind === k.id" @click="form.kind = k.id">{{ k.label }}</button>
      </div>

      <template v-if="isLocation">
        <label v-if="!item && people.length > 1" class="field">
          <span>Person</span>
          <select v-model="form.resourceId" class="input">
            <option v-for="p in people" :key="p.id" :value="p.id">{{ p.name }}{{ p.self ? ' (du)' : '' }}</option>
          </select>
        </label>
        <p v-else-if="item" class="muted">{{ item.resourceName }}</p>
        <label class="field">
          <span>Ort</span>
          <input v-model="form.place" class="input" maxlength="80" list="cal-places" placeholder="T.ex. Göteborg" />
          <datalist id="cal-places"><option v-for="p in data.places" :key="p" :value="p" /></datalist>
        </label>
        <div v-if="otherPlaces.length && !form.place" class="places">
          <button v-for="p in otherPlaces" :key="p" type="button" class="chip" @click="form.place = p">{{ p }}</button>
        </div>
      </template>
      <template v-else>
        <label class="field">
          <span>Rubrik</span>
          <input v-model="form.title" class="input" maxlength="120" placeholder="T.ex. DevDagarna" />
        </label>
      </template>

      <div class="two">
        <label class="field">
          <span>Från</span>
          <input v-model="form.startDate" class="input" type="date" @change="onStart" />
        </label>
        <label class="field">
          <span>Till och med</span>
          <input v-model="form.endDate" class="input" type="date" :min="form.startDate" :max="maxEnd" />
        </label>
      </div>
      <p v-if="form.startDate && form.endDate && !datesOk" class="danger-text small">Till och med ska vara samma dag eller senare, och högst 92 dagar.</p>

      <template v-if="isLocation">
        <label class="field">
          <span>Kommentar (frivillig)</span>
          <input v-model="form.comment" class="input" maxlength="200" placeholder="T.ex. Kontoret på Lindholmen, eller tjänsteresa till kund" />
        </label>
      </template>
      <template v-else>
        <div class="two">
          <label class="field">
            <span>Plats (frivillig)</span>
            <input v-model="form.place" class="input" maxlength="120" placeholder="T.ex. Göteborg eller Teams" />
          </label>
          <label class="field">
            <span>Länk (frivillig)</span>
            <input v-model="form.url" class="input" maxlength="500" type="url" placeholder="https://" />
          </label>
        </div>
        <p v-if="!urlOk" class="danger-text small">Länken ska börja med https:// eller http://.</p>
        <label class="field">
          <span>Beskrivning (frivillig)</span>
          <textarea v-model="form.description" class="input" rows="3" maxlength="1000" />
        </label>
      </template>
    </div>

    <template #footer>
      <template v-if="item && !editing">
        <button v-if="item.kind === 'event'" class="btn" type="button" @click="toOutlook"><Icon name="calendar" :size="14" /> Lägg till i Outlook</button>
        <span class="spacer" />
        <button v-if="item.canEdit" class="btn danger ghost" :disabled="busy" @click="remove">Ta bort</button>
        <button class="btn" @click="emit('close')">Stäng</button>
        <button v-if="item.canEdit" class="btn primary" @click="editing = true">Ändra</button>
      </template>
      <template v-else>
        <span class="spacer" />
        <button class="btn" @click="item ? (editing = false) : emit('close')">Avbryt</button>
        <button class="btn primary" :disabled="busy || !valid" @click="save">Spara</button>
      </template>
    </template>
  </Modal>
</template>

<style scoped>
.two {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
@media (max-width: 767px) {
  .two {
    grid-template-columns: 1fr;
  }
}
.segmented {
  flex-wrap: wrap;
}
.places {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-1);
  margin-top: calc(-1 * var(--sp-2));
}
.places .chip {
  cursor: pointer;
  border: 1px solid var(--border);
  background: var(--surface);
}
.view p {
  margin: 0;
}
.kind {
  display: inline-flex;
  align-items: center;
  gap: var(--sp-2);
  font-size: var(--fs-sm);
  color: var(--text-muted);
  font-weight: 600;
}
.big {
  font-size: var(--fs-lg);
  font-weight: 600;
}
.desc {
  white-space: pre-line;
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
</style>
