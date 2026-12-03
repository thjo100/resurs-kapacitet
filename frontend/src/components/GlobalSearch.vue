<script setup>
// Sök i allt från toppmenyn. Ctrl K eller / flyttar hit. Pilar och Enter väljer, "Visa alla" går till /sok.
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { topHits } from '../utils/search.js'
import SearchHit from './SearchHit.vue'
import Icon from './Icon.vue'

const route = useRoute()
const router = useRouter()
const input = ref(null)
const q = ref('')
const open = ref(false)
const result = ref(null)
const loading = ref(false)
const active = ref(-1)
let timer = null
let seq = 0

const isMac = /Mac|iPhone|iPad/.test(navigator.platform)
const hits = computed(() => topHits(result.value, 5))
const hasMore = computed(() => (result.value?.total ?? 0) > hits.value.length)

watch(q, (v) => {
  clearTimeout(timer)
  active.value = -1
  if (v.trim().length < 2) {
    result.value = null
    return
  }
  timer = setTimeout(run, 180)
})

async function run() {
  const term = q.value.trim()
  const my = ++seq
  loading.value = true
  try {
    const r = await api.get(`/api/search?q=${encodeURIComponent(term)}`)
    if (my === seq) result.value = r
  } catch {
    if (my === seq) result.value = null
  } finally {
    if (my === seq) loading.value = false
  }
}

function showAll() {
  const term = q.value.trim()
  close()
  router.push({ path: '/sok', query: term ? { q: term } : {} })
}
function go(hit) {
  close()
  router.push(hit.href)
}
function close() {
  open.value = false
  active.value = -1
  input.value?.blur()
}

function onKey(e) {
  const n = hits.value.length + (hasMore.value || q.value.trim() ? 1 : 0)
  if (e.key === 'ArrowDown') {
    e.preventDefault()
    open.value = true
    active.value = n ? (active.value + 1) % n : -1
  } else if (e.key === 'ArrowUp') {
    e.preventDefault()
    active.value = n ? (active.value - 1 + n) % n : -1
  } else if (e.key === 'Enter') {
    e.preventDefault()
    if (active.value >= 0 && active.value < hits.value.length) go(hits.value[active.value])
    else showAll()
  } else if (e.key === 'Escape') {
    if (q.value) q.value = ''
    else close()
  }
}

