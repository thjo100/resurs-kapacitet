<script setup>
// Skapa uppgraderingsuppdrag (v1.9): för ett tekniskt val som är utgående eller inte längre supporteras skapas
// uppdrag i backloggen, ett per applikation, ett per team eller ett samlat. Finns redan ett uppgraderingsuppdrag
// för samma objekt kan applikationen kopplas dit i stället.
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { store, toast, toastError, loadPlanning, index } from '../store.js'
import { fmt } from '../utils/format.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import LifecycleChip from './LifecycleChip.vue'
import { optionLabel } from '../utils/lifecycle.js'

const props = defineProps({
  // Värdet (listvärdets id) som ska uppgraderas.
  optionId: { type: Number, required: true },
  // Fler värden att välja mellan, t.ex. alla som inte supporteras på en applikation.
  optionIds: { type: Array, default: () => [] },
  // Bara dessa applikationer är förvalda (från applikationssidan). Tomt = alla som saknar uppdrag.
  applicationIds: { type: Array, default: () => [] },
})
const emit = defineEmits(['close', 'done'])

const MODES = [
  ['app', 'Ett per applikation'],
  ['team', 'Ett per team'],
  ['one', 'Ett samlat'],
]
const PLACES = [
  ['top', 'Överst'],
  ['bottom', 'Sist'],
]

const rows = ref(null)
const currentId = ref(props.optionId)
const form = reactive({ target: '', mode: 'app', place: 'bottom', requester: '' })
const picked = ref(new Set())
const linked = ref(false)
const names = reactive({})
const objects = reactive({})
const estimates = reactive({})
const off = reactive({})
const busy = ref(false)

async function load() {
  try {
    rows.value = (await api.get('/api/applications/lifecycle')).rows
  } catch (e) {
    toastError(e)
    emit('close')
  }
}
load()

const row = computed(() => rows.value?.find((r) => r.optionId === currentId.value) ?? null)
const choices = computed(() => (rows.value ?? []).filter((r) => r.optionId === props.optionId || props.optionIds.includes(r.optionId)))

// Nytt värde: förval av mål och applikationer.
watch(
  row,
  (r) => {
    if (!r) return
    form.target = r.suggestedTarget ?? ''
    const open = r.applications.filter((a) => !a.assignmentIds.length)
    const pre = props.applicationIds.length ? open.filter((a) => props.applicationIds.includes(a.id)) : open
    picked.value = new Set(pre.map((a) => a.id))
    linked.value = false
    for (const o of [names, objects, estimates, off]) for (const k of Object.keys(o)) delete o[k]
  },
  { immediate: true },
)

const teamName = (id) => (id ? index.value?.teams.get(id)?.name : null) ?? 'Utan team'
const objectName = (id) => (id ? index.value?.objects.get(id)?.name : null) ?? null
const assignmentName = (id) => index.value?.assignments.get(id)?.name ?? row.value?.assignments.find((a) => a.id === id)?.name ?? 'ett uppdrag'
const activeObjects = computed(() => (store.planning?.objects ?? []).filter((o) => o.isActive))
const requesters = computed(() => [...new Set((store.planning?.assignments ?? []).map((a) => a.requester).filter(Boolean))].sort((a, b) => a.localeCompare(b, 'sv')))

// Applikationer som redan hör till ett uppgraderingsuppdrag för värdet.
const covered = computed(() => (row.value?.applications ?? []).filter((a) => a.assignmentIds.length))
const openApps = computed(() => (row.value?.applications ?? []).filter((a) => !a.assignmentIds.length))

// Ett uppgraderingsuppdrag i backloggen för samma objekt som en vald applikation: föreslå att koppla dit.
const suggestion = computed(() => {
  if (!row.value || form.mode === 'one') return null
  for (const asg of row.value.assignments) {
    const apps = openApps.value.filter((a) => picked.value.has(a.id) && a.objectId && a.objectId === asg.objectId)
    if (apps.length) return { assignment: asg, apps }
  }
  return null
})
const linkApps = computed(() => (linked.value && suggestion.value ? suggestion.value.apps : []))
const chosenApps = computed(() => openApps.value.filter((a) => picked.value.has(a.id) && !linkApps.value.includes(a)))

