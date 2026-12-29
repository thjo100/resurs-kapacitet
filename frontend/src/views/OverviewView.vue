<script setup>
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import {
  store,
  absencesEnabled,
  index,
  canEdit,
  isCoordinator,
  thresholds,
  resourceAllocated,
  assignmentAllocatedTotal,
  assignmentRemaining,
  usePref,
  hasRole,
} from '../store.js'
import { MONTHS, MONTH_NAMES, sum, sumMonths, occLevel, pct } from '../utils/calc.js'
import { fmt, fmtPct, fmtRelative, STATUS } from '../utils/format.js'
import OccCell from '../components/OccCell.vue'
import Expander from '../components/Expander.vue'
import ManagerNotes from '../components/ManagerNotes.vue'
import ManagerNotesAuthor from '../components/ManagerNotesAuthor.vue'
import CapacityChart from '../components/CapacityChart.vue'
import Icon from '../components/Icon.vue'
import SecurityAlertsPanel from '../components/SecurityAlertsPanel.vue'
import AbsenceInbox from '../components/AbsenceInbox.vue'
import MyTasks from '../components/MyTasks.vue'
import LeadershipTasks from '../components/LeadershipTasks.vue'
import ChecklistUpcoming from '../components/ChecklistUpcoming.vue'
import AbsenceToday from '../components/AbsenceToday.vue'
import CalendarCard from '../components/CalendarCard.vue'
import DayAbsenceDialog from '../components/DayAbsenceDialog.vue'
import { dayAbsences, loadDayAbsences } from '../dayAbsences.js'
import LifecycleChip from '../components/LifecycleChip.vue'
import UpgradeDialog from '../components/UpgradeDialog.vue'
import { unsupportedText } from '../utils/lifecycle.js'
import { courseStatus, formatWhen } from '../utils/competency.js'
import {
  OVERVIEW_SECTIONS,
  normalizeLayout,
  isLayout,
  isDefaultLayout,
  moveSection,
  toggleSection,
  overviewRows,
  focusTeam,
  leadTeamIds,
  assignmentInTeam,
} from '../utils/overview.js'

const year = computed(() => store.planningYear ?? store.year)
const currentMonth = computed(() => (year.value === new Date().getFullYear() ? new Date().getMonth() : -1))
const p = computed(() => store.planning)

const allActive = computed(() => (p.value?.resources ?? []).filter((r) => r.isActive))

// ---------- Anpassad startsida (v1.40): rutor, ordning och team ----------
// Valen sparas som visningsval. Standard sparas inte, så att nya rutor och ändrad standard når alla.
const layoutPref = usePref('oversikt.rutor', null, isLayout)
// Utan inloggning visas standard och inget går att anpassa (v1.40.1).
const layout = computed(() => normalizeLayout(store.me ? layoutPref.value : null))
const setLayout = (l) => (layoutPref.value = isDefaultLayout(l) ? null : l)
const editing = ref(false)
// Frånvaro och checklistor finns bara när de används (inloggad, inte i demoläget). Annars syns de inte i listan.
const NEEDS_ABSENCES = new Set(['franvaro-idag', 'kalender', 'borjar-slutar'])
const sectionList = computed(() =>
  layout.value.order
    .filter((id) => absencesEnabled.value || !NEEDS_ABSENCES.has(id))
    .map((id) => ({ ...OVERVIEW_SECTIONS.find((s) => s.id === id), visible: !layout.value.hidden.includes(id) })),
)
// Teamet som rutorna visar. Teamledaren ser sitt team tills hen väljer något annat; 0 = alla team.
const teamPref = usePref('oversikt.team', null, (v) => Number.isInteger(v) && v >= 0)
const focus = computed(() => (store.me ? focusTeam(teamPref.value, p.value?.teams, store.me.id) : 0))
const focusTeamObj = computed(() => (focus.value ? index.value?.teams.get(focus.value) : null))
const leads = computed(() => leadTeamIds(p.value?.teams, store.me?.id))
const activeResources = computed(() => (focus.value ? allActive.value.filter((r) => r.teamId === focus.value) : allActive.value))
const focusIds = computed(() => new Set(activeResources.value.map((r) => r.id)))
// Uppdragen som rutorna räknar med: alla, eller de som hör till teamet (ansvarigt team eller timmar i teamet).
const assignments = computed(() => {
  const all = p.value?.assignments ?? []
  if (!focus.value) return all
  return all.filter((a) =>
    assignmentInTeam(focus.value, index.value.objects.get(a.objectId), index.value.allocByAssignment.get(a.id), focusIds.value),
  )
})
const capacity = computed(() => sumMonths(activeResources.value.map((r) => r.capacity)))
const allocated = computed(() => sumMonths(activeResources.value.map((r) => resourceAllocated(r.id))))
const kpi = computed(() => {
  const cap = sum(capacity.value)
  const alloc = sum(allocated.value)
  let overMonths = 0
  for (const r of activeResources.value) {
    const a = resourceAllocated(r.id)
    r.capacity.forEach((c, m) => {
      if (['near', 'over'].includes(occLevel(a[m], c, thresholds.value))) overMonths++
    })
  }
  const backlog = assignments.value.filter((a) => a.status === 'Backlogg')
  const unallocated = assignments.value
    .filter((a) => a.status !== 'Klar')
    .reduce((s, a) => s + Math.max(0, assignmentRemaining(a)), 0)
  // Ledig kapacitet resten av året (från innevarande månad).
  const fromM = Math.max(0, currentMonth.value)
  const freeRest = sum(capacity.value.slice(fromM)) - sum(allocated.value.slice(fromM))
  return { cap, alloc, util: pct(alloc, cap), overMonths, backlog, unallocated, freeRest, fromM }
})
const utilLevel = computed(() => occLevel(kpi.value.alloc, kpi.value.cap, thresholds.value))

