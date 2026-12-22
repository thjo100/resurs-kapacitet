<script setup>
// Att lämna över (v1.39): det som personen ansvarar för i PULS när hen slutar. Appen letar upp raderna, och de försvinner när
// de är lösta. Knappen finns bara för den som får göra ändringen (action från servern).
import { computed, reactive, ref, watch } from 'vue'
import { api } from '../api.js'
import { loadPlanning, store, toast, toastError } from '../store.js'
import { groupHandovers, nothingToHandOver } from '../utils/checklists.js'
import { fmtH } from '../utils/format.js'
import Icon from './Icon.vue'

const props = defineProps({ list: { type: Object, required: true } })
const emit = defineEmits(['updated'])
const rows = ref(null)
const people = ref([])
const managers = ref([])
const picks = reactive({})
const busy = ref(false)
const key = (r) => `${r.kind}-${r.id}`

async function load() {
  try {
    rows.value = await api.get(`/api/checklists/${props.list.id}/handovers`)
    if (!people.value.length && rows.value.some((r) => r.action)) {
      const all = (await api.get('/api/people')).people
      const today = new Date().toISOString().slice(0, 10)
      people.value = all.filter((p) => p.isActive && p.id !== props.list.resourceId && !(p.endDate && p.endDate < today))
    }
    if (!managers.value.length && rows.value.some((r) => r.action === 'Chef'))
      managers.value = (await api.get(`/api/people/${encodeURIComponent(props.list.slug)}/manager`)).candidates
  } catch (e) {
    toastError(e)
  }
}
watch(() => [props.list.id, props.list.date], load, { immediate: true })

const groups = computed(() => groupHandovers(rows.value ?? []))
const left = computed(() => (rows.value ?? []).filter((r) => r.blocking).length)
const none = computed(() => nothingToHandOver(rows.value ?? []))

async function send(r) {
  const pick = picks[key(r)]
  busy.value = true
  try {
    const body = { kind: r.kind, id: r.id }
    if (r.action === 'Chef') body.toUserId = Number(pick)
    else if (pick !== 'tillbaka') body.toResourceId = Number(pick)
    const updated = await api.post(`/api/checklists/${props.list.id}/handovers`, body)
    toast(pick === 'tillbaka' ? `${r.name} ligger i Att fördela.` : `${r.name} är överlämnat.`, { type: 'success' })
    loadPlanning(store.year, { silent: true })
    await load()
    emit('updated', updated)
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="handover">
    <h3 class="group">Att lämna över <span v-if="rows" class="count">{{ left ? `${left} kvar` : 'klart' }}</span></h3>
    <p v-if="!rows" class="muted small pad">Letar…</p>
    <template v-else>
      <div v-for="g in groups" :key="g.label" class="kind">
        <strong class="small">{{ g.label }}</strong>
        <div v-for="(r, i) in g.rows" :key="r.id ?? i" class="h-row">
          <div class="what">
            <RouterLink v-if="r.link" :to="r.link">{{ r.name }}</RouterLink>
            <span v-else>{{ r.name }}</span>
            <span v-if="r.hours" class="muted small"> · {{ fmtH(r.hours) }}</span>
            <div v-if="r.detail" class="muted small">{{ r.detail }}</div>
          </div>
          <template v-if="r.action">
            <select v-model="picks[key(r)]" class="input" :aria-label="`Vem tar över ${r.name}?`">
              <option :value="undefined" disabled>{{ r.action === 'Chef' ? 'Välj ny chef…' : 'Välj…' }}</option>
              <option v-if="r.action === 'PersonEllerTom'" value="tillbaka">Tillbaka till Att fördela</option>
              <template v-if="r.action === 'Chef'"><option v-for="m in managers" :key="m.id" :value="m.id">{{ m.name }}</option></template>
              <template v-else><option v-for="p in people" :key="p.id" :value="p.id">{{ p.name }}</option></template>
            </select>
            <button class="btn sm" type="button" :disabled="busy || !picks[key(r)]" @click="send(r)">Lämna över</button>
          </template>
        </div>
      </div>
      <p v-if="none.length" class="muted small pad none"><Icon name="check" :size="14" /> Inget att lämna över: {{ none.join(', ') }}.</p>
    </template>
  </div>
</template>

<style scoped>
.group {
  margin: 0;
  padding: 6px var(--sp-4);
  background: var(--surface-2);
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.count {
  font-weight: 400;
}
.pad {
  margin: 0;
  padding: var(--sp-3) var(--sp-4);
}
.none .icon {
  color: var(--success);
}
.kind {
  padding: var(--sp-3) var(--sp-4) var(--sp-2);
  border-bottom: 1px solid var(--border);
}
.h-row {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
  padding: 6px 0;
}
.what {
  flex: 1;
  min-width: 0;
}
.h-row .input {
  width: 200px;
}
@media (max-width: 767px) {
  .h-row {
    flex-wrap: wrap;
  }
  .what {
    flex-basis: 100%;
  }
  .h-row .input {
    flex: 1;
  }
}
</style>