const label = computed(() => row.value?.label ?? '')
// Målet som det skrivs i namnen: "24" i fältet Node-version blir "Node-version 24".
const to = computed(() => (form.target.trim() ? optionLabel(row.value?.fieldName ?? '', form.target.trim()) : ''))
function defaultName(kind, apps, team) {
  if (kind === 'app') return to.value ? `Uppgradera ${apps[0].name} till ${to.value}` : `Uppgradera ${apps[0].name} från ${label.value}`
  if (kind === 'team') return to.value ? `${team}: uppgradera till ${to.value}` : `${team}: uppgradera ${label.value}`
  return to.value ? `Uppgradera till ${to.value}` : `Uppgradera ${label.value}`
}
const common = (apps) => {
  const ids = [...new Set(apps.map((a) => a.objectId ?? null))]
  return ids.length === 1 ? ids[0] : undefined
}

// Uppdragen som skapas, efter valt sätt.
const items = computed(() => {
  const apps = chosenApps.value
  let groups
  if (form.mode === 'app') groups = apps.map((a) => ({ key: `a${a.id}`, kind: 'app', apps: [a] }))
  else if (form.mode === 'team') {
    const byTeam = new Map()
    for (const a of apps) byTeam.set(a.teamId ?? 0, [...(byTeam.get(a.teamId ?? 0) ?? []), a])
    groups = [...byTeam].map(([teamId, list]) => ({ key: `t${teamId}`, kind: 'team', apps: list, team: teamName(teamId) }))
  } else groups = apps.length ? [{ key: 'one', kind: 'one', apps }] : []
  return groups.map((g) => {
    const shared = common(g.apps)
    const appEstimate = g.apps.reduce((s, a) => s + (parseInt(estimates[`a${a.id}`], 10) || 0), 0)
    const est = estimates[g.key] ?? (g.kind === 'app' ? '' : appEstimate ? String(appEstimate) : '')
    const objectId = objects[g.key] !== undefined ? objects[g.key] : (shared ?? null)
    return {
      ...g,
      name: names[g.key] ?? defaultName(g.kind, g.apps, g.team),
      teams: [...new Set(g.apps.map((a) => teamName(a.teamId)))].join(', '),
      objectId,
      mixed: shared === undefined,
      needsObject: shared === undefined && !objectId,
      est,
      hours: parseInt(est, 10) || 0,
      on: !off[g.key],
    }
  })
})
const chosen = computed(() => items.value.filter((i) => i.on))
const hours = computed(() => chosen.value.reduce((s, i) => s + i.hours, 0))
const problem = computed(() => {
  if (chosen.value.some((i) => !i.name.trim())) return 'Varje uppdrag behöver ett namn.'
  if (chosen.value.some((i) => i.needsObject)) return 'Välj objekt för uppdragen med applikationer i olika objekt.'
  if (!chosen.value.length && !linkApps.value.length) return 'Välj minst en applikation.'
  return null
})

function togglePicked(id) {
  const s = new Set(picked.value)
  s.has(id) ? s.delete(id) : s.add(id)
  picked.value = s
}

