<script setup>
// Admin › Applikationsfält: fälten i applikationsregistret (t.ex. Ramverk, Node-version), värdena i listfälten
// och livscykeln för varje värde (v1.9): Aktuell, Utgående eller Ej supporterad och när supporten upphör.
// v1.24: livscykeln kan hämtas från endoflife.date. Knappen Hämta, sammanfattningen efteråt, kortet Ändrat på
// endoflife.date, fältets produkt, kolumnen Källa och länken till Se över värden.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError, loadPlanning, store } from '../store.js'
import { confirmDialog } from './dialogs.js'
import { LIFECYCLES, describeLifecycle, effectiveLifecycle, optionLabel } from '../utils/lifecycle.js'
import { KIND_NAMES, syncShort, whenText, daysSince } from '../utils/endoflife.js'
import Icon from './Icon.vue'
import LifecycleChip from './LifecycleChip.vue'
import Expander from './Expander.vue'
import EndOfLifeDialog from './EndOfLifeDialog.vue'

const TYPES = [
  { value: 'Lista', label: 'Lista', hint: 'Välj bland värden, nya värden läggs till' },
  { value: 'Text', label: 'Text', hint: 'Fri text' },
  { value: 'Lank', label: 'Länk', hint: 'Webbadress' },
]
const typeLabel = (t) => TYPES.find((x) => x.value === t)?.label ?? t

const fields = ref(null)
const selectedId = ref(null)
const form = reactive({ name: '', type: 'Lista', showInTable: true, multiple: false, eolProduct: '', options: [] })
const busy = ref(false)
let keySeq = 0

async function load(selectId = selectedId.value) {
  try {
    fields.value = await api.get('/api/applications/fields')
    loadStatus()
    const f = fields.value.find((x) => x.id === selectId) ?? fields.value[0]
    if (f) select(f)
    else selectedId.value = 'new'
  } catch (e) {
    toastError(e)
  }
}
load()

const selected = computed(() => fields.value?.find((f) => f.id === selectedId.value) ?? null)
function select(f) {
  selectedId.value = f.id
  Object.assign(form, {
    name: f.name,
    type: f.type,
    showInTable: f.showInTable,
    multiple: !!f.multiple,
    eolProduct: f.eolProduct ?? '',
    options: f.options.map((o) => ({
      key: ++keySeq,
      id: o.id,
      value: o.value,
      used: o.used,
      lifecycle: o.lifecycle ?? 'Aktuell',
      supportEndsOn: o.supportEndsOn ?? '',
    })),
  })
}
function startNew() {
  selectedId.value = 'new'
  Object.assign(form, { name: '', type: 'Lista', showInTable: true, multiple: false, eolProduct: '', options: [newOption()] })
}
const newOption = () => ({ key: ++keySeq, id: null, value: '', used: 0, lifecycle: 'Aktuell', supportEndsOn: '' })
const addOption = () => form.options.push(newOption())

// Livscykeln som gäller i dag, när den skiljer sig från den som är vald (supportslutet gör den strängare).
function effectiveNote(o) {
  const eff = effectiveLifecycle(o.lifecycle, o.supportEndsOn || null)
  return eff !== o.lifecycle ? { lifecycle: eff, text: describeLifecycle(eff, o.supportEndsOn || null) } : null
}
// Antal värden som inte längre supporteras, för listan med fält.
const badCount = (f) => (f.options ?? []).filter((o) => o.effective === 'EjSupporterad').length

