<script setup>
// Namnfält med kontaktpersonerna som förslag (v1.13): teamledare, objektägare, beställare, ansvarig och
// applikationernas kontaktpersoner. Man väljer i listan eller skriver fritt. Under fältet syns roll och
// organisation, och ersättaren när kontaktpersonen har en.
import { computed, ref, useId } from 'vue'
import { store, contactFor } from '../store.js'
import { contactDetails, contactSuggestions } from '../utils/contacts.js'
import Icon from './Icon.vue'
import SubstituteBadge from './SubstituteBadge.vue'

const model = defineModel({ type: String, default: '' })
const props = defineProps({
  // Övriga namn att föreslå, t.ex. personerna i teamet. Visas efter kontaktpersonerna.
  extra: { type: Array, default: () => [] },
  extraLabel: { type: String, default: 'Person' },
  // Raden under fältet med roll, organisation och ersättare.
  hint: { type: Boolean, default: true },
  placeholder: { type: String, default: '' },
  maxlength: { type: Number, default: 120 },
  ariaLabel: { type: String, default: undefined },
  required: { type: Boolean, default: false },
})

const id = useId()
const listId = `${id}-list`
const open = ref(false)
const active = ref(-1)
const input = ref(null)
// Fältet ligger ofta i en <label>: klicket efter ett val ska inte öppna listan igen.
let chosenAt = 0

const contacts = computed(() => store.planning?.contacts ?? [])
const options = computed(() => contactSuggestions(contacts.value, model.value ?? '', props.extra))
const shown = computed(() => open.value && options.value.length > 0)
const match = computed(() => (model.value?.trim() ? contactFor(model.value) : null))
const details = computed(() => contactDetails(match.value))

function show() {
  if (Date.now() - chosenAt < 400) return
  open.value = true
  active.value = -1
}
function choose(o) {
  chosenAt = Date.now()
  model.value = o.name
  open.value = false
  input.value?.focus()
}
function toggle() {
  if (shown.value) open.value = false
  else show()
  input.value?.focus()
}
function onKey(e) {
  const n = options.value.length
  if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
    e.preventDefault()
    if (!open.value) return show()
    if (!n) return
    active.value = e.key === 'ArrowDown' ? (active.value + 1) % n : (active.value - 1 + n) % n
    document.getElementById(`${id}-o${active.value}`)?.scrollIntoView({ block: 'nearest' })
  } else if (e.key === 'Enter' && shown.value && active.value >= 0) {
    e.preventDefault()
    choose(options.value[active.value])
  } else if (e.key === 'Escape' && shown.value) {
    // Stänger bara listan, inte dialogen runt fältet.
    e.preventDefault()
    e.stopPropagation()
    open.value = false
  }
}
</script>

<template>
  <span class="ci">
    <span class="ci-field">
      <input
        ref="input"
        v-model="model"
        class="input"
        role="combobox"
        autocomplete="off"
        aria-autocomplete="list"
        :aria-expanded="shown"
        :aria-controls="listId"
        :aria-activedescendant="shown && active >= 0 ? `${id}-o${active}` : undefined"
        :aria-label="ariaLabel"
        :placeholder="placeholder"
        :maxlength="maxlength"
        :required="required"
        @input="show"
        @click="show"
        @keydown="onKey"
        @blur="open = false"
      />
      <button type="button" class="ci-toggle" tabindex="-1" aria-label="Visa kontaktpersonerna" @mousedown.prevent="toggle">
        <Icon name="chevron-down" :size="14" />
      </button>
      <ul v-show="shown" :id="listId" class="ci-list" role="listbox" @click.prevent :aria-label="ariaLabel ? `Förslag: ${ariaLabel}` : 'Kontaktpersoner'">
        <li
          v-for="(o, i) in options"
          :id="`${id}-o${i}`"
          :key="o.id ?? `x-${o.name}`"
          role="option"
          class="ci-opt"
          :class="{ active: i === active }"
          :aria-selected="i === active"
          @mousedown.prevent="choose(o)"
          @mousemove="active = i"
        >
          <span class="ci-name">{{ o.name }}<SubstituteBadge v-if="!o.extra" :name="o.name" /></span>
          <span v-if="o.extra" class="chip">{{ extraLabel }}</span>
          <span v-else-if="contactDetails(o)" class="muted xs ellipsis">{{ contactDetails(o) }}</span>
        </li>
      </ul>
    </span>
    <small v-if="hint && match" class="ci-hint muted">
      <Icon name="contact" :size="12" />
      <span>{{ details || 'Kontaktperson' }}</span>
      <SubstituteBadge :name="model" />
    </small>
    <small v-else-if="hint && model?.trim() && contacts.length" class="ci-hint faint">Finns inte bland kontaktpersonerna</small>
  </span>
</template>

<style scoped>
/* Fältet ligger ofta i en .field-label, vars span-regler (liten fet rubrik) inte ska gälla här. */
.ci {
  display: flex;
  flex-direction: column;
  gap: 3px;
  min-width: 0;
  font-size: var(--fs-base);
  font-weight: 400;
  color: var(--text);
}
.ci-field {
  position: relative;
  display: block;
}
.ci-field .input {
  width: 100%;
  padding-right: 28px;
}
.ci-toggle {
  position: absolute;
  top: 0;
  right: 0;
  height: 100%;
  width: 26px;
  display: grid;
  place-items: center;
  border: 0;
  background: transparent;
  color: var(--text-faint);
  cursor: pointer;
}
.ci-toggle:hover {
  color: var(--text);
}
.ci-list {
  position: absolute;
  z-index: 30;
  top: calc(100% + 4px);
  left: 0;
  right: 0;
  max-height: 260px;
  overflow-y: auto;
  margin: 0;
  padding: 4px;
  list-style: none;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-3);
}
.ci-opt {
  display: flex;
  flex-direction: column;
  gap: 1px;
  padding: 6px 8px;
  border-radius: var(--r-sm);
  cursor: pointer;
  font-weight: 400;
}
.ci-opt.active {
  background: var(--accent-soft);
}
.ci-opt .chip {
  align-self: flex-start;
}
.ci-name {
  color: var(--text);
}
.ci-hint {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 2px 4px;
  min-height: 18px;
  font-size: var(--fs-sm);
  font-weight: 400;
}
.ci-hint .subst {
  margin-left: 0;
}
</style>
