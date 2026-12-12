<script setup>
// Admin › Förslag (v1.11): alla förslag från knappen Ge förslag. Sätt status, svara den som lämnade förslaget och
// kopiera förslag som en uppgift (Markdown) att klistra in i Claude Code eller ett ärende.
import { computed, onMounted, reactive, ref } from 'vue'
import { api } from '../api.js'
import { store, toast, toastError, loadFeedbackSummary } from '../store.js'
import { fmtDate, fmtRelative } from '../utils/format.js'
import { copyText } from '../utils/timecode.js'
import { FB_STATUS, FB_STATUS_ORDER, KINDS, KIND_ICONS, KIND_ORDER, REPLY_MAX, feedbackMarkdown, isOpen } from '../utils/feedback.js'
import { confirmDialog } from './dialogs.js'
import Icon from './Icon.vue'

const items = ref(null)
const filter = ref('open') // open | all | en status
const kind = ref('')
const q = ref('')
// Formuläret per förslag: { status, reply, doneInVersion }. Spara skickar det som ändrats.
const drafts = reactive({})
const resetDraft = (f) => (drafts[f.id] = { status: f.status, reply: f.reply ?? '', doneInVersion: f.doneInVersion ?? '' })
const saving = reactive({})
const expanded = ref(new Set())

async function load() {
  try {
    const list = await api.get('/api/feedback')
    for (const k of Object.keys(drafts)) delete drafts[k]
    list.forEach(resetDraft)
    items.value = list
  } catch (e) {
    toastError(e)
  }
}
onMounted(load)

const counts = computed(() => {
  const c = { open: 0, all: items.value?.length ?? 0 }
  for (const f of items.value ?? []) {
    c[f.status] = (c[f.status] ?? 0) + 1
    if (isOpen(f)) c.open++
  }
  return c
})
const shown = computed(() => {
  const term = q.value.trim().toLowerCase()
  return (items.value ?? [])
    .filter((f) => (filter.value === 'all' ? true : filter.value === 'open' ? isOpen(f) : f.status === filter.value))
    .filter((f) => !kind.value || f.kind === kind.value)
    .filter((f) => !term || [f.title, f.description, f.submittedBy, f.page, f.reply].join(' ').toLowerCase().includes(term))
})

const draft = (f) => drafts[f.id]
const dirty = (f) => {
  const d = drafts[f.id]
  return !!d && (d.status !== f.status || d.reply.trim() !== (f.reply ?? '') || d.doneInVersion.trim() !== (f.doneInVersion ?? ''))
}
function setStatus(f, status) {
  const d = draft(f)
  d.status = status
  // Klar: föreslå versionen som körs nu.
  if (status === 'Klar' && !d.doneInVersion) d.doneInVersion = store.version?.version ?? ''
}

async function save(f) {
  const d = draft(f)
  saving[f.id] = true
  try {
    const saved = await api.put(`/api/feedback/${f.id}`, { status: d.status, reply: d.reply, doneInVersion: d.doneInVersion })
    Object.assign(f, saved)
    resetDraft(f)
    toast(`Förslaget är ${FB_STATUS[saved.status].toLowerCase()}.`, { type: 'success' })
    loadFeedbackSummary()
  } catch (e) {
    toastError(e)
  } finally {
    saving[f.id] = false
  }
}

async function remove(f) {
  const ok = await confirmDialog({
    title: 'Ta bort förslaget?',
    message: `${f.title} tas bort. Det går inte att ångra. Tips: sätt status Avvisad i stället, så ser den som lämnade förslaget svaret.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/feedback/${f.id}`)
    items.value = items.value.filter((x) => x.id !== f.id)
    toast('Förslaget togs bort.')
    loadFeedbackSummary()
  } catch (e) {
    toastError(e)
  }
}

