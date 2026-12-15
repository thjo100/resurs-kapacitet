<script setup>
// Admin › Kompetenser (v1.16): katalogen som alla väljer ur på sina sidor. Planerare och admin byter namn, sätter
// kategori och andra stavningar, slår ihop och tar bort. Överst: kompetenser med nästan samma namn, som kan slås ihop
// med ett klick, eller markeras som olika (v1.16.1) så att de inte föreslås igen. Antalet räknar alla som har
// kompetensen, även inaktiva och de som döljer sina kompetenser. v1.25: området i kompetensmatrisen som en kolumn, filtret
// Inte kopplade och områdena i dialogen, så att kopplingen kan sättas härifrån och inte bara under ✎ på ett område.
import { computed, reactive, ref } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import {
  SKILL_CATEGORIES,
  SKILL_MAX_LENGTH,
  cleanSkillName,
  distinctPairs,
  matrixRoots,
  peopleText,
  placeText,
  similarSkills,
  skillKey,
  splitSkills,
} from '../utils/skills.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import Expander from './Expander.vue'

const route = useRoute()
const skills = ref(null)
const q = ref(String(route.query.q ?? ''))
const category = ref('')
const linked = ref(String(route.query.matris ?? ''))

async function load() {
  try {
    skills.value = await api.get('/api/skills')
  } catch (e) {
    skills.value = []
    toastError(e)
  }
}
load()

const list = computed(() => skills.value ?? [])
const total = (s) => s.total ?? s.people ?? 0
const categories = computed(() =>
  [...new Set([...SKILL_CATEGORIES, ...list.value.map((s) => s.category).filter(Boolean)])].sort(
    (a, b) => (SKILL_CATEGORIES.indexOf(a) + 1 || 99) - (SKILL_CATEGORIES.indexOf(b) + 1 || 99) || a.localeCompare(b, 'sv'),
  ),
)
const withRoot = computed(() => matrixRoots(list.value).size > 1)
const unlinkedCount = computed(() => list.value.filter((s) => !s.nodes?.length).length)
const usedCategories = computed(() => categories.value.filter((c) => list.value.some((s) => s.category === c)))
const shown = computed(() => {
  const key = skillKey(q.value)
  return list.value.filter(
    (s) =>
      (!category.value || (category.value === '-' ? !s.category : s.category === category.value)) &&
      (!linked.value || (linked.value === 'nej' ? !s.nodes?.length : !!s.nodes?.length)) &&
      (!key || [s.name, ...s.aliases].some((n) => skillKey(n).includes(key))),
  )
})
const similar = computed(() => similarSkills(list.value))
const dismissed = computed(() => distinctPairs(list.value))
const showDismissed = ref(false)
const hiddenText = (s) => (s.total != null && s.total !== s.people ? `${s.total - s.people} av dem syns inte för andra (inaktiva eller döljer sina kompetenser)` : '')

// ---------- Ändra ----------
const edit = reactive({ open: false, skill: null, name: '', category: '', aliases: [], alias: '', keepOld: true, busy: false, nodeIds: [], nodeQ: '' })
function openEdit(s) {
  Object.assign(edit, {
    open: true, skill: s, name: s.name, category: s.category ?? '', aliases: [...s.aliases], alias: '', keepOld: true, busy: false,
    nodeIds: (s.nodes ?? []).map((n) => n.id), nodeQ: '',
  })
  loadTree()
}

