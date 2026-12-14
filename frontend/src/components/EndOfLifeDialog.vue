<script setup>
// Dialogen Koppla (v1.24): välj produkt och version på endoflife.date för ett värde i ett applikationsfält. Datumet
// hämtas direkt när värdet kopplas. Servern hämtar åt webbläsaren, som aldrig pratar med endoflife.date själv.
import { computed, onMounted, ref, watch } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { monthText } from '../utils/lifecycle.js'
import { matchRelease } from '../utils/endoflife.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import LifecycleChip from './LifecycleChip.vue'

const props = defineProps({
  // Värdet: { id, value, eolProduct, eolRelease, eolRef }
  option: { type: Object, required: true },
  // Fältet: { id, name, eolProduct }
  field: { type: Object, required: true },
})
const emit = defineEmits(['close', 'saved'])

const label = computed(() => (/^[0-9]/.test(props.option.value) ? `${props.field.name} ${props.option.value}` : props.option.value))
const query = ref('')
const products = ref([])
const suggested = ref([])
const listError = ref(null)
const product = ref(null)
const detail = ref(null)
const detailError = ref(null)
const release = ref('')
const busy = ref(false)
const loading = ref(false)

const [refProduct, refRelease] = (props.option.eolRef ?? '').split(' ')

async function search() {
  try {
    const res = await api.get(`/api/applications/endoflife/products?q=${encodeURIComponent(query.value)}&value=${encodeURIComponent(props.option.value)}`)
    products.value = res.products
    suggested.value = res.suggested
    listError.value = res.error
  } catch (e) {
    listError.value = e.message
  }
}
let timer = null
watch(query, () => {
  clearTimeout(timer)
  timer = setTimeout(search, 200)
})

async function choose(name, wantedRelease = null) {
  product.value = name
  detail.value = null
  detailError.value = null
  loading.value = true
  try {
    detail.value = await api.get(`/api/applications/endoflife/products/${encodeURIComponent(name)}`)
    const guess = wantedRelease ?? (name === refProduct ? refRelease : null)
    release.value = (guess && matchRelease(detail.value.releases, guess)?.name) ?? detail.value.releases[0]?.name ?? ''
  } catch (e) {
    detailError.value = e.message
  } finally {
    loading.value = false
  }
}

onMounted(async () => {
  await search()
  const start = refProduct || suggested.value[0]?.product
  if (start) choose(start, refRelease || suggested.value[0]?.release)
})

const chosen = computed(() => detail.value?.releases.find((r) => r.name === release.value) ?? null)
const fmt = (d) => {
  if (!d) return '–'
  const [y, m, day] = d.split('-').map(Number)
  return `${day} ${monthText(d).split(' ')[0]} ${y}`
}

