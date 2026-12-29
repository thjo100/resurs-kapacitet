<script setup>
// Applikationssida (/applikationer/:slug): uppdrag och tidkoder, grunduppgifter, teknik och kontaktpersoner.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, contactFor } from '../store.js'
import { STATUS, fmt, fmtDate } from '../utils/format.js'
import { initials } from '../utils/calc.js'
import { copyLink } from '../utils/pages.js'
import Icon from '../components/Icon.vue'
import LeadershipButton from '../components/LeadershipButton.vue'
import BrowseNav from '../components/BrowseNav.vue'
import TimeCode from '../components/TimeCode.vue'
import AssignmentDialog from '../components/AssignmentDialog.vue'
import LifecycleChip from '../components/LifecycleChip.vue'
import UpgradeDialog from '../components/UpgradeDialog.vue'
import ContactName from '../components/ContactName.vue'
import SubstituteBadge from '../components/SubstituteBadge.vue'
import { lcRank, listText, numberWord, optionLabel } from '../utils/lifecycle.js'
import { whenText } from '../utils/endoflife.js'

const route = useRoute()
const router = useRouter()
const app = ref(null)
const error = ref(null)
const year = computed(() => store.planningYear ?? store.year)

async function load(slug = String(route.params.slug)) {
  error.value = null
  try {
    const a = await api.get(`/api/applications/page/${encodeURIComponent(slug)}?year=${year.value}`)
    app.value = a
    document.title = `${a.name} · PULS`
    // Gammal adress: visa applikationens nuvarande adress.
    if (a.slug && a.slug !== slug) router.replace({ path: `/applikationer/${a.slug}`, query: route.query })
  } catch (e) {
    app.value = null
    error.value = e
  }
}
watch(
  () => route.params.slug,
  (slug) => slug && route.name === 'application' && load(String(slug)),
  { immediate: true },
)
watch(year, () => app.value && load(app.value.slug))

// Uppgifter ur kontaktregistret (v1.14) fyller i det som saknas på applikationen: roll, e-post och telefon.
function withRegistry(c) {
  const r = contactFor(c.name)
  const details = [c.role ?? r?.role, r?.organization].filter(Boolean).join(' · ')
  return { ...c, details, email: c.email ?? r?.email ?? null, phone: r?.phone ?? null }
}
const contacts = computed(() => {
  const all = (app.value?.contacts ?? []).map(withRegistry)
  return { It: all.filter((c) => c.kind === 'It'), Verksamhet: all.filter((c) => c.kind === 'Verksamhet') }
})
// Kontaktpersoner som också är resurser länkas till personsidan.
// Föregående/nästa (v1.37.3): standardordningen är de aktiva applikationerna i bokstavsordning, som på listsidan.
const appFallback = computed(() =>
  (store.planning?.applications ?? [])
    .filter((x) => x.isActive)
    .sort((a, b) => a.name.localeCompare(b.name, 'sv'))
    .map((x) => ({ key: x.slug, name: x.name })),
)
const personSlug = (name) => store.planning?.resources.find((r) => r.name.toLowerCase() === name.toLowerCase() && r.slug)?.slug
const devOpsHost = (url) => {
  try {
    const u = new URL(url)
    const parts = u.pathname.split('/').filter(Boolean)
    return parts.length > 1 ? `${u.host}/…/${parts.at(-1)}` : u.host + u.pathname
  } catch {
    return url
  }
}
const filledFields = computed(() => (app.value?.fields ?? []).filter((f) => f.value))
const emptyFields = computed(() => (app.value?.fields ?? []).filter((f) => !f.value))
// En rad per värde (v1.31): ett fält med flera värden, t.ex. Ramverk med .NET 8, 9 och 10, visar livscykeln för
// varje version. Fältets namn står på första raden.
const techRows = computed(() =>
  filledFields.value.flatMap((f) =>
    f.values?.length
      ? f.values.map((v, i) => ({ ...f, ...v, key: `${f.fieldId}-${i}`, first: i === 0, span: f.values.length }))
      : [{ ...f, key: `${f.fieldId}`, first: true, span: 1 }],
  ),
)

