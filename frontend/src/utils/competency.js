// Kompetensmatrisen (v1.19): trädets hjälpfunktioner, Kod-vyns tolkning och diff, prioriteter och kurser.
// Samma regler för listan som Services/Competency.cs (ParseOutline).

export const PRIORITIES = [
  { value: 'Hog', label: 'Hög', expected: '4–5', short: 'H' },
  { value: 'Medel', label: 'Medel', expected: '3', short: 'M' },
  { value: 'Lag', label: 'Låg', expected: '1–2', short: 'L' },
  { value: 'Ingen', label: 'Ingen', expected: '0', short: '–' },
]

export const priorityInfo = (p) => PRIORITIES.find((x) => x.value === p) || null
export const priorityLabel = (p) => priorityInfo(p)?.label || 'Inte satt'
/** Förväntad nivå för en prioritet, som i Excel: Hög 4–5, Medel 3, Låg 1–2, Ingen 0. */
export const expectedLevel = (p) => priorityInfo(p)?.expected || null

/** "Hög", "hog", "1" … till Hog/Medel/Lag/Ingen. Tom text ger null. Okänd text ger undefined. */
export function parsePriority(text) {
  const t = String(text ?? '').trim().toLowerCase()
  if (!t) return null
  if (['hög', 'hog', '1'].includes(t)) return 'Hog'
  if (['medel', '2'].includes(t)) return 'Medel'
  if (['låg', 'lag', '3'].includes(t)) return 'Lag'
  if (['ingen', '0'].includes(t)) return 'Ingen'
  return undefined
}

const PRIORITY_PREFIX = /^[[(](hög|hog|medel|låg|lag|ingen|[123])[\])]\s*/i
const BULLET = /^([-*•+]|\d+\.)\s+/

/** Prioriteten som den skrivs i Kod-vyn, t.ex. "[Hög] ". */
export const priorityPrefix = (p) => (priorityInfo(p) ? `[${priorityInfo(p).label}] ` : '')

/**
 * Tolkar en indenterad lista. Indrag (mellanslag eller tab) anger nivå. [Hög], [Medel], [Låg], [Ingen] eller den gamla
 * appens [1], [2], [3] först på raden blir prioritet. Punktlistetecken tas bort. Kastar ett Error med radnummer.
 */
export function parseOutline(text) {
  const roots = []
  const stack = []
  String(text ?? '')
    .replace(/\r/g, '')
    .split('\n')
    .forEach((raw, i) => {
      if (!raw.trim()) return
      let indent = 0
      for (const ch of raw) {
        if (ch === ' ') indent += 1
        else if (ch === '\t') indent += 4
        else break
      }
      let title = raw.trim().replace(BULLET, '')
      let priority = null
      const m = title.match(PRIORITY_PREFIX)
      if (m) {
        priority = parsePriority(m[1])
        title = title.slice(m[0].length)
      }
      title = title.trim().replace(/\s+/g, ' ')
      if (!title) return
      if (title.length > 200) throw new Error(`Rad ${i + 1}: namnet är längre än 200 tecken.`)
      const item = { title, priority, children: [], line: i + 1 }
      while (stack.length && stack[stack.length - 1].indent >= indent) stack.pop()
      ;(stack.length ? stack[stack.length - 1].item.children : roots).push(item)
      stack.push({ indent, item })
    })
  return roots
}

// ---------- Trädet ----------

/** Uppslag för trädet: byId och barnen i ordning per förälder ('' = rötterna). */
export function buildIndex(nodes) {
  const byId = new Map(nodes.map((n) => [n.id, n]))
  const kids = new Map()
  for (const n of nodes) {
    const key = n.parentId ?? ''
    if (!kids.has(key)) kids.set(key, [])
    kids.get(key).push(n)
  }
  for (const list of kids.values()) list.sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id)
  return { byId, kidsOf: (id) => kids.get(id ?? '') || [] }
}

