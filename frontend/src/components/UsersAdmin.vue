<script setup>
// Användare: grundroll och tilläggsroller, koppling till resurs (för Teammedlem) och konton för flera resurser på en gång.
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { store, toast, toastError } from '../store.js'
import { ROLES, ROLE_DESCRIPTIONS, fmtDateTime } from '../utils/format.js'
import { EXTRA_ROLES, FUTURE_ROLES, ROLE_ORDER, extraRolesOf, matchesRole } from '../utils/roles.js'
import { slugify } from '../utils/richtext.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'

const props = defineProps({ users: { type: Array, required: true } })
const emit = defineEmits(['changed'])

const q = ref('')
const roleFilter = ref('')

const resources = computed(() => [...(store.planning?.resources ?? [])].sort((a, b) => a.name.localeCompare(b.name, 'sv')))
const resourceById = computed(() => new Map(resources.value.map((r) => [r.id, r])))
const linkedIds = computed(() => new Set(props.users.filter((u) => u.resourceId).map((u) => u.resourceId)))
const withoutAccount = computed(() => resources.value.filter((r) => r.isActive && !linkedIds.value.has(r.id)))

const filtered = computed(() => {
  const t = q.value.trim().toLowerCase()
  return props.users.filter(
    (u) =>
      matchesRole(u, roleFilter.value) &&
      (!t || `${u.displayName} ${u.userName} ${u.email ?? ''} ${resourceById.value.get(u.resourceId)?.name ?? ''}`.toLowerCase().includes(t)),
  )
})
const roleCount = (r) => props.users.filter((u) => matchesRole(u, r)).length

// Engångslösenord som är lätt att läsa av (samma format som servern).
function oneTimePassword() {
  const chars = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
  const rnd = crypto.getRandomValues(new Uint32Array(10))
  const s = [...rnd].map((n) => chars[n % chars.length]).join('')
  return `${s.slice(0, 3)}-${s.slice(3, 7)}-${s.slice(7)}`
}
function suggestUserName(name) {
  const base = slugify(name).split('-').filter(Boolean).join('.') || 'anvandare'
  const taken = new Set(props.users.map((u) => u.userName))
  let c = base
  for (let i = 2; taken.has(c); i++) c = `${base}${i}`
  return c
}
async function copy(text, what = 'Lösenordet') {
  try {
    await navigator.clipboard.writeText(text)
    toast(`${what} är kopierat.`, { type: 'success' })
  } catch {
    toast(text, { timeout: 10000 })
  }
}

// ---------- Ny / redigera ----------
const form = reactive({ open: false, user: null, data: {}, resetPassword: false, busy: false })
function openForm(user = null) {
  Object.assign(form, {
    open: true,
    user,
    busy: false,
    resetPassword: false,
    data: user
      ? { displayName: user.displayName, userName: user.userName, role: user.role, extraRoles: extraRolesOf(user), resourceId: user.resourceId ?? 0, password: '', mustChangePassword: user.mustChangePassword, isActive: user.isActive }
      : { displayName: '', userName: '', role: 'Teammedlem', extraRoles: [], resourceId: 0, password: oneTimePassword(), mustChangePassword: true, isActive: true },
  })
}
// Välj resurs för ett nytt konto: namn och användarnamn fylls i.
watch(
  () => form.data.resourceId,
  (id, old) => {
    if (form.user || !id || id === old) return
    const r = resourceById.value.get(id)
    if (!r) return
    form.data.displayName = r.name
    form.data.userName = suggestUserName(r.name)
  },
)
const resourceOptions = computed(() =>
  resources.value.filter((r) => !linkedIds.value.has(r.id) || r.id === form.user?.resourceId),
)
const needsResource = computed(() => form.data.role === 'Teammedlem' && !form.data.resourceId)
function toggleExtra(key, on) {
  const set = new Set(form.data.extraRoles)
  on ? set.add(key) : set.delete(key)
  form.data.extraRoles = EXTRA_ROLES.map((r) => r.key).filter((k) => set.has(k))
}
function toggleReset(on) {
  form.resetPassword = on
  form.data.password = on ? oneTimePassword() : ''
  if (on) form.data.mustChangePassword = true
}