// ---------- Team-heatmap ----------
const openTeams = ref(new Set())
// Med ett valt team visas bara det, utfällt.
watch(focus, (id) => (openTeams.value = new Set(id ? [id] : [])), { immediate: true })
const teams = computed(() => {
  if (!p.value) return []
  const list = [...p.value.teams.map((t) => ({ ...t })), { id: 0, name: 'Utan team', color: 'var(--text-faint)' }].filter(
    (t) => !focus.value || t.id === focus.value,
  )
  return list
    .map((t) => {
      const res = activeResources.value.filter((r) => (r.teamId ?? 0) === t.id)
      return {
        team: t,
        resources: res,
        capacity: sumMonths(res.map((r) => r.capacity)),
        allocated: sumMonths(res.map((r) => resourceAllocated(r.id))),
      }
    })
    .filter((g) => g.resources.length)
})
function toggleTeam(id) {
  const s = new Set(openTeams.value)
  s.has(id) ? s.delete(id) : s.add(id)
  openTeams.value = s
}

// ---------- Varningar ----------
const warnings = computed(() => {
  if (!p.value) return []
  const out = []
  for (const r of activeResources.value) {
    const a = resourceAllocated(r.id)
    const overM = []
    let maxP = 0
    r.capacity.forEach((c, m) => {
      const lv = occLevel(a[m], c, thresholds.value)
      if (lv === 'near' || lv === 'over') {
        overM.push(MONTHS[m])
        maxP = Math.max(maxP, pct(a[m], c))
      }
      if (c === 0 && a[m] > 0 && !r.absences.some((x) => x.month === m + 1)) {
        out.push({ level: 'over', icon: 'calendar', text: `${r.name} har ${a[m]} h planerat i ${MONTH_NAMES[m]} men ingen kapacitet (utanför anställningsperioden).` })
      }
    })
    if (overM.length)
      out.push({
        level: maxP > (thresholds.value?.thresholdCritical ?? 110) ? 'over' : 'near',
        icon: 'user',
        text: `${r.name} är överbelagd ${overM.length === 1 ? 'i' : `${overM.length} månader:`} ${overM.join(', ')} (max ${fmtPct(maxP)}).`,
      })
  }
  for (const asg of assignments.value) {
    const rem = assignmentRemaining(asg)
    if (rem < 0 && asg.status !== 'Klar')
      out.push({ level: 'near', icon: 'briefcase', text: `${asg.name} är överfördelat med ${fmt(-rem)} h (estimat ${fmt(asg.estimatedHours)} h).` })
    if (asg.status === 'Klar') {
      const rows = index.value.allocByAssignment.get(asg.id) ?? []
      const future = rows.reduce((s, r) => s + sum(r.hours.slice(Math.max(0, currentMonth.value))), 0)
      if (future > 0) out.push({ level: 'near', icon: 'briefcase', text: `${asg.name} är markerat Klar men har ${fmt(future)} h planerat framåt.` })
    }
  }
  // Applikationer som kör teknik som inte längre supporteras (v1.9).
  const bad = new Map()
  for (const r of lifecycle.value?.rows ?? []) {
    if (r.lifecycle !== 'EjSupporterad') continue
    for (const a of r.applications.filter((x) => !focus.value || x.teamId === focus.value)) bad.set(a.id, { name: a.name, labels: [...(bad.get(a.id)?.labels ?? []), r.label] })
  }
  for (const { name, labels } of [...bad.values()].sort((a, b) => b.labels.length - a.labels.length || a.name.localeCompare(b.name, 'sv')))
    out.push({ level: 'near', icon: 'layers', text: unsupportedText(name, labels) })
  return out.sort((a, b) => (a.level === b.level ? 0 : a.level === 'over' ? -1 : 1))
})
const showAllWarnings = ref(false)
// Utbildningssamordnaren (v1.21): uppföljningar som har passerat, planer som inte är inlämnade och flera vill samma.
// Egen del i kortet, så att raderna inte göms bakom överbeläggningarna.
const competencyWarnings = computed(() => {
  const out = []
  const o = competency.value
  if (o) {
    if (o.overdue)
      out.push({
        level: 'near',
        icon: 'calendar',
        text: `${o.overdue} ${o.overdue === 1 ? 'uppföljning har' : 'uppföljningar har'} passerat.`,
        to: '/kompetensplaner?flik=uppfolj',
      })
    const left = o.status ? o.status.notStarted + o.status.draft : 0
    if (o.period?.isOpen && left)
      out.push({
        level: 'near',
        icon: 'clock',
        text: `${left} ${left === 1 ? 'plan är inte inlämnad' : 'planer är inte inlämnade'}, sista dag ${new Date(o.period.dueOn).toLocaleDateString('sv-SE', { day: 'numeric', month: 'long' })}.`,
        to: '/kompetensplaner',
      })
    for (const c of o.candidates.slice(0, 3))
      out.push({ level: 'near', icon: 'users', text: `${c.title}: ${c.people.length} vill höja sig.`, to: '/kompetensplaner?flik=flera' })
  }
  return out
})

