<script setup>
// Generisk admin-tabell med sök, skapa, redigera (panel från höger) och ta bort.
import { computed, reactive, ref } from 'vue'
import { api } from '../api.js'
import { toast, toastError } from '../store.js'
import { baseCodeError, baseCodeForm } from '../utils/timecode.js'
import { cleanPeriods, validatePeriods } from '../utils/employment.js'
import { confirmDialog } from './dialogs.js'
import Modal from './Modal.vue'
import Icon from './Icon.vue'
import ContactInput from './ContactInput.vue'
import EmploymentEditor from './EmploymentEditor.vue'
import TagsInput from './TagsInput.vue'

const props = defineProps({
  title: { type: String, required: true },
  singular: { type: String, required: true },
  items: { type: Array, required: true },
  columns: { type: Array, required: true },
  fields: { type: Array, default: () => [] },
  endpoint: { type: String, required: true },
  editable: { type: Boolean, default: true },
  newDefaults: { type: Object, default: () => ({}) },
  deleteMessage: { type: Function, default: null },
  customEdit: { type: Function, default: null },
  description: { type: String, default: '' },
  // Sökningen när listan öppnas, t.ex. från en länk (?q=).
  query: { type: String, default: '' },
})
const emit = defineEmits(['changed'])

const q = ref(props.query)
const filtered = computed(() => {
  const t = q.value.trim().toLowerCase()
  if (!t) return props.items
  return props.items.filter((it) => props.columns.some((c) => String(c.format ? c.format(it) : it[c.key] ?? '').toLowerCase().includes(t)))
})

const form = reactive({ open: false, item: null, data: {}, busy: false })
function openForm(item = null) {
  if (props.customEdit) return props.customEdit(item)
  const data = {}
  for (const f of props.fields) data[f.key] = item ? (item[f.key] ?? f.empty ?? null) : (props.newDefaults[f.key] ?? f.default ?? (f.type === 'checkbox' ? false : f.empty ?? null))
  // En tidkod (type: 'timecode', v1.12) redigeras som ProjKod, VHTKod, SpecKod och beskrivning.
  for (const f of props.fields) if (f.type === 'timecode') data[f.key] = baseCodeForm(item?.[f.key])
  // Sysselsättningsperioder (type: 'employment', v1.15) redigeras som en lista.
  // Fält som sparas som flera värden (t.ex. ansvarigt team eller resurs, v1.36) läses med toForm.
  for (const f of props.fields) if (f.toForm) data[f.key] = f.toForm(item)
  for (const f of props.fields)
    if (f.type === 'employment') data[f.key] = (item?.[f.key] ?? []).map((p) => ({ startDate: p.startDate, endDate: p.endDate, percent: p.percent, note: p.note }))
  Object.assign(form, { open: true, item, data, busy: false })
}
const codeErrors = computed(() =>
  Object.fromEntries(props.fields.filter((f) => f.type === 'timecode').map((f) => [f.key, baseCodeError(form.data[f.key])])),
)
const visibleFields = computed(() => props.fields.filter((f) => !f.show || f.show(form.item, form.data)))

async function save() {
  const codeError = Object.values(codeErrors.value).find(Boolean)
  if (codeError) return toastError(new Error(codeError))
  const periodError = props.fields.filter((f) => f.type === 'employment').map((f) => validatePeriods(form.data[f.key])).find(Boolean)
  if (periodError) return toastError(new Error(periodError))
  form.busy = true
  try {
    const body = { ...form.data }
    for (const f of props.fields) {
      if (f.type === 'number') body[f.key] = body[f.key] === '' || body[f.key] === null ? null : Number(body[f.key])
      if (f.type === 'date' && !body[f.key]) body[f.key] = null
      if (f.type === 'employment') body[f.key] = cleanPeriods(body[f.key])
      if (f.toBody) {
        const value = body[f.key]
        delete body[f.key]
        Object.assign(body, f.toBody(value))
      }
    }
    const res = form.item ? await api.put(`${props.endpoint}/${form.item.id}`, body) : await api.post(props.endpoint, body)
    // Servern kan berätta mer, t.ex. att ett nytt namn också ändrades där kontaktpersonen används.
    toast(res?.message ?? `${props.singular} ${form.item ? 'sparad' : 'skapad'}.`, { type: 'success' })
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  } finally {
    form.busy = false
  }
}

async function remove(item) {
  const ok = await confirmDialog({
    title: `Ta bort ${props.singular.toLowerCase()}?`,
    message: props.deleteMessage ? props.deleteMessage(item) : `${item.name ?? item.displayName} tas bort.`,
    confirmLabel: 'Ta bort',
    danger: true,
  })
  if (!ok) return
  try {
    await api.del(`${props.endpoint}/${item.id}`)
    toast(`${props.singular} borttagen.`)
    form.open = false
    emit('changed')
  } catch (e) {
    toastError(e)
  }
}
</script>

