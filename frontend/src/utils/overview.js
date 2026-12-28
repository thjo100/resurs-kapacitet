// Anpassad startsida (v1.40). Var och en väljer vilka rutor som syns på Översikt och i vilken ordning,
// och vilket team rutorna visar. Valen sparas som visningsval (usePref), alltså i webbläsaren och på kontot.
// Det som kräver handling (info från chefen, säkerhetslarm, egna uppgifter, att godkänna) ligger alltid överst
// och går inte att dölja.

/** Rutorna i standardordning. half: kan stå två och två bredvid varandra. */
export const OVERVIEW_SECTIONS = [
  { id: 'franvaro-idag', label: 'Frånvaro', hint: 'Vilka som är borta i dag, och perioder som Julledigt och Sommarsemester' },
  { id: 'kalender', label: 'Kalender', hint: 'Annan ort, tjänsteresor och händelser för gruppen den här veckan' },
  { id: 'nyckeltal', label: 'Nyckeltal', hint: 'Beläggning, ledig kapacitet och att fördela' },
  { id: 'borjar-slutar', label: 'Börjar och slutar', hint: 'Checklistor för den som börjar eller slutar' },
  { id: 'teknik', label: 'Teknik som behöver uppgraderas' },
  { id: 'kapacitet', label: 'Kapacitet och planerat per månad', half: true },
  { id: 'koll', label: 'Att hålla koll på', half: true },
  { id: 'team', label: 'Beläggning per team' },
  { id: 'backlogg', label: 'Backlogg – högst prioriterat', half: true },
  { id: 'andringar', label: 'Senaste ändringar', half: true },
  { id: 'kurser', label: 'Kommande kurser', half: true },
]
const byId = new Map(OVERVIEW_SECTIONS.map((s) => [s.id, s]))
const DEFAULT_ORDER = OVERVIEW_SECTIONS.map((s) => s.id)

export const DEFAULT_LAYOUT = Object.freeze({ order: DEFAULT_ORDER, hidden: [] })

/** Är ett sparat val av rätt form? (Okända rutor tas bort i normalizeLayout.) */
export const isLayout = (v) =>
  !!v && typeof v === 'object' && Array.isArray(v.order) && Array.isArray(v.hidden ?? []) && v.order.every((x) => typeof x === 'string')

/**
 * Gör ett sparat val användbart: okända rutor försvinner, dubbletter tas bort och rutor som har tillkommit
 * sedan valet sparades hamnar efter sin närmaste föregångare i standardordningen.
 */
export function normalizeLayout(saved) {
  if (!isLayout(saved)) return { order: [...DEFAULT_ORDER], hidden: [] }
  const order = [...new Set(saved.order.filter((id) => byId.has(id)))]
  DEFAULT_ORDER.forEach((id, i) => {
    if (order.includes(id)) return
    let at = 0
    for (let j = i - 1; j >= 0; j--) {
      const k = order.indexOf(DEFAULT_ORDER[j])
      if (k >= 0) {
        at = k + 1
        break
      }
    }
    order.splice(at, 0, id)
  })
  const hidden = [...new Set((saved.hidden ?? []).filter((id) => byId.has(id)))]
  return { order, hidden }
}

/** Är valet samma som standard? Då sparas inget. */
export const isDefaultLayout = (layout) => {
  const l = normalizeLayout(layout)
  return !l.hidden.length && l.order.every((id, i) => id === DEFAULT_ORDER[i])
}

/** Flytta en ruta ett steg upp (-1) eller ner (+1). Ger ett nytt val. */
export function moveSection(layout, id, delta) {
  const l = normalizeLayout(layout)
  const i = l.order.indexOf(id)
  const j = i + delta
  if (i < 0 || j < 0 || j >= l.order.length) return l
  const order = [...l.order]
  ;[order[i], order[j]] = [order[j], order[i]]
  return { ...l, order }
}

/** Visa eller dölj en ruta. Ger ett nytt val. */
export function toggleSection(layout, id, visible) {
  const l = normalizeLayout(layout)
  const hidden = l.hidden.filter((x) => x !== id)
  if (!visible) hidden.push(id)
  return { ...l, hidden }
}

/**
 * Raderna på sidan i vald ordning: [{ ids: ['kapacitet', 'koll'] }, { ids: ['team'] }].
 * Två halva rutor i följd står bredvid varandra, en ensam halv ruta tar hela bredden.
 * available(id) säger om rutan har något att visa just nu (t.ex. Senaste ändringar bara för inloggade).
 */
export function overviewRows(layout, available = () => true) {
  const l = normalizeLayout(layout)
  const shown = l.order.filter((id) => !l.hidden.includes(id) && available(id))
  const rows = []
  for (let i = 0; i < shown.length; i++) {
    const id = shown[i]
    const next = shown[i + 1]
    if (byId.get(id).half && next && byId.get(next).half) {
      rows.push({ ids: [id, next] })
      i++
    } else rows.push({ ids: [id] })
  }
  return rows
}

/** Teamen som den inloggade leder (teamledarens konto, v1.32), i teamens ordning. */
export const leadTeamIds = (teams, userId) => (userId ? (teams ?? []).filter((t) => t.leadUserId === userId).map((t) => t.id) : [])

/**
 * Teamet som Översikt visar: 0 = alla team. Ett sparat val gäller om teamet finns kvar. Har man inte valt
 * visar teamledaren sitt (första) team och alla andra alla team.
 */
export function focusTeam(saved, teams, userId) {
  const ids = new Set((teams ?? []).map((t) => t.id))
  if (saved === 0) return 0
  if (Number.isInteger(saved) && ids.has(saved)) return saved
  return leadTeamIds(teams, userId)[0] ?? 0
}

/**
 * Hör uppdraget till teamet? Ja om objektet har teamet som ansvarigt team (v1.36), eller om någon i teamet
 * har timmar på uppdraget i år. allocRows: uppdragets fördelningsrader, resourceIds: Set med teamets resurser.
 */
export function assignmentInTeam(teamId, object, allocRows, resourceIds) {
  if (object?.responsibleTeamId === teamId) return true
  return (allocRows ?? []).some((r) => resourceIds.has(r.resourceId) && r.hours.some((h) => h > 0))
}