async function save() {
  if (needsResource.value) return toast('En teammedlem måste vara kopplad till en resurs.', { type: 'error' })
  form.busy = true
  try {
    const body = { ...form.data, password: form.data.password || null }
    if (form.user) await api.put(`/api/users/${form.user.id}`, body)
    else await api.post('/api/users', body)
    toast(form.user ? 'Användaren är sparad.' : `Användaren ${body.userName} är skapad.`, { type: 'success' })
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  } finally {
    form.busy = false
  }
}

async function remove(u) {
  const ok = await confirmDialog({
    title: 'Ta bort användare?',
    message: `${u.displayName} (${u.userName}) tas bort. Personens sida och planering ligger kvar.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/users/${u.id}`)
    toast('Användaren är borttagen.')
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  }
}

// ---------- SSO (v1.26) ----------
const userById = computed(() => new Map(props.users.map((u) => [u.id, u])))
// SSO-konton som går att koppla ihop med kontot som redigeras (det nya kontot blir inaktivt).
const ssoCandidates = computed(() =>
  props.users
    .filter((u) => u.sso && u.id !== form.user?.id)
    .sort((a, b) => (b.lastLoginAt ?? '').localeCompare(a.lastLoginAt ?? '')),
)
const link = reactive({ ssoUserId: 0, busy: false })
function loginMethod(u) {
  if (u.sso && u.hasPassword !== false) return 'SSO och lösenord'
  if (u.sso) return 'SSO'
  return u.hasPassword === false ? 'Ingen' : 'Lösenord'
}

async function linkSso() {
  const source = userById.value.get(link.ssoUserId)
  if (!source || !form.user) return
  const ok = await confirmDialog({
    title: 'Koppla ihop kontona?',
    message:
      `${form.user.displayName} (${form.user.userName}) loggar sedan in med SSO som ${source.email ?? source.userName}. ` +
      `Rollen, historiken och personsidan för ${form.user.userName} behålls. SSO-kontot ${source.userName} blir inaktivt.`,
    confirmLabel: 'Koppla ihop',
  })
  if (!ok) return
  link.busy = true
  try {
    await api.post(`/api/users/${form.user.id}/sso-link`, { ssoUserId: source.id })
    toast('Kontona är ihopkopplade.', { type: 'success' })
    link.ssoUserId = 0
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  } finally {
    link.busy = false
  }
}