async function link() {
  if (!product.value) return
  busy.value = true
  try {
    const res = await api.post('/api/applications/endoflife/link', { optionId: props.option.id, product: product.value, release: release.value || null })
    if (res.message) toast(res.message, { type: 'error' })
    else toast(`${label.value} följer nu ${product.value} ${release.value} på endoflife.date.`, { type: 'success' })
    emit('saved', res.field)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function unlink() {
  busy.value = true
  try {
    const res = await api.post('/api/applications/endoflife/link', { optionId: props.option.id, product: '' })
    toast(`${label.value} följer inte längre endoflife.date. Datumet sätts för hand.`)
    emit('saved', res.field)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Modal :title="`Koppla ${label} till endoflife.date`" subtitle="Datumet hämtas nu och sedan varje gång någon trycker Hämta. Du kan alltid ta över det för hand." width="640px" @close="emit('close')">
    <div class="eol-dlg">
      <div class="stack tight">
        <label class="field">
          <span>Produkt på endoflife.date</span>
          <input v-model="query" class="input" placeholder="Sök, t.ex. vue eller node" autocomplete="off" />
        </label>
        <p v-if="listError" class="notice warn small"><Icon name="alert" :size="14" class="icon" /> {{ listError }}</p>
        <div v-if="suggested.length && !query" class="faint xs">Förslag utifrån värdets namn</div>
        <ul class="p-list" role="listbox" aria-label="Produkter">
          <li v-for="s in query ? [] : suggested" :key="`s-${s.product}`">
            <button type="button" class="p-item" :aria-selected="product === s.product" @click="choose(s.product, s.release)">
              <strong>{{ s.text }}</strong><span class="faint xs">förslag</span>
            </button>
          </li>
          <li v-for="p in products" :key="p.name">
            <button type="button" class="p-item" :aria-selected="product === p.name" @click="choose(p.name)">
              <span>{{ p.label }}</span><span class="faint xs mono">{{ p.name }}</span>
            </button>
          </li>
          <li v-if="!products.length && query" class="faint small p-empty">Ingen produkt heter så på endoflife.date.</li>
        </ul>
      </div>

      <div class="stack tight">
        <div v-if="loading" class="skeleton" style="height: 120px" />
        <p v-else-if="detailError" class="notice bad small"><Icon name="alert" :size="14" class="icon" /> {{ detailError }}</p>
        <template v-else-if="detail">
          <label class="field">
            <span>Version</span>
            <select v-model="release" class="input">
              <option v-for="r in detail.releases" :key="r.name" :value="r.name">{{ r.label && r.label !== r.name ? `${r.label} (${r.name})` : r.name }}{{ r.isLts ? ' · LTS' : '' }} – {{ r.text }}</option>
            </select>
          </label>
          <dl v-if="chosen" class="facts small">
            <dt>Livscykel i dag</dt>
            <dd><LifecycleChip :value="chosen.text" :lifecycle="chosen.effective" /></dd>
            <dt>Släppt</dt>
            <dd>{{ fmt(chosen.releaseDate) }}</dd>
            <dt>LTS</dt>
            <dd>{{ chosen.isLts ? 'Ja' : 'Nej' }}</dd>
            <dt v-if="chosen.eoasFrom">Aktiv support till</dt>
            <dd v-if="chosen.eoasFrom">{{ fmt(chosen.eoasFrom) }}</dd>
            <dt>Support upphör</dt>
            <dd>{{ fmt(chosen.eolFrom) }}</dd>
          </dl>
          <p v-if="chosen && !chosen.eolFrom && !chosen.isEol" class="faint xs">
            endoflife.date anger inget slutdatum för den här versionen. Kopplingen sparas, och datumet fylls i när det finns. Tills dess gäller
            livscykeln du sätter för hand.
          </p>
          <p v-if="detail.error" class="faint xs">{{ detail.error }} Visar svaret från senaste hämtningen.</p>
          <a class="xs" :href="`https://endoflife.date/${detail.name}`" target="_blank" rel="noopener noreferrer">
            Öppna på endoflife.date <Icon name="external" :size="12" />
          </a>
        </template>
        <p v-else class="faint small">Välj en produkt.</p>
      </div>
    </div>
    <template #footer>
      <button v-if="option.eolRef || option.eolProduct" type="button" class="btn ghost" :disabled="busy" @click="unlink">Ta bort kopplingen</button>
      <span class="spacer" />
      <button type="button" class="btn" @click="emit('close')">Avbryt</button>
      <button type="button" class="btn primary" :disabled="busy || !product || !detail" @click="link">Koppla</button>
    </template>
  </Modal>
</template>

<style scoped>
.eol-dlg {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.2fr);
  gap: var(--sp-4);
}
.p-list {
  list-style: none;
  margin: 0;
  padding: 0;
  max-height: 260px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.p-item {
  width: 100%;
  display: flex;
  justify-content: space-between;
  gap: var(--sp-2);
  padding: 6px 10px;
  border: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.p-item:hover {
  background: var(--surface-2);
}
.p-item[aria-selected='true'] {
  background: var(--accent-soft);
}
.p-empty {
  padding: 8px 10px;
}
.mono {
  font-family: var(--mono);
}
.facts {
  display: grid;
  grid-template-columns: auto minmax(0, 1fr);
  gap: 4px var(--sp-3);
  margin: 0;
}
.facts dt {
  color: var(--text-muted);
}
.facts dd {
  margin: 0;
}
@media (max-width: 640px) {
  .eol-dlg {
    grid-template-columns: 1fr;
  }
}
</style>
