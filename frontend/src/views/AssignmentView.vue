<script setup>
// Uppdragssida (/uppdrag/:id, v1.11): visa ett uppdrag utan att redigera det. Grunduppgifter, tidkoder att kopiera,
// kopplingar (objekt, applikationer, team) och vem som är bemannad, med timmar per månad.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store } from '../store.js'
import { MONTHS } from '../utils/calc.js'
import { STATUS, OBJECT_TYPES, fmt, fmtDate } from '../utils/format.js'
import { copyLink } from '../utils/pages.js'
import { codeText, codesTable, copyText, objectWord } from '../utils/timecode.js'
import Icon from '../components/Icon.vue'
import LeadershipButton from '../components/LeadershipButton.vue'
import BrowseNav from '../components/BrowseNav.vue'
import TimeCode from '../components/TimeCode.vue'
import PersonPhoto from '../components/PersonPhoto.vue'
import AssignmentDialog from '../components/AssignmentDialog.vue'
import ContactName from '../components/ContactName.vue'
import SkillMatchCard from '../components/SkillMatchCard.vue'
import SkillNeedsCard from '../components/SkillNeedsCard.vue'

const route = useRoute()
const router = useRouter()
const page = ref(null)
const error = ref(null)
const year = computed(() => store.planningYear ?? store.year)
const currentMonth = computed(() => (page.value?.year === new Date().getFullYear() ? new Date().getMonth() : -1))

async function load(id = route.params.id) {
  error.value = null
  try {
    const p = await api.get(`/api/assignments/${encodeURIComponent(id)}/page?year=${year.value}`)
    page.value = p
    document.title = `${p.name} · PULS`
  } catch (e) {
    page.value = null
    error.value = e
  }
}
watch(
  () => route.params.id,
  (id) => id && route.name === 'assignment' && load(id),
  { immediate: true },
)
watch(year, () => page.value && load(page.value.id))
// Någon annan ändrade något (planeringen laddas om): hämta sidan igen.
watch(
  () => store.planning?.lastChangeId,
  (v, old) => old !== undefined && v !== old && page.value && load(page.value.id),
)

// Föregående/nästa (v1.37.3): standardordningen är uppdragen som inte är klara, i prioritetsordning som på listsidan.
const asgFallback = computed(() =>
  (store.planning?.assignments ?? []).filter((x) => x.status !== 'Klar').map((x) => ({ key: x.id, name: x.name })),
)

const progress = computed(() => {
  const p = page.value
  if (!p) return 0
  return p.estimatedHours ? Math.min(100, (p.allocatedTotal / p.estimatedHours) * 100) : p.allocatedTotal ? 100 : 0
})
const remainingState = computed(() => (page.value?.remaining < 0 ? 'over' : page.value?.remaining === 0 ? 'done' : ''))
const period = computed(() => {
  const p = page.value
  if (!p?.startDate && !p?.endDate) return null
  return `${p.startDate ? fmtDate(p.startDate) : '…'} – ${p.endDate ? fmtDate(p.endDate) : '…'}`
})
// Ansvarigt team eller ansvarig resurs från objektet (v1.36).
const responsible = computed(() => {
  const o = page.value?.object
  if (o?.responsibleTeam) return { label: 'Ansvarigt team', team: o.responsibleTeam }
  if (o?.responsiblePerson) return { label: 'Ansvarig resurs', person: o.responsiblePerson }
  return null
})
const peopleTotal = computed(() => (page.value?.people ?? []).reduce((s, p) => s + p.totalHours, 0))

// ---- Kopiera ----
const copyAll = () => copyText(codesTable([page.value]), page.value.timeCodes.length > 1 ? `Alla ${page.value.timeCodes.length} tidkoder` : 'Tidkoden')
const copyCode = (c) => copyText(codeText(c), `Tidkoden ${codeText(c)}`)

