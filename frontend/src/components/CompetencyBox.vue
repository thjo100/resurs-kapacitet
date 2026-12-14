<script setup>
// En ruta i kompetensmatrisen: prioritet, namn, kursetiketter och (för den som får ändra) knappar.
import { computed, inject } from 'vue'
import Icon from './Icon.vue'
import { activeCourses, courseStatus, formatWhen, priorityInfo, shortWhen } from '../utils/competency.js'

const props = defineProps({
  node: { type: Object, required: true },
  depth: { type: Number, default: 0 },
  // Läge: karta (organisationskarta) eller lista.
  layout: { type: String, default: 'chart' },
})
const cm = inject('competency')

const own = computed(() => activeCourses(cm.courses.value, [props.node.id], cm.now.value))
const hidden = computed(() =>
  cm.isOpen(props.node, props.depth)
    ? []
    : activeCourses(cm.courses.value, cm.subtreeIds(props.node.id), cm.now.value),
)
const live = computed(() => own.value.some((c) => courseStatus(c, cm.now.value) === 'live'))
const prio = computed(() => priorityInfo(props.node.priority))
const siblings = computed(() => cm.index.value.kidsOf(props.node.parentId))
const pos = computed(() => siblings.value.indexOf(props.node))
const horizontal = computed(() => props.layout === 'chart' && props.depth === 1)
const hasInfo = computed(() => props.node.descriptionHtml || props.node.links?.length || props.node.skillIds?.length)
const match = computed(() => cm.matches.value.includes(props.node.id))
// Linserna (v1.21): täckning för områden med kopplade kompetenser, nivåer för nyckelkompetenser.
const covered = computed(() =>
  cm.lens.value === 'tackning' && props.node.skillIds?.length ? (cm.coverage.value.get(props.node.id) ?? 0) : null,
)
const thin = computed(() => covered.value != null && covered.value <= 1 && ['Hog', 'Medel'].includes(props.node.priority))
const level = computed(() => (cm.lens.value === 'nivaer' ? cm.levelsBy.value.get(props.node.id) : null))
const levelMax = computed(() => Math.max(1, ...(level.value?.counts ?? [])))
const courseTitle = (list) => list.map((c) => `${c.title} (${formatWhen(c, cm.now.value)})`).join('\n')

function onDragStart(e) {
  if (!cm.canEdit.value || props.depth === 0) return
  e.dataTransfer.setData('text/x-competency-node', String(props.node.id))
  e.dataTransfer.effectAllowed = 'move'
  cm.dragging.value = props.node.id
}
function onDragOver(e) {
  if (cm.dragging.value == null || !cm.canDrop(cm.dragging.value, props.node.id)) return
  e.preventDefault()
  e.dataTransfer.dropEffect = 'move'
  cm.dropTarget.value = props.node.id
}
function onDrop(e) {
  e.preventDefault()
  const id = Number(e.dataTransfer.getData('text/x-competency-node'))
  cm.dropTarget.value = null
  if (id && cm.canDrop(id, props.node.id)) cm.moveInto(id, props.node.id)
}
</script>

