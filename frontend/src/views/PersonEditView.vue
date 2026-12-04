<script setup>
// Redigera personsidan: bild och omslag, "Just nu", Om mig, kompetenser, egna länkar och vad som visas.
// Personen själv (Teammedlem eller Planerare med kopplat konto) eller admin.
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { loadMe, store, toast, toastError } from '../store.js'
import { fmtDate } from '../utils/format.js'
import { sanitizeHtml } from '../utils/richtext.js'
import { squarePhoto } from '../utils/image.js'
import { PAGE_COLORS } from '../utils/pages.js'
import { cleanLinks, editableLinks, linkError } from '../utils/links.js'
import PersonPhoto from '../components/PersonPhoto.vue'
import LinksEditor from '../components/LinksEditor.vue'
import RichEditor from '../components/RichEditor.vue'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()
const person = ref(null)
const error = ref(null)
const busy = ref(false)
const form = reactive({ status: '', until: '', aboutHtml: '', skills: [], links: [], coverColor: null, coverPattern: 'lines', hidden: [] })
const photo = reactive({ blob: null, url: null, remove: false, dragging: false })
const newSkill = ref('')
const fileInput = ref(null)

const STATUS_MAX = 80
const MAX_SKILLS = 30
const MAX_LINKS = 10
const untilOptions = [
  { value: '1d', label: 'Efter 1 dag', days: 1 },
  { value: '1w', label: 'Efter 1 vecka', days: 7 },
  { value: '1m', label: 'Efter 1 månad', days: 30 },
  { value: '', label: 'Aldrig' },
]

async function load(slug) {
  try {
    const p = await api.get(`/api/people/${encodeURIComponent(slug)}`)
    if (!p.canEdit) return router.replace(`/person/${p.slug}`)
    person.value = p
    Object.assign(form, {
      status: p.status ?? '',
      until: p.statusUntil ? 'keep' : '',
      aboutHtml: p.aboutHtml ?? '',
      skills: [...p.skills],
      links: editableLinks(p.links),
      coverColor: p.coverColor,
      coverPattern: p.coverPattern ?? 'lines',
      hidden: [...p.hiddenSections],
    })
    document.title = `Redigera ${p.name} · Resurs & Kapacitet`
  } catch (e) {
    error.value = e
  }
}
watch(
  () => route.params.slug,
  (s) => s && load(String(s)),
  { immediate: true },
)
onBeforeUnmount(() => photo.url && URL.revokeObjectURL(photo.url))

const teamColor = computed(() => person.value?.team?.color ?? null)
const coverStyle = computed(() => {
  const c = form.coverColor || teamColor.value
  return c ? { '--cover': c } : null
})
const firstName = computed(() => person.value?.name.split(' ')[0] ?? '')
const suggestions = computed(() =>
  (person.value?.suggestedSkills ?? []).filter((s) => !form.skills.some((x) => x.toLowerCase() === s.toLowerCase())),
)
const isAdminEditingOther = computed(() => person.value && !person.value.isSelf)

// ---------- Bild ----------
async function pickPhoto(file) {
  if (!file) return
  try {
    const blob = await squarePhoto(file)
    if (photo.url) URL.revokeObjectURL(photo.url)
    Object.assign(photo, { blob, url: URL.createObjectURL(blob), remove: false })
  } catch (e) {
    toastError(e)
  }
}
function onDrop(e) {
  photo.dragging = false
  pickPhoto(e.dataTransfer?.files?.[0])
}
function removePhoto() {
  if (photo.url) URL.revokeObjectURL(photo.url)
  Object.assign(photo, { blob: null, url: null, remove: true })
}
const hasPhoto = computed(() => !!photo.url || (!photo.remove && !!person.value?.photoVersion))

