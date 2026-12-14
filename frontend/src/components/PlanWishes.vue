<script setup>
// Önskemålen i kompetensplanen (v1.20): tre horisonter, roll jag vill utvecklas mot, fyra listor med märken och
// kommentar, och Hålla kurser. Syns för personen, planerare, samordnare och admin. `state` är planens reaktiva
// redigeringsläge och ändras direkt; sidan sparar automatiskt.
import { computed, ref } from 'vue'
import { TEACH, WISH_KINDS } from '../utils/competency.js'
import Icon from './Icon.vue'

const props = defineProps({
  state: { type: Object, required: true },
  editable: { type: Boolean, default: false },
  // Förslag på märken: områden i matrisen och kompetenser i katalogen, { text, nodeId?, skillId? }.
  suggestions: { type: Array, default: () => [] },
  roles: { type: Array, default: () => [] },
})

const drafts = ref({})
const listId = `wish-suggest-${Math.random().toString(36).slice(2, 8)}`
const roleListId = `${listId}-roles`

const kinds = computed(() => [...WISH_KINDS, { value: 'HallaKurs', label: 'Kan hålla kurser i' }])
const tagsOf = (kind) => props.state.wishes.filter((w) => w.kind === kind)
const hasAny = computed(
  () =>
    props.state.goalNow ||
    props.state.goalTomorrow ||
    props.state.goalFuture ||
    props.state.targetRole ||
    props.state.wishes.length ||
    props.state.teachWillingness,
)

function addTag(kind) {
  const text = (drafts.value[kind] ?? '').trim()
  if (!text) return
  drafts.value[kind] = ''
  if (props.state.wishes.some((w) => w.kind === kind && w.text.toLowerCase() === text.toLowerCase())) return
  const match = props.suggestions.find((s) => s.text.toLowerCase() === text.toLowerCase())
  props.state.wishes.push({
    kind,
    text: match?.text ?? text,
    nodeId: match?.nodeId ?? null,
    skillId: match?.skillId ?? null,
    applicationId: null,
    stillRelevant: null,
  })
}
function removeTag(tag) {
  const i = props.state.wishes.indexOf(tag)
  if (i >= 0) props.state.wishes.splice(i, 1)
}
function onKey(e, kind) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    addTag(kind)
  } else if (e.key === 'Backspace' && !drafts.value[kind]) {
    const tags = tagsOf(kind)
    if (tags.length) removeTag(tags[tags.length - 1])
  }
}
function setComment(kind, value) {
  props.state.wishComments = { ...props.state.wishComments, [kind]: value }
}
</script>

