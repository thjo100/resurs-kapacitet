<script setup>
// Utvecklare (/utvecklare): alla personer som en resultatlista med sök, team-, typ- och kompetensfilter.
// Varje kort leder till personsidan. Det personen valt att dölja visas inte här heller.
// Kompetensfiltret (v1.16) väljer ur katalogen och kräver alla valda: /utvecklare?kompetens=Vue&kompetens=.NET.
// Fokusområdet (v1.17) väljs i en lista: /utvecklare?fokus=frontend. Områdesansvariga visas då först.
// Vill göra mer av (v1.22) bara för planerare: märkena från kompetensplanernas önskemål, /utvecklare?villmer=Vue.
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, absencesEnabled, canEdit, toastError, usePref } from '../store.js'
import { monthLabel } from '../utils/pages.js'
import { highlight } from '../utils/search.js'
import { filterPeople, focusNames, freeHours, sortPeople, PEOPLE_SORTS } from '../utils/people.js'
import { skillKey, topSkills } from '../utils/skills.js'
import { fmt } from '../utils/format.js'
import { moreTags, wantsMore } from '../utils/wishes.js'
import OccCell from '../components/OccCell.vue'
import PersonPhoto from '../components/PersonPhoto.vue'
import Icon from '../components/Icon.vue'
import PhaseBadge from '../components/PhaseBadge.vue'
import ChecklistStartDialog from '../components/ChecklistStartDialog.vue'
import SkillPicker from '../components/SkillPicker.vue'

const route = useRoute()
const router = useRouter()
const data = ref(null)
const starting = ref(false)
const MAX_SKILLS = 6

// Filtren ligger i adressen så att en filtrerad lista kan delas (/utvecklare?q=vue&team=3).
const q = ref(String(route.query.q ?? ''))
const team = ref(String(route.query.team ?? ''))
const type = ref(String(route.query.typ ?? ''))
// Sorteringen man valt sparas och gäller nästa gång. En länk med ?sort= går före.
const validSort = (v) => PEOPLE_SORTS.some((s) => s.id === v)
const sortPref = usePref('utvecklare.sortering', 'namn', validSort)
const sortBy = ref(validSort(route.query.sort) ? String(route.query.sort) : sortPref.value)
watch(sortBy, (v) => (sortPref.value = v))
const inactive = ref(route.query.inaktiva === '1')
const focus = ref(String(route.query.fokus ?? ''))
// En länk till ett fokusområde när sidan redan är öppen, t.ex. från sökningen.
watch(
  () => route.query.fokus,
  (v) => (focus.value = String(v ?? '')),
)
const asList = (v) => (Array.isArray(v) ? v : v ? [v] : []).map(String)
const skills = ref(asList(route.query.kompetens))
// En länk till en kompetens när sidan redan är öppen, t.ex. från sökningen.
watch(
  () => route.query.kompetens,
  (v) => {
    const next = asList(v)
    if (next.join('\n') !== skills.value.join('\n')) skills.value = next
  },
)
const more = ref(String(route.query.villmer ?? ''))
watch(
  () => route.query.villmer,
  (v) => (more.value = String(v ?? '')),
)
watch([q, team, type, sortBy, inactive, skills, focus, more], () => {
  const query = { q: q.value.trim() || undefined, team: team.value || undefined, typ: type.value || undefined, fokus: focus.value || undefined }
  if (more.value) query.villmer = more.value
  if (skills.value.length) query.kompetens = skills.value
  if (sortBy.value !== 'namn') query.sort = sortBy.value
  if (inactive.value) query.inaktiva = '1'
  router.replace({ query })
})

const catalog = ref([])
const focusAreas = ref([])
onMounted(async () => {
  api
    .get('/api/skills')
    .then((list) => (catalog.value = list))
    .catch(() => (catalog.value = []))
  api
    .get('/api/focus-areas')
    .then((list) => (focusAreas.value = list.filter((a) => a.isActive)))
    .catch(() => (focusAreas.value = []))
  try {
    data.value = await api.get('/api/people')
  } catch (e) {
    data.value = { months: [], people: [] }
    toastError(e)
  }
})

