<script setup>
// Kompetensväljaren (v1.16): de valda kompetenserna som taggar och ett fält som föreslår kompetenser ur hela
// katalogen medan man skriver, med antal personer och kategori. Skriver man en annan stavning av en kompetens som
// finns blir det den som finns. Flera kan klistras in med komma eller radbrytning. Under fältet: vanliga förslag och
// Bläddra bland alla, grupperade efter kompetensmatrisen eller på kategori (v1.25). Träffarna visar området i matrisen.
// I filtret i Utvecklare går det inte att lägga till nya (allowNew).
import { computed, ref, useId } from 'vue'
import { toast } from '../store.js'
import {
  MAX_SKILLS,
  SKILL_MAX_LENGTH,
  buildSkillIndex,
  cleanSkillName,
  findSkill,
  groupByMatrix,
  groupSkills,
  matrixRoots,
  peopleText,
  searchSkills,
  skillKey,
  skillPlaces,
  splitSkills,
} from '../utils/skills.js'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

const model = defineModel({ type: Array, default: () => [] })
const props = defineProps({
  catalog: { type: Array, default: () => [] },
  allowNew: { type: Boolean, default: true },
  max: { type: Number, default: MAX_SKILLS },
  // Förslag under fältet, t.ex. kompetenser som är vanliga i teamet: [namn] eller [{ name, count }].
  suggestions: { type: Array, default: () => [] },
  suggestionsLabel: { type: String, default: '' },
  browse: { type: Boolean, default: true },
  label: { type: String, default: 'Kompetens' },
  placeholder: { type: String, default: 'Skriv en kompetens, t.ex. Vue' },
  emptyText: { type: String, default: '' },
})

const id = useId()
const listId = `${id}-list`
const input = ref(null)
const text = ref('')
const open = ref(false)
const active = ref(0)
const browsing = ref(false)
const browseQ = ref('')

const index = computed(() => buildSkillIndex(props.catalog))
const chosen = computed(() => new Set(model.value.map(skillKey)))
const isChosen = (name) => chosen.value.has(skillKey(name))
const inCatalog = (name) => !!findSkill(index.value, name)

const typed = computed(() => cleanSkillName(text.value))
const match = computed(() => (typed.value ? findSkill(index.value, typed.value) : null))
// En annan stavning av en kompetens som finns sparas som den.
const savedAs = computed(() => (match.value && match.value.name !== typed.value && !isChosen(match.value.name) ? match.value.name : null))
const options = computed(() => {
  const hits = searchSkills(props.catalog, text.value, { exclude: model.value }).map((h) => ({ ...h, key: `s${h.skill.id}` }))
  if (props.allowNew && typed.value && !match.value && !isChosen(typed.value)) hits.push({ key: 'new', create: typed.value })
  return hits
})
const shown = computed(() => open.value && options.value.length > 0)
const noMatch = computed(() => !props.allowNew && typed.value && !options.value.length && !isChosen(typed.value))

const suggestionList = computed(() =>
  props.suggestions.map((s) => (typeof s === 'string' ? { name: s } : s)).filter((s) => !isChosen(s.name)),
)
const groups = computed(() => groupSkills(props.catalog, browseQ.value))
// Bläddra efter kompetensmatrisen när någon kompetens är kopplad till den (v1.25), annars på kategori.
const hasMatrix = computed(() => props.catalog.some((s) => s.nodes?.length))
const browseBy = ref('matris')
const byMatrix = computed(() => hasMatrix.value && browseBy.value === 'matris')
const matrix = computed(() => groupByMatrix(props.catalog, browseQ.value))
const withRoot = computed(() => matrixRoots(props.catalog).size > 1)
// Grenar med valda kompetenser är utfällda från start, de andra fälls ut med ett klick. Med en sökning visas alla.
const expanded = ref(new Map())
const groupHasChosen = (g) => g.rows.some((r) => r.skills.some((s) => isChosen(s.name)))
const isOpen = (g) => !!browseQ.value.trim() || (expanded.value.has(g.id) ? expanded.value.get(g.id) : groupHasChosen(g))
function toggleGroup(g) {
  expanded.value = new Map(expanded.value).set(g.id, !isOpen(g))
}
const noHits = computed(() => (byMatrix.value ? !matrix.value.groups.length && !matrix.value.outside.length : !groups.value.length))

