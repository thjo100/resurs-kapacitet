<script setup>
// Flera vill samma (v1.21): områden där minst tröskeln vill höja sig, med vilka, deras Nu och Mål, vem som vill hålla
// kurs och knappen Skapa kurs. Under listan: hur många som vill mot en annan roll.
import { ref } from 'vue'
import CourseDialog from './CourseDialog.vue'
import Icon from './Icon.vue'
import { priorityInfo } from '../utils/competency.js'

defineProps({
  candidates: { type: Array, required: true },
  otherRoles: { type: Array, default: () => [] },
  threshold: { type: Number, default: 3 },
})
const emit = defineEmits(['changed'])
const course = ref(null) // { nodeId, nodes }

function createCourse(c) {
  course.value = { nodeId: c.nodeId, nodes: [{ id: c.nodeId, label: c.path }] }
}
function saved() {
  course.value = null
  emit('changed')
}
</script>

<template>
  <section class="card">
    <header class="card-head">
      <Icon name="users" :size="16" />
      <h3>Flera vill samma</h3>
      <span class="spacer" />
      <span class="muted small">Minst {{ threshold }} vill höja sig ·
        <RouterLink to="/kompetensmatris?vy=installningar">ändra gränsen</RouterLink></span>
    </header>
    <p v-if="!candidates.length" class="card-body muted">Inga områden där minst {{ threshold }} vill höja sig än.</p>
    <ul v-else class="cands">
      <li v-for="c in candidates" :key="c.nodeId" class="cand">
        <div class="c-head">
          <div>
            <RouterLink :to="`/kompetensmatris?trad=${c.treeId}&omrade=${c.nodeId}`" class="strong">{{ c.title }}</RouterLink>
            <span v-if="priorityInfo(c.priority)" class="badge prio">{{ priorityInfo(c.priority).label }}</span>
            <div class="xs faint">{{ c.path }}</div>
          </div>
          <span class="count"><b>{{ c.people.length }}</b> vill höja sig</span>
          <button type="button" class="btn sm" @click="createCourse(c)"><Icon name="plus" :size="14" /> Skapa kurs</button>
        </div>
        <ul class="people">
          <li v-for="p in c.people" :key="p.resourceId">
            <RouterLink :to="`/person/${p.slug}/kompetensplan`">{{ p.name }}</RouterLink>
            <span class="num muted">{{ p.current }} → {{ p.target }}</span>
          </li>
        </ul>
        <p class="small">
          <template v-if="c.teachers.length">
            Vill hålla kurs:
            <template v-for="(t, i) in c.teachers" :key="t.id"><RouterLink :to="`/person/${t.slug}`">{{ t.name }}</RouterLink>{{ i < c.teachers.length - 1 ? ', ' : '' }}</template>
          </template>
          <span v-else class="muted">Ingen har sagt att de vill hålla kurs i området.</span>
          <span v-if="c.upcomingCourses" class="muted"> · {{ c.upcomingCourses }} {{ c.upcomingCourses === 1 ? 'kommande kurs' : 'kommande kurser' }}</span>
        </p>
      </li>
    </ul>
    <div v-if="otherRoles.length" class="card-body roles">
      <p v-for="o in otherRoles" :key="o.treeId" class="small">
        <b>{{ o.people.length }}</b> vill mot rollen <RouterLink :to="`/kompetensmatris?trad=${o.treeId}`">{{ o.title }}</RouterLink>:
        <template v-for="(p, i) in o.people" :key="p.id"><RouterLink :to="`/person/${p.slug}/kompetensplan`">{{ p.name }}</RouterLink>{{ i < o.people.length - 1 ? ', ' : '' }}</template>
      </p>
    </div>
    <CourseDialog v-if="course" :course="null" :node-id="course.nodeId" :nodes="course.nodes" @close="course = null" @saved="saved" />
  </section>
</template>

<style scoped>
.cands {
  list-style: none;
  margin: 0;
  padding: 0;
}
.cand {
  padding: var(--sp-3) var(--sp-4);
  border-bottom: 1px solid var(--border);
  display: flex;
  flex-direction: column;
  gap: var(--sp-2);
}
.c-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-start;
  gap: var(--sp-3);
}
.c-head > div {
  flex: 1;
  min-width: 180px;
}
.badge.prio {
  margin-left: 6px;
}
.count b {
  font-size: var(--fs-lg);
}
.people {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 6px 16px;
}
.people li {
  display: flex;
  gap: 6px;
}
.roles {
  border-top: 1px solid var(--border);
}
.roles p {
  margin: 0 0 4px;
}
</style>
