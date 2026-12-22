<script setup>
// Applikationsregistret (/applikationer): uppdragsmatrisen för alla team. Sök, filtrera på team, gruppera och välj kolumner.
import { computed, ref, watch } from 'vue'
import { saveBrowseList } from '../utils/browse.js'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store, canEdit, usePref } from '../store.js'
import { STATUS } from '../utils/format.js'
import { defaultCode } from '../utils/timecode.js'
import { highlight } from '../utils/search.js'
import Icon from '../components/Icon.vue'
import TimeCode from '../components/TimeCode.vue'
import LifecycleChip from '../components/LifecycleChip.vue'
import { LC_CLASS, LC_ICON, LC_NAMES, lifecycleIndex, lifecycleOf, optionsOf, valuesOf } from '../utils/lifecycle.js'

const route = useRoute()
const router = useRouter()
const apps = ref(null)
const fields = ref([])
const error = ref(null)

async function load() {
  try {
    const [a, f] = await Promise.all([api.get('/api/applications'), api.get('/api/applications/fields')])
    apps.value = a
    fields.value = f
    // En gruppering på ett fält som inte finns längre gäller inte.
    if (!groupOptions.value.some((o) => o.key === groupBy.value)) groupBy.value = ''
  } catch (e) {
    error.value = e
  }
}
load()
// Inloggning/utloggning ändrar om inaktiva syns.
watch(() => store.me?.role, load)

const q = ref(String(route.query.q ?? ''))
const teamFilter = ref(route.query.team ? Number(route.query.team) : null)
// Grupperingen man valt sparas och gäller nästa gång. En länk med ?grupp= går före.
const groupPref = usePref('applikationer.gruppering', '', (v) => typeof v === 'string')
const groupBy = ref(route.query.grupp !== undefined ? String(route.query.grupp) : groupPref.value)
watch(groupBy, (v) => (groupPref.value = v))
const showInactive = ref(false)
// Bara applikationer med teknik som är utgående eller inte längre supporteras (v1.9).
const outdatedOnly = ref(route.query.uppgradera === '1')
watch([q, teamFilter, groupBy, outdatedOnly], () => {
  router.replace({
    query: {
      q: q.value.trim() || undefined,
      team: teamFilter.value ?? undefined,
      grupp: groupBy.value || undefined,
      uppgradera: outdatedOnly.value ? '1' : undefined,
    },
  })
})

// Kolumner: fälten som admin markerat visas från början. Valet sparas som de andra visningsvalen.
const colsPref = usePref('applikationer.kolumner', { hidden: [], shown: [] }, (v) => Array.isArray(v?.hidden) && Array.isArray(v?.shown))
const hiddenCols = computed(() => new Set(colsPref.value.hidden))
const shownCols = computed(() => new Set(colsPref.value.shown))
const colsOpen = ref(false)
const fixedCols = [
  { key: 'team', label: 'Team' },
  { key: 'object', label: 'Förvaltningsobjekt' },
  { key: 'assignments', label: 'Uppdrag och tidkod' },
  { key: 'devops', label: 'DevOps' },
]
const allCols = computed(() => [
  ...fixedCols,
  ...fields.value.map((f) => ({ key: `f${f.id}`, label: f.name, field: f, byDefault: f.showInTable })),
])
// Fält som inte visas från början sparas som "visade", allt annat som "dolda".
const optIn = (c) => !!c.field && !c.byDefault
const colVisible = (c) => (optIn(c) ? shownCols.value.has(c.key) : !hiddenCols.value.has(c.key))
function toggleCol(c) {
  const list = optIn(c) ? 'shown' : 'hidden'
  const next = new Set(colsPref.value[list])
  next.has(c.key) ? next.delete(c.key) : next.add(c.key)
  colsPref.value = { ...colsPref.value, [list]: [...next] }
}
const visible = computed(() => new Set(allCols.value.filter(colVisible).map((c) => c.key)))
// Livscykel per listvärde. Värden som är utgående eller inte supporteras färgas i tabellen.
const lcIndex = computed(() => lifecycleIndex(fields.value))
const lcOf = (a, f) => (f.type === 'Lista' ? lifecycleOf(lcIndex.value, f.id, a.fields[f.id]) : null)
const outdatedFieldsOf = (a) => fields.value.filter((f) => lcOf(a, f))
// Med filtret på visas alltid fälten som har teknik att uppgradera, även om kolumnen är dold.
const extraFields = computed(() =>
  outdatedOnly.value ? fields.value.filter((f) => !visible.value.has(`f${f.id}`) && (apps.value ?? []).some((a) => a.isActive && lcOf(a, f))) : [],
)
const visibleFields = computed(() => fields.value.filter((f) => visible.value.has(`f${f.id}`) || extraFields.value.includes(f)))
const hiddenCount = computed(() => allCols.value.length - visible.value.size)