async function save() {
  if (!form.name.trim()) return toast('Fältet behöver en etikett.', { type: 'error' })
  busy.value = true
  try {
    const body = {
      name: form.name,
      type: form.type,
      showInTable: form.showInTable,
      // Flera värden per applikation (v1.31), bara för listor.
      multiple: form.type === 'Lista' && form.multiple,
      // Fältets produkt på endoflife.date (v1.24). Tom text tar bort den.
      eolProduct: selectedId.value !== 'new' && form.type === 'Lista' ? form.eolProduct.trim() : null,
      // Byter ett textfält till lista skickas inga värden: servern gör de värden som redan finns till listans värden.
      options:
        form.type === 'Lista' && (selectedId.value === 'new' || selected.value?.type === 'Lista')
          ? form.options
              .filter((o) => o.value.trim())
              .map((o) => ({ id: o.id, value: o.value, lifecycle: o.lifecycle, supportEndsOn: o.supportEndsOn || null }))
          : null,
    }
    const saved = selectedId.value === 'new' ? await api.post('/api/applications/fields', body) : await api.put(`/api/applications/fields/${selectedId.value}`, body)
    toast(selectedId.value === 'new' ? `Fältet ${saved.name} lades till.` : 'Fältet är sparat.', { type: 'success' })
    await load(saved.id)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

// ---------- endoflife.date (v1.24) ----------
const status = ref(null)
const syncing = ref(false)
const lastResult = ref(null)
const showDetails = ref(false)
async function loadStatus() {
  try {
    status.value = await api.get('/api/applications/endoflife/status')
  } catch {
    status.value = null
  }
}
async function sync() {
  syncing.value = true
  try {
    status.value = await api.post('/api/applications/endoflife/sync')
    lastResult.value = status.value.lastResult
    showDetails.value = true
    const r = lastResult.value
    toast(`Hämtningen är klar: ${syncShort(r)}.`, { type: r.failed && r.failed === r.checked ? 'error' : 'success' })
    await load(selectedId.value)
  } catch (e) {
    toastError(e)
  } finally {
    syncing.value = false
  }
}
const fetchText = computed(() => {
  const s = status.value
  if (!s?.lastRun) return 'Ingen har hämtat än'
  return `Senast hämtat ${whenText(s.lastRun)} av ${s.lastRunBy ?? 'okänd'}: ${syncShort(s.lastResult)}`
})
const staleDays = computed(() => daysSince(status.value?.lastRun))
// Resultatet som visas: det senaste i den här vyn, annars det sparade.
const result = computed(() => lastResult.value ?? status.value?.lastResult ?? null)
const allFailed = computed(() => result.value && result.value.checked > 0 && result.value.failed === result.value.checked)
const fmtDate = (d) => {
  if (!d) return 'inget datum'
  const [y, m, day] = d.split('-').map(Number)
  return `${day} ${['jan', 'feb', 'mar', 'apr', 'maj', 'jun', 'jul', 'aug', 'sep', 'okt', 'nov', 'dec'][m - 1]} ${y}`
}

// Värden där endoflife.date har ändrat datumet sedan admin tittade senast.
const changed = computed(() =>
  (fields.value ?? []).flatMap((f) => (f.options ?? []).filter((o) => o.eolChangedAt && !o.eolPaused).map((o) => ({ f, o, label: optionLabel(f.name, o.value) }))),
)
async function keep(x) {
  try {
    await api.post(`/api/applications/endoflife/keep/${x.o.id}`)
    toast(`${x.label} behåller ${fmtDate(x.o.eolPreviousEndsOn)} och hämtas inte längre.`)
    await load(selectedId.value)
  } catch (e) {
    toastError(e)
  }
}
async function seen(x) {
  try {
    await api.post(`/api/applications/endoflife/seen/${x.o.id}`)
    await load(selectedId.value)
  } catch (e) {
    toastError(e)
  }
}

// Kolumnen Källa: värdet som det ser ut på servern.
const dtoOf = (o) => (o.id ? selected.value?.options.find((x) => x.id === o.id) : null) ?? null
const issueCount = (f) => (f.options ?? []).filter((o) => o.issue).length
const dialog = ref(null)
function openLink(o) {
  const dto = dtoOf(o)
  if (dto) dialog.value = { option: dto, field: selected.value }
}
async function relink(o) {
  const dto = dtoOf(o)
  if (!dto) return
  try {
    const res = await api.post('/api/applications/endoflife/link', { optionId: dto.id, product: dto.eolProduct ?? selected.value.eolProduct, release: dto.eolRelease })
    toast(res.message ?? `${optionLabel(selected.value.name, dto.value)} hämtas från endoflife.date igen.`, { type: res.message ? 'error' : 'success' })
    await load(selectedId.value)
  } catch (e) {
    toastError(e)
  }
}
async function linked() {
  dialog.value = null
  await load(selectedId.value)
}

async function remove() {
  const f = selected.value
  const ok = await confirmDialog({
    title: `Ta bort fältet ${f.name}?`,
    message: f.used
      ? `${f.used} ${f.used === 1 ? 'applikation har' : 'applikationer har'} ett värde i fältet. Värdena tas också bort. Det går inte att ångra.`
      : 'Inga applikationer har ett värde i fältet.',
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/applications/fields/${f.id}`)
    toast(`Fältet ${f.name} togs bort.`)
    selectedId.value = null
    await load(null)
  } catch (e) {
    toastError(e)
  }
}

async function move(f, d) {
  const ids = fields.value.map((x) => x.id)
  const i = ids.indexOf(f.id)
  const j = i + d
  if (j < 0 || j >= ids.length) return
  ;[ids[i], ids[j]] = [ids[j], ids[i]]
  try {
    await api.put('/api/applications/fields/order', ids)
    await load(selectedId.value)
    loadPlanning(store.planningYear ?? store.year, { silent: true })
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <div class="fields-admin">
    <section class="card eol wide" aria-labelledby="eol-title">
      <div class="card-body eol-bar">
        <Icon name="refresh" :size="18" class="eol-icon" />
        <div class="eol-text">
          <strong id="eol-title">Livscykel från endoflife.date</strong>
          <span class="muted small">
            {{ fetchText }}<template v-if="status"> · {{ status.linked }} {{ status.linked === 1 ? 'värde kopplat' : 'värden kopplade' }}</template>.
            Hämta när du vill se om något har ändrats. Värden utan koppling sätts för hand som förut.
          </span>
          <span v-if="staleDays !== null && staleDays >= 30" class="warn-text xs">Det är {{ staleDays }} dagar sedan senaste hämtningen.</span>
        </div>
        <button type="button" class="btn primary" :disabled="syncing" @click="sync">
          <Icon name="refresh" :size="14" :class="{ spin: syncing }" /> {{ syncing ? 'Hämtar…' : 'Hämta från endoflife.date' }}
        </button>
      </div>
      <div v-if="result" class="eol-result">
        <button type="button" class="link-btn small" :aria-expanded="showDetails" @click="showDetails = !showDetails">
          <Icon :name="showDetails ? 'chevron-down' : 'chevron-right'" :size="14" />
          {{ lastResult ? 'Hämtningen är klar' : 'Senaste hämtningen' }} · {{ whenText(result.at) }} · {{ String(result.seconds).replace('.', ',') }} sekunder
        </button>
        <Expander :open="showDetails">
          <div class="eol-details">
            <p v-if="allFailed" class="notice bad small">
              <Icon name="alert" :size="14" class="icon" />
              <span><strong>endoflife.date svarade inte.</strong> Inget ändrades, och datumen från förra hämtningen gäller. Försök igen senare.</span>
            </p>
            <div v-else class="eol-kpis">
              <div><strong>{{ result.checked }}</strong><span class="muted xs">värden kontrollerade i {{ result.products }} {{ result.products === 1 ? 'produkt' : 'produkter' }}</span></div>
              <div :class="{ hi: result.newDates }"><strong>{{ result.newDates }}</strong><span class="muted xs">fick nytt datum</span></div>
              <div :class="{ hi: result.lifecycleChanged }"><strong>{{ result.lifecycleChanged }}</strong><span class="muted xs">ändrade livscykel</span></div>
              <div :class="{ bad: result.failed }"><strong>{{ result.failed }}</strong><span class="muted xs">gick inte att hämta</span></div>
            </div>
            <ul v-if="!allFailed && (result.changes.length || result.errors.length)" class="eol-lines small">
              <li v-for="c in result.changes" :key="`c-${c.optionId}`">
                <strong>{{ c.label }}</strong>
                <span class="muted">
                  Support upphör {{ fmtDate(c.from) }} → {{ fmtDate(c.to) }}. {{ c.lifecycleChanged ? `Livscykeln räknades om: ${c.text}.` : `${c.text}.` }}
                </span>
              </li>
              <li v-for="e in result.errors" :key="`e-${e.optionId}-${e.label}`">
                <strong>{{ e.label }}</strong> <span class="warn-text">{{ e.reason }}</span>
              </li>
            </ul>
            <p class="faint xs">
              {{ result.unchanged }} {{ result.unchanged === 1 ? 'värde var oförändrat' : 'värden var oförändrade' }}.
              <template v-if="result.paused">{{ result.paused }} {{ result.paused === 1 ? 'värde' : 'värden' }} som du tagit över hämtades inte.</template>
              Ändringarna syns i ändringsloggen.
            </p>
          </div>
        </Expander>
      </div>
    </section>

    <section v-if="changed.length" class="card wide" aria-labelledby="changed-title">
      <header class="card-head">
        <Icon name="info" :size="16" />
        <h3 id="changed-title">Ändrat på endoflife.date</h3>
        <span class="chip">{{ changed.length }}</span>
        <span class="spacer" />
        <span class="hint">Syns också i ändringsloggen</span>
      </header>
      <ul class="changed-list">
        <li v-for="x in changed" :key="x.o.id">
          <div class="changed-text small">
            <strong>{{ x.label }}</strong>
            Support upphör flyttades från <strong>{{ fmtDate(x.o.eolPreviousEndsOn) }}</strong> till <strong>{{ fmtDate(x.o.supportEndsOn) }}</strong>.
            <LifecycleChip :value="x.o.text" :lifecycle="x.o.effective" />
          </div>
          <span class="row">
            <button type="button" class="btn sm" @click="keep(x)">Ta över och behåll {{ fmtDate(x.o.eolPreviousEndsOn) }}</button>
            <button type="button" class="btn sm primary" @click="seen(x)">Godkänn nytt datum</button>
          </span>
        </li>
      </ul>
    </section>

    <div v-if="status?.toReview" class="notice warn wide">
      <Icon name="lightbulb" :size="16" class="icon" />
      <span class="grow">
        <strong>{{ status.toReview }} {{ status.toReview === 1 ? 'värde behöver' : 'värden behöver' }} ses över.</strong>
        Namn som inte går att tolka, version som saknas, två tekniker i ett värde och dubbletter. Förslagen gör att fler värden kan följa endoflife.date.
      </span>
      <RouterLink class="btn sm" to="/admin/applikationsfalt/se-over">Se över värden</RouterLink>
    </div>

    <section class="card">
      <header class="card-head">
        <h3>Egna fält</h3>
        <span class="spacer" />
        <button class="btn sm" type="button" @click="startNew"><Icon name="plus" :size="14" /> Nytt fält</button>
      </header>
      <div v-if="!fields" class="card-body"><div class="skeleton" style="height: 120px" /></div>
      <ul v-else class="f-list" role="listbox" aria-label="Fält">
        <li v-for="(f, i) in fields" :key="f.id" role="option" :aria-selected="selectedId === f.id" class="f-item" :class="{ sel: selectedId === f.id }">
          <button type="button" class="f-main" @click="select(f)">
            <span class="f-title">
              <strong>{{ f.name }}</strong>
              <span v-if="badCount(f)" class="lc lc-bad" :title="`${badCount(f)} ${badCount(f) === 1 ? 'värde' : 'värden'} som inte längre supporteras`">
                {{ badCount(f) }} ej supp.
              </span>
              <span v-if="issueCount(f)" class="lc lc-warn" :title="`${issueCount(f)} ${issueCount(f) === 1 ? 'värde' : 'värden'} att se över`">
                {{ issueCount(f) }} otolkade
              </span>
            </span>
            <span class="muted small">{{ typeLabel(f.type) }}{{ f.eolProduct ? ` · följer ${f.eolProduct}` : '' }} · {{ f.used }} {{ f.used === 1 ? 'applikation' : 'applikationer' }}{{ f.multiple ? ' · flera värden' : '' }}{{ f.showInTable ? '' : ' · dold kolumn' }}</span>
          </button>
          <span class="f-move">
            <button type="button" class="btn ghost icon sm" :disabled="i === 0" :aria-label="`Flytta ${f.name} upp`" @click="move(f, -1)"><Icon name="arrow-up" :size="13" /></button>
            <button type="button" class="btn ghost icon sm" :disabled="i === fields.length - 1" :aria-label="`Flytta ${f.name} ner`" @click="move(f, 1)"><Icon name="arrow-down" :size="13" /></button>
          </span>
        </li>
        <li v-if="selectedId === 'new'" class="f-item sel"><span class="f-main"><strong>Nytt fält</strong></span></li>
      </ul>
      <div class="card-body faint xs fixed">
        <strong>Fasta fält:</strong> Namn, Team, Förvaltningsobjekt, DevOps-länk, Kontaktpersoner IT, Kontaktpersoner verksamheten och Beskrivning.
        Tidkoderna hämtas från applikationens uppdrag.
      </div>
    </section>

    <section v-if="selectedId" class="card">
      <header class="card-head">
        <h3>{{ selectedId === 'new' ? 'Nytt fält' : form.name || 'Fält' }}</h3>
        <span class="spacer" />
        <button v-if="selected" class="btn sm danger" type="button" @click="remove"><Icon name="trash" :size="14" /> Ta bort fältet</button>
      </header>
      <form class="card-body stack" @submit.prevent="save">
        <div class="form-grid">
          <label class="field"><span>Etikett *</span><input v-model="form.name" class="input" maxlength="60" required /></label>
          <label class="field">
            <span>Typ</span>
            <select v-model="form.type" class="input">
              <option v-for="t in TYPES" :key="t.value" :value="t.value">{{ t.label }} – {{ t.hint }}</option>
            </select>
          </label>
        </div>
        <label class="checkbox"><input v-model="form.showInTable" type="checkbox" /> Visas som kolumn i registret</label>
        <div v-if="form.type === 'Lista'" class="stack tight">
          <label class="checkbox"><input v-model="form.multiple" type="checkbox" /> En applikation kan ha flera värden</label>
          <small class="faint">T.ex. ett NuGet-paket som byggs för .NET 8, 9 och 10. Varningen utgår från det värde som först når slutdatum.</small>
        </div>
        <p v-if="selected && selected.type !== 'Lista' && form.type === 'Lista'" class="faint small">Värdena som applikationerna redan har blir listans värden.</p>

        <div v-if="form.type === 'Lista' && selected?.type === 'Lista'" class="eol-field">
          <label class="field">
            <span>Följer produkt på endoflife.date</span>
            <input v-model="form.eolProduct" class="input" maxlength="80" placeholder="T.ex. nodejs. Lämna tomt om värdena är olika tekniker." />
          </label>
          <p class="faint xs">
            Med en produkt är varje värde en version av den (20, 22, 24) och kopplas av sig självt. Annars kopplas värdena ett och ett med Koppla.
          </p>
        </div>

        <div v-if="form.type === 'Lista' && (selectedId === 'new' || selected?.type === 'Lista')" class="stack tight">
          <div class="opt-row opt-head">
            <span>Värde</span>
            <span>Livscykel</span>
            <span>Support upphör</span>
            <span>Källa</span>
            <span class="num">Används av</span>
            <span />
          </div>
          <template v-for="(o, i) in form.options" :key="o.key">
          <div class="opt-row">
            <input v-model="o.value" class="input" maxlength="100" :aria-label="`Värde ${i + 1}`" />
            <select v-model="o.lifecycle" class="input" :class="`sel-${o.lifecycle}`" :aria-label="`Livscykel för ${o.value || `värde ${i + 1}`}`">
              <option v-for="l in LIFECYCLES" :key="l.value" :value="l.value">{{ l.label }}</option>
            </select>
            <input v-model="o.supportEndsOn" type="date" class="input" min="2000-01-01" max="2100-12-31" :aria-label="`Support upphör för ${o.value || `värde ${i + 1}`}`" />
            <span class="src xs">
              <template v-if="!dtoOf(o)"><span class="faint">Spara först</span></template>
              <template v-else-if="dtoOf(o).eolRef">
                <button type="button" class="link-btn" :title="`Hämtas från endoflife.date (${dtoOf(o).eolRef}). Ändra kopplingen.`" @click="openLink(o)">
                  endoflife.date · {{ dtoOf(o).eolRef }}
                </button>
                <span v-if="dtoOf(o).eolChangedAt" class="warn-text">Nytt datum: {{ fmtDate(dtoOf(o).supportEndsOn) }}</span>
                <span v-else-if="dtoOf(o).eolSyncedAt" class="faint">hämtat {{ whenText(dtoOf(o).eolSyncedAt) }}</span>
                <span v-else class="faint">hämtas vid nästa Hämta</span>
              </template>
              <template v-else-if="dtoOf(o).eolPaused">
                <span class="muted">Satt för hand</span>
                <button type="button" class="link-btn" @click="relink(o)">Koppla igen</button>
              </template>
              <template v-else>
                <span v-if="dtoOf(o).issue" class="issue-tag" :title="dtoOf(o).issueHint">Otolkat: {{ KIND_NAMES[dtoOf(o).issue] }}</span>
                <button type="button" class="link-btn" @click="openLink(o)">Koppla</button>
              </template>
            </span>
            <span class="num muted small">{{ o.used }}</span>
            <button
              type="button"
              class="btn ghost icon sm"
              :disabled="o.used > 0"
              :title="o.used ? 'Används av applikationer. Byt värde på dem först, eller byt namn på värdet.' : 'Ta bort värdet'"
              :aria-label="`Ta bort ${o.value || 'värdet'}`"
              @click="form.options.splice(i, 1)"
            >
              <Icon name="x" :size="14" />
            </button>
          </div>
          <p v-if="effectiveNote(o)" class="opt-note xs">
            Gäller i dag: <LifecycleChip :value="effectiveNote(o).text" :lifecycle="effectiveNote(o).lifecycle" />
          </p>
          </template>
          <div><button type="button" class="btn sm" @click="addOption"><Icon name="plus" :size="14" /> Lägg till värde</button></div>
          <p class="faint xs">Byter du namn på ett värde ändras det på alla applikationer som har det.</p>
          <p class="faint xs">Ändrar du ett hämtat datum tar du över det värdet: det hämtas inte längre från endoflife.date.</p>
          <p class="faint xs">
            Utgående och Ej supporterad visas som varningar i registret, på teamsidorna och på översikten. Med ett datum blir värdet utgående ett
            år innan supporten upphör och ej supporterat när datumet passerats.
          </p>
        </div>

        <div class="row">
          <button class="btn primary" type="submit" :disabled="busy">{{ selectedId === 'new' ? 'Lägg till' : 'Spara' }}</button>
          <button v-if="selected" class="btn" type="button" @click="select(selected)">Ångra ändringar</button>
        </div>
      </form>
    </section>

    <EndOfLifeDialog v-if="dialog" :option="dialog.option" :field="dialog.field" @close="dialog = null" @saved="linked" />
  </div>
</template>

<style scoped>
.fields-admin {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1.4fr);
  gap: var(--sp-4);
  align-items: start;
}
.f-list {
  list-style: none;
  margin: 0;
  padding: var(--sp-2);
}
.f-item {
  display: flex;
  align-items: center;
  border-radius: var(--r-md);
}
.f-item.sel {
  background: var(--accent-soft);
}
.f-main {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  padding: 8px 10px;
  border: 0;
  background: transparent;
  color: var(--text);
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.f-move {
  display: flex;
}
.fixed {
  border-top: 1px solid var(--border);
}
.wide {
  grid-column: 1 / -1;
}
.eol-bar {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
}
.eol-icon {
  color: var(--accent);
  flex: none;
}
.eol-text {
  flex: 1 1 320px;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.eol-result {
  border-top: 1px solid var(--border);
  padding: var(--sp-2) var(--sp-4);
}
.eol-details {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-2) 0 var(--sp-1);
}
.eol-kpis {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(140px, 1fr));
  gap: var(--sp-2);
}
.eol-kpis > div {
  display: flex;
  flex-direction: column;
  padding: var(--sp-2) var(--sp-3);
  border-radius: var(--r-md);
  background: var(--surface-2);
}
.eol-kpis strong {
  font-size: var(--fs-xl);
}
.eol-kpis .hi {
  background: var(--accent-soft);
}
.eol-kpis .bad {
  background: var(--occ-over-bg);
}
.eol-lines {
  margin: 0;
  padding-left: var(--sp-4);
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.warn-text {
  color: var(--occ-near-fg);
}
.changed-list {
  list-style: none;
  margin: 0;
  padding: 0;
}
.changed-list > li {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  padding: var(--sp-2) var(--sp-4);
  border-top: 1px solid var(--border);
}
.changed-text {
  flex: 1 1 320px;
  min-width: 0;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
}
.grow {
  flex: 1;
  min-width: 0;
}
.wide.notice {
  align-items: center;
  flex-wrap: wrap;
}
.eol-field {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.src {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  min-width: 0;
  overflow-wrap: anywhere;
}
.src .link-btn {
  text-align: left;
}
.issue-tag {
  padding: 1px 6px;
  border-radius: var(--r-sm);
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
  font-weight: 600;
}
.spin {
  animation: spin 1s linear infinite;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
.opt-row {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) minmax(110px, 0.8fr) minmax(130px, 0.8fr) minmax(0, 1fr) 60px 32px;
  gap: var(--sp-2);
  align-items: center;
}
.opt-note {
  margin: -2px 0 2px;
  display: flex;
  align-items: center;
  gap: 6px;
  color: var(--text-muted);
}
.sel-Utgaende {
  border-color: var(--occ-near-bar);
}
.sel-EjSupporterad {
  border-color: var(--occ-over-bar);
}
.f-title {
  display: inline-flex;
  align-items: center;
  gap: 8px;
}
.opt-head {
  font-size: var(--fs-xs);
  font-weight: 600;
  color: var(--text-muted);
}
@media (max-width: 1100px) {
  .fields-admin {
    grid-template-columns: 1fr;
  }
}
@media (max-width: 640px) {
  .opt-row {
    grid-template-columns: minmax(0, 1fr) minmax(0, 1fr) 32px;
  }
  .opt-row > :nth-child(3) {
    grid-column: 1 / 3;
  }
  .opt-row > :nth-child(4) {
    grid-column: 1 / 3;
  }
  .opt-row > :nth-child(5),
  .opt-head > :nth-child(3),
  .opt-head > :nth-child(4),
  .opt-head > :nth-child(5) {
    display: none;
  }
}
</style>
