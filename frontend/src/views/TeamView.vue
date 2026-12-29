<script setup>
// Teamsida (/team/:slug): om teamet, medlemmar och beläggning, uppdrag, kompetenser, länkar och hur man beställer.
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, absencesEnabled, canEdit } from '../store.js'
import { STATUS, fmt, fmtDate } from '../utils/format.js'
import { pct } from '../utils/calc.js'
import { copyLink, monthLabel, sumArr } from '../utils/pages.js'
import ChecklistStartDialog from '../components/ChecklistStartDialog.vue'
import PhaseBadge from '../components/PhaseBadge.vue'
import OccCell from '../components/OccCell.vue'
import PersonPhoto from '../components/PersonPhoto.vue'
import LinkText from '../components/LinkText.vue'
import Icon from '../components/Icon.vue'
import LeadershipButton from '../components/LeadershipButton.vue'
import TimeCode from '../components/TimeCode.vue'
import LifecycleChip from '../components/LifecycleChip.vue'
import LinkList from '../components/LinkList.vue'
import SubstituteBadge from '../components/SubstituteBadge.vue'
import Expander from '../components/Expander.vue'
import { defaultCode } from '../utils/timecode.js'
import { teamWishes } from '../utils/wishes.js'
import { TEAM_BLOCKS, normalizeTeamLayout } from '../utils/teamLayout.js'

const route = useRoute()
const router = useRouter()
const team = ref(null)
const starting = ref(false)
const error = ref(null)

async function load(slug) {
  error.value = null
  try {
    const t = await api.get(`/api/teams/page/${encodeURIComponent(slug)}`)
    team.value = t
    document.title = `${t.name} · PULS`
    // Gammal adress eller id: visa teamets nuvarande adress.
    if (t.slug && t.slug !== slug) router.replace({ path: `/team/${t.slug}`, query: route.query, hash: route.hash })
  } catch (e) {
    team.value = null
    error.value = e
  }
}
watch(
  () => route.params.slug,
  (slug) => slug && load(String(slug)),
  { immediate: true },
)

// Teamets önskemål (v1.22): från kompetensplanerna, bara för planerare och admin.
const wishPeople = ref([])
watch(
  () => [team.value?.id, canEdit.value],
  async ([id, planner]) => {
    wishPeople.value = []
    if (!id || !planner) return
    try {
      wishPeople.value = (await api.get(`/api/people/wishes?team=${id}`)).people
    } catch {
      wishPeople.value = []
    }
  },
  { immediate: true },
)
const wishGroups = computed(() => teamWishes(wishPeople.value))
const targetRoles = computed(() => wishPeople.value.filter((p) => p.targetRole))
const wishTitle = (tag) => tag.people.map((p) => p.name).join(', ')
const wishLink = (tag) => ({ path: '/utvecklare', query: { team: String(team.value.id), villmer: tag.text } })

