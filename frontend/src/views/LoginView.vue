<script setup>
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { login, toast, store, loadAuthConfig } from '../store.js'
import Expander from '../components/Expander.vue'
import Icon from '../components/Icon.vue'

const route = useRoute()
const router = useRouter()
const userName = ref('')
const password = ref('')
const error = ref('')
const busy = ref(false)
const config = ref(null)
// Med SSO är lösenordsinloggningen ihopfälld (den behövs mest för admin som reservväg).
const showPassword = ref(false)

// Felen som SSO-inloggningen skickar tillbaka i ?sso=.
const ssoErrors = {
  'ingen-behorighet':
    'Du har inte behörighet till Resurs & Kapacitet. Be en admin lägga till dig i rätt grupp.',
  inaktivt: 'Ditt konto är inaktiverat. Kontakta en admin.',
  fel: 'Inloggningen med SSO gick inte. Försök igen, eller kontakta en admin om felet finns kvar.',
}
const ssoError = computed(() => (route.query.sso ? ssoErrors[route.query.sso] ?? ssoErrors.fel : ''))

const target = computed(() => String(route.query.till || '/planering'))
const ssoHref = computed(() => `/api/auth/sso?till=${encodeURIComponent(target.value)}`)

onMounted(async () => {
  config.value = await loadAuthConfig()
  if (!config.value?.sso) showPassword.value = true
})

async function submit() {
  busy.value = true
  error.value = ''
  try {
    const me = await login(userName.value, password.value)
    toast(`Välkommen, ${me.displayName}!`, { type: 'success' })
    router.replace(target.value)
  } catch (e) {
    error.value = e.message
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="login-page">
    <div class="card login">
      <h1>Logga in</h1>
      <p class="muted">Logga in för att planera och administrera. Alla kan se planeringen utan inloggning.</p>
      <p v-if="ssoError" class="error" role="alert">{{ ssoError }}</p>

      <template v-if="config?.sso">
        <a class="btn primary sso" :href="ssoHref"><Icon name="login" :size="16" /> {{ config.ssoButton }}</a>
        <button
          class="btn ghost sm toggle"
          type="button"
          :aria-expanded="showPassword"
          aria-controls="login-password"
          @click="showPassword = !showPassword"
        >
          Logga in med lösenord
        </button>
      </template>

      <Expander id="login-password" :open="showPassword">
        <form class="stack-form" @submit.prevent="submit">
          <label class="field"><span>Användarnamn</span><input v-model="userName" class="input" autocomplete="username" :autofocus="!config?.sso" required /></label>
          <label class="field"><span>Lösenord</span><input v-model="password" class="input" type="password" autocomplete="current-password" required /></label>
          <p v-if="error" class="error" role="alert">{{ error }}</p>
          <button class="btn primary" :class="{ secondary: config?.sso }" type="submit" :disabled="busy">{{ busy ? 'Loggar in…' : 'Logga in' }}</button>
        </form>
      </Expander>

      <p v-if="store.version?.environment" class="hint small">
        {{ store.version.environment === 'Demo' ? 'Demo' : 'Testmiljö' }}: logga in med <code>admin</code> / <code>admin</code>, <code>planerare</code> / <code>planerare</code> eller teammedlemmen <code>kalle</code> / <code>kalle</code>.
      </p>
    </div>
  </div>
</template>

<style scoped>
.login-page {
  min-height: calc(100dvh - var(--topbar-h) - var(--bottomnav-h));
  display: grid;
  place-items: center;
  padding: var(--sp-4);
}
.login {
  width: min(400px, 100%);
  padding: var(--sp-6) var(--sp-5);
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
}
.stack-form {
  display: flex;
  flex-direction: column;
  gap: var(--sp-3);
  padding-top: var(--sp-1);
}
.error {
  color: var(--danger);
  background: var(--danger-soft);
  padding: 8px 12px;
  border-radius: var(--r-md);
  font-size: var(--fs-sm);
}
.btn.primary {
  height: 40px;
}
.btn.primary.secondary {
  background: var(--surface-2);
  color: var(--text);
  border-color: var(--border);
}
.sso {
  justify-content: center;
  gap: var(--sp-2);
  text-decoration: none;
}
.toggle {
  align-self: center;
}
.hint {
  padding: 8px 12px;
  border-radius: var(--r-md);
  background: var(--accent-soft);
  color: var(--text);
}
</style>
