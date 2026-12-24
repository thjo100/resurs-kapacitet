// Teamsidans upplägg (v1.40): teamledaren (eller planerare och admin) bestämmer för alla vilka rutor som syns,
// i vilken spalt och ordning, och lägger till egna rutor. Samma regler som Services/TeamLayout.cs.

export const DEFAULT_MAIN = ['om-oss', 'medlemmar', 'uppdrag', 'applikationer', 'teknik']
export const DEFAULT_SIDE = ['kompetenser', 'onskemal', 'lankar', 'bestall', 'kontakt']
export const MAX_BOXES = 8
export const TITLE_MAX = 80
export const TEXT_MAX = 4000

/** De fasta rutorna. hide: nyckeln i hiddenSections, null = visas alltid. */
export const TEAM_BLOCKS = {
  'om-oss': { label: 'Om oss', hide: 'om-oss' },
  medlemmar: { label: 'Medlemmar', hide: null, hint: 'Visas alltid. Beläggningen kan döljas.' },
  uppdrag: { label: 'Uppdrag vi arbetar med', hide: 'uppdrag' },
  applikationer: { label: 'Applikationer vi förvaltar', hide: 'applikationer' },
  teknik: { label: 'Teknik att uppgradera', hide: 'teknik' },
  kompetenser: { label: 'Kompetenser i teamet', hide: 'kompetenser' },
  onskemal: { label: 'Teamets önskemål', hide: 'onskemal', hint: 'Syns bara för planerare och admin' },
  lankar: { label: 'Länkar', hide: 'lankar' },
  bestall: { label: 'Så beställer du arbete av oss', hide: 'bestall' },
  kontakt: { label: 'Kontakt', hide: null, hint: 'Visas alltid' },
}

const BOX_ID = /^egen-\d{1,4}$/
export const isBox = (id) => BOX_ID.test(id)

export const defaultLayout = () => ({ main: [...DEFAULT_MAIN], side: [...DEFAULT_SIDE], boxes: [] })

/**
 * Okända rutor och dubbletter tas bort. Fasta rutor som saknas läggs sist i sin standardspalt, och egna rutor som
 * inte står i någon spalt hamnar sist i huvudspalten.
 */
export function normalizeTeamLayout(l) {
  if (!l || typeof l !== 'object') return defaultLayout()
  const seenBox = new Set()
  const boxes = (Array.isArray(l.boxes) ? l.boxes : []).filter((b) => b && isBox(b.id ?? '') && !seenBox.has(b.id) && seenBox.add(b.id))
  const known = new Set([...DEFAULT_MAIN, ...DEFAULT_SIDE, ...boxes.map((b) => b.id)])
  const seen = new Set()
  const take = (ids) => (Array.isArray(ids) ? ids : []).filter((id) => known.has(id) && !seen.has(id) && seen.add(id))
  const main = take(l.main)
  const side = take(l.side)
  const add = (list, ids) => ids.forEach((id) => !seen.has(id) && seen.add(id) && list.push(id))
  add(main, DEFAULT_MAIN)
  add(side, DEFAULT_SIDE)
  add(
    main,
    boxes.map((b) => b.id),
  )
  return { main, side, boxes: boxes.map((b) => ({ id: b.id, title: b.title ?? '', text: b.text ?? '' })) }
}

/** Felet som text, eller '' om upplägget går att spara. */
export function teamLayoutError(l) {
  const boxes = l?.boxes ?? []
  if (boxes.length > MAX_BOXES) return `Högst ${MAX_BOXES} egna rutor.`
  for (const b of boxes) {
    const title = (b.title ?? '').trim()
    if (!title) return 'Varje egen ruta behöver en rubrik.'
    if (title.length > TITLE_MAX) return `Rubriken får vara högst ${TITLE_MAX} tecken.`
    if ((b.text ?? '').trim().length > TEXT_MAX) return `Texten i ${title} får vara högst 4 000 tecken.`
  }
  return ''
}

export const isDefaultTeamLayout = (l) => {
  const n = normalizeTeamLayout(l)
  return !n.boxes.length && n.main.join() === DEFAULT_MAIN.join() && n.side.join() === DEFAULT_SIDE.join()
}

/** Ett nytt id för en egen ruta: egen-1, egen-2 … det första lediga. */
export function nextBoxId(l) {
  const used = new Set((l?.boxes ?? []).map((b) => b.id))
  let i = 1
  while (used.has(`egen-${i}`)) i++
  return `egen-${i}`
}

/** Flytta en ruta ett steg upp (-1) eller ner (+1) i sin spalt. */
export function moveBlock(l, id, delta) {
  const n = normalizeTeamLayout(l)
  for (const col of ['main', 'side']) {
    const list = [...n[col]]
    const i = list.indexOf(id)
    const j = i + delta
    if (i < 0) continue
    if (j < 0 || j >= list.length) return n
    ;[list[i], list[j]] = [list[j], list[i]]
    return { ...n, [col]: list }
  }
  return n
}

/** Flytta en ruta till den andra spalten, sist. */
export function switchColumn(l, id) {
  const n = normalizeTeamLayout(l)
  const from = n.main.includes(id) ? 'main' : n.side.includes(id) ? 'side' : null
  if (!from) return n
  const to = from === 'main' ? 'side' : 'main'
  return { ...n, [from]: n[from].filter((x) => x !== id), [to]: [...n[to], id] }
}

export function addBox(l) {
  const n = normalizeTeamLayout(l)
  const id = nextBoxId(n)
  return { ...n, main: [id, ...n.main], boxes: [...n.boxes, { id, title: '', text: '' }] }
}

export function removeBox(l, id) {
  const n = normalizeTeamLayout(l)
  return { main: n.main.filter((x) => x !== id), side: n.side.filter((x) => x !== id), boxes: n.boxes.filter((b) => b.id !== id) }
}
