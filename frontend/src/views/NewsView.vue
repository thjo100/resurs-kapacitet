<script setup>
import { onMounted, ref } from 'vue'
import { store, markReleasesSeen } from '../store.js'
import { fmtDate } from '../utils/format.js'
import Icon from '../components/Icon.vue'
import Expander from '../components/Expander.vue'

const typeLabel = { new: 'Nytt', improved: 'Förbättrat', fix: 'Rättat' }
// Senaste versionen är utfälld, äldre visar bara rubriken tills man klickar.
const open = ref(new Set())
const isOpen = (r, i) => (i === 0) !== open.value.has(r.version)
function toggle(r) {
  const s = new Set(open.value)
  s.has(r.version) ? s.delete(r.version) : s.add(r.version)
  open.value = s
}
onMounted(markReleasesSeen)
</script>

<template>
  <div class="page narrow">
    <div class="page-head">
      <div>
        <h1>Nyheter</h1>
        <p class="sub">
          Vad som är nytt i PULS. Du kör version <strong>{{ store.version?.version }}</strong>
          <template v-if="store.version?.commit"> ({{ store.version.commit.slice(0, 7) }})</template>.
        </p>
      </div>
    </div>
    <div v-if="!store.releases.length" class="empty"><Icon name="sparkles" :size="36" class="icon" /><p>Inga release notes.</p></div>
    <ol class="releases">
      <li v-for="(r, i) in store.releases" :key="r.version" class="card" :class="{ closed: !isOpen(r, i) }">
        <button type="button" class="head" :aria-expanded="isOpen(r, i)" :aria-controls="`rel-${r.version}`" @click="toggle(r)">
          <Icon name="chevron-right" :size="16" class="chev" />
          <span class="ver" :class="{ latest: i === 0 }">v{{ r.version }}</span>
          <h2>{{ r.title }}</h2>
          <span class="spacer" />
          <time class="muted small">{{ fmtDate(r.date) }}</time>
        </button>
        <Expander :id="`rel-${r.version}`" :open="isOpen(r, i)">
          <ul>
            <li v-for="(it, j) in r.items" :key="j">
              <span class="badge" :class="`nt-${it.type}`">{{ typeLabel[it.type] || it.type }}</span>
              <span>{{ it.text }}</span>
            </li>
          </ul>
        </Expander>
      </li>
    </ol>
  </div>
</template>

<style scoped>
.narrow {
  max-width: 860px;
}
.releases {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.releases > li {
  padding: var(--sp-3) var(--sp-5);
}
.head {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  flex-wrap: wrap;
  width: 100%;
  padding: 0;
  border: 0;
  background: none;
  color: inherit;
  font: inherit;
  text-align: left;
  cursor: pointer;
}
.head h2 {
  font-size: var(--fs-lg);
}
.chev {
  color: var(--text-muted);
  transition: transform var(--dur-2) ease;
  transform: rotate(90deg);
}
.closed .chev {
  transform: rotate(0deg);
}
.releases ul {
  padding-top: var(--sp-3);
}
.ver {
  font-family: var(--mono);
  font-size: var(--fs-sm);
  font-weight: 700;
  padding: 2px 8px;
  border-radius: var(--r-full);
  background: var(--surface-2);
  color: var(--text-muted);
}
.ver.latest {
  background: var(--accent);
  color: var(--on-accent);
}
ul {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
}
ul li {
  display: flex;
  gap: 10px;
  align-items: baseline;
}
.badge {
  flex: none;
  min-width: 78px;
  justify-content: center;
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
@media (max-width: 640px) {
  .head {
    flex-wrap: nowrap;
    gap: var(--sp-2);
  }
  .head h2 {
    flex: 1;
    min-width: 0;
    font-size: var(--fs-base);
  }
  .head .spacer {
    display: none;
  }
  .head time {
    white-space: nowrap;
    font-size: var(--fs-xs);
  }
  .releases ul li {
    flex-direction: column;
    gap: 4px;
  }
  .badge {
    min-width: 0;
  }
}
</style>
