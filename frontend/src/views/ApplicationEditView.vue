<script setup>
// Ny eller ändra applikation: grunduppgifter, teknik (fälten som admin styr), kontaktpersoner och uppdrag.
import { computed, nextTick, reactive, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api } from '../api.js'
import { loadPlanning, store, isAdmin, toast, toastError, contactFor } from '../store.js'
import { allRoles, contactDetails } from '../utils/contacts.js'
import { isValidSlug, slugify } from '../utils/richtext.js'
import { STATUS } from '../utils/format.js'
import { appProjKodError, defaultCode, DESCRIPTION_MAX } from '../utils/timecode.js'
import { confirmDialog } from '../components/dialogs.js'
import { sortValues } from '../utils/lifecycle.js'
import Icon from '../components/Icon.vue'
import TimeCode from '../components/TimeCode.vue'
import AssignmentDialog from '../components/AssignmentDialog.vue'
import ContactInput from '../components/ContactInput.vue'
import SubstituteBadge from '../components/SubstituteBadge.vue'

const route = useRoute()
const router = useRouter()
const isNew = computed(() => route.name === 'application-new')
const app = ref(null)
const fields = ref([])
const error = ref(null)
const busy = ref(false)
const ready = ref(false)
let keySeq = 0
const form = reactive({
  name: '',
  slug: '',
  teamId: null,
  objectId: null,
  devOpsUrl: '',
  description: '',
  projKod: '',
  projKodDescription: '',
  isActive: true,
  values: {},
  // Fält med flera värden (v1.31): fält-id → lista med värden, och det som skrivs i rutan för att lägga till.
  multi: {},
  adding: {},
  contacts: { It: [], Verksamhet: [] },
  assignmentIds: [],
})

async function load() {
  error.value = null
  ready.value = false
  try {
    fields.value = await api.get('/api/applications/fields')
    if (isNew.value) {
      app.value = null
      Object.assign(form, { name: '', slug: '', teamId: route.query.team ? Number(route.query.team) : null, objectId: null, devOpsUrl: '', description: '', projKod: '', projKodDescription: '', isActive: true })
      form.values = {}
      form.multi = {}
      form.adding = {}
      form.contacts = { It: [], Verksamhet: [] }
      form.assignmentIds = []
    } else {
      const a = await api.get(`/api/applications/page/${encodeURIComponent(String(route.params.slug))}`)
      if (!a.canEdit) return router.replace(`/applikationer/${a.slug}`)
      app.value = a
      Object.assign(form, {
        name: a.name,
        slug: a.slug,
        teamId: a.team?.id ?? null,
        objectId: a.object?.id ?? null,
        devOpsUrl: a.devOpsUrl ?? '',
        description: a.description ?? '',
        projKod: a.projKod ?? '',
        projKodDescription: a.projKodDescription ?? '',
        isActive: a.isActive,
      })
      form.values = Object.fromEntries(a.fields.map((f) => [f.fieldId, f.value ?? '']))
      form.multi = Object.fromEntries(a.fields.map((f) => [f.fieldId, f.values?.map((v) => v.value) ?? (f.value ? [f.value] : [])]))
      form.adding = {}
      form.contacts = {
        It: a.contacts.filter((c) => c.kind === 'It').map((c) => ({ key: ++keySeq, name: c.name, role: c.role ?? '', email: c.email ?? '' })),
        Verksamhet: a.contacts.filter((c) => c.kind === 'Verksamhet').map((c) => ({ key: ++keySeq, name: c.name, role: c.role ?? '', email: c.email ?? '' })),
      }
      form.assignmentIds = a.assignments.map((x) => x.id)
      document.title = `Redigera ${a.name} · PULS`
    }
    ready.value = true
    if (route.hash) {
      await nextTick()
      document.querySelector(route.hash)?.scrollIntoView({ block: 'start' })
    }
  } catch (e) {
    error.value = e
  }
}
watch(() => [route.name, route.params.slug], () => ['application-new', 'application-edit'].includes(route.name) && load(), { immediate: true })

const teams = computed(() => (store.planning?.teams ?? []).filter((t) => t.isActive || t.id === form.teamId))
const objects = computed(() => (store.planning?.objects ?? []).filter((o) => o.isActive || o.id === form.objectId))
const people = computed(() => (store.planning?.resources ?? []).filter((r) => r.isActive).map((r) => r.name).sort((a, b) => a.localeCompare(b, 'sv')))
const assignments = computed(() => store.planning?.assignments ?? [])
const linked = computed(() => form.assignmentIds.map((id) => assignments.value.find((a) => a.id === id)).filter(Boolean))
const addable = computed(() => assignments.value.filter((a) => !form.assignmentIds.includes(a.id)))
const addAsg = ref('')
function linkAssignment() {
  const id = Number(addAsg.value)
  if (id && !form.assignmentIds.includes(id)) form.assignmentIds.push(id)
  addAsg.value = ''
}