<template>
  <section class="card wishes">
    <header class="card-head">
      <h2>Önskemål</h2>
      <span class="muted small">Syns för dig, planerare, utbildningssamordnare och admin</span>
    </header>
    <div class="card-body stack">
      <p v-if="!editable && !hasAny" class="muted">Inga önskemål ifyllda.</p>

      <div class="horizons">
        <label v-for="h in [
          ['goalNow', 'Nu (6 månader)'],
          ['goalTomorrow', 'Imorgon (1–2 år)'],
          ['goalFuture', 'Framtid (5–10 år)'],
        ]" :key="h[0]" class="field">
          <span>{{ h[1] }}</span>
          <textarea v-if="editable" v-model="state[h[0]]" class="input" rows="3" maxlength="4000" />
          <p v-else class="text">{{ state[h[0]] || '–' }}</p>
        </label>
      </div>

      <label class="field">
        <span>Roll jag vill utvecklas mot</span>
        <template v-if="editable">
          <input v-model="state.targetRole" class="input" :list="roleListId" maxlength="200" placeholder="T.ex. Testare eller Projektledare" />
          <datalist :id="roleListId"><option v-for="r in roles" :key="r" :value="r" /></datalist>
        </template>
        <p v-else class="text">{{ state.targetRole || '–' }}</p>
      </label>

      <datalist :id="listId"><option v-for="s in suggestions" :key="s.text" :value="s.text" /></datalist>

      <div v-for="k in kinds" :key="k.value" class="wish-list">
        <div class="wl-head">
          <span class="wl-label">{{ k.label }}</span>
          <div v-if="k.value === 'HallaKurs'" class="segmented" role="group" aria-label="Kan du tänka dig att hålla kurser?">
            <button
              v-for="t in TEACH"
              :key="t.value"
              type="button"
              :aria-pressed="state.teachWillingness === t.value"
              :disabled="!editable"
              @click="state.teachWillingness = state.teachWillingness === t.value ? null : t.value"
            >
              {{ t.label }}
            </button>
          </div>
        </div>
        <div class="tagrow">
          <span v-for="t in tagsOf(k.value)" :key="t.text" class="tag" :class="{ stale: t.stillRelevant === false }">
            {{ t.text }}
            <label v-if="t.stillRelevant !== null && t.stillRelevant !== undefined && editable" class="still" title="Från förra planperioden. Är det fortfarande aktuellt?">
              <input v-model="t.stillRelevant" type="checkbox" /> aktuellt
            </label>
            <span v-else-if="t.stillRelevant === false" class="muted small">(inte längre aktuellt)</span>
            <button v-if="editable" type="button" class="x" :aria-label="`Ta bort ${t.text}`" @click="removeTag(t)"><Icon name="x" :size="12" /></button>
          </span>
          <input
            v-if="editable"
            v-model="drafts[k.value]"
            class="input sm tag-input"
            :list="listId"
            maxlength="200"
            :placeholder="tagsOf(k.value).length ? 'Lägg till…' : 'Skriv och tryck Enter'"
            :aria-label="`Lägg till märke i ${k.label}`"
            @keydown="onKey($event, k.value)"
            @change="addTag(k.value)"
          />
          <span v-else-if="!tagsOf(k.value).length" class="muted small">–</span>
        </div>
        <input
          v-if="editable && k.value !== 'HallaKurs'"
          class="input sm"
          :value="state.wishComments?.[k.value] ?? ''"
          maxlength="4000"
          placeholder="Kommentar (valfri)"
          :aria-label="`Kommentar till ${k.label}`"
          @input="setComment(k.value, $event.target.value)"
        />
        <input
          v-else-if="editable"
          v-model="state.teachComment"
          class="input sm"
          maxlength="4000"
          placeholder="Kommentar, t.ex. vilka kurser"
          aria-label="Kommentar om att hålla kurser"
        />
        <p v-else-if="k.value === 'HallaKurs' ? state.teachComment : state.wishComments?.[k.value]" class="text small">
          {{ k.value === 'HallaKurs' ? state.teachComment : state.wishComments[k.value] }}
        </p>
      </div>
    </div>
  </section>
</template>

<style scoped>
.stack {
  display: flex;
  flex-direction: column;
  gap: var(--sp-4);
}
.horizons {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: var(--sp-3);
}
@media (max-width: 900px) {
  .horizons {
    grid-template-columns: minmax(0, 1fr);
  }
}
.text {
  margin: 0;
  white-space: pre-wrap;
}
.wish-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding-top: var(--sp-3);
  border-top: 1px solid var(--border);
}
.wl-head {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: var(--sp-2);
}
.wl-label {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
}
.tagrow {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}
.tag {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 26px;
  padding: 0 4px 0 10px;
  border-radius: var(--r-full);
  background: var(--accent-soft);
  color: var(--text);
  font-size: var(--fs-sm);
}
.tag.stale {
  background: var(--surface-2);
  color: var(--text-muted);
  text-decoration: line-through;
}
.still {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  font-size: var(--fs-xs);
  color: var(--text-muted);
  text-decoration: none;
}
.x {
  display: inline-flex;
  border: 0;
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  padding: 3px;
  border-radius: var(--r-full);
}
.x:hover {
  background: var(--surface-3);
  color: var(--text);
}
.tag-input {
  width: 180px;
  flex: 0 1 180px;
  height: 28px;
}
.input.sm {
  height: 28px;
}
</style>
