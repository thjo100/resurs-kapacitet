import { createMemoryHistory, createRouter, createWebHistory } from 'vue-router'
import { store, loadMe } from './store.js'
import { userIsCoordinator } from './utils/roles.js'

const routes = [
  { path: '/', name: 'overview', component: () => import('./views/OverviewView.vue'), meta: { title: 'Översikt' } },
  { path: '/planering', name: 'planning', component: () => import('./views/PlanningView.vue'), meta: { title: 'Planering' } },
  { path: '/backlogg', name: 'backlog', component: () => import('./views/BacklogView.vue'), meta: { title: 'Backlogg' } },
  { path: '/uppdrag', name: 'assignments', component: () => import('./views/AssignmentsView.vue'), meta: { title: 'Uppdrag' } },
  { path: '/uppdrag/:id(\\d+)', name: 'assignment', component: () => import('./views/AssignmentView.vue'), meta: { title: 'Uppdrag' } },
  { path: '/team', name: 'teams', component: () => import('./views/TeamsView.vue'), meta: { title: 'Team' } },
  { path: '/team/:slug', name: 'team', component: () => import('./views/TeamView.vue'), meta: { title: 'Team' } },
  {
    path: '/team/:slug/redigera',
    name: 'team-edit',
    component: () => import('./views/TeamEditView.vue'),
    // Planerare, admin och teamets teamledare (v1.40). Sidan skickar andra vidare till teamsidan.
    meta: { title: 'Redigera team', requiresLogin: true },
  },
  { path: '/utvecklare', name: 'people', component: () => import('./views/PeopleView.vue'), meta: { title: 'Utvecklare' } },
  { path: '/person/:slug', name: 'person', component: () => import('./views/PersonView.vue'), meta: { title: 'Person' } },
  {
    path: '/person/:slug/redigera',
    name: 'person-edit',
    component: () => import('./views/PersonEditView.vue'),
    meta: { title: 'Redigera sidan', requiresLogin: true },
  },
  {
    path: '/person/:slug/kompetensplan',
    name: 'competency-plan',
    component: () => import('./views/CompetencyPlanView.vue'),
    meta: { title: 'Kompetensplan', requiresLogin: true },
  },
  {
    path: '/kompetensplaner',
    name: 'competency-plans',
    component: () => import('./views/CompetencyPlansView.vue'),
    meta: { title: 'Kompetensplaner', requiresLogin: true, requiresCoordinator: true },
  },
  // Mina godkännanderegler (v1.44), för funktionschefer.
  {
    path: '/franvaro/regler',
    name: 'absence-rules',
    component: () => import('./views/AbsenceRulesView.vue'),
    meta: { title: 'Mina godkännanderegler', requiresLogin: true },
  },
  // Medarbetarsamtal (v1.28). Bara medarbetaren och chefen når ett samtal: servern svarar 404 för alla andra.
  {
    path: '/medarbetarsamtal',
    name: 'conversations',
    component: () => import('./views/ConversationsView.vue'),
    meta: { title: 'Medarbetarsamtal', requiresLogin: true },
  },
  {
    path: '/medarbetarsamtal/sa-skyddas',
    name: 'conversation-security',
    component: () => import('./views/ConversationSecurityView.vue'),
    meta: { title: 'Så skyddas medarbetarsamtalen' },
  },
  {
    path: '/medarbetarsamtal/:id(\\d+)',
    name: 'conversation',
    component: () => import('./views/ConversationView.vue'),
    meta: { title: 'Medarbetarsamtal', requiresLogin: true },
  },
  { path: '/applikationer', name: 'applications', component: () => import('./views/ApplicationsView.vue'), meta: { title: 'Applikationer' } },
  {
    path: '/applikationer/ny',
    name: 'application-new',
    component: () => import('./views/ApplicationEditView.vue'),
    meta: { title: 'Ny applikation', requiresRole: ['Admin', 'Planerare'] },
  },
  {
    path: '/applikationer/importera',
    name: 'application-import',
    component: () => import('./views/ApplicationImportView.vue'),
    meta: { title: 'Importera uppdragsmatrisen', requiresRole: ['Admin', 'Planerare'] },
  },
  { path: '/applikationer/:slug', name: 'application', component: () => import('./views/ApplicationView.vue'), meta: { title: 'Applikation' } },
  {
    path: '/applikationer/:slug/redigera',
    name: 'application-edit',
    component: () => import('./views/ApplicationEditView.vue'),
    meta: { title: 'Redigera applikation', requiresRole: ['Admin', 'Planerare'] },
  },
  {
    path: '/kompetensmatris',
    name: 'competency',
    component: () => import('./views/CompetencyMatrixView.vue'),
    meta: { title: 'Kompetensmatris' },
  },
  // Kalendern (v1.43): annan ort, tjänsteresor och händelser. Bara för inloggade.
  { path: '/kalender', name: 'calendar', component: () => import('./views/CalendarView.vue'), meta: { title: 'Kalender', requiresLogin: true } },
  {
    path: '/ledningsgrupp/:tab?',
    name: 'leadership',
    component: () => import('./views/LeadershipView.vue'),
    meta: { title: 'Ledningsgrupp', requiresLogin: true },
  },
  { path: '/franvaro', name: 'absences', component: () => import('./views/AbsencesView.vue'), meta: { title: 'Frånvaro' } },
  { path: '/sok', name: 'search', component: () => import('./views/SearchView.vue'), meta: { title: 'Sök' } },
  { path: '/andringar', name: 'changes', component: () => import('./views/ChangesView.vue'), meta: { title: 'Ändringslogg', requiresLogin: true } },
  // Kom igång (v1.30): guider och roller för den som är inloggad.
  {
    path: '/kom-igang',
    name: 'guide',
    component: () => import('./views/GuideView.vue'),
    meta: { title: 'Kom igång', requiresLogin: true },
  },
  { path: '/nyheter', name: 'news', component: () => import('./views/NewsView.vue'), meta: { title: 'Nyheter' } },
  { path: '/logga-in', name: 'login', component: () => import('./views/LoginView.vue'), meta: { title: 'Logga in' } },
  {
    path: '/admin/applikationsfalt/se-over',
    name: 'option-review',
    component: () => import('./views/OptionReviewView.vue'),
    meta: { title: 'Se över värden', requiresRole: ['Admin'] },
  },
  {
    path: '/admin/:tab?',
    name: 'admin',
    component: () => import('./views/AdminView.vue'),
    meta: { title: 'Admin', requiresRole: ['Admin', 'Planerare'] },
  },
  { path: '/:pathMatch(.*)*', redirect: '/' },
]

export const router = createRouter({
  // Demoläget körs inbäddat (t.ex. som publicerad sida) och använder därför minnesbaserad historik.
  history: import.meta.env.VITE_DEMO === 'true' ? createMemoryHistory() : createWebHistory(),
  routes,
  // Bara sökparametrar ändras (t.ex. på /sok): behåll scrollningen.
  scrollBehavior: (to, from) => (to.path === from.path ? false : { top: 0 }),
})

router.beforeEach(async (to) => {
  if (!store.meLoaded) await loadMe()
  if (to.meta.requiresRole && !to.meta.requiresRole.includes(store.me?.role)) {
    return { name: 'login', query: { till: to.fullPath } }
  }
  if (to.meta.requiresLogin && !store.me) return { name: 'login', query: { till: to.fullPath } }
  if (to.meta.requiresCoordinator && !userIsCoordinator(store.me)) return { name: 'overview' }
})

router.afterEach((to) => {
  document.title = `${to.meta.title ?? ''} · PULS`
})
