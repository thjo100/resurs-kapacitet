<script setup>
// Ta upp i ledningsgruppen (v1.45): knappen på uppdrag, team, personer och applikationer. Syns bara för medlemmarna.
import { ref } from 'vue'
import { store } from '../store.js'
import LeadershipItemDialog from './LeadershipItemDialog.vue'
import Icon from './Icon.vue'

const props = defineProps({
  type: { type: String, required: true }, // Uppdrag, Team, Person eller Applikation
  id: { type: Number, required: true },
  label: { type: String, default: '' },
  sm: { type: Boolean, default: false },
})
const open = ref(false)
</script>

<template>
  <template v-if="store.leadership?.isMember">
    <button type="button" class="btn" :class="{ sm }" title="Ta upp på ledningsgruppens nästa möte" @click="open = true">
      <Icon name="list" :size="14" /> Ta upp i ledningsgruppen
    </button>
    <LeadershipItemDialog v-if="open" :preset="{ link: { type: props.type, id: props.id, label: props.label } }" @close="open = false" />
  </template>
</template>