const slugError = computed(() => (form.slug && !isValidSlug(form.slug) ? 'Små bokstäver a–z, siffror och bindestreck.' : ''))
const projKodError = computed(() => appProjKodError(form.projKod, form.projKodDescription))
const urlError = computed(() => (form.devOpsUrl.trim() && !/^https?:\/\/\S+$/i.test(form.devOpsUrl.trim()) ? 'Länken ska börja med https://' : ''))
const fieldError = (f) => {
  const v = (form.values[f.id] ?? '').trim()
  if (f.type === 'Lank' && v && !/^(https?:\/\/|mailto:)\S+$/i.test(v)) return 'Länken ska börja med https://, http:// eller mailto:'
  return ''
}
const emailError = (c) => (c.email.trim() && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(c.email.trim()) ? 'E-postadressen ser inte rätt ut.' : '')
const isNewOption = (f) => {
  const v = (form.values[f.id] ?? '').trim().toLowerCase()
  return f.type === 'Lista' && v && !f.options.some((o) => o.value.toLowerCase() === v)
}
// Flera värden (v1.31): välj i listan eller skriv ett nytt och tryck Enter.
const chosen = (f) => form.multi[f.id] ?? []
const optionMatch = (f, text) => f.options.find((o) => o.value.toLowerCase() === text.trim().toLowerCase())
function addValue(f, text = form.adding[f.id] ?? '') {
  const v = text.trim()
  if (!v) return
  const value = optionMatch(f, v)?.value ?? v
  if (!chosen(f).some((x) => x.toLowerCase() === value.toLowerCase())) form.multi[f.id] = sortValues([...chosen(f), value])
  form.adding[f.id] = ''
}
// Ett val i listan läggs till direkt, ett nytt värde när man trycker Enter.
const pickValue = (f) => optionMatch(f, form.adding[f.id] ?? '') && addValue(f)
const removeValue = (f, value) => (form.multi[f.id] = chosen(f).filter((x) => x !== value))
const isNewMulti = (f) => chosen(f).some((v) => !optionMatch(f, v))
// Rollförslag för en kontaktperson: personens egna roller först, sedan övriga roller i registret.
const registryRoles = computed(() => allRoles(store.planning?.contacts ?? []))
function roleOptions(name) {
  const own = contactFor(name)?.roles ?? []
  return [...own, ...registryRoles.value.filter((r) => !own.some((o) => o.toLowerCase() === r.toLowerCase()))]
}
const addContact = (kind) => form.contacts[kind].push({ key: ++keySeq, name: '', role: '', email: '' })