/** Lägger till namnen, som katalogens namn när de finns. Returnerar false om något inte gick. */
function add(names) {
  const next = [...model.value]
  let ok = true
  for (const raw of names) {
    const name = findSkill(index.value, raw)?.name ?? raw
    if (next.some((x) => skillKey(x) === skillKey(name))) continue
    if (!props.allowNew && !inCatalog(name)) {
      ok = false
      continue
    }
    if (name.length > SKILL_MAX_LENGTH) {
      toast(`"${name}" är för lång (högst ${SKILL_MAX_LENGTH} tecken).`, { type: 'error' })
      ok = false
      continue
    }
    if (next.length >= props.max) {
      toast(`Högst ${props.max} kompetenser.`, { type: 'error' })
      ok = false
      break
    }
    next.push(name)
  }
  model.value = next
  return ok
}
function remove(name) {
  model.value = model.value.filter((x) => skillKey(x) !== skillKey(name))
}
function toggle(name) {
  if (isChosen(name)) remove(name)
  else add([name])
}

function choose(o) {
  add([o.create ?? o.skill.name])
  text.value = ''
  active.value = 0
  input.value?.focus()
}
/** Det som står i fältet läggs till, t.ex. när man sparar formuläret. */
function commit() {
  if (!typed.value) return
  if (add(splitSkills(text.value))) text.value = ''
}
defineExpose({ commit })

function onInput() {
  open.value = true
  active.value = 0
}
function onKey(e) {
  const n = options.value.length
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault()
    if (!open.value) return (open.value = true)
    if (!n) return
    active.value = e.key === 'ArrowDown' ? (active.value + 1) % n : (active.value - 1 + n) % n
    document.getElementById(`${id}-o${active.value}`)?.scrollIntoView({ block: 'nearest' })
  } else if (e.key === 'Enter') {
    if (!text.value.trim()) return
    e.preventDefault()
    if (shown.value && options.value[active.value]) choose(options.value[active.value])
    else commit()
  } else if (e.key === ',' || e.key === ';') {
    e.preventDefault()
    commit()
  } else if (e.key === 'Backspace' && !text.value && model.value.length) {
    model.value = model.value.slice(0, -1)
  } else if (e.key === 'Escape' && shown.value) {
    // Stänger bara listan, inte dialogen runt fältet.
    e.preventDefault()
    e.stopPropagation()
    open.value = false
  }
}
// Flera kompetenser på en gång, t.ex. inklistrade från ett CV.
function onPaste(e) {
  const pasted = e.clipboardData?.getData('text') ?? ''
  if (!/[,;\n]/.test(pasted)) return
  e.preventDefault()
  add(splitSkills(text.value + pasted))
  text.value = ''
}
const meta = (s) => [peopleText(s.people), skillPlaces(s, withRoot.value) || s.category].filter(Boolean).join(' · ')
</script>