async function unlinkSso() {
  if (!form.user) return
  const ok = await confirmDialog({
    title: 'Koppla bort SSO?',
    message: `${form.user.displayName} kan då bara logga in med lösenord, tills kontot kopplas till SSO igen.`,
    confirmLabel: 'Koppla bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`/api/users/${form.user.id}/sso-link`)
    toast('SSO-kopplingen är borttagen.')
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  }
}

// ---------- Konton för flera resurser ----------
const bulk = reactive({ selected: new Set(), busy: false, created: null })
const allSelected = computed(() => withoutAccount.value.length > 0 && withoutAccount.value.every((r) => bulk.selected.has(r.id)))
function toggleAll(on) {
  bulk.selected = new Set(on ? withoutAccount.value.map((r) => r.id) : [])
}
function toggleOne(id, on) {
  const s = new Set(bulk.selected)
  on ? s.add(id) : s.delete(id)
  bulk.selected = s
}
async function createBulk() {
  bulk.busy = true
  try {
    bulk.created = await api.post('/api/users/bulk', { resourceIds: [...bulk.selected], role: 'Teammedlem' })
    bulk.selected = new Set()
    emit('changed')
  } catch (e) {
    toastError(e)
  } finally {
    bulk.busy = false
  }
}
const createdText = computed(() =>
  (bulk.created ?? []).map((c) => `${c.displayName}\t${c.userName}\t${c.password}`).join('\n'),
)

// Behörigheter per roll (samma som servern). De två sista kolumnerna är vad tilläggsrollerna lägger till ovanpå grundrollen.
const matrix = [
  { label: 'Se allt', v: ['✓', '✓', '✓', '✓', '–', '–'] },
  { label: 'Söka', v: ['✓', '✓', '✓', '✓', '–', '–'] },
  { label: 'Exportera Excel', v: ['✓', '✓', '✓', '✓', '–', '–'] },
  { label: 'Redigera egen personsida', v: ['–', '✓', 'Om kopplad', '✓', '–', '–'] },
  { label: 'Ändra planering, uppdrag och teamsidor', v: ['–', '–', '✓', '✓', '–', '–'] },
  { label: 'Checklistor: starta Börjar och lämna över', v: ['–', '–', '✓', '✓', '–', '–'] },
  { label: 'Checklistor: starta Slutar', v: ['–', '–', '–', '✓', '–', 'Sina'] },
  { label: 'Kompetensmatris och kurser: ändra', v: ['–', '–', '–', '✓', '✓', '–'] },
  { label: 'Andras kompetensplaner och planperioder', v: ['–', '–', '–', '✓', '✓', '–'] },
  { label: 'JSON, planeringsimport och backup', v: ['–', '–', '–', '✓', '–', '–'] },
  { label: 'Användare, roller, mallar, inställningar', v: ['–', '–', '–', '✓', '–', '–'] },
]
</script>

<template>
  <div class="users-layout">
    <div class="stack">
      <section class="card">
        <header class="card-head wrap">
          <h3>Användare <span class="chip">{{ users.length }}</span></h3>
          <span class="spacer" />
          <label class="sr-only" for="user-role-filter">Visa roll</label>
          <select id="user-role-filter" v-model="roleFilter" class="input sm-input">
            <option value="">Alla roller</option>
            <optgroup label="Grundroll">
              <option v-for="r in ROLE_ORDER" :key="r" :value="r">{{ ROLES[r] }} ({{ roleCount(r) }})</option>
            </optgroup>
            <optgroup label="Tilläggsroll">
              <option v-for="r in EXTRA_ROLES" :key="r.key" :value="r.key">{{ r.label }} ({{ roleCount(r.key) }})</option>
            </optgroup>
          </select>
          <div class="search">
            <Icon name="search" :size="14" />
            <input v-model="q" class="input" type="search" placeholder="Sök…" aria-label="Sök användare" />
          </div>
          <button class="btn primary sm" type="button" @click="openForm()"><Icon name="plus" :size="14" /> Ny användare</button>
        </header>
        <div class="table-wrap">
          <table class="table">
            <thead>
              <tr>
                <th>Användare</th>
                <th>Grundroll</th>
                <th>Tilläggsroller</th>
                <th>Kopplad resurs</th>
                <th>Senast inloggad</th>
                <th class="actions"><span class="sr-only">Åtgärder</span></th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="u in filtered" :key="u.id" :class="{ inactive: !u.isActive }" @dblclick="openForm(u)">
                <td>
                  <strong>{{ u.displayName }}</strong>
                  <span v-if="u.sso" class="chip sso" title="Loggar in med SSO">SSO</span>
                  <span class="mono faint">{{ u.userName }}</span>
                  <span v-if="u.email && u.email !== u.userName" class="faint xs block">{{ u.email }}</span>
                  <span v-if="u.mergedIntoUserId" class="faint xs block">Ihopkopplat med {{ userById.get(u.mergedIntoUserId)?.displayName ?? 'ett annat konto' }}</span>
                </td>
                <td>
                  <span class="badge" :class="`role-${u.role}`">{{ ROLES[u.role] }}</span>
                  <span v-if="!u.isActive" class="chip">Inaktiv</span>
                </td>
                <td>
                  <span v-for="r in extraRolesOf(u)" :key="r" class="badge extra">{{ r }}</span>
                  <span v-if="!extraRolesOf(u).length" class="faint">–</span>
                </td>
                <td>
                  <RouterLink v-if="resourceById.get(u.resourceId)" :to="`/person/${resourceById.get(u.resourceId).slug}`">
                    {{ resourceById.get(u.resourceId).name }}
                  </RouterLink>
                  <span v-else class="faint">–</span>
                </td>
                <td>
                  {{ u.lastLoginAt ? fmtDateTime(u.lastLoginAt) : 'Aldrig' }}
                  <span v-if="u.mustChangePassword" class="faint xs block">Byter lösenord vid inloggning</span>
                </td>
                <td class="actions">
                  <button class="btn ghost icon sm" :aria-label="`Redigera ${u.displayName}`" @click="openForm(u)"><Icon name="edit" :size="15" /></button>
                  <button class="btn ghost icon sm danger" :aria-label="`Ta bort ${u.displayName}`" @click="remove(u)"><Icon name="trash" :size="15" /></button>
                </td>
              </tr>
              <tr v-if="!filtered.length">
                <td colspan="6" class="muted" style="text-align: center; padding: 24px">Inga användare matchar.</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>

      <section class="card">
        <header class="card-head"><h3>Roller</h3></header>
        <div class="table-wrap">
          <table class="table matrix">
            <thead>
              <tr>
                <th><span class="sr-only">Behörighet</span></th>
                <th v-for="r in ROLE_ORDER" :key="r" class="c">{{ ROLES[r] }}</th>
                <th v-for="r in EXTRA_ROLES" :key="r.key" class="c extra-col" :title="`Tilläggsrollen ${r.label}`">+ {{ r.short }}</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="m in matrix" :key="m.label">
                <th scope="row">{{ m.label }} <span v-if="m.soon" class="chip soon">Kommer</span></th>
                <td v-for="(v, i) in m.v" :key="i" class="c" :class="{ yes: v === '✓', no: v === '–' }">{{ v }}</td>
              </tr>
            </tbody>
          </table>
        </div>
        <div class="card-body stack faint small">
          <p>Grundrollen avgör det mesta. En tilläggsroll lägger till behörigheter ovanpå grundrollen och kan kombineras med vilken grundroll som helst. Kolumnen + Samordnare visar vad tilläggsrollen Utbildningssamordnare lägger till. Tilläggsrollen Funktionschef ger medarbetarsamtalen och Mina medarbetare för de personer där kontot är satt som chef.</p>
          <p>En ändrad roll gäller direkt. Den som är inloggad ser ändringen i menyn när sidan laddas om.</p>
        </div>
      </section>
    </div>

    <div class="stack side">
      <section class="card">
        <header class="card-head"><h3>Resurser utan konto</h3></header>
        <div class="card-body stack">
          <p v-if="!withoutAccount.length" class="muted small">Alla aktiva resurser har ett konto.</p>
          <template v-else>
            <label class="checkbox"><input type="checkbox" :checked="allSelected" @change="toggleAll($event.target.checked)" /> <strong>Markera alla ({{ withoutAccount.length }})</strong></label>
            <div class="res-list">
              <label v-for="r in withoutAccount" :key="r.id" class="checkbox">
                <input type="checkbox" :checked="bulk.selected.has(r.id)" @change="toggleOne(r.id, $event.target.checked)" />
                {{ r.name }} <span class="faint small">{{ r.role }}</span>
              </label>
            </div>
            <button class="btn primary" type="button" :disabled="!bulk.selected.size || bulk.busy" @click="createBulk">
              Skapa {{ bulk.selected.size || '' }} {{ bulk.selected.size === 1 ? 'konto' : 'konton' }} som Teammedlem
            </button>
            <p class="faint small">Användarnamnen blir förnamn.efternamn. Engångslösenorden visas en gång efteråt och måste bytas vid första inloggningen.</p>
          </template>
        </div>
      </section>

    </div>

    <Modal
      v-if="form.open"
      variant="drawer"
      width="520px"
      :title="form.user ? 'Redigera användare' : 'Ny användare'"
      :subtitle="form.user?.displayName ?? ''"
      @close="form.open = false"
    >
      <form id="user-form" class="stack" @submit.prevent="save">
        <label class="field">
          <span>Kopplad resurs</span>
          <select v-model.number="form.data.resourceId" class="input">
            <option :value="0">– Ingen –</option>
            <option v-for="r in resourceOptions" :key="r.id" :value="r.id">{{ r.name }}{{ r.isActive ? '' : ' (inaktiv)' }}</option>
          </select>
          <small :class="needsResource ? 'danger-text' : 'faint'">Krävs för Teammedlem. Personen kan då redigera sin egen sida.</small>
        </label>
        <div class="form-grid">
          <label class="field"><span>Namn *</span><input v-model="form.data.displayName" class="input" required /></label>
          <label class="field">
            <span>Användarnamn *</span>
            <input v-model.trim="form.data.userName" class="input mono-input" required :readonly="!!form.user" autocomplete="off" />
          </label>
        </div>

        <fieldset class="field roles">
          <legend>Grundroll</legend>
          <label v-for="r in ROLE_ORDER" :key="r" class="pick" :class="{ on: form.data.role === r }">
            <input v-model="form.data.role" type="radio" name="role" :value="r" />
            <span><strong>{{ ROLES[r] }}</strong><span class="muted small">{{ ROLE_DESCRIPTIONS[r] }}</span></span>
          </label>
        </fieldset>

        <fieldset class="field roles">
          <legend>Tilläggsroller <span class="faint">· kan kombineras med vilken grundroll som helst</span></legend>
          <label v-for="r in EXTRA_ROLES" :key="r.key" class="pick" :class="{ on: form.data.extraRoles.includes(r.key) }">
            <input type="checkbox" :checked="form.data.extraRoles.includes(r.key)" @change="toggleExtra(r.key, $event.target.checked)" />
            <span><strong>{{ r.label }}</strong><span class="muted small">{{ r.description }}</span></span>
          </label>
          <label v-for="r in FUTURE_ROLES" :key="r.key" class="pick disabled">
            <input type="checkbox" disabled />
            <span><strong>{{ r.label }} <span class="chip soon">Kommer senare</span></strong><span class="muted small">{{ r.description }}</span></span>
          </label>
          <small v-if="form.data.role === 'Admin'" class="faint">Admin har redan samma åtkomst som utbildningssamordnaren.</small>
        </fieldset>

        <div v-if="form.user" class="field">
          <span>Inloggning</span>
          <p class="small">
            {{ loginMethod(form.user) }}<template v-if="form.user.email"> · <span class="mono">{{ form.user.email }}</span></template>
          </p>
          <small v-if="form.user.ssoRoleGroup" class="faint">Rollen kom från gruppen {{ form.user.ssoRoleGroup }} när kontot skapades. Sedan ändras den här.</small>
          <div v-if="form.user.sso" class="pw-row">
            <button type="button" class="btn sm" @click="unlinkSso"><Icon name="x" :size="14" /> Koppla bort SSO</button>
          </div>
          <template v-else-if="ssoCandidates.length">
            <label class="field">
              <span class="small">Koppla ihop med ett SSO-konto</span>
              <div class="pw-row">
                <select v-model.number="link.ssoUserId" class="input" aria-label="SSO-konto att koppla ihop med">
                  <option :value="0">– Välj SSO-konto –</option>
                  <option v-for="c in ssoCandidates" :key="c.id" :value="c.id">
                    {{ c.displayName }} · {{ c.email ?? c.userName }}{{ c.lastLoginAt ? ` · ${fmtDateTime(c.lastLoginAt)}` : '' }}
                  </option>
                </select>
                <button type="button" class="btn" :disabled="!link.ssoUserId || link.busy" @click="linkSso"><Icon name="link" :size="14" /> Koppla ihop</button>
              </div>
            </label>
            <small class="faint">För den som har loggat in med SSO och fått ett nytt konto. Det här kontot får SSO-inloggningen och behåller roll, historik och personsida. Det nya kontot blir inaktivt.</small>
          </template>
        </div>

        <div class="field">
          <span>Lösenord</span>
          <label v-if="form.user" class="checkbox"><input type="checkbox" :checked="form.resetPassword" @change="toggleReset($event.target.checked)" /> {{ form.user.hasPassword === false ? 'Ge kontot ett engångslösenord' : 'Återställ med ett engångslösenord' }}</label>
          <small v-if="form.user?.hasPassword === false && !form.resetPassword" class="faint">Kontot har inget lösenord och loggar bara in med SSO.</small>
          <div v-if="!form.user || form.resetPassword" class="pw-row">
            <input v-model="form.data.password" class="input mono-input" minlength="6" required autocomplete="new-password" aria-label="Engångslösenord" />
            <button type="button" class="btn" @click="copy(form.data.password)"><Icon name="copy" :size="14" /> Kopiera</button>
            <button type="button" class="btn" @click="form.data.password = oneTimePassword()"><Icon name="refresh" :size="14" /> Nytt</button>
          </div>
          <small v-if="!form.user || form.resetPassword" class="faint">Engångslösenord. Ge det till personen på ett säkert sätt.</small>
        </div>
        <label class="checkbox"><input v-model="form.data.mustChangePassword" type="checkbox" /> Måste bytas vid första inloggningen</label>
        <label class="checkbox"><input v-model="form.data.isActive" type="checkbox" /> Aktiv</label>
      </form>
      <template #footer>
        <button v-if="form.user" class="btn danger" type="button" @click="remove(form.user)">Ta bort</button>
        <span class="spacer" />
        <button class="btn" type="button" @click="form.open = false">Avbryt</button>
        <button class="btn primary" type="submit" form="user-form" :disabled="form.busy">{{ form.user ? 'Spara' : 'Skapa användare' }}</button>
      </template>
    </Modal>

    <Modal v-if="bulk.created" title="Konton skapade" :subtitle="`${bulk.created.length} nya konton som Teammedlem`" width="620px" @close="bulk.created = null">
      <div class="stack">
        <div class="notice warn"><Icon name="alert" :size="16" /><span>Lösenorden visas bara nu. Kopiera dem innan du stänger.</span></div>
        <div class="table-wrap">
          <table class="table">
            <thead>
              <tr><th>Namn</th><th>Användarnamn</th><th>Engångslösenord</th></tr>
            </thead>
            <tbody>
              <tr v-for="c in bulk.created" :key="c.id">
                <td>{{ c.displayName }}</td>
                <td class="mono">{{ c.userName }}</td>
                <td class="mono">{{ c.password }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
      <template #footer>
        <button class="btn" type="button" @click="copy(createdText, 'Listan')"><Icon name="copy" :size="14" /> Kopiera alla</button>
        <button class="btn primary" type="button" @click="bulk.created = null">Klar</button>
      </template>
    </Modal>
  </div>
</template>

<style scoped>
.users-layout {
  display: grid;
  grid-template-columns: minmax(0, 2fr) minmax(300px, 1fr);
  gap: var(--sp-4);
  align-items: start;
}
.card-head.wrap {
  flex-wrap: wrap;
}
.card-head h3 {
  display: flex;
  align-items: center;
  gap: 8px;
}
.sm-input {
  width: auto;
  height: 30px;
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 180px;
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
.mono,
.mono-input {
  font-family: var(--mono);
  font-size: var(--fs-sm);
}
td .mono {
  display: block;
}
.block {
  display: block;
}
tr.inactive td {
  color: var(--text-faint);
}
.badge.role-Lasare {
  background: var(--surface-3);
  color: var(--text-muted);
}
.badge.role-Teammedlem {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.badge.role-Planerare {
  background: var(--accent-soft);
  color: var(--accent);
}
.badge.role-Admin {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
/* Tilläggsroll: ram i stället för fyllning, så att den skiljer sig från grundrollen. */
.badge.extra {
  background: transparent;
  color: var(--accent);
  box-shadow: inset 0 0 0 1px var(--accent);
  margin: 1px 4px 1px 0;
}
.chip.soon {
  margin-left: 4px;
  font-weight: 500;
}
.matrix .extra-col {
  color: var(--accent);
}
.res-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 280px;
  overflow: auto;
  padding-left: 2px;
}
.matrix th[scope='row'] {
  white-space: normal;
  font-weight: 500;
  color: var(--text);
  text-transform: none;
  letter-spacing: 0;
  font-size: var(--fs-table);
}
.matrix .c {
  text-align: center;
  white-space: nowrap;
}
.matrix .yes {
  color: var(--success);
  font-weight: 700;
}
.matrix .no {
  color: var(--text-faint);
}
.roles {
  border: 0;
  padding: 0;
  margin: 0;
  gap: 6px;
}
.roles legend {
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
  margin-bottom: 4px;
}
.pick {
  display: flex;
  align-items: flex-start;
  gap: 10px;
  padding: 10px 12px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  cursor: pointer;
  transition:
    border-color var(--dur-1),
    background var(--dur-1);
}
.pick:hover {
  border-color: var(--border-strong);
}
.pick.on {
  border-color: var(--accent);
  background: var(--accent-soft);
}
.pick.disabled {
  cursor: default;
  opacity: 0.6;
}
.pick.disabled:hover {
  border-color: var(--border);
}
.pick input {
  margin-top: 3px;
  accent-color: var(--accent);
}
.pick > span {
  display: flex;
  flex-direction: column;
}
.pw-row {
  display: flex;
  gap: var(--sp-2);
}
@media (max-width: 1100px) {
  .users-layout {
    grid-template-columns: minmax(0, 1fr);
  }
}
@media (max-width: 767px) {
  .search {
    width: 100%;
    order: 5;
  }
  .pw-row {
    flex-wrap: wrap;
  }
}
</style>
