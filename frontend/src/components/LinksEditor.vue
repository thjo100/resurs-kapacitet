<script setup>
// Redigera en lista med länkar: text, adress, ordning. Används på team- och personsidor.
import Icon from './Icon.vue'
import { linkError, newLink } from '../utils/links.js'

const links = defineModel({ type: Array, required: true })
defineProps({
  max: { type: Number, default: 20 },
  hint: { type: String, default: '' },
  placeholder: { type: String, default: '' },
})

function move(i, d) {
  const j = i + d
  if (j < 0 || j >= links.value.length) return
  const list = [...links.value]
  const [l] = list.splice(i, 1)
  list.splice(j, 0, l)
  links.value = list
}
const remove = (i) => (links.value = links.value.filter((_, k) => k !== i))
const add = () => (links.value = [...links.value, newLink()])
</script>

<template>
  <section class="card">
    <header class="card-head">
      <h2>Länkar</h2>
      <span class="spacer" />
      <button type="button" class="btn sm" :disabled="links.length >= max" @click="add"><Icon name="plus" :size="14" /> Lägg till länk</button>
    </header>
    <div class="card-body stack">
      <p v-if="!links.length && hint" class="muted small">{{ hint }}</p>
      <div v-for="(l, i) in links" :key="l.key" class="link-row">
        <div class="link-move">
          <button type="button" class="btn ghost icon sm" :disabled="i === 0" :aria-label="`Flytta ${l.label || 'länken'} upp`" @click="move(i, -1)"><Icon name="arrow-up" :size="14" /></button>
          <button type="button" class="btn ghost icon sm" :disabled="i === links.length - 1" :aria-label="`Flytta ${l.label || 'länken'} ner`" @click="move(i, 1)"><Icon name="arrow-down" :size="14" /></button>
        </div>
        <label class="field"><span>Text</span><input v-model="l.label" class="input" maxlength="80" :placeholder="placeholder" /></label>
        <label class="field url-field">
          <span>Adress</span>
          <input v-model.trim="l.url" class="input" maxlength="500" :aria-invalid="!!linkError(l)" />
          <small v-if="linkError(l)" class="danger-text">{{ linkError(l) }}</small>
        </label>
        <button type="button" class="btn ghost icon sm danger" :aria-label="`Ta bort ${l.label || 'länken'}`" @click="remove(i)"><Icon name="trash" :size="15" /></button>
      </div>
      <p v-if="links.length >= max" class="faint xs">Högst {{ max }} länkar.</p>
    </div>
  </section>
</template>

<style scoped>
.link-row {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr) minmax(0, 1.6fr) auto;
  gap: var(--sp-2);
  align-items: end;
}
.link-move {
  display: flex;
  flex-direction: column;
}
.link-row > .btn {
  margin-bottom: 3px;
}
@media (max-width: 767px) {
  .link-row {
    grid-template-columns: auto minmax(0, 1fr) auto;
  }
  .link-row .url-field {
    grid-column: 2 / 3;
  }
}
</style>