const people = computed(() => data.value?.people ?? [])
// Önskemålen (v1.22): bara planerare och admin får dem.
const wishPeople = ref([])
const moreOptions = computed(() => {
  const tags = moreTags(wishPeople.value)
  // En länk med ett märke som ingen har längre visas ändå, så att filtret går att se och ta bort.
  if (more.value && !tags.some((t) => t.key === skillKey(more.value))) tags.push({ key: skillKey(more.value), text: more.value, count: 0 })
  return tags
})
watch(
  canEdit,
  (planner) => {
    if (!planner) return (wishPeople.value = [])
    api
      .get('/api/people/wishes')
      .then((dto) => {
        wishPeople.value = dto.people
        // ?villmer=vue visas som märket Vue i listan.
        const tag = moreTags(dto.people).find((t) => t.key === skillKey(more.value))
        if (tag) more.value = tag.text
      })
      .catch(() => (wishPeople.value = []))
  },
  { immediate: true },
)
const moreIds = computed(() => (more.value && canEdit.value ? wantsMore(wishPeople.value, skillKey(more.value)) : null))
const teams = computed(() => {
  const m = new Map()
  for (const p of people.value) if (p.team) m.set(p.team.id, p.team)
  return [...m.values()].sort((a, b) => a.name.localeCompare(b.name, 'sv'))
})
const hasNoTeam = computed(() => people.value.some((p) => !p.team))
const types = computed(() => [...new Set(people.value.map((p) => p.type))])
const inactiveCount = computed(() => people.value.filter((p) => !p.isActive).length)
const shown = computed(() =>
  sortPeople(
    filterPeople(moreIds.value ? people.value.filter((p) => moreIds.value.has(p.id)) : people.value, {
      q: q.value,
      team: team.value,
      type: type.value,
      skills: skills.value,
      focus: focus.value,
      inactive: inactive.value,
    }),
    sortBy.value,
    focus.value,
  ),
)
const filtered = computed(() => !!(q.value.trim() || team.value || type.value || skills.value.length || focus.value || more.value))
function clearFilters() {
  more.value = ''
  q.value = ''
  team.value = ''
  type.value = ''
  skills.value = []
  focus.value = ''
}
// Det valda fokusområdet: beskrivningen visas ovanför träffarna.
const focusArea = computed(() => focusAreas.value.find((a) => a.slug === focus.value) ?? null)
// Fokusområden personen är områdesansvarig för.
const responsibleFor = (p) => (p.focusAreas ?? []).filter((f) => f.isResponsible).map((f) => f.name)
// De tolv vanligaste kompetenserna bland dem som visas. Ett klick lägger till kompetensen i filtret.
const common = computed(() => (shown.value.length > 1 ? topSkills(shown.value, 12, skills.value) : []))
const selected = computed(() => new Set(skills.value.map(skillKey)))
const isSelected = (s) => selected.value.has(skillKey(s))

const TYPE_LABELS = { Intern: 'Interna', Konsult: 'Konsulter', Praktikant: 'Praktikanter' }
const thresholds = computed(() => store.planning?.settings)
// Det första ordet i sökningen markeras i namn och kompetenser.
const term = computed(() => q.value.trim().split(/\s+/)[0] ?? '')
const matches = (s) => !!term.value && s.toLowerCase().includes(term.value.toLowerCase())
// Valda kompetenser och de som matchar sökningen visas först.
const rank = (s) => (isSelected(s) ? 2 : matches(s) ? 1 : 0)
const skillsOf = (p) => [...p.skills].sort((a, b) => rank(b) - rank(a))
// Roll, typ och fokusområden: "Systemutvecklare, konsult · Frontend, Backend".
const subtitle = (p) =>
  [[p.role, p.type !== 'Intern' ? p.type.toLowerCase() : null].filter(Boolean).join(', '), focusNames(p).join(', ')]
    .filter(Boolean)
    .join(' · ')