<template>
  <div
    class="box"
    :class="[
      `d${Math.min(depth, 2)}`,
      layout,
      {
        match,
        'has-course': own.length && !live,
        'has-live': live,
        key: node.isKeyCompetency,
        selected: cm.selectedId.value === node.id,
        'drop-target': cm.dropTarget.value === node.id,
      },
    ]"
    :data-id="node.id"
    :draggable="cm.canEdit.value && depth > 0"
    @dragstart="onDragStart"
    @dragend="cm.dragging.value = null; cm.dropTarget.value = null"
    @dragover="onDragOver"
    @dragleave="cm.dropTarget.value === node.id && (cm.dropTarget.value = null)"
    @drop="onDrop"
  >
    <span v-if="prio" class="prio" :class="`p-${node.priority}`" :title="`Prioritet ${prio.label}, förväntad nivå ${prio.expected}`">
      {{ prio.label }}
    </span>
    <button type="button" class="title" :class="{ 'has-info': hasInfo }" :title="'Visa ' + node.title" @click="cm.select(node.id)">
      {{ node.title }}
    </button>
    <span v-if="node.isKeyCompetency" class="keymark" :title="`Nyckelkompetens: ${node.competencyType || ''}`">
      <Icon name="key" :size="12" /><span class="sr-only">Nyckelkompetens</span>
    </span>
    <button
      v-if="covered != null"
      type="button"
      class="lens-chip"
      :class="{ thin }"
      :title="`${covered} ${covered === 1 ? 'person har' : 'personer har'} någon av de kopplade kompetenserna${thin ? ' – få för prioriteten' : ''}. Klicka för att se vilka.`"
      @click="cm.openCoverage(node)"
    >
      <Icon name="users" :size="11" /> {{ covered }}
    </button>
    <button
      v-if="level"
      type="button"
      class="lens-chip levels"
      :title="`Nivåer i planerna: ${cm.levelsText(level)}`"
      @click="cm.select(node.id)"
    >
      <span v-if="level.counts" class="bars" aria-hidden="true">
        <span v-for="(c, l) in level.counts" :key="l" :style="{ height: `${Math.round((c / levelMax) * 100)}%` }" />
      </span>
      <span v-else class="xs">{{ level.answers ? `<${cm.levels.value?.minAnswers ?? 3}` : '–' }}</span>
      <span v-if="level.raise" class="xs">↑{{ level.raise }}</span>
      <span class="sr-only">{{ cm.levelsText(level) }}</span>
    </button>
    <button
      v-if="own.length"
      type="button"
      class="course-badge"
      :class="{ live }"
      :title="courseTitle(own) + '\nKlicka för att se kursen'"
      @click="cm.showCourses(own)"
    >
      <span v-if="live" class="dot" /><Icon v-else name="calendar" :size="11" />
      {{ shortWhen(own[0], cm.now.value) }}{{ own.length > 1 ? ` +${own.length - 1}` : '' }}
    </button>
    <button
      v-if="hidden.length"
      type="button"
      class="course-badge sub"
      :title="`${hidden.length} ${hidden.length === 1 ? 'kurs' : 'kurser'} i underområden – klicka för att se`"
      @click="cm.showCourses(hidden)"
    >
      {{ hidden.length === 1 ? shortWhen(hidden[0], cm.now.value) : `${hidden.length} kurser` }} ↓
    </button>
    <span v-if="cm.canEdit.value" class="actions">
      <button type="button" :title="`Lägg till underområde i ${node.title}`" @click="cm.startAdding(node)"><Icon name="plus" :size="13" /></button>
      <button type="button" :title="`Redigera ${node.title}`" @click="cm.edit(node)"><Icon name="edit" :size="13" /></button>
      <template v-if="depth > 0">
        <button v-if="pos > 0" type="button" :title="horizontal ? 'Flytta vänster' : 'Flytta upp'" @click="cm.move(node, node.parentId, pos - 1)">
          <Icon :name="horizontal ? 'arrow-left' : 'arrow-up'" :size="13" />
        </button>
        <button
          v-if="pos < siblings.length - 1"
          type="button"
          :title="horizontal ? 'Flytta höger' : 'Flytta ned'"
          @click="cm.move(node, node.parentId, pos + 1)"
        >
          <Icon :name="horizontal ? 'arrow-right' : 'arrow-down'" :size="13" />
        </button>
      </template>
      <button type="button" :title="depth === 0 ? 'Ta bort hela trädet' : `Ta bort ${node.title}`" @click="cm.remove(node)">
        <Icon name="trash" :size="13" />
      </button>
    </span>
  </div>
</template>

