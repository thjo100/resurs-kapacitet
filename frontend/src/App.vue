<script setup>
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  store,
  canEdit,
  loadVersion,
  loadWorkdays,
  loadPlanning,
  setTheme,
  toggleSidebarPinned,
  toggleTopbarPinned,
  setYear,
  logout,
  loadMe,
  startPolling,
  unseenReleases,
  markReleasesSeen,
  toastError,
  toast,
  loadFeedbackSummary,
  isCoordinator,
  hasRole,
  loadSecurityAlerts,
  loadAbsenceInbox,
  loadLeadership,
  absencesEnabled,
} from './store.js'
import { api } from './api.js'
import { ROLES, fmtTime } from './utils/format.js'
import { roleLabel } from './utils/roles.js'
import { confirmState, closeConfirm } from './components/dialogs.js'
import Icon from './components/Icon.vue'
import Toasts from './components/Toasts.vue'
import Modal from './components/Modal.vue'
import GlobalSearch from './components/GlobalSearch.vue'
import PersonPhoto from './components/PersonPhoto.vue'
import FeedbackDialog from './components/FeedbackDialog.vue'

// Surfplatta är alltid ikonrad; mobil har bottennavigering (inga dolda menyer).
const mqTablet = window.matchMedia('(min-width: 768px) and (max-width: 1199px)')
const mqMobile = window.matchMedia('(max-width: 767px)')
const isTablet = ref(mqTablet.matches)
const isMobile = ref(mqMobile.matches)
mqTablet.addEventListener('change', (e) => (isTablet.value = e.matches))
mqMobile.addEventListener('change', (e) => (isMobile.value = e.matches))
const sideRail = computed(() => !store.ui.sidebarPinned || isTablet.value)
const topHidden = computed(() => !store.ui.topbarPinned && !isMobile.value)

const route = useRoute()
const router = useRouter()

