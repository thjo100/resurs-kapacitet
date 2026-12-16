<script setup>
// Ett medarbetarsamtal (v1.28): förberedelse med underlag, samtalet, överenskommelser och uppföljning. Bara
// medarbetaren och chefen når sidan: servern svarar 404 för alla andra och larmar. Se docs/plan-medarbetarsamtal.md.
import { computed, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api.js'
import { toast, toastError, loadSecurityAlerts } from '../store.js'
import { fmtDate, fmtDateTime } from '../utils/format.js'
import { MONTH_NAMES } from '../utils/calc.js'
import {
  ACTION_STATUS,
  OWNERS,
  RATING,
  STEPS,
  groupQuestions,
  answerOf,
  stepOf,
  mailBody,
  mailtoLink,
  mailSubject,
} from '../utils/conversation.js'
import { confirmDialog } from '../components/dialogs.js'
import Icon from '../components/Icon.vue'
import Modal from '../components/Modal.vue'

const route = useRoute()
const conv = ref(null)
const error = ref(null)
const locked = ref(null) // kontoändringar som ska bekräftas (lager 3)
const busy = ref(false)

const ORDER = { Forbereder: 0, Delat: 1, Genomfort: 2, Overens: 3, Uppfoljt: 4 }
const at = (s) => ORDER[conv.value?.status] >= ORDER[s]

// Egna utkast: svaren, bedömningarna och anteckningarna. De skrivs inte över när svaret från servern kommer tillbaka.
const drafts = reactive({})
const ratings = ref([])
const notes = ref('')

function setConv(c, reset = false) {
  conv.value = c
  if (!reset) return
  for (const q of c.questions) {
    const a = answerOf(c, q.id, c.myRole)
    drafts[q.id] = { value: a?.value ?? null, text: a?.text ?? '' }
  }
  const byAssignment = new Map(c.ratings.filter((r) => r.assignmentId).map((r) => [r.assignmentId, r]))
  ratings.value = [
    ...(c.underlag?.assignments ?? []).map((a) => ({
      assignmentId: a.assignmentId,
      key: a.key,
      title: a.name,
      rating: byAssignment.get(a.assignmentId)?.rating ?? null,
      comment: byAssignment.get(a.assignmentId)?.comment ?? '',
      assignment: a,
    })),
    ...c.ratings.filter((r) => !r.assignmentId).map((r) => ({ id: r.id, title: r.title, rating: r.rating, comment: r.comment ?? '' })),
  ]
  notes.value = c.jointNotes ?? ''
}

async function load() {
  error.value = null
  locked.value = null
  try {
    setConv(await api.get(`/api/conversations/${route.params.id}`), true)
  } catch (e) {
    if (e.status === 423) locked.value = e.body?.accountChanges ?? []
    else error.value = e
  }
}
watch(() => route.params.id, load, { immediate: true })

async function call(method, path, body, message) {
  busy.value = true
  try {
    const res = await api[method](`/api/conversations/${conv.value.id}${path}`, body)
    setConv(res, path !== '/answers' && path !== '/notes')
    if (message) toast(message)
    return true
  } catch (e) {
    if (e.status === 423) locked.value = e.body?.accountChanges ?? []
    else toastError(e)
    return false
  } finally {
    busy.value = false
  }
}

// ---------- Lager 3: kontoändringar ----------
const CHANGE_TEXT = {
  Password: 'Lösenordet ändrades',
  SsoLinked: 'Kontot kopplades till SSO',
  SsoUnlinked: 'Kopplingen till SSO togs bort',
  ResourceLink: 'Kontot kopplades till en person',
}
async function confirmChange(ch, wasMe) {
  try {
    await api.post(`/api/me/account-changes/${ch.id}/confirm`, { wasMe })
    if (!wasMe) toast('Tack. Din chef och admin har fått ett larm, och samtalet är fortsatt låst tills det är utrett.')
    await load()
    loadSecurityAlerts()
  } catch (e) {
    toastError(e)
  }
}

// ---------- Roller och synlighet ----------
const me = computed(() => conv.value?.myRole)
const isEmployee = computed(() => me.value === 'Medarbetare')
const isChef = computed(() => me.value === 'Chef')
const other = computed(() => (isEmployee.value ? 'Chef' : 'Medarbetare'))
const otherName = computed(() => (isEmployee.value ? conv.value.managerName : conv.value.employeeName))
const step = computed(() => (conv.value ? stepOf(conv.value) : 1))
const readonly = computed(() => at('Overens'))
const groups = computed(() => (conv.value ? groupQuestions(conv.value.questions) : []))
const mySharedAt = computed(() => (isEmployee.value ? conv.value.sharedByEmployeeAt : conv.value.sharedByManagerAt))
const otherSharedAt = computed(() => (isEmployee.value ? conv.value.sharedByManagerAt : conv.value.sharedByEmployeeAt))
const iAgreed = computed(() => (isEmployee.value ? conv.value.agreedByEmployeeAt : conv.value.agreedByManagerAt))
const otherAgreed = computed(() => (isEmployee.value ? conv.value.agreedByManagerAt : conv.value.agreedByEmployeeAt))

const canAnswer = (q) => q.audience === 'Bada' || q.audience === me.value
const isChecklistGroup = (g) => g.name === 'Checklista för chefen'

// ---------- Svar ----------
async function saveAnswer(q) {
  const d = drafts[q.id]
  const a = answerOf(conv.value, q.id, me.value)
  const text = (d.text ?? '').trim() || null
  if ((a?.text ?? null) === text && (a?.value ?? null) === d.value) return
  await call('put', '/answers', { answers: [{ questionId: q.id, value: d.value, text }] })
}
function setValue(q, v) {
  drafts[q.id].value = drafts[q.id].value === v ? null : v
  saveAnswer(q)
}

// ---------- Uppdragen ----------
const hidden = computed(() => new Set(conv.value?.hidden ?? []))
async function toggleHidden(key) {
  const keys = new Set(hidden.value)
  if (keys.has(key)) keys.delete(key)
  else keys.add(key)
  await call('put', '/hidden', { keys: [...keys] })
}
async function saveRatings() {
  const list = ratings.value
    .filter((r) => r.assignmentId ? r.rating || r.comment?.trim() || conv.value.ratings.some((x) => x.assignmentId === r.assignmentId) : r.title?.trim())
    .map((r) => ({ id: r.id ?? null, assignmentId: r.assignmentId ?? null, title: r.assignmentId ? null : r.title.trim(), rating: r.rating, comment: r.comment?.trim() || null }))
  await call('put', '/ratings', { ratings: list })
}
const newRow = ref('')
async function addRow() {
  if (!newRow.value.trim()) return
  ratings.value.push({ title: newRow.value.trim(), rating: null, comment: '' })
  newRow.value = ''
  await saveRatings()
}
async function removeRow(r) {
  ratings.value = ratings.value.filter((x) => x !== r)
  await saveRatings()
}
function setRating(r, v) {
  r.rating = r.rating === v ? null : v
  saveRatings()
}
const ratingFor = (assignmentId) => conv.value.ratings.find((r) => r.assignmentId === assignmentId)
const ownRows = computed(() => conv.value.ratings.filter((r) => !r.assignmentId))

// ---------- Flödet ----------
async function share() {
  const ok = await confirmDialog({
    title: 'Dela din förberedelse?',
    message: isEmployee.value
      ? `${otherName.value} ser dina svar och underlaget när ni båda har delat, eller när samtalet startar. Underlaget fryses nu. Du kan uppdatera det fram till samtalet. Dolda rader går inte att dölja efteråt.`
      : `${otherName.value} ser dina svar när ni båda har delat, eller när samtalet startar.`,
    confirmLabel: 'Dela',
  })
  if (ok) await call('post', '/share', undefined, 'Din förberedelse är delad.')
}
const scheduleAt = ref('')
watch(conv, (c) => {
  if (c?.scheduledAt) scheduleAt.value = String(c.scheduledAt).slice(0, 16)
})
const saveSchedule = () =>
  call('put', '/schedule', { scheduledAt: scheduleAt.value ? `${scheduleAt.value}:00` : null }, 'Tiden är sparad.')
async function startHeld() {
  const ok = await confirmDialog({
    title: 'Starta samtalet?',
    message: 'Ni ser varandras svar från och med nu, och kan skriva gemensamma anteckningar och överenskommelser.',
    confirmLabel: 'Starta samtalet',
  })
  if (ok) await call('post', '/held', undefined, 'Samtalet är startat.')
}
const agree = () => call('post', '/agree', undefined, 'Du har markerat att ni är överens.')
const followUp = () => call('post', '/follow-up', undefined, 'Samtalet är uppföljt.')
async function approveManager(approve) {
  await call('post', '/manager-approval', { approve }, approve ? 'Den nya chefen har nu åtkomst.' : 'Den nya chefen får inte åtkomst.')
}
const saveNotes = () => {
  if ((conv.value.jointNotes ?? '') !== notes.value) call('put', '/notes', { text: notes.value })
}

// ---------- Överenskommelser ----------
const actionForm = reactive({ text: '', owner: 'Medarbetaren', dueOn: '', topic: '' })
const editingAction = ref(null)
async function addAction() {
  if (!actionForm.text.trim()) return
  const ok = await call('post', '/actions', { ...actionForm, dueOn: actionForm.dueOn || null, topic: actionForm.topic || null })
  if (ok) Object.assign(actionForm, { text: '', dueOn: '', topic: '' })
}
function editAction(a) {
  editingAction.value = { ...a, dueOn: a.dueOn ?? '', topic: a.topic ?? '' }
}
async function saveAction() {
  const a = editingAction.value
  const ok = await call('put', `/actions/${a.id}`, {
    text: a.text,
    owner: a.owner,
    dueOn: a.dueOn || null,
    status: a.status,
    topic: a.topic || null,
  })
  if (ok) editingAction.value = null
}
const setActionStatus = (a, status) => call('put', `/actions/${a.id}`, { status })

// ---------- Export ----------
const exportOpen = ref(false)
const include = reactive({ answers: false, mood: false })
const mail = computed(() => (conv.value ? mailtoLink([], mailSubject(conv.value), mailBody(conv.value, include)) : null))
async function logExport(format) {
  try {
    await api.post(`/api/conversations/${conv.value.id}/export-log`, { format })
  } catch (e) {
    toastError(e)
  }
}
async function sendMail() {
  await logExport('mejl')
  window.location.href = mail.value.link
}
async function printPdf() {
  await logExport('pdf')
  exportOpen.value = false
  setTimeout(() => window.print(), 50)
}
async function copyText() {
  try {
    await navigator.clipboard.writeText(mailBody(conv.value, include))
    await logExport('kopiera')
    toast('Sammanfattningen är kopierad.')
  } catch (e) {
    toastError(e)
  }
}
const xlsxHref = computed(() => `/api/conversations/${conv.value?.id}/export.xlsx${include.mood ? '?mood=true' : ''}`)

// ---------- Logg ----------
const showLog = ref(false)
const monthName = (m) => MONTH_NAMES[m - 1]
</script>

<template>
  <div class="page conv-page">
    <!-- Lager 3: kontot ändrades av admin -->
    <section v-if="locked" class="card lockcard">
      <header class="card-head"><Icon name="lock" :size="18" /><h2>Samtalet är låst</h2></header>
      <div class="card-body">
        <p>Ditt konto ändrades av admin. Innan samtalet öppnas vill vi veta att det var du som bad om det.</p>
        <ul class="changes">
          <li v-for="ch in locked" :key="ch.id">
            <div>
              <strong>{{ CHANGE_TEXT[ch.kind] ?? ch.kind }}</strong>
              <div class="muted small">{{ fmtDateTime(ch.at) }} av {{ ch.byName }}</div>
            </div>
            <span class="spacer" />
            <button class="btn primary sm" @click="confirmChange(ch, true)">Ja, det var jag</button>
            <button class="btn danger sm" @click="confirmChange(ch, false)">Nej, det var inte jag</button>
          </li>
        </ul>
        <p class="faint small">Svarar du nej får din chef och admin ett larm direkt.</p>
      </div>
    </section>

    <div v-else-if="error" class="card empty">
      <h3>{{ error.status === 404 ? 'Samtalet finns inte, eller så deltar du inte i det' : 'Samtalet går inte att öppna' }}</h3>
      <p class="muted">{{ error.status === 404 ? 'Bara medarbetaren och chefen kan öppna ett medarbetarsamtal.' : error.message }}</p>
      <RouterLink to="/medarbetarsamtal" class="btn">Till Medarbetarsamtal</RouterLink>
    </div>
    <div v-else-if="!conv" class="card empty"><p class="muted">Laddar…</p></div>

    <template v-else>
      <header class="page-head">
        <div>
          <p class="crumbs small"><RouterLink to="/medarbetarsamtal">Medarbetarsamtal</RouterLink> / {{ conv.period.name }}</p>
          <h1>{{ conv.resourceName }}</h1>
          <p class="sub">
            {{ conv.period.name }} · Medarbetare {{ conv.employeeName }} · Chef {{ conv.managerName }}
            <template v-if="conv.scheduledAt"> · <Icon name="calendar" :size="14" /> {{ fmtDateTime(conv.scheduledAt) }}</template>
          </p>
        </div>
        <span class="spacer" />
        <button class="btn" @click="exportOpen = true"><Icon name="download" :size="16" /> Exportera</button>
      </header>

      <ol class="steps" aria-label="Var samtalet är">
        <li v-for="(s, i) in STEPS" :key="s" :class="{ done: i + 1 < step, now: i + 1 === step }">
          <span class="dot">{{ i + 1 < step ? '✓' : i + 1 }}</span> {{ s }}
        </li>
      </ol>

      <div v-if="!conv.chainOk" class="notice bad">
        <Icon name="alert" :size="16" /> Samtalets logg stämmer inte: {{ conv.chainProblem }} Din chef och admin har fått ett larm.
      </div>

      <div v-if="isEmployee && conv.pendingManagerName" class="notice warn">
        <Icon name="user" :size="16" />
        <span><strong>{{ conv.pendingManagerName }}</strong> är satt som din nya chef. Ska {{ conv.pendingManagerName }} få se ditt samtal?</span>
        <span class="spacer" />
        <button class="btn sm primary" :disabled="busy" @click="approveManager(true)">Ja, ge åtkomst</button>
        <button class="btn sm" :disabled="busy" @click="approveManager(false)">Nej</button>
      </div>

      <div class="layout">
        <div class="main">
          <!-- Nästa steg -->
          <section class="card next">
            <div class="card-body next-row">
              <template v-if="!at('Genomfort')">
                <div>
                  <strong v-if="!mySharedAt">Förbered dig och dela när du är klar.</strong>
                  <strong v-else>Du delade {{ fmtDateTime(mySharedAt) }}.</strong>
                  <div class="muted small">
                    {{ otherSharedAt ? `${otherName} har delat.` : `${otherName} har inte delat än.` }}
                    Ni ser varandras svar när båda har delat, eller när samtalet startar.
                  </div>
                </div>
                <span class="spacer" />
                <button v-if="!mySharedAt" class="btn primary" :disabled="busy" @click="share"><Icon name="check" :size="16" /> Dela</button>
                <button v-if="isEmployee && conv.sharedByEmployeeAt" class="btn" :disabled="busy" @click="call('post', '/refresh', undefined, 'Underlaget är uppdaterat.')">
                  <Icon name="refresh" :size="16" /> Uppdatera underlaget
                </button>
                <template v-if="isChef">
                  <input v-model="scheduleAt" type="datetime-local" class="input sm" aria-label="Tid för samtalet" />
                  <button class="btn" :disabled="busy" @click="saveSchedule">Boka</button>
                  <button class="btn primary" :disabled="busy" @click="startHeld"><Icon name="users" :size="16" /> Starta samtalet</button>
                </template>
              </template>
              <template v-else-if="!at('Overens')">
                <div>
                  <strong>Samtalet startade {{ fmtDateTime(conv.heldAt) }}.</strong>
                  <div class="muted small">
                    Skriv överenskommelserna och klicka Vi är överens. {{ otherAgreed ? `${otherName} har klickat.` : '' }}
                  </div>
                </div>
                <span class="spacer" />
                <button v-if="!iAgreed" class="btn primary" :disabled="busy" @click="agree"><Icon name="check" :size="16" /> Vi är överens</button>
                <span v-else class="chip">Du är överens · väntar på {{ otherName }}</span>
              </template>
              <template v-else>
                <div>
                  <strong>{{ conv.status === 'Uppfoljt' ? `Uppföljt ${fmtDate(conv.followedUpAt)}.` : 'Ni är överens.' }}</strong>
                  <div class="muted small">
                    Överenskommelserna syns på {{ isEmployee ? 'din' : conv.resourceName + 's' }} personsida.
                    <template v-if="conv.period.followUpOn && conv.status !== 'Uppfoljt'"> Uppföljning senast {{ fmtDate(conv.period.followUpOn) }}.</template>
                  </div>
                </div>
                <span class="spacer" />
                <button v-if="isChef && conv.status === 'Overens'" class="btn primary" :disabled="busy" @click="followUp">Markera uppföljt</button>
              </template>
            </div>
          </section>

          <!-- Frågorna i mallens grupper -->
          <section v-for="g in groups" :key="g.name" class="card group">
            <header class="card-head">
              <h2>{{ g.name }}</h2>
              <span v-if="g.name === 'Mående'" class="hint">Visas bara för dig och din chef. Tas inte med i mejl eller export om du inte väljer det.</span>
              <span v-if="g.name === 'Chefens förberedelse' && isChef && !conv.othersVisible" class="hint">Medarbetaren ser det här när ni båda har delat.</span>
            </header>
            <div class="card-body qs">
              <div v-for="q in g.questions" :key="q.id" class="q">
                <div class="q-head">
                  <strong>{{ q.text }}</strong>
                  <p v-if="q.hint" class="muted small">{{ q.hint }}</p>
                </div>

                <!-- Uppdrag förra året -->
                <template v-if="q.kind === 'Uppdrag'">
                  <div v-if="conv.underlag" class="numbers">
                    <div><span class="n">{{ conv.underlag.numbers.totalHours }}</span><span class="muted small">timmar</span></div>
                    <div><span class="n">{{ conv.underlag.numbers.assignments }}</span><span class="muted small">uppdrag</span></div>
                    <div><span class="n">{{ conv.underlag.numbers.applications }}</span><span class="muted small">applikationer</span></div>
                    <div>
                      <span class="n">{{ conv.underlag.numbers.averageOccupancy ?? '–' }}<small v-if="conv.underlag.numbers.averageOccupancy != null"> %</small></span>
                      <span class="muted small">snittbeläggning</span>
                    </div>
                    <div><span class="n">{{ conv.underlag.numbers.monthsOver100 }}</span><span class="muted small">månader över 100 %</span></div>
                  </div>
                  <div v-if="conv.underlag?.occupancy.length" class="months" aria-label="Beläggning per månad">
                    <span v-for="m in conv.underlag.occupancy" :key="m.month" class="month" :class="{ over: m.percent > 100 }" :title="`${m.allocated} av ${m.capacity} h`">
                      <span class="bar" :style="{ height: `${Math.min(m.percent, 130) / 1.3}%` }" />
                      <span class="lbl">{{ monthName(m.month).slice(0, 3) }}</span>
                    </span>
                  </div>
                  <p class="muted small">
                    Underlag {{ conv.underlag?.year }} · {{ conv.underlagFrozen ? `fryst ${fmtDateTime(conv.underlag.builtAt)}` : 'levande tills du delar' }}
                  </p>

                  <table class="tbl">
                    <thead>
                      <tr>
                        <th>Uppdrag</th>
                        <th class="num">Timmar</th>
                        <th>Hur gick det?</th>
                        <th>Kommentar</th>
                        <th v-if="isEmployee && !conv.sharedByEmployeeAt" />
                      </tr>
                    </thead>
                    <tbody>
                      <template v-if="isEmployee">
                        <tr v-for="r in ratings.filter((x) => x.assignmentId)" :key="r.key" :class="{ hiddenrow: hidden.has(r.key) }">
                          <td>
                            <strong>{{ r.title }}</strong>
                            <div class="muted small">
                              {{ [r.assignment.objectType, r.assignment.objectName].filter(Boolean).join(' · ') }}
                              · {{ r.assignment.firstMonth }}–{{ r.assignment.lastMonth }}
                            </div>
                            <div v-if="hidden.has(r.key)" class="small warn-text"><Icon name="eye" :size="12" /> Dold för chefen</div>
                          </td>
                          <td class="num">{{ r.assignment.hours }}</td>
                          <td>
                            <div class="scale" role="group" :aria-label="`Hur gick ${r.title}?`">
                              <button
                                v-for="v in 5"
                                :key="v"
                                type="button"
                                :aria-pressed="r.rating === v"
                                :title="RATING[v]"
                                :disabled="readonly || busy"
                                @click="setRating(r, v)"
                              >{{ v }}</button>
                            </div>
                          </td>
                          <td><textarea v-model="r.comment" class="input" rows="1" :disabled="readonly" maxlength="4000" @blur="saveRatings" /></td>
                          <td v-if="!conv.sharedByEmployeeAt">
                            <button class="btn ghost sm" @click="toggleHidden(r.key)">{{ hidden.has(r.key) ? 'Visa' : 'Dölj' }}</button>
                          </td>
                        </tr>
                        <tr v-for="r in ratings.filter((x) => !x.assignmentId)" :key="`own-${r.id ?? r.title}`">
                          <td><strong>{{ r.title }}</strong><div class="muted small">Egen rad</div></td>
                          <td class="num">–</td>
                          <td>
                            <div class="scale" role="group" :aria-label="`Hur gick ${r.title}?`">
                              <button v-for="v in 5" :key="v" type="button" :aria-pressed="r.rating === v" :title="RATING[v]" :disabled="readonly || busy" @click="setRating(r, v)">{{ v }}</button>
                            </div>
                          </td>
                          <td><textarea v-model="r.comment" class="input" rows="1" :disabled="readonly" maxlength="4000" @blur="saveRatings" /></td>
                          <td v-if="!conv.sharedByEmployeeAt"><button class="btn ghost sm" :disabled="readonly" @click="removeRow(r)">Ta bort</button></td>
                        </tr>
                      </template>
                      <template v-else>
                        <tr v-for="a in conv.underlag?.assignments ?? []" :key="a.key">
                          <td>
                            <strong>{{ a.name }}</strong>
                            <div class="muted small">{{ [a.objectType, a.objectName].filter(Boolean).join(' · ') }} · {{ a.firstMonth }}–{{ a.lastMonth }}</div>
                          </td>
                          <td class="num">{{ a.hours }}</td>
                          <td>
                            <template v-if="ratingFor(a.assignmentId)?.rating">{{ ratingFor(a.assignmentId).rating }} · {{ RATING[ratingFor(a.assignmentId).rating] }}</template>
                            <span v-else class="muted">{{ conv.othersVisible ? '–' : 'Syns när ni båda har delat' }}</span>
                          </td>
                          <td>{{ ratingFor(a.assignmentId)?.comment }}</td>
                        </tr>
                        <tr v-for="r in ownRows" :key="r.id">
                          <td><strong>{{ r.title }}</strong><div class="muted small">Medarbetarens egen rad</div></td>
                          <td class="num">–</td>
                          <td>{{ r.rating ? `${r.rating} · ${RATING[r.rating]}` : '–' }}</td>
                          <td>{{ r.comment }}</td>
                        </tr>
                      </template>
                    </tbody>
                  </table>
                  <form v-if="isEmployee && !readonly" class="add-row" @submit.prevent="addRow">
                    <input v-model="newRow" class="input" maxlength="200" placeholder="Lägg till något som inte syns i appen, t.ex. ett internt initiativ" />
                    <button class="btn" type="submit" :disabled="!newRow.trim()"><Icon name="plus" :size="16" /> Lägg till</button>
                  </form>
                  <p v-if="isChef && !conv.othersVisible" class="faint small">Chefen bedömer inte uppdragen. Du ser medarbetarens bedömning när ni båda har delat.</p>
                </template>

                <!-- Kompetensplanen -->
                <template v-else-if="q.kind === 'Kompetensplan'">
                  <div v-for="plan in [conv.underlag?.planPrevious, conv.underlag?.planCurrent].filter(Boolean)" :key="plan.periodName" class="plan">
                    <div class="plan-head">
                      <strong>{{ plan.periodName }}</strong>
                      <span class="chip">{{ plan.status }}</span>
                      <span v-if="plan.targetRole" class="muted small">Målroll: {{ plan.targetRole }}</span>
                    </div>
                    <p v-if="plan.goalNow" class="small">{{ plan.goalNow }}</p>
                    <ul class="moves">
                      <li v-for="m in plan.moves" :key="m.title">
                        <strong>{{ m.title }}</strong>
                        <span v-if="m.current != null" class="muted small"> nivå {{ m.current }} → {{ m.target ?? '?' }}</span>
                        <span v-if="m.status" class="chip small">{{ m.status }}</span>
                        <div v-if="m.how" class="muted small">{{ m.how }}</div>
                        <div v-if="m.previousResult" class="small">Resultat: {{ m.previousResult }}</div>
                        <div v-if="m.hindrance" class="small warn-text">Hinder: {{ m.hindrance }}</div>
                      </li>
                    </ul>
                  </div>
                  <p v-if="!conv.underlag?.planPrevious && !conv.underlag?.planCurrent" class="muted small">Ingen kompetensplan än.</p>
                  <RouterLink v-else-if="conv.underlag.planSlug" :to="`/person/${conv.underlag.planSlug}/kompetensplan`" class="small">Öppna kompetensplanen</RouterLink>
                </template>

                <!-- Vilja och önskemål -->
                <template v-else-if="q.kind === 'Onskemal'">
                  <ul v-if="conv.underlag?.wishes.length" class="moves">
                    <li v-for="w in conv.underlag.wishes" :key="w.text"><span class="chip small">{{ w.kind }}</span> {{ w.text }}</li>
                  </ul>
                  <p v-else class="muted small">Inga önskemål i kompetensplanen.</p>
                  <div v-for="s in conv.underlag?.wishSignals ?? []" :key="s.text" class="notice warn small">
                    <Icon name="info" :size="14" /> {{ s.signal }}
                  </div>
                </template>

                <!-- Vanliga frågor -->
                <template v-else>
                  <div class="answers" :class="{ two: conv.othersVisible && q.audience === 'Bada' }">
                    <div v-if="canAnswer(q)" class="answer mine">
                      <div v-if="q.audience === 'Bada' && conv.othersVisible" class="who small muted">Du</div>
                      <div v-if="q.kind === 'Skala'" class="scale big" role="group" :aria-label="q.text">
                        <button
                          v-for="v in 5"
                          :key="v"
                          type="button"
                          :aria-pressed="drafts[q.id]?.value === v"
                          :disabled="readonly || busy"
                          @click="setValue(q, v)"
                        >{{ v }}</button>
                      </div>
                      <label v-else-if="q.kind === 'Checklista'" class="check">
                        <input type="checkbox" :checked="drafts[q.id]?.value === 1" :disabled="readonly || busy" @change="setValue(q, $event.target.checked ? 1 : 0)" />
                        Gjort
                      </label>
                      <select v-else-if="q.kind === 'Val'" v-model="drafts[q.id].value" class="input" :disabled="readonly" @change="saveAnswer(q)">
                        <option :value="null">Välj</option>
                        <option v-for="(o, i) in q.options" :key="o" :value="i">{{ o }}</option>
                      </select>
                      <textarea
                        v-if="drafts[q.id]"
                        v-model="drafts[q.id].text"
                        class="input"
                        :rows="q.kind === 'Text' ? 3 : 1"
                        maxlength="4000"
                        :placeholder="q.kind === 'Text' ? '' : 'Kommentar (valfri)'"
                        :disabled="readonly"
                        @blur="saveAnswer(q)"
                      />
                    </div>
                    <div v-if="answerOf(conv, q.id, other) && (q.audience !== me)" class="answer theirs">
                      <div class="who small muted">{{ otherName }}</div>
                      <template v-for="a in [answerOf(conv, q.id, other)]" :key="a.questionId">
                        <div v-if="q.kind === 'Skala' && a.value" class="value">{{ a.value }} / 5</div>
                        <div v-else-if="q.kind === 'Checklista'" class="value">{{ a.value === 1 ? '✓ Gjort' : 'Inte gjort' }}</div>
                        <div v-else-if="q.kind === 'Val' && a.value != null" class="value">{{ q.options[a.value] }}</div>
                        <p v-if="a.text" class="text">{{ a.text }}</p>
                      </template>
                    </div>
                    <p v-else-if="!canAnswer(q) && isChecklistGroup(g)" class="muted small">Inte gjort än.</p>
                  </div>
                </template>
              </div>
            </div>
          </section>

          <!-- Förra årets överenskommelser -->
          <section v-if="conv.underlag?.previousActions.length" class="card">
            <header class="card-head"><h2>Förra årets överenskommelser</h2></header>
            <ul class="card-body moves">
              <li v-for="a in conv.underlag.previousActions" :key="a.text">
                {{ a.text }} <span class="muted small">· {{ a.owner }}<template v-if="a.dueOn"> · {{ fmtDate(a.dueOn) }}</template></span>
                <span class="chip small">{{ ACTION_STATUS[a.status] ?? a.status }}</span>
              </li>
            </ul>
          </section>

          <!-- Samtalet -->
          <section v-if="conv.othersVisible || at('Genomfort')" class="card">
            <header class="card-head"><h2>Gemensamma anteckningar</h2><span class="hint">Båda kan skriva. Varje ändring sparas i historiken.</span></header>
            <div class="card-body">
              <textarea v-model="notes" class="input" rows="5" maxlength="20000" placeholder="Det ni pratade om" @blur="saveNotes" />
            </div>
          </section>

          <section v-if="conv.othersVisible || at('Genomfort')" class="card">
            <header class="card-head"><h2>Överenskommelser</h2><span class="hint">Syns på personsidan för er två när ni är överens.</span></header>
            <ul v-if="conv.actions.length" class="actions">
              <li v-for="a in conv.actions" :key="a.id" :class="{ struck: a.status === 'Struken' }">
                <div class="a-main">
                  <strong>{{ a.text }}</strong>
                  <div class="muted small">
                    {{ a.owner }}<template v-if="a.dueOn"> · senast {{ fmtDate(a.dueOn) }}</template><template v-if="a.topic"> · {{ a.topic }}</template>
                    <span v-if="a.changedAfterAgreement" class="badge warn">Ändrad efter överenskommelsen</span>
                  </div>
                </div>
                <select class="input sm" :value="a.status" :aria-label="`Status för ${a.text}`" @change="setActionStatus(a, $event.target.value)">
                  <option v-for="(label, key) in ACTION_STATUS" :key="key" :value="key">{{ label }}</option>
                </select>
                <button class="btn ghost sm icon" :aria-label="`Ändra ${a.text}`" @click="editAction(a)"><Icon name="edit" :size="14" /></button>
              </li>
            </ul>
            <form class="card-body action-form" @submit.prevent="addAction">
              <input v-model="actionForm.text" class="input wide" maxlength="1000" placeholder="Vad kom ni överens om?" />
              <select v-model="actionForm.owner" class="input" aria-label="Ansvarig">
                <option v-for="o in OWNERS" :key="o" :value="o">{{ o }}</option>
              </select>
              <input v-model="actionForm.dueOn" type="date" class="input" aria-label="Senast" />
              <input v-model="actionForm.topic" class="input" maxlength="80" placeholder="Område (valfritt)" />
              <button class="btn primary" type="submit" :disabled="!actionForm.text.trim() || busy"><Icon name="plus" :size="16" /> Lägg till</button>
            </form>
          </section>

          <!-- Logg och historik -->
          <section class="card">
            <header class="card-head">
              <h2>Logg</h2>
              <span class="hint">
                <Icon :name="conv.chainOk ? 'shield' : 'alert'" :size="14" />
                {{ conv.chainOk ? 'Kedjan stämmer' : 'Kedjan stämmer inte' }} · kontrollsumma {{ conv.checksumShort }}
              </span>
              <span class="spacer" />
              <button class="btn ghost sm" @click="showLog = !showLog">{{ showLog ? 'Dölj' : 'Visa' }} logg och historik</button>
            </header>
            <div v-if="showLog" class="card-body log">
              <h3>Vem har öppnat samtalet</h3>
              <table class="tbl">
                <tbody>
                  <tr v-for="l in conv.accessLog" :key="l.seq" :class="{ denied: l.action.includes('nekat') }">
                    <td class="muted small">{{ fmtDateTime(l.at) }}</td>
                    <td>{{ l.userName }}</td>
                    <td>{{ l.action }}<span v-if="l.detail" class="muted"> · {{ l.detail }}</span></td>
                    <td class="muted small">{{ l.authMethod }}</td>
                  </tr>
                </tbody>
              </table>
              <h3>Ändringshistorik</h3>
              <p v-if="!conv.revisions.length" class="muted small">Inga ändringar än.</p>
              <table v-else class="tbl">
                <tbody>
                  <tr v-for="r in conv.revisions" :key="r.seq">
                    <td class="muted small">{{ fmtDateTime(r.at) }}</td>
                    <td>{{ r.userName }}</td>
                    <td>
                      {{ r.field }}
                      <div class="small"><span class="old">{{ r.oldValue ?? '–' }}</span> → {{ r.newValue ?? '–' }}</div>
                    </td>
                  </tr>
                </tbody>
              </table>
              <p class="faint small">Hela kontrollsumman: <code>{{ conv.checksum }}</code></p>
            </div>
          </section>
        </div>

        <aside class="side">
          <section class="card who-sees">
            <header class="card-head"><Icon name="eye" :size="16" /><h2>Vem ser vad</h2></header>
            <ul class="card-body">
              <li><strong>Du och {{ otherName }}</strong> ser samtalet. Ingen annan, inte heller admin.</li>
              <li>Svaren syns för den andra när ni båda har delat, eller när samtalet startar.</li>
              <li v-if="isEmployee">Dolda rader i underlaget ser inte chefen.</li>
              <li>Måendet tas inte med i mejl och export om du inte väljer det.</li>
              <li>Varje gång någon öppnar eller ändrar samtalet sparas i loggen.</li>
              <li>Försöker någon annan öppna samtalet får chefen ett larm direkt.</li>
            </ul>
            <RouterLink to="/medarbetarsamtal/sa-skyddas" class="card-body small">Så skyddas samtalen</RouterLink>
          </section>
        </aside>
      </div>

      <!-- Utskrift: bara det här syns när sidan skrivs ut -->
      <div class="print-only">
        <h1>{{ conv.period.name }} – {{ conv.resourceName }}</h1>
        <p>Medarbetare {{ conv.employeeName }} · Chef {{ conv.managerName }} · {{ conv.statusLabel }}</p>
        <pre>{{ mailBody(conv, include) }}</pre>
      </div>

      <Modal v-if="exportOpen" title="Exportera sammanfattningen" @close="exportOpen = false">
        <p class="small">Överenskommelserna och kontrollsumman tas alltid med. Varje export sparas i samtalets logg.</p>
        <label class="check"><input v-model="include.answers" type="checkbox" /> Ta med svaren i korthet</label>
        <label class="check"><input v-model="include.mood" type="checkbox" /> Ta med mående och mjuka värden</label>
        <div class="export-list">
          <button class="btn" @click="sendMail"><Icon name="mail" :size="16" /> Mejl</button>
          <a class="btn" :href="xlsxHref" download><Icon name="table" :size="16" /> Excel</a>
          <button class="btn" @click="printPdf"><Icon name="printer" :size="16" /> Skriv ut eller spara som PDF</button>
          <button class="btn" @click="copyText"><Icon name="copy" :size="16" /> Kopiera text</button>
        </div>
        <p v-if="mail?.shortened" class="faint small">Mejltexten är kortad. Bifoga Excel eller PDF för hela sammanfattningen.</p>
        <template #footer>
          <button class="btn" @click="exportOpen = false">Stäng</button>
        </template>
      </Modal>

      <Modal v-if="editingAction" title="Ändra överenskommelsen" @close="editingAction = null">
        <label class="field"><span>Överenskommelse</span><textarea v-model="editingAction.text" class="input" rows="3" maxlength="1000" /></label>
        <div class="form-grid">
          <label class="field">
            <span>Ansvarig</span>
            <select v-model="editingAction.owner" class="input"><option v-for="o in OWNERS" :key="o" :value="o">{{ o }}</option></select>
          </label>
          <label class="field"><span>Senast</span><input v-model="editingAction.dueOn" type="date" class="input" /></label>
          <label class="field">
            <span>Status</span>
            <select v-model="editingAction.status" class="input">
              <option v-for="(label, key) in ACTION_STATUS" :key="key" :value="key">{{ label }}</option>
            </select>
          </label>
          <label class="field"><span>Område</span><input v-model="editingAction.topic" class="input" maxlength="80" /></label>
        </div>
        <p v-if="readonly" class="faint small">Ni är redan överens. Ändringen märks Ändrad efter överenskommelsen.</p>
        <template #footer>
          <button class="btn" @click="editingAction = null">Avbryt</button>
          <button class="btn primary" :disabled="busy" @click="saveAction">Spara</button>
        </template>
      </Modal>
    </template>
  </div>
</template>

<style scoped>
.crumbs {
  margin: 0 0 4px;
  color: var(--text-muted);
}
.steps {
  display: flex;
  gap: 4px;
  list-style: none;
  padding: 0;
  margin: 0 0 16px;
  flex-wrap: wrap;
}
.steps li {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 6px 12px 6px 6px;
  border-radius: 999px;
  background: var(--surface-2);
  color: var(--text-muted);
  font-size: var(--fs-sm);
}
.steps .dot {
  display: inline-grid;
  place-items: center;
  width: 22px;
  height: 22px;
  border-radius: 50%;
  background: var(--surface);
  font-weight: 700;
  font-size: var(--fs-xs);
}
.steps li.done {
  color: var(--success);
}
.steps li.now {
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 600;
}
.steps li.now .dot {
  background: var(--accent);
  color: var(--on-accent);
}
.layout {
  display: grid;
  grid-template-columns: minmax(0, 1fr) 280px;
  gap: 16px;
  align-items: start;
}
.main {
  display: grid;
  gap: 12px;
}
.side {
  position: sticky;
  top: 72px;
}
.next {
  border-left: 4px solid var(--accent);
}
.next-row {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  align-items: center;
}
.input.sm {
  height: 32px;
  width: auto;
}
.qs {
  display: grid;
  gap: 18px;
}
.q-head p {
  margin: 2px 0 6px;
}
.answers {
  display: grid;
  gap: 10px;
}
.answers.two {
  grid-template-columns: 1fr 1fr;
}
.answer {
  display: grid;
  gap: 6px;
}
.answer.theirs {
  background: var(--surface-2);
  border-radius: 8px;
  padding: 8px 10px;
}
.answer .value {
  font-weight: 600;
}
.answer .text {
  margin: 0;
  white-space: pre-wrap;
}
.scale {
  display: inline-flex;
  gap: 4px;
}
.scale button {
  width: 30px;
  height: 30px;
  border-radius: 6px;
  border: 1px solid var(--border);
  background: var(--surface);
  color: var(--text);
  font: inherit;
  cursor: pointer;
}
.scale.big button {
  width: 38px;
  height: 34px;
}
.scale button[aria-pressed='true'] {
  background: var(--accent);
  border-color: var(--accent);
  color: var(--on-accent);
  font-weight: 700;
}
.scale button:disabled {
  cursor: default;
  opacity: 0.7;
}
.check {
  display: flex;
  gap: 8px;
  align-items: center;
}
.numbers {
  display: flex;
  flex-wrap: wrap;
  gap: 18px;
  margin-bottom: 10px;
}
.numbers > div {
  display: grid;
}
.numbers .n {
  font-size: var(--fs-xl, 22px);
  font-weight: 700;
}
.months {
  display: grid;
  grid-template-columns: repeat(12, 1fr);
  gap: 4px;
  height: 70px;
  align-items: end;
  margin-bottom: 4px;
}
.month {
  display: grid;
  grid-template-rows: 1fr auto;
  height: 100%;
  align-items: end;
  text-align: center;
}
.month .bar {
  display: block;
  background: var(--accent);
  border-radius: 3px 3px 0 0;
  min-height: 2px;
}
.month.over .bar {
  background: var(--danger);
}
.month .lbl {
  font-size: var(--fs-xs);
  color: var(--text-faint);
}
.tbl {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--fs-sm);
  margin-top: 8px;
}
.tbl th,
.tbl td {
  text-align: left;
  padding: 6px 8px;
  border-top: 1px solid var(--border);
  vertical-align: top;
}
.tbl th {
  color: var(--text-muted);
  font-weight: 600;
}
.tbl .num {
  text-align: right;
}
.tbl textarea {
  min-width: 160px;
}
.hiddenrow {
  opacity: 0.55;
}
.warn-text {
  color: var(--occ-near-fg);
}
.add-row {
  display: flex;
  gap: 8px;
  margin-top: 8px;
}
.plan + .plan {
  margin-top: 12px;
}
.plan-head {
  display: flex;
  gap: 8px;
  align-items: center;
  flex-wrap: wrap;
}
.moves {
  list-style: none;
  padding: 0;
  margin: 6px 0;
  display: grid;
  gap: 6px;
}
.notice.warn {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
  display: flex;
  gap: 8px;
  align-items: center;
  flex-wrap: wrap;
  margin-bottom: 12px;
}
.notice.small {
  margin: 6px 0 0;
}
.actions {
  list-style: none;
  margin: 0;
  padding: 0;
}
.actions li {
  display: grid;
  grid-template-columns: 1fr auto auto;
  gap: 8px;
  align-items: center;
  padding: 10px 16px;
  border-top: 1px solid var(--border);
}
.actions li.struck .a-main {
  text-decoration: line-through;
  opacity: 0.6;
}
.badge.warn {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
  margin-left: 6px;
}
.action-form {
  display: grid;
  grid-template-columns: 2fr 1fr 1fr 1fr auto;
  gap: 8px;
}
.log h3 {
  font-size: var(--fs-md, 15px);
  margin: 12px 0 4px;
}
.log tr.denied td {
  color: var(--danger);
}
.log .old {
  color: var(--text-faint);
  text-decoration: line-through;
}
.log code {
  word-break: break-all;
}
.who-sees ul {
  margin: 0;
  padding-left: 32px;
  display: grid;
  gap: 6px;
  font-size: var(--fs-sm);
}
.who-sees a {
  display: block;
}
.lockcard {
  border: 1px solid var(--danger);
}
.lockcard .card-head {
  color: var(--danger);
  gap: 8px;
}
.changes {
  list-style: none;
  padding: 0;
  display: grid;
  gap: 8px;
}
.changes li {
  display: flex;
  gap: 8px;
  align-items: center;
  flex-wrap: wrap;
  padding: 10px;
  border-radius: 8px;
  background: var(--surface-2);
}
.export-list {
  display: grid;
  gap: 8px;
  margin: 12px 0;
}
.form-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
  margin-top: 12px;
}
.print-only {
  display: none;
}
@media (max-width: 1023px) {
  .layout {
    grid-template-columns: 1fr;
  }
  .side {
    position: static;
  }
}
@media (max-width: 767px) {
  .answers.two,
  .action-form {
    grid-template-columns: 1fr;
  }
  .tbl {
    display: block;
    overflow-x: auto;
  }
}
@media print {
  .conv-page > :not(.print-only) {
    display: none !important;
  }
  .print-only {
    display: block;
  }
  .print-only pre {
    white-space: pre-wrap;
    font-family: inherit;
  }
}
</style>

<style>
/* Utskrift av samtalet: appens ram skrivs inte ut. */
@media print {
  .shell > .topbar,
  .shell > .sidebar,
  .shell > .bottomnav {
    display: none !important;
  }
  .shell {
    display: block !important;
  }
}
</style>