// ---------- Kompetens (v1.21): översikten för samordnaren och kommande kurser för alla ----------
const competency = ref(null)
const courses = ref([])
async function loadCompetency() {
  try {
    const model = await api.get('/api/competency/model')
    const now = new Date()
    const nodes = new Map(model.nodes.map((n) => [n.id, n]))
    courses.value = model.courses
      .filter((c) => courseStatus(c, now) !== 'past')
      .sort((a, b) => new Date(a.start) - new Date(b.start))
      .slice(0, 5)
      .map((c) => ({ ...c, when: formatWhen(c, now), live: courseStatus(c, now) === 'live', where: nodes.get(c.nodeId)?.title ?? '' }))
  } catch {
    courses.value = []
  }
  try {
    competency.value = isCoordinator.value ? await api.get('/api/competency/overview') : null
  } catch {
    competency.value = null
  }
}
onMounted(loadCompetency)
watch(isCoordinator, loadCompetency)

// ---------- Teknik som behöver uppgraderas (v1.9) ----------
const lifecycle = ref(null)
// Funktionschefen skriver info till sina medarbetare (v1.38).
const isManager = computed(() => hasRole('Funktionschef'))
// 0 = alla team. Följer teamet som Översikt visar tills man väljer ett annat i kortet.
const techPick = ref(null)
const techTeam = computed({ get: () => techPick.value ?? focus.value, set: (v) => (techPick.value = v) })
watch(focus, () => (techPick.value = null))
const upgrade = ref(null)
// Hopfälld från början; valet sparas per användare.
const techOpen = usePref('oversikt.teknik', false, (v) => typeof v === 'boolean')
async function loadLifecycle() {
  try {
    lifecycle.value = await api.get('/api/applications/lifecycle')
  } catch {
    lifecycle.value = null
  }
}
onMounted(loadLifecycle)
watch(() => store.planning?.lastChangeId, loadLifecycle)
const techTeams = computed(() => {
  const ids = new Set((lifecycle.value?.rows ?? []).flatMap((r) => r.applications.map((a) => a.teamId ?? 0)))
  return (p.value?.teams ?? []).filter((t) => ids.has(t.id))
})
const inTeam = (a) => !techTeam.value || a.teamId === techTeam.value
const techRows = computed(() =>
  (lifecycle.value?.rows ?? [])
    .map((r) => {
      const apps = r.applications.filter(inTeam)
      return { ...r, apps, teams: [...new Set(apps.map((a) => index.value?.teams.get(a.teamId)?.name ?? 'Utan team'))], open: apps.filter((a) => !a.assignmentIds.length) }
    })
    .filter((r) => r.apps.length),
)
const techAffected = computed(() => {
  const affected = new Set(techRows.value.flatMap((r) => r.apps.map((a) => a.id))).size
  const total = (p.value?.applications ?? []).filter((a) => a.isActive && inTeam(a)).length
  return `${affected} av ${total} applikationer berörs`
})
// Teknikkortet visas när något berörs i teamet som valts (eller när man har valt ett annat team i kortet).
const techAvailable = computed(() => !!lifecycle.value?.rows.length && (techPick.value !== null || techRows.value.length > 0))
const statusText = (s) => (s === 'Backlogg' ? 'backlogg' : (STATUS[s] ?? s).toLowerCase())

// ---------- Backlogg & senaste ändringar ----------
const topBacklog = computed(() =>
  assignments.value.filter((a) => a.status === 'Backlogg').sort((a, b) => a.priority - b.priority).slice(0, 5),
)
const changes = ref([])
async function loadChanges() {
  if (!store.me) {
    changes.value = []
    return
  }
  try {
    changes.value = await api.get('/api/changes?take=6')
  } catch {
    changes.value = []
  }
}
onMounted(loadChanges)
watch(() => store.planning?.lastChangeId, loadChanges)
watch(() => store.me?.id, loadChanges)

// ---------- Borta i dag (v1.41) ----------
// Dialogen öppnas med knappen, från rutan Frånvaro i dag eller från användarmenyn (/?borta=1).
const route = useRoute()
const router = useRouter()
const reportOpen = ref(false)
// Knappen visas för den som får anmäla någon. Hämtas även när rutan Frånvaro i dag är dold.
watch(() => absencesEnabled.value && store.me?.id, (on) => on && !dayAbsences.loaded && loadDayAbsences(), { immediate: true })
watch(
  () => route.query.borta,
  (v) => {
    if (v && absencesEnabled.value) {
      reportOpen.value = true
      router.replace({ query: { ...route.query, borta: undefined } })
    }
  },
  { immediate: true },
)

// ---------- Raderna på sidan ----------
const HALF = new Set(OVERVIEW_SECTIONS.filter((s) => s.half).map((s) => s.id))
const available = (id) =>
  ({
    'franvaro-idag': absencesEnabled.value,
    'borjar-slutar': absencesEnabled.value,
    kalender: absencesEnabled.value,
    teknik: techAvailable.value,
    andringar: !!store.me,
    kurser: courses.value.length > 0,
  })[id] ?? true
