<script setup>
// Från ledningsgruppen (v1.45): påminnelsen inför veckomötet och den inloggades öppna åtgärder, överst på Översikt.
// Syns bara för medlemmarna i ledningsgruppen och går inte att dölja (den kräver handling). Se docs/plan-ledningsgrupp.md.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { loadLeadership, store, toastError } from '../store.js'
import { meetingDay, shortDay } from '../utils/leadership.js'
import { todayIso } from '../utils/lifecycle.js'
import LeadershipItemDialog from './LeadershipItemDialog.vue'
import Icon from './Icon.vue'

onMounted(loadLeadership)
const lg = computed(() => store.leadership)
const actions = computed(() => lg.value?.actions ?? [])
const show = computed(() => !!lg.value?.isMember && (!!lg.value.reminder || actions.value.length > 0))
const today = todayIso()
const busy = ref(false)
const submitOpen = ref(false)

async function done(a) {
  busy.value = true
  try {
    await api.put(`/api/leadership/actions/${a.id}/done`, { done: true })
    await loadLeadership()
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <section v-if="show" class="card lg-tasks" aria-labelledby="lg-tasks">
    <header class="card-head">
      <div class="head-text">
        <h2 id="lg-tasks">Från ledningsgruppen</h2>
        <p class="muted small">Nästa möte {{ meetingDay(lg.meeting.date, today) }} kl. {{ lg.meeting.startTime.replace(':', '.') }}</p>
      </div>
      <span class="spacer" />
      <RouterLink class="btn sm" to="/ledningsgrupp">Till agendan</RouterLink>
    </header>
    <div v-if="lg.reminder" class="reminder">
      <Icon name="clock" :size="16" />
      <span>{{ lg.reminder }}</span>
      <button type="button" class="link-btn" @click="submitOpen = true">Skicka in en punkt</button>
    </div>
    <ul v-if="actions.length" class="acts">
      <li v-for="a in actions" :key="a.id">
        <input type="checkbox" :disabled="busy" :aria-label="`${a.title} klar`" @change="done(a)" />
        <span class="t">{{ a.title }}<span v-if="a.itemTitle" class="muted small"> · {{ a.itemTitle }}</span></span>
        <span class="spacer" />
        <span class="chip lgtag">Ledningsgrupp</span>
        <span class="small nowrap" :class="a.dueDate && a.dueDate < today ? 'warning-text' : 'muted'">{{ a.dueDate ? shortDay(a.dueDate) : '' }}</span>
      </li>
    </ul>
    <LeadershipItemDialog v-if="submitOpen" @close="submitOpen = false" />
  </section>
</template>

<style scoped>
.lg-tasks {
  margin-bottom: var(--sp-4);
  overflow: hidden;
}
.head-text h2 {
  margin: 0;
}
.head-text p {
  margin: 0;
}
.reminder {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  flex-wrap: wrap;
  padding: var(--sp-3) var(--sp-4);
  background: var(--accent-soft);
  color: var(--text);
}
.reminder :deep(svg) {
  color: var(--accent);
}
.acts {
  list-style: none;
  margin: 0;
  padding: 0;
}
.acts li {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 8px var(--sp-4);
  border-top: 1px solid var(--border);
}
.acts input {
  width: 16px;
  height: 16px;
  accent-color: var(--accent);
}
.lgtag {
  background: var(--new-bg);
  color: var(--new-fg);
}
</style>
