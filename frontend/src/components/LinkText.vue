<script setup>
// Enkel text där radbrytningar behålls och webbadresser blir länkar. Ingen v-html.
import { computed } from 'vue'
import { linkify } from '../utils/richtext.js'

const props = defineProps({ text: { type: String, default: '' } })
const parts = computed(() => linkify(props.text))
</script>

<template>
  <span class="linktext"
    ><template v-for="(p, i) in parts" :key="i"
      ><a v-if="p.href" :href="p.href" target="_blank" rel="noopener noreferrer">{{ p.text }}</a
      ><template v-else>{{ p.text }}</template></template
    ></span
  >
</template>

<style scoped>
.linktext {
  white-space: pre-line;
  overflow-wrap: anywhere;
}
</style>
