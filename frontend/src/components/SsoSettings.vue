<script setup>
// Inloggning med SSO (v1.26): inställningarna från servern, bara att läsa. De ändras i compose.yaml och
// hemlighetsfilen på servern (se README). Hemligheten visas aldrig, bara om den är satt.
import { onMounted, ref } from 'vue'
import { api } from '../api.js'
import { ROLES } from '../utils/format.js'
import Icon from './Icon.vue'

const info = ref(null)
const failed = ref(false)

onMounted(async () => {
  try {
    info.value = await api.get('/api/admin/sso')
  } catch {
    failed.value = true
  }
})

const groupRows = (g) => [
  { role: ROLES.Admin, group: g.admin },
  { role: ROLES.Planerare, group: g.planerare },
  { role: ROLES.Teammedlem, group: g.teammedlem },
  { role: ROLES.Lasare, group: g.lasare, empty: 'Alla som kan logga in' },
  { role: 'Utbildningssamordnare', group: g.utbildningssamordnare, empty: 'Ges i appen' },
]
</script>

<template>
  <section v-if="info || failed" class="card">
    <header class="card-head">
      <Icon name="key" :size="16" /><h3>Inloggning med SSO</h3>
      <span class="spacer" />
      <span v-if="info" class="chip" :class="info.enabled ? 'on' : ''">{{ info.enabled ? 'På' : 'Av' }}</span>
    </header>
    <div class="card-body stack">
      <p v-if="failed" class="muted small">Inställningarna kunde inte hämtas.</p>
      <template v-else>
        <p class="muted small">
          Ställs in på servern med <code>Oidc__</code>-variablerna i <code>compose.yaml</code> och hemlighetsfilen
          <code>secrets/Oidc__ClientSecret</code>. Se README, avsnittet Inloggning med SSO.
        </p>
        <dl class="dl">
          <dt>Leverantör</dt>
          <dd class="mono small">{{ info.authority || '–' }}</dd>
          <dt>Client ID</dt>
          <dd class="mono small">{{ info.clientId || '–' }}</dd>
          <dt>Hemlighet</dt>
          <dd>{{ info.secretSet ? 'Satt' : 'Saknas' }}</dd>
          <dt>Omdirigerings-URI</dt>
          <dd class="mono small">{{ info.redirectUri }}</dd>
          <dt>Efter utloggning</dt>
          <dd class="mono small">{{ info.postLogoutRedirectUri }}</dd>
          <dt>Knappen</dt>
          <dd>{{ info.buttonText }}</dd>
          <dt>Logga ut hos leverantören</dt>
          <dd>{{ info.signOutAtProvider ? 'Ja' : 'Nej' }}</dd>
        </dl>
        <div class="table-wrap">
          <table class="table">
            <thead>
              <tr><th>Roll när kontot skapas</th><th>Grupp ({{ info.groupsClaim }})</th></tr>
            </thead>
            <tbody>
              <tr v-for="r in groupRows(info.groups)" :key="r.role">
                <td>{{ r.role }}</td>
                <td>
                  <span v-if="r.group" class="mono">{{ r.group }}</span>
                  <span v-else class="faint">{{ r.empty ?? '–' }}</span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <p class="faint small">
          Gruppen ger rollen bara när kontot skapas vid första SSO-inloggningen. Sedan ändras rollen under Användare.
          Den som har ett konto med samma e-post som hos leverantören kopplas till det kontot.
        </p>
      </template>
    </div>
  </section>
</template>

<style scoped>
.card-head {
  display: flex;
  align-items: center;
  gap: 8px;
}
.chip.on {
  background: var(--accent-soft);
  color: var(--accent);
}
</style>
