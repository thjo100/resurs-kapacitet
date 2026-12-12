<script setup>
// Alla team (/team): vad de gör, vem som leder dem och beläggningen de kommande månaderna.
import { computed, onMounted, ref } from 'vue'
import { api } from '../api.js'
import { store, toastError } from '../store.js'
import ContactName from '../components/ContactName.vue'
import { monthLabel } from '../utils/pages.js'
import OccCell from '../components/OccCell.vue'
import PersonPhoto from '../components/PersonPhoto.vue'
import Icon from '../components/Icon.vue'

const teams = ref(null)
const q = ref('')

onMounted(async () => {
  try {
    teams.value = await api.get('/api/teams/pages')
  } catch (e) {
    teams.value = []
    toastError(e)
  }
})

const shown = computed(() => {
  const t = q.value.trim().toLowerCase()
  if (!teams.value || !t) return teams.value ?? []
  return teams.value.filter((x) => [x.name, x.description, x.lead, x.slug].some((v) => v?.toLowerCase().includes(t)))
})
const thresholds = computed(() => store.planning?.settings)
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Team</h1>
        <p class="sub">Vad teamen gör, vem som leder dem och hur belagda de är de kommande månaderna.</p>
      </div>
      <span class="spacer" />
      <label class="search">
        <Icon name="search" :size="14" />
        <span class="sr-only">Filtrera team</span>
        <input v-model="q" class="input" type="search" placeholder="Filtrera team…" />
      </label>
    </div>

    <div v-if="!teams" class="team-grid">
      <div v-for="i in 3" :key="i" class="skeleton" style="height: 240px; border-radius: 10px" />
    </div>
    <div v-else-if="!shown.length" class="card empty">
      <Icon name="users" :size="28" />
      <h3>{{ teams.length ? 'Inga team matchar' : 'Inga team ännu' }}</h3>
      <p v-if="!teams.length">Team läggs upp under Admin → Team.</p>
    </div>
    <div v-else class="team-grid">
      <RouterLink
        v-for="t in shown"
        :key="t.id"
        :to="`/team/${t.slug}`"
        class="card team-card"
        :class="{ inactive: !t.isActive }"
        :style="{ '--team': t.color }"
      >
        <div class="tc-head">
          <div class="tc-title">
            <h2>{{ t.name }}</h2>
            <span class="url">/team/{{ t.slug }}</span>
          </div>
          <span v-if="!t.isActive" class="chip">Inaktivt</span>
        </div>
        <p v-if="t.description" class="muted">{{ t.description }}</p>
        <div v-if="t.lead" class="tc-lead">
          <PersonPhoto :id="t.leadPerson?.id" :name="t.lead" :version="t.leadPerson?.photoVersion" :size="28" />
          <span><span class="muted small">Teamledare</span><br /><ContactName :name="t.lead" /></span>
        </div>
        <div class="stats">
          <div><b class="num">{{ t.people }}</b><span>{{ t.people === 1 ? 'person' : 'personer' }}</span></div>
          <div><b class="num">{{ t.assignments }}</b><span>uppdrag</span></div>
        </div>
        <div v-if="t.capacity" class="tc-occ">
          <span class="muted small">Beläggning kommande månader</span>
          <div class="occ-row">
            <div v-for="(m, i) in t.months" :key="i" class="occ-col">
              <span class="faint xs">{{ monthLabel(m) }}</span>
              <OccCell :allocated="t.allocated[i]" :capacity="t.capacity[i]" mode="percent" :label="`${t.name}, ${monthLabel(m)}`" :thresholds="thresholds" />
            </div>
          </div>
        </div>
        <span class="tc-go">Till teamets sida <Icon name="arrow-right" :size="14" /></span>
      </RouterLink>
    </div>
  </div>
</template>

<style scoped>
.team-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
  gap: var(--sp-4);
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 240px;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
}
.team-card {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding: var(--sp-4);
  border-top: 4px solid var(--team);
  color: var(--text);
  text-decoration: none;
  transition:
    box-shadow var(--dur-2) var(--ease-out),
    border-color var(--dur-2);
}
.team-card:hover {
  box-shadow: var(--sh-2);
  border-color: var(--border-strong);
  border-top-color: var(--team);
}
.team-card.inactive {
  opacity: 0.7;
}
.tc-head {
  display: flex;
  align-items: flex-start;
  gap: var(--sp-2);
}
.tc-title {
  display: flex;
  flex-direction: column;
  min-width: 0;
  flex: 1;
}
.tc-title h2 {
  font-size: var(--fs-xl);
}
.tc-lead {
  display: flex;
  align-items: center;
  gap: 10px;
  line-height: 1.3;
}
.stats {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: var(--sp-2);
  padding: 10px 0;
  border-top: 1px solid var(--border);
  border-bottom: 1px solid var(--border);
}
.stats > div {
  display: flex;
  flex-direction: column;
}
.stats b {
  font-size: 18px;
  text-align: left;
}
.stats span {
  font-size: var(--fs-sm);
  color: var(--text-muted);
}
.tc-occ {
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.occ-row {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 4px;
}
.occ-col {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.tc-go {
  margin-top: auto;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  color: var(--accent);
  font-weight: 600;
  font-size: var(--fs-table);
}
@media (max-width: 767px) {
  .search {
    width: 100%;
  }
}
</style>
