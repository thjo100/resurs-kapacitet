<script setup>
// Förslag på personer på uppdragssidan (v1.37): de som har behoven, i ordningen från utils/match.js. Ledig tid räknas
// i uppdragets period det valda året. Önskemålen syns bara för planerare och admin.
import { computed, ref, watch } from 'vue'
import { api } from '../api.js'
import { MONTHS } from '../utils/calc.js'
import { fmt } from '../utils/format.js'
import { isRelevant, rankPeople } from '../utils/match.js'
import NeedBoxes from './NeedBoxes.vue'
import PersonPhoto from './PersonPhoto.vue'
import ReasonChips from './ReasonChips.vue'

const props = defineProps({
  assignmentId: { type: Number, required: true },
  year: { type: Number, required: true },
  needs: { type: Array, default: () => [] },
})

const data = ref(null)
const failed = ref(false)
async function load() {
  failed.value = false
  if (!props.needs.length) return (data.value = null)
  try {
    data.value = await api.get(`/api/assignments/${props.assignmentId}/matches?year=${props.year}`)
  } catch {
    data.value = null
    failed.value = true
  }
}
watch(() => [props.assignmentId, props.year, props.needs.map((n) => `${n.skillId}${n.required}`).join()], load, { immediate: true })

const SHOW = 3
const all = ref(false)
const ranked = computed(() => rankPeople(data.value?.people ?? [], data.value?.needs ?? []).filter(isRelevant))
const shown = computed(() => (all.value ? ranked.value : ranked.value.slice(0, SHOW)))
const period = computed(() => {
  const d = data.value
  if (!d) return ''
  return d.fromMonth === d.toMonth ? MONTHS[d.fromMonth - 1] : `${MONTHS[d.fromMonth - 1]}–${MONTHS[d.toMonth - 1]}`
})
// Måste som ingen har: ett glapp att ta med i kompetensplanerna.
const nobody = computed(() => {
  const d = data.value
  if (!d) return []
  return d.needs.filter((n) => n.required && !d.people.some((p) => p.skillIds.includes(n.skillId))).map((n) => n.name)
})
const freeClass = (h) => (h <= 0 ? 'over' : h < 40 ? 'near' : 'ok')
</script>

<template>
  <section v-if="needs.length" class="card">
    <header class="card-head">
      <h2>Förslag på personer</h2>
      <span v-if="ranked.length" class="chip">{{ ranked.length }}</span>
    </header>
    <div v-if="failed" class="card-body muted">Kunde inte hämta förslagen.</div>
    <template v-else-if="data">
      <p class="card-body faint xs intro">
        Har kompetenserna och ledig tid {{ period }} {{ data.year }}. Bara kompetenskatalogen, tidigare uppdrag och önskemål räknas, inga nivåer.
      </p>
      <p v-if="!ranked.length" class="card-body muted">Ingen har någon av kompetenserna än.</p>
      <ul v-else class="people">
        <li v-for="p in shown" :key="p.resourceId" class="person">
          <PersonPhoto :id="p.resourceId" :name="p.name" :size="28" />
          <span class="who">
            <span class="row">
              <RouterLink v-if="p.slug" :to="`/person/${p.slug}`" class="name">{{ p.name }}</RouterLink>
              <strong v-else>{{ p.name }}</strong>
              <span v-if="p.type === 'Konsult'" class="chip consult">Konsult</span>
              <span class="faint xs ellipsis">{{ [p.role, p.teamName].filter(Boolean).join(' · ') }}</span>
            </span>
            <ReasonChips :person="p" :needs="data.needs" />
          </span>
          <NeedBoxes :person="p" :needs="data.needs" count />
          <span class="free num" :class="freeClass(p.freeHours)" title="Ledig tid i perioden">{{ fmt(p.freeHours) }} h</span>
        </li>
      </ul>
      <div class="card-body foot">
        <span v-if="nobody.length" class="small warn-text">Ingen har {{ nobody.join(' eller ') }}.</span>
        <span class="spacer" />
        <button v-if="ranked.length > SHOW" class="btn sm ghost" type="button" @click="all = !all">
          {{ all ? 'Visa färre' : `Visa alla ${ranked.length}` }}
        </button>
      </div>
    </template>
  </section>
</template>

<style scoped>
.intro {
  padding-bottom: 0;
}
.people {
  list-style: none;
  margin: 0;
  padding: 0 var(--sp-4);
}
.person {
  display: grid;
  grid-template-columns: auto 1fr auto 64px;
  gap: var(--sp-3);
  align-items: center;
  padding: var(--sp-2) 0;
  border-bottom: 1px solid var(--border);
}
.who {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}
.row {
  display: flex;
  gap: 6px;
  align-items: baseline;
  min-width: 0;
}
.name {
  font-weight: 600;
}
.consult {
  height: 18px;
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.free {
  text-align: right;
  border-radius: 4px;
  padding: 2px 6px;
  font-size: var(--fs-table);
}
.free.ok {
  background: var(--occ-ok-bg);
  color: var(--occ-ok-fg);
}
.free.near {
  background: var(--occ-near-bg);
  color: var(--occ-near-fg);
}
.free.over {
  background: var(--occ-over-bg);
  color: var(--occ-over-fg);
}
.foot {
  display: flex;
  align-items: center;
  gap: var(--sp-2);
}
.warn-text {
  color: var(--warning);
}
</style>
