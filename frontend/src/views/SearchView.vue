<script setup>
// Sök i allt (/sok?q=…&typ=…): träffar grupperade efter typ, namn först, sedan fält, sist fritext.
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { store } from '../store.js'
import SearchHit from '../components/SearchHit.vue'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()
const input = ref(null)
const q = ref(String(route.query.q ?? ''))
const tab = ref(String(route.query.typ ?? 'alla'))
const result = ref(null)
const loading = ref(false)
let timer = null
let seq = 0

async function run() {
  const term = q.value.trim()
  if (term.length < 2) {
    result.value = null
    return
  }
  const my = ++seq
  loading.value = true
  try {
    const r = await api.get(`/api/search?q=${encodeURIComponent(term)}`)
    if (my === seq) result.value = r
  } finally {
    if (my === seq) loading.value = false
  }
}

function sync() {
  const query = { q: q.value.trim() || undefined, typ: tab.value !== 'alla' ? tab.value : undefined }
  if (query.q !== route.query.q || query.typ !== route.query.typ) router.replace({ query })
}

watch(q, () => {
  clearTimeout(timer)
  timer = setTimeout(() => {
    sync()
    run()
  }, 200)
})
watch(tab, sync)
watch(
  () => route.query,
  (qq) => {
    if (route.name !== 'search') return
    if ((qq.q ?? '') !== q.value.trim()) q.value = String(qq.q ?? '')
    tab.value = String(qq.typ ?? 'alla')
  },
)
onMounted(async () => {
  run()
  await nextTick()
  input.value?.focus()
})

const groups = computed(() => result.value?.groups ?? [])
const tabs = computed(() => [{ key: 'alla', label: 'Alla', total: result.value?.total ?? 0 }, ...groups.value.map((g) => ({ key: g.key, label: g.label, total: g.total }))])
const shown = computed(() => (tab.value === 'alla' ? groups.value : groups.value.filter((g) => g.key === tab.value)))
const perGroup = computed(() => (tab.value === 'alla' ? 3 : Infinity))

// Exempel att prova, hämtade ur den egna datan.
const examples = computed(() => {
  const p = store.planning
  if (!p) return []
  const person = p.resources.find((r) => r.isActive)?.name.split(' ')[0]
  const app = (p.applications ?? []).find((a) => a.isActive)?.name
  const code = p.assignments.flatMap((a) => a.timeCodes ?? [])[0]
  return [person, p.teams[0]?.name, app, p.assignments.find((a) => a.status === 'Pagaende')?.name, code?.text].filter(Boolean)
})
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Sök</h1>
        <p class="sub">Personer, kontaktpersoner, team, applikationer, uppdrag, tidkoder, objekt, kompetenser, fokusområden, områden i kompetensmatrisen och kurser.</p>
      </div>
    </div>

    <div class="cols-21">
      <div class="col">
        <label class="bigsearch">
          <Icon name="search" :size="20" />
          <span class="sr-only">Sök i allt</span>
          <input ref="input" v-model="q" type="search" placeholder="Sök på namn, kompetens, tidkod, teknik, beställare …" autocomplete="off" />
          <span v-if="loading" class="bs-spin" aria-hidden="true" />
        </label>

        <div v-if="examples.length && !q.trim()" class="row wrap">
          <span class="muted small">Prova:</span>
          <button v-for="e in examples" :key="e" type="button" class="chip" @click="q = e">{{ e }}</button>
        </div>

        <template v-if="result">
          <nav class="tabs" role="tablist" aria-label="Typ av träff">
            <button v-for="t in tabs" :key="t.key" type="button" role="tab" class="tab" :aria-selected="tab === t.key" @click="tab = t.key">
              {{ t.label }} <span class="chip">{{ t.total }}</span>
            </button>
          </nav>

          <div v-if="!result.total" class="card empty">
            <Icon name="search" :size="28" />
            <h3>Inga träffar för ”{{ result.query }}”</h3>
            <p>Prova ett kortare ord, en del av ett namn eller en kompetens.</p>
          </div>

          <section v-for="g in shown" :key="g.key" class="card grp">
            <header class="grp-head">
              {{ g.label }} <span class="chip">{{ g.total }}</span>
            </header>
            <SearchHit v-for="h in g.items.slice(0, perGroup)" :key="`${h.type}-${h.id ?? h.title}`" :hit="h" :q="result.query" />
            <button v-if="g.items.length > perGroup" type="button" class="grp-more" @click="tab = g.key">
              Visa alla {{ g.total }} {{ g.label.toLowerCase() }} <Icon name="arrow-right" :size="14" />
            </button>
          </section>
        </template>
        <p v-else-if="q.trim().length === 1" class="muted small">Skriv minst två tecken.</p>
      </div>

      <aside class="col">
        <section class="card">
          <header class="card-head"><h2>Så fungerar sökningen</h2></header>
          <div class="card-body stack help">
            <p>Du hittar personer, kontaktpersoner (objektägare, beställare och applikationernas kontakter), team, applikationer, uppdrag, objekt, kompetenser, fokusområden, områden i kompetensmatrisen och kurser. En kompetens eller ett fokusområde leder till Utvecklare med alla som har det, ett område eller en kurs till kompetensmatrisen.</p>
            <ol>
              <li><strong>Namn först.</strong> Exakt namn, sedan början av namnet och sist en del av det.</li>
              <li><strong>Sedan fält.</strong> Tidkoder, teknik, kompetenser, fokusområden, roller, objekt, beställare och teamets adress.</li>
              <li><strong>Sist fritext.</strong> Om mig, Om oss och beskrivningar.</li>
            </ol>
            <p class="muted small">Du ser bara det du har behörighet till. Det en person har dolt på sin sida söks inte.</p>
            <p class="muted small">Tidkoder hittas med eller utan punkter: 71420 3120 0418 eller 71420 · 3120 · 0418.</p>
            <p class="muted small"><kbd>Ctrl K</kbd> eller <kbd>/</kbd> öppnar sökningen var du än är.</p>
          </div>
        </section>
      </aside>
    </div>
  </div>
