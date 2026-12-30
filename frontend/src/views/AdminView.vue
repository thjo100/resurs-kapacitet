<script setup>
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, index, isAdmin, canEdit, loadPlanning, toast, toastError, assignmentAllocatedTotal, resourceAllocated, thresholds } from '../store.js'
import { MONTHS, MONTH_NAMES, sum } from '../utils/calc.js'
import { fmt, fmtDate, OBJECT_TYPES, RESOURCE_TYPES, STATUS, STATUS_ORDER } from '../utils/format.js'
import { codeText } from '../utils/timecode.js'
import { responsibleBody, responsibleKey, responsibleOf, responsibleOptions } from '../utils/responsible.js'
import { currentPercent, nextChange, dateText, periodText } from '../utils/employment.js'
import CrudSection from '../components/CrudSection.vue'
import TimeCode from '../components/TimeCode.vue'
import UsersAdmin from '../components/UsersAdmin.vue'
import SsoSettings from '../components/SsoSettings.vue'
import WorkdaysSettings from '../components/WorkdaysSettings.vue'
import { dayFactors, exceptionsInYear, normalHours, plainWorkdaysInMonth } from '../utils/holidays.js'
import { monthHours } from '../utils/monthFactors.js'
import AutoWorkdaysDialog from '../components/AutoWorkdaysDialog.vue'
import { monthSummary } from '../utils/workdays.js'
import ApplicationFieldsAdmin from '../components/ApplicationFieldsAdmin.vue'
import FeedbackAdmin from '../components/FeedbackAdmin.vue'
import ContactsAdmin from '../components/ContactsAdmin.vue'
import SkillsAdmin from '../components/SkillsAdmin.vue'
import FocusAreasAdmin from '../components/FocusAreasAdmin.vue'
import ChecklistsAdmin from '../components/ChecklistsAdmin.vue'
import CompetencyImport from '../components/CompetencyImport.vue'
import ContactName from '../components/ContactName.vue'
import AssignmentDialog from '../components/AssignmentDialog.vue'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()

const tabs = computed(() =>
  [
    isAdmin.value && { id: 'resurser', label: 'Resurser', icon: 'user' },
    isAdmin.value && { id: 'team', label: 'Team', icon: 'users' },
    isAdmin.value && { id: 'objekt', label: 'Objekt & projekt', icon: 'folder' },
    canEdit.value && { id: 'uppdrag', label: 'Uppdrag', icon: 'briefcase' },
    canEdit.value && { id: 'kontaktpersoner', label: 'Kontaktpersoner', icon: 'contact' },
    canEdit.value && { id: 'kompetenser', label: 'Kompetenser', icon: 'tag' },
    canEdit.value && { id: 'fokusomraden', label: 'Fokusområden', icon: 'target' },
    isAdmin.value && { id: 'checklistor', label: 'Checklistor', icon: 'check' },
    isAdmin.value && { id: 'applikationsfalt', label: 'Applikationsfält', icon: 'list' },
    isAdmin.value && { id: 'forslag', label: 'Förslag', icon: 'lightbulb', count: store.feedbackNew },
    isAdmin.value && { id: 'anvandare', label: 'Användare', icon: 'key' },
    isAdmin.value && { id: 'installningar', label: 'Inställningar', icon: 'settings' },
    isAdmin.value && { id: 'import', label: 'Import & export', icon: 'upload' },
  ].filter(Boolean),
)
const tab = computed(() => {
  const t = String(route.params.tab || '')
  return tabs.value.some((x) => x.id === t) ? t : tabs.value[0]?.id
})
const go = (id) => router.replace({ name: 'admin', params: { tab: id } })

const p = computed(() => store.planning)
const year = computed(() => store.planningYear ?? store.year)
const refresh = () => loadPlanning(year.value, { silent: true })

const teamOptions = () => (p.value?.teams ?? []).map((t) => ({ value: t.id, label: t.name }))
const objectOptions = () => (p.value?.objects ?? []).map((o) => ({ value: o.id, label: o.name }))
const enumOptions = (map) => Object.entries(map).map(([value, label]) => ({ value, label }))