// ---- Redigera ----
const dlg = reactive({ open: false, assignment: null })
function edit() {
  const p = page.value
  // Planeringen har alla uppdrag med det som formuläret behöver. Finns det inte där byggs det från sidan.
  const a = store.planning?.assignments.find((x) => x.id === p.id) ?? {
    id: p.id,
    name: p.name,
    objectId: p.object?.id ?? null,
    estimatedHours: p.estimatedHours,
    status: p.status,
    priority: p.priority,
    startDate: p.startDate,
    endDate: p.endDate,
    requester: p.requester,
    responsible: p.responsible,
    description: p.description,
    timeCodes: p.timeCodes,
    applicationIds: p.applications.map((x) => x.id),
    allocatedTotal: p.allocatedTotal,
    allocatedYear: p.allocatedYear,
  }
  Object.assign(dlg, { open: true, assignment: a })
}
// Kompetensbehov (v1.37): sparade behov läggs in på sidan och i planeringen, så att Tilldela ser dem direkt.
function needsSaved(skills) {
  page.value = { ...page.value, skills }
  const a = store.planning?.assignments.find((x) => x.id === page.value.id)
  if (a) a.skills = skills
}
function removed() {
  dlg.open = false
  router.push('/uppdrag')
}
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/uppdrag">Uppdrag</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>{{ page?.name ?? '…' }}</span>
      <BrowseNav kind="uppdrag" :current="page?.id" :fallback="asgFallback" :to="(k) => `/uppdrag/${k}`" />
    </nav>

    <div v-if="error" class="card empty">
      <Icon name="briefcase" :size="28" />
      <h3>{{ error.status === 404 ? 'Uppdraget finns inte' : 'Kunde inte visa uppdraget' }}</h3>
      <p>{{ error.status === 404 ? 'Adressen kan vara fel, eller så har uppdraget tagits bort.' : error.message }}</p>
      <RouterLink class="btn" to="/uppdrag">Visa alla uppdrag</RouterLink>
    </div>
    <div v-else-if="!page" class="skeleton" style="height: 360px; border-radius: 10px" />

    <template v-else>
      <section class="card hero" :style="{ '--team': page.object?.color }">
        <div class="hero-top">
          <div class="hero-title">
            <h1>
              {{ page.name }}
              <span class="badge" :class="`st-${page.status}`">{{ STATUS[page.status] }}</span>
              <span v-if="page.upgradeFrom" class="chip upg" :title="`Uppgraderingsuppdrag: uppgraderar bort ${page.upgradeFrom}`"><Icon name="refresh" :size="12" /> Uppgradering</span>
            </h1>
            <span class="url">/uppdrag/{{ page.id }}</span>
            <p class="muted">
              <template v-if="page.object">{{ OBJECT_TYPES[page.object.type] }} <strong>{{ page.object.name }}</strong></template>
              <template v-else>Inget förvaltningsobjekt eller projekt</template>
              <template v-if="responsible"> · {{ responsible.label.toLowerCase() }} <strong>{{ (responsible.team ?? responsible.person).name }}</strong></template>
              <template v-if="page.backlogRank"> · plats {{ page.backlogRank }} i backloggen</template>
              <template v-if="period"> · {{ period }}</template>
            </p>
          </div>
          <div class="row wrap hero-actions">
            <button v-if="page.canEdit" class="btn primary" type="button" @click="edit"><Icon name="edit" :size="16" /> Redigera</button>
            <LeadershipButton type="Uppdrag" :id="page.id" :label="page.name" />
            <button class="btn" type="button" @click="copyLink(`/uppdrag/${page.id}`)"><Icon name="link" :size="16" /> Kopiera länk</button>
          </div>
        </div>

        <div class="kpis">
          <div class="kpi">
            <span class="k">Estimat</span>
            <span class="v num">{{ fmt(page.estimatedHours) }} h</span>
          </div>
          <div class="kpi">
            <span class="k">Fördelat totalt</span>
            <span class="v num">{{ fmt(page.allocatedTotal) }} h</span>
          </div>
          <div class="kpi">
            <span class="k">Kvar att fördela</span>
            <span class="v num" :class="{ 'danger-text': page.remaining < 0, 'success-text': page.remaining === 0 }">
              {{ page.remaining < 0 ? `${fmt(-page.remaining)} h över` : page.remaining === 0 ? '✓ Allt fördelat' : `${fmt(page.remaining)} h` }}
            </span>
          </div>
          <div class="kpi">
            <span class="k">Planerat {{ page.year }}</span>
            <span class="v num">{{ fmt(page.allocatedYear) }} h</span>
          </div>
        </div>
        <div class="progress" :class="remainingState" :title="`${fmt(page.allocatedTotal)} av ${fmt(page.estimatedHours)} h fördelat`">
          <div class="fill" :style="{ width: progress + '%' }" />
        </div>
      </section>

      <div class="cols-21">
        <div class="col">
          <section class="card">
            <header class="card-head">
              <h2>Tidkoder</h2>
              <span v-if="page.timeCodes.length" class="chip">{{ page.timeCodes.length }}</span>
              <span class="spacer" />
              <button v-if="page.timeCodes.length || page.inheritedCode" class="btn sm" type="button" title="Kopiera alla tidkoder som en tabell, för Excel eller tidrapporten" @click="copyAll">
                <Icon name="copy" :size="14" /> Kopiera {{ page.timeCodes.length > 1 ? 'alla' : 'tidkoden' }}
              </button>
            </header>
            <!-- Utan egen tidkod gäller grund-tidkoden från objektet (v1.12), märkt med var den kommer från. -->
            <!-- Beskrivningen är en del av tidkoden och står efter SpecKod (v1.14.2). Bredvid: standard och varifrån. -->
            <ul v-if="!page.timeCodes.length && page.inheritedCode" class="codes">
              <li class="code-row">
                <TimeCode :code="{ ...page.inheritedCode, objectName: null }" class="code-big" />
                <span class="code-label">
                  <strong>Grund-tidkod</strong>
                  <span class="faint xs">från {{ objectWord(page.inheritedCode.objectType) }} {{ page.inheritedCode.objectName }}</span>
                </span>
                <button class="btn sm ghost" type="button" :aria-label="`Kopiera hela tidkoden ${codeText(page.inheritedCode)}`" title="Kopiera hela koden med mellanslag" @click="copyCode(page.inheritedCode)">
                  <Icon name="copy" :size="14" /> Hela koden
                </button>
                <p v-if="page.inheritedCode.description" class="code-desc muted small pre">{{ page.inheritedCode.description }}</p>
                <p class="code-desc faint xs row wrap">
                  <span>Uppdraget har ingen egen tidkod, så grund-tidkoden från {{ objectWord(page.inheritedCode.objectType) }} gäller.</span>
                  <button v-if="page.canEdit" class="btn sm" type="button" @click="edit"><Icon name="plus" :size="14" /> Lägg till egen tidkod</button>
                </p>
              </li>
            </ul>
            <div v-else-if="!page.timeCodes.length" class="card-body muted row wrap">
              <span>Uppdraget har ingen tidkod än.</span>
              <button v-if="page.canEdit" class="btn sm" type="button" @click="edit"><Icon name="plus" :size="14" /> Lägg till tidkod</button>
            </div>
            <ul v-else class="codes">
              <li v-for="c in page.timeCodes" :key="c.id" class="code-row">
                <TimeCode :code="c" class="code-big" />
                <span class="code-label">
                  <span v-if="c.isDefault && page.timeCodes.length > 1" class="chip xs-chip" title="Standardkoden visas först i listorna">Standard</span>
                </span>
                <button class="btn sm ghost" type="button" :aria-label="`Kopiera hela tidkoden ${codeText(c)}`" title="Kopiera hela koden med mellanslag" @click="copyCode(c)">
                  <Icon name="copy" :size="14" /> Hela koden
                </button>
                <p v-if="c.description" class="code-desc muted small pre">{{ c.description }}</p>
              </li>
            </ul>
            <p class="card-body faint xs hint-text">
              Klicka på ProjKod, VHTKod, SpecKod eller beskrivningen för att kopiera just det fältet till tidrapporten. Kopiera alla ger en tabell som kan klistras in i Excel.
            </p>
          </section>

          <section class="card">
            <header class="card-head">
              <h2>Bemanning {{ page.year }}</h2>
              <span class="chip">{{ page.people.length }} {{ page.people.length === 1 ? 'person' : 'personer' }}</span>
              <span class="spacer" />
              <RouterLink v-if="page.canEdit" class="btn sm" to="/planering"><Icon name="table" :size="14" /> Planera</RouterLink>
            </header>
            <div v-if="!page.people.length" class="card-body muted">
              Ingen är bemannad på uppdraget än.<template v-if="page.canEdit"> Tilldela resurser i backloggen eller planeringen.</template>
            </div>
            <div v-else class="table-wrap staff-wrap">
              <table class="table staff">
                <thead>
                  <tr>
                    <th class="p-col">Person</th>
                    <th v-for="(m, i) in MONTHS" :key="m" class="num m" :class="{ cur: i === currentMonth }">{{ m }}</th>
                    <th class="num tot">{{ page.year }}</th>
                    <th class="num tot" title="Alla år">Totalt</th>
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="p in page.people" :key="p.id" :class="{ inactive: !p.isActive }">
                    <td class="p-col">
                      <span class="person">
                        <PersonPhoto :id="p.id" :name="p.name" :version="p.photoVersion" :size="26" />
                        <span class="p-text">
                          <RouterLink v-if="p.slug" :to="`/person/${p.slug}`" class="pl-name ellipsis">{{ p.name }}</RouterLink>
                          <span v-else class="ellipsis">{{ p.name }}</span>
                          <span class="faint xs ellipsis">
                            {{ [p.role, p.team?.name].filter(Boolean).join(' · ') }}<template v-if="!p.isActive"> · inaktiv</template>
                          </span>
                        </span>
                        <span v-if="p.note" class="chip note" :title="p.note">💬</span>
                      </span>
                    </td>
                    <td v-for="(h, i) in p.hours" :key="i" class="num m" :class="{ cur: i === currentMonth }">{{ h ? fmt(h) : '' }}</td>
                    <td class="num tot strong">{{ fmt(p.yearHours) }}</td>
                    <td class="num tot muted">{{ fmt(p.totalHours) }}</td>
                  </tr>
                </tbody>
                <tfoot>
                  <tr>
                    <th class="p-col" scope="row">Summa</th>
                    <td v-for="(h, i) in page.monthTotals" :key="i" class="num m strong" :class="{ cur: i === currentMonth }">{{ h ? fmt(h) : '' }}</td>
                    <td class="num tot strong">{{ fmt(page.allocatedYear) }}</td>
                    <td class="num tot strong">{{ fmt(peopleTotal) }}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          </section>

          <SkillMatchCard :assignment-id="page.id" :year="page.year" :needs="page.skills ?? []" />

          <section class="card">
            <header class="card-head"><h2>Om uppdraget</h2></header>
            <dl class="card-body facts">
              <dt>Status</dt>
              <dd>
                <span class="badge" :class="`st-${page.status}`">{{ STATUS[page.status] }}</span>
                <span v-if="page.backlogRank" class="muted small"> · plats {{ page.backlogRank }} i backloggen</span>
              </dd>
              <dt>{{ page.object ? OBJECT_TYPES[page.object.type] : 'Objekt' }}</dt>
              <dd>
                <template v-if="page.object">
                  <span class="chip dot" :style="{ '--chip-color': page.object.color }">{{ page.object.name }}</span>
                  <span v-if="page.object.owner" class="muted"> · ägare <ContactName :name="page.object.owner" /></span>
                </template>
                <span v-else class="faint">–</span>
              </dd>
              <!-- Ansvarigt team eller ansvarig resurs, satt på objektet (v1.36). -->
              <template v-if="responsible">
                <dt>{{ responsible.label }}</dt>
                <dd class="resp">
                  <RouterLink v-if="responsible.team" :to="`/team/${responsible.team.slug}`" class="chip dot team-chip" :style="{ '--chip-color': responsible.team.color }">{{ responsible.team.name }}</RouterLink>
                  <RouterLink v-else :to="`/person/${responsible.person.slug}`" class="person-chip">
                    <PersonPhoto :id="responsible.person.id" :name="responsible.person.name" :version="responsible.person.photoVersion" :size="22" />
                    {{ responsible.person.name }}
                  </RouterLink>
                  <span class="faint small">från {{ objectWord(page.object.type) }}</span>
                </dd>
              </template>
              <dt>Period</dt>
              <dd>{{ period ?? 'Ingen period angiven' }}</dd>
              <dt>Beställare</dt>
              <dd><ContactName :name="page.requester ?? ''" /></dd>
              <dt>Ansvarig</dt>
              <dd><ContactName :name="page.responsible ?? ''" /></dd>
              <template v-if="page.upgradeFrom">
                <dt>Uppgraderar bort</dt>
                <dd>{{ page.upgradeFrom }}</dd>
              </template>
              <dt>Skapat</dt>
              <dd>{{ fmtDate(page.createdAt) }}</dd>
              <dt>Beskrivning</dt>
              <dd class="pre">{{ page.description ?? '–' }}</dd>
            </dl>
          </section>
        </div>

        <aside class="col">
          <SkillNeedsCard :assignment-id="page.id" :needs="page.skills ?? []" :can-edit="page.canEdit" @saved="needsSaved" />
          <section class="card">
            <header class="card-head"><h2>Kopplingar</h2></header>
            <div class="card-body stack">
              <div class="stack tight">
                <h3 class="sub-head">Applikationer</h3>
                <p v-if="!page.applications.length" class="faint small">Uppdraget är inte kopplat till någon applikation.</p>
                <div v-for="x in page.applications" :key="x.id" class="app-ref">
                  <RouterLink :to="`/applikationer/${x.slug}`" class="link-row">
                    <span class="ico" aria-hidden="true"><Icon name="layers" :size="15" /></span>
                    <span class="lr-text">
                      <span class="lr-name">{{ x.name }}<span v-if="!x.isActive" class="faint small"> · inaktiv</span></span>
                      <span v-if="x.team" class="faint xs">Förvaltas av {{ x.team.name }}</span>
                    </span>
                  </RouterLink>
                  <!-- Applikationens egen projektkod (v1.12), utanför länken så att den kan kopieras. -->
                  <div v-if="x.projKod" class="app-code">
                    <span class="faint xs">Projektkod</span>
                    <TimeCode :code="{ projKod: x.projKod, description: x.projKodDescription }" />
                    <p v-if="x.projKodDescription" class="faint xs pre app-code-desc">{{ x.projKodDescription }}</p>
                  </div>
                </div>
              </div>
              <div class="stack tight">
                <h3 class="sub-head">Team</h3>
                <p v-if="!page.teams.length" class="faint small">Inget team än.</p>
                <div v-else class="row wrap">
                  <RouterLink v-for="t in page.teams" :key="t.id" :to="`/team/${t.slug}`" class="chip dot team-chip" :style="{ '--chip-color': t.color }">{{ t.name }}</RouterLink>
                </div>
              </div>
              <div v-if="page.object" class="stack tight">
                <h3 class="sub-head">{{ OBJECT_TYPES[page.object.type] }}</h3>
                <RouterLink :to="{ path: '/uppdrag', query: { q: page.object.name } }" class="link-row">
                  <span class="ico" aria-hidden="true" :style="{ color: page.object.color }"><Icon name="folder" :size="15" /></span>
                  <span class="lr-text">
                    <span class="lr-name">{{ page.object.name }}</span>
                    <span class="faint xs">Visa alla uppdrag i objektet</span>
                  </span>
                </RouterLink>
                <!-- Objektets grund-tidkod (v1.12), som applikationernas projektkod ovan. -->
                <div v-if="page.object.timeCode" class="app-code">
                  <span class="faint xs">Grund-tidkod</span>
                  <TimeCode :code="page.object.timeCode" />
                  <span v-if="page.inheritedCode" class="chip xs-chip">används för uppdraget</span>
                  <p v-if="page.object.timeCode.description" class="faint xs pre app-code-desc">{{ page.object.timeCode.description }}</p>
                </div>
              </div>
            </div>
          </section>

          <section v-if="store.me" class="card">
            <header class="card-head">
              <h2>Senaste ändringar</h2>
              <span class="spacer" />
              <RouterLink v-if="page.recentChanges.length" class="small" :to="{ path: '/andringar', query: { uppdrag: page.id } }">Visa alla</RouterLink>
            </header>
            <p v-if="!page.recentChanges.length" class="card-body faint small">Inga ändringar loggade.</p>
            <ul v-else class="card-body changes">
              <li v-for="c in page.recentChanges" :key="c.id">
                <span class="small"><strong>{{ c.user }}</strong> · {{ c.summary }}</span>
                <span class="faint xs">{{ fmtDate(c.timestamp) }}</span>
              </li>
            </ul>
          </section>
          <p v-if="page.lastEdit" class="faint xs">Ändrades senast {{ fmtDate(page.lastEdit.timestamp) }} av {{ page.lastEdit.user }}.</p>
        </aside>
      </div>
    </template>

    <AssignmentDialog v-if="dlg.open" :assignment="dlg.assignment" @close="dlg.open = false" @saved="load(page.id)" @removed="removed" />
  </div>
