<script setup>
// Redigera teamsidan: grunduppgifter, adress, texter, länkar, vad som visas och upplägget.
// Planerare och admin, och teamledaren (v1.40), som ändrar allt utom namn, teamledare och adress.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { loadPlanning, store, toast, toastError } from '../store.js'
import { isValidSlug, slugify } from '../utils/richtext.js'
import { PAGE_COLORS } from '../utils/pages.js'
import { cleanLinks, editableLinks, linkError } from '../utils/links.js'
import { matchLead } from '../utils/absence.js'
import Icon from '../components/Icon.vue'
import LinksEditor from '../components/LinksEditor.vue'
import ContactInput from '../components/ContactInput.vue'
import {
  TEAM_BLOCKS,
  MAX_BOXES,
  TITLE_MAX,
  TEXT_MAX,
  normalizeTeamLayout,
  teamLayoutError,
  isBox,
  moveBlock,
  switchColumn,
  addBox,
  removeBox,
} from '../utils/teamLayout.js'

const route = useRoute()
const router = useRouter()
const team = ref(null)
const error = ref(null)
const leadUser = ref(null) // { userId, candidates, initial }
// Kontot som hittas via teamledarens namn när inget konto är valt (v1.37.2).
const autoLead = computed(() => {
  const id = leadUser.value ? matchLead(form.lead, leadUser.value.candidates) : null
  return id ? leadUser.value.candidates.find((u) => u.id === id) : null
})
const busy = ref(false)
const form = reactive({ name: '', lead: '', description: '', color: '', slug: '', about: '', orderInfo: '', links: [], hidden: [], layout: normalizeTeamLayout(null) })

async function load(slug) {
  try {
    const t = await api.get(`/api/teams/page/${encodeURIComponent(slug)}`)
    if (!t.canEdit) return router.replace(`/team/${t.slug}`)
    team.value = t
    Object.assign(form, {
      name: t.name,
      lead: t.lead ?? '',
      description: t.description ?? '',
      color: t.color,
      slug: t.slug,
      about: t.about ?? '',
      orderInfo: t.orderInfo ?? '',
      links: editableLinks(t.links),
      hidden: [...t.hiddenSections],
      layout: normalizeTeamLayout(t.layout),
    })
    document.title = `Redigera ${t.name} · PULS`
    // Teamledarens konto (v1.32), för godkännande av frånvaro. Bara planerare och admin.
    if (!t.canEditBasics) return
    try {
      const lu = await api.get(`/api/teams/${t.id}/lead-user`)
      leadUser.value = { ...lu, initial: lu.userId }
    } catch {
      leadUser.value = null
    }
  } catch (e) {
    error.value = e
  }
}
watch(
  () => route.params.slug,
  (s) => s && load(String(s)),
  { immediate: true },
)

const people = computed(() =>
  (store.planning?.resources ?? []).filter((r) => r.isActive).map((r) => r.name).sort((a, b) => a.localeCompare(b, 'sv')),
)
const slugError = computed(() => {
  if (!form.slug) return 'Adressen behövs.'
  if (!isValidSlug(form.slug)) return 'Små bokstäver a–z, siffror och bindestreck.'
  return ''
})
const colors = computed(() => (PAGE_COLORS.includes(form.color) ? PAGE_COLORS : [...PAGE_COLORS, form.color]))
function toggleSection(key, show) {
  form.hidden = show ? form.hidden.filter((h) => h !== key) : [...new Set([...form.hidden, key])]
}

// ---------- Sidans upplägg (v1.40) ----------
const layoutCols = computed(() => [
  { key: 'main', label: 'Huvudspalten', other: 'sidospalten', ids: form.layout.main },
  { key: 'side', label: 'Sidospalten', other: 'huvudspalten', ids: form.layout.side },
])
const blockOf = (id) => {
  if (!isBox(id)) return { id, ...TEAM_BLOCKS[id] }
  const b = form.layout.boxes.find((x) => x.id === id)
  return { id, label: b?.title.trim() || 'Ny egen ruta', hide: null, hint: 'Egen ruta', own: true }
}
const setLayout = (l) => (form.layout = l)
function newBox() {
  form.layout = addBox(form.layout)
  // Rubriken får fokus, så att man kan börja skriva direkt.
  setTimeout(() => document.querySelector(`#box-${form.layout.boxes.at(-1).id}`)?.focus(), 50)
}
const layoutProblem = computed(() => teamLayoutError(form.layout))