const copyTask = (f) => copyText(feedbackMarkdown([f], { task: true }), `Förslag #${f.id} som uppgift`)
const copyShown = () => copyText(feedbackMarkdown(shown.value, { task: true }), `${shown.value.length} förslag som uppgifter`)
function download() {
  const blob = new Blob([feedbackMarkdown(shown.value)], { type: 'text/markdown;charset=utf-8' })
  const a = document.createElement('a')
  a.href = URL.createObjectURL(blob)
  a.download = `forslag-${new Date().toISOString().slice(0, 10)}.md`
  a.click()
  setTimeout(() => URL.revokeObjectURL(a.href), 1000)
}
function toggle(id) {
  const s = new Set(expanded.value)
  s.has(id) ? s.delete(id) : s.add(id)
  expanded.value = s
}
const long = (f) => (f.description?.length ?? 0) > 280 || (f.description?.split('\n').length ?? 0) > 4
</script>

<template>
  <section class="card">
    <header class="card-head">
      <Icon name="lightbulb" :size="16" />
      <h3>Förslag</h3>
      <span class="spacer" />
      <button class="btn sm" type="button" :disabled="!shown.length" title="Kopiera förslagen som visas som en uppgiftslista i Markdown, t.ex. till Claude Code" @click="copyShown">
        <Icon name="copy" :size="14" /> Kopiera som uppgifter
      </button>
      <button class="btn sm" type="button" :disabled="!shown.length" @click="download"><Icon name="download" :size="14" /> Markdown</button>
    </header>
    <div class="card-body stack">
      <p class="muted small">
        Förslagen kommer från knappen <strong>Ge förslag</strong> i toppmenyn. Sätt status och skriv ett svar – den som lämnade förslaget ser det under Mina förslag.
        <strong>Kopiera som uppgift</strong> ger en text att klistra in i Claude Code när förslaget ska byggas.
      </p>

      <div class="filters">
        <div class="row wrap" role="group" aria-label="Filtrera på status">
          <button class="chip" :aria-pressed="filter === 'open'" @click="filter = 'open'">Öppna <span class="n">{{ counts.open }}</span></button>
          <button v-for="s in FB_STATUS_ORDER" :key="s" class="chip" :aria-pressed="filter === s" @click="filter = s">
            {{ FB_STATUS[s] }} <span class="n">{{ counts[s] ?? 0 }}</span>
          </button>
          <button class="chip" :aria-pressed="filter === 'all'" @click="filter = 'all'">Alla <span class="n">{{ counts.all }}</span></button>
        </div>
        <span class="spacer" />
        <select v-model="kind" class="input kind-select" aria-label="Typ">
          <option value="">Alla typer</option>
          <option v-for="k in KIND_ORDER" :key="k" :value="k">{{ KINDS[k] }}</option>
        </select>
        <div class="search">
          <Icon name="search" :size="14" />
          <input v-model="q" class="input" type="search" placeholder="Sök i förslagen…" aria-label="Sök i förslagen" />
        </div>
      </div>

      <div v-if="items === null" class="stack">
        <div v-for="i in 3" :key="i" class="skeleton" style="height: 120px" />
      </div>
      <div v-else-if="!shown.length" class="empty">
        <Icon name="lightbulb" :size="32" class="icon" />
        <h3>{{ items.length ? 'Inga förslag matchar filtret' : 'Inga förslag än' }}</h3>
        <p>{{ items.length ? 'Välj Alla för att se alla förslag.' : 'När någon använder knappen Ge förslag hamnar förslaget här.' }}</p>
      </div>

      <article v-for="f in shown" :key="f.id" class="fb" :class="{ closed: !isOpen(f) }">
        <div class="fb-main">
          <div class="fb-head">
            <span class="kind-ico" :class="`k-${f.kind}`" :title="KINDS[f.kind]"><Icon :name="KIND_ICONS[f.kind]" :size="15" /></span>
            <div class="fb-title">
              <h4>{{ f.title }} <span class="faint xs num">#{{ f.id }}</span></h4>
              <span class="faint xs">
                {{ KINDS[f.kind] }} · {{ f.submittedBy || 'Anonym' }} · <span :title="fmtDate(f.createdAt)">{{ fmtRelative(f.createdAt) }}</span>
                <template v-if="f.page"> · <RouterLink :to="f.page">{{ f.page }}</RouterLink></template>
                <template v-if="f.appVersion"> · v{{ f.appVersion }}</template>
              </span>
            </div>
            <span class="fb-st" :class="`fb-${f.status}`">{{ FB_STATUS[f.status] }}</span>
          </div>
          <p v-if="f.description" class="desc" :class="{ clamp: long(f) && !expanded.has(f.id) }">{{ f.description }}</p>
          <button v-if="long(f)" class="link-btn xs" type="button" @click="toggle(f.id)">{{ expanded.has(f.id) ? 'Visa mindre' : 'Visa hela' }}</button>
        </div>

        <div class="fb-manage">
          <div class="segmented st-pick" role="group" :aria-label="`Status för ${f.title}`">
            <button v-for="s in FB_STATUS_ORDER" :key="s" type="button" :aria-pressed="draft(f).status === s" @click="setStatus(f, s)">{{ FB_STATUS[s] }}</button>
          </div>
          <label class="field">
            <span>Svar till {{ f.submittedBy || 'den som lämnade förslaget' }}</span>
            <textarea v-model="draft(f).reply" class="input" rows="2" :maxlength="REPLY_MAX" placeholder="T.ex. Bra idé! Vi bygger det i nästa version." />
          </label>
          <div class="manage-foot">
            <label v-if="draft(f).status === 'Klar' || f.doneInVersion" class="field ver">
              <span>Klar i version</span>
              <input v-model="draft(f).doneInVersion" class="input" maxlength="40" placeholder="1.11.0" />
            </label>
            <span class="spacer" />
            <button class="btn sm ghost danger-text" type="button" :aria-label="`Ta bort ${f.title}`" title="Ta bort" @click="remove(f)"><Icon name="trash" :size="14" /></button>
            <button class="btn sm" type="button" title="Kopiera förslaget som en uppgift i Markdown, t.ex. till Claude Code" @click="copyTask(f)"><Icon name="copy" :size="14" /> Kopiera som uppgift</button>
            <button class="btn sm primary" type="button" :disabled="!dirty(f) || saving[f.id]" @click="save(f)">Spara</button>
          </div>
        </div>
      </article>
    </div>
  </section>