// ---------- Kompetenser ----------
function addSkill(text = newSkill.value) {
  const parts = String(text)
    .split(/[,;\n]/)
    .map((s) => s.trim().replace(/\s+/g, ' '))
    .filter(Boolean)
  for (const s of parts) {
    if (form.skills.length >= MAX_SKILLS) return toast(`Högst ${MAX_SKILLS} kompetenser.`, { type: 'error' })
    if (s.length > 40) {
      toast(`"${s}" är för lång (högst 40 tecken).`, { type: 'error' })
      continue
    }
    if (!form.skills.some((x) => x.toLowerCase() === s.toLowerCase())) form.skills.push(s)
  }
  newSkill.value = ''
}
function onSkillKey(e) {
  if (e.key === 'Enter' || e.key === ',') {
    e.preventDefault()
    addSkill()
  } else if (e.key === 'Backspace' && !newSkill.value && form.skills.length) form.skills.pop()
}

// ---------- Vad visas ----------
const sections = [
  { key: 'uppdrag', label: 'Mina uppdrag' },
  { key: 'belaggning', label: 'Beläggning och frånvaro' },
  { key: 'kompetenser', label: 'Kompetenser' },
  { key: 'andringar', label: 'Senaste ändringar' },
]
function toggleSection(key, show) {
  form.hidden = show ? form.hidden.filter((h) => h !== key) : [...new Set([...form.hidden, key])]
}

// ---------- Spara ----------
function statusUntil() {
  if (!form.status.trim()) return null
  if (form.until === 'keep') return person.value.statusUntil
  const opt = untilOptions.find((o) => o.value === form.until)
  if (!opt?.days) return null
  const d = new Date()
  d.setDate(d.getDate() + opt.days)
  return d.toISOString()
}

