<script setup>
// Inställningar för ledningsgruppen (v1.45), bara för chefen: mötet, inskick och påminnelse, medlemmar och förslag från appen.
// Allt har standardvärden, så att man kommer igång utan att ställa in något. Se docs/plan-ledningsgrupp.md.
import { computed, onMounted, reactive, ref } from 'vue'
import { api } from '../api.js'
import { loadLeadership, toast, toastError } from '../store.js'
import { confirmDialog } from './dialogs.js'
import { WEEKDAYS } from '../utils/leadership.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'

const props = defineProps({
  // Svaret från GET /api/leadership.
  data: { type: Object, required: true },
})
const emit = defineEmits(['close', 'saved'])

const g = props.data.group
const form = reactive({ ...g })
const members = ref(props.data.members.filter((m) => !m.isOwner).map((m) => m.userId))
const accounts = ref([])
const pick = ref('')
const busy = ref(false)
const DAYS = [
  { v: 0, label: 'Samma dag' },
  { v: 1, label: 'Dagen före' },
  { v: 2, label: 'Två dagar före' },
  { v: 3, label: 'Tre dagar före' },
]

onMounted(async () => {
  try {
    accounts.value = await api.get('/api/leadership/accounts')
  } catch (e) {
    toastError(e)
  }
})
const byId = computed(() => new Map(accounts.value.map((a) => [a.userId, a])))
const owner = computed(() => props.data.members.find((m) => m.isOwner))
const memberRows = computed(() =>
  members.value.map((id) => {
    // Befattningen från personen, eller Teamledare och teamet. Samma som servern räknar fram för medlemmarna.
    const a = byId.value.get(id)
    const m = props.data.members.find((x) => x.userId === id)
    const role = a?.leads?.length ? `Teamledare ${a.leads.join(', ')}` : (a?.role ?? m?.role ?? '')
    return { id, name: a?.name ?? m?.name ?? '', role }
  }),
)
const candidates = computed(() => accounts.value.filter((a) => a.userId !== g.ownerUserId && !members.value.includes(a.userId)))
// Teamledare som inte är med föreslås, t.ex. när ett team fått en ny teamledare.
const missingLeads = computed(() => candidates.value.filter((a) => a.leads.length))