const teams = computed(() => store.planning?.teams ?? [])
const teamBy = computed(() => new Map(teams.value.map((t) => [t.id, t])))
const objectBy = computed(() => new Map((store.planning?.objects ?? []).map((o) => [o.id, o])))

function searchText(a) {
  return [
    a.name,
    teamBy.value.get(a.teamId)?.name,
    objectBy.value.get(a.objectId)?.name,
    a.description,
    a.projKod,
    ...Object.values(a.fields),
    ...a.contactsIt,
    ...a.contactsBusiness,
    ...a.assignments.flatMap((x) => [x.name, ...x.timeCodes.map((c) => `${c.text} ${c.label ?? ''}`)]),
  ]
    .join(' ')
    .toLowerCase()
}

const rows = computed(() => {
  const term = q.value.trim().toLowerCase()
  // Tidkoden kan skrivas med punkter som den visas: 71420 · 3120 · 0418.
  const codeTerm = term.replace(/[·.\-/]/g, ' ').replace(/\s+/g, ' ').trim()
  return (apps.value ?? [])
    .filter((a) => a.isActive || showInactive.value)
    .filter((a) => teamFilter.value === null || a.teamId === teamFilter.value)
    .filter((a) => !outdatedOnly.value || outdatedFieldsOf(a).length)
    .filter((a) => !term || searchText(a).includes(term) || (!!codeTerm && searchText(a).includes(codeTerm)))
    .map((a) => {
      const first = a.assignments[0]
      return { a, first, code: defaultCode(first?.timeCodes), moreCodes: Math.max(0, (first?.timeCodes.length ?? 0) - 1) }
    })
})

const groupOptions = computed(() => [
  { key: '', label: 'Ingen' },
  { key: 'team', label: 'Team' },
  { key: 'object', label: 'Förvaltningsobjekt' },
  { key: 'assignment', label: 'Uppdrag' },
  ...fields.value.filter((f) => f.type === 'Lista').map((f) => ({ key: `f${f.id}`, label: f.name })),
])
const groups = computed(() => {
  if (!groupBy.value) return [{ key: 'all', title: null, items: rows.value }]
  const map = new Map()
  const add = (key, title, color, r) => {
    if (!map.has(key)) map.set(key, { key, title, color, items: [] })
    map.get(key).items.push(r)
  }
  for (const r of rows.value) {
    const a = r.a
    if (groupBy.value === 'team') {
      const t = teamBy.value.get(a.teamId)
      add(t?.id ?? 0, t?.name ?? 'Utan team', t?.color, r)
    } else if (groupBy.value === 'object') {
      const o = objectBy.value.get(a.objectId)
      add(o?.id ?? 0, o?.name ?? 'Utan objekt', o?.color, r)
    } else if (groupBy.value === 'assignment') {
      if (!a.assignments.length) add('none', 'Saknar uppdrag', null, r)
      // Har applikationen flera uppdrag syns den i varje grupp.
      for (const x of a.assignments) add(x.id, x.name, null, r)
    } else {
      const id = Number(groupBy.value.slice(1))
      const values = valuesOf(a.fields[id])
      if (!values.length) add('', 'Inget värde', null, r)
      // Har applikationen flera värden (v1.31) syns den i varje grupp, som med uppdragen.
      for (const v of values) add(v.toLowerCase(), v, null, r)
    }
  }
  const coll = new Intl.Collator('sv')
  return [...map.values()].sort((x, y) => (x.key === 0 || x.key === '' || x.key === 'none') - (y.key === 0 || y.key === '' || y.key === 'none') || coll.compare(x.title, y.title))
})
// Ordningen som visas sparas, så att applikationssidan kan bläddra till föregående och nästa (v1.37.3).
watch(groups, (gs) => saveBrowseList('applikationer', gs.flatMap((g) => g.items.map((r) => ({ key: r.a.slug, name: r.a.name })))), { immediate: true })
const closed = ref(new Set())
function toggleGroup(key) {
  const s = new Set(closed.value)
  s.has(key) ? s.delete(key) : s.add(key)
  closed.value = s
}

