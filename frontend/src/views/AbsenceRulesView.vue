<script setup>
// Mina godkännanderegler (v1.44): funktionschefen bestämmer per frånvarotyp vad som godkänns automatiskt och vad som
// kräver chefens godkännande, för personerna där kontot är chef. Teamledarens steg följer alltid grundregeln.
// Samma regler i backend: Absences.ManagerNeeds.
import { computed, ref } from 'vue'
import { api } from '../api.js'
import { hasRole, toast, toastError } from '../store.js'
import { RULE_MODES, ruleError, ruleExample } from '../utils/absenceRules.js'

const data = ref(null)
const error = ref(null)
const busy = ref(false)
const rules = ref([])
const isManager = computed(() => hasRole('Funktionschef'))

async function load() {
  try {
    data.value = await api.get('/api/absences/rules')
    rules.value = data.value.rules.map((r) => ({ ...r, amount: r.mode === 'Grans' ? r.amount : 0 }))
  } catch (e) {
    error.value = e
  }
}
if (isManager.value) load()

const invalid = computed(() => rules.value.some((r) => ruleError(r)))

async function save() {
  if (invalid.value) return toast('Rätta det som är markerat först.', { type: 'error' })
  busy.value = true
  try {
    await api.put('/api/absences/rules', rules.value.map((r) => ({ ...r, amount: Number(r.amount) || 0 })))
    toast('Reglerna är sparade.', { type: 'success' })
    await load()
  } catch (e) {
    toastError(e)
  } finally {
    busy.value = false
  }
}
function reset() {
  for (const r of rules.value) r.mode = 'Grundregel'
}
</script>

<template>
  <div class="page">
    <header class="page-head">
      <div>
        <h1>Mina godkännanderegler</h1>
        <p v-if="data" class="sub">
          Gäller frånvaro för dina {{ data.employees }} medarbetare. Teamledarens godkännande styrs av grundregeln
          ({{ data.approvalDays }} arbetsdagar).
        </p>
      </div>
      <span class="spacer" />
      <RouterLink to="/franvaro" class="btn ghost">Till Frånvaro</RouterLink>
    </header>

    <div v-if="!isManager" class="card empty"><p>Sidan är för funktionschefer.</p></div>
    <div v-else-if="error" class="card empty"><p>{{ error.message }}</p></div>
    <section v-else-if="data" class="card">
      <div class="table-wrap">
        <table class="table rules">
          <thead>
            <tr><th>Frånvarotyp</th><th>Godkänns automatiskt</th><th>Längre än så</th><th>Exempel</th></tr>
          </thead>
          <tbody>
            <tr v-for="r in rules" :key="r.kind">
              <th scope="row">{{ r.kind }}</th>
              <td>
                <div class="row wrap">
                  <select v-model="r.mode" class="input sm" :aria-label="`Regel för ${r.kind}`">
                    <option v-for="m in RULE_MODES" :key="m.value" :value="m.value">
                      {{ m.value === 'Grundregel' ? `${m.label} (${data.approvalDays} dagar)` : m.label }}
                    </option>
                  </select>
                  <template v-if="r.mode === 'Grans'">
                    <input v-model.number="r.amount" class="input sm num" type="number" min="0" :step="r.unit === 'Dagar' ? 0.5 : 1"
                      :aria-label="`Gräns för ${r.kind}`" :aria-invalid="!!ruleError(r)" />
                    <select v-model="r.unit" class="input sm" :aria-label="`Enhet för ${r.kind}`">
                      <option value="Dagar">dagar</option>
                      <option value="Timmar">timmar</option>
                    </select>
                  </template>
                </div>
                <small v-if="ruleError(r)" class="danger-text">{{ ruleError(r) }}</small>
              </td>
              <td>
                <span v-if="r.mode === 'Automatiskt'" class="badge abs-ok">Bara notis</span>
                <span v-else class="badge abs-wait">Kräver mitt godkännande</span>
              </td>
              <td class="muted small">{{ ruleExample(r, data.approvalDays) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <p class="notice small">
        Timmar räknas om med personens arbetsdag: 8 h på heltid, 6,4 h på 80 %. Frånvaro läggs in i hela och halva dagar.
        Reglerna gäller frånvaro som läggs in eller ändras efter att du har sparat.
      </p>
      <div class="row">
        <span class="spacer" />
        <button class="btn" :disabled="busy" @click="reset">Återställ till grundregeln</button>
        <button class="btn primary" :disabled="busy || invalid" @click="save">Spara</button>
      </div>
    </section>
  </div>
</template>

<style scoped>
.rules th[scope='row'] {
  font-weight: 600;
  white-space: nowrap;
}
.rules select {
  width: auto;
}
.num {
  width: 5.5rem;
  text-align: right;
}
.card {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
</style>