const rows = computed(() => overviewRows(layout.value, available).map((r) => ({ ...r, half: r.ids.some((id) => HALF.has(id)) })))
const sectionHint = (sec) => sec.hint
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Översikt {{ year }}</h1>
        <p v-if="focusTeamObj" class="sub">{{ focusTeamObj.name }} · {{ activeResources.length }} resurser</p>
        <p v-else class="sub">{{ p?.settings.organizationName }} · {{ activeResources.length }} resurser i {{ p?.teams.length ?? 0 }} team</p>
      </div>
      <span class="spacer" />
      <label v-if="store.me && p?.teams.length > 1" class="focus-pick">
        <span class="sr-only">Visa team</span>
        <select class="input" :value="focus" @change="teamPref = Number($event.target.value)">
          <option :value="0">Alla team</option>
          <option v-for="t in p.teams" :key="t.id" :value="t.id">{{ t.name }}{{ leads.includes(t.id) ? ' (ditt team)' : '' }}</option>
        </select>
      </label>
      <button v-if="absencesEnabled && dayAbsences.reportable.length" type="button" class="btn away-btn" @click="reportOpen = true">
        <Icon name="calendar" :size="16" /> Borta i dag
      </button>
      <button v-if="store.me" type="button" class="btn" :aria-expanded="editing" aria-controls="ov-customize" @click="editing = !editing">
        <Icon name="settings" :size="16" /> Anpassa
      </button>
      <RouterLink to="/planering" class="btn primary"><Icon name="table" :size="16" /> Öppna planeringen</RouterLink>
    </div>

    <!-- Anpassa startsidan (v1.40): visa, dölj och flytta rutor. Valen sparas på kontot. -->
    <Expander :open="editing && !!store.me">
      <section id="ov-customize" class="card customize" aria-labelledby="ov-customize-title">
        <header class="card-head">
          <Icon name="settings" :size="16" />
          <h3 id="ov-customize-title">Anpassa din översikt</h3>
          <span class="spacer" />
          <button type="button" class="btn ghost sm" :disabled="!layoutPref" @click="setLayout(null)">Återställ</button>
          <button type="button" class="btn sm primary" @click="editing = false">Klar</button>
        </header>
        <p class="card-body muted small cz-intro">
          Välj vilka rutor du vill se och i vilken ordning. Teamet väljer du i listan bredvid Anpassa. Info från chefen, säkerhetslarm och
          sådant du behöver göra visas alltid överst. Valen sparas på ditt konto.
        </p>
        <ol class="cz-list">
          <li v-for="(sec, i) in sectionList" :key="sec.id" :class="{ off: !sec.visible }">
            <label class="cz-check">
              <input type="checkbox" :checked="sec.visible" @change="setLayout(toggleSection(layout, sec.id, $event.target.checked))" />
              <span class="grow">
                <span class="cz-label">{{ sec.label }}</span>
                <span v-if="sectionHint(sec)" class="faint xs">{{ sectionHint(sec) }}</span>
              </span>
            </label>
            <button
              type="button"
              class="btn ghost icon sm"
              :disabled="i === 0"
              :aria-label="`Flytta upp ${sec.label}`"
              title="Flytta upp"
              @click="setLayout(moveSection(layout, sec.id, -1))"
            >
              <Icon name="chevron-up" :size="16" />
            </button>
            <button
              type="button"
              class="btn ghost icon sm"
              :disabled="i === sectionList.length - 1"
              :aria-label="`Flytta ner ${sec.label}`"
              title="Flytta ner"
              @click="setLayout(moveSection(layout, sec.id, 1))"
            >
              <Icon name="chevron-down" :size="16" />
            </button>
          </li>
        </ol>
      </section>
    </Expander>

    <!-- Info från funktionschefen (v1.38): överst, före säkerhetslarm och frånvaro. -->
    <ManagerNotes v-if="absencesEnabled" />
    <ManagerNotesAuthor v-if="absencesEnabled && isManager" />
    <SecurityAlertsPanel />
    <!-- Checklistor (v1.39): de egna uppgifterna för den som börjar eller slutar. -->
    <MyTasks v-if="absencesEnabled" />
    <!-- Ledningsgruppen (v1.45): påminnelsen inför mötet och egna åtgärder, bara för medlemmarna. -->
    <LeadershipTasks v-if="absencesEnabled" />
    <!-- Planerad frånvaro (v1.32) och andras uppgifter i checklistor (v1.39). -->
    <AbsenceInbox v-if="absencesEnabled" checklists />

    <div v-if="!p" class="kpis">
      <div v-for="i in 5" :key="i" class="skeleton" style="height: 92px; border-radius: 10px" />
    </div>

    <template v-else>
      <!-- Rutorna i den ordning var och en har valt (v1.40). Två halva rutor i följd står bredvid varandra. -->
      <div v-for="row in rows" :key="row.ids.join()" :class="row.half ? ['cols', { single: row.ids.length === 1 }] : 'ov-row'">
        <template v-for="id in row.ids" :key="id">
          <section v-if="id === 'nyckeltal'" class="kpis" aria-label="Nyckeltal">
            <div class="kpi card">
              <span class="k-label">Beläggning {{ year }}</span>
              <span class="k-value" :class="`lv-${utilLevel}`">{{ fmtPct(kpi.util) }}</span>
              <div class="progress thin" :class="{ over: kpi.util > 100, done: kpi.util >= (thresholds?.thresholdLow ?? 80) && kpi.util <= 100 }">
                <div class="fill" :style="{ width: Math.min(100, kpi.util) + '%' }" />
              </div>
              <span class="k-sub">{{ fmt(kpi.alloc) }} av {{ fmt(kpi.cap) }} h planerat</span>
            </div>
            <div class="kpi card">
              <span class="k-label">Ledig kapacitet {{ kpi.fromM > 0 ? `${MONTHS[kpi.fromM]}–DEC` : 'helår' }}</span>
              <span class="k-value" :class="{ 'danger-text': kpi.freeRest < 0 }">{{ fmt(kpi.freeRest) }} h</span>
              <span class="k-sub">≈ {{ fmt(Math.max(0, kpi.freeRest) / Math.max(1, (p.settings.standardCapacity * p.settings.planningCeilingPercent) / 100) / Math.max(1, 12 - kpi.fromM)) }} heltidsresurser per månad</span>
            </div>
            <div class="kpi card">
              <span class="k-label">Att fördela</span>
              <span class="k-value">{{ fmt(kpi.unallocated) }} h</span>
              <span class="k-sub">{{ kpi.backlog.length }} uppdrag i backloggen</span>
            </div>
            <div class="kpi card">
              <span class="k-label">Överbelagda resursmånader</span>
              <span class="k-value" :class="{ 'danger-text': kpi.overMonths > 0, 'success-text': kpi.overMonths === 0 }">
                {{ kpi.overMonths === 0 ? '✓ 0' : `▲ ${kpi.overMonths}` }}
              </span>
              <span class="k-sub">över {{ thresholds?.thresholdHigh ?? 100 }} % av kapaciteten</span>
            </div>
          </section>
          <!-- Frånvaro (v1.41, v1.42): I dag med Borta i dag och Ledig, och frånvaroperioderna som flikar. -->
          <AbsenceToday v-else-if="id === 'franvaro-idag'" :focus="focus" />
          <!-- Kalendern (v1.43): annan ort, tjänsteresor och händelser den här veckan. -->
          <CalendarCard v-else-if="id === 'kalender'" :focus="focus" />
          <ChecklistUpcoming v-else-if="id === 'borjar-slutar'" />
          <section v-else-if="id === 'teknik'" class="card tech" aria-labelledby="tech-title">
            <header class="card-head" :class="{ closed: !techOpen }">
              <Icon name="layers" :size="16" />
              <h3 id="tech-title" class="tech-title" @click="techOpen = !techOpen">Teknik som behöver uppgraderas</h3>
              <span class="chip">{{ techAffected }}</span>
              <span class="spacer" />
              <div v-if="techOpen && techTeams.length > 1" class="segmented" role="group" aria-label="Visa team">
                <button type="button" :aria-pressed="techTeam === 0" @click="techTeam = 0">Alla team</button>
                <button v-for="t in techTeams" :key="t.id" type="button" :aria-pressed="techTeam === t.id" @click="techTeam = t.id">{{ t.name }}</button>
              </div>
              <button
                type="button"
                class="btn ghost icon sm"
                :aria-expanded="techOpen"
                aria-controls="tech-body"
                :aria-label="techOpen ? 'Fäll ihop' : 'Fäll ut'"
                :title="techOpen ? 'Fäll ihop' : 'Fäll ut'"
                @click="techOpen = !techOpen"
              >
                <Icon :name="techOpen ? 'chevron-up' : 'chevron-down'" :size="16" />
              </button>
            </header>
            <Expander :open="techOpen">
            <div id="tech-body">
            <div class="table-wrap flat">
              <table class="table tech-tbl">
                <thead>
                  <tr>
                    <th>Teknik</th>
                    <th>Applikationer</th>
                    <th class="hide-sm">Team</th>
                    <th>Uppdrag</th>
                    <th v-if="canEdit"><span class="sr-only">Åtgärd</span></th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="r in techRows" :key="r.optionId">
                    <td>
                      <div class="tech-cell">
                        <LifecycleChip :value="r.label" :lifecycle="r.lifecycle" :text="r.text" />
                        <span class="muted xs">{{ r.text }}<template v-if="r.eolRef"> · <span :title="`Datumet hämtas från endoflife.date (${r.eolRef}).`">endoflife.date</span></template></span>
                      </div>
                    </td>
                    <td>
                      <span v-for="(a, i) in r.apps" :key="a.id">
                        <RouterLink :to="`/applikationer/${a.slug}`" class="app-link">{{ a.name }}</RouterLink><span v-if="i < r.apps.length - 1">, </span>
                      </span>
                    </td>
                    <td class="hide-sm muted small">{{ r.teams.join(', ') }}</td>
                    <td>
                      <span v-if="r.assignments.length" class="small">
                        <span v-for="(asg, i) in r.assignments" :key="asg.id">
                          {{ asg.name }} <span class="muted">({{ statusText(asg.status) }})</span><span v-if="i < r.assignments.length - 1">, </span>
                        </span>
                      </span>
                      <span v-else class="faint small">Inget uppdrag</span>
                    </td>
                    <td v-if="canEdit" class="actions">
                      <button v-if="r.open.length" type="button" class="btn sm" @click="upgrade = { optionId: r.optionId, applicationIds: r.open.map((a) => a.id) }">
                        <Icon name="plus" :size="14" /> Skapa uppdrag
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <p class="card-body faint xs tech-hint">
              Livscykeln sätts under Admin › Applikationsfält. Utgående visas ett år innan supporten upphör.
            </p>
            </div>
            </Expander>
          </section>
          <section v-else-if="id === 'kapacitet'" class="card chart-card">
            <header class="card-head">
              <h3>Kapacitet och planerat per månad</h3>
              <span class="spacer" />
              <span class="muted small">{{ focusTeamObj ? focusTeamObj.name : 'Alla aktiva resurser' }}</span>
            </header>
            <div class="card-body">
              <CapacityChart :allocated="allocated" :capacity="capacity" :current-month="currentMonth" />
            </div>
          </section>
          <section v-else-if="id === 'koll'" class="card">
            <header class="card-head">
              <Icon name="alert" :size="16" />
              <h3>Att hålla koll på</h3>
              <span class="spacer" />
              <span class="chip">{{ warnings.length + competencyWarnings.length }}</span>
            </header>
            <div class="card-body warn-body">
              <template v-if="competencyWarnings.length">
                <h4 class="warn-sub">Kompetensplaner</h4>
                <ul class="warn-list">
                  <li v-for="(w, i) in competencyWarnings" :key="`c${i}`" :class="w.level">
                    <span class="w-ico"><Icon :name="w.icon" :size="14" /></span>
                    <RouterLink :to="w.to" class="w-link">{{ w.text }}</RouterLink>
                  </li>
                </ul>
                <h4 v-if="warnings.length" class="warn-sub">Planeringen</h4>
              </template>
              <p v-if="!warnings.length" class="success-text">✓ Inga överbeläggningar eller överfördelade uppdrag.</p>
              <ul v-else class="warn-list">
                <li v-for="(w, i) in showAllWarnings ? warnings : warnings.slice(0, 6)" :key="i" :class="w.level">
                  <span class="w-ico"><Icon :name="w.icon" :size="14" /></span>
                  <RouterLink v-if="w.to" :to="w.to" class="w-link">{{ w.text }}</RouterLink>
                  <span v-else>{{ w.text }}</span>
                </li>
              </ul>
              <button v-if="warnings.length > 6" class="btn ghost sm" @click="showAllWarnings = !showAllWarnings">
                {{ showAllWarnings ? 'Visa färre' : `Visa alla ${warnings.length}` }}
              </button>
            </div>
          </section>
          <section v-else-if="id === 'team'" class="card heat">
            <header class="card-head">
              <h3>Beläggning per team</h3>
              <span class="spacer" />
              <span class="legend small muted">
                <span class="lg lv-low" /> Ledigt <span class="lg lv-ok" /> Bra <span class="lg lv-near" /> Överbelagd <span class="lg lv-over" /> Kraftigt
              </span>
            </header>
            <div class="grid-wrap flat">
              <div class="grid">
                <div class="g-row g-head">
                  <div class="c-name">Team / resurs</div>
                  <div v-for="(m, i) in MONTHS" :key="m" class="mh" :class="{ current: i === currentMonth }">{{ m }}</div>
                  <div class="mh c-year">År</div>
                </div>
                <template v-for="g in teams" :key="g.team.id">
                  <div class="g-row team-row">
                    <div class="c-name">
                      <button class="team-toggle" :aria-expanded="openTeams.has(g.team.id)" @click="toggleTeam(g.team.id)">
                        <Icon name="chevron-right" :size="16" class="chev" />
                        <span class="team-swatch" :style="{ background: g.team.color }" />
                        <span class="ellipsis">{{ g.team.name }}</span>
                        <span class="chip">{{ g.resources.length }}</span>
                      </button>
                      <RouterLink
                        v-if="g.team.slug"
                        :to="`/team/${g.team.slug}`"
                        class="btn ghost icon sm page-link"
                        :aria-label="`Teamsida för ${g.team.name}`"
                        title="Öppna teamets sida"
                      >
                        <Icon name="arrow-right" :size="14" />
                      </RouterLink>
                    </div>
                    <div v-for="(c, m) in g.capacity" :key="m" class="c-occ">
                      <OccCell :allocated="g.allocated[m]" :capacity="c" :month="m" :label="g.team.name" mode="percent" :thresholds="thresholds" :current="m === currentMonth" />
                    </div>
                    <div class="c-year">
                      <OccCell :allocated="sum(g.allocated)" :capacity="sum(g.capacity)" :label="`${g.team.name}, helår`" mode="percent" :thresholds="thresholds" />
                    </div>
                  </div>
                  <Expander :open="openTeams.has(g.team.id)">
                    <div v-for="r in g.resources" :key="r.id" class="g-row res-mini">
                      <div class="c-name">
                        <span class="indent" />
                        <RouterLink v-if="r.slug" :to="`/person/${r.slug}`" class="ellipsis person-name">{{ r.name }}</RouterLink>
                        <span v-else class="ellipsis">{{ r.name }}</span>
                        <span class="faint xs ellipsis">{{ r.role }}</span>
                      </div>
                      <div v-for="(c, m) in r.capacity" :key="m" class="c-occ">
                        <OccCell :allocated="resourceAllocated(r.id)[m]" :capacity="c" :month="m" :label="r.name" mode="percent" :thresholds="thresholds" />
                      </div>
                      <div class="c-year">
                        <OccCell :allocated="sum(resourceAllocated(r.id))" :capacity="sum(r.capacity)" :label="`${r.name}, helår`" mode="percent" :thresholds="thresholds" />
                      </div>
                    </div>
                  </Expander>
                </template>
              </div>
            </div>
          </section>
          <section v-else-if="id === 'backlogg'" class="card">
            <header class="card-head">
              <Icon name="inbox" :size="16" />
              <h3>Backlogg – högst prioriterat</h3>
              <span class="spacer" />
              <RouterLink to="/backlogg" class="btn ghost sm">Visa alla <Icon name="arrow-right" :size="14" /></RouterLink>
            </header>
            <ol v-if="topBacklog.length" class="list">
              <li v-for="(a, i) in topBacklog" :key="a.id">
                <span class="rank num">{{ i + 1 }}</span>
                <RouterLink :to="`/uppdrag/${a.id}`" class="ellipsis grow asg-link">{{ a.name }}</RouterLink>
                <span class="muted small ellipsis">{{ a.objectId ? index.objects.get(a.objectId)?.name : '' }}</span>
                <span class="chip kvar pos num">{{ fmt(assignmentRemaining(a)) }} h</span>
              </li>
            </ol>
            <p v-else class="card-body muted">Backloggen är tom.</p>
          </section>
          <section v-else-if="id === 'andringar'" class="card">
            <header class="card-head">
              <Icon name="clock" :size="16" />
              <h3>Senaste ändringar</h3>
              <span class="spacer" />
              <RouterLink to="/andringar" class="btn ghost sm">Ändringslogg <Icon name="arrow-right" :size="14" /></RouterLink>
            </header>
            <ul v-if="changes.length" class="list changes">
              <li v-for="c in changes" :key="c.id">
                <span class="avatar">{{ c.user.slice(0, 1) }}</span>
                <span class="c-sum grow" :title="`${c.summary}\n${c.user} · ${fmtRelative(c.timestamp)}`">{{ c.summary }}</span>
                <span class="faint xs c-when">{{ fmtRelative(c.timestamp) }}</span>
              </li>
            </ul>
            <p v-else class="card-body muted">Inga ändringar ännu.</p>
          </section>
          <section v-else-if="id === 'kurser'" class="card courses-card">
            <header class="card-head">
              <Icon name="calendar" :size="16" />
              <h3>Kommande kurser</h3>
              <span class="spacer" />
              <RouterLink to="/kompetensmatris" class="btn ghost sm">Kompetensmatrisen <Icon name="arrow-right" :size="14" /></RouterLink>
            </header>
            <ul class="list">
              <li v-for="c in courses" :key="c.id">
                <span v-if="c.live" class="chip live-chip">Pågår nu</span>
                <RouterLink :to="{ path: '/kompetensmatris', query: { kurs: c.id } }" class="ellipsis grow asg-link">{{ c.title }}</RouterLink>
                <span class="muted small ellipsis">{{ c.where }}</span>
                <span class="faint small">{{ c.when }}</span>
              </li>
            </ul>
          </section>
        </template>
      </div>
    </template>
    <UpgradeDialog
      v-if="upgrade"
      :option-id="upgrade.optionId"
      :application-ids="upgrade.applicationIds"
      @close="upgrade = null"
      @done="loadLifecycle"
    />
    <DayAbsenceDialog v-if="reportOpen" @close="reportOpen = false" />
  </div>