// ---------- Resurser ----------
const resourceColumns = [
  { key: 'name', label: 'Namn' },
  { key: 'teamId', label: 'Team', format: (r) => index.value?.teams.get(r.teamId)?.name ?? '–' },
  { key: 'role', label: 'Roll', format: (r) => r.role ?? '–' },
  { key: 'type', label: 'Typ', format: (r) => RESOURCE_TYPES[r.type] },
  { key: 'capacityPerMonth', label: 'Kapacitet', class: 'num', format: (r) => (r.capacityPerMonth ? `${r.capacityPerMonth} h` : 'Standard') },
  // Graden som gäller i dag. Perioder (v1.15) visas i verktygstipset på cellen.
  { key: 'employmentPercent', label: 'Syss.', class: 'num', format: (r) => `${currentPercent(r.employmentPercent, r.employmentPeriods)} %` },
  { key: 'cap', label: 'Planerbart (år)', class: 'num', format: (r) => `${fmt(sum(r.capacity))} h` },
  { key: 'period', label: 'Period', format: (r) => (r.startDate || r.endDate ? `${r.startDate ? fmtDate(r.startDate) : '…'} – ${r.endDate ? fmtDate(r.endDate) : '…'}` : 'Tillsvidare') },
  { key: 'isActive', label: 'Aktiv', format: (r) => (r.isActive ? 'Ja' : 'Nej') },
]
const resourceFields = [
  { key: 'name', label: 'Namn', required: true },
  { key: 'teamId', label: 'Team', type: 'select', options: teamOptions, nullable: true, nullLabel: '– Utan team –' },
  { key: 'role', label: 'Roll / kompetens', placeholder: 'T.ex. Systemutvecklare' },
  { key: 'type', label: 'Typ', type: 'select', options: enumOptions(RESOURCE_TYPES), default: 'Intern' },
  { key: 'capacityPerMonth', label: 'Kapacitet h/mån vid 100 %', type: 'number', min: 0, max: 400, hint: 'Lämna tomt för standardkapacitet (Inställningar).' },
  { key: 'employmentPercent', label: 'Ordinarie sysselsättningsgrad %', type: 'number', min: 0, max: 100, default: 100 },
  {
    key: 'employmentPeriods',
    label: 'Perioder med annan sysselsättningsgrad',
    type: 'employment',
    props: (item, data) => ({
      ordinary: Number(data.employmentPercent ?? 100) || 0,
      resource: { capacityPerMonth: data.capacityPerMonth === '' ? null : data.capacityPerMonth, startDate: data.startDate || null, endDate: data.endDate || null },
      settings: p.value?.settings ?? null,
      year: year.value,
      absences: item?.absences ?? [],
      baseline: item?.capacity ?? null,
      planned: item ? resourceAllocated(item.id) : null,
      thresholds: thresholds.value ?? null,
    }),
  },
  { key: 'startDate', label: 'Startdatum', type: 'date' },
  { key: 'endDate', label: 'Slutdatum', type: 'date', hint: 'Kapaciteten blir 0 utanför perioden.' },
  { key: 'notes', label: 'Kommentar', type: 'textarea' },
  { key: 'isActive', label: 'Aktiv', type: 'checkbox', default: true },
]
// Verktygstips för kolumnen Syss.: ordinarie grad, perioderna och nästa ändring (v1.15).
function employmentTitle(r) {
  const periods = r.employmentPeriods ?? []
  if (!periods.length) return `Ordinarie ${r.employmentPercent} %`
  const next = nextChange(r.employmentPercent, periods)
  return [
    `Ordinarie ${r.employmentPercent} %`,
    ...periods.map((x) => periodText(x) + (x.note ? ` (${x.note})` : '')),
    next ? `Nästa ändring: ${next.percent} % från ${dateText(next.date)}` : null,
  ]
    .filter(Boolean)
    .join('\n')
}
const resourceDelete = (r) => {
  const rows = index.value?.allocByResource.get(r.id)?.length ?? 0
  return `${r.name} tas bort${rows ? ` tillsammans med ${rows} uppdragsrader och alla deras timmar` : ''}. Tips: markera som inaktiv i stället för att behålla historiken.`
}

// ---------- Team ----------
const teamColumns = [
  { key: 'name', label: 'Namn' },
  { key: 'lead', label: 'Teamledare', format: (t) => t.lead ?? '–' },
  { key: 'count', label: 'Resurser', class: 'num', format: (t) => p.value?.resources.filter((r) => r.teamId === t.id && r.isActive).length ?? 0 },
  { key: 'description', label: 'Beskrivning', format: (t) => t.description ?? '' },
  { key: 'isActive', label: 'Aktiv', format: (t) => (t.isActive ? 'Ja' : 'Nej') },
]
const teamFields = [
  { key: 'name', label: 'Namn', required: true },
  { key: 'lead', label: 'Teamledare', type: 'contact', maxlength: 100, extra: () => (p.value?.resources ?? []).filter((r) => r.isActive).map((r) => r.name) },
  { key: 'description', label: 'Beskrivning', type: 'textarea' },
  { key: 'color', label: 'Färg', type: 'color', default: '#4f6bed' },
  { key: 'sortOrder', label: 'Sorteringsordning', type: 'number' },
  { key: 'isActive', label: 'Aktivt', type: 'checkbox', default: true },
]

