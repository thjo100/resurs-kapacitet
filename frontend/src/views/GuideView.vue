<script setup>
// Kom igång (v1.30): guider för de stora delarna av appen och vad varje roll får göra.
// Steg som inte gäller den inloggade visas nedtonade, så att man ser vad andra roller gör.
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { store, usePref } from '../store.js'
import { AUDIENCES, BASE_ROLES, EXTRA_ROLE_GUIDE, GUIDES, countFor, findGuide, rolesOf, stepApplies } from '../utils/guides.js'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()

const guide = computed(() => (route.query.guide === 'roller' ? null : findGuide(route.query.guide)))
const showRoles = computed(() => route.query.guide === 'roller')
const go = (slug) => router.replace({ query: { guide: slug } })

const onlyMine = usePref('komigang.barami', false, (v) => typeof v === 'boolean')
const myRoles = computed(() => rolesOf(store.me))
const steps = computed(() =>
  (guide.value?.steps ?? [])
    .map((s) => ({ ...s, mine: stepApplies(s, store.me) }))
    .filter((s) => s.mine || !onlyMine.value),
)
const audienceLabels = (s) => (s.who ?? ['alla']).map((k) => AUDIENCES[k])
</script>

<template>
  <div class="page narrow">
    <header class="page-head">
      <div>
        <h1>Kom igång</h1>
        <p class="sub">Börja med Börja här. Flikarna efter visar mer om varje del, och det som gäller din roll är markerat.</p>
      </div>
    </header>

    <section class="card you">
      <Icon name="user" :size="18" class="you-icon" />
      <div>
        <p class="you-title">
          Du är inloggad som <strong>{{ store.me?.displayName }}</strong>
          <template v-if="myRoles.length">
            med rollen
            <template v-for="(r, i) in myRoles" :key="r.key"><span v-if="i" class="muted"> + </span><span class="badge role">{{ r.label }}</span></template>
          </template>
        </p>
        <ul class="you-list">
          <li v-for="r in myRoles" :key="r.key"><strong>{{ r.label }}:</strong> {{ r.text }}</li>
          <li v-if="!store.me?.resourceSlug" class="muted">
            Kontot är inte kopplat till en person. {{ store.me?.role === 'Admin' ? 'Koppla det under Admin › Användare' : 'Be admin koppla det' }}, så
            får du Min sida och Min kompetensplan.
          </li>
        </ul>
      </div>
    </section>

    <nav class="tabs" aria-label="Guider">
      <button v-for="g in GUIDES" :key="g.slug" type="button" class="tab" :aria-pressed="guide?.slug === g.slug" @click="go(g.slug)">
        <Icon :name="g.icon" :size="16" /> {{ g.tab }}
        <span class="tab-count" :title="`${countFor(g, store.me)} steg gäller dig`">{{ countFor(g, store.me) }}</span>
      </button>
      <button type="button" class="tab" :aria-pressed="showRoles" @click="go('roller')"><Icon name="key" :size="16" /> Roller</button>
    </nav>

    <template v-if="guide">
      <section class="card">
        <header class="card-head wrap">
          <Icon :name="guide.icon" :size="18" />
          <h2>{{ guide.title }}</h2>
          <span class="spacer" />
          <label class="check small"><input v-model="onlyMine" type="checkbox" /> Visa bara det som gäller mig</label>
        </header>
        <div class="card-body">
          <p class="intro">{{ guide.intro }}</p>
          <ol class="steps">
            <li v-for="(s, i) in steps" :key="s.title" :class="{ other: !s.mine }">
              <span class="nr" aria-hidden="true">{{ i + 1 }}</span>
              <div>
                <div class="step-head">
                  <strong>{{ s.title }}</strong>
                  <span v-for="a in audienceLabels(s)" :key="a.label" class="chip" :title="a.hint">{{ a.label }}</span>
                  <span v-if="!s.mine" class="faint xs">Gäller inte din roll</span>
                </div>
                <p>{{ s.text }}</p>
                <RouterLink v-if="s.link" :to="s.link.to" class="go small">{{ s.link.label }} <Icon name="arrow-right" :size="14" /></RouterLink>
              </div>
            </li>
          </ol>
          <p v-if="!steps.length" class="muted">Inget i den här guiden gäller din roll.</p>
        </div>
      </section>

      <section v-if="guide.who" class="card">
        <header class="card-head"><Icon name="eye" :size="18" /><h2>{{ guide.who.title }}</h2></header>
        <table class="tbl">
          <tbody>
            <tr v-for="row in guide.who.rows" :key="row[0]"><th scope="row">{{ row[0] }}</th><td>{{ row[1] }}</td></tr>
          </tbody>
        </table>
      </section>
    </template>

    <template v-else-if="showRoles">
      <section class="card">
        <header class="card-head"><Icon name="key" :size="18" /><h2>Grundroller</h2><span class="hint">Varje konto har en grundroll.</span></header>
        <table class="tbl">
          <tbody>
            <tr v-for="r in BASE_ROLES" :key="r.key" :class="{ mine: store.me?.role === r.key }">
              <th scope="row">{{ r.label }}<span v-if="store.me?.role === r.key" class="chip mine-chip">Du</span></th>
              <td>{{ r.text }}</td>
            </tr>
          </tbody>
        </table>
      </section>
      <section class="card">
        <header class="card-head"><Icon name="plus" :size="18" /><h2>Tilläggsroller</h2><span class="hint">Läggs ovanpå grundrollen.</span></header>
        <table class="tbl">
          <tbody>
            <tr v-for="r in EXTRA_ROLE_GUIDE" :key="r.key" :class="{ mine: myRoles.some((m) => m.key === r.key) }">
              <th scope="row">{{ r.label }}<span v-if="myRoles.some((m) => m.key === r.key)" class="chip mine-chip">Du</span></th>
              <td>{{ r.text }}</td>
            </tr>
          </tbody>
        </table>
      </section>
      <section class="card">
        <div class="card-body small muted notes">
          <p>
            Admin ger roller under Admin › Användare, och en ändrad roll gäller direkt. Loggar ni in med SSO får ett nytt
            konto rollen från gruppen hos leverantören första gången.
          </p>
          <p>
            Läsning är öppen för alla på intranätet, om inte admin har slagit på Kräv inloggning. Medarbetarsamtal och
            kompetensplaner kräver alltid inloggning.
          </p>
        </div>
      </section>
    </template>
  </div>