// Tekniska val som är utgående eller inte längre supporteras, de allvarligaste först.
const outdated = computed(() =>
  techRows.value
    .filter((f) => f.optionId && f.lifecycle && f.lifecycle !== 'Aktuell')
    .map((f) => ({ ...f, label: optionLabel(f.name, f.value) }))
    .sort((a, b) => lcRank(b.lifecycle) - lcRank(a.lifecycle)),
)
// Uppgraderingsuppdrag som inte är klara, per tekniskt val.
const upgradeOf = (optionId) => (app.value?.assignments ?? []).filter((a) => a.upgradeOptionId === optionId && a.status !== 'Klar')
const uncovered = computed(() => outdated.value.filter((f) => !upgradeOf(f.optionId).length))
const covering = computed(() => [...new Set(outdated.value.flatMap((f) => upgradeOf(f.optionId).map((a) => a.name)))])

const capital = (s) => s.charAt(0).toUpperCase() + s.slice(1)
function groupText(list, one, many) {
  if (!list.length) return ''
  if (list.length === 1) return `${list[0].label} ${one}.`
  return `${capital(numberWord(list.length))} tekniska val ${many}: ${listText(list.map((f) => f.label))}.`
}
// "Två tekniska val är ej supporterade: .NET 8 och Node-version 20. Node-version 22 är utgående."
const outdatedText = computed(() => {
  const bad = outdated.value.filter((f) => f.lifecycle === 'EjSupporterad')
  const warn = outdated.value.filter((f) => f.lifecycle === 'Utgaende')
  return [groupText(bad, 'är ej supporterad', 'är ej supporterade'), groupText(warn, 'är utgående', 'är utgående')].filter(Boolean).join(' ')
})
const coverText = computed(() => {
  const open = uncovered.value
  if (!open.length) return `Uppgraderingen finns i backloggen: ${listText(covering.value)}.`
  if (open.length === outdated.value.length)
    return open.length === 1 ? 'Det finns inget uppdrag för att uppgradera än.' : 'Det finns inget uppdrag för att uppgradera dem än.'
  return `${listText(open.map((f) => f.label))} saknar uppdrag för uppgradering.`
})

const upgDlg = reactive({ open: false, optionId: 0, optionIds: [] })
function openUpgrade() {
  const ids = uncovered.value.map((f) => f.optionId)
  if (ids.length) Object.assign(upgDlg, { open: true, optionId: ids[0], optionIds: ids })
}