const freeText = (p) => (freeHours(p) > 0 ? `${fmt(freeHours(p))} h ledigt` : 'Fullt belagd')
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Utvecklare</h1>
        <p class="sub">Alla personer – vad de kan, vilket team de tillhör och hur mycket de har att göra de kommande månaderna.</p>
      </div>
      <span class="spacer" />
      <!-- Någon börjar (v1.39): planerare och admin. -->
      <button v-if="canEdit && absencesEnabled" class="btn" type="button" @click="starting = true"><Icon name="plus" :size="16" /> Någon börjar</button>
      <ChecklistStartDialog v-if="starting" @close="starting = false" @started="(l) => router.push(`/person/${l.slug}#checklista`)" />
    </div>

    <div class="filters">
      <label class="search">
        <Icon name="search" :size="14" />
        <span class="sr-only">Sök personer</span>
        <input v-model="q" class="input" type="search" placeholder="Sök namn, roll eller kompetens…" />
      </label>
      <label class="sel">
        <span class="sr-only">Team</span>
        <select v-model="team" class="input">
          <option value="">Alla team</option>
          <option v-for="t in teams" :key="t.id" :value="String(t.id)">{{ t.name }}</option>
          <option v-if="hasNoTeam" value="inget">Utan team</option>
        </select>
      </label>
      <label v-if="types.length > 1" class="sel">
        <span class="sr-only">Typ</span>
        <select v-model="type" class="input">
          <option value="">Alla typer</option>
          <option v-for="t in types" :key="t" :value="t">{{ TYPE_LABELS[t] ?? t }}</option>
        </select>
      </label>
      <label v-if="focusAreas.length" class="sel">
        <span class="sr-only">Fokusområde</span>
        <select v-model="focus" class="input">
          <option value="">Alla fokusområden</option>
          <option v-for="a in focusAreas" :key="a.id" :value="a.slug">{{ a.name }}</option>
        </select>
      </label>
      <label v-if="canEdit && moreOptions.length" class="sel">
        <span class="sr-only">Vill göra mer av</span>
        <select v-model="more" class="input" title="Från kompetensplanernas önskemål. Syns bara för planerare och admin.">
          <option value="">Vill göra mer av…</option>
          <option v-for="t in moreOptions" :key="t.key" :value="t.text">Vill göra mer: {{ t.text }} ({{ t.count }})</option>
        </select>
      </label>
      <label v-if="inactiveCount" class="checkbox small">
        <input v-model="inactive" type="checkbox" />
        Visa inaktiva ({{ inactiveCount }})
      </label>
      <span class="spacer" />
      <label class="sel sort">
        <span class="faint small">Sortera</span>
        <select v-model="sortBy" class="input">
          <option v-for="s in PEOPLE_SORTS" :key="s.id" :value="s.id">{{ s.label }}</option>
        </select>
      </label>
    </div>
    <div v-if="catalog.length" class="skill-filter">
      <SkillPicker
        v-model="skills"
        :catalog="catalog"
        :allow-new="false"
        :browse="false"
        :max="10"
        :suggestions="common"
        suggestions-label="Vanligast i urvalet"
        label="Filtrera på kompetens"
        placeholder="Filtrera på kompetens, t.ex. Vue"
      />
    </div>

    <div v-if="focusArea" class="focus-info small">
      <Icon name="target" :size="16" />
      <span>
        <strong>{{ focusArea.name }}</strong><template v-if="focusArea.description"> – {{ focusArea.description }}</template>
        <span class="muted">
          · {{ focusArea.responsible.length === 1 ? 'Områdesansvarig' : 'Områdesansvariga' }}:
          {{ focusArea.responsible.length ? focusArea.responsible.map((r) => r.name).join(', ') : 'ingen ännu' }}
        </span>
      </span>
    </div>

    <p v-if="data" class="count muted small" aria-live="polite">
      {{ shown.length }} {{ shown.length === 1 ? 'person' : 'personer' }}<template v-if="filtered"> av {{ people.filter((p) => inactive || p.isActive).length }}</template>
      <button v-if="filtered" type="button" class="link-btn" @click="clearFilters">Rensa filter</button>
    </p>

    <div v-if="!data" class="people-grid">
      <div v-for="i in 6" :key="i" class="skeleton" style="height: 200px; border-radius: 10px" />
    </div>
    <div v-else-if="!shown.length" class="card empty">
      <Icon name="user" :size="28" />
      <h3>{{ people.length ? 'Ingen matchar' : 'Inga personer ännu' }}</h3>
      <p v-if="people.length">Prova ett annat sökord eller <button type="button" class="link-btn" @click="clearFilters">rensa filtren</button>.</p>
      <p v-else>Personer läggs upp under Admin → Resurser.</p>
    </div>
    <ul v-else class="people-grid" role="list">
      <li v-for="p in shown" :key="p.id">
        <RouterLink :to="`/person/${p.slug}`" class="card person-card" :class="{ inactive: !p.isActive }" :style="p.team ? { '--team': p.team.color } : null">
          <div class="pc-head">
            <PersonPhoto :id="p.id" :name="p.name" :version="p.photoVersion" :size="52" />
            <div class="pc-title">
              <h2>
                <template v-for="(part, i) in highlight(p.name, term)" :key="i"><mark v-if="part.mark">{{ part.text }}</mark><template v-else>{{ part.text }}</template></template>
              </h2>
              <span v-if="subtitle(p)" class="muted small ellipsis">{{ subtitle(p) }}</span>
              <span class="row wrap tight-row">
                <span v-if="p.team" class="chip dot" :style="{ '--chip-color': p.team.color }">{{ p.team.name }}</span>
                <span v-else class="chip">Utan team</span>
                <span v-if="p.isTeamLead" class="chip">Teamledare</span>
                <span v-for="a in responsibleFor(p)" :key="a" class="chip resp" :title="`Områdesansvarig för ${a}`"><Icon name="target" :size="11" />{{ a }}</span>
                <span v-if="!p.isActive" class="chip">Inaktiv</span>
                <PhaseBadge :person="p" />
              </span>
            </div>
          </div>
          <span v-if="p.status" class="status-bubble small"><span class="sr-only">Just nu:</span><span class="ellipsis">{{ p.status }}</span></span>
          <div v-if="p.skills.length" class="tags">
            <span v-for="s in skillsOf(p).slice(0, MAX_SKILLS)" :key="s" class="tag" :class="{ hit: matches(s), on: isSelected(s) }">
              <Icon v-if="isSelected(s)" name="check" :size="11" />{{ s }}
            </span>
            <span v-if="p.skills.length > MAX_SKILLS" class="tag more">+{{ p.skills.length - MAX_SKILLS }}</span>
          </div>
          <div v-if="p.capacity" class="pc-occ">
            <div class="row">
              <span class="muted small">Beläggning kommande månader</span>
              <span class="spacer" />
              <span class="small strong-num" title="Lediga timmar de kommande tre månaderna">{{ freeText(p) }}</span>
            </div>
            <div class="occ-row">
              <div v-for="(m, i) in data.months" :key="i" class="occ-col">
                <span class="faint xs">{{ monthLabel(m) }}</span>
                <OccCell :allocated="p.allocated[i]" :capacity="p.capacity[i]" mode="percent" :label="`${p.name}, ${monthLabel(m)}`" :thresholds="thresholds" />
              </div>
            </div>
          </div>
        </RouterLink>
      </li>
    </ul>
  </div>
