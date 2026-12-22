<script setup>
// Föregående och nästa på detaljsidan (v1.37.3, förslag #13), i den ordning listan visades. Se utils/browse.js.
import { computed } from 'vue'
import { browseNeighbours, readBrowseList } from '../utils/browse.js'
import Icon from './Icon.vue'

const props = defineProps({
  kind: { type: String, required: true },
  current: { type: [String, Number], default: null },
  // Standardordningen när listan inte har visats i fliken: [{ key, name }].
  fallback: { type: Array, default: () => [] },
  to: { type: Function, required: true },
  noun: { type: String, default: 'i listan' },
})

// Läses om när sidan byts, så att listan som sparades senast gäller.
const nb = computed(() => (props.current == null ? null : browseNeighbours(props.current, readBrowseList(props.kind), props.fallback)))
</script>

<template>
  <nav v-if="nb" class="browse" aria-label="Bläddra">
    <RouterLink v-if="nb.prev" class="btn ghost sm" :to="to(nb.prev.key)" :title="`Föregående: ${nb.prev.name}`" rel="prev">
      <Icon name="chevron-left" :size="14" /> <span class="txt">Föregående</span>
    </RouterLink>
    <span v-else class="btn ghost sm" aria-disabled="true"><Icon name="chevron-left" :size="14" /> <span class="txt">Föregående</span></span>
    <span class="pos faint">{{ nb.pos }} av {{ nb.total }} {{ noun }}</span>
    <RouterLink v-if="nb.next" class="btn ghost sm" :to="to(nb.next.key)" :title="`Nästa: ${nb.next.name}`" rel="next">
      <span class="txt">Nästa</span> <Icon name="chevron-right" :size="14" />
    </RouterLink>
    <span v-else class="btn ghost sm" aria-disabled="true"><span class="txt">Nästa</span> <Icon name="chevron-right" :size="14" /></span>
  </nav>
</template>

<style scoped>
.browse {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  margin-left: auto;
}
.pos {
  padding: 0 6px;
  font-size: var(--fs-xs);
  white-space: nowrap;
}
@media (max-width: 767px) {
  .txt {
    display: none;
  }
}
[aria-disabled='true'] {
  opacity: 0.4;
  pointer-events: none;
}
</style>