<template>
  <div class="sp">
    <div class="sp-box" @click.self="input?.focus()">
      <span v-for="s in model" :key="s" class="tag removable" :class="{ new: allowNew && catalog.length && !inCatalog(s) }">
        {{ s }}<span v-if="allowNew && catalog.length && !inCatalog(s)" class="sp-new">ny</span>
        <button type="button" :aria-label="`Ta bort ${s}`" @click="remove(s)"><Icon name="x" :size="12" /></button>
      </span>
      <span class="sp-field">
        <input
          :id="`${id}-input`"
          ref="input"
          v-model="text"
          class="sp-input"
          role="combobox"
          autocomplete="off"
          aria-autocomplete="list"
          :aria-label="label"
          :aria-expanded="shown"
          :aria-controls="listId"
          :aria-activedescendant="shown ? `${id}-o${active}` : undefined"
          :aria-describedby="savedAs || noMatch ? `${id}-hint` : undefined"
          :placeholder="model.length ? '' : placeholder"
          maxlength="200"
          @input="onInput"
          @focus="open = true"
          @keydown="onKey"
          @paste="onPaste"
          @blur="open = false"
        />
        <ul v-show="shown" :id="listId" class="sp-list" role="listbox" :aria-label="`Förslag: ${label}`">
          <li
            v-for="(o, i) in options"
            :id="`${id}-o${i}`"
            :key="o.key"
            role="option"
            class="sp-opt"
            :class="{ active: i === active, create: o.create }"
            :aria-selected="i === active"
            @mousedown.prevent="choose(o)"
            @mousemove="active = i"
          >
            <template v-if="o.create">
              <Icon name="plus" :size="13" />
              <span>Lägg till <strong>"{{ o.create }}"</strong> som ny kompetens</span>
            </template>
            <template v-else>
              <span class="sp-name">{{ o.skill.name }}<span v-if="o.via" class="faint"> ({{ o.via }})</span></span>
              <span class="muted xs">{{ meta(o.skill) }}</span>
            </template>
          </li>
        </ul>
      </span>
    </div>
    <small v-if="savedAs" :id="`${id}-hint`" class="sp-hint muted"><Icon name="check" :size="12" /> Sparas som <strong>{{ savedAs }}</strong></small>
    <small v-else-if="noMatch" :id="`${id}-hint`" class="sp-hint faint">Ingen kompetens heter så.</small>
    <small v-else-if="!model.length && emptyText" class="sp-hint faint">{{ emptyText }}</small>

    <div v-if="suggestionList.length" class="stack tight">
      <span class="muted small">{{ suggestionsLabel }}</span>
      <div class="tags">
        <button v-for="s in suggestionList" :key="s.name" type="button" class="tag suggest" @click="add([s.name])">
          <Icon name="plus" :size="12" /> {{ s.name }}<span v-if="s.count" class="sp-count">{{ s.count }}</span>
        </button>
      </div>
    </div>

    <div v-if="browse && catalog.length" class="sp-browse">
      <button type="button" class="link-btn small" :aria-expanded="browsing" :aria-controls="`${id}-all`" @click="browsing = !browsing">
        <Icon :name="browsing ? 'chevron-up' : 'chevron-down'" :size="13" /> {{ browsing ? 'Dölj alla kompetenser' : `Bläddra bland alla (${catalog.length})` }}
      </button>
      <Expander :id="`${id}-all`" :open="browsing">
        <div class="sp-all">
          <label class="sp-search">
            <Icon name="search" :size="13" />
            <span class="sr-only">Sök bland alla kompetenser</span>
            <input v-model="browseQ" class="input" type="search" placeholder="Sök bland alla…" />
          </label>
          <div v-if="hasMatrix" class="sp-mode" role="group" aria-label="Gruppera">
            <button type="button" class="btn sm" :class="{ primary: browseBy === 'matris' }" :aria-pressed="browseBy === 'matris'" @click="browseBy = 'matris'">
              Kompetensmatrisen
            </button>
            <button type="button" class="btn sm" :class="{ primary: browseBy === 'kategori' }" :aria-pressed="browseBy === 'kategori'" @click="browseBy = 'kategori'">
              Kategori
            </button>
          </div>
          <template v-if="byMatrix">
            <section v-for="g in matrix.groups" :key="g.id" class="sp-tree">
              <button type="button" class="sp-branch" :aria-expanded="isOpen(g)" @click="toggleGroup(g)">
                <Icon :name="isOpen(g) ? 'chevron-down' : 'chevron-right'" :size="13" />
                <span>{{ g.title }}</span>
                <span v-if="g.isKey" class="sp-key">Nyckelkompetens</span>
                <span v-if="!isOpen(g)" class="faint xs">{{ g.rows.reduce((n, r) => n + r.skills.length, 0) }}</span>
              </button>
              <div v-if="isOpen(g)" class="sp-rows">
                <div v-for="r in g.rows" :key="r.id" class="sp-row">
                  <span v-if="r.title" class="sp-area muted xs">{{ r.title }}</span>
                  <div class="tags">
                    <button
                      v-for="s in r.skills"
                      :key="s.id"
                      type="button"
                      class="tag sp-pick"
                      :class="{ on: isChosen(s.name) }"
                      :aria-pressed="isChosen(s.name)"
                      :title="s.aliases?.length ? `Även ${s.aliases.join(', ')}` : undefined"
                      @click="toggle(s.name)"
                    >
                      <Icon v-if="isChosen(s.name)" name="check" :size="12" />{{ s.name }}<span class="sp-count">{{ s.people }}</span>
                    </button>
                  </div>
                </div>
              </div>
            </section>
            <template v-if="matrix.outside.length">
              <h4 class="sp-outside faint xs">Utanför kompetensmatrisen</h4>
              <section v-for="g in matrix.outside" :key="g.category" class="sp-group">
                <h4 class="faint xs">{{ g.category }}</h4>
                <div class="tags">
                  <button
                    v-for="s in g.skills"
                    :key="s.id"
                    type="button"
                    class="tag sp-pick"
                    :class="{ on: isChosen(s.name) }"
                    :aria-pressed="isChosen(s.name)"
                    :title="s.aliases?.length ? `Även ${s.aliases.join(', ')}` : undefined"
                    @click="toggle(s.name)"
                  >
                    <Icon v-if="isChosen(s.name)" name="check" :size="12" />{{ s.name }}<span class="sp-count">{{ s.people }}</span>
                  </button>
                </div>
              </section>
            </template>
          </template>
          <template v-else>
            <section v-for="g in groups" :key="g.category" class="sp-group">
              <h4 class="faint xs">{{ g.category }}</h4>
              <div class="tags">
                <button
                  v-for="s in g.skills"
                  :key="s.id"
                  type="button"
                  class="tag sp-pick"
                  :class="{ on: isChosen(s.name) }"
                  :aria-pressed="isChosen(s.name)"
                  :title="s.aliases?.length ? `Även ${s.aliases.join(', ')}` : undefined"
                  @click="toggle(s.name)"
                >
                  <Icon v-if="isChosen(s.name)" name="check" :size="12" />{{ s.name }}<span class="sp-count">{{ s.people }}</span>
                </button>
              </div>
            </section>
          </template>
          <p v-if="noHits" class="faint small">Ingen kompetens matchar.</p>
        </div>
      </Expander>
    </div>
  </div>
