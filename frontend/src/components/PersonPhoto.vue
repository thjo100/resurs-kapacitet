<script setup>
// Profilbild i en cirkel, eller initialer om personen saknar bild.
import { computed, ref, watch } from 'vue'
import { photoSrc } from '../api.js'
import { initials } from '../utils/calc.js'

const props = defineProps({
  id: { type: Number, default: null },
  name: { type: String, default: '' },
  version: { type: [Number, String], default: null },
  size: { type: Number, default: 32 },
  // Färdig bildadress (t.ex. förhandsvisning av en ny bild) går före sparad bild.
  src: { type: String, default: null },
})

const failed = ref(false)
watch(
  () => [props.id, props.version, props.src],
  () => (failed.value = false),
)
const url = computed(() => (failed.value ? null : props.src || photoSrc(props.id, props.version)))
const style = computed(() => ({ width: `${props.size}px`, height: `${props.size}px`, fontSize: `${Math.round(props.size * 0.36)}px` }))
</script>

<template>
  <span class="pphoto" :style="style">
    <img v-if="url" :src="url" alt="" loading="lazy" @error="failed = true" />
    <span v-else aria-hidden="true">{{ initials(name) }}</span>
  </span>
</template>

<style scoped>
.pphoto {
  flex: none;
  display: inline-grid;
  place-items: center;
  border-radius: 50%;
  overflow: hidden;
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 700;
  line-height: 1;
  user-select: none;
}
.pphoto img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
}
</style>