/** Alla underområden (inte området självt), i dokumentordning. */
export function subtree(index, id) {
  const out = []
  const walk = (pid) =>
    index.kidsOf(pid).forEach((c) => {
      out.push(c)
      walk(c.id)
    })
  walk(id)
  return out
}

/** Förfäderna, roten först. */
export function ancestors(index, id) {
  const list = []
  let n = index.byId.get(id)
  let guard = 0
  while (n?.parentId != null && guard++ < 1000) {
    n = index.byId.get(n.parentId)
    if (n) list.unshift(n)
  }
  return list
}

export const pathText = (index, id) =>
  [...ancestors(index, id), index.byId.get(id)].filter(Boolean).map((n) => n.title).join(' › ')

/** Ligger området under en nyckelkompetens, eller har det en nyckelkompetens under sig? Då kan det inte bli en. */
export function keyCompetencyConflict(index, id) {
  const above = ancestors(index, id).find((n) => n.isKeyCompetency)
  if (above) return `Ligger under nyckelkompetensen ${above.title}.`
  const below = subtree(index, id).find((n) => n.isKeyCompetency)
  if (below) return `Har nyckelkompetensen ${below.title} under sig.`
  return null
}

/** Trädet som text för Kod-vyn: två mellanslag per nivå och prioriteten först. */
export function treeToText(index, rootId) {
  const lines = []
  const walk = (n, depth) => {
    lines.push('  '.repeat(depth) + priorityPrefix(n.priority) + n.title)
    index.kidsOf(n.id).forEach((k) => walk(k, depth + 1))
  }
  const root = index.byId.get(rootId)
  if (root) walk(root, 0)
  return lines.length ? lines.join('\n') + '\n' : ''
}

/** Sökträffar och de områden som måste fällas ut för att visa dem. */
export function searchTree(index, rootId, query) {
  const q = String(query ?? '').trim().toLowerCase()
  const matches = []
  const open = new Set()
  if (!q || rootId == null) return { matches, open }
  for (const n of subtree(index, rootId)) {
    if (n.title.toLowerCase().includes(q)) {
      matches.push(n.id)
      ancestors(index, n.id).forEach((a) => open.add(a.id))
    }
  }
  return { matches, open }
}

// ---------- Kod-vyn ----------

/** 1 = samma text, 0 = helt olika (Levenshtein, skiftlägesokänslig). */
export function similarity(a, b) {
  a = a.toLowerCase()
  b = b.toLowerCase()
  if (a === b) return 1
  if (!a.length || !b.length) return 0
  let prev = Array.from({ length: b.length + 1 }, (_, j) => j)
  for (let i = 1; i <= a.length; i++) {
    const cur = [i]
    for (let j = 1; j <= b.length; j++) {
      cur[j] = Math.min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1))
    }
    prev = cur
  }
  return 1 - prev[b.length] / Math.max(a.length, b.length)
}

/**
 * Räknar ut vad texten innebär för trädet, som i den gamla appen:
 * 1. samma namn under samma förälder, 2. samma namn någon annanstans (flyttat), 3. ett liknande namn bland de kvarvarande
 * under samma förälder (nytt namn). Resten är nya eller tas bort. Kastar ett Error med radnummer.
 * Returnerar raderna till PUT /api/competency/trees/{id} och listor för förhandsvisningen.
 */