async function submit() {
  if (problem.value) return toast(problem.value, { type: 'error' })
  busy.value = true
  try {
    const res = await api.post('/api/applications/upgrades', {
      optionId: row.value.optionId,
      target: to.value || null,
      requester: form.requester.trim() || null,
      place: form.place,
      items: chosen.value.map((i) => ({ name: i.name.trim(), applicationIds: i.apps.map((a) => a.id), objectId: i.objectId, estimatedHours: i.hours })),
      linkAssignmentId: linkApps.value.length ? suggestion.value.assignment.id : null,
      linkApplicationIds: linkApps.value.map((a) => a.id),
    })
    await loadPlanning(store.planningYear ?? store.year, { silent: true })
    const n = res.created.length
    const where = form.place === 'top' ? 'överst' : 'sist'
    const linkedText = res.linkedApplicationIds.length ? `${res.linkedApplicationIds.length === 1 ? 'En applikation' : `${res.linkedApplicationIds.length} applikationer`} kopplades till ${assignmentName(res.linkedAssignmentId)}.` : ''
    const msg = n
      ? `${n === 1 ? 'Ett uppdrag' : `${n} uppdrag`} skapades och lades ${where} i backloggen.${linkedText ? ' ' + linkedText : ''}`
      : linkedText
    toast(msg, {
      type: 'success',
      timeout: 10000,
      action: {
        label: 'Ångra',
        fn: () => undo(res),
      },
    })
    emit('done', res)
    emit('close')
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function undo(res) {
  try {
    await api.post('/api/applications/upgrades/undo', {
      assignmentIds: res.created.map((a) => a.id),
      linkAssignmentId: res.linkedAssignmentId,
      linkApplicationIds: res.linkedApplicationIds,
    })
    await loadPlanning(store.planningYear ?? store.year, { silent: true })
    toast('Uppgraderingsuppdragen är borttagna.')
    emit('done', null)
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <Modal title="Skapa uppgraderingsuppdrag" width="880px" @close="emit('close')">
    <div v-if="!rows" class="skeleton" style="height: 240px" />
    <p v-else-if="!row" class="muted">Tekniken behöver inte uppgraderas längre, eller används inte av någon aktiv applikation.</p>
    <div v-else class="up stack">
      <div class="up-head">
        <LifecycleChip :value="label" :lifecycle="row.lifecycle" :text="row.text" />
        <span class="muted small">{{ row.text }} · {{ row.applications.length }} {{ row.applications.length === 1 ? 'applikation' : 'applikationer' }}</span>
        <span class="spacer" />
        <label v-if="choices.length > 1" class="field inline">
          <span class="sr-only">Teknik</span>
          <select v-model="currentId" class="input sm" aria-label="Teknik att uppgradera">
            <option v-for="c in choices" :key="c.optionId" :value="c.optionId">{{ c.label }}</option>
          </select>
        </label>
      </div>

      <div v-if="suggestion && !linked" class="notice">
        <Icon name="info" :size="16" class="icon" />
        <span class="grow">
          Det finns redan ett uppdrag i backloggen som kan gälla samma sak:
          <strong>{{ suggestion.assignment.name }}</strong>
          ({{ [objectName(suggestion.assignment.objectId), `${fmt(suggestion.assignment.estimatedHours)} h`].filter(Boolean).join(', ') }}).
        </span>
        <button type="button" class="btn sm" @click="linked = true">Koppla {{ suggestion.apps.map((a) => a.name).join(', ') }} dit</button>
      </div>
      <div v-if="linkApps.length" class="notice ok">
        <Icon name="check" :size="16" class="icon" />
        <span class="grow">
          {{ linkApps.map((a) => a.name).join(', ') }} kopplas till
          <strong>{{ suggestion.assignment.name }}</strong> och får inget eget uppdrag.
        </span>
        <button type="button" class="btn sm ghost" @click="linked = false">Ångra</button>
      </div>

      <div class="up-opts">
        <label class="field">
          <span>Uppgradera till</span>
          <input v-model="form.target" class="input" list="up-targets" maxlength="100" placeholder="t.ex. .NET 10" />
          <datalist id="up-targets">
            <option v-for="t in row.targets" :key="t" :value="t" />
          </datalist>
        </label>
        <div class="field">
          <span>Skapa</span>
          <div class="segmented" role="group" aria-label="Hur många uppdrag">
            <button v-for="[id, text] in MODES" :key="id" type="button" :aria-pressed="form.mode === id" @click="form.mode = id">{{ text }}</button>
          </div>
        </div>
      </div>

      <fieldset class="apps">
        <legend class="small muted">Applikationer</legend>
        <label v-for="a in openApps" :key="a.id" class="checkbox">
          <input type="checkbox" :checked="picked.has(a.id)" @change="togglePicked(a.id)" />
          {{ a.name }} <span class="faint xs">{{ teamName(a.teamId) }}</span>
        </label>
        <span v-for="a in covered" :key="`c${a.id}`" class="checkbox done" :title="`Har redan uppdraget ${assignmentName(a.assignmentIds[0])}`">
          <Icon name="check" :size="14" /> {{ a.name }} <span class="faint xs">har {{ assignmentName(a.assignmentIds[0]) }}</span>
        </span>
      </fieldset>

      <div v-if="items.length" class="table-wrap">
        <table class="table up-tbl">
          <thead>
            <tr>
              <th class="c-on"><span class="sr-only">Skapa</span></th>
              <th>Uppdrag</th>
              <th>Applikationer</th>
              <th>Objekt</th>
              <th>Team</th>
              <th class="num">Estimat</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="i in items" :key="i.key" :class="{ dim: !i.on }">
              <td class="c-on"><input type="checkbox" :checked="i.on" :aria-label="`Skapa ${i.name}`" @change="off[i.key] = !off[i.key]" /></td>
              <td><input class="input sm" :value="i.name" maxlength="160" :aria-label="`Namn på ${i.name}`" :disabled="!i.on" @input="names[i.key] = $event.target.value" /></td>
              <td class="small">{{ i.apps.map((a) => a.name).join(', ') }}</td>
              <td>
                <select
                  class="input sm"
                  :class="{ 'needs-obj': i.needsObject }"
                  :value="i.objectId ?? ''"
                  :disabled="!i.on"
                  :aria-label="`Objekt för ${i.name}`"
                  @change="objects[i.key] = $event.target.value ? Number($event.target.value) : null"
                >
                  <option value="">{{ i.mixed ? 'Välj objekt' : 'Inget objekt' }}</option>
                  <option v-for="o in activeObjects" :key="o.id" :value="o.id">{{ o.name }}</option>
                </select>
              </td>
              <td class="small">{{ i.teams }}</td>
              <td class="num">
                <input
                  class="input sm num est"
                  inputmode="numeric"
                  :value="i.est"
                  placeholder="0"
                  :disabled="!i.on"
                  :aria-label="`Estimat i timmar för ${i.name}`"
                  @input="estimates[i.key] = $event.target.value.replace(/[^0-9]/g, '')"
                />
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <p v-if="items.some((i) => i.mixed)" class="faint xs">
        Ett uppdrag hör till ett förvaltningsobjekt. När applikationerna hör till olika objekt behöver du välja ett.
      </p>

      <div class="up-opts">
        <div class="field">
          <span>Placera i backloggen</span>
          <div class="segmented" role="group" aria-label="Placera i backloggen">
            <button v-for="[id, text] in PLACES" :key="id" type="button" :aria-pressed="form.place === id" @click="form.place = id">{{ text }}</button>
          </div>
        </div>
        <label class="field">
          <span>Beställare</span>
          <input v-model="form.requester" class="input" list="up-requesters" maxlength="120" />
          <datalist id="up-requesters">
            <option v-for="r in requesters" :key="r" :value="r" />
          </datalist>
        </label>
      </div>
    </div>

    <template #footer>
      <span v-if="row" class="muted small grow">
        <template v-if="chosen.length">
          {{ chosen.length }} uppdrag · {{ fmt(hours) }} h<span class="long"> läggs i backloggen med status Backlogg och kopplas till applikationerna</span>.
        </template>
        <template v-else-if="linkApps.length">Inga nya uppdrag skapas.</template>
      </span>
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="button" class="btn primary" :disabled="busy || !row || !!problem" :title="problem ?? ''" @click="submit">
        {{ chosen.length ? `Skapa ${chosen.length} uppdrag` : 'Koppla' }}
      </button>
    </template>
  </Modal>
</template>

<style scoped>
.up-head {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}
.up-opts {
  display: flex;
  gap: var(--sp-4);
  flex-wrap: wrap;
  align-items: flex-end;
}
.up-opts > .field {
  min-width: 220px;
}
.apps {
  display: flex;
  flex-wrap: wrap;
  gap: 6px 16px;
  border: 0;
  padding: 0;
  margin: 0;
}
.apps legend {
  width: 100%;
  margin-bottom: 4px;
}
.apps .done {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: var(--text-muted);
}
.input.sm {
  height: 30px;
  font-size: var(--fs-table);
}
.up-tbl .input {
  width: 100%;
}
.up-tbl td {
  vertical-align: middle;
}
.up-tbl .c-on {
  width: 32px;
}
.up-tbl .est {
  width: 80px;
  text-align: right;
}
.up-tbl tr.dim td {
  color: var(--text-faint);
}
.needs-obj {
  border-color: var(--occ-near-bar);
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.grow {
  flex: 1;
  min-width: 0;
}
.field.inline {
  margin: 0;
}
@media (max-width: 767px) {
  /* Ett uppdrag per block: namnet överst, applikationerna under och objekt och estimat bredvid varandra. */
  .up-tbl thead,
  .up-tbl td:nth-child(5),
  .long {
    display: none;
  }
  .up-tbl,
  .up-tbl tbody {
    display: block;
  }
  .up-tbl tr {
    display: grid;
    grid-template-columns: 28px minmax(0, 1fr) 96px;
    grid-template-areas:
      'on name name'
      '. apps apps'
      '. obj est';
    gap: 6px 8px;
    padding: var(--sp-3) 0;
    border-bottom: 1px solid var(--border);
  }
  .up-tbl td {
    display: block;
    padding: 0;
    border: 0;
  }
  .up-tbl td:nth-child(1) {
    grid-area: on;
    align-self: center;
  }
  .up-tbl td:nth-child(2) {
    grid-area: name;
  }
  .up-tbl td:nth-child(3) {
    grid-area: apps;
  }
  .up-tbl td:nth-child(4) {
    grid-area: obj;
  }
  .up-tbl td:nth-child(6) {
    grid-area: est;
  }
  .up-tbl .input {
    width: 100%;
  }
}
</style>
