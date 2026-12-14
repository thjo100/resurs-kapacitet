<script setup>
// En sökträff: ikon eller bild, namn med markerat sökord, undertext och var träffen fanns.
import { computed } from 'vue'
import { highlight, TYPE_LABELS } from '../utils/search.js'
import { initials } from '../utils/calc.js'
import PersonPhoto from './PersonPhoto.vue'
import TimeCode from './TimeCode.vue'
import { parseCodeText } from '../utils/timecode.js'
import Icon from './Icon.vue'
import SubstituteBadge from './SubstituteBadge.vue'

const props = defineProps({
  hit: { type: Object, required: true },
  q: { type: String, default: '' },
  active: { type: Boolean, default: false },
  compact: { type: Boolean, default: false },
  showType: { type: Boolean, default: false },
  // I toppmenyns lista sköter listan själv klick och tangenter – då är träffen ingen egen länk.
  link: { type: Boolean, default: true },
})
const title = computed(() => highlight(props.hit.title, props.q))
const snippet = computed(() => (props.hit.snippet ? highlight(props.hit.snippet, props.q) : null))
const icon = { uppdrag: 'briefcase', objekt: 'folder', applikation: 'layers', kompetens: 'tag', fokus: 'target', omrade: 'tree', kurs: 'calendar' }
// Tidkoden i träffen ("71420 3120 0418" eller "71420 3120") kan kopieras direkt, fält för fält.
const code = computed(() => parseCodeText(props.hit.timeCode))
</script>

<template>
  <component :is="link ? 'RouterLink' : 'div'" :to="link ? hit.href : undefined" class="hit" :class="{ active, compact }">
    <PersonPhoto v-if="hit.type === 'person'" :id="hit.id" :name="hit.title" :version="hit.photoVersion" :size="compact ? 30 : 34" />
    <span v-else-if="hit.type === 'team'" class="hit-ico team" :style="{ '--c': hit.color }">{{ initials(hit.title) }}</span>
    <span v-else class="hit-ico" :class="hit.type">
      <span v-if="hit.color" class="hit-dot" :style="{ background: hit.color }" />
      <Icon :name="icon[hit.type] ?? 'search'" :size="16" />
    </span>
    <span class="hit-main">
      <span class="hit-title">
        <template v-for="(p, i) in title" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
        <SubstituteBadge v-if="hit.type === 'person'" :name="hit.title" :compact="compact" />
        <span v-if="showType" class="faint xs hit-type">{{ TYPE_LABELS[hit.type] }}</span>
      </span>
      <span v-if="hit.sub" class="muted small ellipsis">{{ hit.sub }}</span>
      <span v-if="snippet" class="faint small ellipsis">
        Träff i {{ hit.field }}: <template v-for="(p, i) in snippet" :key="i"><mark v-if="p.mark">{{ p.text }}</mark><template v-else>{{ p.text }}</template></template>
      </span>
    </span>
    <TimeCode v-if="code && !compact" :code="code" class="hit-code" />
    <span v-if="hit.badge" class="badge" :class="hit.badgeKind === 'chip' ? 'neutral' : hit.badgeKind">{{ hit.badge }}</span>
    <Icon v-if="!compact" name="chevron-right" :size="16" class="hit-go" />
  </component>
</template>

<style scoped>
.hit {
  display: flex;
  align-items: center;
  gap: 12px;
  min-width: 0;
  padding: 10px var(--sp-4);
  border-bottom: 1px solid var(--border);
  color: var(--text);
  text-decoration: none;
  transition: background var(--dur-1);
}
.hit.compact {
  padding: 8px 12px;
  border-bottom: 0;
  border-radius: var(--r-md);
}
.hit.compact {
  cursor: pointer;
}
.hit-code {
  flex: none;
}
@media (max-width: 767px) {
  .hit-code {
    display: none;
  }
}
.hit:hover,
.hit.active {
  background: var(--surface-2);
}
.hit.active {
  box-shadow: inset 3px 0 0 var(--accent);
}
.hit-ico {
  position: relative;
  flex: none;
  width: 34px;
  height: 34px;
  display: grid;
  place-items: center;
  border-radius: var(--r-md);
  background: var(--surface-2);
  color: var(--text-muted);
  font-weight: 700;
  font-size: var(--fs-sm);
}
.compact .hit-ico {
  width: 30px;
  height: 30px;
}
.hit-ico.team {
  background: var(--c, var(--team-default));
  color: var(--on-color);
}
.hit-ico.uppdrag {
  background: var(--surface-3);
  color: var(--text);
}
.hit-ico.objekt {
  border: 1px solid var(--border);
}
.hit-ico.applikation {
  background: var(--accent-soft);
  color: var(--accent);
}
.hit-ico.kompetens {
  border: 1px dashed var(--border-strong);
  color: var(--accent);
}
.hit-ico.fokus {
  background: var(--accent-soft);
  color: var(--accent);
  border-radius: 50%;
}
.hit-dot {
  position: absolute;
  right: -2px;
  bottom: -2px;
  width: 10px;
  height: 10px;
  border-radius: 50%;
  border: 2px solid var(--surface);
}
.hit-main {
  display: flex;
  flex-direction: column;
  gap: 1px;
  min-width: 0;
  flex: 1;
}
.hit-title {
  font-weight: 600;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.hit-type {
  margin-left: 6px;
  font-weight: 500;
}
.badge.neutral {
  background: var(--surface-2);
  color: var(--text-muted);
}
.hit-go {
  flex: none;
  color: var(--text-faint);
}
</style>
