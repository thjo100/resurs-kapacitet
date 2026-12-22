<script setup>
// Enkel textredigerare för "Om mig": fet, kursiv, rubrik, stycke, listor, citat och länkar.
// Inklistrad text (Word, Teams, webben) rensas till samma tillåtna formatering som servern sparar.
// Med uploadImage (v1.38, info från funktionschefen) finns också Bild: filen laddas upp och visas i texten.
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import Icon from './Icon.vue'
import { escapeHtml, safeHref, sanitizeHtml } from '../utils/richtext.js'

const props = defineProps({
  modelValue: { type: String, default: '' },
  label: { type: String, default: 'Text' },
  placeholder: { type: String, default: '' },
  /** Laddar upp en bild (File) och ger adressen. Utan den finns ingen bildknapp, och bilder tas bort. */
  uploadImage: { type: Function, default: null },
})
const emit = defineEmits(['update:modelValue'])

const el = ref(null)
const state = ref({ bold: false, italic: false })
const linkOpen = ref(false)
const linkUrl = ref('')
const linkInput = ref(null)
let savedRange = null
const fileInput = ref(null)
const uploading = ref(false)
const clean = (html) => sanitizeHtml(html, { allowImages: !!props.uploadImage })

onMounted(() => {
  el.value.innerHTML = clean(props.modelValue)
  document.addEventListener('selectionchange', updateState)
})
onBeforeUnmount(() => document.removeEventListener('selectionchange', updateState))

watch(
  () => props.modelValue,
  (v) => {
    if (el.value && v !== el.value.innerHTML) el.value.innerHTML = clean(v)
  },
)

function emitValue() {
  const html = el.value.innerHTML
  emit('update:modelValue', el.value.textContent.trim() || el.value.querySelector('img') ? html : '')
}

function inEditor() {
  const sel = window.getSelection()
  return sel?.rangeCount && el.value?.contains(sel.getRangeAt(0).commonAncestorContainer)
}

function updateState() {
  if (!inEditor()) return
  state.value = { bold: document.queryCommandState('bold'), italic: document.queryCommandState('italic') }
}

function exec(cmd, arg = null) {
  el.value.focus()
  document.execCommand('styleWithCSS', false, false)
  document.execCommand('defaultParagraphSeparator', false, 'p')
  document.execCommand(cmd, false, arg)
  emitValue()
  updateState()
}

const block = (tag) => exec('formatBlock', `<${tag}>`)

function openLink() {
  const sel = window.getSelection()
  savedRange = inEditor() ? sel.getRangeAt(0).cloneRange() : null
  const a = savedRange && closestLink(savedRange.commonAncestorContainer)
  linkUrl.value = a?.getAttribute('href') ?? 'https://'
  linkOpen.value = true
  nextTick(() => linkInput.value?.select())
}

function closestLink(node) {
  for (let n = node; n && n !== el.value; n = n.parentNode) if (n.nodeName === 'A') return n
  return null
}

function applyLink() {
  const href = safeHref(linkUrl.value.trim())
  el.value.focus()
  const sel = window.getSelection()
  if (savedRange) {
    sel.removeAllRanges()
    sel.addRange(savedRange)
  }
  if (!href) {
    if (!linkUrl.value.trim() || linkUrl.value.trim() === 'https://') exec('unlink')
    linkOpen.value = false
    return
  }
  if (sel.rangeCount && !sel.getRangeAt(0).collapsed) exec('createLink', href)
  else exec('insertHTML', `<a href="${escapeHtml(href)}">${escapeHtml(href)}</a>&nbsp;`)
  linkOpen.value = false
}

function openImage() {
  const sel = window.getSelection()
  savedRange = inEditor() ? sel.getRangeAt(0).cloneRange() : null
  fileInput.value?.click()
}

async function insertImage(file) {
  if (!file || !props.uploadImage) return
  uploading.value = true
  try {
    const url = await props.uploadImage(file)
    if (!url) return
    el.value.focus()
    const sel = window.getSelection()
    if (savedRange) {
      sel.removeAllRanges()
      sel.addRange(savedRange)
    }
    exec('insertHTML', `<img src="${escapeHtml(url)}" alt=""><p><br></p>`)
  } finally {
    uploading.value = false
    savedRange = null
  }
}

function onFile(e) {
  const file = e.target.files?.[0]
  e.target.value = ''
  insertImage(file)
}

function onPaste(e) {
  const data = e.clipboardData
  if (!data) return
  e.preventDefault()
  // En inklistrad bild (t.ex. en skärmdump) laddas upp som om den valts med Bild.
  const image = props.uploadImage && [...(data.files ?? [])].find((f) => f.type.startsWith('image/'))
  if (image) {
    savedRange = inEditor() ? window.getSelection().getRangeAt(0).cloneRange() : null
    insertImage(image)
    return
  }
  const html = data.getData('text/html')
  let cleaned = html ? sanitizeHtml(html) : ''
  if (!cleaned) {
    const text = data.getData('text/plain')
    if (!text) return
    // Vanlig text: stycken vid tomma rader, annars radbrytningar.
    cleaned = text
      .replace(/\r\n?/g, '\n')
      .split(/\n{2,}/)
      .map((p) => `<p>${escapeHtml(p).replace(/\n/g, '<br>')}</p>`)
      .join('')
  }
  document.execCommand('insertHTML', false, cleaned)
  emitValue()
}