</template>

<style scoped>
.hero {
  display: flex;
  flex-direction: column;
  gap: var(--sp-4);
  padding: var(--sp-5);
  border-top: 6px solid var(--team, var(--team-default));
  margin-bottom: var(--sp-4);
}
.hero-top {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-3);
  align-items: flex-start;
}
.hero-title {
  flex: 1 1 320px;
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.hero-title h1 {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2);
  overflow-wrap: anywhere;
}
.hero-title p {
  margin: 0;
}
.upg {
  gap: 3px;
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.kpis {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: var(--sp-3);
}
.kpi {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
  min-width: 0;
}
.kpi .k {
  font-size: var(--fs-xs);
  font-weight: 600;
  color: var(--text-muted);
}
.kpi .v {
  font-size: var(--fs-lg);
  font-weight: 700;
  text-align: left;
}
/* Kod med beskrivning, standard och kopieringsknapp i kolumner som linjerar mellan raderna (subgrid). */
.codes {
  list-style: none;
  margin: 0;
  padding: var(--sp-2) var(--sp-4);
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) auto;
  column-gap: var(--sp-3);
}
.code-row {
  grid-column: 1 / -1;
  display: grid;
  grid-template-columns: subgrid;
  align-items: center;
  row-gap: var(--sp-2);
  padding: var(--sp-2) 0;
  border-bottom: 1px solid var(--border);
}
.code-row:last-child {
  border-bottom: 0;
}
.code-label {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  min-width: 0;
}
.code-desc {
  grid-column: 1 / -1;
  margin: 0;
}
.code-big :deep(.tc-part) {
  font-size: var(--fs-base);
  padding: 3px 10px;
}
/* Koden får krympa i sin kolumn, då kortas beskrivningen med … i stället för att raden blir för bred. */
.code-big {
  min-width: 0;
}
/* Beskrivningen får ta mer plats på uppdragssidan. */
.code-big :deep(.tc-desc) {
  max-width: 28em;
  font-weight: 600;
}
.hint-text {
  border-top: 1px solid var(--border);
  padding-top: var(--sp-3);
  margin: 0;
}
.staff-wrap {
  overflow-x: auto;
}
.staff {
  min-width: 700px;
}
.staff th.num {
  text-align: right;
}
.staff .p-col {
  position: sticky;
  left: 0;
  z-index: 1;
  background: var(--surface);
  width: 190px;
  min-width: 160px;
  max-width: 210px;
  padding-right: 6px;
  text-align: left;
}
.staff .m {
  padding-left: 3px;
  padding-right: 3px;
}
.staff th.m {
  letter-spacing: 0;
  font-size: var(--fs-xs);
}
.staff .tot {
  padding-left: 8px;
  padding-right: 10px;
  white-space: nowrap;
}
.staff .cur {
  background: color-mix(in srgb, var(--accent) 6%, transparent);
}
.staff tfoot th,
.staff tfoot td {
  border-top: 1px solid var(--border-strong);
  border-bottom: 0;
}
.staff .strong {
  font-weight: 650;
}
.staff tr.inactive .person {
  opacity: 0.6;
}
.person {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}
.p-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.note {
  height: 18px;
  padding: 0 5px;
  font-size: 10px;
}
.facts {
  display: grid;
  grid-template-columns: 170px 1fr;
  gap: var(--sp-2) var(--sp-4);
  margin: 0;
}
.facts dt {
  color: var(--text-muted);
  font-size: var(--fs-sm);
  font-weight: 600;
  padding-top: 2px;
}
.facts dd {
  margin: 0;
  min-width: 0;
  overflow-wrap: anywhere;
}
.pre {
  white-space: pre-line;
}
.sub-head {
  margin: 0;
  font-size: var(--fs-sm);
  font-weight: 650;
  color: var(--text-muted);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.link-row {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 6px 8px;
  margin: 0 -8px;
  border-radius: var(--r-md);
  color: var(--text);
  text-decoration: none;
}
.link-row:hover,
.link-row:focus-visible {
  background: var(--surface-2);
}
.link-row:hover .lr-name {
  color: var(--accent);
  text-decoration: underline;
}
.ico {
  flex: none;
  width: 30px;
  height: 30px;
  display: grid;
  place-items: center;
  border-radius: var(--r-md);
  background: var(--surface-2);
  color: var(--text-muted);
}
.lr-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.lr-name {
  font-weight: 600;
}
/* Under applikationens namn, i linje med texten bredvid ikonen (30 px + 10 px). */
.app-code {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
  margin: 2px 0 4px 40px;
}
.app-code-desc {
  flex-basis: 100%;
  margin: 0;
}
.xs-chip {
  font-size: var(--fs-xs);
}
.team-chip {
  color: var(--text);
  text-decoration: none;
}
.team-chip:hover {
  border-color: var(--border-strong);
}
.resp {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--sp-2);
}
.person-chip {
  display: inline-flex;
  align-items: center;
  gap: var(--sp-2);
  color: var(--text);
  font-weight: 600;
  text-decoration: none;
}
.person-chip:hover {
  text-decoration: underline;
}
.changes {
  list-style: none;
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.changes li {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
@media (max-width: 767px) {
  .kpis {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
  .facts {
    grid-template-columns: 1fr;
  }
  .codes {
    display: flex;
    flex-direction: column;
  }
  .code-row {
    grid-template-columns: 1fr auto;
    column-gap: var(--sp-3);
  }
  /* Koden med beskrivningen på egen rad. Standard och varifrån under den, kopieringsknappen bredvid. */
  .code-row .code-big {
    grid-column: 1 / -1;
  }
  .code-row .code-label {
    grid-column: 1;
    grid-row: 2;
  }
  .staff .p-col {
    min-width: 150px;
  }
}
</style>
