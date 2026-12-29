<script setup>
import { computed } from 'vue'
import { store, index, assignmentAllocatedTotal, canEdit } from '../store.js'
import { fmt, STATUS } from '../utils/format.js'
import { needsText, orderedNeeds } from '../utils/match.js'
import Icon from './Icon.vue'

const props = defineProps({
  assignment: { type: Object, required: true },
  rank: { type: Number, default: null },
  showStatus: { type: Boolean, default: false },
  draggable: { type: Boolean, default: true },
})
const emit = defineEmits(['assign', 'edit'])

const obj = computed(() => (props.assignment.objectId ? index.value?.objects.get(props.assignment.objectId) : null))
// Kopplade applikationer (v1.8), högst två chip och sedan +N.
const apps = computed(() => {
  const ids = props.assignment.applicationIds ?? []
  if (!ids.length) return []
  const byId = new Map((store.planning?.applications ?? []).map((a) => [a.id, a]))
  return ids.map((id) => byId.get(id)).filter(Boolean).sort((a, b) => a.name.localeCompare(b.name, 'sv'))
})
// Kompetensbehov (v1.37): antal Måste och Bra att ha, med namnen när man håller över.
const needs = computed(() => orderedNeeds(props.assignment.skills))
const needsTitle = computed(() => needs.value.map((n) => `${n.name}${n.required ? ' (Måste)' : ''}`).join(', '))
const allocated = computed(() => assignmentAllocatedTotal(props.assignment))
const remaining = computed(() => props.assignment.estimatedHours - allocated.value)
const progress = computed(() =>
  props.assignment.estimatedHours ? Math.min(100, (allocated.value / props.assignment.estimatedHours) * 100) : 0,
)
const state = computed(() => (remaining.value < 0 ? 'over' : remaining.value === 0 ? 'done' : ''))
const kvarClass = computed(() => (remaining.value < 0 ? 'neg' : remaining.value === 0 ? 'zero' : 'pos'))
</script>

<template>
  <article class="bl-card" :data-id="assignment.id" :aria-label="`${assignment.name}, ${fmt(remaining)} timmar kvar att fördela`">
    <button
      v-if="canEdit && draggable"
      class="grip"
      type="button"
      :aria-label="`Dra ${assignment.name}`"
      title="Dra för att prioritera eller släpp på en resurs"
    >
      <Icon name="grip" :size="16" />
    </button>
    <div class="body">
      <div class="top">
        <span v-if="rank" class="rank num">{{ rank }}</span>
        <RouterLink class="name" :to="`/uppdrag/${assignment.id}`" :title="assignment.description || `Visa ${assignment.name}`">
          {{ assignment.name }}
        </RouterLink>
        <button v-if="canEdit" class="btn ghost icon sm edit no-drag" type="button" :aria-label="`Redigera ${assignment.name}`" title="Redigera" @click="emit('edit', assignment)">
          <Icon name="edit" :size="14" />
        </button>
      </div>
      <div class="meta">
        <span v-if="obj" class="chip dot" :style="{ '--chip-color': obj.color }">{{ obj.name }}</span>
        <span v-for="a in apps.slice(0, 2)" :key="a.id" class="chip app" title="Kopplad applikation"><Icon name="layers" :size="11" />{{ a.name }}</span>
        <span v-if="apps.length > 2" class="chip app" :title="apps.slice(2).map((a) => a.name).join(', ')">+{{ apps.length - 2 }}</span>
        <span v-if="assignment.upgradeFrom" class="chip upg" :title="`Uppgraderingsuppdrag: uppgraderar bort ${assignment.upgradeFrom}`">
          <Icon name="refresh" :size="11" />{{ assignment.upgradeFrom }}
        </span>
        <span v-if="needs.length" class="chip need" :title="`Kompetensbehov: ${needsTitle}`"><Icon name="target" :size="11" />{{ needsText(needs) }}</span>
        <span v-if="showStatus" class="badge" :class="`st-${assignment.status}`">{{ STATUS[assignment.status] }}</span>
        <span class="spacer" />
        <span class="chip kvar" :class="kvarClass" :title="`Estimat ${fmt(assignment.estimatedHours)} h, fördelat ${fmt(allocated)} h`">
          <template v-if="remaining > 0">{{ fmt(remaining) }} h kvar</template>
          <template v-else-if="remaining === 0">✓ fördelat</template>
          <template v-else>{{ fmt(-remaining) }} h över</template>
        </span>
      </div>
      <div class="progress thin" :class="state" :title="`${fmt(allocated)} av ${fmt(assignment.estimatedHours)} h`">
        <div class="fill" :style="{ width: progress + '%' }" />
      </div>
    </div>
    <button v-if="canEdit" class="btn sm assign no-drag" type="button" @click="emit('assign', assignment)">
      Tilldela
    </button>
  </article>
</template>

<style scoped>
.bl-card {
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 8px 8px 8px 4px;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-1);
  transition:
    border-color var(--dur-1),
    box-shadow var(--dur-1);
}
.bl-card:hover {
  border-color: var(--border-strong);
}
.grip {
  flex: none;
  display: grid;
  place-items: center;
  width: 24px;
  height: 36px;
  border: 0;
  background: transparent;
  color: var(--text-faint);
  border-radius: var(--r-sm);
  cursor: grab;
  touch-action: none;
}
.grip:hover {
  color: var(--text);
  background: var(--surface-2);
}
@media (pointer: coarse) {
  .grip {
    width: 36px;
    height: 44px;
  }
}
.body {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 5px;
  padding-left: 2px;
}
.top {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.rank {
  flex: none;
  min-width: 20px;
  height: 20px;
  padding: 0 5px;
  border-radius: var(--r-sm);
  background: var(--surface-2);
  color: var(--text-muted);
  font-size: var(--fs-xs);
  font-weight: 700;
  display: grid;
  place-items: center;
}
.name {
  font-weight: 600;
  color: var(--text);
  text-decoration: none;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  min-width: 0;
}
/* Långa namn kortas med …. När man pekar på kortet bryts namnet i stället, så att hela namnet syns
   utan att ta över verktygstipset (som visar beskrivningen). */
.bl-card:hover .name,
.name:focus-visible {
  white-space: normal;
  overflow-wrap: anywhere;
}
.name:hover,
.name:focus-visible {
  color: var(--accent);
  text-decoration: underline;
}
/* Pennan syns när man pekar på kortet (alltid på pekskärm). */
.edit {
  flex: none;
  width: 24px;
  height: 24px;
  margin-left: auto;
  color: var(--text-muted);
  opacity: 0;
}
.bl-card:hover .edit,
.edit:focus-visible {
  opacity: 1;
}
@media (hover: none) {
  .edit {
    opacity: 1;
  }
}
.meta {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 4px 6px;
  min-width: 0;
}
.meta .chip:first-child {
  overflow: hidden;
  text-overflow: ellipsis;
  max-width: 55%;
}
.assign {
  flex: none;
}
.chip.app,
.chip.upg {
  max-width: 160px;
  overflow: hidden;
  text-overflow: ellipsis;
}
.chip.app :deep(svg),
.chip.upg :deep(svg) {
  flex: none;
}
.chip.upg {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
</style>