<template>
  <section class="card crud">
    <header class="card-head">
      <div>
        <h3>{{ title }} <span class="chip">{{ items.length }}</span></h3>
        <p v-if="description" class="muted small">{{ description }}</p>
      </div>
      <span class="spacer" />
      <div class="search">
        <Icon name="search" :size="14" />
        <input v-model="q" class="input" type="search" :placeholder="`Sök…`" :aria-label="`Sök ${title.toLowerCase()}`" />
      </div>
      <button v-if="editable" class="btn primary sm" @click="openForm()"><Icon name="plus" :size="14" /> Ny</button>
    </header>
    <div class="table-wrap">
      <table class="table">
        <thead>
          <tr>
            <th v-for="c in columns" :key="c.key" :class="c.class">{{ c.label }}</th>
            <th v-if="editable" class="actions"><span class="sr-only">Åtgärder</span></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="it in filtered" :key="it.id" :class="{ inactive: it.isActive === false }" @dblclick="editable && openForm(it)">
            <td v-for="c in columns" :key="c.key" :class="c.class">
              <slot :name="`cell-${c.key}`" :item="it">{{ c.format ? c.format(it) : it[c.key] }}</slot>
            </td>
            <td v-if="editable" class="actions">
              <button class="btn ghost icon sm" :aria-label="`Redigera ${it.name ?? it.displayName}`" @click="openForm(it)"><Icon name="edit" :size="15" /></button>
              <button class="btn ghost icon sm danger" :aria-label="`Ta bort ${it.name ?? it.displayName}`" @click="remove(it)"><Icon name="trash" :size="15" /></button>
            </td>
          </tr>
          <tr v-if="!filtered.length">
            <td :colspan="columns.length + 1" class="muted" style="text-align: center; padding: 24px">
              {{ items.length ? 'Inga träffar.' : `Inga ${title.toLowerCase()} ännu.` }}
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <Modal v-if="form.open" variant="drawer" width="480px" :title="form.item ? `Redigera ${singular.toLowerCase()}` : `Ny ${singular.toLowerCase()}`" :subtitle="form.item?.name ?? form.item?.displayName ?? ''" @close="form.open = false">
      <form id="crud-form" class="stack" @submit.prevent="save">
        <template v-for="f in visibleFields" :key="f.key">
          <label v-if="f.type === 'checkbox'" class="checkbox"><input v-model="form.data[f.key]" type="checkbox" /> {{ f.label }}</label>
          <!-- Tidkod: ProjKod, VHTKod och SpecKod (siffror och A–Z, sparas med versaler) och en valfri anteckning. -->
          <fieldset v-else-if="f.type === 'timecode'" class="field tc-field" :class="{ bad: codeErrors[f.key] }">
            <legend>{{ f.label }}</legend>
            <div class="tc-parts">
              <label class="tc-part">
                <span class="faint xs">ProjKod</span>
                <input v-model="form.data[f.key].projKod" class="input code" autocapitalize="characters" spellcheck="false" maxlength="12" placeholder="71420" />
              </label>
              <label class="tc-part">
                <span class="faint xs">VHTKod</span>
                <input v-model="form.data[f.key].vhtKod" class="input code" autocapitalize="characters" spellcheck="false" maxlength="12" placeholder="3120" />
              </label>
              <label class="tc-part">
                <span class="faint xs">SpecKod, valfri</span>
                <input v-model="form.data[f.key].specKod" class="input code" autocapitalize="characters" spellcheck="false" maxlength="12" placeholder="–" />
              </label>
            </div>
            <label class="tc-part">
              <span class="faint xs">Anteckning om tidkoden, valfri</span>
              <textarea v-model="form.data[f.key].description" class="input" rows="2" maxlength="500" />
            </label>
            <small v-if="codeErrors[f.key]" class="tc-error" role="alert">{{ codeErrors[f.key] }}</small>
            <small v-else-if="f.hint" class="faint">{{ f.hint }}</small>
          </fieldset>
          <fieldset v-else-if="f.type === 'employment'" class="field emp-field">
            <legend>{{ f.label }}</legend>
            <EmploymentEditor v-model="form.data[f.key]" v-bind="f.props ? f.props(form.item, form.data) : {}" />
          </fieldset>
          <!-- Flera värden som etiketter, t.ex. en kontaktpersons roller (v1.37.3). -->
          <fieldset v-else-if="f.type === 'tags'" class="field tags-field">
            <legend>{{ f.label }}</legend>
            <TagsInput v-model="form.data[f.key]" :suggestions="f.suggestions ? f.suggestions() : []" :placeholder="f.placeholder" :aria-label="f.label" />
            <small v-if="f.hint" class="faint">{{ f.hint }}</small>
          </fieldset>
          <label v-else class="field">
            <span>{{ f.label }}{{ f.required ? ' *' : '' }}</span>
            <select v-if="f.type === 'select'" v-model="form.data[f.key]" class="input">
              <option v-if="f.nullable" :value="null">{{ f.nullLabel ?? '– Inget –' }}</option>
              <template v-for="o in typeof f.options === 'function' ? f.options(form.item, form.data) : f.options" :key="o.value ?? o.group">
                <!-- En grupp i listan, t.ex. Team och Resurser (v1.36). -->
                <optgroup v-if="o.group" :label="o.group">
                  <option v-for="x in o.options" :key="x.value" :value="x.value">{{ x.label }}</option>
                </optgroup>
                <option v-else :value="o.value">{{ o.label }}</option>
              </template>
            </select>
            <!-- Namn som kan vara en kontaktperson (v1.14): förslag ur kontaktregistret och ersättaren under fältet. -->
            <ContactInput v-else-if="f.type === 'contact'" v-model="form.data[f.key]" :maxlength="f.maxlength ?? 120" :extra="f.extra ? f.extra() : []" />
            <textarea v-else-if="f.type === 'textarea'" v-model="form.data[f.key]" class="input" rows="3" :maxlength="f.maxlength" />
            <span v-else-if="f.type === 'color'" class="color-row">
              <input v-model="form.data[f.key]" type="color" class="color" />
              <input v-model="form.data[f.key]" class="input" maxlength="16" />
            </span>
            <input
              v-else
              v-model="form.data[f.key]"
              class="input"
              :class="{ num: f.type === 'number' }"
              :type="f.type || 'text'"
              :required="f.required"
              :placeholder="f.placeholder"
              :min="f.min"
              :max="f.max"
              :maxlength="f.maxlength"
              :autocomplete="f.type === 'password' ? 'new-password' : 'off'"
            />
            <small v-if="f.hint" class="faint">{{ f.hint }}</small>
          </label>
        </template>
      </form>
      <template #footer>
        <button v-if="form.item" class="btn danger" type="button" @click="remove(form.item)">Ta bort</button>
        <span class="spacer" />
        <button class="btn" type="button" @click="form.open = false">Avbryt</button>
        <button class="btn primary" type="submit" form="crud-form" :disabled="form.busy">Spara</button>
      </template>
    </Modal>
  </section>
