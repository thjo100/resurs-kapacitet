<script setup>
// Varför en person passar ett uppdrag (v1.37): kompetenser, saknade Måste, Jobbat med appen, fokus och önskemål.
import { computed } from 'vue'
import { reasons } from '../utils/match.js'

const props = defineProps({
  person: { type: Object, required: true },
  needs: { type: Array, default: () => [] },
  withSkills: { type: Boolean, default: true },
})
const list = computed(() => reasons(props.person, props.needs, { withSkills: props.withSkills }))
</script>

<template>
  <span v-if="list.length" class="reasons">
    <span v-for="r in list" :key="r.kind + r.text" class="chip" :class="`r-${r.kind}`" :title="r.title">{{ r.text }}</span>
  </span>
</template>

<style scoped>
.reasons {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 4px;
}
.r-skill {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.r-missing,
.r-wish-minus {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.r-wish-plus {
  background: var(--abs-soft);
  color: var(--abs);
}
.r-focus {
  background: var(--accent-soft);
  color: var(--accent);
}
</style>
