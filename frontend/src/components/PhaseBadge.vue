<script setup>
// Börjar 1 feb, Ny i teamet, Slutar 31 mar eller Har slutat (v1.39), från datumen på personen.
import { computed } from 'vue'
import { phase } from '../utils/checklists.js'
import { todayIso } from '../utils/lifecycle.js'

const props = defineProps({ person: { type: Object, required: true } })
const p = computed(() => phase(props.person, todayIso()))
</script>

<template>
  <span v-if="p" class="chip phase" :class="p.key" :title="p.title">{{ p.text }}</span>
</template>

<style scoped>
.phase.start,
.phase.new {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
</style>
