<script setup>
// Ett namn som kan vara en kontaktperson (teamledare, objektägare, beställare …), med ersättarmärket när
// personen har en ersättare i kontaktregistret (v1.14). Tomt namn visas som "–".
import SubstituteBadge from './SubstituteBadge.vue'

defineProps({
  name: { type: String, default: '' },
  compact: { type: Boolean, default: false },
})
</script>

<template>
  <span v-if="name" class="contact-name">{{ name }}<SubstituteBadge :name="name" :compact="compact" /></span>
  <span v-else class="faint">–</span>
</template>