const nav = computed(() =>
  [
    {
      to: '/',
      name: 'overview',
      label: 'Översikt',
      icon: 'dashboard',
      dot: store.security.new > 0,
      dotLabel: 'Nya säkerhetslarm',
      alarm: store.security.new > 0,
    },
    // Menyn är grupperad med rubriker (v1.37.3, förslag #18). De fyra första är också bottenmenyn i mobilen.
    { group: 'Planering', to: '/planering', name: 'planning', label: 'Planering', icon: 'table' },
    { group: 'Planering', to: '/backlogg', name: 'backlog', label: 'Backlogg', icon: 'inbox' },
    { group: 'Planering', to: '/uppdrag', name: 'assignments', label: 'Uppdrag', icon: 'briefcase', match: ['assignments', 'assignment'] },
    // Planerad frånvaro (v1.32), för inloggade. Pricken visar frånvaro att godkänna och nya notiser.
    absencesEnabled.value && {
      group: 'Planering',
      to: '/franvaro',
      name: 'absences',
      label: 'Frånvaro',
      icon: 'calendar',
      dot: (store.absenceInbox?.count ?? 0) > 0,
      dotLabel: 'Frånvaro att hantera',
    },
    // Kalendern (v1.43), för inloggade: annan ort, tjänsteresor och händelser för gruppen.
    absencesEnabled.value && { group: 'Planering', to: '/kalender', name: 'calendar', label: 'Kalender', icon: 'calendar' },
    // Ledningsgruppens veckomöte (v1.45): bara för medlemmarna, och för funktionschefen innan gruppen finns.
    (store.leadership?.isMember || store.leadership?.canCreate || store.leadership?.ownerName) && {
      group: 'Organisation',
      to: '/ledningsgrupp',
      name: 'leadership',
      label: store.leadership?.name || 'Ledningsgrupp',
      icon: 'list',
      dot: !!store.leadership?.reminder,
      dotLabel: 'Påminnelse inför mötet',
    },
    { group: 'Organisation', to: '/team', name: 'teams', label: 'Team', icon: 'users', match: ['teams', 'team', 'team-edit'] },
    { group: 'Organisation', to: '/utvecklare', name: 'people', label: 'Utvecklare', icon: 'user', match: ['people', 'person', 'person-edit', 'competency-plan'] },
    {
      group: 'Organisation',
      to: '/applikationer',
      name: 'applications',
      label: 'Applikationer',
      icon: 'layers',
      match: ['applications', 'application', 'application-new', 'application-edit', 'application-import'],
    },
    { group: 'Kompetens', to: '/kompetensmatris', name: 'competency', label: 'Kompetensmatris', icon: 'tree' },
    isCoordinator.value && { group: 'Kompetens', to: '/kompetensplaner', name: 'competency-plans', label: 'Kompetensplaner', icon: 'target' },
    // Medarbetarsamtal (v1.28): för funktionschefer, admin (bara perioderna) och den som har ett samtal.
    store.me &&
      import.meta.env.VITE_DEMO !== 'true' &&
      (hasRole('Funktionschef') || hasRole('Admin') || store.conversationsMine > 0) && {
        group: 'Kompetens',
        to: '/medarbetarsamtal',
        name: 'conversations',
        label: 'Medarbetarsamtal',
        icon: 'message',
        match: ['conversations', 'conversation', 'conversation-security'],
      },
    // Ändringsloggen är bara för inloggade (v1.39.2).
    store.me && { group: 'Övrigt', to: '/andringar', name: 'changes', label: 'Ändringslogg', icon: 'clock' },
    store.me && { group: 'Övrigt', to: '/kom-igang', name: 'guide', label: 'Kom igång', icon: 'info' },
    { group: 'Övrigt', to: '/nyheter', name: 'news', label: 'Nyheter', icon: 'sparkles', dot: unseenReleases.value.length > 0 },
    canEdit.value && { group: 'Övrigt', to: '/admin', name: 'admin', label: 'Admin', icon: 'settings', dot: store.feedbackNew > 0, dotLabel: 'Nya förslag finns' },
  ].filter(Boolean),
)
// Rubriken visas före den första länken i varje grupp.
const firstInGroup = (list, i) => !!list[i].group && list[i].group !== list[i - 1]?.group
const bottomNav = computed(() => nav.value.slice(0, 4))
const moreOpen = ref(false)
const userMenu = ref(false)
const pwOpen = ref(false)
const pw = ref({ current: '', next: '', repeat: '' })
const whatsNew = ref(false)
const feedbackOpen = ref(false)
function openFeedback() {
  moreOpen.value = false
  userMenu.value = false
  feedbackOpen.value = true
}
// Admin ser när det finns nya förslag att hantera.
watch(() => store.me?.role, () => loadFeedbackSummary(), { immediate: true })
// Säkerhetslarm och medarbetarsamtal (v1.28) för den inloggade.
watch(() => store.me?.id, () => loadSecurityAlerts(), { immediate: true })
// Planerad frånvaro (v1.32): att godkänna och notiser.
watch(() => store.me?.id, () => loadAbsenceInbox(), { immediate: true })
// Ledningsgruppen (v1.45): bara för medlemmarna, och för chefen som kan skapa den.
watch(() => store.me?.id, () => loadLeadership(), { immediate: true })

const saveText = computed(() => {
  const s = store.save
  if (s.state === 'pending' || s.state === 'saving') return 'Sparar…'
  if (s.state === 'saved') return `Sparat ✓ ${fmtTime(s.at)}`
  if (s.state === 'error') return 'Ej sparat'
  return ''
})

const envLabel = computed(() => store.version?.environment)

onMounted(async () => {
  loadWorkdays()
  await loadVersion()
  // Efter en uppgradering visas "Nytt i version X" en gång.
  if (store.lastSeenVersion && unseenReleases.value.length) whatsNew.value = true
  startPolling()
})

watch(
  () => store.year,
  (y) => loadPlanning(y),
  { immediate: true },
)

watch(
  () => store.me?.mustChangePassword,
  (must) => {
    if (must) pwOpen.value = true
  },
  { immediate: true },
)

function closeWhatsNew() {
  whatsNew.value = false
  markReleasesSeen()
}

async function changePassword() {
  if (pw.value.next !== pw.value.repeat) return toast('Lösenorden matchar inte.', { type: 'error' })
  try {
    await api.post('/api/auth/password', { currentPassword: pw.value.current, newPassword: pw.value.next })
    store.me.mustChangePassword = false
    pwOpen.value = false
    pw.value = { current: '', next: '', repeat: '' }
    toast('Lösenordet är bytt.', { type: 'success' })
  } catch (e) {
    toastError(e)
  }
}

