<script setup>
// Dina uppgifter (v1.39): den egna listan på Översikt för den som börjar eller slutar. Samma uppgifter som i checklistan på
// personsidan. När allt är klart visas ett tack, och rutan försvinner dagen efter.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { loadChecklistInbox, store, toastError, usePref } from '../store.js'
import { todayIso } from '../utils/lifecycle.js'
import { day, groupTasks, othersDo, ownTasks } from '../utils/checklists.js'
import ChecklistRow from './ChecklistRow.vue'
import Expander from './Expander.vue'
import Icon from './Icon.vue'

onMounted(loadChecklistInbox)
const today = todayIso()
const open = usePref('oversikt.uppgifter', true, (v) => typeof v === 'boolean')
const showDone = ref(false)
const busy = ref(false)
const lists = computed(() =>
  (store.checklistInbox?.mine ?? []).map((list) => {
    const own = ownTasks(list)
    return { list, own, groups: groupTasks(list.kind, own.left), others: othersDo(list) }
  }),
)
const lead = (l) =>
  l.kind === 'Slutar'
    ? `Din sista dag är ${day(l.date, today)}.`
    : `Det här hjälper dig att komma igång. Du ${l.date <= today ? 'började' : 'börjar'} ${day(l.date, today)}.`

async function toggle(task, done) {
  busy.value = true
  try {
    await api.put(`/api/checklists/tasks/${task.id}`, { done })
  } catch (e) {
    toastError(e)
  } finally {
    await loadChecklistInbox()
    busy.value = false
  }
}
</script>

<template>
  <section v-for="{ list, own, groups, others } in lists" :key="list.id" class="card mine" :aria-labelledby="`mine-${list.id}`">
    <header class="card-head" :class="{ closed: !open }">
      <div class="head-text">
        <h2 :id="`mine-${list.id}`">Dina uppgifter</h2>
        <p class="muted small">{{ lead(list) }}</p>
      </div>
      <span class="spacer" />
      <span class="small muted nowrap">{{ own.done }} av {{ own.total }} klara</span>
      <div class="progress done bar" aria-hidden="true"><div class="fill" :style="{ width: `${own.total ? (own.done / own.total) * 100 : 100}%` }" /></div>
      <button type="button" class="btn ghost icon sm" :aria-expanded="open" :aria-label="open ? 'Fäll ihop' : 'Fäll ut'" @click="open = !open">
        <Icon :name="open ? 'chevron-up' : 'chevron-down'" :size="16" />
      </button>
    </header>
    <Expander :open="open">
      <p v-if="own.allDone" class="thanks"><Icon name="check" :size="18" /> {{ list.kind === 'Slutar' ? 'Allt är klart. Tack för din tid här!' : 'Allt är klart. Bra jobbat, nu är du igång!' }}</p>
      <template v-for="g in groups" :key="g.title">
        <h3 class="group">{{ g.title }}</h3>
        <ChecklistRow v-for="t in g.tasks" :key="t.id" :task="t" :busy="busy" @toggle="(v) => toggle(t, v)" />
      </template>
      <div v-if="own.finished.length" class="finished">
        <button type="button" class="link-btn" :aria-expanded="showDone" @click="showDone = !showDone">{{ showDone ? 'Dölj klara' : `Visa klara (${own.finished.length})` }}</button>
      </div>
      <Expander :open="showDone">
        <ChecklistRow v-for="t in own.finished" :key="t.id" :task="t" :busy="busy" @toggle="(v) => toggle(t, v)">
          <template v-if="t.done && !t.auto" #end><button class="btn ghost sm" type="button" :disabled="busy" @click="toggle(t, false)">Ångra</button></template>
        </ChecklistRow>
      </Expander>
      <p v-if="others.length || list.buddy" class="others small">
        <template v-if="list.buddy">Din fadder är <RouterLink :to="`/person/${list.buddy.slug}`">{{ list.buddy.name }}</RouterLink>. </template>
        <template v-if="others.length"><strong>Andra ordnar åt dig:</strong> {{ others.map((t) => `${t.title} (${t.assigneeName}, ${day(t.dueOn, today)})`).join(', ') }}.</template>
      </p>
    </Expander>
  </section>
</template>

<style scoped>
.mine {
  margin-bottom: var(--sp-4);
  overflow: hidden;
}
.card-head {
  padding: var(--sp-3) var(--sp-4);
}
.card-head.closed {
  border-bottom: 0;
}
.head-text p {
  margin: 0;
}
.bar {
  width: 160px;
}
.group {
  margin: 0;
  padding: 6px var(--sp-4);
  background: var(--surface-2);
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.group + .cl-row {
  border-top: 0;
}
.finished,
.others {
  margin: 0;
  padding: var(--sp-3) var(--sp-4);
  border-top: 1px solid var(--border);
}
.link-btn {
  border: 0;
  background: none;
  padding: 0;
  font: inherit;
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--accent);
  cursor: pointer;
}
.thanks {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  margin: 0;
  padding: var(--sp-4);
  color: var(--success);
  font-weight: 600;
}
@media (max-width: 767px) {
  .bar {
    display: none;
  }
}
</style>