</template>

<style scoped>
.filters {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  margin-bottom: var(--sp-3);
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 280px;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
}
.sel {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.sel .input {
  width: auto;
}
.count {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  margin: 0 0 var(--sp-3);
}
.link-btn {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  color: var(--accent);
  cursor: pointer;
  text-decoration: underline;
}
.people-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
  gap: var(--sp-4);
  margin: 0;
  padding: 0;
  list-style: none;
}
.people-grid > li {
  display: flex;
  min-width: 0;
}
.person-card {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-4);
  border-top: 4px solid var(--team, var(--border));
  color: var(--text);
  text-decoration: none;
  transition:
    box-shadow var(--dur-2) var(--ease-out),
    border-color var(--dur-2);
}
.person-card:hover,
.person-card:focus-visible {
  box-shadow: var(--sh-2);
  border-color: var(--border-strong);
  border-top-color: var(--team, var(--border-strong));
}
.person-card.inactive {
  opacity: 0.7;
}
.pc-head {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-3);
}
.pc-title {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
  flex: 1;
}
.pc-title h2 {
  font-size: var(--fs-lg);
  line-height: 1.25;
}
.tight-row {
  gap: 4px;
  margin-top: 4px;
}
mark {
  background: var(--accent-soft);
  color: inherit;
  border-radius: 2px;
}
.status-bubble {
  align-self: flex-start;
  padding: 4px 10px;
  font-size: var(--fs-sm);
  min-width: 0;
}
.tags {
  gap: 4px;
}
.tag {
  height: 22px;
  padding: 0 8px;
  background: var(--surface-2);
  color: var(--text-muted);
}
.tag.hit,
.tag.on {
  background: var(--accent-soft);
  color: var(--accent);
}
.tag.on {
  border-color: var(--accent);
}
.chip.resp {
  gap: 4px;
  background: var(--accent-soft);
  color: var(--accent);
}
.focus-info {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-2);
  max-width: 760px;
  padding: var(--sp-2) var(--sp-3);
  margin-bottom: var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
}
.focus-info > .icon {
  flex: none;
  margin-top: 1px;
  color: var(--accent);
}
.skill-filter {
  max-width: 640px;
  margin-bottom: var(--sp-3);
}
.tag.more {
  background: transparent;
}
.pc-occ {
  margin-top: auto;
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding-top: var(--sp-3);
  border-top: 1px solid var(--border);
}
.strong-num {
  font-weight: 600;
  font-variant-numeric: tabular-nums;
}
.occ-row {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 4px;
}
.occ-col {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
@media (max-width: 767px) {
  .search {
    width: 100%;
  }
  .sort .faint {
    display: none;
  }
}
</style>