</template>

<style scoped>
.narrow {
  max-width: 900px;
}
.card {
  margin-bottom: var(--sp-3);
}
.card-head {
  gap: var(--sp-2);
}
.you {
  display: grid;
  grid-template-columns: 28px 1fr;
  gap: var(--sp-2);
  padding: var(--sp-4);
  background: var(--accent-soft);
  border-color: transparent;
}
.you-icon {
  color: var(--accent);
  margin-top: 2px;
}
.you-title {
  margin: 0 0 var(--sp-2);
}
.you-list {
  margin: 0;
  padding-left: 18px;
  display: grid;
  gap: 4px;
}
.badge.role {
  background: var(--surface);
  color: var(--accent);
}
.tabs {
  display: flex;
  flex-wrap: wrap;
  gap: 2px;
  margin-bottom: var(--sp-3);
  border-bottom: 1px solid var(--border);
}
.tab {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 8px 12px;
  border: 0;
  border-bottom: 2px solid transparent;
  background: none;
  color: var(--text-muted);
  font: inherit;
  font-weight: 500;
  white-space: nowrap;
  cursor: pointer;
}
.tab:hover {
  color: var(--text);
}
.tab[aria-pressed='true'] {
  color: var(--accent);
  border-bottom-color: var(--accent);
}
.tab-count {
  font-size: var(--fs-xs);
  padding: 0 6px;
  border-radius: var(--r-full);
  background: var(--surface-2);
  color: var(--text-muted);
}
.notes p {
  margin: 0 0 var(--sp-2);
}
.check {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  cursor: pointer;
}
.intro {
  margin: 0 0 var(--sp-4);
}
.steps {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  gap: var(--sp-4);
}
.steps li {
  display: grid;
  grid-template-columns: 32px 1fr;
  gap: var(--sp-2);
  transition: opacity 0.2s;
}
.steps li.other {
  opacity: 0.55;
}
.steps li.other .nr {
  background: var(--surface-2);
  color: var(--text-muted);
}
.step-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
}
.steps p {
  margin: 4px 0 0;
  color: var(--text-muted);
}
.nr {
  display: grid;
  place-items: center;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 700;
}
.go {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  margin-top: 6px;
}
.tbl {
  width: 100%;
  border-collapse: collapse;
}
.tbl th,
.tbl td {
  text-align: left;
  vertical-align: top;
  padding: 10px var(--sp-4);
  border-top: 1px solid var(--border);
}
.tbl th {
  width: 220px;
  font-weight: 600;
  white-space: nowrap;
}
.tbl tr.mine {
  background: var(--accent-soft);
}
.mine-chip {
  margin-left: 6px;
}
@media (max-width: 767px) {
  .tbl th {
    width: auto;
    white-space: normal;
  }
}
</style>
