<script setup>
// Panelen för ett område: beskrivning, länkar, prioritet med förväntad nivå, nyckelkompetens, kopplade kompetenser,
// fokusområde med områdesansvariga, underområden och kommande kurser.
import { computed, inject } from 'vue'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import { sanitizeHtml } from '../utils/richtext.js'
import { activeCourses, ancestors, expectedLevel, priorityLabel, subtree } from '../utils/competency.js'

const props = defineProps({ node: { type: Object, required: true } })
const emit = defineEmits(['close'])
const cm = inject('competency')

const crumbs = computed(() => ancestors(cm.index.value, props.node.id))
const kids = computed(() => cm.index.value.kidsOf(props.node.id))
const description = computed(() => sanitizeHtml(props.node.descriptionHtml || ''))
const skills = computed(() => (props.node.skillIds ?? []).map((id) => cm.skills.value.get(id)).filter(Boolean))
const focus = computed(() => (props.node.focusAreaId ? cm.focusAreas.value.get(props.node.focusAreaId) : null))
// Nivåer i planerna (v1.21): bara när linsen Nivåer är vald och området är en nyckelkompetens.
const level = computed(() => (cm.lens.value === 'nivaer' ? cm.levelsBy.value.get(props.node.id) : null))
const coverage = computed(() => (props.node.skillIds?.length ? (cm.coverage.value.get(props.node.id) ?? 0) : null))
const ownCourses = computed(() => activeCourses(cm.courses.value, [props.node.id], cm.now.value))
const subCourses = computed(() =>
  activeCourses(
    cm.courses.value,
    subtree(cm.index.value, props.node.id).map((n) => n.id),
    cm.now.value,
  ),
)
</script>

<template>
  <Modal variant="drawer" :title="node.title" :subtitle="crumbs.map((c) => c.title).join(' › ')" width="460px" @close="emit('close')">
    <template #head-extra>
      <button v-if="cm.canEdit.value" type="button" class="btn sm" @click="cm.edit(node)"><Icon name="edit" :size="14" /> Redigera</button>
    </template>
    <div class="stack panel">
      <dl class="facts">
        <div>
          <dt>Prioritet</dt>
          <dd>
            {{ priorityLabel(node.priority) }}
            <span v-if="expectedLevel(node.priority)" class="muted"> · förväntad nivå {{ expectedLevel(node.priority) }}</span>
          </dd>
        </div>
        <div v-if="node.isKeyCompetency">
          <dt>Nyckelkompetens</dt>
          <dd><Icon name="key" :size="13" /> {{ node.competencyType }}</dd>
        </div>
      </dl>

      <!-- eslint-disable-next-line vue/no-v-html -- saneras både på servern och här -->
      <div v-if="description" class="rich" v-html="description" />

      <section v-if="node.links?.length">
        <h3>Länkar</h3>
        <ul class="plain">
          <li v-for="l in node.links" :key="l.url">
            <a :href="l.url" target="_blank" rel="noopener noreferrer"><Icon name="external" :size="13" /> {{ l.title }}</a>
          </li>
        </ul>
      </section>

      <section v-if="skills.length">
        <h3>Kopplade kompetenser</h3>
        <p v-if="coverage != null" class="xs muted">{{ coverage }} {{ coverage === 1 ? 'person har' : 'personer har' }} någon av dem.</p>
        <ul class="plain chips">
          <li v-for="s in skills" :key="s.id">
            <RouterLink class="chip" :to="{ path: '/utvecklare', query: { kompetens: s.name } }" :title="`Visa de ${s.people} som har angett ${s.name}`">
              {{ s.name }} <span class="count">{{ s.people }}</span>
            </RouterLink>
          </li>
        </ul>
      </section>

      <section v-if="level">
        <h3>Nivåer i planerna</h3>
        <p class="small">{{ cm.levelsText(level) }}</p>
        <ul v-if="level.people?.length" class="plain small">
          <li v-for="p in level.people" :key="p.resourceId">
            <RouterLink :to="`/person/${p.slug}`">{{ p.name }}</RouterLink>
            <span class="muted"> · {{ p.current ?? '–' }}<template v-if="p.target != null && p.target !== p.current"> → {{ p.target }}</template></span>
          </li>
        </ul>
        <p v-else-if="level.counts" class="xs muted">Planerare ser bara siffrorna, inte vem.</p>
      </section>

      <section v-if="focus">
        <h3>Fokusområde</h3>
        <p>
          <RouterLink :to="{ path: '/utvecklare', query: { fokus: focus.slug } }">{{ focus.name }}</RouterLink>
          <template v-if="focus.responsible.length">
            · Områdesansvarig:
            <template v-for="(p, i) in focus.responsible" :key="p.id">
              <RouterLink :to="`/person/${p.slug}`">{{ p.name }}</RouterLink>{{ i < focus.responsible.length - 1 ? ', ' : '' }}
            </template>
          </template>
        </p>
      </section>

      <section>
        <div class="row">
          <h3>Kommande kurser</h3>
          <span class="spacer" />
          <button v-if="cm.canEdit.value" type="button" class="btn sm" @click="cm.editCourse(null, node.id)">
            <Icon name="plus" :size="14" /> Ny kurs
          </button>
        </div>
        <p v-if="!ownCourses.length && !subCourses.length" class="small muted">Inga kurser planerade.</p>
        <ul class="plain">
          <li v-for="c in [...ownCourses, ...subCourses]" :key="c.id">
            <button type="button" class="link-btn" @click="cm.showCourses([c])">{{ c.title }}</button>
            <span class="small muted"> · {{ cm.when(c) }}</span>
            <span v-if="c.nodeId !== node.id" class="xs faint"> · {{ cm.index.value.byId.get(c.nodeId)?.title }}</span>
          </li>
        </ul>
      </section>

      <section v-if="kids.length">
        <h3>Underområden</h3>
        <ul class="plain chips">
          <li v-for="k in kids" :key="k.id">
            <button type="button" class="chip" @click="cm.select(k.id)">
              {{ k.title }}<span v-if="k.priority" class="count">{{ priorityLabel(k.priority) }}</span>
            </button>
          </li>
        </ul>
      </section>
    </div>
  </Modal>
</template>

<style scoped>
.panel h3 {
  font-size: var(--fs-sm);
  text-transform: uppercase;
  letter-spacing: 0.04em;
  color: var(--text-muted);
  margin: 0 0 var(--sp-2);
}
.facts {
  display: flex;
  flex-wrap: wrap;
  gap: var(--sp-4);
  margin: 0;
}
.facts dt {
  font-size: var(--fs-xs);
  color: var(--text-muted);
}
.facts dd {
  margin: 0;
  font-weight: 600;
  display: flex;
  align-items: center;
  gap: 4px;
}
.plain {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: var(--sp-1);
}
.plain.chips {
  flex-direction: row;
  flex-wrap: wrap;
}
.plain a {
  display: inline-flex;
  align-items: center;
  gap: 4px;
}
.chip {
  cursor: pointer;
  text-decoration: none;
  font: inherit;
}
.count {
  margin-left: 6px;
  font-size: var(--fs-xs);
  color: var(--text-muted);
}
</style>