export function planOutline(index, rootId, text) {
  const roots = parseOutline(text)
  if (!roots.length) throw new Error('Koden är tom. Första raden ska vara trädets namn.')
  if (roots.length > 1) throw new Error(`Rad ${roots[1].line}: bara trädets namn får stå längst till vänster. Dra in raden med Tab.`)
  const rootItem = roots[0]
  const oldRoot = index.byId.get(rootId)
  const oldNodes = [oldRoot, ...subtree(index, rootId)]
  const used = new Set()
  const all = []
  ;(function collect(item, parent) {
    item.parent = parent
    all.push(item)
    item.children.forEach((c) => collect(c, item))
  })(rootItem, null)

  const assign = (item, node) => {
    item.node = node
    used.add(node.id)
    for (const c of item.children) {
      if (c.node) continue
      const o = index.kidsOf(node.id).find((x) => !used.has(x.id) && x.title === c.title)
      if (o) assign(c, o)
    }
  }
  assign(rootItem, oldRoot)
  for (const item of all) {
    if (item.node) continue
    const o = oldNodes.find((x) => !used.has(x.id) && x.title === item.title)
    if (o) assign(item, o)
  }
  const renames = (item) => {
    if (item.node) {
      const newLeft = item.children.filter((c) => !c.node)
      const oldLeft = index.kidsOf(item.node.id).filter((x) => !used.has(x.id))
      const single = newLeft.length === 1 && oldLeft.length === 1
      for (const c of newLeft) {
        let best = null
        let score = -1
        for (const o of oldLeft) {
          const s = similarity(c.title, o.title)
          if (s > score) {
            best = o
            score = s
          }
        }
        if (best && (single || score >= 0.5)) {
          oldLeft.splice(oldLeft.indexOf(best), 1)
          assign(c, best)
        }
      }
    }
    item.children.forEach(renames)
  }
  renames(rootItem)

  let n = 0
  for (const item of all) item.key = item.node ? String(item.node.id) : `n${++n}`
  const nodes = all.map((item) => ({
    key: item.key,
    parentKey: item.parent ? item.parent.key : null,
    title: item.title,
    priority: item.priority,
  }))
  const before = oldNodes.map((x) => `${x.id}|${x.parentId ?? ''}|${x.title}|${x.priority ?? ''}`)
  const after = all.map((i) => `${i.key}|${i.parent ? i.parent.key : ''}|${i.title}|${i.priority ?? ''}`)
  // Ordningen jämförs i dokumentordning, som trädet skrivs ut.
  const docOrder = (() => {
    const out = []
    const walk = (x) => {
      out.push(`${x.id}|${x.parentId ?? ''}|${x.title}|${x.priority ?? ''}`)
      index.kidsOf(x.id).forEach(walk)
    }
    walk(oldRoot)
    return out
  })()
  return {
    nodes,
    unchanged: docOrder.join('\n') === after.join('\n') && before.length === after.length,
    created: all.filter((i) => !i.node),
    renamed: all.filter((i) => i.node && i.node.title !== i.title),
    moved: all.filter((i) => i.node && i.parent && i.node.parentId !== i.parent.node?.id),
    reprioritized: all.filter((i) => i.node && (i.node.priority ?? null) !== i.priority),
    deleted: oldNodes.filter((x) => !used.has(x.id)),
  }
}

export function describePlan(plan) {
  if (plan.unchanged) return 'Inga ändringar'
  const count = (list, one, many) => list.length && `${list.length} ${list.length === 1 ? one : many}`
  const parts = [
    count(plan.created, 'nytt', 'nya'),
    count(plan.renamed, 'nytt namn', 'nya namn'),
    count(plan.moved, 'flyttat', 'flyttade'),
    count(plan.reprioritized, 'ny prioritet', 'nya prioriteter'),
    count(plan.deleted, 'tas bort', 'tas bort'),
  ].filter(Boolean)
  return parts.length ? parts.join(' · ') : 'Ny ordning'
}

/**
 * Tab och Skift+Tab i Kod-vyn: drar in eller ut raden där markören står, eller alla markerade rader.
 * Returnerar { value, start, end } eller null om inget ändras.
 */