// Områdena i kompetensmatrisen, i trädets ordning med djup, för dialogen.
const tree = ref(null)
async function loadTree() {
  if (tree.value) return
  try {
    const model = await api.get('/api/competency/model')
    const children = new Map()
    for (const n of model.nodes) children.set(n.parentId ?? 0, [...(children.get(n.parentId ?? 0) ?? []), n])
    const flat = []
    const walk = (parent, depth, path) => {
      for (const n of (children.get(parent) ?? []).sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id)) {
        const p = [...path, n.title]
        flat.push({ id: n.id, title: n.title, depth, path: p, isKey: n.isKeyCompetency })
        walk(n.id, depth + 1, p)
      }
    }
    walk(0, 0, [])
    tree.value = flat
  } catch (e) {
    tree.value = []
    toastError(e)
  }
}
const treeById = computed(() => new Map((tree.value ?? []).map((n) => [n.id, n])))
const treeRoots = computed(() => (tree.value ?? []).filter((n) => n.depth === 0).length)
const nodeLabel = (n) => placeText(n, treeRoots.value > 1)
const treeShown = computed(() => {
  const q = edit.nodeQ.trim().toLowerCase()
  return (tree.value ?? []).filter((n) => !q || n.path.join(' ').toLowerCase().includes(q))
})
function toggleNode(id) {
  edit.nodeIds = edit.nodeIds.includes(id) ? edit.nodeIds.filter((x) => x !== id) : [...edit.nodeIds, id]
}
const renamedKey = computed(() => edit.skill && skillKey(edit.name) !== skillKey(edit.skill.name))
function addAlias() {
  for (const a of splitSkills(edit.alias)) if (!edit.aliases.some((x) => skillKey(x) === skillKey(a))) edit.aliases.push(a)
  edit.alias = ''
}
function onAliasKey(e) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    addAlias()
  } else if (e.key === 'Backspace' && !edit.alias && edit.aliases.length) edit.aliases.pop()
}
async function saveEdit() {
  addAlias()
  const name = cleanSkillName(edit.name)
  if (!name) return toast('Kompetensen måste ha ett namn.', { type: 'error' })
  if (name.length > SKILL_MAX_LENGTH) return toast(`Namnet får vara högst ${SKILL_MAX_LENGTH} tecken.`, { type: 'error' })
  // Det gamla namnet blir en annan stavning, så att den som skriver det får kompetensen.
  const aliases = renamedKey.value && edit.keepOld ? [edit.skill.name, ...edit.aliases] : edit.aliases
  edit.busy = true
  try {
    const res = await api.put(`/api/skills/${edit.skill.id}`, {
      name,
      category: edit.category.trim(),
      aliases,
      ...(tree.value?.length ? { nodeIds: edit.nodeIds } : {}),
    })
    toast(res.message, { type: 'success' })
    edit.open = false
    await load()
  } catch (e) {
    toastError(e)
  } finally {
    edit.busy = false
  }
}

// ---------- Slå ihop ----------
const merge = reactive({ open: false, from: null, intoId: null, busy: false })
const mergeTargets = computed(() => list.value.filter((s) => s.id !== merge.from?.id))
const mergeInto = computed(() => list.value.find((s) => s.id === merge.intoId) ?? null)
function openMerge(from, into = null) {
  Object.assign(merge, { open: true, from, intoId: into?.id ?? null, busy: false })
}
async function doMerge(from = merge.from, into = mergeInto.value) {
  if (!from || !into) return
  merge.busy = true
  try {
    const res = await api.post(`/api/skills/${from.id}/merge`, { intoId: into.id })
    toast(res.message, { type: 'success' })
    merge.open = false
    await load()
  } catch (e) {
    toastError(e)
  } finally {
    merge.busy = false
  }
}
async function quickMerge(pair) {
  const ok = await confirmDialog({
    title: `Slå ihop ${pair.merge.name} med ${pair.keep.name}?`,
    message: mergeText(pair.merge, pair.keep),
    confirmLabel: 'Slå ihop',
  })
  if (ok) await doMerge(pair.merge, pair.keep)
}
const mergeText = (from, into) =>
  `${total(from) ? `${peopleText(total(from))} får ${into.name} i stället för ${from.name}. ` : ''}${from.name} sparas som en annan stavning av ${into.name}, så den som skriver det får ${into.name}.`

// ---------- Inte samma ----------
// Paret föreslås inte igen, för någon. Det går att ångra direkt i meddelandet eller i listan under förslagen.
async function notSame(pair) {
  try {
    const res = await api.post(`/api/skills/${pair.merge.id}/distinct`, { otherId: pair.keep.id })
    toast(res.message, { type: 'success', action: { label: 'Ångra', fn: () => sameAgain({ a: pair.merge, b: pair.keep }) } })
    await load()
  } catch (e) {
    toastError(e)
  }
}
async function sameAgain(pair) {
  try {
    await api.del(`/api/skills/${pair.a.id}/distinct/${pair.b.id}`)
    toast(`${pair.a.name} och ${pair.b.name} kan föreslås igen.`)
    await load()
  } catch (e) {
    toastError(e)
  }
}

