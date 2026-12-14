<script setup>
// Nu eller Mål i kompetensplanen (v1.20): sex knappar 0–5 med en ljus skala i accentfärgen.
// Ett klick på vald nivå tar bort valet. Pilarna flyttar mellan nivåerna.
const props = defineProps({
  modelValue: { type: Number, default: null },
  label: { type: String, required: true },
  levels: { type: Array, default: () => [] },
  disabled: { type: Boolean, default: false },
  strong: { type: Boolean, default: false },
})
const emit = defineEmits(['update:modelValue'])

function pick(n) {
  if (props.disabled) return
  emit('update:modelValue', props.modelValue === n ? null : n)
}
function onKey(e, n) {
  const d = e.key === 'ArrowRight' || e.key === 'ArrowUp' ? 1 : e.key === 'ArrowLeft' || e.key === 'ArrowDown' ? -1 : 0
  if (!d) return
  e.preventDefault()
  const next = Math.min(5, Math.max(0, (props.modelValue ?? n) + d))
  emit('update:modelValue', next)
  e.currentTarget.parentElement?.children[next]?.focus()
}
</script>

<template>
  <div class="levels" :class="{ strong }" role="radiogroup" :aria-label="label">
    <button
      v-for="n in 6"
      :key="n - 1"
      type="button"
      role="radio"
      class="lv"
      :class="[`l${n - 1}`, { on: modelValue === n - 1 }]"
      :aria-checked="modelValue === n - 1"
      :tabindex="(modelValue ?? 0) === n - 1 ? 0 : -1"
      :disabled="disabled"
      :title="`${n - 1} – ${levels[n - 1] ?? ''}`"
      @click="pick(n - 1)"
      @keydown="onKey($event, n - 1)"
    >
      {{ n - 1 }}
    </button>
  </div>
</template>

<style scoped>
.levels {
  display: inline-flex;
  gap: 2px;
}
.lv {
  width: 26px;
  height: 26px;
  border: 1px solid var(--border);
  border-radius: var(--r-sm);
  background: var(--surface);
  color: var(--text-muted);
  font: inherit;
  font-size: var(--fs-sm);
  font-weight: 600;
  cursor: pointer;
  padding: 0;
  transition:
    background var(--dur-1),
    border-color var(--dur-1);
}
.lv:hover:not(:disabled) {
  border-color: var(--accent);
  color: var(--text);
}
.lv:disabled {
  cursor: default;
  opacity: 0.7;
}
/* Vald nivå: ljus till mörk accentton. */
.lv.on {
  border-color: var(--accent);
  color: var(--text);
}
.lv.on.l0 {
  background: var(--surface);
}
.lv.on.l1 {
  background: color-mix(in srgb, var(--accent) 12%, var(--surface));
}
.lv.on.l2 {
  background: color-mix(in srgb, var(--accent) 24%, var(--surface));
}
.lv.on.l3 {
  background: color-mix(in srgb, var(--accent) 38%, var(--surface));
}
.lv.on.l4 {
  background: color-mix(in srgb, var(--accent) 60%, var(--surface));
  color: var(--on-accent);
}
.lv.on.l5 {
  background: var(--accent);
  color: var(--on-accent);
}
.strong .lv.on {
  font-weight: 800;
  box-shadow: 0 0 0 2px var(--accent-soft);
}
@media (max-width: 767px) {
  .lv {
    width: 36px;
    height: 36px;
  }
}
</style>