async function doLogout() {
  userMenu.value = false
  moreOpen.value = false
  await logout()
  if (route.meta.requiresRole) router.push('/')
}

const reload = () => window.location.reload()
const isDemo = import.meta.env.VITE_DEMO === 'true'
async function resetDemo() {
  userMenu.value = false
  moreOpen.value = false
  await api.post('/api/demo/reset')
  await loadMe()
  await loadPlanning(store.year)
  router.push('/')
  toast('Demodatan är återställd.', { type: 'success' })
}
const toggleTheme = () => setTheme(store.theme === 'dark' ? 'light' : 'dark')
const isActive = (item) => (item.match ? item.match.includes(route.name) : route.name === item.name)
</script>

<template>
  <div class="shell" :class="{ rail: sideRail, 'top-hidden': topHidden }">
    <div v-if="topHidden" class="top-hot">
      <button class="top-tab" aria-label="Visa och fäst översta menyn" title="Fäst översta menyn" @click="toggleTopbarPinned">
        <Icon name="chevron-down" :size="14" />
      </button>
    </div>
    <header class="topbar">
      <RouterLink to="/" class="brand" aria-label="PULS – startsida">
        <svg viewBox="0 0 32 32" width="26" height="26" aria-hidden="true">
          <rect width="32" height="32" rx="7" fill="var(--accent)" />
          <rect x="6" y="18" width="4" height="8" rx="1" fill="var(--on-accent)" />
          <rect x="12" y="12" width="4" height="14" rx="1" fill="var(--on-accent)" />
          <rect x="18" y="8" width="4" height="18" rx="1" fill="var(--on-accent)" opacity=".85" />
          <rect x="24" y="14" width="3" height="12" rx="1" fill="var(--on-accent)" opacity=".7" />
        </svg>
        <span class="brand-text" title="Planering, Uppdrag, Lärande, Samtal">PULS</span>
      </RouterLink>
      <span v-if="envLabel" class="env" :title="`Testmiljö: ${envLabel}`">{{ envLabel }}</span>

      <div class="year" role="group" aria-label="Välj år">
        <button class="btn ghost icon sm" aria-label="Föregående år" @click="setYear(store.year - 1)">
          <Icon name="chevron-left" :size="16" />
        </button>
        <span class="num year-num" aria-live="polite">{{ store.year }}</span>
        <button class="btn ghost icon sm" aria-label="Nästa år" @click="setYear(store.year + 1)">
          <Icon name="chevron-right" :size="16" />
        </button>
      </div>

      <GlobalSearch />

      <div class="spacer" />

      <span
        v-if="saveText"
        class="save-state"
        :class="store.save.state"
        role="status"
        :title="store.save.error || ''"
      >
        <span v-if="store.save.state === 'saving' || store.save.state === 'pending'" class="spinner" />
        {{ saveText }}
      </span>

      <button class="btn ghost fb-btn" type="button" title="Föreslå en ny funktion, en förbättring eller rapportera ett fel" @click="openFeedback">
        <Icon name="lightbulb" /><span class="hide-sm">Ge förslag</span>
      </button>
      <button
        class="btn ghost icon hide-sm"
        :aria-label="store.ui.topbarPinned ? 'Dölj översta menyn' : 'Fäst översta menyn'"
        :title="store.ui.topbarPinned ? 'Dölj översta menyn (visas när du för musen till kanten)' : 'Fäst översta menyn'"
        @click="toggleTopbarPinned"
      >
        <Icon :name="store.ui.topbarPinned ? 'chevron-up' : 'pin'" />
      </button>
      <button class="btn ghost icon hide-sm" :aria-label="store.theme === 'dark' ? 'Ljust tema' : 'Mörkt tema'" @click="toggleTheme">
        <Icon :name="store.theme === 'dark' ? 'sun' : 'moon'" />
      </button>

      <div v-if="store.me" class="user">
        <button class="btn ghost user-btn" :aria-expanded="userMenu" @click="userMenu = !userMenu">
          <PersonPhoto :id="store.me.resourceId" :name="store.me.displayName" :version="store.me.photoVersion" :size="26" />
          <span class="hide-sm">{{ store.me.displayName }}</span>
        </button>
        <Transition name="pop">
          <div v-if="userMenu" class="menu" @mouseleave="userMenu = false">
            <!-- Namnet leder till den egna personsidan när kontot är kopplat till en person -->
            <RouterLink
              v-if="store.me.resourceSlug"
              class="menu-head menu-head-link"
              :to="`/person/${store.me.resourceSlug}`"
              title="Till din personsida"
              @click="userMenu = false"
            >
              <strong>{{ store.me.displayName }}</strong>
              <span class="muted small">{{ store.me.userName }} · {{ roleLabel(store.me, ROLES) }}</span>
            </RouterLink>
            <div v-else class="menu-head">
              <strong>{{ store.me.displayName }}</strong>
              <span class="muted small">{{ store.me.userName }} · {{ roleLabel(store.me, ROLES) }}</span>
            </div>
            <RouterLink v-if="store.me.resourceSlug" class="menu-item" :to="`/person/${store.me.resourceSlug}`" @click="userMenu = false">
              <Icon name="user" :size="16" /> Min sida
            </RouterLink>
            <div v-else class="menu-note">
              <span class="menu-note-title"><Icon name="user" :size="16" /> Min sida</span>
              <span class="muted small">Ditt konto är inte kopplat till någon person ännu, så du har ingen egen sida.</span>
              <RouterLink v-if="hasRole('Admin')" class="small" to="/admin/anvandare" @click="userMenu = false">Koppla under Admin › Användare</RouterLink>
              <span v-else class="muted small">Be en admin koppla kontot.</span>
            </div>
            <RouterLink v-if="store.me.resourceSlug" class="menu-item" :to="`/person/${store.me.resourceSlug}/kompetensplan`" @click="userMenu = false">
              <Icon name="target" :size="16" /> Min kompetensplan
            </RouterLink>
            <RouterLink v-if="absencesEnabled" class="menu-item" to="/?borta=1" @click="userMenu = false">
              <Icon name="calendar" :size="16" /> Borta i dag
            </RouterLink>
            <RouterLink v-if="store.me.resourceSlug && absencesEnabled" class="menu-item" to="/franvaro?ny=1" @click="userMenu = false">
              <Icon name="calendar" :size="16" /> Planera frånvaro
            </RouterLink>
            <RouterLink class="menu-item" to="/kom-igang" @click="userMenu = false">
              <Icon name="info" :size="16" /> Kom igång
            </RouterLink>
            <button v-if="store.me.hasPassword !== false" class="menu-item" @click="((pwOpen = true), (userMenu = false))"><Icon name="key" :size="16" /> Byt lösenord</button>
            <button v-if="isDemo" class="menu-item" @click="resetDemo"><Icon name="refresh" :size="16" /> Återställ demodata</button>
            <button class="menu-item" @click="doLogout"><Icon name="logout" :size="16" /> Logga ut</button>
          </div>
        </Transition>
      </div>
      <RouterLink v-else class="btn sm" :to="{ name: 'login', query: { till: route.fullPath } }">
        <Icon name="login" :size="16" /><span class="hide-sm">Logga in</span>
      </RouterLink>
    </header>

    <nav class="sidebar" aria-label="Huvudmeny">
      <div v-if="!isTablet" class="side-head">
        <button
          class="btn ghost icon sm side-pin"
          :title="store.ui.sidebarPinned ? 'Minimera menyn' : 'Fäst menyn öppen'"
          :aria-label="store.ui.sidebarPinned ? 'Minimera menyn' : 'Fäst menyn öppen'"
          :aria-pressed="store.ui.sidebarPinned"
          @click="toggleSidebarPinned"
        >
          <Icon :name="store.ui.sidebarPinned ? 'panel-left' : 'pin'" :size="16" />
        </button>
      </div>
      <template v-for="(item, i) in nav" :key="item.to">
        <div v-if="firstInGroup(nav, i)" class="nav-group" aria-hidden="true"><span class="label">{{ item.group }}</span></div>
        <RouterLink :to="item.to" class="nav-item" :class="{ active: isActive(item) }" :title="item.label">
          <Icon :name="item.icon" />
          <span class="label">{{ item.label }}</span>
          <span v-if="item.dot" class="dot" :aria-label="item.dotLabel ?? 'Nyheter finns'" />
        </RouterLink>
      </template>
      <div class="spacer" />
      <div class="side-foot">
        <span class="faint xs" :title="store.version?.commit ? `Commit ${store.version.commit}` : ''">
          v{{ store.version?.version ?? '–' }}
        </span>
      </div>
    </nav>

    <main class="main">
      <Transition name="slide-down">
        <div v-if="store.newVersion" class="banner info" role="status">
          <Icon name="sparkles" :size="16" />
          <span>En ny version ({{ store.newVersion.version }}) är installerad.</span>
          <button class="btn sm primary" @click="reload">Ladda om</button>
        </div>
      </Transition>
      <RouterView v-slot="{ Component }">
        <Transition name="page" mode="out-in">
          <component :is="Component" />
        </Transition>
      </RouterView>
    </main>

    <nav class="bottomnav" aria-label="Huvudmeny">
      <RouterLink v-for="item in bottomNav" :key="item.to" :to="item.to" class="bn-item" :class="{ active: isActive(item) }">
        <Icon :name="item.icon" :size="20" />
        <span>{{ item.label }}</span>
      </RouterLink>
      <button class="bn-item" :class="{ active: moreOpen }" @click="moreOpen = true">
        <span class="rel"><Icon name="menu" :size="20" /><span v-if="unseenReleases.length || store.feedbackNew || store.security.new" class="dot" /></span>
        <span>Mer</span>
      </button>
    </nav>

    <Modal v-if="moreOpen" title="Mer" @close="moreOpen = false">
      <div class="more-list">
        <template v-for="(item, i) in nav.slice(4)" :key="item.to">
          <div v-if="firstInGroup(nav.slice(4), i)" class="more-group">{{ item.group }}</div>
          <RouterLink :to="item.to" class="menu-item" @click="moreOpen = false">
            <Icon :name="item.icon" :size="18" /> {{ item.label }}
            <span v-if="item.dot" class="dot" />
          </RouterLink>
        </template>
        <button class="menu-item" @click="openFeedback"><Icon name="lightbulb" :size="18" /> Ge förslag</button>
        <button class="menu-item" @click="toggleTheme">
          <Icon :name="store.theme === 'dark' ? 'sun' : 'moon'" :size="18" />
          {{ store.theme === 'dark' ? 'Ljust tema' : 'Mörkt tema' }}
        </button>
        <RouterLink v-if="store.me?.resourceSlug" class="menu-item" :to="`/person/${store.me.resourceSlug}`" @click="moreOpen = false">
          <Icon name="user" :size="18" /> Min sida
        </RouterLink>
        <RouterLink v-if="store.me?.resourceSlug" class="menu-item" :to="`/person/${store.me.resourceSlug}/kompetensplan`" @click="moreOpen = false">
          <Icon name="target" :size="18" /> Min kompetensplan
        </RouterLink>
        <button v-if="isDemo" class="menu-item" @click="resetDemo"><Icon name="refresh" :size="18" /> Återställ demodata</button>
        <button v-if="store.me" class="menu-item" @click="doLogout"><Icon name="logout" :size="18" /> Logga ut</button>
        <RouterLink v-else class="menu-item" to="/logga-in" @click="moreOpen = false"><Icon name="login" :size="18" /> Logga in</RouterLink>
        <p class="faint xs" style="padding: 8px 12px">Version {{ store.version?.version }}</p>
      </div>
    </Modal>

    <Modal v-if="whatsNew && store.releases[0]" :title="`Nytt i version ${store.releases[0].version}`" @close="closeWhatsNew">
      <p class="muted" style="margin-bottom: 12px">{{ store.releases[0].title }}</p>
      <ul class="news-list">
        <li v-for="(it, i) in store.releases[0].items.slice(0, 5)" :key="i">
          <span class="badge" :class="`nt-${it.type}`">{{ { new: 'Nytt', fix: 'Rättat', improved: 'Förbättrat' }[it.type] || it.type }}</span>
          {{ it.text }}
        </li>
      </ul>
      <template #footer>
        <RouterLink to="/nyheter" class="btn" @click="closeWhatsNew">Visa alla nyheter</RouterLink>
        <button class="btn primary" @click="closeWhatsNew">Okej!</button>
      </template>
    </Modal>

    <Modal v-if="pwOpen" title="Byt lösenord" :subtitle="store.me?.mustChangePassword ? 'Du använder ett standardlösenord – byt det innan du fortsätter.' : ''" width="420px" @close="pwOpen = false">
      <form id="pwform" class="stack" @submit.prevent="changePassword">
        <label class="field"><span>Nuvarande lösenord</span><input v-model="pw.current" class="input" type="password" autocomplete="current-password" required /></label>
        <label class="field"><span>Nytt lösenord (minst 6 tecken)</span><input v-model="pw.next" class="input" type="password" autocomplete="new-password" minlength="6" required /></label>
        <label class="field"><span>Upprepa nytt lösenord</span><input v-model="pw.repeat" class="input" type="password" autocomplete="new-password" minlength="6" required /></label>
      </form>
      <template #footer>
        <button class="btn" @click="pwOpen = false">Avbryt</button>
        <button class="btn primary" type="submit" form="pwform">Byt lösenord</button>
      </template>
    </Modal>

    <Modal v-if="confirmState.open" :title="confirmState.title" width="440px" @close="closeConfirm(false)">
      <p style="white-space: pre-line">{{ confirmState.message }}</p>
      <template #footer>
        <button class="btn" @click="closeConfirm(false)">Avbryt</button>
        <button class="btn" :class="confirmState.danger ? 'danger solid' : 'primary'" autofocus @click="closeConfirm(true)">
          {{ confirmState.confirmLabel }}
        </button>
      </template>
    </Modal>

    <FeedbackDialog v-if="feedbackOpen" @close="feedbackOpen = false" />

    <Toasts />
  </div>
