<script setup>
// Tidkod: ProjKod · VHTKod · SpecKod · Beskrivning (SpecKod och beskrivningen är valfria). Varje fält kopieras för
// sig med ett klick, eftersom de klistras in i olika fält i tidrapporten. Beskrivningen är en del av tidkoden
// (v1.14.2): samma kod kan finnas flera gånger med olika beskrivning. Tom beskrivning visas inte.
import { computed, ref } from 'vue'
import { codeParts, codeText, copyCodePart, descriptionPart, objectWord } from '../utils/timecode.js'
import Icon from './Icon.vue'

const props = defineProps({
  code: { type: Object, required: true },
  // Antal övriga tidkoder (visas som +2).
  more: { type: Number, default: 0 },
})
const parts = computed(() => codeParts(props.code))
const desc = computed(() => descriptionPart(props.code))
const text = computed(() => codeText(props.code))
// Anteckningen (fältet description, v1.12) syns när man håller muspekaren över koden.
// En ärvd grund-tidkod (v1.12) har objectName: den märks med var den kommer från.
const from = computed(() => (props.code.objectName ? `Grund-tidkod från ${objectWord(props.code.objectType)} ${props.code.objectName}` : ''))
const title = computed(() =>
  [from.value, desc.value ? `${text.value} · ${desc.value.value}` : text.value, props.code.description].filter(Boolean).join('\n'),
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
    <span class="tc-code" role="group" :aria-label="desc ? `Tidkod ${text}, beskrivning ${desc.value}` : `Tidkod ${text}`">
      <button
        v-for="p in desc ? [...parts, desc] : parts"
        :key="p.key"
        type="button"
        class="tc-part"
        :class="{ copied: copied === p.key, 'tc-desc': p === desc }"
        :aria-label="`Kopiera ${p.name} ${p.value}`"
        :title="p === desc ? `Kopiera beskrivningen: ${p.value}` : `Kopiera ${p.name}`"
        @click.stop.prevent="copy(p)"
      >
        <Icon v-if="copied === p.key" name="check" :size="12" class="tc-ok" /><span class="tc-val">{{ p.value }}</span>
      </button>
    </span>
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
  min-width: 0;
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
/* Beskrivningen: en del av koden, i vanlig stil och avkortad i smala tabeller (hela texten finns i tooltip). */
.tc-desc {
  min-width: 0;
  max-width: 18em;
  font-family: var(--font);
  font-variant-numeric: normal;
}
.tc-desc .tc-val {
  overflow: hidden;
  text-overflow: ellipsis;
}
</style>