const thresholds = computed(() => store.planning?.settings)
const hidden = computed(() => new Set(team.value?.hiddenSections ?? []))
// Upplägget som teamledaren har valt (v1.40): huvudspalten och sidospalten, i ordning, och egna rutor.
const layout = computed(() => normalizeTeamLayout(team.value?.layout))
const columns = computed(() => [
  { key: 'main', tag: 'div', ids: layout.value.main },
  { key: 'side', tag: 'aside', ids: layout.value.side },
])
const boxOf = (id) => layout.value.boxes.find((b) => b.id === id && b.title) ?? null
const hiddenLabel = (h) => (h === 'belaggning' ? 'beläggning' : (Object.values(TEAM_BLOCKS).find((b) => b.hide === h)?.label ?? h).toLowerCase())
const showOccupancy = computed(() => !!team.value?.totalCapacity)
const orderSteps = computed(() =>
  (team.value?.orderInfo ?? '')
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean),
)
// Applikationerna i "Teknik att uppgradera" länkas via teamets lista.
const appSlug = (name) => team.value?.applications?.find((a) => a.name === name)?.slug
// Kompetenser i teamet (v1.16.1): de vanligaste syns direkt, resten fälls ut.
const SKILL_LIMIT = 12
const allSkills = ref(false)
const skillsFirst = computed(() => (team.value?.skills ?? []).slice(0, SKILL_LIMIT))
const skillsMore = computed(() => (team.value?.skills ?? []).slice(SKILL_LIMIT))
const skillTitle = (s) => {
  const names = s.members.map((id) => team.value.members.find((m) => m.id === id)?.name).filter(Boolean)
  return `${s.name}: ${names.join(', ')}`
}
const skillLink = (s) => ({ path: '/utvecklare', query: { team: String(team.value.id), kompetens: s.name } })
// Roll, teamledare, konsult, sysselsättning och fokusområden (v1.17) på en rad.
const memberLine = (m) => {
  const pctNow = m.employmentNow ?? m.employmentPercent
  return [
    m.role,
    m.isLead ? 'Teamledare' : null,
    m.type === 'Konsult' ? 'konsult' : null,
    pctNow < 100 ? `${pctNow} %` : null,
    (m.focusAreas ?? []).map((f) => f.name).join(', '),
  ]
    .filter(Boolean)
    .join(' · ')
}
const responsibleFor = (m) => (m.focusAreas ?? []).filter((f) => f.isResponsible).map((f) => f.name)
const memberPct = (m) => {
  const p = pct(sumArr(m.allocated), sumArr(m.capacity))
  return Number.isFinite(p) ? `${Math.round(p)} %` : '–'
}
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/team">Team</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>{{ team?.name ?? '…' }}</span>
    </nav>

    <div v-if="error" class="card empty">
      <Icon name="users" :size="28" />
      <h3>{{ error.status === 404 ? 'Teamet finns inte' : 'Kunde inte visa teamet' }}</h3>
      <p>{{ error.status === 404 ? 'Adressen kan vara fel, eller så har teamet tagits bort.' : error.message }}</p>
      <RouterLink class="btn" to="/team">Visa alla team</RouterLink>
    </div>
    <div v-else-if="!team" class="skeleton" style="height: 360px; border-radius: 10px" />

    <template v-else>
      <section class="card hero" :style="{ '--team': team.color }">
        <div class="hero-top">
          <div class="hero-title">
            <h1>{{ team.name }} <span v-if="!team.isActive" class="chip">Inaktivt</span></h1>
            <span class="url">/team/{{ team.slug }}</span>
            <p v-if="team.description" class="muted">{{ team.description }}</p>
          </div>
          <div class="row wrap hero-actions">
            <RouterLink class="btn" :to="{ path: '/planering', query: { team: team.id } }"><Icon name="table" :size="16" /> Visa i planeringen</RouterLink>
            <RouterLink v-if="team.canEdit" class="btn" :to="`/team/${team.slug}/redigera`"><Icon name="edit" :size="16" /> Redigera sidan</RouterLink>
            <!-- Någon börjar (v1.39): planerare och admin. -->
            <button v-if="canEdit && absencesEnabled" class="btn" type="button" @click="starting = true"><Icon name="plus" :size="16" /> Någon börjar</button>
            <ChecklistStartDialog v-if="starting" @close="starting = false" @started="(l) => router.push(`/person/${l.slug}#checklista`)" />
            <LeadershipButton type="Team" :id="team.id" :label="team.name" />
            <button class="btn" type="button" @click="copyLink(`/team/${team.slug}`)"><Icon name="link" :size="16" /> Kopiera länk</button>
          </div>
        </div>
        <div v-if="team.lead" class="hero-lead">
          <component :is="team.leadPerson ? 'RouterLink' : 'span'" :to="team.leadPerson ? `/person/${team.leadPerson.slug}` : undefined" class="person-link">
            <PersonPhoto :id="team.leadPerson?.id" :name="team.lead" :version="team.leadPerson?.photoVersion" :size="36" />
            <span><span class="muted small">Teamledare</span><br /><span class="pl-name">{{ team.lead }}</span><SubstituteBadge :name="team.lead" /></span>
          </component>
          <span class="muted small">{{ team.members.length }} {{ team.members.length === 1 ? 'person' : 'personer' }}</span>
        </div>
      </section>

      <!-- Rutorna i den ordning och spalt som teamledaren har valt (v1.40). -->
      <div class="cols-21">
        <component :is="col.tag" v-for="col in columns" :key="col.key" class="col">
          <template v-for="id in col.ids" :key="id">
            <section v-if="id === 'om-oss' && team.about && !hidden.has('om-oss')" class="card">
              <header class="card-head"><h2>Om oss</h2></header>
              <div class="card-body prose"><LinkText :text="team.about" /></div>
            </section>
            <section v-else-if="id === 'medlemmar'" class="card">
              <header class="card-head">
                <h2>Medlemmar{{ showOccupancy ? ' och beläggning' : '' }}</h2>
                <span class="spacer" />
                <span v-if="showOccupancy" class="hint">Planerat / kapacitet per månad</span>
              </header>
              <div v-if="!team.members.length" class="card-body muted">Teamet har inga aktiva medlemmar.</div>
              <div v-else class="members" :class="{ occ: showOccupancy }">
                <div v-if="showOccupancy" class="m-row m-head">
                  <span>Person</span>
                  <span v-for="(m, i) in team.months" :key="i" class="num">{{ monthLabel(m) }}</span>
                  <span class="num">Snitt</span>
                </div>
                <div v-for="m in team.members" :key="m.id" class="m-row">
                  <RouterLink :to="`/person/${m.slug}`" class="person-link">
                    <PersonPhoto :id="m.id" :name="m.name" :version="m.photoVersion" :size="32" />
                    <span class="m-name">
                      <span class="pl-name">
                        {{ m.name }}
                        <span v-if="responsibleFor(m).length" class="resp" :title="`Områdesansvarig för ${responsibleFor(m).join(', ')}`">
                          <Icon name="target" :size="12" /><span class="sr-only">Områdesansvarig för {{ responsibleFor(m).join(', ') }}</span>
                        </span>
                      </span>
                      <PhaseBadge :person="m" />
                      <span class="muted small ellipsis" :title="memberLine(m)">{{ memberLine(m) }}</span>
                    </span>
                  </RouterLink>
                  <template v-if="showOccupancy">
                    <div v-for="(mm, i) in team.months" :key="i" class="m-cell">
                      <OccCell :allocated="m.allocated[i]" :capacity="m.capacity[i]" :label="`${m.name}, ${monthLabel(mm)}`" :thresholds="thresholds" />
                      <span class="faint xs num">{{ fmt(m.allocated[i]) }} / {{ fmt(m.capacity[i]) }} h</span>
                    </div>
                    <span class="num m-pct">{{ memberPct(m) }}</span>
                  </template>
                </div>
                <div v-if="showOccupancy" class="m-row m-total">
                  <strong>Hela teamet</strong>
                  <div v-for="(mm, i) in team.months" :key="i" class="m-cell">
                    <OccCell :allocated="team.totalAllocated[i]" :capacity="team.totalCapacity[i]" :label="`${team.name}, ${monthLabel(mm)}`" :thresholds="thresholds" />
                    <span class="faint xs num">{{ fmt(team.totalAllocated[i]) }} / {{ fmt(team.totalCapacity[i]) }} h</span>
                  </div>
                  <span class="num m-pct">{{ memberPct({ allocated: team.totalAllocated, capacity: team.totalCapacity }) }}</span>
                </div>
              </div>
              <div v-if="showOccupancy" class="card-body legend-wrap">
                <div class="legend">
                  <span><i class="lg-low" />Ledig kapacitet</span>
                  <span><i class="lg-ok" />Bra beläggning</span>
                  <span><i class="lg-near" />Överbelagd</span>
                  <span><i class="lg-over" />Kraftigt överbelagd</span>
                </div>
              </div>
            </section>
            <section v-else-if="id === 'uppdrag' && team.assignments" class="card">
              <header class="card-head">
                <h2>Uppdrag vi arbetar med</h2>
                <span class="spacer" />
                <span class="hint">Timmar de kommande tre månaderna</span>
              </header>
              <div v-if="!team.assignments.length" class="card-body muted">Inga pågående eller planerade uppdrag.</div>
              <div v-else class="table-wrap">
                <table class="table">
                  <thead>
                    <tr>
                      <th>Uppdrag</th>
                      <th>Tidkod</th>
                      <th>Objekt</th>
                      <th>Status</th>
                      <th>Från teamet</th>
                      <th class="num">Timmar</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr v-for="a in team.assignments" :key="a.id">
                      <td><RouterLink :to="`/uppdrag/${a.id}`">{{ a.name }}</RouterLink></td>
                      <td>
                        <TimeCode v-if="defaultCode(a.timeCodes)" :code="defaultCode(a.timeCodes)" :more="(a.timeCodes?.length ?? 1) - 1" />
                        <!-- Utan egen tidkod: grund-tidkoden från objektet (v1.12). -->
                        <TimeCode v-else-if="a.inheritedCode" :code="a.inheritedCode" />
                        <span v-else class="faint">–</span>
                      </td>
                      <td>
                        <span v-if="a.objectName" class="chip dot" :style="{ '--chip-color': a.objectColor }">{{ a.objectName }}</span>
                        <span v-else class="faint">–</span>
                      </td>
                      <td><span class="badge" :class="`st-${a.status}`">{{ STATUS[a.status] }}</span></td>
                      <td>
                        <span class="people">
                          <RouterLink v-for="p in a.people" :key="p.id" :to="`/person/${p.slug}`" :title="p.name">{{ p.name.split(' ')[0] }}</RouterLink>
                        </span>
                      </td>
                      <td class="num">{{ fmt(a.hours) }}</td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </section>
            <section v-else-if="id === 'applikationer' && team.applications?.length" class="card">
              <header class="card-head">
                <h2>Applikationer vi förvaltar</h2>
                <span class="spacer" />
                <RouterLink class="small" :to="{ path: '/applikationer', query: { team: team.id } }">Visa i registret</RouterLink>
              </header>
              <div class="table-wrap">
                <table class="table">
                  <thead>
                    <tr>
                      <th>Applikation</th>
                      <th>Tidkod</th>
                      <th class="num">Uppdrag</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr v-for="x in team.applications" :key="x.id">
                      <td><RouterLink :to="`/applikationer/${x.slug}`">{{ x.name }}</RouterLink></td>
                      <td>
                        <TimeCode v-if="x.timeCode" :code="x.timeCode" :more="x.moreTimeCodes" />
                        <span v-else class="faint small">{{ x.assignments ? 'Ingen tidkod' : 'Saknar uppdrag' }}</span>
                      </td>
                      <td class="num">{{ x.assignments }}</td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </section>
            <section v-else-if="id === 'teknik' && team.tech?.length" class="card">
              <header class="card-head">
                <h2>Teknik att uppgradera</h2>
                <span class="chip">{{ team.tech.length }}</span>
                <span class="spacer" />
                <RouterLink class="small" :to="{ path: '/applikationer', query: { team: team.id, uppgradera: '1' } }">Visa i registret</RouterLink>
              </header>
              <div class="table-wrap">
                <table class="table">
                  <thead>
                    <tr>
                      <th>Teknik</th>
                      <th>Livscykel</th>
                      <th>Applikationer</th>
                    </tr>
                  </thead>
                  <tbody>
                    <tr v-for="t in team.tech" :key="t.optionId">
                      <td><LifecycleChip :value="t.label" :lifecycle="t.lifecycle" :text="t.text" /></td>
                      <td class="muted small">{{ t.text }}</td>
                      <td>
                        <span class="tech-apps">
                          <template v-for="name in t.applications" :key="name">
                            <RouterLink v-if="appSlug(name)" :to="`/applikationer/${appSlug(name)}`">{{ name }}</RouterLink>
                            <span v-else>{{ name }}</span>
                          </template>
                        </span>
                      </td>
                    </tr>
                  </tbody>
                </table>
              </div>
            </section>
            <section v-else-if="id === 'kompetenser' && team.skills && (team.skills.length || team.canEdit)" class="card">
              <header class="card-head">
                <h2>Kompetenser i teamet</h2>
                <span v-if="team.skills.length" class="chip">{{ team.skills.length }}</span>
              </header>
              <div v-if="!team.skills.length" class="card-body muted small">Ingen i teamet visar sina kompetenser ännu. De skrivs på personsidorna.</div>
              <div v-else class="card-body team-skills">
                <div class="tags">
                  <RouterLink v-for="s in skillsFirst" :key="s.id" class="tag" :to="skillLink(s)" :title="skillTitle(s)">
                    {{ s.name }}<span class="cnt">{{ s.members.length }}</span>
                  </RouterLink>
                </div>
                <Expander v-if="skillsMore.length" id="team-skills-more" :open="allSkills">
                  <div class="tags more">
                    <RouterLink v-for="s in skillsMore" :key="s.id" class="tag" :to="skillLink(s)" :title="skillTitle(s)">
                      {{ s.name }}<span class="cnt">{{ s.members.length }}</span>
                    </RouterLink>
                  </div>
                </Expander>
                <button v-if="skillsMore.length" type="button" class="link-btn small" :aria-expanded="allSkills" aria-controls="team-skills-more" @click="allSkills = !allSkills">
                  <Icon :name="allSkills ? 'chevron-up' : 'chevron-down'" :size="13" /> {{ allSkills ? 'Visa färre' : `Visa alla (${team.skills.length})` }}
                </button>
                <p class="faint xs">Siffran är hur många i teamet som har kompetensen. Klicka för att se vilka.</p>
              </div>
            </section>
            <section v-else-if="id === 'onskemal' && canEdit && !hidden.has('onskemal') && (wishGroups.length || targetRoles.length)" class="card">
              <header class="card-head">
                <h2>Teamets önskemål</h2>
                <span class="chip">{{ wishPeople.length }}</span>
              </header>
              <div class="card-body stack team-wishes">
                <div v-for="g in wishGroups" :key="g.kind">
                  <h3 class="small">{{ g.label }}</h3>
                  <div class="tags">
                    <template v-for="t in g.tags" :key="t.text">
                      <RouterLink v-if="g.kind === 'Mer'" class="tag" :to="wishLink(t)" :title="wishTitle(t)">
                        {{ t.text }}<span class="cnt">{{ t.people.length }}</span>
                      </RouterLink>
                      <span v-else class="tag" :title="wishTitle(t)">{{ t.text }}<span class="cnt">{{ t.people.length }}</span></span>
                    </template>
                  </div>
                </div>
                <div v-if="targetRoles.length">
                  <h3 class="small">Vill utvecklas mot</h3>
                  <p v-for="p in targetRoles" :key="p.resourceId" class="small">
                    <RouterLink :to="`/person/${p.slug}`">{{ p.name }}</RouterLink>: {{ p.targetRole }}
                  </p>
                </div>
                <p class="faint xs">Från kompetensplanerna. Syns bara för planerare och admin. Håll muspekaren över ett märke för att se vilka.</p>
              </div>
            </section>
            <section v-else-if="id === 'lankar' && team.links.length && !hidden.has('lankar')" class="card">
              <header class="card-head"><h2>Länkar</h2></header>
              <LinkList :links="team.links" />
            </section>
            <section v-else-if="id === 'bestall' && orderSteps.length && !hidden.has('bestall')" class="card">
              <header class="card-head"><h2>Så beställer du arbete av oss</h2></header>
              <ol class="card-body steps">
                <li v-for="(s, i) in orderSteps" :key="i"><LinkText :text="s" /></li>
              </ol>
            </section>
            <section v-else-if="id === 'kontakt'" class="card">
              <header class="card-head"><h2>Kontakt</h2></header>
              <div class="card-body stack tight">
                <component
                  :is="team.leadPerson ? 'RouterLink' : 'div'"
                  v-if="team.lead"
                  :to="team.leadPerson ? `/person/${team.leadPerson.slug}` : undefined"
                  class="person-link"
                >
                  <PersonPhoto :id="team.leadPerson?.id" :name="team.lead" :version="team.leadPerson?.photoVersion" :size="36" />
                  <span><span class="pl-name">{{ team.lead }}</span><SubstituteBadge :name="team.lead" /><br /><span class="muted small">Teamledare</span></span>
                </component>
                <p v-else class="muted small">Teamet har ingen teamledare angiven.</p>
                <p v-if="team.lastEdit" class="faint xs">Sidan ändrades senast {{ fmtDate(team.lastEdit.timestamp) }} av {{ team.lastEdit.user }}.</p>
                <p v-if="hidden.size && team.canEdit" class="faint xs">Dolt på sidan: {{ [...hidden].map(hiddenLabel).join(', ') }}.</p>
              </div>
            </section>
            <!-- Egna rutor som teamet har skrivit (v1.40). -->
            <section v-else-if="boxOf(id)" class="card own-box">
              <header class="card-head"><h2>{{ boxOf(id).title }}</h2></header>
              <div v-if="boxOf(id).text" class="card-body prose"><LinkText :text="boxOf(id).text" /></div>
            </section>
          </template>
        </component>
      </div>
    </template>
  </div>
