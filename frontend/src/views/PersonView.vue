<script setup>
// Personsida (/person/:slug): bild och omslag, status, om mig, uppdrag, beläggning, kompetenser och fakta.
// Fokusområden (v1.17) står i Fakta, och den som är områdesansvarig får en märkning under namnet.
import { computed, nextTick, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { periodText as calendarPeriod, upcomingFor } from '../utils/calendar.js'
import { addDays } from '../utils/holidays.js'
import { store, absencesEnabled, canEdit as canPlan, toast, toastError } from '../store.js'
import { ACTION_STATUS } from '../utils/conversation.js'
import { MONTHS, MONTH_NAMES, pct } from '../utils/calc.js'
import { ROLES, STATUS, fmt, fmtDate, fmtDateTime, fmtRelative } from '../utils/format.js'
import { sanitizeHtml } from '../utils/richtext.js'
import { copyLink, monthLabel, sumArr } from '../utils/pages.js'
import OccCell from '../components/OccCell.vue'
import PersonPhoto from '../components/PersonPhoto.vue'
import Icon from '../components/Icon.vue'
import LeadershipButton from '../components/LeadershipButton.vue'
import ChecklistCard from '../components/ChecklistCard.vue'
import ChecklistStartDialog from '../components/ChecklistStartDialog.vue'
import PhaseBadge from '../components/PhaseBadge.vue'
import TimeCode from '../components/TimeCode.vue'
import LinkList from '../components/LinkList.vue'
import SubstituteBadge from '../components/SubstituteBadge.vue'
import { defaultCode } from '../utils/timecode.js'
import { dateText, nextChange, periodText } from '../utils/employment.js'
import { todayIso } from '../utils/lifecycle.js'
import { PLAN_STATUS, countMoves, filledRows, wishKindLabel } from '../utils/competency.js'
import { buildSkillIndex, findSkill, groupPersonSkills, matrixRoots, placeText } from '../utils/skills.js'

const route = useRoute()
const router = useRouter()
const person = ref(null)
const error = ref(null)
const year = ref(new Date().getFullYear())

async function load(slug, y = year.value) {
  error.value = null
  try {
    const p = await api.get(`/api/people/${encodeURIComponent(slug)}?year=${y}`)
    person.value = p
    year.value = p.year
    document.title = `${p.name} · PULS`
    if (p.slug && p.slug !== slug) router.replace({ path: `/person/${p.slug}`, query: route.query })
  } catch (e) {
    person.value = null
    error.value = e
  }
}
watch(
  () => route.params.slug,
  (slug) => slug && load(String(slug), new Date().getFullYear()),
  { immediate: true },
)
const changeYear = (d) => load(person.value.slug, year.value + d)

// Kompetenserna grupperade efter kompetensmatrisen (v1.25), när de är minst fem och någon är kopplad. Katalogen ger
// också området till varje tagg.
const SKILL_GROUP_MIN = 5
const catalog = ref([])
watch(
  () => person.value?.skills?.length ?? 0,
  async (n) => {
    if (!n || catalog.value.length) return
    try {
      catalog.value = await api.get('/api/skills')
    } catch {
      catalog.value = []
    }
  },
  { immediate: true },
)
const skillIndex = computed(() => buildSkillIndex(catalog.value))
const skillGroups = computed(() => {
  const skills = person.value?.skills ?? []
  const groups = groupPersonSkills(skills, catalog.value)
  return skills.length >= SKILL_GROUP_MIN && groups.some((g) => g.title !== 'Övrigt') ? groups : [{ title: '', skills }]
})
const skillTitle = (s) => {
  const node = findSkill(skillIndex.value, s)?.nodes?.[0]
  return node ? `${placeText(node, matrixRoots(catalog.value).size > 1)} · fler som kan ${s}` : `Fler som kan ${s}`
}

const thresholds = computed(() => store.planning?.settings)
const hidden = computed(() => new Set(person.value?.hiddenSections ?? []))
// Den som får redigera sidan får all data, men dolda delar visas inte på sidan (som för andra).
const shows = (key) => !hidden.value.has(key)
const about = computed(() => sanitizeHtml(person.value?.aboutHtml))
const coverColor = computed(() => person.value?.coverColor || person.value?.team?.color || null)
const subtitle = computed(() => {
  const p = person.value
  if (!p) return ''
  const role = [p.role, p.type === 'Konsult' ? 'konsult' : p.type === 'Praktikant' ? 'praktikant' : null].filter(Boolean).join(', ')
  return [role, p.isTeamLead ? 'teamledare' : null].filter(Boolean).join(' · ')
})
const windowPct = computed(() => {
  const p = person.value
  if (!p?.windowCapacity) return null
  const v = pct(sumArr(p.windowAllocated), sumArr(p.windowCapacity))
  return Number.isFinite(v) ? Math.round(v) : null
})
const yearSum = computed(() => ({ a: sumArr(person.value?.yearAllocated), c: sumArr(person.value?.yearCapacity) }))
// Graden i dag och nästa ändring (v1.15), sedan anställningens start och slut.
const availability = computed(() => {
  const p = person.value
  const parts = [`${p.employmentNow ?? p.employmentPercent} %`]
  const next = nextChange(p.employmentPercent, p.employmentPeriods ?? [])
  if (next) parts.push(`${next.percent} % från ${dateText(next.date)}`)
  const employed = [p.startDate && `från ${fmtDate(p.startDate)}`, p.endDate && `till ${fmtDate(p.endDate)}`].filter(Boolean)
  if (employed.length) parts.push(`anställd ${employed.join(' ')}`)
  return parts.join(' · ')
})
// Perioder med annan grad som pågår eller kommer. Anteckningen finns bara med för den som får se den.
const periods = computed(() => (person.value?.employmentPeriods ?? []).filter((x) => !x.endDate || x.endDate >= todayIso()))
// Fokusområden (v1.17): de personen är områdesansvarig för först.
const focusAreas = computed(() => person.value?.focusAreas ?? [])
const responsibleFor = computed(() => focusAreas.value.filter((f) => f.isResponsible))
const editLabel = computed(() => (person.value?.isSelf ? 'Redigera min sida' : 'Redigera sidan'))

// Kompetensplanen (v1.20): personen själv, samordnare och admin ser planen, planerare bara önskemålen.
// Andra får 404 och ser inget kort. Ingen öppen planperiod ger null.
const competencyPlan = ref(undefined)
watch(
  () => [person.value?.id, store.me?.id],
  async ([id, me]) => {
    competencyPlan.value = undefined
    if (!id || !me) return
    try {
      competencyPlan.value = await api.get(`/api/people/${id}/competency-plan`)
    } catch {
      competencyPlan.value = undefined
    }
  },
  { immediate: true },
)
// Medarbetarsamtal (v1.28): chefen sätts av planerare och admin. Överenskommelserna syns bara för personen och chefen
// (servern svarar 204 för alla andra).
const manager = ref(null)
const conversationActions = ref(null)
watch(
  () => [person.value?.slug, store.me?.id],
  async ([slug, me]) => {
    manager.value = null
    conversationActions.value = null
    if (!slug || !me || import.meta.env.VITE_DEMO === 'true') return
    const key = encodeURIComponent(slug)
    api.get(`/api/people/${key}/conversation-actions`).then((r) => (conversationActions.value = r)).catch(() => {})
    if (canPlan.value) api.get(`/api/people/${key}/manager`).then((r) => (manager.value = r)).catch(() => {})
  },
  { immediate: true },
)
// Kalendern (v1.43): kommande annan ort eller tjänsteresa, de närmaste tre månaderna. Bara för inloggade.
const travels = ref([])
watch(
  () => [person.value?.id, absencesEnabled.value],
  async ([id, on]) => {
    travels.value = []
    if (!id || !on) return
    try {
      const res = await api.get('/api/calendar?from=' + todayIso() + '&to=' + addDays(todayIso(), 92))
      if (person.value?.id === id) travels.value = upcomingFor(res.locations, id, res.today)
    } catch {
      travels.value = []
    }
  },
  { immediate: true },
)
// Checklistor när någon börjar eller slutar (v1.39). Servern skickar bara de som den inloggade får se.
const checklists = ref(null)
const starting = ref(false)
const startKinds = computed(() => [checklists.value?.canStartBorjar && 'Borjar', checklists.value?.canStartSlutar && 'Slutar'].filter(Boolean))
async function loadChecklists() {
  if (!person.value || !absencesEnabled.value) return (checklists.value = null)
  const id = person.value.id
  try {
    const res = await api.get(`/api/checklists/person/${id}`)
    if (person.value?.id === id) checklists.value = res
  } catch {
    checklists.value = null
  }
}
watch(
  () => [person.value?.id, store.me?.id],
  async () => {
    checklists.value = null
    await loadChecklists()
    if (route.hash !== '#checklista' || !checklists.value?.checklists.length) return
    await nextTick()
    document.getElementById('checklista')?.scrollIntoView({ block: 'start' })
  },
  { immediate: true },
)
function updateChecklist(list) {
  checklists.value.checklists = checklists.value.checklists.map((c) => (c.id === list.id ? list : c))
}
// Datumet och fakta på sidan kan ha ändrats, t.ex. när det berättas för teamet.
async function reloadAll() {
  await load(person.value.slug)
  await loadChecklists()
}

async function setManager(id) {
  try {
    await api.put(`/api/people/${encodeURIComponent(person.value.slug)}/manager`, { managerUserId: id ? Number(id) : null })
    manager.value = await api.get(`/api/people/${encodeURIComponent(person.value.slug)}/manager`)
    toast(id ? `${manager.value.managerName} är chef för ${person.value.name}.` : 'Chefen är borttagen.')
    loadChecklists()
  } catch (e) {
    toastError(e)
  }
}

const planWishes = computed(() => {
  const p = competencyPlan.value
  if (!p) return []
  const groups = []
  for (const w of p.wishes.filter((x) => x.stillRelevant !== false)) {
    const label = wishKindLabel(w.kind)
    const g = groups.find((x) => x.label === label)
    if (g) g.items.push(w.text)
    else groups.push({ label, items: [w.text] })
  }
  return groups
})
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/utvecklare">Utvecklare</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>{{ person?.name ?? '…' }}</span>
    </nav>

    <div v-if="error" class="card empty">
      <Icon name="user" :size="28" />
      <h3>{{ error.status === 404 ? 'Personen finns inte' : 'Kunde inte visa sidan' }}</h3>
      <p>{{ error.status === 404 ? 'Adressen kan vara fel, eller så har personen slutat.' : error.message }}</p>
      <RouterLink class="btn" to="/utvecklare">Visa alla utvecklare</RouterLink>
    </div>
    <div v-else-if="!person" class="skeleton" style="height: 420px; border-radius: 10px" />

    <template v-else>
      <section class="card profile">
        <div class="cover" :class="person.coverPattern" :style="coverColor ? { '--cover': coverColor } : null" />
        <div class="profile-head">
          <PersonPhoto class="photo" :id="person.id" :name="person.name" :version="person.photoVersion" :size="116" />
          <div class="ph-text">
            <h1>{{ person.name }}<SubstituteBadge :name="person.name" /> <span v-if="!person.isActive" class="chip">Inaktiv</span> <PhaseBadge :person="person" /></h1>
            <p class="muted">
              {{ subtitle }}<template v-if="subtitle && person.team"> · </template>
              <RouterLink v-if="person.team" :to="`/team/${person.team.slug}`">{{ person.team.name }}</RouterLink>
            </p>
            <span v-if="person.status" class="status-bubble"><span class="sr-only">Just nu:</span>{{ person.status }}</span>
            <span v-if="responsibleFor.length" class="row wrap resp-row">
              <RouterLink v-for="f in responsibleFor" :key="f.id" class="badge resp" :to="{ path: '/utvecklare', query: { fokus: f.slug } }" :title="`Alla med fokus på ${f.name}`">
                <Icon name="target" :size="13" /> Områdesansvarig {{ f.name }}
              </RouterLink>
            </span>
          </div>
          <div class="row wrap ph-actions">
            <RouterLink v-if="person.canEdit" class="btn primary" :to="`/person/${person.slug}/redigera`"><Icon name="edit" :size="16" /> {{ editLabel }}</RouterLink>
            <RouterLink class="btn" :to="{ path: '/planering', query: { q: person.name } }"><Icon name="table" :size="16" /> Visa i planeringen</RouterLink>
            <button v-if="startKinds.length" class="btn" type="button" @click="starting = true"><Icon name="check" :size="16" /> Starta checklista</button>
            <LeadershipButton type="Person" :id="person.id" :label="person.name" />
            <button class="btn" type="button" @click="copyLink(`/person/${person.slug}`)"><Icon name="link" :size="16" /> Kopiera länk</button>
          </div>
        </div>
      </section>

      <ChecklistCard v-for="c in checklists?.checklists ?? []" :key="`${c.id}-${c.closed}`" :list="c" @updated="updateChecklist" @reload="reloadAll" />
      <ChecklistStartDialog v-if="starting" :kinds="startKinds" :resource-id="person.id" @close="starting = false" @started="reloadAll" />

      <div class="cols-21">
        <div class="col">
          <section class="card">
            <header class="card-head"><h2>Om mig</h2></header>
            <!-- eslint-disable-next-line vue/no-v-html -- saneras både på servern och här -->
            <div v-if="about" class="card-body rich" v-html="about" />
            <div v-else class="card-body muted">
              {{ person.canEdit ? 'Berätta vad du jobbar med och vad andra kan fråga dig om.' : `${person.name.split(' ')[0]} har inte skrivit något här än.` }}
              <RouterLink v-if="person.canEdit" :to="`/person/${person.slug}/redigera`">Skriv något</RouterLink>
            </div>
          </section>

          <section v-if="person.assignments && shows('uppdrag')" class="card">
            <header class="card-head">
              <h2>{{ person.isSelf ? 'Mina uppdrag' : 'Uppdrag' }}</h2>
              <span class="spacer" />
              <span class="hint">Planerade timmar de kommande månaderna</span>
            </header>
            <div v-if="!person.assignments.length" class="card-body muted">Inga planerade uppdrag de kommande månaderna.</div>
            <div v-else class="table-wrap">
              <table class="table">
                <thead>
                  <tr>
                    <th>Uppdrag</th>
                    <th>Tidkod</th>
                    <th>Status</th>
                    <th v-for="(m, i) in person.months" :key="i" class="num">{{ monthLabel(m) }}</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="a in person.assignments" :key="a.id">
                    <td>
                      <RouterLink :to="`/uppdrag/${a.id}`">{{ a.name }}</RouterLink>
                      <span v-if="a.objectName" class="chip dot obj" :style="{ '--chip-color': a.objectColor }">{{ a.objectName }}</span>
                    </td>
                    <td>
                      <TimeCode v-if="defaultCode(a.timeCodes)" :code="defaultCode(a.timeCodes)" :more="(a.timeCodes?.length ?? 1) - 1" />
                      <!-- Utan egen tidkod: grund-tidkoden från objektet (v1.12). -->
                      <TimeCode v-else-if="a.inheritedCode" :code="a.inheritedCode" />
                      <span v-else class="faint">–</span>
                    </td>
                    <td><span class="badge" :class="`st-${a.status}`">{{ STATUS[a.status] }}</span></td>
                    <td v-for="(h, i) in a.hours" :key="i" class="num">{{ h ? fmt(h) : '–' }}</td>
                  </tr>
                </tbody>
                <tfoot v-if="person.windowCapacity">
                  <tr>
                    <th colspan="3">Summa mot kapacitet</th>
                    <td v-for="(m, i) in person.months" :key="i" class="sum-cell">
                      <OccCell :allocated="person.windowAllocated[i]" :capacity="person.windowCapacity[i]" :label="`${person.name}, ${monthLabel(m)}`" :thresholds="thresholds" />
                      <span class="faint xs num">av {{ fmt(person.windowCapacity[i]) }} h</span>
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>
          </section>

          <section v-if="person.yearCapacity && shows('belaggning')" class="card">
            <header class="card-head">
              <h2>Beläggning {{ year }}</h2>
              <span class="spacer" />
              <div class="row">
                <button class="btn ghost icon sm" type="button" aria-label="Föregående år" @click="changeYear(-1)"><Icon name="chevron-left" :size="16" /></button>
                <button class="btn ghost icon sm" type="button" aria-label="Nästa år" @click="changeYear(1)"><Icon name="chevron-right" :size="16" /></button>
              </div>
            </header>
            <div class="card-body stack">
              <div class="year-grid">
                <div v-for="(m, i) in MONTHS" :key="m" class="yg-cell">
                  <span class="faint xs">{{ m }}</span>
                  <OccCell :allocated="person.yearAllocated[i]" :capacity="person.yearCapacity[i]" :month="i" :label="person.name" mode="percent" :thresholds="thresholds" />
                </div>
              </div>
              <p class="muted small">
                {{ fmt(yearSum.a) }} av {{ fmt(yearSum.c) }} h planerat under {{ year }}<template v-if="windowPct !== null">, {{ windowPct }} % de kommande tre månaderna</template>.
              </p>
            </div>
          </section>
        </div>

        <aside class="col">
          <section v-if="person.skills.length && shows('kompetenser')" class="card">
            <header class="card-head"><h2>Kompetenser</h2></header>
            <div class="card-body skill-groups">
              <div v-for="g in skillGroups" :key="g.title" class="skill-group">
                <h3 v-if="g.title" class="faint xs">{{ g.title }}</h3>
                <div class="tags">
                  <RouterLink v-for="s in g.skills" :key="s" class="tag" :to="{ path: '/utvecklare', query: { kompetens: s } }" :title="skillTitle(s)">{{ s }}</RouterLink>
                </div>
              </div>
            </div>
          </section>

          <section v-if="person.links?.length || person.canEdit" class="card">
            <header class="card-head"><h2>Länkar</h2></header>
            <LinkList v-if="person.links?.length" :links="person.links" />
            <div v-else class="card-body muted small">
              Lägg till länkar till till exempel GitHub, din kalender eller en blogg.
              <RouterLink :to="`/person/${person.slug}/redigera`">Lägg till länk</RouterLink>
            </div>
          </section>

          <section v-if="competencyPlan" class="card plan-card">
            <header class="card-head">
              <h2>{{ competencyPlan.access === 'full' ? 'Kompetensplan' : 'Önskemål' }}</h2>
              <span class="muted small">{{ competencyPlan.period.name }}</span>
            </header>
            <div class="card-body stack">
              <template v-if="competencyPlan.access === 'full'">
                <p class="plan-line">
                  <span class="badge plan-status" :class="`s-${competencyPlan.status}`">{{ PLAN_STATUS[competencyPlan.status] }}</span>
                  <span class="muted small">
                    {{ filledRows(competencyPlan.rows) }} av {{ competencyPlan.rows.length }} rader ifyllda ·
                    {{ countMoves(competencyPlan.rows) }} förflyttningar
                  </span>
                </p>
                <RouterLink class="btn sm" :class="{ primary: competencyPlan.isSelf && competencyPlan.status === 'Utkast' }" :to="`/person/${person.slug}/kompetensplan`">
                  {{ competencyPlan.isSelf && competencyPlan.status === 'Utkast' ? 'Fyll i din plan' : 'Öppna planen' }}
                </RouterLink>
                <p class="muted small">Syns för {{ competencyPlan.isSelf ? 'dig' : person.name }}, utbildningssamordnare och admin.</p>
              </template>
              <template v-else>
                <p v-if="competencyPlan.goalNow" class="small">{{ competencyPlan.goalNow }}</p>
                <dl v-if="planWishes.length || competencyPlan.targetRole" class="dl small">
                  <template v-if="competencyPlan.targetRole">
                    <dt>Vill utvecklas mot</dt>
                    <dd>{{ competencyPlan.targetRole }}</dd>
                  </template>
                  <template v-for="g in planWishes" :key="g.label">
                    <dt>{{ g.label }}</dt>
                    <dd>{{ g.items.join(', ') }}</dd>
                  </template>
                </dl>
                <p v-else-if="!competencyPlan.goalNow" class="muted small">Inga önskemål ifyllda.</p>
                <RouterLink class="small" :to="`/person/${person.slug}/kompetensplan`">Alla önskemål</RouterLink>
              </template>
            </div>
          </section>

          <section v-if="conversationActions" class="card">
            <header class="card-head">
              <h2>Överenskommelser från medarbetarsamtalet</h2>
              <span class="muted small">{{ conversationActions.periodName }}</span>
            </header>
            <ul class="card-body conv-actions">
              <li v-for="a in conversationActions.actions" :key="a.id" :class="{ struck: a.status === 'Struken' }">
                <span class="a-text">{{ a.text }}</span>
                <span class="muted small">
                  {{ a.owner }}<template v-if="a.dueOn"> · senast {{ fmtDate(a.dueOn) }}</template> ·
                  <span class="badge">{{ ACTION_STATUS[a.status] ?? a.status }}</span>
                </span>
              </li>
              <li v-if="!conversationActions.actions.length" class="muted small">Inga överenskommelser.</li>
            </ul>
            <p class="card-body muted small">
              Syns bara för {{ person.isSelf ? 'dig och din chef' : `${person.name} och dig` }}.
              <RouterLink :to="`/medarbetarsamtal/${conversationActions.conversationId}`">Öppna samtalet</RouterLink>
            </p>
          </section>

          <section class="card">
            <header class="card-head"><h2>Fakta</h2></header>
            <dl class="card-body dl">
              <dt>Team</dt>
              <dd>
                <RouterLink v-if="person.team" :to="`/team/${person.team.slug}`" class="chip dot" :style="{ '--chip-color': person.team.color }">{{ person.team.name }}</RouterLink>
                <span v-else class="faint">Inget team</span>
              </dd>
              <dt>Roll</dt>
              <dd>{{ person.role ?? '–' }}{{ person.type !== 'Intern' ? ` (${person.type.toLowerCase()})` : '' }}</dd>
              <template v-if="focusAreas.length">
                <dt>{{ focusAreas.length === 1 ? 'Fokusområde' : 'Fokusområden' }}</dt>
                <dd class="tags focus-tags">
                  <RouterLink v-for="f in focusAreas" :key="f.id" class="tag" :class="{ on: f.isResponsible }" :to="{ path: '/utvecklare', query: { fokus: f.slug } }" :title="f.isResponsible ? `Områdesansvarig för ${f.name}` : `Fler med fokus på ${f.name}`">
                    <Icon v-if="f.isResponsible" name="target" :size="11" />{{ f.name }}
                  </RouterLink>
                </dd>
              </template>
              <dt>Tillgänglighet</dt>
              <dd>{{ availability }}</dd>
              <template v-if="periods.length">
                <dt>Sysselsättning</dt>
                <dd>
                  <span v-for="x in periods" :key="x.id" class="abs">{{ periodText(x) }}{{ x.note ? ` (${x.note})` : '' }}</span>
                </dd>
              </template>
              <template v-if="travels.length">
                <dt>Annan ort</dt>
                <dd>
                  <span v-for="l in travels.slice(0, 4)" :key="l.id" class="abs">
                    {{ l.place }} {{ calendarPeriod(l.startDate, l.endDate, new Date().getFullYear()) }}{{ l.comment ? ` (${l.comment})` : '' }}
                  </span>
                  <RouterLink to="/kalender" class="small">Kalendern</RouterLink>
                </dd>
              </template>
              <template v-if="shows('belaggning') && person.absences.length">
                <dt>Frånvaro</dt>
                <dd>
                  <span v-for="a in person.absences" :key="`${a.year}-${a.month}`" class="abs">
                    {{ MONTH_NAMES[a.month - 1] }}{{ a.year !== new Date().getFullYear() ? ` ${a.year}` : '' }}: {{ a.reason ?? 'avvikande kapacitet' }} ({{ fmt(a.hours) }} h)
                  </span>
                </dd>
              </template>
              <template v-if="manager">
                <dt>Chef</dt>
                <dd>
                  <select class="input sm" :value="manager.managerUserId ?? ''" aria-label="Chef" @change="setManager($event.target.value)">
                    <option value="">Ingen chef</option>
                    <option v-if="manager.managerUserId && !manager.managerActive" :value="manager.managerUserId" disabled>
                      {{ manager.managerName }}, inaktivt konto
                    </option>
                    <option v-for="c in manager.candidates" :key="c.id" :value="c.id">{{ c.name }}</option>
                  </select>
                  <small v-if="manager.managerUserId && !manager.managerActive" class="danger-text block">
                    Chefens konto är inaktivt eller saknar Funktionschef. Välj chefen igen.
                  </small>
                  <small v-if="!manager.candidates.length" class="faint block">Ge någon tilläggsrollen Funktionschef under Admin först.</small>
                </dd>
              </template>
              <template v-if="person.accountRole">
                <dt>Inloggning</dt>
                <dd><span class="badge role">{{ ROLES[person.accountRole] }}</span></dd>
              </template>
            </dl>
          </section>

          <section v-if="person.recentChanges && shows('andringar')" class="card">
            <header class="card-head"><h2>Senaste ändringar</h2></header>
            <div v-if="!person.recentChanges.length" class="card-body muted small">Inga ändringar ännu.</div>
            <ul v-else class="changes">
              <li v-for="c in person.recentChanges" :key="c.id">
                <p>{{ c.summary }}</p>
                <span class="faint xs">{{ c.user }} · <time :datetime="c.timestamp" :title="fmtDateTime(c.timestamp)">{{ fmtRelative(c.timestamp) }}</time></span>
              </li>
            </ul>
            <div class="card-body more">
              <RouterLink class="small" :to="{ path: '/andringar', query: { resurs: person.id } }">Visa alla ändringar</RouterLink>
            </div>
          </section>

          <p v-if="person.canEdit && hidden.size" class="faint xs">
            <Icon name="lock" :size="12" /> Dolt för andra: {{ [...hidden].map((h) => ({ uppdrag: 'uppdrag', belaggning: 'beläggning', kompetenser: 'kompetenser', andringar: 'ändringar' })[h]).join(', ') }}.
          </p>
        </aside>
      </div>
    </template>
  </div>
</template>

<style scoped>
.profile {
  margin-bottom: var(--sp-4);
  overflow: hidden;
}
.profile .cover {
  height: 128px;
}
.profile-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  gap: var(--sp-3) var(--sp-5);
  padding: var(--sp-3) var(--sp-5) var(--sp-5);
}
/* Bara bilden ligger över omslaget, så namnet alltid står på kortets bakgrund. */
.photo {
  margin-top: -66px;
  border: 4px solid var(--surface);
  box-shadow: var(--sh-1);
}
.ph-actions {
  align-self: flex-end;
}
.ph-text {
  flex: 1 1 280px;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 6px;
  min-width: 0;
}
.ph-text h1 {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.obj {
  margin-left: 8px;
}
.sum-cell {
  min-width: 80px;
}
.sum-cell .xs {
  display: block;
  text-align: right;
  margin-top: 2px;
}
tfoot th {
  text-align: left;
  font-weight: 600;
  border-bottom: none;
  position: static;
}
.year-grid {
  display: grid;
  grid-template-columns: repeat(6, minmax(0, 1fr));
  gap: 6px;
}
.yg-cell {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.abs {
  display: block;
}
.resp-row {
  gap: 6px;
}
.badge.resp {
  gap: 4px;
  background: var(--accent-soft);
  color: var(--accent);
  text-decoration: none;
}
.badge.resp:hover {
  text-decoration: underline;
}
.focus-tags {
  gap: 4px;
}
.focus-tags .tag.on {
  gap: 3px;
  background: var(--accent-soft);
  color: var(--accent);
}
.badge.role {
  background: var(--accent-soft);
  color: var(--accent);
}
.changes {
  list-style: none;
  margin: 0;
  padding: 0;
}
.changes li {
  padding: 10px var(--sp-4);
  border-bottom: 1px solid var(--border);
  font-size: var(--fs-table);
  overflow-wrap: anywhere;
}
.more {
  padding-top: var(--sp-2);
  padding-bottom: var(--sp-3);
}
@media (max-width: 767px) {
  .profile-head {
    padding: var(--sp-3) var(--sp-4) var(--sp-4);
  }
  .year-grid {
    grid-template-columns: repeat(4, minmax(0, 1fr));
  }
}
.plan-card .stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  align-items: flex-start;
}
.plan-card p {
  margin: 0;
}
.plan-line {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}
.plan-status {
  background: var(--surface-3);
}
.plan-status.s-Inlamnad {
  background: var(--accent-soft);
  color: var(--accent);
}
.plan-status.s-Avstamd {
  background: var(--accent);
  color: var(--on-accent);
}
.skill-groups {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.skill-group h3 {
  margin: 0 0 6px;
  font-weight: 600;
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.conv-actions {
  list-style: none;
  margin: 0;
  display: grid;
  gap: 8px;
}
.conv-actions li {
  display: grid;
  gap: 2px;
}
.conv-actions li.struck > .a-text {
  text-decoration: line-through;
  opacity: 0.6;
}
</style>