// ---------- Objekt ----------
const objectColumns = [
  { key: 'name', label: 'Namn' },
  { key: 'type', label: 'Typ', format: (o) => OBJECT_TYPES[o.type] },
  { key: 'owner', label: 'Ägare / förvaltningsledare', format: (o) => o.owner ?? '–' },
  { key: 'responsible', label: 'Ansvarig', format: (o) => responsibleOf(o, index.value?.teams, index.value?.resources)?.name ?? '–' },
  { key: 'timeCode', label: 'Grund-tidkod', format: (o) => (o.timeCode ? codeText(o.timeCode) : '–') },
  { key: 'budget', label: 'Budget h/år', class: 'num', format: (o) => (o.budgetHoursPerYear ? fmt(o.budgetHoursPerYear) : '–') },
  {
    key: 'alloc',
    label: `Planerat ${year.value}`,
    class: 'num',
    format: (o) => fmt(sum((p.value?.assignments ?? []).filter((a) => a.objectId === o.id).map((a) => sum((index.value.allocByAssignment.get(a.id) ?? []).map((x) => sum(x.hours)))))),
  },
  { key: 'isActive', label: 'Aktiv', format: (o) => (o.isActive ? 'Ja' : 'Nej') },
]
const objectFields = [
  { key: 'name', label: 'Namn', required: true },
  { key: 'type', label: 'Typ', type: 'select', options: enumOptions(OBJECT_TYPES), default: 'Forvaltning' },
  { key: 'owner', label: 'Objektägare / förvaltningsledare', type: 'contact' },
  // Ansvarigt team eller ansvarig resurs (v1.36): ett val i listan, aldrig båda.
  {
    key: 'responsible',
    label: 'Ansvarigt team eller resurs',
    type: 'select',
    nullable: true,
    nullLabel: '– Ingen ansvarig –',
    options: (item, data) => responsibleOptions(p.value?.teams, p.value?.resources, data.responsible),
    toForm: responsibleKey,
    toBody: responsibleBody,
    hint: 'Antingen ett team eller en resurs. Visas på objektets uppdrag.',
  },
  { key: 'budgetHoursPerYear', label: 'Budget timmar/år', type: 'number', min: 0 },
  // Grund-tidkod (v1.12). En helt tom kod skickas så att den kan tas bort.
  {
    key: 'timeCode',
    label: 'Grund-tidkod, valfri',
    type: 'timecode',
    hint: 'Gäller för uppdragen i objektet som inte har en egen tidkod. Där visas den märkt med objektet.',
  },
  { key: 'description', label: 'Beskrivning', type: 'textarea' },
  { key: 'color', label: 'Färg', type: 'color', default: '#0f9d8a' },
  { key: 'isActive', label: 'Aktivt', type: 'checkbox', default: true },
]

// ---------- Uppdrag ----------
const asgDlg = reactive({ open: false, assignment: null })
const assignmentColumns = [
  { key: 'priority', label: 'Prio', class: 'num' },
  { key: 'name', label: 'Uppdrag' },
  { key: 'objectId', label: 'Objekt', format: (a) => index.value?.objects.get(a.objectId)?.name ?? '–' },
  { key: 'status', label: 'Status', format: (a) => STATUS[a.status] },
  { key: 'estimatedHours', label: 'Estimat', class: 'num', format: (a) => fmt(a.estimatedHours) },
  { key: 'allocated', label: 'Fördelat', class: 'num', format: (a) => fmt(assignmentAllocatedTotal(a)) },
  { key: 'remaining', label: 'Kvar', class: 'num', format: (a) => fmt(a.estimatedHours - assignmentAllocatedTotal(a)) },
  { key: 'requester', label: 'Beställare', format: (a) => a.requester ?? '–' },
]
const sortedAssignments = computed(() =>
  [...(p.value?.assignments ?? [])].sort((a, b) => STATUS_ORDER.indexOf(a.status) - STATUS_ORDER.indexOf(b.status) || a.priority - b.priority),
)

// ---------- Användare ----------
const users = ref([])
async function loadUsers() {
  if (!isAdmin.value) return
  try {
    users.value = await api.get('/api/users')
  } catch (e) {
    toastError(e)
  }
}
watch(tab, (t) => t === 'anvandare' && loadUsers(), { immediate: true })
// ---------- Inställningar ----------
const settings = reactive({})
watch(
  () => p.value?.settings,
  (s) => s && Object.assign(settings, JSON.parse(JSON.stringify(s))),
  { immediate: true },
)
async function saveSettings() {
  try {
    await api.put('/api/settings', { ...settings, monthFactors: settings.monthFactors.map(Number) })
    await refresh()
    toast('Inställningarna sparades.', { type: 'success' })
  } catch (e) {
    toastError(e)
  }
}
// Avvikande arbetsdagar (v1.35): året som visas i kortet, och hur mycket dagarna drar ner per månad bredvid
// månadsfaktorerna. Gul när båda drar ner samma månad (appen räknar då bara med det lägsta).
const wdYear = ref(store.year)
watch(
  () => store.year,
  (y) => (wdYear.value = y),
)
const wdMonths = computed(() => {
  void store.workdaysVersion
  const list = monthSummary(exceptionsInYear(wdYear.value), wdYear.value, normalHours(), (settings.monthFactors ?? []).map(Number))
  return new Map(list.map((m) => [m.month - 1, m]))
})
const wdHint = (m) => `−${String(Math.round((1 - m.factor) * 1000) / 10).replace('.', ',')} %`
const wdTitle = (m) =>
  `Avvikande arbetsdagar ${wdYear.value}: ${m.text} (${wdHint(m)}).` +
  (m.overlap ? ' Månadsfaktorn drar också ner. Appen räknar bara med det lägsta, så inget dras av två gånger.' : '')