</template>

<style scoped>
.team-skills {
  display: flex;
  flex-direction: column;
}
/* De utfällda fortsätter raderna ovanför, med samma avstånd. */
.team-wishes h3 {
  margin: 0 0 6px;
  color: var(--text-muted);
}
.team-wishes p {
  margin: 0;
}
.team-skills .tags.more {
  padding-top: 6px;
}
.team-skills .cnt {
  margin-left: 2px;
  font-weight: 500;
  color: var(--text-muted);
  font-variant-numeric: tabular-nums;
}
.team-skills .link-btn {
  align-self: flex-start;
  margin-top: var(--sp-2);
}
.team-skills p {
  margin: var(--sp-2) 0 0;
}
.tech-apps {
  display: flex;
  flex-wrap: wrap;
  gap: 2px 10px;
}
.hero {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-5);
  border-top: 6px solid var(--team);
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
  align-items: center;
  gap: var(--sp-2);
}
.hero-lead {
  display: flex;
  align-items: center;
  gap: var(--sp-4);
  flex-wrap: wrap;
}
.members {
  display: flex;
  flex-direction: column;
  /* I sidospalten (v1.40) kan beläggningen bli bredare än spalten. */
  overflow-x: auto;
}
.m-row {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 6px;
  align-items: center;
  padding: 8px var(--sp-4);
  border-bottom: 1px solid var(--border);
}
.members.occ .m-row {
  grid-template-columns: minmax(170px, 1.5fr) repeat(3, minmax(70px, 1fr)) 52px;
}
.m-head {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  background: var(--surface-2);
}
.m-total {
  background: var(--surface-2);
  border-bottom: 0;
}
.m-name {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.m-name .resp {
  display: inline-flex;
  vertical-align: -1px;
  margin-left: 2px;
  color: var(--accent);
}
.m-cell {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.m-cell .xs {
  text-align: right;
}
.m-pct {
  font-weight: 600;
}
.legend-wrap {
  padding-top: var(--sp-3);
  padding-bottom: var(--sp-3);
}
.people {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 2px 8px;
}
.stack.tight {
  gap: var(--sp-2);
}
.steps {
  margin: 0;
  padding-left: calc(var(--sp-4) + 18px);
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  line-height: 1.5;
}
@media (max-width: 767px) {
  .hero {
    padding: var(--sp-4);
  }
  .members.occ .m-row {
    grid-template-columns: minmax(0, 1fr) repeat(3, 60px);
  }
  .m-pct,
  .m-head > :last-child,
  .m-cell .xs {
    display: none;
  }
  .m-row {
    padding: 8px var(--sp-3);
  }
}
</style>