const asgDlg = reactive({ open: false, assignment: null })
function editAssignment(id) {
  const a = store.planning?.assignments.find((x) => x.id === id)
  if (a) Object.assign(asgDlg, { open: true, assignment: a })
}
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/applikationer">Applikationer</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>{{ app?.name ?? '…' }}</span>
      <BrowseNav kind="applikationer" :current="app?.slug" :fallback="appFallback" :to="(k) => `/applikationer/${k}`" />
    </nav>

    <div v-if="error" class="card empty">
      <Icon name="layers" :size="28" />
      <h3>{{ error.status === 404 ? 'Applikationen finns inte' : 'Kunde inte visa applikationen' }}</h3>
      <p>{{ error.status === 404 ? 'Adressen kan vara fel, eller så har applikationen tagits bort.' : error.message }}</p>
      <RouterLink class="btn" to="/applikationer">Visa alla applikationer</RouterLink>
    </div>
    <div v-else-if="!app" class="skeleton" style="height: 360px; border-radius: 10px" />

    <template v-else>
      <section class="card hero" :style="{ '--team': app.team?.color }">
        <div class="hero-top">
          <div class="hero-title">
            <h1>
              {{ app.name }}
              <span v-if="app.isActive" class="badge st-Pagaende">Aktiv</span>
              <span v-else class="chip">Inaktiv</span>
            </h1>
            <span class="url">/applikationer/{{ app.slug }}</span>
            <p class="muted">
              <template v-if="app.team">Förvaltas av <RouterLink :to="`/team/${app.team.slug}`">{{ app.team.name }}</RouterLink></template>
              <template v-else>Inget förvaltande team</template>
              <template v-if="app.object"> · {{ app.object.name }}</template>
            </p>
          </div>
          <div class="row wrap hero-actions">
            <a v-if="app.devOpsUrl" class="btn" :href="app.devOpsUrl" target="_blank" rel="noopener noreferrer"><Icon name="external" :size="16" /> Öppna i DevOps</a>
            <RouterLink v-if="app.canEdit" class="btn" :to="`/applikationer/${app.slug}/redigera`"><Icon name="edit" :size="16" /> Redigera</RouterLink>
            <LeadershipButton type="Applikation" :id="app.id" :label="app.name" />
            <button class="btn" type="button" @click="copyLink(`/applikationer/${app.slug}`)"><Icon name="link" :size="16" /> Kopiera länk</button>
          </div>
        </div>
      </section>

      <div v-if="app.isActive && outdated.length" class="notice" :class="outdated[0].lifecycle === 'EjSupporterad' ? 'bad' : 'warn'" role="status">
        <Icon :name="outdated[0].lifecycle === 'EjSupporterad' ? 'alert' : 'clock'" :size="16" />
        <div class="notice-text">
          <strong>{{ outdatedText }}</strong>
          <span>{{ coverText }}</span>
        </div>
        <button v-if="app.canEdit && uncovered.length" class="btn sm" type="button" @click="openUpgrade">
          <Icon name="plus" :size="14" /> Skapa uppdrag
        </button>
      </div>

      <div class="cols-21">
        <div class="col">
          <section class="card">
            <header class="card-head">
              <h2>Uppdrag och tidkoder</h2>
              <span class="chip">{{ app.assignments.length }} uppdrag</span>
              <span class="spacer" />
              <RouterLink v-if="app.canEdit" class="btn sm" :to="`/applikationer/${app.slug}/redigera#uppdrag`"><Icon name="plus" :size="14" /> Koppla uppdrag</RouterLink>
            </header>
            <div v-if="!app.assignments.length" class="card-body muted">
              Applikationen har inget uppdrag än. Tidkoderna hämtas från uppdragen.
            </div>
            <div v-else class="table-wrap">
              <table class="table">
                <thead>
                  <tr>
                    <th>Uppdrag</th>
                    <th>Tidkod <span class="th-sub">ProjKod · VHTKod · SpecKod</span></th>
                    <th>Resurser</th>
                    <th class="num">Estimat</th>
                    <th class="num">Planerat {{ app.year }}</th>
                    <th v-if="app.canEdit" />
                  </tr>
                </thead>
                <tbody>
                  <tr v-for="a in app.assignments" :key="a.id">
                    <td>
                      <RouterLink :to="`/uppdrag/${a.id}`" class="asg-name">{{ a.name }}</RouterLink>
                      <span class="asg-meta">
                        <span class="badge" :class="`st-${a.status}`">{{ STATUS[a.status] }}</span>
                        <span v-if="a.upgradeOptionId" class="chip upg" title="Uppgraderingsuppdrag"><Icon name="refresh" :size="12" /> Uppgradering</span>
                        <span v-if="a.objectName" class="chip dot" :style="{ '--chip-color': a.objectColor }">{{ a.objectName }}</span>
                        <span v-if="a.otherApplications" class="faint xs">gäller {{ a.otherApplications }} {{ a.otherApplications === 1 ? 'applikation' : 'applikationer' }} till</span>
                      </span>
                    </td>
                    <td>
                      <div v-if="a.timeCodes.length" class="codes">
                        <TimeCode v-for="c in a.timeCodes" :key="c.id" :code="c" />
                      </div>
                      <TimeCode v-else-if="a.inheritedCode" :code="a.inheritedCode" />
                      <span v-else class="faint small">Ingen tidkod</span>
                    </td>
                    <td>
                      <span v-if="a.people.length" class="people">
                        <RouterLink v-for="p in a.people" :key="p.id" :to="`/person/${p.slug}`">{{ p.name }}</RouterLink>
                      </span>
                      <span v-else class="faint">–</span>
                    </td>
                    <td class="num">{{ fmt(a.estimatedHours) }} h</td>
                    <td class="num">{{ fmt(a.plannedYear) }} h</td>
                    <td v-if="app.canEdit" class="actions">
                      <button class="btn sm ghost" type="button" :aria-label="`Redigera ${a.name}`" @click="editAssignment(a.id)"><Icon name="edit" :size="14" /></button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <p class="card-body faint xs hint-text">
              Kopiera tidkoden med knappen när du rapporterar tid. Ett uppdrag har oftast en tidkod, i sällsynta fall flera.
            </p>
          </section>

          <section class="card">
            <header class="card-head"><h2>Grunduppgifter</h2></header>
            <dl class="card-body facts">
              <dt>Förvaltande team</dt>
              <dd>
                <RouterLink v-if="app.team" :to="`/team/${app.team.slug}`" class="chip dot" :style="{ '--chip-color': app.team.color }">{{ app.team.name }}</RouterLink>
                <span v-else class="faint">–</span>
              </dd>
              <dt>Förvaltningsobjekt</dt>
              <dd>
                <template v-if="app.object">
                  {{ app.object.name }}<span v-if="app.object.owner" class="muted"> · objektägare <ContactName :name="app.object.owner" /></span>
                </template>
                <span v-else class="faint">–</span>
              </dd>
              <dt>Länk till DevOps</dt>
              <dd>
                <a v-if="app.devOpsUrl" :href="app.devOpsUrl" target="_blank" rel="noopener noreferrer">{{ devOpsHost(app.devOpsUrl) }}</a>
                <span v-else class="faint">–</span>
              </dd>
              <dt>Projektkod</dt>
              <dd>
                <template v-if="app.projKod">
                  <TimeCode :code="{ projKod: app.projKod, description: app.projKodDescription }" />
                  <p v-if="app.projKodDescription" class="muted small pre pk-desc">{{ app.projKodDescription }}</p>
                </template>
                <span v-else class="faint">–</span>
              </dd>
              <dt>Beskrivning</dt>
              <dd class="pre">{{ app.description ?? '–' }}</dd>
            </dl>
          </section>

          <section class="card">
            <header class="card-head">
              <h2>Teknik</h2>
              <span class="spacer" />
              <span class="hint">Fälten styrs under Admin › Applikationsfält</span>
            </header>
            <div v-if="!app.fields.length" class="card-body muted">Det finns inga fält i registret.</div>
            <table v-else class="table">
              <tbody>
                <tr v-for="f in techRows" :key="f.key" :class="{ 'f-more': !f.first }">
                  <th v-if="f.first" scope="row" class="f-name" :rowspan="f.span">{{ f.name }}</th>
                  <td>
                    <a v-if="f.type === 'Lank'" :href="f.value" target="_blank" rel="noopener noreferrer">{{ f.value }}</a>
                    <LifecycleChip v-else-if="f.optionId" :value="f.value" :lifecycle="f.lifecycle" :text="f.lifecycleText" plain />
                    <template v-else>{{ f.value }}</template>
                  </td>
                  <td class="f-lc small" :class="f.lifecycle && f.lifecycle !== 'Aktuell' ? 'muted' : 'faint'">
                    <template v-if="f.optionId && f.lifecycleText && (f.lifecycle !== 'Aktuell' || f.supportEndsOn)">{{ f.lifecycleText }}</template>
                    <span
                      v-if="f.eolRef"
                      class="eol-src xs"
                      :title="`Datumet hämtas från endoflife.date (${f.eolRef})${f.eolSyncedAt ? `, senast ${whenText(f.eolSyncedAt)}` : ''}.`"
                    >
                      <Icon name="refresh" :size="11" /> endoflife.date
                    </span>
                  </td>
                </tr>
                <tr v-if="emptyFields.length">
                  <th scope="row" class="f-name">Saknar värde</th>
                  <td class="faint" colspan="2">{{ emptyFields.map((f) => f.name).join(', ') }}</td>
                </tr>
              </tbody>
            </table>
          </section>
        </div>

        <aside class="col">
          <section class="card">
            <header class="card-head"><h2>Kontaktpersoner</h2></header>
            <div class="card-body stack">
              <div v-for="(label, kind) in { It: 'IT', Verksamhet: 'Verksamheten' }" :key="kind" class="stack tight">
                <h3 class="sub-head">{{ label }}</h3>
                <p v-if="!contacts[kind].length" class="faint small">Ingen angiven.</p>
                <div v-for="c in contacts[kind]" :key="c.id" class="contact">
                  <span class="avatar" aria-hidden="true">{{ initials(c.name) }}</span>
                  <span class="c-text">
                    <span class="pl-line">
                      <RouterLink v-if="personSlug(c.name)" :to="`/person/${personSlug(c.name)}`" class="pl-name">{{ c.name }}</RouterLink>
                      <span v-else class="pl-name">{{ c.name }}</span>
                      <SubstituteBadge :name="c.name" />
                    </span>
                    <span v-if="c.details" class="muted small">{{ c.details }}</span>
                    <a v-if="c.email" :href="`mailto:${c.email}`" class="small">{{ c.email }}</a>
                    <a v-if="c.phone" :href="`tel:${c.phone.replace(/[^+0-9]/g, '')}`" class="small">{{ c.phone }}</a>
                  </span>
                </div>
              </div>
            </div>
          </section>

          <section v-if="app.recentChanges.length" class="card">
            <header class="card-head">
              <h2>Senaste ändringar</h2>
              <span class="spacer" />
              <RouterLink class="small" :to="{ path: '/andringar', query: { typ: 'Applikation', q: app.name } }">Visa alla</RouterLink>
            </header>
            <ul class="card-body changes">
              <li v-for="c in app.recentChanges" :key="c.id">
                <span class="small"><strong>{{ c.user }}</strong> · {{ c.summary }}</span>
                <span class="faint xs">{{ fmtDate(c.timestamp) }}</span>
              </li>
            </ul>
          </section>
          <p v-if="app.lastEdit" class="faint xs">Ändrades senast {{ fmtDate(app.lastEdit.timestamp) }} av {{ app.lastEdit.user }}.</p>
        </aside>
      </div>
    </template>

    <UpgradeDialog
      v-if="upgDlg.open"
      :option-id="upgDlg.optionId"
      :option-ids="upgDlg.optionIds"
      :application-ids="[app.id]"
      @close="upgDlg.open = false"
      @done="load(app.slug)"
    />
    <AssignmentDialog v-if="asgDlg.open" :assignment="asgDlg.assignment" @close="asgDlg.open = false" @saved="load(app.slug)" />
  </div>