const total = computed(() => (apps.value ?? []).filter((a) => a.isActive || showInactive.value).length)
const inactiveCount = computed(() => (apps.value ?? []).filter((a) => !a.isActive).length)
const outdatedCount = computed(() => (apps.value ?? []).filter((a) => (a.isActive || showInactive.value) && outdatedFieldsOf(a).length).length)
const colCount = computed(() => 1 + visible.value.size + extraFields.value.length)
const fieldValue = (a, f) => a.fields[f.id]
// Varje värde för sig (v1.31): ett fält som Ramverk kan ha .NET 8, 9 och 10, var och en med sin livscykel.
const cellValues = (a, f) =>
  optionsOf(lcIndex.value, f.id, a.fields[f.id]).map((x) => ({ ...x, lc: x.option?.effective && x.option.effective !== 'Aktuell' ? x.option.effective : null }))
const mark = (text) => highlight(text, q.value.trim())
</script>

<template>
  <div class="page wide">
    <div class="page-head">
      <div>
        <h1>Applikationer</h1>
        <p class="sub">Uppdragsmatrisen för alla team på ett ställe · {{ total }} {{ total === 1 ? 'applikation' : 'applikationer' }}</p>
      </div>
      <span class="spacer" />
      <RouterLink v-if="canEdit" class="btn" to="/applikationer/importera"><Icon name="upload" :size="16" /> Importera från Excel</RouterLink>
      <a class="btn" href="/api/export/applications.csv"><Icon name="download" :size="16" /> Excel</a>
      <RouterLink v-if="canEdit" class="btn primary" to="/applikationer/ny"><Icon name="plus" :size="16" /> Ny applikation</RouterLink>
    </div>

    <div class="filters">
      <div class="search">
        <Icon name="search" :size="14" />
        <input v-model="q" class="input" type="search" placeholder="Sök applikation, teknik, tidkod, kontaktperson…" aria-label="Sök applikationer" />
      </div>
      <div class="row wrap" role="group" aria-label="Filtrera på team">
        <button class="chip" type="button" :aria-pressed="teamFilter === null" @click="teamFilter = null">Alla team</button>
        <button v-for="t in teams.filter((x) => x.isActive)" :key="t.id" class="chip dot" type="button" :style="{ '--chip-color': t.color }" :aria-pressed="teamFilter === t.id" @click="teamFilter = teamFilter === t.id ? null : t.id">
          {{ t.name }}
        </button>
      </div>
      <span class="spacer" />
      <label class="row group-by">
        <span class="muted small">Gruppera på</span>
        <select v-model="groupBy" class="input">
          <option v-for="o in groupOptions" :key="o.key" :value="o.key">{{ o.label }}</option>
        </select>
      </label>
      <div class="cols-menu">
        <button class="btn sm" type="button" :aria-expanded="colsOpen" @click="colsOpen = !colsOpen">
          <Icon name="table" :size="14" /> Kolumner<span v-if="hiddenCount" class="muted">&nbsp;· {{ hiddenCount }} dolda</span>
        </button>
        <div v-if="colsOpen" class="cols-pop" @keydown.esc="colsOpen = false">
          <label v-for="c in allCols" :key="c.key" class="checkbox">
            <input type="checkbox" :checked="colVisible(c)" @change="toggleCol(c)" /> {{ c.label }}
          </label>
          <button class="btn sm ghost" type="button" @click="colsOpen = false">Klar</button>
        </div>
      </div>
      <label v-if="outdatedCount || outdatedOnly" class="checkbox small">
        <input v-model="outdatedOnly" type="checkbox" /> Bara teknik som behöver uppgraderas ({{ outdatedCount }})
      </label>
      <label v-if="canEdit && inactiveCount" class="checkbox small">
        <input v-model="showInactive" type="checkbox" /> Visa inaktiva ({{ inactiveCount }})
      </label>
    </div>

    <div v-if="error" class="card empty">
      <Icon name="alert" :size="28" />
      <h3>Kunde inte visa registret</h3>
      <p>{{ error.message }}</p>
    </div>
    <div v-else-if="!apps" class="skeleton" style="height: 320px; border-radius: 10px" />

    <div v-else class="card table-card">
      <div class="table-wrap">
        <table class="table app-table">
          <thead>
            <tr>
              <th class="sticky-col">Applikation</th>
              <th v-if="visible.has('team')">Team</th>
              <th v-if="visible.has('object')">Förvaltningsobjekt</th>
              <th v-if="visible.has('assignments')">Uppdrag och tidkod</th>
              <th v-for="f in visibleFields" :key="f.id">{{ f.name }}</th>
              <th v-if="visible.has('devops')" class="center">DevOps</th>
            </tr>
          </thead>
          <tbody v-for="g in groups" :key="g.key">
            <tr v-if="g.title !== null" class="grp-row">
              <th :colspan="colCount" scope="rowgroup">
                <button class="grp-toggle" type="button" :aria-expanded="!closed.has(g.key)" @click="toggleGroup(g.key)">
                  <Icon name="chevron-right" :size="14" class="chev" />
                  <span v-if="g.color" class="team-swatch" :style="{ background: g.color }" />
                  {{ g.title }} <span class="chip">{{ g.items.length }}</span>
                </button>
              </th>
            </tr>
            <template v-if="!closed.has(g.key)">
              <tr v-for="r in g.items" :key="`${g.key}-${r.a.id}`" :class="{ inactive: !r.a.isActive }">
                <td class="sticky-col">
                  <RouterLink :to="`/applikationer/${r.a.slug}`" class="app-name">
                    <template v-for="(p, i) in mark(r.a.name)" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
                  </RouterLink>
                  <span v-if="!r.a.isActive" class="chip">Inaktiv</span>
                </td>
                <td v-if="visible.has('team')">
                  <RouterLink v-if="teamBy.get(r.a.teamId)" :to="`/team/${teamBy.get(r.a.teamId).slug}`" class="chip dot" :style="{ '--chip-color': teamBy.get(r.a.teamId).color }">
                    {{ teamBy.get(r.a.teamId).name }}
                  </RouterLink>
                  <span v-else class="faint">–</span>
                </td>
                <td v-if="visible.has('object')">
                  <span v-if="objectBy.get(r.a.objectId)" class="ellipsis">{{ objectBy.get(r.a.objectId).name }}</span>
                  <span v-else class="faint">–</span>
                </td>
                <td v-if="visible.has('assignments')" class="asg-cell">
                  <template v-if="r.first">
                    <span class="asg-line">
                      <RouterLink :to="`/uppdrag/${r.first.id}`" class="ellipsis" :title="STATUS[r.first.status]">{{ r.first.name }}</RouterLink>
                      <span v-if="r.a.assignments.length > 1" class="faint xs" :title="r.a.assignments.slice(1).map((x) => x.name).join(', ')">+{{ r.a.assignments.length - 1 }} uppdrag</span>
                    </span>
                    <TimeCode v-if="r.code" :code="r.code" :more="r.moreCodes" />
                    <span v-else class="faint xs">Ingen tidkod</span>
                  </template>
                  <span v-else class="faint small">Saknar uppdrag</span>
                </td>
                <td v-for="f in visibleFields" :key="f.id">
                  <template v-if="fieldValue(r.a, f)">
                    <a v-if="f.type === 'Lank'" :href="fieldValue(r.a, f)" target="_blank" rel="noopener noreferrer" class="ellipsis">{{ fieldValue(r.a, f) }}</a>
                    <span v-else-if="f.type === 'Lista'" class="vals">
                      <template v-for="x in cellValues(r.a, f)" :key="x.value">
                        <span v-if="x.lc" class="val lc" :class="LC_CLASS[x.lc]" :title="x.option.text">
                          <span><template v-for="(p, i) in mark(x.value)" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template></span>
                          <Icon :name="LC_ICON[x.lc]" :size="12" />
                          <span class="sr-only">({{ LC_NAMES[x.lc] }})</span>
                        </span>
                        <span v-else class="val">
                          <template v-for="(p, i) in mark(x.value)" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
                        </span>
                      </template>
                    </span>
                    <span v-else class="val">
                      <template v-for="(p, i) in mark(fieldValue(r.a, f))" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
                    </span>
                  </template>
                  <span v-else class="faint">–</span>
                </td>
                <td v-if="visible.has('devops')" class="center">
                  <a v-if="r.a.devOpsUrl" :href="r.a.devOpsUrl" target="_blank" rel="noopener noreferrer" class="btn icon sm ghost" :aria-label="`Öppna ${r.a.name} i DevOps`" title="Öppna i DevOps">
                    <Icon name="external" :size="14" />
                  </a>
                </td>
              </tr>
            </template>
          </tbody>
          <tbody v-if="!rows.length">
            <tr>
              <td :colspan="colCount" class="empty-cell">
                <template v-if="apps.length">Inga applikationer matchar filtret.</template>
                <template v-else>
                  Registret är tomt.
                  <RouterLink v-if="canEdit" to="/applikationer/importera">Importera uppdragsmatrisen</RouterLink>
                  <template v-if="canEdit"> eller </template>
                  <RouterLink v-if="canEdit" to="/applikationer/ny">lägg till en applikation</RouterLink>.
                </template>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
    <div v-if="apps && outdatedCount" class="lc-legend faint xs" aria-label="Livscykel">
      <span>Livscykel:</span>
      <LifecycleChip value="Aktuell" />
      <LifecycleChip value="Utgående" lifecycle="Utgaende" text="Support upphör inom ett år, eller utgående enligt beslut" />
      <LifecycleChip value="Ej supporterad" lifecycle="EjSupporterad" text="Supporten har upphört" />
      <span>Styrs under Admin › Applikationsfält.</span>
    </div>
    <p class="faint xs foot">
      Tidkoden kommer från applikationens uppdrag och kopieras med knappen. Har applikationen flera uppdrag visas det första och antalet övriga.
      Har uppdraget flera tidkoder visas standardkoden och antalet övriga. Sökningen hittar alla tidkoder.
    </p>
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
  width: 300px;
  max-width: 100%;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
  height: 30px;
}
.group-by {
  gap: var(--sp-2);
}
.group-by .input {
  width: auto;
  height: 30px;
}
.cols-menu {
  position: relative;
}
.cols-pop {
  position: absolute;
  right: 0;
  top: calc(100% + 4px);
  z-index: 20;
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 220px;
  padding: var(--sp-3);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-2);
}
.table-card {
  overflow: hidden;
}
.app-table td,
.app-table th {
  white-space: nowrap;
  vertical-align: middle;
}
.app-table td {
  max-width: 260px;
}
.sticky-col {
  position: sticky;
  left: 0;
  z-index: 1;
  background: var(--surface);
}
thead .sticky-col {
  z-index: 2;
}
.app-name {
  font-weight: 600;
  margin-right: 6px;
}
tr.inactive td {
  color: var(--text-muted);
}
.asg-cell {
  min-width: 220px;
}
.asg-line {
  display: flex;
  align-items: baseline;
  gap: 6px;
  min-width: 0;
  margin-bottom: 2px;
}
.grp-row th {
  background: var(--surface-2);
  padding: 0;
  position: static;
  text-transform: none;
  letter-spacing: 0;
  font-size: var(--fs-base);
  color: var(--text);
}
.grp-toggle {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  padding: 8px var(--sp-3);
  border: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-weight: 650;
  cursor: pointer;
  text-align: left;
  position: sticky;
  left: 0;
}
.grp-toggle .chev {
  transition: transform var(--dur-2) var(--ease-out);
}
.grp-toggle[aria-expanded='true'] .chev {
  transform: rotate(90deg);
}
.team-swatch {
  width: 10px;
  height: 10px;
  border-radius: 3px;
}
.center {
  text-align: center;
}
.empty-cell {
  padding: var(--sp-6) var(--sp-4);
  text-align: center;
  color: var(--text-muted);
}
/* Flera värden i samma cell (v1.31), t.ex. .NET 8, .NET 9 och .NET 10. */
.vals {
  display: inline-flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 8px;
}
.lc-legend {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  margin-top: var(--sp-3);
}
.foot {
  margin-top: var(--sp-3);
  max-width: 760px;
}
@media (max-width: 767px) {
  .search {
    width: 100%;
  }
}
</style>
