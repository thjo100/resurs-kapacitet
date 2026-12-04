<script setup>
// Ett tekniskt val med sin livscykel: grått (aktuell), gult med klocka (utgående) eller rött med varning
// (ej supporterad). Utan livscykel visas värdet som vanlig text om plain är satt.
import { computed } from 'vue'
import { LC_CLASS, LC_ICON, LC_NAMES } from '../utils/lifecycle.js'
import Icon from './Icon.vue'

const props = defineProps({
  value: { type: String, required: true },
  // Livscykeln som gäller i dag (effective). Null = aktuell.
  lifecycle: { type: String, default: null },
  // Förklaring i tooltip, t.ex. "Ej supporterad sedan nov 2026".
  text: { type: String, default: null },
  // Aktuella värden visas som vanlig text i stället för grått chip.
  plain: { type: Boolean, default: false },
})
const lc = computed(() => props.lifecycle ?? 'Aktuell')
const cls = computed(() => (lc.value === 'Aktuell' && props.plain ? 'lc-plain' : LC_CLASS[lc.value]))
</script>

<template>
  <span class="lc" :class="cls" :title="text ?? (lc !== 'Aktuell' ? LC_NAMES[lc] : undefined)">
    <span>{{ value }}</span>
    <Icon v-if="LC_ICON[lc]" :name="LC_ICON[lc]" :size="12" />
    <span v-if="lc !== 'Aktuell' && value !== LC_NAMES[lc]" class="sr-only">({{ LC_NAMES[lc] }})</span>
  </span>
</template>
