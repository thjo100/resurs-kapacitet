<script setup>
// Länkar som rutor (teamsidor och personsidor). Öppnas i ny flik.
import Icon from './Icon.vue'
import { linkHost, linkIcon } from '../utils/links.js'

defineProps({ links: { type: Array, required: true } })
</script>

<template>
  <div class="card-body stack tight">
    <a v-for="l in links" :key="l.id" class="link-tile" :href="l.url" target="_blank" rel="noopener noreferrer">
      <span class="ico-box"><Icon :name="linkIcon(l.url)" :size="16" /></span>
      <span class="lt-text"><strong>{{ l.label }}</strong><span class="muted small">{{ linkHost(l.url) }}</span></span>
    </a>
  </div>
</template>
