<script setup>
// En info från funktionschefen (v1.38): nivå, rubrik, period och texten, som går att fälla ihop.
// Texten saneras igen här (samma regler som servern), med bilder som laddats upp i appen.
import { computed } from 'vue'
import { sanitizeHtml } from '../utils/richtext.js'
import { levelOf, periodText } from '../utils/managerNotes.js'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

const props = defineProps({
  note: { type: Object, required: true },
  open: { type: Boolean, default: false },
  compact: { type: Boolean, default: false },
  dashed: { type: Boolean, default: false },
})
defineEmits(['toggle'])

const level = computed(() => levelOf(props.note.level))
const html = computed(() => sanitizeHtml(props.note.bodyHtml, { allowImages: true }))
const bodyId = computed(() => `mnote-${props.note.id}${props.compact ? '-p' : ''}`)
</script>

<template>
  <article class="mnote" :class="[`lv-${note.level}`, { compact, dashed }]">
    <header class="nh">
      <button type="button" class="nt" :aria-expanded="open" :aria-controls="bodyId" @click="$emit('toggle')">
        <span class="lvl" :class="`lvl-${note.level}`"><span aria-hidden="true">{{ level.mark }}</span> {{ level.label }}</span>
        <slot name="before-title" />
        <span class="title">{{ note.title }}</span>
      </button>
      <slot name="status" />
      <span class="faint small period">{{ periodText(note.startDate, note.endDate) }}</span>
      <slot name="actions" />
      <button
        type="button"
        class="btn ghost icon sm"
        :aria-expanded="open"
        :aria-controls="bodyId"
        :aria-label="open ? 'Fäll ihop' : 'Fäll ut'"
        :title="open ? 'Fäll ihop' : 'Fäll ut'"
        @click="$emit('toggle')"
      >
        <Icon :name="open ? 'chevron-up' : 'chevron-down'" :size="16" />
      </button>
    </header>
    <Expander :open="open">
      <div :id="bodyId">
        <!-- eslint-disable-next-line vue/no-v-html -- sanerad med samma regler som servern -->
        <div v-if="html" class="nb rich" v-html="html" />
        <slot name="extra" />
      </div>
    </Expander>
    <footer v-if="$slots.footer" class="nf small">
      <slot name="footer" />
    </footer>
  </article>
</template>

<style scoped>
.mnote {
  border: 1px solid var(--border);
  border-left: 4px solid var(--accent);
  border-radius: var(--r-md);
  background: var(--surface);
  box-shadow: var(--sh-1);
}
.mnote.lv-Viktigt {
  border-left-color: var(--occ-near-bar);
}
.mnote.lv-Kritiskt {
  border-left-color: var(--danger);
}
.mnote.compact {
  box-shadow: none;
}
.mnote.dashed {
  border-style: dashed;
  border-left-style: solid;
  border-left-color: var(--border-strong);
}
.nh {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: var(--sp-2) var(--sp-2) var(--sp-2) var(--sp-3);
  min-height: 48px;
  flex-wrap: wrap;
}
.nt {
  display: inline-flex;
  align-items: center;
  gap: var(--sp-2);
  border: 0;
  background: transparent;
  padding: 0;
  font: inherit;
  color: inherit;
  text-align: left;
  cursor: pointer;
  min-width: 0;
  flex: 1 1 auto;
}
.title {
  font-weight: 600;
}
.compact .title {
  font-weight: 500;
}
.lvl {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  border-radius: var(--r-full);
  padding: 1px 8px;
  font-size: var(--fs-xs);
  font-weight: 700;
  white-space: nowrap;
  background: var(--accent-soft);
  color: var(--accent);
}
.lvl-Viktigt {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.lvl-Kritiskt {
  background: var(--danger-soft);
  color: var(--danger);
}
.period {
  white-space: nowrap;
}
.nb {
  padding: 0 var(--sp-4) var(--sp-3);
}
.nb :deep(img) {
  max-width: min(100%, 520px);
  max-height: 360px;
  border-radius: var(--r-sm);
  display: block;
  margin: var(--sp-2) 0;
}
.nf {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
  padding: var(--sp-2) var(--sp-3);
  border-top: 1px solid var(--border);
  background: var(--surface-2);
  border-radius: 0 0 var(--r-md) var(--r-md);
}
@media (max-width: 640px) {
  .nh {
    flex-wrap: nowrap;
    align-items: flex-start;
  }
  .nt {
    flex-wrap: wrap;
    gap: 4px var(--sp-2);
  }
  .period {
    display: none;
  }
}
</style>