<style scoped>
.lens-chip {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  height: 20px;
  padding: 0 6px;
  border-radius: var(--r-full);
  border: 1px solid var(--border-strong);
  background: var(--surface-2);
  color: var(--text-muted);
  font-size: var(--fs-xs);
  font-weight: 600;
  cursor: pointer;
}
.lens-chip.thin {
  border-color: var(--danger);
  background: var(--danger-soft);
  color: var(--danger);
}
.lens-chip .bars {
  display: inline-flex;
  align-items: flex-end;
  gap: 1px;
  height: 12px;
}
.lens-chip .bars span {
  width: 3px;
  min-height: 1px;
  background: var(--accent);
  border-radius: 1px;
}
.box {
  position: relative;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 30px;
  width: max-content;
  max-width: 320px;
  padding: 3px 10px;
  background: var(--surface);
  border: 1.5px solid var(--border-strong);
  border-radius: var(--r-md);
  box-shadow: var(--sh-1);
  transition:
    background var(--dur-1) var(--ease-out),
    box-shadow var(--dur-2) var(--ease-out);
}
.box:hover {
  background: var(--surface-2);
}
.box.d0 {
  font-size: var(--fs-lg);
  font-weight: 650;
  padding: 8px 22px;
  border-width: 2px;
  background: var(--accent-soft);
}
.box.d1 {
  font-weight: 600;
  padding: 5px 14px;
  border-radius: var(--r-lg);
}
.box.list {
  max-width: none;
  box-shadow: none;
}
.box.match {
  background: var(--mark-bg);
}
.box.selected {
  outline: 2px solid var(--accent);
  outline-offset: 1px;
}
.box.has-course {
  border-color: var(--accent);
}
.box.has-live {
  border-color: var(--success);
}
.box.drop-target {
  outline: 2px dashed var(--accent);
  outline-offset: 2px;
}
.box[draggable='true'] {
  cursor: grab;
}
.title {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  color: var(--text);
  cursor: pointer;
  text-align: left;
  overflow-wrap: anywhere;
}
.title.has-info {
  text-decoration: underline;
  text-decoration-color: var(--border-strong);
  text-underline-offset: 3px;
}
.title:focus-visible {
  outline: 2px solid var(--focus);
  border-radius: var(--r-sm);
}
/* Prioriteten visas med text och en skala i accentfärgen, inte rött och grönt (se planen). */
.prio {
  flex: none;
  padding: 0 6px;
  border-radius: var(--r-sm);
  font-size: var(--fs-xs);
  font-weight: 700;
  line-height: 18px;
  border: 1px solid var(--accent);
}
.prio.p-Hog {
  background: var(--accent);
  color: var(--on-accent);
}
.prio.p-Medel {
  background: var(--accent-soft);
  color: var(--accent);
}
.prio.p-Lag {
  background: var(--surface);
  color: var(--accent);
}
.prio.p-Ingen {
  background: var(--surface-2);
  color: var(--text-muted);
  border-color: var(--border);
}
.keymark {
  display: inline-flex;
  color: var(--accent);
}
.course-badge {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border-radius: var(--r-full);
  border: 1px solid var(--accent);
  background: var(--accent-soft);
  color: var(--accent);
  padding: 0 8px;
  font: inherit;
  font-size: var(--fs-xs);
  font-weight: 600;
  line-height: 20px;
  white-space: nowrap;
  cursor: pointer;
}
.course-badge.live {
  border-color: var(--success);
  color: var(--success);
  background: var(--surface);
}
.course-badge.sub {
  font-weight: 500;
  border-style: dashed;
}
.dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--success);
  animation: pulse 1.4s infinite;
}
@keyframes pulse {
  0% {
    box-shadow: 0 0 0 0 var(--success);
  }
  70%,
  100% {
    box-shadow: 0 0 0 6px transparent;
  }
}
@media (prefers-reduced-motion: reduce) {
  .dot {
    animation: none;
  }
}
.actions {
  display: none;
  gap: 1px;
  margin-left: 2px;
}
.box:hover .actions,
.box:focus-within .actions {
  display: inline-flex;
}
@media (hover: none) {
  .actions {
    display: inline-flex;
  }
}
.actions button {
  display: inline-grid;
  place-items: center;
  width: 22px;
  height: 22px;
  border: 0;
  border-radius: var(--r-sm);
  background: none;
  color: var(--text-muted);
  cursor: pointer;
}
.actions button:hover {
  background: var(--surface-3);
  color: var(--text);
}
</style>
