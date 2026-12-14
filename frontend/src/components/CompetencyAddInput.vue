<script setup>
// Fältet för ett nytt underområde direkt i trädet. Enter sparar och lämnar fältet öppet för nästa, Esc stänger.
// En inklistrad lista med flera rader blir flera områden, med indrag som nivåer.
import { inject, nextTick, onMounted, ref } from 'vue'

const props = defineProps({ parent: { type: Object, required: true } })
const cm = inject('competency')
const text = ref('')
const input = ref(null)
const busy = ref(false)

onMounted(() => input.value?.focus())

async function save() {
  const t = text.value.trim()
  if (!t || busy.value) return
  busy.value = true
  try {
    if (await cm.addChild(props.parent, t)) text.value = ''
  } finally {
    busy.value = false
    await nextTick()
    input.value?.focus()
  }
}

async function onPaste(e) {
  const pasted = e.clipboardData?.getData('text') ?? ''
  if (!pasted.includes('\n')) return
  e.preventDefault()
  busy.value = true
  try {
    await cm.addOutline(props.parent, pasted)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="add">
    <input
      ref="input"
      v-model="text"
      class="input sm"
      maxlength="200"
      :aria-label="`Nytt underområde i ${parent.title}`"
      placeholder="Nytt område – Enter sparar, Esc stänger"
      :disabled="busy"
      @keydown.enter.prevent="save"
      @keydown.esc.prevent="cm.stopAdding()"
      @paste="onPaste"
    />
    <span class="hint xs faint">Klistra in en lista med indrag för att lägga till många på en gång.</span>
  </div>
</template>

<style scoped>
.add {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 240px;
}
.input.sm {
  height: 30px;
}
</style>
