<script setup>
// Flera korta värden i ett fält, t.ex. en kontaktpersons roller (v1.37.3). Enter, kommatecken eller att lämna
// fältet lägger till det som står. Backsteg i ett tomt fält tar bort det sista. Förslagen visas som en lista.
import { computed, ref } from 'vue'
import { splitRoles } from '../utils/contacts.js'
import Icon from './Icon.vue'

const props = defineProps({
  modelValue: { type: Array, default: () => [] },
  suggestions: { type: Array, default: () => [] },
  placeholder: { type: String, default: '' },
  ariaLabel: { type: String, default: '' },
})
const emit = defineEmits(['update:modelValue'])

const text = ref('')
const listId = `tags-${Math.random().toString(36).slice(2, 8)}`
const values = computed(() => props.modelValue ?? [])
const has = (v) => values.value.some((x) => x.toLowerCase() === v.toLowerCase())
// Förslag som inte redan är valda.
const options = computed(() => props.suggestions.filter((s) => !has(s)))

function commit() {
  const add = splitRoles(text.value).filter((v) => !has(v))
  text.value = ''
  if (add.length) emit('update:modelValue', [...values.value, ...add])
}
function remove(i) {
  emit('update:modelValue', values.value.filter((_, j) => j !== i))
}
function onKey(e) {
  // Enter i fältet sparar aldrig formuläret, så att ett val ur förslagslistan inte skickar iväg det för tidigt.
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    commit()
  } else if (e.key === 'Backspace' && !text.value && values.value.length) {
    remove(values.value.length - 1)
  }
}
// Ett val i förslagslistan läggs till direkt.
function onInput() {
  if (options.value.includes(text.value)) commit()
}
</script>

<template>
  <div class="tags input">
    <span v-for="(v, i) in values" :key="v" class="chip tag">
      {{ v }}
      <button type="button" class="tag-x" :aria-label="`Ta bort ${v}`" :title="`Ta bort ${v}`" @click="remove(i)"><Icon name="x" :size="12" /></button>
    </span>
    <input
      v-model="text"
      class="tag-input"
      :list="listId"
      :placeholder="values.length ? '' : placeholder"
      :aria-label="ariaLabel || placeholder"
      autocomplete="off"
      @keydown="onKey"
      @input="onInput"
      @blur="commit"
    />
    <datalist :id="listId">
      <option v-for="o in options" :key="o" :value="o" />
    </datalist>
  </div>
</template>

<style scoped>
.tags {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
  height: auto;
  min-height: 34px;
  padding: 4px 6px;
  cursor: text;
}
.tags:focus-within {
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.tag {
  height: 24px;
  padding-right: 2px;
  background: var(--accent-soft);
  color: var(--accent);
}
.tag-x {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 18px;
  height: 18px;
  border: 0;
  border-radius: 50%;
  background: transparent;
  color: inherit;
  cursor: pointer;
}
.tag-x:hover {
  background: var(--surface);
}
.tag-input {
  flex: 1;
  min-width: 120px;
  height: 24px;
  border: 0;
  outline: none;
  background: transparent;
  color: var(--text);
  font: inherit;
}
</style>