</template>

<style scoped>
.filters {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-2) var(--sp-3);
}
.chip .n {
  font-variant-numeric: tabular-nums;
  color: var(--text-faint);
}
.chip[aria-pressed='true'] .n {
  color: inherit;
}
.kind-select {
  width: auto;
  height: 30px;
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 220px;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
  height: 30px;
}
.fb {
  display: grid;
  grid-template-columns: minmax(0, 1.3fr) minmax(0, 1fr);
  gap: var(--sp-4);
  padding: var(--sp-4);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
}
.fb.closed {
  background: var(--surface-2);
}
.fb-main {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  min-width: 0;
}
.fb-head {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-3);
}
.kind-ico {
  flex: none;
  width: 30px;
  height: 30px;
  display: grid;
  place-items: center;
  border-radius: var(--r-md);
  background: var(--accent-soft);
  color: var(--accent);
}
.kind-ico.k-Forbattring {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.kind-ico.k-Fel {
  background: var(--danger-soft);
  color: var(--danger);
}
.fb-title {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.fb-title h4 {
  margin: 0;
  font-size: var(--fs-base);
  overflow-wrap: anywhere;
}
.desc {
  margin: 0;
  white-space: pre-line;
  overflow-wrap: anywhere;
}
.desc.clamp {
  display: -webkit-box;
  -webkit-line-clamp: 4;
  line-clamp: 4;
  -webkit-box-orient: vertical;
  overflow: hidden;
}
.link-btn {
  align-self: flex-start;
  padding: 0;
  border: 0;
  background: none;
  color: var(--accent);
  cursor: pointer;
}
.link-btn:hover {
  text-decoration: underline;
}
.fb-manage {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  min-width: 0;
}
.st-pick {
  flex-wrap: wrap;
  align-self: flex-start;
}
.manage-foot {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: var(--sp-2);
}
.ver {
  width: 130px;
}
@media (max-width: 900px) {
  .fb {
    grid-template-columns: minmax(0, 1fr);
  }
  .search {
    width: 100%;
  }
}
</style>
