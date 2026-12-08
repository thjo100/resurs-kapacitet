<script setup>
// Ersättarmärket (v1.13): visas bredvid en kontaktperson som har en ersättare i kontaktregistret,
// med ersättningsikonen och ersättarens namn. compact visar bara ikonen (namnet finns i tooltip och för skärmläsare).
import { computed } from 'vue'
import { contactSubstitute } from '../store.js'
import Icon from './Icon.vue'

const props = defineProps({
  name: { type: String, default: '' },
  compact: { type: Boolean, default: false },
})
const sub = computed(() => (props.name ? contactSubstitute(props.name) : null))
const title = computed(() => (sub.value ? `${props.name.trim()} har en ersättare: ${sub.value.name}` : ''))
</script>

<template>
  <span v-if="sub" class="subst" :class="{ compact }" :title="title">
    <Icon name="swap" :size="12" />
    <span v-if="compact" class="sr-only">ersättare {{ sub.name }}</span>
    <template v-else><span class="sr-only">ersättare</span>{{ sub.name }}</template>
  </span>
</template>

<style scoped>
.subst {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  margin-left: 6px;
  padding: 1px 7px 1px 5px;
  border-radius: var(--r-full);
  background: var(--subst-bg);
  color: var(--subst-fg);
  font-size: var(--fs-xs);
  font-weight: 600;
  line-height: 1.5;
  white-space: nowrap;
  vertical-align: 1px;
}
.subst.compact {
  padding: 2px;
  margin-left: 4px;
}
</style>