export function indentText(value, start, end, outdent) {
  const lineStart = value.lastIndexOf('\n', start - 1) + 1
  const endBase = Math.max(start, end - (end > start && value[end - 1] === '\n' ? 1 : 0))
  let lineEnd = value.indexOf('\n', endBase)
  if (lineEnd < 0) lineEnd = value.length
  const block = value.slice(lineStart, lineEnd)
  const multi = value.slice(start, end).includes('\n')
  const shift = (l) => (outdent ? l.replace(/^( {1,2}|\t)/, '') : l.trim() || !multi ? '  ' + l : l)
  const changed = block.split('\n').map(shift).join('\n')
  if (changed === block) return null
  const next = value.slice(0, lineStart) + changed + value.slice(lineEnd)
  if (!multi) {
    const pos = Math.max(lineStart, start + changed.length - block.length)
    return { value: next, start: pos, end: pos }
  }
  return { value: next, start: lineStart, end: lineStart + changed.length }
}

// ---------- Kurser ----------

/** Slut: sluttiden, eller slutet av startdagen. */
export function courseEnd(c) {
  if (c.end) return new Date(c.end)
  const d = new Date(c.start)
  d.setHours(23, 59, 59, 999)
  return d
}

/** upcoming, live eller past. */
export function courseStatus(c, now = new Date()) {
  if (now < new Date(c.start)) return 'upcoming'
  return now <= courseEnd(c) ? 'live' : 'past'
}

export const byStart = (a, b) => new Date(a.start) - new Date(b.start)

/** Pågående och kommande kurser för områdena, i tidsordning. */
export function activeCourses(courses, nodeIds, now = new Date()) {
  const ids = new Set(nodeIds)
  return courses.filter((c) => ids.has(c.nodeId) && courseStatus(c, now) !== 'past').sort(byStart)
}

const fmtDay = new Intl.DateTimeFormat('sv-SE', { weekday: 'short', day: 'numeric', month: 'short' })
const fmtDate = new Intl.DateTimeFormat('sv-SE', { day: 'numeric', month: 'short' })
const fmtTime = new Intl.DateTimeFormat('sv-SE', { hour: '2-digit', minute: '2-digit' })
const sameDay = (a, b) => a.toDateString() === b.toDateString()

/** "tis 3 feb 13:00–15:00". */
export function formatWhen(c, now = new Date()) {
  const s = new Date(c.start)
  const e = c.end ? new Date(c.end) : null
  let text = `${fmtDay.format(s)} ${fmtTime.format(s)}`
  if (e) text += sameDay(s, e) ? `–${fmtTime.format(e)}` : ` – ${fmtDay.format(e)} ${fmtTime.format(e)}`
  if (s.getFullYear() !== now.getFullYear()) text += ` ${s.getFullYear()}`
  return text
}

/** Kort text på etiketten: "Pågår nu", "Idag 13:00" eller "3 feb 13:00". */
export function shortWhen(c, now = new Date()) {
  if (courseStatus(c, now) === 'live') return 'Pågår nu'
  const s = new Date(c.start)
  if (sameDay(s, now)) return `Idag ${fmtTime.format(s)}`
  return `${fmtDate.format(s)} ${fmtTime.format(s)}`
}

