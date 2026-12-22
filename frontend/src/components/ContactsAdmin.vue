<script setup>
// Admin › Kontaktpersoner (v1.14): kontaktregistret med ersättare. Kryssrutan "Har ersättare" visar en lista där
// ersättaren väljs bland de andra kontaktpersonerna. Under listan: namn som används i systemet men saknas i registret.
import { computed, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { api } from '../api.js'
import { store, loadPlanning, toast, toastError } from '../store.js'
import { allRoles, contactKey, missingContacts } from '../utils/contacts.js'
import CrudSection from './CrudSection.vue'
import ContactName from './ContactName.vue'
import Icon from './Icon.vue'

const route = useRoute()
const contacts = computed(() => store.planning?.contacts ?? [])
const byId = computed(() => new Map(contacts.value.map((c) => [c.id, c])))
const usage = ref([])
const usageBy = computed(() => new Map(usage.value.map((u) => [contactKey(u.name), u.uses])))
const usesOf = (c) => usageBy.value.get(contactKey(c.name)) ?? []
const missing = computed(() => missingContacts(usage.value))
const personNames = computed(() => new Set((store.planning?.resources ?? []).map((r) => contactKey(r.name))))

async function loadUsage() {
  try {
    usage.value = await api.get('/api/contacts/usage')
  } catch (e) {
    toastError(e)
  }
}
watch(() => store.planning?.lastChangeId, loadUsage, { immediate: true })
// Användningen läses om när planeringen laddas om med nya ändringar (se watch ovan).
const refresh = () => loadPlanning(store.planningYear ?? store.year, { silent: true })

const subName = (c) => byId.value.get(c.substituteId)?.name ?? ''
const places = (n) => (n === 1 ? '1 ställe' : `${n} ställen`)

const columns = [
  { key: 'name', label: 'Namn', format: (c) => [c.name, subName(c)].join(' ') },
  { key: 'role', label: 'Roller', format: (c) => c.role ?? '–' },
  { key: 'organization', label: 'Organisation', format: (c) => c.organization ?? '–' },
  { key: 'email', label: 'E-post', format: (c) => c.email ?? '' },
  { key: 'phone', label: 'Telefon', format: (c) => c.phone ?? '' },
  { key: 'substitute', label: 'Ersättare', format: (c) => subName(c) },
  { key: 'uses', label: 'Används', format: (c) => usesOf(c).map((u) => `${u.kind} ${u.label}`).join(' ') },
]

// Ersättaren väljs bland de andra kontaktpersonerna. Har de själva en ersättare står det i listan.
const substituteOptions = (item) =>
  contacts.value
    .filter((c) => c.id !== item?.id)
    .map((c) => ({ value: c.id, label: c.substituteId ? `${c.name} (har själv ersättaren ${subName(c)})` : c.name }))

const fields = [
  { key: 'name', label: 'Namn', required: true, maxlength: 120, hint: 'Byter du namn ändras det också överallt där kontaktpersonen används.' },
  // Flera roller (v1.37.3, förslag #17): t.ex. Systemutvecklare i ett uppdrag och Mjukvaruarkitekt i ett annat.
  {
    key: 'roles',
    label: 'Roller / titlar',
    type: 'tags',
    empty: [],
    toForm: (item) => [...(item?.roles ?? [])],
    suggestions: () => allRoles(contacts.value),
    placeholder: 'T.ex. Förvaltningsledare, tryck Enter',
    hint: 'En person kan ha flera roller. Vilken roll som gäller på en applikation väljer du på applikationen.',
  },
  { key: 'organization', label: 'Organisation / enhet', placeholder: 'T.ex. Ekonomi', maxlength: 120 },
  { key: 'email', label: 'E-post', type: 'email', maxlength: 200 },
  { key: 'phone', label: 'Telefon', type: 'tel', maxlength: 40 },
  { key: 'hasSubstitute', label: 'Har ersättare', type: 'checkbox' },
  {
    key: 'substituteId',
    label: 'Ersättare',
    type: 'select',
    options: substituteOptions,
    nullable: true,
    nullLabel: '– Välj ersättare –',
    show: (_, data) => data.hasSubstitute,
    hint: 'Ersättaren visas med ersättningsikonen överallt där kontaktpersonen står.',
  },
]

function deleteMessage(c) {
  const n = usesOf(c).length
  const replaced = contacts.value.filter((x) => x.substituteId === c.id).map((x) => x.name)
  return [
    `${c.name} tas bort ur kontaktpersonerna.`,
    n ? `Namnet står kvar på ${places(n)} där det används, men utan ersättare.` : '',
    replaced.length ? `${replaced.join(', ')} har ${c.name} som ersättare och får då ingen ersättare.` : '',
  ]
    .filter(Boolean)
    .join(' ')
}

const busy = ref(false)
async function addMissing(names) {
  busy.value = true
  try {
    const r = await api.post('/api/contacts/bulk', { names })
    toast(r.added === 1 ? `${r.names[0]} lades till bland kontaktpersonerna.` : `${r.added} kontaktpersoner lades till.`, { type: 'success' })
    await refresh()
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="stack">
    <CrudSection
      title="Kontaktpersoner"
      singular="Kontaktperson"
      endpoint="/api/contacts"
      :items="contacts"
      :columns="columns"
      :fields="fields"
      :delete-message="deleteMessage"
      :query="String(route.query.q ?? '')"
      description="Kontaktpersonerna föreslås som teamledare, objektägare, beställare, ansvarig och kontaktperson på applikationerna. Har någon en ersättare visas ersättaren överallt där personen står."
      @changed="refresh"
    >
      <template #cell-name="{ item }"><ContactName :name="item.name" compact /></template>
      <template #cell-role="{ item }">
        <span v-if="item.roles?.length" class="roles">
          <span v-for="r in item.roles" :key="r" class="chip">{{ r }}</span>
        </span>
        <span v-else class="faint">–</span>
      </template>
      <template #cell-email="{ item }">
        <a v-if="item.email" :href="`mailto:${item.email}`">{{ item.email }}</a>
        <span v-else class="faint">–</span>
      </template>
      <template #cell-phone="{ item }">
        <a v-if="item.phone" :href="`tel:${item.phone.replace(/[^+0-9]/g, '')}`" class="nowrap">{{ item.phone }}</a>
        <span v-else class="faint">–</span>
      </template>
      <template #cell-substitute="{ item }">
        <span v-if="item.substituteId" class="sub"><Icon name="swap" :size="13" /> <ContactName :name="subName(item)" compact /></span>
        <span v-else class="faint">–</span>
      </template>
      <template #cell-uses="{ item }">
        <details v-if="usesOf(item).length" class="uses">
          <summary>{{ places(usesOf(item).length) }}</summary>
          <ul>
            <li v-for="(u, i) in usesOf(item)" :key="i">
              <span class="muted">{{ u.kind }}</span> <RouterLink :to="u.href">{{ u.label }}</RouterLink>
            </li>
          </ul>
        </details>
        <span v-else class="faint">–</span>
      </template>
    </CrudSection>

    <section v-if="missing.length" class="card">
      <header class="card-head">
        <div>
          <h3>Används men saknas bland kontaktpersonerna <span class="chip">{{ missing.length }}</span></h3>
          <p class="muted small">Namnen står som teamledare, objektägare, beställare, ansvarig eller kontaktperson. Lägg till dem för att kunna ange e-post, telefon och ersättare.</p>
        </div>
        <span class="spacer" />
        <button class="btn sm" :disabled="busy" @click="addMissing(missing.map((m) => m.name))"><Icon name="plus" :size="14" /> Lägg till alla</button>
      </header>
      <div class="table-wrap">
        <table class="table">
          <thead>
            <tr>
              <th>Namn</th>
              <th>Används</th>
              <th class="actions"><span class="sr-only">Åtgärder</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="m in missing" :key="m.name">
              <td>
                {{ m.name }}
                <span v-if="personNames.has(contactKey(m.name))" class="chip" title="Finns också bland resurserna">Person</span>
              </td>
              <td>
                <details class="uses">
                  <summary>{{ places(m.uses.length) }}</summary>
                  <ul>
                    <li v-for="(u, i) in m.uses" :key="i">
                      <span class="muted">{{ u.kind }}</span> <RouterLink :to="u.href">{{ u.label }}</RouterLink>
                    </li>
                  </ul>
                </details>
              </td>
              <td class="actions">
                <button class="btn ghost sm" :disabled="busy" :aria-label="`Lägg till ${m.name} bland kontaktpersonerna`" @click="addMissing([m.name])">
                  <Icon name="plus" :size="14" /> Lägg till
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>

<style scoped>
.roles {
  display: inline-flex;
  flex-wrap: wrap;
  gap: 4px;
}
.sub {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  color: var(--subst-fg);
}
.sub :deep(.contact-name) {
  color: var(--text);
}
.uses summary {
  cursor: pointer;
  color: var(--accent);
  white-space: nowrap;
}
.uses ul {
  margin: 4px 0 0;
  padding-left: 16px;
  font-size: var(--fs-sm);
}
.nowrap {
  white-space: nowrap;
}
.actions {
  text-align: right;
  white-space: nowrap;
}
</style>