const allTools = [
  { key: 'b', label: 'Fet (Ctrl+B)', text: 'B', run: () => exec('bold'), state: 'bold' },
  { key: 'i', label: 'Kursiv (Ctrl+I)', text: 'I', italic: true, run: () => exec('italic'), state: 'italic' },
  { sep: true },
  { key: 'h', label: 'Rubrik', text: 'H', run: () => block('h3') },
  { key: 'p', label: 'Vanlig text', text: '¶', run: () => block('p') },
  { sep: true },
  { key: 'ul', label: 'Punktlista', icon: 'list', run: () => exec('insertUnorderedList') },
  { key: 'ol', label: 'Numrerad lista', text: '1.', run: () => exec('insertOrderedList') },
  { key: 'q', label: 'Citat', text: '”', run: () => block('blockquote') },
  { key: 'a', label: 'Länk', icon: 'link', run: openLink },
  { key: 'img', label: 'Bild', icon: 'image', run: openImage, images: true },
  { sep: true },
  { key: 'u', label: 'Ångra (Ctrl+Z)', icon: 'undo', run: () => exec('undo') },
]
const tools = computed(() => allTools.filter((t) => !t.images || props.uploadImage))
</script>

<template>
  <div class="rte">
    <div class="rte-bar" role="toolbar" :aria-label="`Formatering för ${label}`">
      <template v-for="(t, i) in tools" :key="t.key ?? `s${i}`">
        <span v-if="t.sep" class="rte-sep" aria-hidden="true" />
        <button
          v-else
          type="button"
          :title="t.label"
          :aria-label="t.label"
          :aria-pressed="t.state ? state[t.state] : undefined"
          @mousedown.prevent
          @click="t.run"
        >
          <Icon v-if="t.icon" :name="t.icon" :size="16" />
          <span v-else :class="{ it: t.italic }">{{ t.text }}</span>
        </button>
      </template>
    </div>
    <form v-if="linkOpen" class="rte-link" @submit.prevent="applyLink">
      <label class="sr-only" for="rte-link-url">Länkens adress</label>
      <input id="rte-link-url" ref="linkInput" v-model="linkUrl" class="input" placeholder="https://" @keydown.esc="linkOpen = false" />
      <button class="btn sm primary" type="submit">Lägg till länk</button>
      <button class="btn sm ghost" type="button" @click="linkOpen = false">Avbryt</button>
    </form>
    <input v-if="uploadImage" ref="fileInput" type="file" accept="image/png,image/jpeg,image/webp,image/gif" hidden @change="onFile" />
    <p v-if="uploading" class="rte-uploading small muted">Laddar upp bilden …</p>
    <div
      ref="el"
      class="rte-body rich"
      contenteditable="true"
      role="textbox"
      aria-multiline="true"
      :aria-label="label"
      :data-placeholder="placeholder"
      @input="emitValue"
      @paste="onPaste"
      @keyup="updateState"
    />
  </div>
</template>

<style scoped>
.rte {
  border: 1px solid var(--border-strong);
  border-radius: var(--r-md);
  background: var(--surface);
}
.rte:focus-within {
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.rte-bar {
  display: flex;
  flex-wrap: wrap;
  gap: 2px;
  padding: 4px;
  border-bottom: 1px solid var(--border);
  background: var(--surface-2);
  border-radius: var(--r-md) var(--r-md) 0 0;
}
.rte-bar button {
  width: 34px;
  height: 30px;
  display: grid;
  place-items: center;
  border: 0;
  border-radius: var(--r-sm);
  background: transparent;
  color: var(--text);
  font: inherit;
  font-weight: 700;
  cursor: pointer;
}
.rte-bar button:hover {
  background: var(--surface-3);
}
.rte-bar button[aria-pressed='true'] {
  background: var(--accent-soft);
  color: var(--accent);
}
.it {
  font-style: italic;
  font-family: Georgia, serif;
}
.rte-sep {
  width: 1px;
  margin: 4px;
  background: var(--border-strong);
}
.rte-link {
  display: flex;
  gap: var(--sp-2);
  align-items: center;
  padding: var(--sp-2);
  border-bottom: 1px solid var(--border);
}
.rte-body {
  min-height: 210px;
  padding: 12px 14px;
  outline: none;
  overflow-wrap: anywhere;
}
.rte-body :deep(img) {
  max-width: 100%;
  max-height: 360px;
  border-radius: var(--r-sm);
  display: block;
  margin: var(--sp-2) 0;
}
.rte-uploading {
  margin: 0;
  padding: var(--sp-2) 14px 0;
}
.rte-body:empty::before {
  content: attr(data-placeholder);
  color: var(--text-faint);
}
</style>