async function save() {
  if (slugError.value || form.links.some(linkError) || layoutProblem.value) return toast('Rätta det som är markerat först.', { type: 'error' })
  busy.value = true
  try {
    if (leadUser.value && leadUser.value.userId !== leadUser.value.initial)
      await api.put(`/api/teams/${team.value.id}/lead-user`, { userId: leadUser.value.userId })
    const res = await api.put(`/api/teams/${team.value.id}/page`, {
      name: form.name,
      lead: form.lead,
      description: form.description,
      color: form.color,
      slug: form.slug,
      about: form.about,
      orderInfo: form.orderInfo,
      links: cleanLinks(form.links),
      hiddenSections: form.hidden,
      layout: form.layout,
    })
    toast('Teamsidan är sparad.', { type: 'success' })
    loadPlanning(store.year, { silent: true })
    router.push(`/team/${res.slug}`)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="page narrow">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/team">Team</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <RouterLink v-if="team" :to="`/team/${team.slug}`">{{ team.name }}</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>Redigera</span>
    </nav>

    <div v-if="error" class="card empty">
      <h3>Kunde inte öppna teamsidan</h3>
      <p>{{ error.message }}</p>
    </div>
    <div v-else-if="!team" class="skeleton" style="height: 400px; border-radius: 10px" />

    <form v-else class="stack form" @submit.prevent="save">
      <div class="page-head">
        <div>
          <h1>Redigera {{ team.name }}</h1>
          <p class="sub">Det som syns på teamsidan. Teamledaren, planerare och admin kan ändra, och upplägget gäller för alla som öppnar sidan.</p>
        </div>
      </div>

      <section class="card">
        <header class="card-head"><h2>Grunduppgifter</h2></header>
        <div class="card-body form-grid">
          <p v-if="!team.canEditBasics" class="full faint small">Namn, teamledare och adress ändras av planerare och admin.</p>
          <label class="field"><span>Namn *</span><input v-model="form.name" class="input" required maxlength="100" :disabled="!team.canEditBasics" /></label>
          <label class="field">
            <span>Teamledare</span>
            <ContactInput v-if="team.canEditBasics" v-model="form.lead" :extra="people" :maxlength="100" />
            <input v-else class="input" :value="form.lead" disabled />
          </label>
          <label v-if="leadUser" class="field">
            <span>Teamledarens konto</span>
            <select v-model.number="leadUser.userId" class="input">
              <option :value="null">{{ autoLead ? `Automatiskt: ${autoLead.name}` : 'Inget konto' }}</option>
              <option v-for="u in leadUser.candidates" :key="u.id" :value="u.id">{{ u.name }}</option>
            </select>
            <small v-if="form.lead && !leadUser.userId && !autoLead" class="danger-text">
              Hittar inget konto för {{ form.lead }}. Välj kontot, annars godkänner bara chefen teamets frånvaro.
            </small>
            <small v-else class="muted">Godkänner teamets frånvaro före chefen och får notiser om den.</small>
          </label>
          <label class="field full">
            <span>Adress</span>
            <span class="prefix">
              <span>/team/</span>
              <input v-model.trim="form.slug" class="input" maxlength="60" :disabled="!team.canEditBasics" :aria-invalid="!!slugError" @blur="form.slug = slugify(form.slug) || form.slug" />
            </span>
            <small v-if="slugError" class="danger-text">{{ slugError }}</small>
            <small v-else-if="form.slug !== team.slug" class="faint">Den gamla länken /team/{{ team.slug }} fortsätter att fungera.</small>
          </label>
          <label class="field full"><span>Kort beskrivning</span><input v-model="form.description" class="input" maxlength="200" placeholder="T.ex. Plattform och kärnsystem" /></label>
          <div class="field full">
            <span>Färg</span>
            <div class="swatches" role="group" aria-label="Teamets färg">
              <button
                v-for="c in colors"
                :key="c"
                type="button"
                class="swatch-btn"
                :style="{ background: c }"
                :aria-pressed="form.color === c"
                :aria-label="`Färg ${c}`"
                @click="form.color = c"
              />
            </div>
          </div>
        </div>
      </section>

      <section class="card">
        <header class="card-head"><h2>Sidans innehåll</h2></header>
        <div class="card-body stack">
          <p class="muted small">Enkel text. Radbrytningar behålls och webbadresser blir länkar.</p>
          <label class="field">
            <span>Om oss</span>
            <textarea v-model="form.about" class="input" rows="6" maxlength="4000" placeholder="Vad teamet gör, vilka system ni ansvarar för och hur ni arbetar." />
            <small class="faint num">{{ form.about.length }} / 4 000</small>
          </label>
          <label class="field">
            <span>Så beställer du arbete av oss</span>
            <textarea v-model="form.orderInfo" class="input" rows="4" maxlength="2000" placeholder="Ett steg per rad." />
            <small class="faint">Varje rad blir ett numrerat steg.</small>
          </label>
        </div>
      </section>

      <LinksEditor v-model="form.links" :max="20" placeholder="Teamets board" hint="Till exempel teamets board, Teams-kanal, wiki eller beställningsformulär." />

      <section class="card">
        <header class="card-head">
          <h2>Egna rutor</h2>
          <span class="chip">{{ form.layout.boxes.length }} / {{ MAX_BOXES }}</span>
          <span class="spacer" />
          <button type="button" class="btn sm" :disabled="form.layout.boxes.length >= MAX_BOXES" @click="newBox"><Icon name="plus" :size="14" /> Ny ruta</button>
        </header>
        <div class="card-body stack">
          <p v-if="!form.layout.boxes.length" class="muted small">
            Lägg till rutor med det ni vill berätta, till exempel Veckans fokus, Våra rutiner eller Så når du oss. En ny ruta hamnar överst i huvudspalten.
          </p>
          <div v-for="b in form.layout.boxes" :key="b.id" class="own-box">
            <label class="field">
              <span>Rubrik *</span>
              <input :id="`box-${b.id}`" v-model="b.title" class="input" :maxlength="TITLE_MAX" :aria-invalid="!b.title.trim()" placeholder="T.ex. Veckans fokus" />
            </label>
            <label class="field">
              <span>Text</span>
              <textarea v-model="b.text" class="input" rows="4" :maxlength="TEXT_MAX" />
              <small class="faint num">Enkel text, webbadresser blir länkar. {{ b.text.length }} / 4 000</small>
            </label>
            <button type="button" class="btn ghost sm danger-text" @click="setLayout(removeBox(form.layout, b.id))"><Icon name="trash" :size="14" /> Ta bort rutan</button>
          </div>
        </div>
      </section>

      <section class="card">
        <header class="card-head"><h2>Sidans upplägg</h2></header>
        <div class="card-body stack">
          <p class="muted small">Välj vad som visas, i vilken spalt och i vilken ordning. Det gäller för alla som öppnar teamsidan.</p>
          <div class="layout-cols">
            <div v-for="col in layoutCols" :key="col.key" class="layout-col">
              <h3 class="small">{{ col.label }}</h3>
              <ol class="block-list">
                <li v-for="(id, i) in col.ids" :key="id" :class="{ off: blockOf(id).hide && form.hidden.includes(blockOf(id).hide) }">
                  <label class="block-check">
                    <input
                      v-if="blockOf(id).hide"
                      type="checkbox"
                      :checked="!form.hidden.includes(blockOf(id).hide)"
                      @change="toggleSection(blockOf(id).hide, $event.target.checked)"
                    />
                    <Icon v-else :name="blockOf(id).own ? 'edit' : 'check'" :size="14" class="block-fixed" />
                    <span class="grow">
                      <span class="block-label">{{ blockOf(id).label }}</span>
                      <span v-if="blockOf(id).hint" class="faint xs">{{ blockOf(id).hint }}</span>
                    </span>
                  </label>
                  <button type="button" class="btn ghost icon sm" :disabled="i === 0" :aria-label="`Flytta upp ${blockOf(id).label}`" title="Flytta upp" @click="setLayout(moveBlock(form.layout, id, -1))">
                    <Icon name="chevron-up" :size="16" />
                  </button>
                  <button type="button" class="btn ghost icon sm" :disabled="i === col.ids.length - 1" :aria-label="`Flytta ner ${blockOf(id).label}`" title="Flytta ner" @click="setLayout(moveBlock(form.layout, id, 1))">
                    <Icon name="chevron-down" :size="16" />
                  </button>
                  <button type="button" class="btn ghost icon sm" :aria-label="`Flytta ${blockOf(id).label} till ${col.other}`" :title="`Flytta till ${col.other}`" @click="setLayout(switchColumn(form.layout, id))">
                    <Icon :name="col.key === 'main' ? 'arrow-right' : 'arrow-left'" :size="16" />
                  </button>
                </li>
              </ol>
            </div>
          </div>
          <label class="checkbox">
            <input type="checkbox" :checked="!form.hidden.includes('belaggning')" @change="toggleSection('belaggning', $event.target.checked)" />
            Visa beläggningen de kommande månaderna under Medlemmar
          </label>
          <p class="faint small">Medlemmar och Kontakt visas alltid. Om oss, länkar och beställning visas när det finns text. På mobilen visas huvudspalten först.</p>
          <p v-if="layoutProblem" class="danger-text small">{{ layoutProblem }}</p>
        </div>
      </section>

      <div class="row wrap actions">
        <button class="btn primary" type="submit" :disabled="busy || !form.name.trim()">Spara</button>
        <RouterLink class="btn" :to="`/team/${team.slug}`">Avbryt</RouterLink>
      </div>
    </form>
  </div>
</template>

<style scoped>
.page.narrow {
  max-width: 860px;
}
.prefix {
  display: flex;
  min-width: 0;
}
.prefix > span {
  display: flex;
  align-items: center;
  padding: 0 10px;
  border: 1px solid var(--border);
  border-right: 0;
  border-radius: var(--r-md) 0 0 var(--r-md);
  background: var(--surface-2);
  color: var(--text-muted);
  font-family: var(--mono);
  font-size: var(--fs-table);
}
.prefix .input {
  border-radius: 0 var(--r-md) var(--r-md) 0;
  font-family: var(--mono);
  font-size: var(--fs-table);
}
.own-box {
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
  padding: var(--sp-3);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface-2);
}
.own-box .btn {
  align-self: flex-start;
}
.layout-cols {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: var(--sp-4);
}
.layout-col h3 {
  margin: 0 0 var(--sp-1);
  color: var(--text-muted);
}
.block-list {
  list-style: none;
  margin: 0;
  padding: 0;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.block-list li {
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 4px var(--sp-2);
}
.block-list li + li {
  border-top: 1px solid var(--border);
}
.block-check {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex: 1;
  min-width: 0;
  cursor: pointer;
}
.block-check .grow {
  display: flex;
  flex-direction: column;
  min-width: 0;
}
.block-fixed {
  color: var(--text-faint);
  flex: none;
}
.block-list li.off .block-label {
  color: var(--text-faint);
  text-decoration: line-through;
}
@media (max-width: 767px) {
  .layout-cols {
    grid-template-columns: minmax(0, 1fr);
  }
}
.actions {
  position: sticky;
  bottom: calc(var(--bottomnav-h) + var(--sp-3));
  padding: var(--sp-3);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-2);
}
</style>
