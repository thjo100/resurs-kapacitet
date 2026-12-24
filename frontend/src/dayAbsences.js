// Borta i dag (v1.41): delat tillstånd för rutan Frånvaro i dag, dialogen och frånvarovyerna på Översikt.
// Servern lämnar bara ut dagens anmälningar till inloggade.
import { reactive } from 'vue'
import { api } from './api.js'

export const dayAbsences = reactive({ today: null, items: [], reportable: [], loaded: false })

export async function loadDayAbsences() {
  try {
    const res = await api.get('/api/day-absences')
    Object.assign(dayAbsences, { today: res.today, items: res.items ?? [], reportable: res.reportable ?? [], loaded: true })
  } catch {
    Object.assign(dayAbsences, { items: [], reportable: [], loaded: true })
  }
}