</template>

<style scoped>
.shell {
  min-height: 100vh;
  display: grid;
  grid-template-columns: var(--sidebar-w) minmax(0, 1fr);
  grid-template-rows: var(--topbar-h) minmax(0, 1fr);
  grid-template-areas:
    'top top'
    'side main';
}
.topbar {
  grid-area: top;
  position: sticky;
  top: env(safe-area-inset-top, 0px);
  z-index: 50;
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  padding: 0 var(--sp-4);
  background: var(--surface);
  border-bottom: 1px solid var(--border);
}
.brand {
  display: flex;
  align-items: center;
  gap: 10px;
  color: var(--text);
  text-decoration: none;
  font-weight: 700;
  font-size: var(--fs-lg);
  letter-spacing: -0.01em;
  margin-right: var(--sp-2);
}
.brand-text {
  letter-spacing: 0.06em;
}
.env {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
  border: 1px solid var(--occ-near-bar);
  font-size: var(--fs-xs);
  font-weight: 700;
  padding: 2px 8px;
  border-radius: var(--r-full);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  white-space: nowrap;
}
.year {
  display: flex;
  align-items: center;
  gap: 2px;
  background: var(--surface-2);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  padding: 1px;
}
.year-num {
  font-weight: 700;
  min-width: 44px;
  text-align: center;
}
.save-state {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: var(--fs-sm);
  color: var(--text-muted);
  white-space: nowrap;
}
.save-state.error {
  color: var(--danger);
  font-weight: 600;
}
.spinner {
  width: 12px;
  height: 12px;
  border-radius: 50%;
  border: 2px solid var(--border-strong);
  border-top-color: var(--accent);
  animation: spin 0.7s linear infinite;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
.user {
  position: relative;
}
.fb-btn {
  gap: 6px;
  color: var(--text-muted);
}
.fb-btn:hover {
  color: var(--accent);
}
.user-btn {
  gap: 8px;
}
.menu {
  position: absolute;
  right: 0;
  top: calc(100% + 6px);
  min-width: 220px;
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  box-shadow: var(--sh-2);
  padding: 6px;
  z-index: 60;
}
.menu-head {
  display: flex;
  flex-direction: column;
  padding: 8px 10px 10px;
  border-bottom: 1px solid var(--border);
  margin-bottom: 4px;
}
.menu-head-link {
  color: inherit;
  text-decoration: none;
  border-radius: var(--r-sm) var(--r-sm) 0 0;
}
.menu-head-link:hover {
  background: var(--surface-2);
}
.menu-note {
  display: flex;
  flex-direction: column;
  gap: 4px;
  max-width: 260px;
  padding: 8px 12px 10px;
  border-bottom: 1px solid var(--border);
  margin-bottom: 4px;
}
.menu-note-title {
  display: flex;
  align-items: center;
  gap: 10px;
  color: var(--text-muted);
}
.menu-item {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  padding: 10px 12px;
  border: 0;
  background: transparent;
  border-radius: var(--r-sm);
  font: inherit;
  color: var(--text);
  text-decoration: none;
  cursor: pointer;
  text-align: left;
}
.menu-item:hover {
  background: var(--surface-2);
}
.sidebar {
  grid-area: side;
  position: sticky;
  top: var(--topbar-h);
  height: calc(100vh - var(--topbar-h));
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: var(--sp-3) var(--sp-2);
  background: var(--surface);
  border-right: 1px solid var(--border);
  /* Med rubrikerna (v1.37.3) kan menyn bli högre än fönstret. */
  overflow-x: hidden;
  overflow-y: auto;
  scrollbar-width: thin;
}
.nav-item {
  flex: none;
  position: relative;
  display: flex;
  align-items: center;
  gap: 12px;
  height: 38px;
  padding: 0 12px;
  border-radius: var(--r-md);
  color: var(--text-muted);
  text-decoration: none;
  font-weight: 550;
  transition:
    background var(--dur-1),
    color var(--dur-1);
}
.nav-item:hover {
  background: var(--surface-2);
  color: var(--text);
}
.nav-item.active {
  background: var(--accent-soft);
  color: var(--accent);
}
.nav-item.active::before {
  content: '';
  position: absolute;
  left: -8px;
  top: 8px;
  bottom: 8px;
  width: 3px;
  border-radius: 0 3px 3px 0;
  background: var(--accent);
}
/* Rubrik för en grupp i menyn (v1.37.3). I den indragna menyn blir den en tunn linje. */
.nav-group {
  flex: none;
  position: relative;
  height: 26px;
  margin-top: var(--sp-2);
  padding: 8px 12px 0;
  font-size: var(--fs-xs);
  font-weight: 650;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  color: var(--text-faint);
  white-space: nowrap;
}
.shell.rail .sidebar:not(:hover):not(:has(:focus-visible)) .nav-group::after {
  content: '';
  position: absolute;
  left: 14px;
  right: 14px;
  top: 50%;
  border-top: 1px solid var(--border);
}
.more-group {
  padding: var(--sp-3) 12px 4px;
  font-size: var(--fs-xs);
  font-weight: 650;
  letter-spacing: 0.04em;
  text-transform: uppercase;
  color: var(--text-faint);
}
.dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--danger);
  margin-left: auto;
}
.side-foot {
  padding: 8px 12px;
}
.main {
  grid-area: main;
  min-width: 0;
  padding-bottom: var(--bottomnav-h);
}
.banner {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 8px var(--sp-5);
  background: var(--accent-soft);
  color: var(--text);
  border-bottom: 1px solid var(--border);
}
.bottomnav {
  display: none;
}
.more-list {
  display: flex;
  flex-direction: column;
}
.news-list {
  list-style: none;
  padding: 0;
  margin: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.news-list li {
  display: flex;
  gap: 10px;
  align-items: baseline;
}
.badge.nt-new {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.badge.nt-fix {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.badge.nt-improved {
  background: var(--accent-soft);
  color: var(--accent);
}
.rel {
  position: relative;
  display: inline-flex;
}
.rel .dot {
  position: absolute;
  top: -2px;
  right: -4px;
}

/* Indragen meny (ikonrad): expanderar över innehållet vid hover/fokus. Gäller alltid på surfplatta. */
.shell.rail {
  --sidebar-w: 64px;
}
.shell.rail .sidebar {
  z-index: 40;
  width: 64px;
  overflow-x: hidden;
  transition:
    width var(--dur-2) var(--ease-out),
    box-shadow var(--dur-2) var(--ease-out);
}
.shell.rail .sidebar:hover,
.shell.rail .sidebar:has(:focus-visible) {
  width: var(--sidebar-full-open, 224px);
  box-shadow: var(--sh-2);
}
.shell.rail .nav-item {
  justify-content: flex-start;
  white-space: nowrap;
}
.shell.rail .nav-item .dot {
  position: absolute;
  top: 6px;
  left: 30px;
  margin: 0;
}
.shell.rail .sidebar:not(:hover):not(:has(:focus-visible)) .side-foot {
  visibility: hidden;
}
/* Liten knapp högst upp till höger i menyn: minimera eller fäst menyn. */
.side-head {
  display: flex;
  justify-content: flex-end;
  margin: -6px -2px 2px;
}
.side-pin {
  width: 28px;
  height: 28px;
  color: var(--text-faint);
}
.side-pin:hover {
  color: var(--text);
}
.shell.rail .sidebar:not(:hover):not(:has(:focus-visible)) .side-pin {
  opacity: 0;
}
.nav-item :deep(svg) {
  flex: none;
}
.nav-item .label {
  white-space: nowrap;
}
.shell.rail .sidebar:not(:hover):not(:has(:focus-visible)) .label {
  opacity: 0;
}

/* Översta menyn indragen (bara surfplatta/dator): visas som överlägg när musen når kanten. */
@media (min-width: 768px) {
  .shell.top-hidden {
    --topbar-h: 0px;
  }
  .shell.top-hidden .topbar {
    position: fixed;
    left: 0;
    right: 0;
    top: 0;
    transform: translateY(-101%);
    height: var(--topbar-full);
    box-shadow: var(--sh-2);
    transition: transform var(--dur-2) var(--ease-out);
  }
  .top-hot:hover ~ .topbar,
  .shell.top-hidden .topbar:hover,
  .shell.top-hidden .topbar:has(:focus-visible) {
    transform: none;
  }
  .top-hot {
    position: fixed;
    top: 0;
    left: 0;
    right: 0;
    height: 6px;
    z-index: 55;
  }
  .top-tab {
    position: absolute;
    left: 50%;
    top: 0;
    transform: translateX(-50%);
    width: 44px;
    height: 14px;
    padding: 0;
    display: grid;
    place-items: center;
    border: 1px solid var(--border);
    border-top: 0;
    border-radius: 0 0 var(--r-md) var(--r-md);
    background: var(--surface);
    color: var(--text-muted);
    cursor: pointer;
    opacity: 0.6;
  }
  .top-tab:hover {
    opacity: 1;
    color: var(--accent);
  }
}

/* Mobil: bottennavigering */
@media (max-width: 767px) {
  .shell {
    grid-template-columns: minmax(0, 1fr);
    grid-template-areas:
      'top'
      'main';
  }
  .sidebar,
  .hide-sm,
  .brand-text {
    display: none;
  }
  .topbar {
    gap: var(--sp-2);
    padding: 0 var(--sp-3);
  }
  .bottomnav {
    display: flex;
    position: fixed;
    bottom: 0;
    left: 0;
    right: 0;
    z-index: 50;
    height: var(--bottomnav-h);
    padding-bottom: env(safe-area-inset-bottom);
    background: var(--surface);
    border-top: 1px solid var(--border);
  }
  .bn-item {
    flex: 1;
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    gap: 2px;
    border: 0;
    background: transparent;
    color: var(--text-muted);
    font: inherit;
    font-size: var(--fs-xs);
    font-weight: 600;
    text-decoration: none;
  }
  .bn-item.active {
    color: var(--accent);
  }
  .save-state {
    font-size: var(--fs-xs);
  }
}

.page-enter-active,
.page-leave-active {
  transition:
    opacity var(--dur-2) var(--ease-out),
    transform var(--dur-2) var(--ease-out);
}
.page-enter-from {
  opacity: 0;
  transform: translateY(6px);
}
.page-leave-to {
  opacity: 0;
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
  transform: translateY(-4px) scale(0.98);
}
.slide-down-enter-active,
.slide-down-leave-active {
  transition: all var(--dur-3) var(--ease-out);
}
.slide-down-enter-from,
.slide-down-leave-to {
  opacity: 0;
  transform: translateY(-100%);
}
</style>
