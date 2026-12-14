<script setup>
// Underområdena till ett område, som en lista under rutan. Används i kartan (nivå 2 och nedåt) och i listläget.
import { computed, inject } from 'vue'
import CompetencyBox from './CompetencyBox.vue'
import CompetencyAddInput from './CompetencyAddInput.vue'

defineOptions({ name: 'CompetencyBranch' })

const props = defineProps({
  node: { type: Object, required: true },
  depth: { type: Number, required: true },
  layout: { type: String, default: 'chart' },
})
const cm = inject('competency')
const kids = computed(() => cm.index.value.kidsOf(props.node.id))
const adding = computed(() => cm.addingTo.value === props.node.id)
const open = computed(() => cm.isOpen(props.node, props.depth) || adding.value)
</script>

<template>
  <div v-if="kids.length || adding" class="stem" :class="{ open }">
    <button
      v-if="kids.length"
      type="button"
      class="toggle"
      :aria-expanded="String(open)"
      :title="open ? `Fäll ihop ${node.title}` : `Visa ${kids.length} underområden i ${node.title}`"
      @click="cm.setOpen(node, depth, !open)"
    >
      {{ open ? '−' : kids.length }}<span class="sr-only">{{ open ? ' Fäll ihop' : ' underområden, fäll ut' }}</span>
    </button>
    <span v-else class="toggle" aria-hidden="true">−</span>
  </div>
  <ul v-if="open && (kids.length || adding)" class="children" :class="layout">
    <li v-for="k in kids" :key="k.id">
      <CompetencyBox :node="k" :depth="depth + 1" :layout="layout" />
      <CompetencyBranch :node="k" :depth="depth + 1" :layout="layout" />
    </li>
    <li v-if="adding" class="add-row"><CompetencyAddInput :parent="node" /></li>
  </ul>
</template>

<style scoped>
.stem {
  position: relative;
  padding: 4px 0 0 3px;
  height: 26px;
}
.stem::before {
  content: '';
  position: absolute;
  left: 14px;
  top: 0;
  height: 5px;
  border-left: 2px solid var(--border-strong);
}
.stem.open::after {
  content: '';
  position: absolute;
  left: 14px;
  top: 21px;
  bottom: 0;
  border-left: 2px solid var(--border-strong);
}
.toggle {
  position: relative;
  z-index: 1;
  min-width: 24px;
  height: 17px;
  padding: 0 5px;
  border-radius: var(--r-full);
  border: 1.5px solid var(--border-strong);
  background: var(--surface);
  font: inherit;
  font-size: 11px;
  line-height: 13px;
  color: var(--text-muted);
  cursor: pointer;
}
.toggle:hover {
  background: var(--surface-2);
}
.children {
  list-style: none;
  margin: 0;
  padding: 0 0 0 14px;
}
.children > li {
  position: relative;
  padding: 5px 0 5px 20px;
}
.children > li::before {
  content: '';
  position: absolute;
  left: 0;
  top: 0;
  bottom: 0;
  border-left: 2px solid var(--border-strong);
}
.children > li:last-child::before {
  bottom: auto;
  height: 20px;
}
.children > li::after {
  content: '';
  position: absolute;
  left: 0;
  top: 19px;
  width: 20px;
  border-top: 2px solid var(--border-strong);
}
</style>
