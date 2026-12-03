<script setup>
// Redigera teamsidan: grunduppgifter, adress, texter, länkar och vad som visas. Planerare och admin.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { loadPlanning, store, toast, toastError } from '../store.js'
import { isValidSlug, safeHref, slugify } from '../utils/richtext.js'
import { PAGE_COLORS } from '../utils/pages.js'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()
const team = ref(null)
const error = ref(null)
const busy = ref(false)
const form = reactive({ name: '', lead: '', description: '', color: '', slug: '', about: '', orderInfo: '', links: [], hidden: [] })
let keySeq = 0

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
      links: t.links.map((l) => ({ key: ++keySeq, label: l.label, url: l.url })),
      hidden: [...t.hiddenSections],
    })
    document.title = `Redigera ${t.name} · Resurs & Kapacitet`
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
const linkError = (l) => (l.url.trim() && !safeHref(l.url.trim()) ? 'Adressen ska börja med https://, http:// eller mailto:' : '')
const colors = computed(() => (PAGE_COLORS.includes(form.color) ? PAGE_COLORS : [...PAGE_COLORS, form.color]))
const sections = [
  { key: 'belaggning', label: 'Beläggning de kommande månaderna' },
  { key: 'uppdrag', label: 'Uppdrag vi arbetar med' },
]
function toggleSection(key, show) {
  form.hidden = show ? form.hidden.filter((h) => h !== key) : [...new Set([...form.hidden, key])]
}

const addLink = () => form.links.push({ key: ++keySeq, label: '', url: 'https://' })
function moveLink(i, d) {
  const j = i + d
  if (j < 0 || j >= form.links.length) return
  const [l] = form.links.splice(i, 1)
  form.links.splice(j, 0, l)
}

async function save() {
  if (slugError.value || form.links.some(linkError)) return toast('Rätta det som är markerat först.', { type: 'error' })
  busy.value = true
  try {
    const res = await api.put(`/api/teams/${team.value.id}/page`, {
      name: form.name,
      lead: form.lead,
      description: form.description,
      color: form.color,
      slug: form.slug,
      about: form.about,
      orderInfo: form.orderInfo,
      links: form.links.filter((l) => l.label.trim() || (l.url.trim() && l.url.trim() !== 'https://')).map((l) => ({ label: l.label, url: l.url })),
      hiddenSections: form.hidden,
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
          <p class="sub">Det som syns på teamsidan. Planerare och admin kan ändra.</p>
        </div>
      </div>

      <section class="card">
        <header class="card-head"><h2>Grunduppgifter</h2></header>
        <div class="card-body form-grid">
          <label class="field"><span>Namn *</span><input v-model="form.name" class="input" required maxlength="100" /></label>
          <label class="field">
            <span>Teamledare</span>
            <input v-model="form.lead" class="input" list="team-lead-people" maxlength="100" />
            <datalist id="team-lead-people"><option v-for="n in people" :key="n" :value="n" /></datalist>
          </label>
          <label class="field full">
            <span>Adress</span>
            <span class="prefix">
              <span>/team/</span>
              <input v-model.trim="form.slug" class="input" maxlength="60" :aria-invalid="!!slugError" @blur="form.slug = slugify(form.slug) || form.slug" />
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

      <section class="card">
        <header class="card-head">
          <h2>Länkar</h2>
          <span class="spacer" />
          <button type="button" class="btn sm" :disabled="form.links.length >= 20" @click="addLink"><Icon name="plus" :size="14" /> Lägg till länk</button>
        </header>
        <div class="card-body stack">
          <p v-if="!form.links.length" class="muted small">Till exempel teamets board, Teams-kanal, wiki eller beställningsformulär.</p>
          <div v-for="(l, i) in form.links" :key="l.key" class="link-row">
            <div class="link-move">
              <button type="button" class="btn ghost icon sm" :disabled="i === 0" :aria-label="`Flytta ${l.label || 'länken'} upp`" @click="moveLink(i, -1)"><Icon name="arrow-up" :size="14" /></button>
              <button type="button" class="btn ghost icon sm" :disabled="i === form.links.length - 1" :aria-label="`Flytta ${l.label || 'länken'} ner`" @click="moveLink(i, 1)"><Icon name="arrow-down" :size="14" /></button>
            </div>
            <label class="field"><span>Text</span><input v-model="l.label" class="input" maxlength="80" placeholder="Teamets board" /></label>
            <label class="field url-field">
              <span>Adress</span>
              <input v-model.trim="l.url" class="input" maxlength="500" :aria-invalid="!!linkError(l)" />
              <small v-if="linkError(l)" class="danger-text">{{ linkError(l) }}</small>
            </label>
            <button type="button" class="btn ghost icon sm danger" :aria-label="`Ta bort ${l.label || 'länken'}`" @click="form.links.splice(i, 1)"><Icon name="trash" :size="15" /></button>
          </div>
        </div>
      </section>

      <section class="card">
        <header class="card-head"><h2>Vad visas på sidan?</h2></header>
        <div class="card-body stack">
          <label v-for="s in sections" :key="s.key" class="checkbox">
            <input type="checkbox" :checked="!form.hidden.includes(s.key)" @change="toggleSection(s.key, $event.target.checked)" />
            {{ s.label }}
          </label>
          <p class="faint small">Om oss, medlemmar, länkar och kontakt visas alltid när de finns.</p>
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
.actions {
  position: sticky;
  bottom: calc(var(--bottomnav-h) + var(--sp-3));
  padding: var(--sp-3);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-lg);
  box-shadow: var(--sh-2);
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