</template>

<style scoped>
.sp {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  min-width: 0;
}
/* Taggarna och fältet i en ruta som ser ut som ett inmatningsfält. */
.sp-box {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  min-height: 36px;
  padding: 4px 6px;
  background: var(--surface);
  border: 1px solid var(--border-strong);
  border-radius: var(--r-md);
  cursor: text;
}
.sp-box:focus-within {
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.sp-box .tag {
  height: 24px;
}
.tag.new {
  background: var(--surface-2);
  color: var(--text);
  border-style: dashed;
  border-color: var(--border-strong);
}
.sp-new {
  font-size: var(--fs-xs);
  font-weight: 500;
  color: var(--text-muted);
}
.sp-field {
  position: relative;
  flex: 1 1 140px;
  min-width: 120px;
}
.sp-input {
  width: 100%;
  height: 26px;
  border: 0;
  outline: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
}
.sp-list {
  position: absolute;
  z-index: 30;
  top: calc(100% + 8px);
  left: -6px;
  min-width: 260px;
  width: max-content;
  max-width: min(420px, 90vw);
  max-height: 280px;
  overflow-y: auto;
  margin: 0;
  padding: 4px;
  list-style: none;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-3);
}
.sp-opt {
  display: flex;
  flex-direction: column;
  gap: 1px;
  padding: 6px 8px;
  border-radius: var(--r-sm);
  cursor: pointer;
}
.sp-opt.create {
  flex-direction: row;
  align-items: center;
  gap: 6px;
  color: var(--accent);
  border-top: 1px solid var(--border);
  border-radius: 0 0 var(--r-sm) var(--r-sm);
}
.sp-opt.create:first-child {
  border-top: 0;
}
.sp-opt.active {
  background: var(--accent-soft);
}
.sp-name {
  color: var(--text);
  font-weight: 500;
}
.sp-hint {
  display: flex;
  align-items: center;
  gap: 4px;
  font-size: var(--fs-sm);
}
.sp-count {
  margin-left: 4px;
  font-weight: 500;
  font-variant-numeric: tabular-nums;
  opacity: 0.7;
}
.sp-browse {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.link-btn {
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  color: var(--accent);
  cursor: pointer;
}
.link-btn:hover {
  text-decoration: underline;
}
.sp-all {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-3);
  background: var(--surface-2);
  border-radius: var(--r-md);
}
.sp-search {
  position: relative;
  display: flex;
  align-items: center;
  max-width: 260px;
}
.sp-search > .icon {
  position: absolute;
  left: 9px;
  color: var(--text-faint);
  pointer-events: none;
}
.sp-search .input {
  padding-left: 28px;
  height: 30px;
}
.sp-mode {
  display: flex;
  gap: 4px;
}
.sp-tree {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.sp-branch {
  display: flex;
  align-items: center;
  gap: 6px;
  align-self: flex-start;
  min-height: 28px;
  padding: 0;
  border: 0;
  background: none;
  font: inherit;
  font-weight: 600;
  color: var(--text);
  cursor: pointer;
  text-align: left;
}
.sp-key {
  font-size: var(--fs-xs);
  font-weight: 600;
  padding: 1px 6px;
  border-radius: var(--r-sm);
  background: var(--accent-soft);
  color: var(--accent);
}
.sp-rows {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding-left: 19px;
}
.sp-row {
  display: flex;
  align-items: baseline;
  gap: var(--sp-2);
  flex-wrap: wrap;
}
.sp-area {
  flex: 0 0 120px;
}
.sp-outside {
  margin: var(--sp-2) 0 0;
  padding-top: var(--sp-3);
  border-top: 1px solid var(--border);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.sp-group h4 {
  margin: 0 0 6px;
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
button.sp-pick {
  height: 24px;
  background: var(--surface);
  border: 1px solid var(--border);
  color: var(--text);
  cursor: pointer;
  font: inherit;
  font-size: var(--fs-sm);
  font-weight: 500;
}
button.sp-pick:hover {
  border-color: var(--accent);
}
button.sp-pick.on {
  background: var(--accent-soft);
  border-color: var(--accent);
  color: var(--accent);
  font-weight: 600;
}
</style>
