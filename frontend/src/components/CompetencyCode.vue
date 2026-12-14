<script setup>
// Kod-vyn: hela trädet som en indenterad lista. Tab och Skift+Tab ändrar nivå, [Hög] först på raden sätter prioritet.
// Ändringarna visas innan de sparas, och det som tas bort måste bekräftas. Ctrl+S sparar.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { confirmDialog } from './dialogs.js'
import { describePlan, indentText, planOutline, treeToText } from '../utils/competency.js'

const props = defineProps({
  index: { type: Object, required: true },
  rootId: { type: Number, required: true },
  canEdit: { type: Boolean, default: false },
})
const emit = defineEmits(['saved', 'dirty'])

const original = ref('')
const text = ref('')
const ta = ref(null)
const gutter = ref(null)
const busy = ref(false)
const escaped = ref(false)

function reset() {
  original.value = treeToText(props.index, props.rootId)
  text.value = original.value
}
watch(() => [props.index, props.rootId], reset, { immediate: true })

const dirty = computed(() => text.value !== original.value)
watch(dirty, (d) => emit('dirty', d))

const plan = computed(() => {
  try {
    return { plan: planOutline(props.index, props.rootId, text.value) }
  } catch (e) {
    return { error: e.message }
  }
})
const lineCount = computed(() => Math.max(1, text.value.split('\n').length))

// Skriver direkt i rutan, så att markören hamnar rätt även när man skriver snabbt vidare.
function set(result) {
  if (!result) return
  const el = ta.value
  el.value = result.value
  el.setSelectionRange(result.start, result.end)
  text.value = result.value
}

function onKeydown(e) {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
    e.preventDefault()
    save()
    return
  }
  // Esc följt av Tab flyttar fokus från rutan, så att tangentbordet inte fastnar.
  if (e.key === 'Escape') {
    escaped.value = true
    return
  }
  if (!props.canEdit) return
  const el = ta.value
  if (e.key === 'Tab' && !escaped.value) {
    e.preventDefault()
    set(indentText(text.value, el.selectionStart, el.selectionEnd, e.shiftKey))
    return
  }
  escaped.value = false
  if (e.key === 'Enter' && !e.shiftKey && !e.altKey && !e.ctrlKey && !e.metaKey) {
    // En ny rad får samma indrag som raden ovanför.
    e.preventDefault()
    const v = text.value
    const start = el.selectionStart
    const lineStart = v.lastIndexOf('\n', start - 1) + 1
    const indent = v.slice(lineStart).match(/^[ \t]*/)[0]
    const pos = start + 1 + indent.length
    set({ value: v.slice(0, start) + '\n' + indent + v.slice(el.selectionEnd), start: pos, end: pos })
  }
}

async function save() {
  if (!props.canEdit || !dirty.value || busy.value) return
  if (plan.value.error) return toast(plan.value.error, { type: 'error' })
  const p = plan.value.plan
  if (p.deleted.length) {
    const names = p.deleted.slice(0, 12).map((n) => n.title).join(', ') + (p.deleted.length > 12 ? ` och ${p.deleted.length - 12} till` : '')
    const ok = await confirmDialog({
      title: `Ta bort ${p.deleted.length === 1 ? '1 område' : `${p.deleted.length} områden`}?`,
      message: `${names}. Kurser på dem tas också bort. Övriga ändringar: ${describePlan({ ...p, deleted: [] })}.`,
      confirmLabel: 'Spara och ta bort',
      danger: true,
    })
    if (!ok) return
  }
  busy.value = true
  try {
    const model = await api.put(`/api/competency/trees/${props.rootId}`, { nodes: p.nodes })
    toast(`Trädet sparades: ${describePlan(p)}.`)
    emit('saved', model)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

defineExpose({ dirty, save, focus: () => ta.value?.focus() })
</script>

<template>
  <section class="code card" aria-label="Kod-vy">
    <header class="code-head">
      <p class="small muted">
        <template v-if="canEdit">
          Ett område per rad. <kbd>Tab</kbd> drar in, <kbd>Skift</kbd>+<kbd>Tab</kbd> drar ut. <code>[Hög]</code>, <code>[Medel]</code>,
          <code>[Låg]</code> eller <code>[Ingen]</code> först på raden sätter prioritet. <kbd>Ctrl</kbd>+<kbd>S</kbd> sparar.
          <kbd>Esc</kbd> och sedan <kbd>Tab</kbd> lämnar rutan.
        </template>
        <template v-else>Trädet som text. Logga in som utbildningssamordnare för att ändra.</template>
      </p>
    </header>
    <div class="editor">
      <pre ref="gutter" class="gutter" aria-hidden="true">{{ Array.from({ length: lineCount }, (_, i) => i + 1).join('\n') }}</pre>
      <textarea
        ref="ta"
        v-model="text"
        class="text"
        spellcheck="false"
        :readonly="!canEdit"
        aria-label="Trädet som indenterad text"
        @keydown="onKeydown"
        @scroll="gutter && (gutter.scrollTop = ta.scrollTop)"
      />
    </div>
    <footer class="code-foot">
      <span v-if="plan.error" class="danger-text small" role="status">{{ plan.error }}</span>
      <span v-else class="small" :class="plan.plan.deleted.length ? 'warning-text' : 'muted'" role="status">
        {{ describePlan(plan.plan) }}
      </span>
      <span class="spacer" />
      <template v-if="canEdit">
        <button type="button" class="btn" :disabled="!dirty || busy" @click="reset">Ångra ändringarna</button>
        <button type="button" class="btn primary" :disabled="!dirty || busy || !!plan.error" @click="save">Spara</button>
      </template>
    </footer>
  </section>
</template>

<style scoped>
.code {
  display: flex;
  flex-direction: column;
  min-height: 0;
}
.code-head {
  padding: var(--sp-3) var(--sp-4) 0;
}
.code-head p {
  margin: 0;
}
kbd,
code {
  font-family: var(--mono);
  font-size: var(--fs-xs);
  padding: 0 4px;
  border-radius: var(--r-sm);
  background: var(--surface-2);
  border: 1px solid var(--border);
}
.editor {
  display: flex;
  margin: var(--sp-3) var(--sp-4);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
  height: min(70vh, 720px);
  overflow: hidden;
}
.gutter {
  margin: 0;
  padding: var(--sp-3) var(--sp-2);
  min-width: 3.2em;
  text-align: right;
  color: var(--text-faint);
  background: var(--surface-2);
  border-right: 1px solid var(--border);
  font: 13px/1.6 var(--mono);
  overflow: hidden;
  user-select: none;
}
.text {
  flex: 1;
  border: 0;
  resize: none;
  padding: var(--sp-3);
  font: 13px/1.6 var(--mono);
  color: var(--text);
  background: transparent;
  white-space: pre;
  overflow: auto;
  tab-size: 2;
}
.text:focus {
  outline: 2px solid var(--focus);
  outline-offset: -2px;
}
.code-foot {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 0 var(--sp-4) var(--sp-3);
  flex-wrap: wrap;
}
</style>