// ---------- Ta bort ----------
async function remove(s) {
  const n = total(s)
  const ok = await confirmDialog({
    title: `Ta bort ${s.name}?`,
    message: n
      ? `${s.name} tas bort ur katalogen och från ${peopleText(n)}. Det går inte att ångra.`
      : `${s.name} tas bort ur katalogen.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/skills/${s.id}`)
    toast(`${s.name} togs bort.`)
    edit.open = false
    await load()
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="stack">
    <section v-if="similar.length || dismissed.length" class="card similar">
      <header class="card-head">
        <div>
          <h3>Liknande namn <span v-if="similar.length" class="chip">{{ similar.length }}</span></h3>
          <p class="muted small">
            Kompetenser med nästan samma namn. Slå ihop dem, så hittar filtret alla som kan samma sak. Är de olika saker, som Java och JavaScript,
            väljer du Inte samma.
          </p>
        </div>
      </header>
      <ul v-if="similar.length" class="pairs" role="list">
        <li v-for="p in similar" :key="`${p.merge.id}-${p.keep.id}`">
          <span class="pair">
            <span class="tag plain">{{ p.merge.name }} <span class="cnt">{{ total(p.merge) }}</span></span>
            <Icon name="arrow-right" :size="14" class="faint" />
            <span class="tag plain">{{ p.keep.name }} <span class="cnt">{{ total(p.keep) }}</span></span>
          </span>
          <span class="spacer" />
          <span class="pair-actions">
            <button class="btn ghost sm" type="button" :title="`${p.merge.name} och ${p.keep.name} föreslås inte igen`" @click="notSame(p)">Inte samma</button>
            <button class="btn sm" type="button" @click="quickMerge(p)"><Icon name="merge" :size="14" /> Slå ihop</button>
            <button class="btn ghost icon sm" type="button" :aria-label="`Slå ihop åt andra hållet: ${p.keep.name} med ${p.merge.name}`" title="Åt andra hållet" @click="quickMerge({ keep: p.merge, merge: p.keep })">
              <Icon name="swap" :size="14" />
            </button>
          </span>
        </li>
      </ul>
      <p v-else class="muted small no-pairs">Inga fler förslag.</p>
      <div v-if="dismissed.length" class="dismissed">
        <button type="button" class="link-btn small" :aria-expanded="showDismissed" aria-controls="skills-dismissed" @click="showDismissed = !showDismissed">
          <Icon :name="showDismissed ? 'chevron-up' : 'chevron-down'" :size="13" /> Markerade som olika ({{ dismissed.length }})
        </button>
        <Expander id="skills-dismissed" :open="showDismissed">
          <ul class="pairs inner" role="list">
            <li v-for="p in dismissed" :key="`${p.a.id}-${p.b.id}`">
              <span class="pair">
                <span class="tag plain">{{ p.a.name }}</span>
                <Icon name="x" :size="12" class="faint" />
                <span class="tag plain">{{ p.b.name }}</span>
              </span>
              <span class="spacer" />
              <button class="btn ghost sm" type="button" :aria-label="`Ångra: föreslå ${p.a.name} och ${p.b.name} igen`" @click="sameAgain(p)">
                <Icon name="undo" :size="14" /> Ångra
              </button>
            </li>
          </ul>
        </Expander>
      </div>
    </section>

    <section class="card">
      <header class="card-head">
        <div>
          <h3>Kompetenser <span class="chip">{{ list.length }}</span></h3>
          <p class="muted small">
            Katalogen som alla väljer ur på sina sidor. Nya kompetenser läggs till när någon skriver en som inte finns, och de som ingen har och som
            saknar kategori och andra stavningar tas bort automatiskt.
          </p>
        </div>
        <span class="spacer" />
        <label class="sel">
          <span class="sr-only">Kategori</span>
          <select v-model="category" class="input">
            <option value="">Alla kategorier</option>
            <option v-for="c in usedCategories" :key="c" :value="c">{{ c }}</option>
            <option value="-">Utan kategori</option>
          </select>
        </label>
        <label class="sel">
          <span class="sr-only">Område i kompetensmatrisen</span>
          <select v-model="linked" class="input">
            <option value="">Alla områden</option>
            <option value="ja">Kopplade till matrisen</option>
            <option value="nej">Inte kopplade ({{ unlinkedCount }})</option>
          </select>
        </label>
        <div class="search">
          <Icon name="search" :size="14" />
          <input v-model="q" class="input" type="search" placeholder="Sök…" aria-label="Sök kompetenser" />
        </div>
      </header>
      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th>Namn</th>
              <th>Kategori</th>
              <th>Område i kompetensmatrisen</th>
              <th>Andra stavningar</th>
              <th class="num">Personer</th>
              <th class="actions"><span class="sr-only">Åtgärder</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="s in shown" :key="s.id" @dblclick="openEdit(s)">
              <td class="strong">{{ s.name }}</td>
              <td>
                <span v-if="s.category">{{ s.category }}</span>
                <span v-else class="faint">–</span>
              </td>
              <td>
                <span v-if="s.nodes?.length" class="places">
                  <span v-for="n in s.nodes" :key="n.id">{{ placeText(n, withRoot) }}</span>
                </span>
                <button v-else class="link-btn small" type="button" :aria-label="`Koppla ${s.name} till ett område`" @click="openEdit(s)">
                  <Icon name="plus" :size="12" /> Koppla till område
                </button>
              </td>
              <td>
                <span v-if="s.aliases.length" class="muted">{{ s.aliases.join(', ') }}</span>
                <span v-else class="faint">–</span>
              </td>
              <td class="num">
                <RouterLink v-if="s.people" :to="{ path: '/utvecklare', query: { kompetens: s.name } }" :title="hiddenText(s) || 'Visa i Utvecklare'">{{ total(s) }}</RouterLink>
                <span v-else :title="hiddenText(s)" :class="{ faint: !total(s) }">{{ total(s) }}</span>
              </td>
              <td class="actions">
                <button class="btn ghost icon sm" :aria-label="`Ändra ${s.name}`" title="Ändra" @click="openEdit(s)"><Icon name="edit" :size="15" /></button>
                <button class="btn ghost icon sm" :aria-label="`Slå ihop ${s.name} med en annan`" title="Slå ihop med en annan" @click="openMerge(s)"><Icon name="merge" :size="15" /></button>
                <button class="btn ghost icon sm danger" :aria-label="`Ta bort ${s.name}`" title="Ta bort" @click="remove(s)"><Icon name="trash" :size="15" /></button>
              </td>
            </tr>
            <tr v-if="skills && !shown.length">
              <td colspan="6" class="muted empty-row">{{ list.length ? 'Inga träffar.' : 'Inga kompetenser ännu. De läggs till när någon skriver sina kompetenser på sin sida.' }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <Modal v-if="edit.open" variant="drawer" width="460px" title="Ändra kompetens" :subtitle="edit.skill.name" @close="edit.open = false">
      <form id="skill-form" class="stack" @submit.prevent="saveEdit">
        <label class="field">
          <span>Namn *</span>
          <input v-model="edit.name" class="input" required :maxlength="SKILL_MAX_LENGTH" autocomplete="off" />
          <small class="faint">Byter du namn ändras det för {{ peopleText(total(edit.skill)) }}.</small>
        </label>
        <label v-if="renamedKey" class="checkbox">
          <input v-model="edit.keepOld" type="checkbox" />
          Spara {{ edit.skill.name }} som en annan stavning
        </label>
        <label class="field">
          <span>Kategori</span>
          <input v-model="edit.category" class="input" list="skill-categories" maxlength="40" placeholder="Välj eller skriv en kategori" autocomplete="off" />
          <datalist id="skill-categories">
            <option v-for="c in categories" :key="c" :value="c" />
          </datalist>
        </label>
        <div class="field">
          <span id="node-label">Område i kompetensmatrisen</span>
          <div v-if="edit.nodeIds.length" class="tags">
            <span v-for="id in edit.nodeIds" :key="id" class="tag removable">
              {{ treeById.get(id) ? nodeLabel(treeById.get(id)) : (edit.skill.nodes ?? []).find((n) => n.id === id)?.title }}
              <button type="button" :aria-label="`Ta bort kopplingen till ${treeById.get(id)?.title ?? 'området'}`" @click="toggleNode(id)"><Icon name="x" :size="12" /></button>
            </span>
          </div>
          <template v-if="tree?.length">
            <input v-model="edit.nodeQ" class="input" type="search" placeholder="Sök område…" aria-labelledby="node-label" />
            <ul class="node-list" role="list" aria-labelledby="node-label">
              <li v-for="n in treeShown" :key="n.id" :style="{ paddingLeft: `${(edit.nodeQ ? 0 : n.depth) * 14 + 6}px` }">
                <label class="checkbox">
                  <input type="checkbox" :checked="edit.nodeIds.includes(n.id)" @change="toggleNode(n.id)" />
                  <span>{{ edit.nodeQ ? nodeLabel(n) : n.title }}</span>
                  <span v-if="n.isKey" class="key">Nyckelkompetens</span>
                </label>
              </li>
              <li v-if="!treeShown.length" class="faint small">Inget område matchar.</li>
            </ul>
          </template>
          <small v-else-if="tree" class="faint">Kompetensmatrisen har inga områden ännu.</small>
          <small class="faint">Samma koppling som Kopplade kompetenser på området. Den som väljer kompetenser ser området, och Bläddra bland alla grupperas efter matrisen.</small>
        </div>
        <div class="field">
          <span id="alias-label">Andra stavningar</span>
          <div class="alias-box">
            <span v-for="(a, i) in edit.aliases" :key="a" class="tag removable">
              {{ a }}
              <button type="button" :aria-label="`Ta bort stavningen ${a}`" @click="edit.aliases.splice(i, 1)"><Icon name="x" :size="12" /></button>
            </span>
            <input v-model="edit.alias" class="alias-input" aria-labelledby="alias-label" maxlength="200" placeholder="Skriv och tryck Enter" @keydown="onAliasKey" @blur="addAlias" />
          </div>
          <small class="faint">Den som skriver en annan stavning, t.ex. VueJS för Vue, får kompetensen. Stora och små bokstäver, mellanslag, punkter och bindestreck spelar ingen roll.</small>
        </div>
      </form>
      <template #footer>
        <button class="btn danger" type="button" @click="remove(edit.skill)">Ta bort</button>
        <span class="spacer" />
        <button class="btn" type="button" @click="edit.open = false">Avbryt</button>
        <button class="btn primary" type="submit" form="skill-form" :disabled="edit.busy">Spara</button>
      </template>
    </Modal>

    <Modal v-if="merge.open" :title="`Slå ihop ${merge.from.name}`" width="480px" @close="merge.open = false">
      <form id="merge-form" class="stack" @submit.prevent="doMerge()">
        <label class="field">
          <span>Med kompetensen</span>
          <select v-model="merge.intoId" class="input" required>
            <option :value="null" disabled>– Välj kompetens –</option>
            <option v-for="s in mergeTargets" :key="s.id" :value="s.id">{{ s.name }} ({{ total(s) }})</option>
          </select>
        </label>
        <p v-if="mergeInto" class="muted small">{{ mergeText(merge.from, mergeInto) }}</p>
      </form>
      <template #footer>
        <span class="spacer" />
        <button class="btn" type="button" @click="merge.open = false">Avbryt</button>
        <button class="btn primary" type="submit" form="merge-form" :disabled="merge.busy || !mergeInto"><Icon name="merge" :size="14" /> Slå ihop</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.places {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.node-list {
  list-style: none;
  margin: 0;
  padding: 4px 0;
  max-height: 260px;
  overflow-y: auto;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
}
.node-list li {
  padding-top: 2px;
  padding-bottom: 2px;
}
.node-list .key {
  margin-left: 6px;
  font-size: var(--fs-xs);
  font-weight: 600;
  padding: 0 6px;
  border-radius: var(--r-sm);
  background: var(--accent-soft);
  color: var(--accent);
}
h3 {
  display: flex;
  align-items: center;
  gap: 8px;
}
.card-head {
  flex-wrap: wrap;
}
.card-head > div:first-child {
  max-width: 640px;
}
.sel .input {
  width: auto;
  height: 30px;
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 200px;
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
.strong {
  font-weight: 600;
}
.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
}
.actions {
  white-space: nowrap;
  text-align: right;
}
.empty-row {
  text-align: center;
  padding: 24px;
}
.pairs {
  margin: 0;
  padding: 0 var(--sp-4) var(--sp-3);
  list-style: none;
}
.pairs li {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) 0;
  border-top: 1px solid var(--border);
}
.pairs li:first-child {
  border-top: 0;
}
.pairs li {
  flex-wrap: wrap;
}
.pair-actions {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.no-pairs {
  padding: var(--sp-3) var(--sp-4);
  margin: 0;
}
.dismissed {
  padding: var(--sp-2) var(--sp-4) var(--sp-3);
  border-top: 1px solid var(--border);
}
.pairs.inner {
  padding: var(--sp-2) 0 0;
}
.pair {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--sp-2);
  min-width: 0;
}
.tag.plain {
  background: var(--surface-2);
  color: var(--text);
}
.cnt {
  font-weight: 500;
  color: var(--text-muted);
  font-variant-numeric: tabular-nums;
}
.alias-box {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  min-height: 36px;
  padding: 4px 6px;
  background: var(--surface);
  border: 1px solid var(--border-strong);
  border-radius: var(--r-md);
}
.alias-box:focus-within {
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.alias-box .tag {
  height: 24px;
  font-weight: 500;
}
.alias-input {
  flex: 1 1 120px;
  min-width: 100px;
  height: 26px;
  border: 0;
  outline: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-weight: 400;
}
</style>