</template>

<style scoped>
.bigsearch {
  display: flex;
  align-items: center;
  gap: 10px;
  height: 52px;
  padding: 0 14px;
  border: 2px solid var(--accent);
  border-radius: var(--r-lg);
  background: var(--surface);
  box-shadow: var(--sh-2);
  color: var(--text-muted);
}
.bigsearch input {
  flex: 1;
  min-width: 0;
  border: 0;
  outline: none;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 18px;
}
.bs-spin {
  width: 14px;
  height: 14px;
  border-radius: 50%;
  border: 2px solid var(--border-strong);
  border-top-color: var(--accent);
  animation: bs-spin 0.7s linear infinite;
}
@keyframes bs-spin {
  to {
    transform: rotate(360deg);
  }
}
.tabs {
  display: flex;
  gap: 2px;
  border-bottom: 1px solid var(--border);
  overflow-x: auto;
  scrollbar-width: none;
}
.tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 10px 14px;
  border: 0;
  border-bottom: 2px solid transparent;
  margin-bottom: -1px;
  background: transparent;
  color: var(--text-muted);
  font: inherit;
  font-weight: 600;
  white-space: nowrap;
  cursor: pointer;
}
.tab:hover {
  color: var(--text);
}
.tab[aria-selected='true'] {
  color: var(--accent);
  border-bottom-color: var(--accent);
}
.grp {
  overflow: hidden;
}
.grp-head {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 10px var(--sp-4);
  background: var(--surface-2);
  border-bottom: 1px solid var(--border);
  font-size: var(--fs-sm);
  font-weight: 700;
  color: var(--text-muted);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.grp-head .chip {
  text-transform: none;
  letter-spacing: 0;
}
.grp :deep(.hit:last-child) {
  border-bottom: 0;
}
.grp-more {
  display: flex;
  align-items: center;
  gap: 6px;
  width: 100%;
  padding: 10px var(--sp-4);
  border: 0;
  background: transparent;
  color: var(--accent);
  font: inherit;
  font-weight: 600;
  cursor: pointer;
  text-align: left;
}
.grp-more:hover {
  background: var(--surface-2);
}
.help ol {
  margin: 0;
  padding-left: 20px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}
</style>