const exampleBase = computed(() => ((settings.standardCapacity ?? 160) * (settings.planningCeilingPercent ?? 90)) / 100)
const exampleCapacity = computed(() => Math.round(exampleBase.value))
// Arbetsdagar automatiskt (v1.47): arbetsdagarna och timmarna för en heltid det år som visas, med klämdagarna.
const wdDayFactors = computed(() => {
  void store.workdaysVersion
  return dayFactors(wdYear.value)
})
const wdWorkdays = computed(() => Array.from({ length: 12 }, (_, i) => plainWorkdaysInMonth(wdYear.value, i + 1)))
// Månaden med minst och mest arbetsdagar, för bannern.
const wdSpread = computed(() => {
  const name = (i) => MONTH_NAMES[i].charAt(0).toUpperCase() + MONTH_NAMES[i].slice(1)
  const days = wdWorkdays.value
  const few = days.indexOf(Math.min(...days))
  const many = days.indexOf(Math.max(...days))
  return { few: { name: name(few), days: days[few] }, many: { name: name(many).toLowerCase(), days: days[many] } }
})
const wdAverage = computed(() => wdWorkdays.value.reduce((a, b) => a + b, 0) / 12)
const factorHours = computed(() =>
  monthHours(exampleBase.value, settings.monthFactors ?? [], wdYear.value, !!settings.autoWorkdays, wdDayFactors.value),
)
const autoDialog = ref(false)
const autoBusy = ref(false)
async function applyAutoWorkdays(factors) {
  autoBusy.value = true
  try {
    await api.put('/api/settings', { autoWorkdays: true, monthFactors: factors })
    await refresh()
    autoDialog.value = false
    toast('Arbetsdagarna räknas nu automatiskt.', { type: 'success' })
  } catch (e) {
    toastError(e)
  } finally {
    autoBusy.value = false
  }
}

// ---------- Import / export ----------
const imp = reactive({ text: '', year: year.value, result: null, busy: false })
async function runImport(dryRun) {
  imp.busy = true
  try {
    imp.result = await api.post('/api/import/planning', { year: Number(imp.year), text: imp.text, dryRun })
    if (!dryRun) {
      await refresh()
      toast(`Importen klar: ${imp.result.rows} rader, ${fmt(imp.result.hours)} h.`, { type: 'success' })
    }
  } catch (e) {
    toastError(e)
  } finally {
    imp.busy = false
  }
}