</template>

<style scoped>
.crud h3 {
  display: flex;
  align-items: center;
  gap: 8px;
}
.search {
  position: relative;
  display: flex;
  align-items: center;
  width: 200px;
}
.search > .icon {
  position: absolute;
  left: 10px;
  color: var(--text-faint);
  pointer-events: none;
}
.search .input {
  padding-left: 30px;
  height: 30px;
}
/* Tidkod i formuläret (v1.12): tre fält på en rad, beskrivningen under. Sysselsättningsperioder (v1.15) likadant. */
.tc-field,
.emp-field,
.tags-field {
  border: 0;
  padding: 0;
  margin: 0;
  min-width: 0;
}
.tc-field legend,
.emp-field legend,
.tags-field legend {
  padding: 0;
  margin-bottom: 6px;
  font-size: var(--fs-sm);
  font-weight: 600;
  color: var(--text-muted);
}
.tc-parts {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 8px;
}
.tc-part {
  display: flex;
  flex-direction: column;
  gap: 2px;
  font-weight: 400;
}
.tc-field > .tc-part {
  margin-top: 8px;
}
.tc-field.bad .input.code {
  border-color: var(--danger);
}
.tc-error {
  color: var(--danger);
}
/* Tidkodens delar visas med fast bredd, ProjKod med versaler. */
.input.code {
  font-family: var(--mono);
  text-transform: uppercase;
}
tr.inactive td {
  color: var(--text-faint);
}
.color-row {
  display: flex;
  gap: 8px;
  align-items: center;
}
.color {
  width: 44px;
  height: 34px;
  padding: 2px;
  border: 1px solid var(--border);
  border-radius: var(--r-md);
  background: var(--surface);
}
.table-wrap {
  max-height: calc(100dvh - 260px);
}
@media (max-width: 767px) {
  .search {
    width: 100%;
    order: 5;
  }
  .card-head {
    flex-wrap: wrap;
  }
}
</style>
