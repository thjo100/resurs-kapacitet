// Markera flera dagar i kalendern genom att dra med musen (v1.44.4). Håll ner musknappen på en dag, dra och släpp:
// då öppnas Lägg till med Från och Till och med ifyllda. Ett vanligt klick fungerar som förut. Bara mus, så att det
// fortfarande går att rulla sidan med fingret i mobilen. Escape avbryter.
import { computed, onBeforeUnmount, ref } from 'vue'

// Dagarna i ordning, oavsett om man drar framåt eller bakåt.
export function dragRange(a, b) {
  if (!a) return null
  const x = b || a
  return a <= x ? { from: a, to: x } : { from: x, to: a }
}

// Sant om dagen ligger i intervallet (ISO-datum jämförs som text).
export const inRange = (r, d) => !!r && d >= r.from && d <= r.to

// Ett klick på en post, frånvarobrickan eller annat inne i dagen ska inte starta en markering.
const ITEM = '.ev-b, .loc-b, .abs-b, .ev-chip'

export function useDayDrag(onRange) {
  const anchor = ref(null)
  const end = ref(null)
  let skipClick = false

  function stop() {
    anchor.value = end.value = null
    window.removeEventListener('pointerup', up)
    window.removeEventListener('keydown', key)
  }
  function up() {
    const r = dragRange(anchor.value, end.value)
    const moved = r && r.from !== r.to
    stop()
    if (!moved) return
    // Klicket som följer på släppet ska inte öppna en dag till.
    skipClick = true
    setTimeout(() => (skipClick = false), 0)
    onRange(r.from, r.to)
  }
  function key(e) {
    if (e.key !== 'Escape') return
    skipClick = true
    setTimeout(() => (skipClick = false), 0)
    stop()
  }

  // pointerdown på en dag.
  function down(e, d) {
    if (e.pointerType !== 'mouse' || e.button !== 0 || e.target.closest?.(ITEM)) return
    e.preventDefault() // ingen textmarkering medan man drar
    anchor.value = end.value = d
    window.addEventListener('pointerup', up)
    window.addEventListener('keydown', key)
  }
  // pointerenter på en dag.
  function over(d) {
    if (anchor.value) end.value = d
  }
  // Används av klicket på dagen: false direkt efter en dragning eller ett avbrott.
  const clickOk = () => !skipClick

  onBeforeUnmount(stop)
  const sel = computed(() => dragRange(anchor.value, end.value))
  return { down, over, clickOk, sel }
}