// JSON-import (hela verksamhetsdatan). Torrkörning först, sedan spara.
const demoMode = import.meta.env.VITE_DEMO === 'true'
const jimp = reactive({ text: '', fileName: '', result: null, busy: false })
async function pickJson(ev) {
  const f = ev.target.files?.[0]
  if (!f) return
  jimp.text = await f.text()
  jimp.fileName = f.name
  jimp.result = null
  ev.target.value = ''
}
async function runJsonImport(dryRun) {
  jimp.busy = true
  try {
    jimp.result = await api.postText(`/api/import/json?dryRun=${dryRun}`, jimp.text)
    if (jimp.result.applied) {
      await refresh()
      toast('JSON-importen är klar.', { type: 'success' })
    }
  } catch (e) {
    jimp.result = null
    toastError(e)
  } finally {
    jimp.busy = false
  }
}
const copy = reactive({ from: year.value, to: year.value + 1, overwrite: false })
async function copyYear() {
  try {
    const r = await api.post('/api/allocations/copy-year', { fromYear: Number(copy.from), toYear: Number(copy.to), overwrite: copy.overwrite })
    toast(`Kopierade ${fmt(r.copiedHours)} h från ${copy.from} till ${copy.to}.`, { type: 'success' })
    await refresh()
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="page wide">
    <div class="page-head">
      <div>
        <h1>Admin</h1>
        <p class="sub">Hantera resurser, team, objekt, uppdrag, kontaktpersoner, kompetenser, fokusområden och användare.</p>
      </div>
    </div>

    <nav class="tabs" role="tablist" aria-label="Adminsektioner">
      <button v-for="t in tabs" :key="t.id" role="tab" class="tab" :aria-selected="tab === t.id" @click="go(t.id)">
        <Icon :name="t.icon" :size="16" /> {{ t.label }}
        <span v-if="t.count" class="tab-count" :aria-label="`${t.count} nya`">{{ t.count }}</span>
      </button>
    </nav>

    <div v-if="!p" class="skeleton" style="height: 300px; border-radius: 10px" />

    <template v-else>
      <CrudSection
        v-if="tab === 'resurser'"
        title="Resurser"
        singular="Resurs"
        endpoint="/api/resources"
        :items="p.resources"
        :columns="resourceColumns"
        :fields="resourceFields"
        :delete-message="resourceDelete"
        description="Frånvaro och avvikande kapacitet per månad anges direkt i planeringen (klicka på kapacitetsraden). Där kan planerare också ändra sysselsättningen för en period."
        @changed="refresh"
      >
        <template #cell-employmentPercent="{ item }">
          <span class="emp-cell" :title="employmentTitle(item)">
            {{ currentPercent(item.employmentPercent, item.employmentPeriods) }} %
            <Icon v-if="item.employmentPeriods?.length" name="calendar" :size="12" class="faint" />
          </span>
        </template>
      </CrudSection>
      <CrudSection v-else-if="tab === 'team'" title="Team" singular="Team" endpoint="/api/teams" :items="p.teams" :columns="teamColumns" :fields="teamFields" :delete-message="(t) => `${t.name} tas bort. Resurserna ligger kvar utan team.`" @changed="refresh">
        <template #cell-lead="{ item }"><ContactName :name="item.lead ?? ''" /></template>
      </CrudSection>
      <CrudSection v-else-if="tab === 'objekt'" title="Förvaltningsobjekt & projekt" singular="Objekt" endpoint="/api/objects" :items="p.objects" :columns="objectColumns" :fields="objectFields" :delete-message="(o) => `${o.name} tas bort. Uppdragen ligger kvar utan objekt.`" @changed="refresh">
        <template #cell-timeCode="{ item }">
          <TimeCode v-if="item.timeCode" :code="item.timeCode" />
          <span v-else class="faint">–</span>
        </template>
        <template #cell-owner="{ item }"><ContactName :name="item.owner ?? ''" /></template>
      </CrudSection>
      <CrudSection
        v-else-if="tab === 'uppdrag'"
        title="Uppdrag"
        singular="Uppdrag"
        endpoint="/api/assignments"
        :items="sortedAssignments"
        :columns="assignmentColumns"
        :custom-edit="(a) => Object.assign(asgDlg, { open: true, assignment: a })"
        :delete-message="(a) => `${a.name} tas bort tillsammans med alla fördelade timmar.`"
        @changed="refresh"
      >
        <template #cell-requester="{ item }"><ContactName :name="item.requester ?? ''" /></template>
      </CrudSection>
      <ContactsAdmin v-else-if="tab === 'kontaktpersoner'" />
      <SkillsAdmin v-else-if="tab === 'kompetenser'" />
      <FocusAreasAdmin v-else-if="tab === 'fokusomraden'" />
      <ChecklistsAdmin v-else-if="tab === 'checklistor'" />
      <UsersAdmin v-else-if="tab === 'anvandare'" :users="users" @changed="loadUsers" />
      <ApplicationFieldsAdmin v-else-if="tab === 'applikationsfalt'" />
      <FeedbackAdmin v-else-if="tab === 'forslag'" />

      <div v-else-if="tab === 'installningar'" class="stack">
      <section class="card">
        <header class="card-head"><h3>Inställningar</h3></header>
        <form class="card-body stack" @submit.prevent="saveSettings">
          <div class="form-grid">
            <label class="field"><span>Organisation</span><input v-model="settings.organizationName" class="input" /></label>
            <label class="field"><span>Standardkapacitet (h/mån vid 100 %)</span><input v-model.number="settings.standardCapacity" class="input num" type="number" min="0" max="400" /></label>
            <label class="field"><span>Planeringstak (% av kapacitet)</span><input v-model.number="settings.planningCeilingPercent" class="input num" type="number" min="10" max="100" /></label>
          </div>
          <p class="muted small">Planerbar tid för en heltidsresurs: {{ settings.standardCapacity }} h × {{ settings.planningCeilingPercent }} % = <strong>{{ exampleCapacity }} h/mån</strong> (före månadsfaktor). Taket ger utrymme för möten, administration och kompetensutveckling.</p>

          <template v-if="settings.autoWorkdays">
            <div class="row wrap">
              <h4 class="sub-h">Arbetsdagar och semester</h4>
              <div class="year-nav" role="group" aria-label="År">
                <button type="button" class="btn icon sm" aria-label="Föregående år" @click="wdYear--"><Icon name="chevron-left" :size="14" /></button>
                <strong class="num">{{ wdYear }}</strong>
                <button type="button" class="btn icon sm" aria-label="Nästa år" @click="wdYear++"><Icon name="chevron-right" :size="14" /></button>
              </div>
            </div>
            <p class="muted small">Arbetsdagarna räknas fram för varje år. Fyll i hur stor del av tiden som är kvar efter semester och ledighet, t.ex. 0,25 i juli. Det gäller alla år.</p>
          </template>
          <template v-else>
            <h4 class="sub-h">Månadsfaktorer</h4>
            <p class="muted small">Andel av normal kapacitet per månad, t.ex. 0,25 i juli för semester.</p>
            <div class="auto-banner">
              <div class="grow">
                <strong>Låt appen räkna arbetsdagarna</strong>
                <p class="muted small">
                  {{ wdSpread.few.name }} {{ wdYear }} har {{ wdSpread.few.days }} arbetsdagar och {{ wdSpread.many.name }} {{ wdSpread.many.days }}, men i dag får de samma timmar. Appen kan räkna in
                  röda dagar själv varje år. Då fyller du bara i semester och ledighet, och behöver inte göra om det vid årsskiftet.
                </p>
              </div>
              <button type="button" class="btn primary" @click="autoDialog = true">Visa förslag</button>
            </div>
          </template>
          <div class="factors">
            <label v-for="(m, i) in MONTHS" :key="m" class="field">
              <span>{{ m }}</span>
              <small v-if="settings.autoWorkdays" class="wd-days num" :class="{ lo: wdWorkdays[i] < wdAverage - 0.5 }" :title="`${wdWorkdays[i]} arbetsdagar ${wdYear}`">{{ wdWorkdays[i] }} dagar</small>
              <input v-model.number="settings.monthFactors[i]" class="input num" type="number" step="0.05" min="0" max="2" :aria-label="settings.autoWorkdays ? `Semester och ledighet ${m}` : `Månadsfaktor ${m}`" />
              <small class="faint num">{{ factorHours[i] }} h</small>
              <small v-if="wdMonths.get(i)" class="wd-hint" :class="{ overlap: wdMonths.get(i).overlap }" :title="wdTitle(wdMonths.get(i))">
                <Icon v-if="wdMonths.get(i).overlap" name="alert" :size="12" /> {{ wdHint(wdMonths.get(i)) }}
              </small>
            </label>
          </div>
          <p v-if="settings.autoWorkdays" class="muted small">
            Timmar för en heltid {{ wdYear }}: {{ settings.standardCapacity }} h × {{ settings.planningCeilingPercent }} % × arbetsdagar / {{ String(Math.round(wdAverage * 10) / 10).replace('.', ',') }} × semester.
            Klämdagar och förkortade dagar läggs in under Avvikande arbetsdagar nedan. Appen räknar med det lägsta av semesterfaktorn och de kända dagarna, så samma ledighet dras inte av två gånger.
          </p>
          <p v-else class="muted small">Timmar för en heltid {{ wdYear }}. Klämdagar och förkortade arbetsdagar läggs in under Avvikande arbetsdagar nedan. Appen räknar med det lägsta av månadsfaktorn och de kända dagarna, så samma ledighet dras inte av två gånger.</p>
          <label v-if="settings.autoWorkdays" class="checkbox"><input v-model="settings.autoWorkdays" type="checkbox" /> Räkna arbetsdagarna automatiskt</label>

          <h4 class="sub-h">Färgtrösklar för beläggning</h4>
          <div class="form-grid">
            <label class="field"><span>Ledigt under (%)</span><input v-model.number="settings.thresholdLow" class="input num" type="number" /></label>
            <label class="field"><span>Bra upp till (%)</span><input v-model.number="settings.thresholdHigh" class="input num" type="number" /></label>
            <label class="field"><span>Överbelagd upp till (%)</span><input v-model.number="settings.thresholdCritical" class="input num" type="number" /></label>
            <label class="field"><span>Spara ändringslogg (månader)</span><input v-model.number="settings.changeLogRetentionMonths" class="input num" type="number" min="1" max="120" /></label>
          </div>
          <label class="checkbox"><input v-model="settings.requireLoginToView" type="checkbox" /> Kräv inloggning även för att se planeringen</label>
          <div><button class="btn primary" type="submit">Spara inställningar</button></div>
        </form>
      </section>
      <WorkdaysSettings v-model:year="wdYear" :month-factors="(settings.monthFactors ?? []).map(Number)" @saved="refresh" />
      <AutoWorkdaysDialog
        v-if="autoDialog"
        :factors="(settings.monthFactors ?? []).map(Number)"
        :year="wdYear"
        :base="exampleBase"
        :days="wdDayFactors"
        :busy="autoBusy"
        @close="autoDialog = false"
        @apply="applyAutoWorkdays"
      />
      <SsoSettings />
      </div>

      <div v-else-if="tab === 'import'" class="io">
        <section class="card">
          <header class="card-head"><Icon name="upload" :size="16" /><h3>Importera från Excel</h3></header>
          <div class="card-body stack">
            <p class="muted small">
              Markera raderna i Excel (inklusive rubrikraden <code>Resurs | Tillhörighet | Uppdrag | Förvaltningsobjekt/Projekt | JAN … DEC</code>), kopiera och klistra in nedan.
              Saknade team, resurser, objekt och uppdrag skapas automatiskt. Befintliga timmar för samma resurs och uppdrag skrivs över för valt år.
            </p>
            <div class="row wrap">
              <label class="field" style="width: 120px"><span>År</span><input v-model.number="imp.year" class="input num" type="number" /></label>
            </div>
            <textarea v-model="imp.text" class="input mono" rows="10" placeholder="Klistra in från Excel här…" />
            <div class="row wrap">
              <button class="btn" :disabled="!imp.text || imp.busy" @click="runImport(true)">Förhandsgranska</button>
              <button class="btn primary" :disabled="!imp.result || imp.result.applied || !imp.result.rows || imp.busy" @click="runImport(false)">Importera</button>
            </div>
            <div v-if="imp.result" class="result" :class="{ ok: imp.result.applied }">
              <strong>{{ imp.result.applied ? '✓ Importerat' : 'Förhandsgranskning' }}:</strong>
              {{ imp.result.rows }} rader, {{ imp.result.cells }} celler ändras, {{ fmt(imp.result.hours) }} h totalt.
              <ul>
                <li v-if="imp.result.newTeams.length">Nya team: {{ imp.result.newTeams.join(', ') }}</li>
                <li v-if="imp.result.newResources.length">Nya resurser: {{ imp.result.newResources.join(', ') }}</li>
                <li v-if="imp.result.newObjects.length">Nya objekt: {{ imp.result.newObjects.join(', ') }}</li>
                <li v-if="imp.result.newAssignments.length">Nya uppdrag: {{ imp.result.newAssignments.join(', ') }}</li>
              </ul>
              <ul v-if="imp.result.errors.length" class="errors">
                <li v-for="(e, i) in imp.result.errors" :key="i">{{ e }}</li>
              </ul>
            </div>
          </div>
        </section>

        <div class="stack">
          <section class="card">
            <header class="card-head"><Icon name="layers" :size="16" /><h3>Importera uppdragsmatrisen</h3></header>
            <div class="card-body stack">
              <p class="muted small">
                Teamens uppdragsmatriser (Applikation, Ramverk, … , ProjKod, VHTKod, SpecKod) läses in i applikationsregistret. Kolumnerna kopplas och
                allt provkörs innan något sparas. Raderna kopplas till uppdraget som har samma tidkod.
              </p>
              <div><RouterLink class="btn" to="/applikationer/importera"><Icon name="upload" :size="16" /> Importera uppdragsmatrisen</RouterLink></div>
            </div>
          </section>
          <section v-if="!demoMode" class="card">
            <header class="card-head"><Icon name="upload" :size="16" /><h3>Importera JSON</h3></header>
            <div class="card-body stack">
              <p class="muted small">
                Hela verksamhetsdatan (team, resurser, objekt, uppdrag med tidkoder, applikationer, kontaktpersoner, fördelning och
                kompetensmatrisen). Poster matchas på namn och uppdateras
                eller skapas, inget raderas.
                Fungerar på filen från <em>Exportera → Verksamhetsdata (JSON)</em>. Ett fel i filen betyder att ingenting sparas.
              </p>
              <input type="file" accept=".json,application/json" @change="pickJson" />
              <textarea v-model="jimp.text" class="input mono" rows="6" placeholder="…eller klistra in JSON här" @input="jimp.result = null" />
              <div class="row wrap">
                <button class="btn" :disabled="!jimp.text || jimp.busy" @click="runJsonImport(true)">Förhandsgranska</button>
                <button class="btn primary" :disabled="!jimp.result || jimp.result.applied || jimp.result.errors.length || jimp.busy" @click="runJsonImport(false)">Importera</button>
              </div>
              <div v-if="jimp.result" class="result" :class="{ ok: jimp.result.applied }">
                <strong>{{ jimp.result.applied ? '✓ Importerat' : 'Förhandsgranskning' }}:</strong>
                nya team {{ jimp.result.newTeams }}, resurser {{ jimp.result.newResources }}, objekt {{ jimp.result.newObjects }},
                uppdrag {{ jimp.result.newAssignments }}, applikationer {{ jimp.result.newApplications ?? 0 }}, kontaktpersoner {{ jimp.result.newContacts ?? 0 }}, fördelningsrader {{ jimp.result.newAllocations }};
                {{ fmt(jimp.result.hours) }} h i filen.
                <ul v-if="jimp.result.errors.length" class="errors">
                  <li v-for="(e, i) in jimp.result.errors" :key="i">{{ e }}</li>
                </ul>
              </div>
            </div>
          </section>
          <CompetencyImport />
          <section class="card">
            <header class="card-head"><Icon name="download" :size="16" /><h3>Exportera</h3></header>
            <div class="card-body stack">
              <a v-if="!demoMode" class="btn" :href="`/api/export/dataset.json?year=${year}`"><Icon name="database" :size="16" /> Verksamhetsdata (JSON)</a>
              <a class="btn" :href="`/api/export/planning.csv?year=${year}`"><Icon name="table" :size="16" /> Planering {{ year }} (Excel-format)</a>
              <a class="btn" :href="`/api/export/assignments.csv?year=${year}`"><Icon name="briefcase" :size="16" /> Uppdragssammanställning {{ year }}</a>
              <a class="btn" href="/api/export/applications.csv"><Icon name="layers" :size="16" /> Applikationsregistret (uppdragsmatrisen)</a>
              <a class="btn" href="/api/admin/backup"><Icon name="database" :size="16" /> Säkerhetskopia av databasen</a>
              <p class="muted small">
                Säkerhetskopian är hela databasen och kontrolleras innan den laddas ner. Den läses tillbaka på servern,
                se README › Säkerhetskopior och återställning. Verksamhetsdata (JSON) är ingen säkerhetskopia: där saknas
                bland annat användare, frånvaro, kompetensplaner och medarbetarsamtal.
              </p>
            </div>
          </section>
          <section class="card">
            <header class="card-head"><Icon name="copy" :size="16" /><h3>Kopiera plan till annat år</h3></header>
            <div class="card-body stack">
              <div class="row wrap">
                <label class="field" style="width: 100px"><span>Från</span><input v-model.number="copy.from" class="input num" type="number" /></label>
                <Icon name="arrow-right" :size="16" style="margin-top: 18px" />
                <label class="field" style="width: 100px"><span>Till</span><input v-model.number="copy.to" class="input num" type="number" /></label>
              </div>
              <label class="checkbox"><input v-model="copy.overwrite" type="checkbox" /> Skriv över befintlig plan</label>
              <div><button class="btn" @click="copyYear">Kopiera</button></div>
            </div>
          </section>
        </div>
      </div>
    </template>

    <AssignmentDialog v-if="asgDlg.open" :assignment="asgDlg.assignment" @close="asgDlg.open = false" />
  </div>
</template>

<style scoped>
.emp-cell {
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.tabs {
  display: flex;
  gap: 2px;
  border-bottom: 1px solid var(--border);
  margin-bottom: var(--sp-4);
  overflow-x: auto;
  scrollbar-width: none;
}
.tab {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 10px 14px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: transparent;
  color: var(--text-muted);
  font: inherit;
  font-weight: 600;
  cursor: pointer;
  white-space: nowrap;
  margin-bottom: -1px;
  transition:
    color var(--dur-1),
    border-color var(--dur-2);
}
.tab:hover {
  color: var(--text);
}
.tab[aria-selected='true'] {
  color: var(--accent);
  border-bottom-color: var(--accent);
}
.sub-h {
  font-size: var(--fs-sm);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--text-muted);
  margin-top: var(--sp-2);
}
.factors {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(76px, 1fr));
  gap: var(--sp-2);
}
.io {
  display: grid;
  grid-template-columns: minmax(0, 1.6fr) minmax(280px, 1fr);
  gap: var(--sp-4);
  align-items: start;
}
.mono {
  font-family: var(--mono);
  font-size: var(--fs-sm);
  white-space: pre;
}
.result {
  padding: var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
  font-size: var(--fs-table);
}
.result.ok {
  background: var(--occ-ok-bg);
}
.result ul {
  margin: 6px 0 0;
  padding-left: 18px;
}
.errors {
  color: var(--danger);
}
@media (max-width: 1023px) {
  .io {
    grid-template-columns: minmax(0, 1fr);
  }
}
.wd-hint {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 3px;
  font-size: var(--fs-xs);
  color: var(--text-muted);
}
.wd-days {
  text-align: center;
  font-size: var(--fs-xs);
  color: var(--text-muted);
}
.wd-days.lo {
  color: var(--warning);
}
.auto-banner {
  display: flex;
  gap: var(--sp-3);
  align-items: center;
  flex-wrap: wrap;
  background: var(--accent-soft);
  border: 1px solid var(--accent);
  border-radius: var(--radius, 8px);
  padding: var(--sp-3) var(--sp-4);
}
.auto-banner .grow {
  flex: 1;
  min-width: 240px;
}
.auto-banner p {
  margin: 2px 0 0;
}
.year-nav {
  display: inline-flex;
  align-items: center;
  gap: var(--sp-2);
}
.wd-hint.overlap {
  color: var(--occ-near-fg);
  font-weight: 600;
}
.tab-count {
  min-width: 18px;
  height: 18px;
  padding: 0 5px;
  border-radius: var(--r-full);
  background: var(--danger);
  color: var(--on-color);
  font-size: var(--fs-xs);
  font-weight: 700;
  display: inline-grid;
  place-items: center;
}
</style>