</template>

<style scoped>
.away-btn {
  background: var(--away);
  border-color: var(--away);
  color: var(--on-away);
  font-weight: 600;
}
.kpis {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(210px, 45%), 1fr));
  gap: var(--sp-3);
  margin-bottom: var(--sp-4);
}
.kpi {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: var(--sp-4);
}
.k-label {
  font-size: var(--fs-sm);
  color: var(--text-muted);
  font-weight: 600;
}
.k-value {
  font-size: 28px;
  font-weight: 650;
  line-height: 1.1;
  font-variant-numeric: tabular-nums;
  letter-spacing: -0.01em;
}
.k-value.lv-ok {
  color: var(--occ-ok-fg);
}
.k-value.lv-near,
.k-value.lv-over {
  color: var(--occ-over-fg);
}
.k-sub {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.cols {
  display: grid;
  grid-template-columns: minmax(0, 3fr) minmax(0, 2fr);
  gap: var(--sp-3);
  margin-bottom: var(--sp-4);
}
.customize {
  margin-bottom: var(--sp-4);
}
.cz-intro {
  padding-top: 0;
  margin: 0;
}
.cz-list {
  list-style: none;
  margin: 0;
  padding: 0 var(--sp-2) var(--sp-3);
  /* Spalter som läses uppifrån och ner, i den ordning rutorna står på sidan. */
  columns: 340px;
  column-gap: var(--sp-4);
}
.cz-list li {
  break-inside: avoid;
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 4px var(--sp-2);
  border-radius: var(--r-md);
}
.cz-list li:hover {
  background: var(--surface-2);
}
.cz-check {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex: 1;
  min-width: 0;
  cursor: pointer;
}
.cz-check .grow {
  display: flex;
  flex-direction: column;
}
.cz-list li.off .cz-label {
  color: var(--text-faint);
}
.focus-pick select {
  min-width: 140px;
}
.live-chip {
  color: var(--accent);
  border-color: var(--accent);
}
.warn-sub {
  margin: 0 0 var(--sp-1);
  font-size: var(--fs-xs);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--text-faint);
}
.warn-sub + .warn-list,
.warn-list + .warn-sub {
  margin-top: var(--sp-1);
}
.w-link {
  color: inherit;
}
.cols.single {
  grid-template-columns: minmax(0, 1fr);
}
.cols > .card {
  min-width: 0;
}
.warn-body {
  display: flex;
  flex-direction: column;
  gap: 8px;
  max-height: 320px;
  overflow: auto;
}
.warn-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.warn-list li {
  display: flex;
  gap: 10px;
  align-items: flex-start;
  font-size: var(--fs-table);
}
.w-ico {
  flex: none;
  width: 24px;
  height: 24px;
  display: grid;
  place-items: center;
  border-radius: var(--r-sm);
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.warn-list li.over .w-ico {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.heat {
  margin-bottom: var(--sp-4);
  overflow: hidden;
}
.tech {
  margin-bottom: var(--sp-4);
  overflow: hidden;
}
.tech .card-head {
  flex-wrap: wrap;
}
.tech .card-head.closed {
  border-bottom-color: transparent;
}
.tech-title {
  cursor: pointer;
}
.table-wrap.flat {
  border: 0;
  border-radius: 0;
  box-shadow: none;
}
.tech-cell {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 3px;
}
.tech-tbl td {
  vertical-align: top;
}
.app-link {
  color: var(--text);
  font-weight: 600;
  text-decoration: none;
}
.app-link:hover {
  color: var(--accent);
  text-decoration: underline;
}
.tech-hint {
  border-top: 1px solid var(--border);
  padding-top: var(--sp-2);
  padding-bottom: var(--sp-2);
}
.grid-wrap.flat {
  border: 0;
  border-radius: 0;
  box-shadow: none;
}
.page-link {
  flex: none;
  color: var(--text-faint);
}
.page-link:hover {
  color: var(--accent);
}
.person-name {
  color: var(--text);
  text-decoration: none;
}
.person-name:hover {
  color: var(--accent);
  text-decoration: underline;
}
.res-mini {
  min-height: 36px;
  background: var(--surface-2);
  border-bottom: 1px solid var(--border);
}
.res-mini .c-name {
  background: var(--surface-2);
  font-size: var(--fs-table);
}
.res-mini > .c-occ,
.res-mini > .c-year {
  padding: 3px 2px;
}
.indent {
  width: 22px;
  align-self: stretch;
  border-right: 2px solid var(--accent-soft);
  margin-right: 6px;
  flex: none;
}
.legend {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  flex-wrap: wrap;
}
.lg {
  width: 12px;
  height: 12px;
  border-radius: 3px;
  display: inline-block;
  margin-left: 6px;
}
.lg.lv-low {
  background: var(--occ-low-bg);
  border: 1px solid var(--occ-low-bar);
}
.lg.lv-ok {
  background: var(--occ-ok-bg);
  border: 1px solid var(--occ-ok-bar);
}
.lg.lv-near {
  background: var(--occ-near-bg);
  border: 1px solid var(--occ-near-bar);
}
.lg.lv-over {
  background: var(--occ-over-bg);
  border: 1px solid var(--occ-over-bar);
}
.list {
  list-style: none;
  margin: 0;
  padding: 4px 0;
}
.list li {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px var(--sp-4);
  border-bottom: 1px solid var(--border);
  min-width: 0;
}
.list li:last-child {
  border-bottom: 0;
}
.grow {
  flex: 1;
  min-width: 0;
}
.rank {
  min-width: 22px;
  height: 22px;
  border-radius: var(--r-sm);
  background: var(--surface-2);
  display: grid;
  place-items: center;
  font-size: var(--fs-xs);
  font-weight: 700;
  color: var(--text-muted);
}
.c-sum {
  min-width: 0;
  font-size: var(--fs-table);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.c-when {
  flex: none;
  white-space: nowrap;
}
.avatar {
  flex: none;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  display: grid;
  place-items: center;
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 700;
  font-size: var(--fs-sm);
}
@media (max-width: 1023px) {
  .cols {
    grid-template-columns: minmax(0, 1fr);
  }
}
@media (max-width: 767px) {
  .kpi {
    padding: var(--sp-3);
  }
  .k-value {
    font-size: 22px;
  }
  .k-sub {
    font-size: var(--fs-xs);
  }
  /* Teknik: en rad per värde staplas, utan teamkolumn. */
  .tech-tbl thead,
  .tech-tbl .hide-sm {
    display: none;
  }
  .tech-tbl,
  .tech-tbl tbody,
  .tech-tbl tr,
  .tech-tbl td {
    display: block;
  }
  .tech-tbl tr {
    padding: var(--sp-3) var(--sp-4);
    border-bottom: 1px solid var(--border);
  }
  .tech-tbl td {
    padding: 2px 0;
    border: 0;
  }
  .tech-tbl td.actions {
    padding-top: var(--sp-2);
    text-align: left;
  }
  .tech-tbl td.actions:empty {
    display: none;
  }
}
.asg-link {
  color: var(--text);
  text-decoration: none;
}
.asg-link:hover,
.asg-link:focus-visible {
  color: var(--accent);
  text-decoration: underline;
}
</style>