/** Datum och tid i ett <input type="datetime-local">. */
export function toLocalInput(value) {
  if (!value) return ''
  const d = new Date(value)
  const pad = (n) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`
}

/** Kursen som en kalenderfil (.ics), samma innehåll som GET /api/competency/courses/{id}.ics. */
export function courseIcs(c, teacher = c.teacherResource?.name || c.teacherName) {
  const stamp = (d) => new Date(d).toISOString().replace(/[-:]/g, '').replace(/\.\d{3}/, '')
  const esc = (s) => String(s || '').replace(/\\/g, '\\\\').replace(/\r/g, '').replace(/\n/g, '\\n').replace(/([,;])/g, '\\$1')
  const end = c.end || new Date(new Date(c.start).getTime() + 3600e3).toISOString()
  const description = [c.description, teacher && `Kursledare: ${teacher}`, c.url].filter(Boolean).join('\n\n')
  return [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//Resurs och Kapacitet//Kompetensmatris//SV',
    'METHOD:PUBLISH',
    'BEGIN:VEVENT',
    `UID:kurs-${c.id}@resurs-kapacitet`,
    `DTSTAMP:${stamp(new Date())}`,
    `DTSTART:${stamp(c.start)}`,
    `DTEND:${stamp(end)}`,
    `SUMMARY:${esc(c.title)}`,
    description && `DESCRIPTION:${esc(description)}`,
    c.url && `LOCATION:${esc(c.url)}`,
    c.url && `URL:${c.url}`,
    'END:VEVENT',
    'END:VCALENDAR',
  ]
    .filter(Boolean)
    .join('\r\n')
}

// ---------------- Kompetensplaner (v1.20) ----------------
// Samma regler som Services/CompetencyPlans.cs, med samma testfall.

/** Förändringen från Nu till Mål: 1 steg Liten, 2 Medel, 3 eller fler Stor ökad kunskap. Nedåt blir det nedtrappning. */
export function planChange(current, target) {
  if (current == null || target == null) return null
  const d = target - current
  if (d === 0) return 'Ingen förändring'
  const size = Math.abs(d) === 1 ? 'Liten' : Math.abs(d) === 2 ? 'Medel' : 'Stor'
  return d > 0 ? `${size} ökad kunskap` : `${size} nedtrappning`
}

/** En förflyttning är en rad där Mål skiljer sig från Nu. */
export const isMove = (current, target) => current != null && target != null && current !== target

export const countMoves = (rows) => (rows ?? []).filter((r) => isMove(r.current, r.target)).length

/** Nåddes förra målet? Uppnått, Delvis eller Inte uppnått. Null när förra året inte var en förflyttning eller Nu saknas. */
export function planResult(previousCurrent, previousTarget, current) {
  if (previousTarget == null || current == null) return null
  if (previousCurrent != null && previousCurrent === previousTarget) return null
  const down = previousCurrent != null && previousTarget < previousCurrent
  if (down ? current <= previousTarget : current >= previousTarget) return 'Uppnått'
  if (previousCurrent != null && (down ? current < previousCurrent : current > previousCurrent)) return 'Delvis'
  return 'Inte uppnått'
}

/** Raden räknas om: förändring, förflyttning och resultat. */
export function recalcRow(row) {
  row.change = planChange(row.current, row.target)
  row.isMove = isMove(row.current, row.target)
  row.result = planResult(row.previousCurrent, row.previousTarget, row.current)
  return row
}

/** Raderna grupperade på sin rubrik (kompetenstyp, Mot rollen X, Egna rader), i radernas ordning. */
export function groupRows(rows) {
  const groups = []
  for (const r of rows ?? []) {
    const last = groups[groups.length - 1]
    if (last && last.group === r.group) last.rows.push(r)
    else groups.push({ group: r.group, rows: [r] })
  }
  return groups
}

export const PLAN_STATUS = {
  EjPaborjad: 'Ej påbörjad',
  Utkast: 'Utkast',
  Inlamnad: 'Inlämnad',
  Avstamd: 'Avstämd',
}

export const MOVE_STATUSES = [
  { value: 'Planerad', label: 'Planerad' },
  { value: 'Pagar', label: 'Pågår' },
  { value: 'Klar', label: 'Klar' },
  { value: 'Pausad', label: 'Pausad' },
  { value: 'Struken', label: 'Struken' },
]
export const moveStatusLabel = (s) => MOVE_STATUSES.find((x) => x.value === s)?.label ?? ''

export const HINDRANCES = [
  { value: 'Tiden', label: 'Tiden räckte inte' },
  { value: 'Uppdragen', label: 'Uppdragen gav inget tillfälle' },
  { value: 'IngenKurs', label: 'Ingen passande kurs' },
  { value: 'Prioriteringar', label: 'Ändrade prioriteringar' },
  { value: 'Annat', label: 'Annat' },
]

export const WISH_KINDS = [
  { value: 'VillInte', label: 'Vill inte jobba med' },
  { value: 'Mindre', label: 'Vill göra mindre' },
  { value: 'Mer', label: 'Vill göra mer' },
  { value: 'ByggaUpp', label: 'Vill hjälpa till att bygga upp' },
]
export const wishKindLabel = (k) => WISH_KINDS.find((x) => x.value === k)?.label ?? 'Kan hålla kurser i'

export const TEACH = [
  { value: 'Garna', label: 'Gärna' },
  { value: 'KanTankaMig', label: 'Kan tänka mig' },
  { value: 'HelstInte', label: 'Helst inte' },
]

/** Antal ifyllda rader (Nu eller Mål satt). */
export const filledRows = (rows) => (rows ?? []).filter((r) => r.current != null || r.target != null).length

/** "2 förflyttningar · rekommenderat 1–3", och om antalet är fler än det rekommenderade. */
export function movesText(moves, recommended) {
  const word = moves === 1 ? 'förflyttning' : 'förflyttningar'
  return { text: `${moves} ${word} · rekommenderat 1–${recommended}`, over: moves > recommended }
}

/** Raderna som PUT vill ha dem. Egna rader utan id skickas utan id och skapas. */
export function rowRequests(rows) {
  return rows.map((r) => ({
    id: r.id || null,
    title: r.title,
    current: r.current,
    target: r.target,
    howText: r.howText || null,
    hindrance: r.hindrance || null,
    hindranceText: r.hindranceText || null,
    followUpOn: r.followUpOn || null,
    moveStatus: r.moveStatus || null,
  }))
}

// ---------- Uppföljning och översikt (v1.21) ----------

/** Nivån som räknas som "kan området" i Sårbarheter och matrisens summering. Samma som CompetencyInsights.Strong. */
export const STRONG = 4
/** Planerare ser sammanställda nivåer först vid så här många svar (19a). */
export const MIN_ANSWERS = 3

const names = (list) => (list.length ? list.map((p) => p.name).join(' och ') : 'ingen')

/** "Bara Erik på 4 eller mer, och Erik vill trappa ned". Samma text som Excel-exporten. */
export function vulnerabilityText(v) {
  const now = v.now.length ? `Bara ${names(v.now)} på ${STRONG} eller mer` : `Ingen på ${STRONG} eller mer`
  if (v.leaving.length) return `${now}, och ${names(v.leaving)} vill trappa ned`
  if (v.after.length !== v.now.length) return `${now}, efter förflyttningarna ${v.after.length}`
  return now
}

/** Cellen i matrisen: "3 → 4", "3" eller tomt. */
export function matrixCellText(cell) {
  if (!cell || (cell.current == null && cell.target == null)) return ''
  if (cell.current != null && cell.target != null && cell.current !== cell.target) return `${cell.current} → ${cell.target}`
  return String(cell.current ?? cell.target)
}

/** "3 vill höja sig" och "2 på nivå 1, 4 på nivå 2" för linsen Nivåer. */
export function levelsText(n) {
  if (!n.counts) return n.answers ? `Färre än ${MIN_ANSWERS} svar` : 'Inga svar än'
  const parts = n.counts.map((c, l) => (c ? `${c} på nivå ${l}` : null)).filter(Boolean)
  return `${parts.join(', ')}${n.raise ? ` · ${n.raise} vill höja sig` : ''}`
}

/** Kurser på området eller under det som inte har varit, för raden i planen: "Kursen passar din förflyttning". */
export function coursesFor(index, courses, nodeId, now = new Date()) {
  if (!nodeId) return []
  const ids = new Set([nodeId, ...subtree(index, nodeId).map((n) => n.id)])
  return (courses ?? []).filter((c) => ids.has(c.nodeId) && courseStatus(c, now) !== 'past').sort(byStart)
}