async function save() {
  if (newSkill.value.trim()) addSkill()
  if (form.links.some(linkError)) return toast('Rätta länken som är markerad först.', { type: 'error' })
  busy.value = true
  const p = person.value
  try {
    await api.put(`/api/people/${p.id}/profile`, {
      status: form.status,
      statusUntil: statusUntil(),
      aboutHtml: sanitizeHtml(form.aboutHtml),
      skills: form.skills,
      links: cleanLinks(form.links),
      coverColor: form.coverColor,
      coverPattern: form.coverPattern,
      hiddenSections: form.hidden,
    })
    if (photo.blob) await api.putFile(`/api/people/${p.id}/photo`, photo.blob)
    else if (photo.remove && p.photoVersion) await api.del(`/api/people/${p.id}/photo`)
    if (p.isSelf && (photo.blob || photo.remove)) loadMe()
    toast(p.isSelf ? 'Din sida är sparad.' : 'Sidan är sparad.', { type: 'success' })
    router.push(`/person/${p.slug}`)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="page">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/utvecklare">Utvecklare</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <RouterLink v-if="person" :to="`/person/${person.slug}`">{{ person.name }}</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <span>Redigera</span>
    </nav>

    <div v-if="error" class="card empty">
      <h3>Kunde inte öppna sidan</h3>
      <p>{{ error.message }}</p>
    </div>
    <div v-else-if="!person" class="skeleton" style="height: 420px; border-radius: 10px" />

    <form v-else class="edit-layout" @submit.prevent="save">
      <div class="stack main-col">
        <div class="page-head">
          <div>
            <h1>{{ person.isSelf ? 'Redigera min sida' : `Redigera ${person.name}` }}</h1>
            <p class="sub">Det här syns för alla som öppnar sidan.</p>
          </div>
        </div>

        <div v-if="person.isSelf && store.me?.role === 'Teammedlem'" class="notice">
          <Icon name="info" :size="16" />
          <span>Du är inloggad som Teammedlem. Du kan ändra din egen sida, men inte planeringen.</span>
        </div>
        <div v-else-if="isAdminEditingOther" class="notice warn">
          <Icon name="alert" :size="16" />
          <span>Du ändrar {{ firstName }}s sida som admin. Ändringen syns i ändringsloggen.</span>
        </div>

        <section class="card">
          <header class="card-head"><h2>Bild och omslag</h2></header>
          <div class="card-body stack">
            <div
              class="drop"
              :class="{ over: photo.dragging }"
              @dragover.prevent="photo.dragging = true"
              @dragleave="photo.dragging = false"
              @drop.prevent="onDrop"
            >
              <PersonPhoto :id="photo.remove ? null : person.id" :name="person.name" :version="person.photoVersion" :src="photo.url" :size="72" />
              <div class="drop-text">
                <strong>Dra en bild hit eller välj en fil</strong>
                <span class="muted small">JPG eller PNG, högst 2 MB. Bilden beskärs till en kvadrat.</span>
              </div>
              <div class="row wrap">
                <button type="button" class="btn sm" @click="fileInput.click()"><Icon name="image" :size="14" /> Välj bild</button>
                <button v-if="hasPhoto" type="button" class="btn sm ghost danger" @click="removePhoto">Ta bort</button>
              </div>
              <input ref="fileInput" type="file" accept="image/jpeg,image/png,image/webp" hidden @change="pickPhoto($event.target.files[0]); $event.target.value = ''" />
            </div>

            <div class="field">
              <span>Omslagets färg</span>
              <div class="swatches" role="group" aria-label="Omslagets färg">
                <button
                  v-if="teamColor"
                  type="button"
                  class="swatch-btn team-swatch"
                  :style="{ background: teamColor }"
                  :aria-pressed="!form.coverColor"
                  :aria-label="`Teamets färg`"
                  title="Teamets färg"
                  @click="form.coverColor = null"
                >
                  <Icon name="users" :size="14" />
                </button>
                <button
                  v-for="c in PAGE_COLORS"
                  :key="c"
                  type="button"
                  class="swatch-btn"
                  :style="{ background: c }"
                  :aria-pressed="form.coverColor === c"
                  :aria-label="`Färg ${c}`"
                  @click="form.coverColor = c"
                />
              </div>
              <small class="faint">Teamets färg är förvald.</small>
            </div>
            <div class="field">
              <span>Mönster</span>
              <div class="segmented" role="group" aria-label="Mönster">
                <button v-for="o in [{ v: 'none', l: 'Enfärgad' }, { v: 'lines', l: 'Linjer' }, { v: 'dots', l: 'Prickar' }]" :key="o.v" type="button" :aria-pressed="form.coverPattern === o.v" @click="form.coverPattern = o.v">
                  {{ o.l }}
                </button>
              </div>
            </div>
          </div>
        </section>

        <section class="card">
          <header class="card-head"><h2>Just nu</h2></header>
          <div class="card-body form-grid">
            <label class="field status-field">
              <span>Status</span>
              <input v-model="form.status" class="input" :maxlength="STATUS_MAX" placeholder="T.ex. Ledig 22 dec–2 jan, eller Fokus på release" />
              <small class="faint num">{{ form.status.length }} / {{ STATUS_MAX }}</small>
            </label>
            <label class="field">
              <span>Ta bort statusen</span>
              <select v-model="form.until" class="input" :disabled="!form.status.trim()">
                <option v-if="person.statusUntil" value="keep">{{ fmtDate(person.statusUntil) }} (som nu)</option>
                <option v-for="o in untilOptions" :key="o.value" :value="o.value">{{ o.label }}</option>
              </select>
            </label>
          </div>
        </section>

        <section class="card">
          <header class="card-head"><h2>Om mig</h2></header>
          <div class="card-body stack">
            <RichEditor v-model="form.aboutHtml" label="Om mig" placeholder="Vad jobbar du med? Vad kan andra fråga dig om?" />
            <small class="faint">Text som klistras in från Word eller Teams rensas till enkel formatering.</small>
          </div>
        </section>

        <section class="card">
          <header class="card-head"><h2>Kompetenser</h2></header>
          <div class="card-body stack">
            <div class="tags">
              <span v-for="(s, i) in form.skills" :key="s" class="tag removable">
                {{ s }}
                <button type="button" :aria-label="`Ta bort ${s}`" @click="form.skills.splice(i, 1)"><Icon name="x" :size="12" /></button>
              </span>
              <span v-if="!form.skills.length" class="muted small">Inga kompetenser ännu.</span>
            </div>
            <div class="row">
              <label class="sr-only" for="new-skill">Ny kompetens</label>
              <input id="new-skill" v-model="newSkill" class="input" maxlength="200" placeholder="Skriv och tryck Enter, t.ex. Vue" @keydown="onSkillKey" />
              <button type="button" class="btn" :disabled="!newSkill.trim()" @click="addSkill()">Lägg till</button>
            </div>
            <div v-if="suggestions.length" class="stack tight">
              <span class="muted small">Vanliga i {{ person.team ? 'teamet' : 'organisationen' }}</span>
              <div class="tags">
                <button v-for="s in suggestions" :key="s" type="button" class="tag suggest" @click="addSkill(s)"><Icon name="plus" :size="12" /> {{ s }}</button>
              </div>
            </div>
          </div>
        </section>

        <LinksEditor v-model="form.links" :max="MAX_LINKS" placeholder="Min kalender" hint="Till exempel din GitHub, kalender, blogg eller ett sätt att boka tid med dig." />

        <section class="card">
          <header class="card-head"><h2>Vad visas på {{ person.isSelf ? 'min sida' : 'sidan' }}?</h2></header>
          <div class="card-body stack">
            <label v-for="s in sections" :key="s.key" class="checkbox">
              <input type="checkbox" :checked="!form.hidden.includes(s.key)" @change="toggleSection(s.key, $event.target.checked)" />
              {{ s.label }}
            </label>
            <p class="faint small">Namn, bild, team, roll, Om mig och länkar visas alltid. Det som döljs syns inte heller i sökningen.</p>
          </div>
        </section>

        <div class="row wrap actions">
          <button class="btn primary" type="submit" :disabled="busy">Spara</button>
          <RouterLink class="btn" :to="`/person/${person.slug}`">Avbryt</RouterLink>
        </div>
      </div>

      <aside class="preview-col">
        <div class="card preview">
          <div class="cover" :class="form.coverPattern" :style="coverStyle" />
          <div class="pv-body">
            <PersonPhoto class="pv-photo" :id="photo.remove ? null : person.id" :name="person.name" :version="person.photoVersion" :src="photo.url" :size="72" />
            <strong>{{ person.name }}</strong>
            <span class="muted small">{{ person.role }}{{ person.team ? ` · ${person.team.name}` : '' }}</span>
            <span v-if="form.status.trim()" class="status-bubble">{{ form.status }}</span>
            <!-- eslint-disable-next-line vue/no-v-html -- sanerad -->
            <div v-if="sanitizeHtml(form.aboutHtml)" class="rich pv-about" v-html="sanitizeHtml(form.aboutHtml)" />
            <div v-if="form.skills.length && !form.hidden.includes('kompetenser')" class="tags">
              <span v-for="s in form.skills.slice(0, 8)" :key="s" class="tag">{{ s }}</span>
            </div>
          </div>
          <p class="faint xs pv-foot">Förhandsvisning</p>
        </div>
      </aside>
    </form>
  </div>
</template>

<style scoped>
.edit-layout {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 320px;
  gap: var(--sp-5);
  align-items: start;
}
.main-col {
  gap: var(--sp-4);
}
.preview-col {
  position: sticky;
  top: calc(var(--topbar-h) + var(--sp-4));
}
.drop {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--sp-4);
  padding: var(--sp-4);
  border: 2px dashed var(--border-strong);
  border-radius: var(--r-lg);
  background: var(--surface-2);
  transition:
    border-color var(--dur-1),
    background var(--dur-1);
}
.drop.over {
  border-color: var(--accent);
  background: var(--accent-soft);
}
.drop-text {
  display: flex;
  flex-direction: column;
  flex: 1 1 200px;
}
.team-swatch {
  display: grid;
  place-items: center;
  color: var(--on-color);
}
.status-field {
  grid-column: span 2;
}
.stack.tight {
  gap: var(--sp-2);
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
.preview {
  overflow: hidden;
}
.preview .cover {
  height: 72px;
}
.pv-body {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 6px;
  padding: 0 var(--sp-4) var(--sp-4);
  margin-top: -36px;
}
.pv-photo {
  border: 3px solid var(--surface);
}
.pv-about {
  font-size: var(--fs-table);
  max-height: 220px;
  overflow: hidden;
  mask-image: linear-gradient(to bottom, var(--text) 70%, transparent);
}
.pv-foot {
  padding: 6px var(--sp-4);
  border-top: 1px solid var(--border);
}
@media (max-width: 1100px) {
  .edit-layout {
    grid-template-columns: minmax(0, 1fr);
  }
  .preview-col {
    display: none;
  }
}
@media (max-width: 767px) {
  .status-field {
    grid-column: auto;
  }
}
</style>