</template>

<style scoped>
.hero {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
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
}
.hero-title p {
  margin: 0;
}
.asg-name {
  font-weight: 600;
}
.asg-meta {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-top: 4px;
}
.codes {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.th-sub {
  display: block;
  font-weight: 500;
  text-transform: none;
  letter-spacing: 0;
  color: var(--text-faint);
  font-size: var(--fs-xs);
}
.people {
  display: flex;
  flex-wrap: wrap;
  gap: 2px 8px;
}
.hint-text {
  border-top: 1px solid var(--border);
  padding-top: var(--sp-3);
  margin: 0;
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
.pk-desc {
  margin: 4px 0 0;
}
.pre {
  white-space: pre-line;
}
.f-name {
  width: 34%;
  text-transform: none;
  letter-spacing: 0;
  font-size: var(--fs-table);
  position: static;
  vertical-align: top;
}
.f-lc {
  text-align: right;
}
.table tbody tr:last-child > th {
  border-bottom: 0;
}
.upg {
  gap: 3px;
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.notice {
  align-items: center;
  margin-bottom: var(--sp-4);
}
.notice-text {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.sub-head {
  margin: 0;
  font-size: var(--fs-sm);
  font-weight: 650;
  color: var(--text-muted);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.contact {
  display: flex;
  align-items: center;
  gap: 10px;
}
.avatar {
  flex: none;
  width: 32px;
  height: 32px;
  border-radius: 50%;
  display: grid;
  place-items: center;
  background: var(--surface-3);
  color: var(--text-muted);
  font-size: var(--fs-xs);
  font-weight: 700;
}
.c-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.pl-line {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  row-gap: 2px;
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
  .facts {
    grid-template-columns: 1fr;
  }
}
.eol-src {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  margin-left: 6px;
  color: var(--text-faint);
  white-space: nowrap;
}
</style>