async function save() {
  if (!form.name.trim()) return toast('Ange ett namn.', { type: 'error' })
  const anyError = slugError.value || urlError.value || projKodError.value || fields.value.some(fieldError) || [...form.contacts.It, ...form.contacts.Verksamhet].some(emailError)
  if (anyError) return toast('Rätta det som är markerat först.', { type: 'error' })
  busy.value = true
  try {
    const body = {
      name: form.name,
      // Adressen skickas bara när den ändrats, annars följer den namnet.
      slug: isNew.value ? form.slug || null : form.slug !== app.value.slug ? form.slug : null,
      teamId: form.teamId ?? 0,
      objectId: form.objectId ?? 0,
      devOpsUrl: form.devOpsUrl,
      description: form.description,
      projKod: form.projKod,
      projKodDescription: form.projKodDescription,
      isActive: form.isActive,
      fields: Object.fromEntries(
        fields.value.map((f) => [f.id, f.multiple && f.type === 'Lista' ? chosen(f).join('\n') || null : (form.values[f.id] ?? '').trim() || null]),
      ),
      contacts: ['It', 'Verksamhet'].flatMap((kind) =>
        form.contacts[kind].filter((c) => c.name.trim() || c.role.trim() || c.email.trim()).map((c) => ({ kind, name: c.name, role: c.role, email: c.email })),
      ),
      assignmentIds: form.assignmentIds,
    }
    const res = isNew.value ? await api.post('/api/applications', body) : await api.put(`/api/applications/${app.value.id}`, body)
    toast(isNew.value ? `Applikationen ${form.name.trim()} skapades.` : 'Applikationen är sparad.', { type: 'success' })
    loadPlanning(store.planningYear ?? store.year, { silent: true })
    router.push(`/applikationer/${res.slug}`)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}

async function remove() {
  const ok = await confirmDialog({
    title: 'Ta bort applikationen?',
    message: `${app.value.name} tas bort ur registret. Uppdragen och deras tidkoder finns kvar. Det går inte att ångra.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/applications/${app.value.id}`)
    toast('Applikationen togs bort.')
    loadPlanning(store.planningYear ?? store.year, { silent: true })
    router.push('/applikationer')
  } catch (e) {
    toastError(e)
  }
}

// Nytt uppdrag direkt härifrån: kopplas till applikationen när den sparas.
const asgDlg = reactive({ open: false })
function onAssignmentSaved(saved) {
  if (saved?.id && !form.assignmentIds.includes(saved.id)) form.assignmentIds.push(saved.id)
}
</script>

<template>
  <div class="page narrow">
    <nav class="crumbs" aria-label="Brödsmulor">
      <RouterLink to="/applikationer">Applikationer</RouterLink>
      <Icon name="chevron-right" :size="14" />
      <template v-if="app">
        <RouterLink :to="`/applikationer/${app.slug}`">{{ app.name }}</RouterLink>
        <Icon name="chevron-right" :size="14" />
      </template>
      <span>{{ isNew ? 'Ny applikation' : 'Redigera' }}</span>
    </nav>

    <div v-if="error" class="card empty">
      <h3>Kunde inte öppna applikationen</h3>
      <p>{{ error.message }}</p>
      <RouterLink class="btn" to="/applikationer">Visa alla applikationer</RouterLink>
    </div>
    <div v-else-if="!ready" class="skeleton" style="height: 400px; border-radius: 10px" />

    <form v-else class="stack form" @submit.prevent="save">
      <div class="page-head">
        <div>
          <h1>{{ isNew ? 'Ny applikation' : `Redigera ${app.name}` }}</h1>
          <p class="sub">Planerare och admin kan ändra. Ändringen loggas i ändringsloggen.</p>
        </div>
      </div>

      <section class="card">
        <header class="card-head"><h2>Grunduppgifter</h2></header>
        <div class="card-body form-grid">
          <label class="field"><span>Namn *</span><input v-model="form.name" class="input" required maxlength="120" autofocus /></label>
          <label class="field">
            <span>Förvaltande team</span>
            <select v-model="form.teamId" class="input">
              <option :value="null">– Inget –</option>
              <option v-for="t in teams" :key="t.id" :value="t.id">{{ t.name }}</option>
            </select>
          </label>
          <label class="field">
            <span>Förvaltningsobjekt</span>
            <select v-model="form.objectId" class="input">
              <option :value="null">– Inget –</option>
              <option v-for="o in objects" :key="o.id" :value="o.id">{{ o.name }}</option>
            </select>
          </label>
          <label class="field">
            <span>Länk till DevOps</span>
            <input v-model.trim="form.devOpsUrl" class="input" type="url" maxlength="500" placeholder="https://dev.azure.com/…" :aria-invalid="!!urlError" />
            <small v-if="urlError" class="danger-text">{{ urlError }}</small>
          </label>
          <label class="field">
            <span>Projektkod, valfri</span>
            <input
              v-model.trim="form.projKod"
              class="input code-input"
              maxlength="12"
              autocapitalize="characters"
              spellcheck="false"
              placeholder="t.ex. 994144IT"
              :aria-invalid="!!projKodError"
              aria-describedby="projkod-hint"
            />
            <small v-if="projKodError" id="projkod-hint" class="danger-text">{{ projKodError }}</small>
            <small v-else id="projkod-hint" class="faint">Visas också på uppdragen som gäller applikationen.</small>
          </label>
          <label class="field">
            <span>Beskrivning av projektkoden, valfri</span>
            <textarea v-model="form.projKodDescription" class="input" rows="2" :maxlength="DESCRIPTION_MAX" placeholder="Behövs sällan. T.ex. vad som bokas på koden." />
          </label>
          <label class="field full">
            <span>Adress</span>
            <span class="prefix">
              <span>/applikationer/</span>
              <input v-model.trim="form.slug" class="input" maxlength="60" :placeholder="slugify(form.name) || 'skapas från namnet'" :aria-invalid="!!slugError" @blur="form.slug = slugify(form.slug) || form.slug" />
            </span>
            <small v-if="slugError" class="danger-text">{{ slugError }}</small>
            <small v-else-if="app && form.slug !== app.slug" class="faint">Den gamla länken /applikationer/{{ app.slug }} fortsätter att fungera.</small>
          </label>
          <label class="field full">
            <span>Beskrivning</span>
            <textarea v-model="form.description" class="input" rows="3" maxlength="2000" placeholder="Vad applikationen gör och vilka som använder den." />
          </label>
          <label class="checkbox full">
            <input v-model="form.isActive" type="checkbox" /> Aktiv (avvecklade applikationer visas bara för planerare)
          </label>
        </div>
      </section>

      <section class="card">
        <header class="card-head">
          <h2>Teknik</h2>
          <span class="spacer" />
          <RouterLink v-if="isAdmin" class="small" to="/admin/applikationsfalt">Ändra fälten</RouterLink>
          <span v-else class="hint">Fälten styrs av admin</span>
        </header>
        <div v-if="!fields.length" class="card-body muted">Det finns inga fält i registret.</div>
        <div v-else class="card-body form-grid">
          <template v-for="f in fields" :key="f.id">
          <div v-if="f.type === 'Lista' && f.multiple" class="field" role="group" :aria-labelledby="`multi-${f.id}`">
            <span :id="`multi-${f.id}`">{{ f.name }} <span class="faint xs">· flera värden</span></span>
            <div v-if="chosen(f).length" class="tags multi-tags">
              <span v-for="v in chosen(f)" :key="v" class="tag removable">
                {{ v }}
                <button type="button" :aria-label="`Ta bort ${v}`" :title="`Ta bort ${v}`" @click="removeValue(f, v)"><Icon name="x" :size="12" /></button>
              </span>
            </div>
            <input
              v-model="form.adding[f.id]"
              class="input"
              :list="`opts-${f.id}`"
              maxlength="100"
              :placeholder="chosen(f).length ? 'Lägg till fler' : 'Välj eller skriv'"
              :aria-label="`Lägg till värde i ${f.name}`"
              @input="pickValue(f)"
              @keydown.enter.prevent="addValue(f)"
              @blur="addValue(f)"
            />
            <datalist :id="`opts-${f.id}`"><option v-for="o in f.options.filter((o) => !chosen(f).includes(o.value))" :key="o.id" :value="o.value" /></datalist>
            <small v-if="isNewMulti(f)" class="faint">Nya värden läggs till i listan.</small>
          </div>
          <label v-else class="field">
            <span>{{ f.name }}</span>
            <template v-if="f.type === 'Lista'">
              <input v-model="form.values[f.id]" class="input" :list="`opts-${f.id}`" maxlength="100" placeholder="Välj eller skriv" />
              <datalist :id="`opts-${f.id}`"><option v-for="o in f.options" :key="o.id" :value="o.value" /></datalist>
              <small v-if="isNewOption(f)" class="faint">Nytt värde – läggs till i listan.</small>
            </template>
            <template v-else>
              <input v-model="form.values[f.id]" class="input" :type="f.type === 'Lank' ? 'url' : 'text'" :maxlength="f.type === 'Lank' ? 500 : 500" :aria-invalid="!!fieldError(f)" />
              <small v-if="fieldError(f)" class="danger-text">{{ fieldError(f) }}</small>
            </template>
          </label>
          </template>
        </div>
      </section>

      <section class="card">
        <header class="card-head"><h2>Kontaktpersoner</h2></header>
        <div class="card-body stack">
          <div v-for="(label, kind) in { It: 'IT (utanför teamet)', Verksamhet: 'Verksamheten' }" :key="kind" class="stack tight">
            <div class="row">
              <h3 class="sub-head">{{ label }}</h3>
              <span class="spacer" />
              <button type="button" class="btn sm" @click="addContact(kind)"><Icon name="plus" :size="14" /> Lägg till</button>
            </div>
            <p v-if="!form.contacts[kind].length" class="faint small">Ingen angiven.</p>
            <div v-for="(c, i) in form.contacts[kind]" :key="c.key" class="contact-row">
              <label class="field"><span>Namn</span><ContactInput v-model="c.name" :extra="people" :hint="false" /></label>
              <!-- Tomma fält visar uppgifterna ur kontaktregistret (v1.14). -->
              <!-- Har kontaktpersonen flera roller (v1.37.3) föreslås de först, så att rätt roll för applikationen kan väljas. -->
              <label class="field">
                <span>Roll</span>
                <input v-model="c.role" class="input" maxlength="120" :list="`roles-${c.key}`" :placeholder="contactFor(c.name)?.role ?? 't.ex. Objektägare'" />
                <datalist :id="`roles-${c.key}`">
                  <option v-for="r in roleOptions(c.name)" :key="r" :value="r" />
                </datalist>
              </label>
              <label class="field">
                <span>E-post</span>
                <input v-model.trim="c.email" class="input" type="email" maxlength="200" :placeholder="contactFor(c.name)?.email ?? ''" :aria-invalid="!!emailError(c)" />
                <small v-if="emailError(c)" class="danger-text">{{ emailError(c) }}</small>
              </label>
              <button type="button" class="btn ghost icon sm danger" :aria-label="`Ta bort ${c.name || 'kontaktpersonen'}`" @click="form.contacts[kind].splice(i, 1)"><Icon name="trash" :size="15" /></button>
              <small v-if="contactFor(c.name)" class="row-hint muted">
                <Icon name="contact" :size="12" />
                <span>Kontaktperson{{ contactDetails(contactFor(c.name)) ? `: ${contactDetails(contactFor(c.name))}` : '' }}. Tomma fält visar uppgifterna ur kontaktregistret.</span>
                <SubstituteBadge :name="c.name" />
              </small>
            </div>
          </div>
        </div>
      </section>

      <section id="uppdrag" class="card">
        <header class="card-head">
          <h2>Uppdrag och tidkoder</h2>
          <span class="spacer" />
          <button type="button" class="btn sm" @click="asgDlg.open = true"><Icon name="plus" :size="14" /> Nytt uppdrag</button>
        </header>
        <div class="card-body stack">
          <p class="muted small">Tidkoderna sitter på uppdragen. Oftast har en applikation ett uppdrag, ibland flera (t.ex. förvaltning och vidareutveckling).</p>
          <div v-for="a in linked" :key="a.id" class="asg-row">
            <span class="asg-name">
              <strong>{{ a.name }}</strong>
              <span class="badge" :class="`st-${a.status}`">{{ STATUS[a.status] }}</span>
            </span>
            <TimeCode v-if="defaultCode(a.timeCodes)" :code="defaultCode(a.timeCodes)" :more="a.timeCodes.length - 1" />
            <span v-else class="faint small">Ingen tidkod</span>
            <button type="button" class="btn ghost icon sm" :aria-label="`Ta bort kopplingen till ${a.name}`" @click="form.assignmentIds = form.assignmentIds.filter((x) => x !== a.id)"><Icon name="x" :size="14" /></button>
          </div>
          <select v-if="addable.length" v-model="addAsg" class="input add-asg" aria-label="Koppla uppdrag" @change="linkAssignment">
            <option value="">+ Koppla uppdrag …</option>
            <option v-for="a in addable" :key="a.id" :value="a.id">{{ a.name }}{{ a.timeCodes?.length ? ` (${defaultCode(a.timeCodes).text})` : '' }}</option>
          </select>
        </div>
      </section>

      <div class="row wrap actions">
        <button class="btn primary" type="submit" :disabled="busy || !form.name.trim()">{{ isNew ? 'Skapa' : 'Spara' }}</button>
        <RouterLink class="btn" :to="app ? `/applikationer/${app.slug}` : '/applikationer'">Avbryt</RouterLink>
        <span class="spacer" />
        <button v-if="app" class="btn danger" type="button" @click="remove">Ta bort</button>
      </div>
    </form>

    <AssignmentDialog
      v-if="asgDlg.open"
      :defaults="{ name: form.name, objectId: form.objectId }"
      @close="asgDlg.open = false"
      @saved="onAssignmentSaved"
    />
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
.code-input {
  font-family: var(--mono);
  text-transform: uppercase;
}
.code-input::placeholder {
  font-family: var(--font);
  text-transform: none;
}
.sub-head {
  margin: 0;
  font-size: var(--fs-sm);
  font-weight: 650;
  color: var(--text-muted);
  text-transform: uppercase;
  letter-spacing: 0.04em;
}
.contact-row {
  display: grid;
  grid-template-columns: minmax(0, 1.2fr) minmax(0, 1fr) minmax(0, 1.2fr) auto;
  gap: var(--sp-2);
  align-items: end;
}
.contact-row > .btn {
  margin-bottom: 3px;
}
.row-hint {
  grid-column: 1 / -1;
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 4px;
  margin-top: -2px;
}
.asg-row {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  padding: 6px 10px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
}
.asg-name {
  display: flex;
  align-items: center;
  gap: 8px;
  flex: 1;
  min-width: 0;
}
.add-asg {
  max-width: 360px;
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
  .contact-row {
    grid-template-columns: minmax(0, 1fr) auto;
  }
  .contact-row > .field:not(:first-child) {
    grid-column: 1 / 2;
  }
  .asg-row {
    flex-wrap: wrap;
  }
}
.multi-tags {
  margin-bottom: 6px;
}
</style>