function add(id) {
  if (id && !members.value.includes(id)) members.value = [...members.value, id]
  pick.value = ''
}
// Lämna över till en annan funktionschef (v1.45.2). Allt i gruppen är kvar, och du blir vanlig medlem.
const managers = computed(() => accounts.value.filter((a) => a.isManager && a.userId !== g.ownerUserId))
const heir = ref('')
async function handOver() {
  const a = byId.value.get(heir.value)
  if (!a) return
  const ok = await confirmDialog({
    title: `Lämna över till ${a.name}?`,
    message: `${a.name} blir chef för ledningsgruppen och ser också punkterna som bara är till chefen. Du blir vanlig medlem. Allt i gruppen är kvar.`,
    confirmLabel: 'Lämna över',
  })
  if (!ok) {
    heir.value = ''
    return
  }
  busy.value = true
  try {
    await api.post('/api/leadership/owner', { userId: a.userId })
    toast(`${a.name} är nu chef för ledningsgruppen.`)
    await loadLeadership()
    emit('saved')
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
const remove = (id) => (members.value = members.value.filter((x) => x !== id))

async function save() {
  busy.value = true
  try {
    await api.put('/api/leadership/settings', { ...form, memberIds: members.value })
    await loadLeadership()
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
  <Modal title="Inställningar för ledningsgruppen" subtitle="Bara du som chef ser och ändrar inställningarna." width="900px" @close="emit('close')">
    <div class="lgs">
      <div class="stack">
        <section class="box stack">
          <h3>Mötet</h3>
          <label class="field">
            <span>Namn</span>
            <input v-model="form.name" class="input" maxlength="80" />
          </label>
          <div class="three">
            <label class="field">
              <span>Veckodag</span>
              <select v-model.number="form.meetingWeekday" class="input">
                <option v-for="d in WEEKDAYS" :key="d.id" :value="d.id">{{ d.label }}</option>
              </select>
            </label>
            <label class="field">
              <span>Börjar</span>
              <input v-model="form.startTime" class="input" type="time" step="300" />
            </label>
            <label class="field">
              <span>Slutar</span>
              <input v-model="form.endTime" class="input" type="time" step="300" />
            </label>
          </div>
          <label class="field">
            <span>Länk till mötet (frivillig)</span>
            <input v-model="form.meetingUrl" class="input" type="url" maxlength="500" placeholder="https://teams.microsoft.com/…" />
          </label>
          <label class="checkbox"><input v-model="form.skipHolidays" type="checkbox" /> Inget möte på helgdagar och klämdagar (då blir det veckan efter)</label>
        </section>
        <section class="box stack">
          <h3>Inskick och påminnelse</h3>
          <div class="two">
            <label class="field">
              <span>Sista dag att skicka in</span>
              <select v-model.number="form.deadlineDaysBefore" class="input">
                <option v-for="d in DAYS" :key="d.v" :value="d.v">{{ d.label }}</option>
              </select>
            </label>
            <label class="field">
              <span>Klockan</span>
              <input v-model="form.deadlineTime" class="input" type="time" step="300" />
            </label>
          </div>
          <label class="checkbox"><input v-model="form.reminderEnabled" type="checkbox" /> Påminn ledningsgruppen på Översikt</label>
          <template v-if="form.reminderEnabled">
            <div class="two">
              <label class="field">
                <span>Påminnelsen kommer</span>
                <select v-model.number="form.reminderDaysBefore" class="input">
                  <option v-for="d in DAYS" :key="d.v" :value="d.v">{{ d.label }}</option>
                </select>
              </label>
              <label class="field">
                <span>Klockan</span>
                <input v-model="form.reminderTime" class="input" type="time" step="300" />
              </label>
            </div>
            <label class="checkbox"><input v-model="form.reminderOnlyMissing" type="checkbox" /> Påminn bara dem som inte har skickat in något</label>
            <label class="checkbox"><input v-model="form.reminderOpenActions" type="checkbox" /> Påminn också den som har en åtgärd som inte är klar</label>
            <label class="field">
              <span>Text i påminnelsen</span>
              <input v-model="form.reminderText" class="input" maxlength="200" />
            </label>
          </template>
        </section>
      </div>
      <div class="stack">
        <section class="box stack">
          <h3>Medlemmar</h3>
          <p class="muted small">Bara medlemmarna ser agendan, anteckningarna, besluten och åtgärderna. Inte heller admin ser dem.</p>
          <ul class="members">
            <li v-if="owner"><span class="name">{{ owner.name }}</span><span class="muted small">Chef</span></li>
            <li v-for="m in memberRows" :key="m.id">
              <span class="name">{{ m.name }}</span><span class="muted small">{{ m.role }}</span>
              <span class="spacer" />
              <button type="button" class="btn ghost sm" :aria-label="`Ta bort ${m.name}`" @click="remove(m.id)">Ta bort</button>
            </li>
          </ul>
          <label class="field">
            <span>Lägg till person</span>
            <select v-model.number="pick" class="input" @change="add(pick)">
              <option value="">Välj konto …</option>
              <option v-for="a in candidates" :key="a.userId" :value="a.userId">{{ a.name }}{{ a.leads.length ? ` (teamledare ${a.leads.join(', ')})` : a.role ? ` (${a.role})` : '' }}</option>
            </select>
          </label>
          <label v-if="managers.length" class="field">
            <span>Lämna över till en annan funktionschef</span>
            <select v-model.number="heir" class="input" :disabled="busy" @change="handOver">
              <option value="">Välj konto …</option>
              <option v-for="a in managers" :key="a.userId" :value="a.userId">{{ a.name }}</option>
            </select>
          </label>
          <p v-if="missingLeads.length" class="notice small">
            <Icon name="info" :size="14" /> Teamledare som inte är med:
            <template v-for="(a, i) in missingLeads" :key="a.userId"
              >{{ i ? ', ' : ' ' }}<button type="button" class="link-btn" @click="add(a.userId)">{{ a.name }}</button></template
            >.
          </p>
        </section>
        <section class="box stack">
          <h3>Förslag från appen</h3>
          <p class="muted small">Appen föreslår punkter till agendan. Inget hamnar där av sig självt, och förslagen bygger bara på sådant som alla i ledningsgruppen redan ser.</p>
          <label class="checkbox limit">
            <input type="checkbox" :checked="form.suggestOverPercent > 0" @change="form.suggestOverPercent = $event.target.checked ? 105 : 0" />
            Team över
            <input v-model.number="form.suggestOverPercent" class="input sm num" type="number" min="1" max="300" :disabled="!form.suggestOverPercent" aria-label="Procent" /> %
            en kommande månad
          </label>
          <label class="checkbox"><input v-model="form.suggestMissingHours" type="checkbox" /> Uppdrag som saknar timmar de kommande tre månaderna</label>
          <label class="checkbox limit">
            <input type="checkbox" :checked="form.suggestAbsencePercent > 0" @change="form.suggestAbsencePercent = $event.target.checked ? 34 : 0" />
            Lediga över
            <input v-model.number="form.suggestAbsencePercent" class="input sm num" type="number" min="1" max="100" :disabled="!form.suggestAbsencePercent" aria-label="Procent" /> %
            i ett team samma vecka
          </label>
          <label class="checkbox limit">
            <input type="checkbox" :checked="form.suggestEolMonths > 0" @change="form.suggestEolMonths = $event.target.checked ? 9 : 0" />
            Teknik som går ur support inom
            <input v-model.number="form.suggestEolMonths" class="input sm num" type="number" min="1" max="36" :disabled="!form.suggestEolMonths" aria-label="Månader" /> mån
          </label>
        </section>
      </div>
    </div>
    <template #footer>
      <span class="spacer" />
      <button class="btn" type="button" @click="emit('close')">Avbryt</button>
      <button class="btn primary" type="button" :disabled="busy" @click="save">Spara</button>
    </template>
  </Modal>
</template>

<style scoped>
.lgs {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: var(--sp-4);
}
.lgs > * {
  min-width: 0;
}
.checkbox {
  align-items: flex-start;
  white-space: normal;
}
.checkbox input[type='checkbox'] {
  flex: none;
  margin-top: 2px;
}
.limit {
  align-items: center;
  flex-wrap: wrap;
}
.box {
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  padding: var(--sp-3) var(--sp-4);
}
h3 {
  font-size: var(--fs-lg);
  margin: 0;
}
.two {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: var(--sp-3);
}
.three {
  display: grid;
  grid-template-columns: 1.2fr 1fr 1fr;
  gap: var(--sp-3);
}
.members {
  list-style: none;
  margin: 0;
  padding: 0;
}
.members li {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 6px 0;
  border-top: 1px solid var(--border);
}
.members li:first-child {
  border-top: 0;
}
select.input {
  width: 100%;
  min-width: 0;
}
.members .name {
  font-weight: 600;
}
.limit .num {
  width: 64px;
}
@media (max-width: 767px) {
  .lgs,
  .two,
  .three {
    grid-template-columns: 1fr;
  }
}
</style>