// Ctrl K / ⌘ K och / (när man inte skriver i ett fält) flyttar fokus till sökrutan.
function onGlobalKey(e) {
  const typing = e.target.closest?.('input, textarea, select, [contenteditable="true"]')
  if (((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') || (e.key === '/' && !typing && !e.ctrlKey && !e.metaKey)) {
    e.preventDefault()
    if (window.matchMedia('(max-width: 767px)').matches) return router.push('/sok')
    input.value?.focus()
    input.value?.select()
  }
}
onMounted(() => document.addEventListener('keydown', onGlobalKey))
onBeforeUnmount(() => document.removeEventListener('keydown', onGlobalKey))

// På sök-sidan följer rutan sidans sökning; annars töms den när man navigerat.
watch(
  () => route.fullPath,
  () => {
    open.value = false
    if (route.name !== 'search') q.value = ''
  },
)

function onBlur(e) {
  if (!e.currentTarget.contains(e.relatedTarget)) open.value = false
}
const activeId = computed(() => (active.value >= 0 ? `gs-opt-${active.value}` : undefined))
</script>

<template>
  <div class="gsearch" @focusout="onBlur">
    <RouterLink to="/sok" class="btn ghost icon gs-mobile" aria-label="Sök"><Icon name="search" /></RouterLink>
    <div class="gs-box">
      <Icon name="search" :size="16" class="gs-ico" />
      <input
        ref="input"
        v-model="q"
        class="gs-input"
        type="search"
        placeholder="Sök personer, team, applikationer, uppdrag, tidkoder …"
        aria-label="Sök i allt"
        role="combobox"
        aria-autocomplete="list"
        aria-controls="gs-list"
        :aria-expanded="open && q.trim().length >= 2"
        :aria-activedescendant="activeId"
        autocomplete="off"
        @focus="open = true"
        @keydown="onKey"
      />
      <span v-if="loading" class="gs-spin" aria-hidden="true" />
      <kbd v-else-if="!q">{{ isMac ? '⌘' : 'Ctrl' }} K</kbd>
    </div>
    <Transition name="pop">
      <div v-if="open && q.trim().length >= 2 && result" id="gs-list" class="gs-pop" role="listbox" aria-label="Sökträffar">
        <p v-if="!hits.length" class="gs-empty muted">Inga träffar för ”{{ q.trim() }}”.</p>
        <div v-for="(h, i) in hits" :id="`gs-opt-${i}`" :key="`${h.type}-${h.id ?? h.title}`" role="option" :aria-selected="active === i" @mousedown.prevent @click.prevent="go(h)" @mouseenter="active = i">
          <SearchHit :hit="h" :q="q.trim()" :active="active === i" :link="false" compact show-type />
        </div>
        <button
          :id="`gs-opt-${hits.length}`"
          type="button"
          role="option"
          class="gs-all"
          :class="{ active: active === hits.length }"
          :aria-selected="active === hits.length"
          @mousedown.prevent
          @click="showAll"
        >
          <Icon name="search" :size="14" />
          {{ result.total ? `Visa alla ${result.total} träffar` : 'Öppna sökningen' }}
          <span class="spacer" />
          <kbd>Enter</kbd>
        </button>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.gsearch {
  position: relative;
  flex: 0 1 420px;
  min-width: 0;
  margin-left: var(--sp-2);
}
.gs-box {
  display: flex;
  align-items: center;
  gap: 8px;
  height: 34px;
  padding: 0 8px 0 10px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface-2);
  transition:
    border-color var(--dur-1),
    box-shadow var(--dur-1),
    background var(--dur-1);
}
.gs-box:hover {
  border-color: var(--border-strong);
}
.gs-box:focus-within {
  background: var(--surface);
  border-color: var(--accent);
  box-shadow: 0 0 0 3px var(--accent-soft);
}
.gs-ico {
  flex: none;
  color: var(--text-muted);
}
.gs-input {
  flex: 1;
  min-width: 0;
  height: 100%;
  border: 0;
  outline: none;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: var(--fs-table);
}
.gs-input::-webkit-search-cancel-button {
  cursor: pointer;
}
.gs-spin {
  flex: none;
  width: 12px;
  height: 12px;
  border-radius: 50%;
  border: 2px solid var(--border-strong);
  border-top-color: var(--accent);
  animation: gs-spin 0.7s linear infinite;
}
@keyframes gs-spin {
  to {
    transform: rotate(360deg);
  }
}
.gs-pop {
  position: absolute;
  left: 0;
  right: 0;
  top: calc(100% + 6px);
  min-width: 360px;
  z-index: 70;
  padding: 6px;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-3);
}
.gs-empty {
  padding: 12px;
}
.gs-all {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  margin-top: 4px;
  padding: 10px 12px;
  border: 0;
  border-top: 1px solid var(--border);
  border-radius: 0 0 var(--r-md) var(--r-md);
  background: transparent;
  color: var(--accent);
  font: inherit;
  font-weight: 600;
  cursor: pointer;
  text-align: left;
}
.gs-all:hover,
.gs-all.active {
  background: var(--surface-2);
}
.gs-mobile {
  display: none;
}
.pop-enter-active,
.pop-leave-active {
  transition:
    opacity var(--dur-2) var(--ease-out),
    transform var(--dur-2) var(--ease-out);
}
.pop-enter-from,
.pop-leave-to {
  opacity: 0;
  transform: translateY(-4px);
}
@media (max-width: 767px) {
  .gsearch {
    flex: none;
    margin-left: 0;
  }
  .gs-box,
  .gs-pop {
    display: none;
  }
  .gs-mobile {
    display: inline-flex;
  }
}
</style>
