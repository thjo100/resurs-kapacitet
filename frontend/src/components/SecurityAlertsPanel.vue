<script setup>
// Säkerhetslarm på Översikt (v1.28): misstänkta försök att ta sig in i en medarbetares samtal. Funktionschefen ser
// detaljerna för sina medarbetare, admin ser samma händelser utan samtalsdetaljer. Larm går inte att ta bort: Kvittera
// lägger till en rad, och larmet flyttar till Tidigare larm.
import { computed, ref } from 'vue'
import { store, ackSecurityAlert, toastError, hasRole } from '../store.js'
import { fmtDateTime } from '../utils/format.js'
import { SEVERITY } from '../utils/conversation.js'
import Icon from './Icon.vue'
import Modal from './Modal.vue'

const alerts = computed(() => store.security.alerts ?? [])
const fresh = computed(() => alerts.value.filter((a) => !a.acknowledged))
const earlier = computed(() => alerts.value.filter((a) => a.acknowledged))
const showEarlier = ref(false)
const isManager = computed(() => hasRole('Funktionschef'))
const isAdmin = computed(() => store.me?.role === 'Admin')
const title = computed(() => {
  const n = fresh.value.length
  if (!n) return 'Säkerhetslarm'
  const word = n === 1 ? 'nytt säkerhetslarm' : 'nya säkerhetslarm'
  if (isManager.value) return `${n} ${word} om dina medarbetare`
  return `${n} ${word}`
})

const ack = ref(null)
const comment = ref('')
const busy = ref(false)
function openAck(a) {
  ack.value = a
  comment.value = ''
}
async function doAck() {
  busy.value = true
  try {
    await ackSecurityAlert(ack.value.id, comment.value)
    ack.value = null
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <section v-if="alerts.length || !store.security.chainOk" class="alarm" :class="{ quiet: !fresh.length && store.security.chainOk }" aria-live="polite">
    <header class="alarm-head">
      <Icon name="alert" :size="18" />
      <h2>{{ title }}</h2>
      <span class="spacer" />
      <RouterLink to="/medarbetarsamtal/sa-skyddas" class="small">Så skyddas samtalen</RouterLink>
    </header>
    <p v-if="!store.security.chainOk" class="notice bad small">
      <Icon name="lock" :size="16" /> Larmloggen stämmer inte: larm kan ha tagits bort eller ändrats utanför appen.
    </p>
    <ul class="rows">
      <li v-for="a in fresh" :key="a.id" class="row-item">
        <span class="sev" :class="a.severity">{{ SEVERITY[a.severity] }}</span>
        <div class="what">
          <div class="t">{{ a.kind }}</div>
          <div class="d">{{ a.text }}</div>
          <div class="meta">
            {{ fmtDateTime(a.at) }}<template v-if="a.authMethod"> · {{ a.authMethod }}</template
            ><template v-if="a.remoteAddress"> · {{ a.remoteAddress }}</template>
            <template v-if="a.conversationId"> · <RouterLink :to="`/medarbetarsamtal/${a.conversationId}`">Öppna samtalet</RouterLink></template>
          </div>
        </div>
        <button type="button" class="btn sm" @click="openAck(a)">Kvittera</button>
      </li>
    </ul>
    <p v-if="!fresh.length" class="muted small">Inga nya larm.</p>
    <footer class="foot small">
      <span>
        Larm går inte att ta bort<template v-if="isAdmin && !isManager">, inte heller av admin</template>. Kvittera lägger till en rad.
        <template v-if="store.security.chainOk && store.security.lastId"> Kedjan stämmer · senaste nr {{ store.security.lastId }}</template>
      </span>
      <button v-if="earlier.length" type="button" class="link-btn" @click="showEarlier = !showEarlier">
        {{ showEarlier ? 'Dölj' : 'Visa' }} tidigare larm ({{ earlier.length }})
      </button>
    </footer>
    <ul v-if="showEarlier" class="rows earlier">
      <li v-for="a in earlier" :key="a.id" class="row-item">
        <span class="sev" :class="a.severity">{{ SEVERITY[a.severity] }}</span>
        <div class="what">
          <div class="t">{{ a.kind }}</div>
          <div class="d">{{ a.text }}</div>
          <div class="meta">
            {{ fmtDateTime(a.at) }}
            <template v-for="k in a.acks" :key="k.at"> · Kvitterat av {{ k.by }} {{ fmtDateTime(k.at) }}<template v-if="k.comment">: {{ k.comment }}</template></template>
          </div>
        </div>
      </li>
    </ul>

    <Modal v-if="ack" title="Kvittera larmet" @close="ack = null">
      <p class="small">{{ ack.text }}</p>
      <label class="field">
        <span>Kommentar<template v-if="!ack.requiresComment"> (valfri)</template></span>
        <textarea v-model="comment" class="input" rows="3" maxlength="1000" placeholder="T.ex. Pratat med admin, det var en lösenordsåterställning som Sara bad om." />
      </label>
      <p class="faint small">Larmet finns kvar och flyttar till Tidigare larm. Kvitteringen gäller bara dig.</p>
      <template #footer>
        <button type="button" class="btn" @click="ack = null">Avbryt</button>
        <button type="button" class="btn primary" :disabled="busy || (ack.requiresComment && !comment.trim())" @click="doAck">Kvittera</button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
.alarm {
  background: var(--danger-soft);
  border: 1px solid var(--danger);
  border-radius: var(--r-lg, 10px);
  padding: 14px 16px;
  margin-bottom: 16px;
  box-shadow: var(--sh-1);
}
.alarm.quiet {
  background: var(--surface);
  border-color: var(--border);
}
.alarm-head {
  display: flex;
  align-items: center;
  gap: 8px;
  color: var(--danger);
}
.alarm.quiet .alarm-head {
  color: var(--text-muted);
}
.alarm-head h2 {
  margin: 0;
  font-size: var(--fs-lg);
}
.rows {
  list-style: none;
  margin: 10px 0 0;
  padding: 0;
  display: grid;
  gap: 8px;
}
.row-item {
  background: var(--surface);
  border-radius: 8px;
  padding: 10px 12px;
  display: grid;
  grid-template-columns: auto 1fr auto;
  gap: 10px;
  align-items: start;
}
.sev {
  font-size: var(--fs-xs);
  font-weight: 700;
  padding: 2px 8px;
  border-radius: 999px;
  background: var(--danger);
  color: var(--on-accent);
  white-space: nowrap;
}
.sev.Medel {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.sev.Kritisk {
  background: var(--text);
  color: var(--surface);
}
.t {
  font-weight: 600;
}
.d,
.meta {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.meta {
  color: var(--text-faint);
  margin-top: 2px;
}
.foot {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  justify-content: space-between;
  color: var(--text-muted);
  margin-top: 10px;
}
.earlier .row-item {
  opacity: 0.8;
}
@media (max-width: 767px) {
  .row-item {
    grid-template-columns: 1fr;
  }
}
</style>
