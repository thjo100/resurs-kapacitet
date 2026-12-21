<script setup>
// Kompetensbehov (v1.37): en ruta per behov. Blå kant = Måste, grön = personen har kompetensen.
import { computed } from 'vue'
import { needBoxes } from '../utils/match.js'

const props = defineProps({
  person: { type: Object, required: true },
  needs: { type: Array, default: () => [] },
  count: { type: Boolean, default: false },
})
const boxes = computed(() => needBoxes(props.person, props.needs))
const label = computed(() =>
  boxes.value.map((b) => `${b.name} (${b.required ? 'Måste' : 'Bra att ha'}): ${b.has ? 'har' : 'saknar'}`).join(', '),
)
const must = computed(() => boxes.value.filter((b) => b.required))
const nice = computed(() => boxes.value.filter((b) => !b.required))
</script>

<template>
  <span class="need-boxes" role="img" :aria-label="label" :title="label">
    <span class="boxes">
      <i v-for="b in boxes" :key="b.name" :class="{ on: b.has, must: b.required }" />
    </span>
    <span v-if="count" class="faint xs num">
      <template v-if="must.length">{{ must.filter((b) => b.has).length }}/{{ must.length }}</template>
      <template v-if="must.length && nice.length"> · </template>
      <template v-if="nice.length">{{ nice.filter((b) => b.has).length }}/{{ nice.length }}</template>
    </span>
  </span>
</template>

<style scoped>
.need-boxes {
  display: inline-flex;
  flex-direction: column;
  gap: 2px;
}
.boxes {
  display: inline-flex;
  gap: 3px;
  flex-wrap: wrap;
}
i {
  width: 10px;
  height: 10px;
  border-radius: 2px;
  background: var(--surface-3);
  display: inline-block;
}
i.on {
  background: var(--occ-ok-bar);
}
i.must {
  outline: 1.5px solid var(--accent);
  outline-offset: 1px;
}
</style>
