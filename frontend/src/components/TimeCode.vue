<script setup>
// Tidkod: ProjKod · VHTKod · SpecKod (SpecKod är valfri). Varje fält kopieras för sig med ett klick,
// eftersom de klistras in i olika fält i tidrapporten.
import { computed, ref } from 'vue'
import { codeParts, codeText, copyCodePart, objectWord } from '../utils/timecode.js'
import Icon from './Icon.vue'

const props = defineProps({
  code: { type: Object, required: true },
  // Antal övriga tidkoder (visas som +2).
  more: { type: Number, default: 0 },
  // Visa benämningen efter koden.
  label: { type: Boolean, default: false },
})
const parts = computed(() => codeParts(props.code))
const text = computed(() => codeText(props.code))
// Benämning och beskrivning (v1.12) syns när man håller muspekaren över koden. Benämningen efter koden (v1.14.1).
// En ärvd grund-tidkod (v1.12) har objectName: den märks med var den kommer från.
const from = computed(() => (props.code.objectName ? `Grund-tidkod från ${objectWord(props.code.objectType)} ${props.code.objectName}` : ''))
const title = computed(() =>
  [from.value, props.code.label ? `${text.value} – ${props.code.label}` : text.value, props.code.description].filter(Boolean).join('\n'),
)
const copied = ref(null)
let timer = null

async function copy(part) {
  if (!(await copyCodePart(part))) return
  copied.value = part.key
  clearTimeout(timer)
  timer = setTimeout(() => (copied.value = null), 1400)
}
</script>

<template>
  <span class="tc" :title="title">
    <span class="tc-code" role="group" :aria-label="`Tidkod ${text}`">
      <button
        v-for="p in parts"
        :key="p.key"
        type="button"
        class="tc-part"
        :class="{ copied: copied === p.key }"
        :aria-label="`Kopiera ${p.name} ${p.value}`"
        :title="`Kopiera ${p.name}`"
        @click.stop.prevent="copy(p)"
      >
        <Icon v-if="copied === p.key" name="check" :size="12" class="tc-ok" />{{ p.value }}
      </button>
    </span>
    <span v-if="label && code.label" class="tc-label muted small">{{ code.label }}</span>
    <span v-if="code.objectName" class="tc-from faint xs">{{ code.objectType === 'Projekt' ? 'från projektet' : 'från objektet' }}</span>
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
.tc-from {
  font-style: italic;
}
.tc-code {
  display: inline-flex;
  align-items: stretch;
  border-radius: var(--r-sm);
  background: var(--surface-2);
  border: 1px solid var(--border);
  overflow: hidden;
}
.tc-part {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  padding: 1px 6px;
  border: 0;
  border-radius: 0;
  background: transparent;
  color: var(--text);
  font-family: var(--mono);
  font-size: var(--fs-sm);
  font-variant-numeric: tabular-nums;
  line-height: 1.5;
  cursor: copy;
  transition:
    background var(--dur-1),
    color var(--dur-1);
}
.tc-part + .tc-part {
  border-left: 1px solid var(--border);
}
.tc-part:hover {
  background: var(--surface-3);
}
.tc-part:focus-visible {
  outline: 2px solid var(--focus);
  outline-offset: -2px;
}
.tc-part.copied {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.tc-ok {
  flex: none;
}
.tc-label {
  margin-left: 2px;
}
</style>
