<script setup>
// Tidkod (ProjKod · VHTKod · SpecKod) med kopieringsknapp. Kopieras som "71420 3120 0418".
import { computed } from 'vue'
import { codeShow, codeText, copyTimeCode } from '../utils/timecode.js'
import Icon from './Icon.vue'

const props = defineProps({
  code: { type: Object, required: true },
  // Antal övriga tidkoder (visas som +2).
  more: { type: Number, default: 0 },
  // Visa benämningen efter koden.
  label: { type: Boolean, default: false },
})
const text = computed(() => codeText(props.code))
</script>

<template>
  <span class="tc" :title="code.label ? `${code.label}: ${text}` : text">
    <span class="tc-code">{{ codeShow(code) }}</span>
    <button type="button" class="tc-copy" :aria-label="`Kopiera tidkoden ${text}`" title="Kopiera tidkoden" @click.stop.prevent="copyTimeCode(code)">
      <Icon name="copy" :size="13" />
    </button>
    <span v-if="label && code.label" class="tc-label muted small">{{ code.label }}</span>
    <span v-if="more" class="tc-more faint xs" :title="`${more} tidkoder till`">+{{ more }}</span>
  </span>
</template>

<style scoped>
.tc {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  max-width: 100%;
  white-space: nowrap;
}
.tc-code {
  font-family: var(--mono);
  font-size: var(--fs-sm);
  font-variant-numeric: tabular-nums;
  padding: 1px 6px;
  border-radius: var(--r-sm);
  background: var(--surface-2);
  border: 1px solid var(--border);
  color: var(--text);
}
.tc-copy {
  display: inline-grid;
  place-items: center;
  width: 24px;
  height: 24px;
  padding: 0;
  border: 0;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  transition: background var(--dur-1), color var(--dur-1);
}
.tc-copy:hover {
  background: var(--surface-3);
  color: var(--text);
}
.tc-copy:focus-visible {
  outline: 2px solid var(--focus);
  outline-offset: 1px;
}
.tc-label {
  margin-left: 2px;
}
</style>
