// Demoläge: en webbläsarbaserad backend som följer samma regler som .NET-API:t.
// Används bara när appen byggs med `npm run build:demo` (VITE_DEMO=true). Data sparas i webbläsarens localStorage.
import { ApiError, setDemoPhotoLookup } from '../api.js'
import { plainText, sanitizeHtml, slugify } from '../utils/richtext.js'
import { describeLifecycle, effectiveLifecycle, optionLabel, sortValues, valuesOf } from '../utils/lifecycle.js'
import { defaultRelease, isIssue, isValidProduct, linkOf, matchRelease, parseValue, refOf, reviewItems, squash, syncShort } from '../utils/endoflife.js'
import { contactKey, joinRoles, splitRoles } from '../utils/contacts.js'
import { capacityForYear, cleanPeriods, currentPercent, validatePeriods } from '../utils/employment.js'
import { isPlainWorkday, setWorkdayExceptions, suggestWorkdays } from '../utils/holidays.js'
import { cleanSkillName, skillKey } from '../utils/skills.js'
import { extraRoleChanges, extraRolesOf, roleLabel, validateExtraRoles } from '../utils/roles.js'
import { wishMatches, wishTarget, wishWords, containsWords } from '../utils/wishes.js'
import { isDefaultTeamLayout, normalizeTeamLayout, teamLayoutError } from '../utils/teamLayout.js'
import { HINDRANCES, countMoves, isMove, parseOutline, parsePriority, planChange, planResult, priorityLabel } from '../utils/competency.js'

// Release notes läggs in vid demobygget (se vite.config.js) – det vanliga bygget behöver inte backend-mappen.
// eslint-disable-next-line no-undef
const releaseNotes = typeof __RELEASE_NOTES__ !== 'undefined' ? __RELEASE_NOTES__ : []

const KEY = 'rk-demo-db-v1'
const MONTHS = ['JAN', 'FEB', 'MAR', 'APR', 'MAJ', 'JUN', 'JUL', 'AUG', 'SEP', 'OKT', 'NOV', 'DEC']
const STATUS = { Backlogg: 'Backlogg', Planerad: 'Planerad', Pagaende: 'Pågående', Pausad: 'Pausad', Klar: 'Klar' }
const ROLES = { Lasare: 'Läsare', Teammedlem: 'Teammedlem', Planerare: 'Planerare', Admin: 'Admin' }
const startedAt = new Date().toISOString()
const nowIso = () => new Date().toISOString()

let db = migrate(load()) ?? seed(new Date().getFullYear())
// Profilbilder i demoläget sparas som data-URL i demodatan.
setDemoPhotoLookup((id) => db.photos?.[id]?.data ?? null)

function load() {
  try {
    const s = localStorage.getItem(KEY)
    return s ? JSON.parse(s) : null
  } catch {
    return null
  }
}
function save() {
  try {
    localStorage.setItem(KEY, JSON.stringify(db))
  } catch {
    /* privat läge – data finns kvar tills sidan laddas om */
  }
}
const nextId = (c) => (db.seq[c] = (db.seq[c] ?? 0) + 1)
const fail = (msg, status = 400) => {
  throw new ApiError(msg, status)
}
const clean = (s) => (typeof s === 'string' && s.trim() ? s.trim() : null)

// ---------- Behörighet och logg ----------
const me = () => db.users.find((u) => u.id === db.session && u.isActive) ?? null
function requireRole(...roles) {
  const u = me()
  if (!u) fail('Du behöver logga in.', 401)
  if (!roles.includes(u.role)) fail('Du saknar behörighet för detta.', 403)
  return u
}
const planner = () => requireRole('Planerare', 'Admin')
const admin = () => requireRole('Admin')

function log(entityType, entityId, action, summary, extra = {}) {
  db.changes.push({
    id: nextId('changes'),
    timestamp: nowIso(),
    user: me()?.displayName ?? 'System',
    entityType,
    entityId: entityId ?? null,
    action,
    summary,
    resourceId: extra.resourceId ?? null,
    assignmentId: extra.assignmentId ?? null,
  })
}
function diff(...fields) {
  const fmt = (v) => (v === null || v === undefined || v === '' ? '–' : v === true ? 'ja' : v === false ? 'nej' : String(v))
  return fields
    .filter(([, a, b]) => fmt(a) !== fmt(b))
    .map(([l, a, b]) => `${l}: ${fmt(a)} → ${fmt(b)}`)
    .join(', ')
}
const withDiff = (text, d) => (d ? `${text}: ${d}` : text)

// ---------- Kapacitet (samma som CapacityCalculator.cs, med sysselsättning i perioder från v1.15) ----------
function capacity(r, y) {
  const absences = db.overrides.filter((x) => x.resourceId === r.id && x.year === y).map((o) => ({ month: o.month, hours: o.hours }))
  return capacityForYear(r, r.employmentPeriods ?? [], db.settings, y, absences)
}

// ---------- Sysselsättning i perioder (samma som Services/Employment.cs) ----------
const byStart = (a, b) => a.startDate.localeCompare(b.startDate)
/** Perioderna i tidsordning. Anteckningen bara för den som får se den. */
const periodDtos = (r, notes) =>
  [...(r.employmentPeriods ?? [])].sort(byStart).map((p) => ({ id: p.id, startDate: p.startDate, endDate: p.endDate ?? null, percent: p.percent, note: notes ? (p.note ?? null) : null }))
function parsePeriods(list) {
  const error = validatePeriods(list ?? [])
  if (error) fail(error)
  return cleanPeriods(list).map((p) => ({ id: nextId('employmentPeriods'), ...p }))
}
const periodLogText = (p) => `${p.percent} % ${p.startDate} – ${p.endDate ?? 'tills vidare'}`
/** Ersätter perioderna och returnerar en text för ändringsloggen (utan anteckningen), eller null. */
function replacePeriods(r, next) {
  const old = [...(r.employmentPeriods ?? [])].sort(byStart)
  const parts = []
  for (const n of next) {
    const o = old.find((x) => x.startDate === n.startDate)
    if (!o) parts.push(`${periodLogText(n)} lades till`)
    else if ((o.endDate ?? null) !== n.endDate || o.percent !== n.percent) parts.push(`${periodLogText(o)} → ${periodLogText(n)}`)
    else if ((o.note ?? null) !== n.note) parts.push(`anteckningen för ${periodLogText(n)} ändrades`)
  }
  for (const o of old) if (!next.some((n) => n.startDate === o.startDate)) parts.push(`${periodLogText(o)} togs bort`)
  if (!parts.length) return null
  r.employmentPeriods = next
  return parts.join(', ')
}

// ---------- DTO:er ----------
const settingsDto = () => ({ ...db.settings, monthFactors: [...db.settings.monthFactors] })
function totals() {
  const asgOf = new Map(db.allocations.map((a) => [a.id, a.assignmentId]))
  const total = new Map()
  const byYear = new Map()
  for (const m of db.months) {
    const aid = asgOf.get(m.allocationId)
    total.set(aid, (total.get(aid) ?? 0) + m.hours)
    const k = `${aid}:${m.year}`
    byYear.set(k, (byYear.get(k) ?? 0) + m.hours)
  }
  return { total, byYear }
}
function asgDto(a, year, t = totals()) {
  const allocatedTotal = t.total.get(a.id) ?? 0
  return {
    ...a,
    allocatedTotal,
    allocatedYear: t.byYear.get(`${a.id}:${year}`) ?? 0,
    remaining: a.estimatedHours - allocatedTotal,
    timeCodes: codeDtos(a.timeCodes),
    applicationIds: appIdsOf(a.id),
    upgradeOptionId: a.upgradeOptionId ?? null,
    upgradeFrom: upgradeLabel(a.upgradeOptionId),
    skills: needDtos(a),
  }
}
// Kompetensbehov (v1.37), som Services/SkillNeeds.cs: [{ skillId, required }] på uppdraget, Måste först.
function needDtos(a) {
  return (a.needs ?? [])
    .map((n, i) => ({ n, i, s: db.skillCatalog?.find((x) => x.id === n.skillId) }))
    .filter((x) => x.s)
    .sort((x, y) => Number(y.n.required) - Number(x.n.required) || x.i - y.i)
    .map((x) => ({ skillId: x.s.id, name: x.s.name, required: !!x.n.required }))
}
function allocDto(a, year) {
  const hours = new Array(12).fill(0)
  let other = 0
  for (const m of db.months.filter((x) => x.allocationId === a.id)) {
    if (m.year === year) hours[m.month - 1] = m.hours
    else other += m.hours
  }
  return { id: a.id, resourceId: a.resourceId, assignmentId: a.assignmentId, note: a.note ?? null, hours, otherYearsHours: other }
}
// Orsaken till avvikande kapacitet bara för personen, planerare och admin (v1.39.5). Demon har ingen chef eller teamledare.
const seesReason = (r) => isPlanner() || me()?.resourceId === r.id
function resourceDto(r, year) {
  const reason = seesReason(r)
  return {
    ...r,
    // Kommentaren syns bara i Admin och lämnas bara ut till planerare och admin (v1.39.5).
    notes: isPlanner() ? r.notes ?? null : null,
    employmentPeriods: periodDtos(r, isPlanner()),
    capacity: capacity(r, year),
    absences: db.overrides
      .filter((o) => o.resourceId === r.id && o.year === year)
      .sort((a, b) => a.month - b.month)
      .map((o) => ({ month: o.month, hours: o.hours, reason: reason ? o.reason ?? null : null })),
  }
}
function relevant(a, year, other) {
  if (a.status === 'Klar') return false
  if (a.startDate && new Date(a.startDate).getFullYear() > year) return false
  if (a.endDate && new Date(a.endDate).getFullYear() < year) return false
  if (other > 0 && !a.startDate && !a.endDate) return false
  return true
}
function planning(year) {
  const t = totals()
  const asgById = new Map(db.assignments.map((a) => [a.id, a]))
  const allocations = db.allocations
    .map((a) => allocDto(a, year))
    .filter((a) => a.hours.some((h) => h) || relevant(asgById.get(a.assignmentId), year, a.otherYearsHours))
  return {
    year,
    settings: settingsDto(),
    teams: [...db.teams].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'sv')),
    resources: [...db.resources].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'sv')).map((r) => resourceDto(r, year)),
    objects: [...db.objects].sort((a, b) => a.name.localeCompare(b.name, 'sv')),
    assignments: [...db.assignments].sort((a, b) => a.priority - b.priority || a.name.localeCompare(b.name, 'sv')).map((a) => asgDto(a, year, t)),
    allocations,
    lastChangeId: db.changes.at(-1)?.id ?? 0,
    applications: [...db.applications].sort((a, b) => svSort(a.name, b.name)).map(appRef),
    contacts: contactList(),
  }
}
const meDto = (u) =>
  u
    ? {
        id: u.id,
        userName: u.userName,
        displayName: u.displayName,
        role: u.role,
        mustChangePassword: u.mustChangePassword,
        resourceId: u.resourceId ?? null,
        resourceSlug: db.resources.find((r) => r.id === u.resourceId)?.slug ?? null,
        photoVersion: u.resourceId ? photoVersion(u.resourceId) : null,
        preferences: u.preferences ?? {},
        extraRoles: extraRolesOf(u),
      }
    : null
const userDto = (u) => ({ id: u.id, userName: u.userName, displayName: u.displayName, role: u.role, isActive: u.isActive, mustChangePassword: u.mustChangePassword, createdAt: u.createdAt, lastLoginAt: u.lastLoginAt, resourceId: u.resourceId ?? null, extraRoles: extraRolesOf(u) })

// ---------- Hjälpare för celler ----------
function cell(allocationId, year, month) {
  return db.months.find((m) => m.allocationId === allocationId && m.year === year && m.month === month)
}
function setHours(allocationId, year, month, hours, add = false) {
  let c = cell(allocationId, year, month)
  if (!c) {
    if (!hours) return
    c = { allocationId, year, month, hours: 0 }
    db.months.push(c)
  }
  c.hours = add ? c.hours + hours : hours
  c.updatedAt = nowIso()
  c.updatedBy = me()?.displayName ?? 'System'
}
const nameOf = (list, id) => list.find((x) => x.id === id)?.name ?? null

// ---------- Import (samma format som PlanningImport.cs) ----------
function parseImport(text) {
  const rows = []
  const errors = []
  if (!text?.trim()) return { rows, errors: ['Ingen data att importera.'] }
  const lines = text.replace(/\r\n?/g, '\n').split('\n')
  const sample = lines.slice(0, 20).join('\n')
  const delim = sample.includes('\t') ? '\t' : (sample.match(/;/g)?.length ?? 0) >= (sample.match(/,/g)?.length ?? 0) ? ';' : ','
  const split = (line) => {
    const out = []
    let cur = ''
    let q = false
    for (let i = 0; i < line.length; i++) {
      const ch = line[i]
      if (ch === '"') {
        if (q && line[i + 1] === '"') (cur += '"'), i++
        else q = !q
      } else if (ch === delim && !q) out.push(cur), (cur = '')
      else cur += ch
    }
    out.push(cur)
    return out
  }
  const mn = MONTHS.map((m) => m.toLowerCase())
  let cols = null
  lines.forEach((line, i) => {
    const cells = split(line)
    if (cells.every((c) => !c.trim())) return
    if (!cols) {
      const idx = cells.findIndex((c) => c.trim().toLowerCase() === 'resurs')
      if (idx >= 0) {
        cols = { months: new Array(12).fill(null) }
        cells.forEach((c, j) => {
          const h = c.trim().toLowerCase()
          if (h === 'resurs') cols.resource = j
          else if (h === 'tillhörighet' || h === 'team') cols.team = j
          else if (h === 'uppdrag') cols.assignment = j
          else if (/^(förvaltning|objekt|projekt)/.test(h)) cols.object = j
          else {
            const m = mn.findIndex((x) => h.startsWith(x))
            if (m >= 0 && h.length <= 9) cols.months[m] = j
          }
        })
        return
      }
      const s = cells.findIndex((c) => c.trim())
      cols = { resource: s, team: s + 1, assignment: s + 2, object: s + 3, months: MONTHS.map((_, m) => s + 4 + m) }
    }
    const get = (c) => (c !== undefined && c !== null && c < cells.length ? cells[c].trim() : '')
    const resource = get(cols.resource)
    const assignment = get(cols.assignment)
    if (!resource && !assignment) return
    if (!resource) return errors.push(`Rad ${i + 1}: resurs saknas.`)
    if (!assignment) return errors.push(`Rad ${i + 1}: uppdrag saknas för ${resource}.`)
    const hours = new Array(12).fill(0)
    let ok = true
    cols.months.forEach((c, m) => {
      const raw = get(c).replace(/\s| /g, '')
      if (!raw) return
      const v = Number(raw.replace(',', '.'))
      if (Number.isFinite(v) && v >= 0 && v <= 744) hours[m] = Math.round(v)
      else (errors.push(`Rad ${i + 1}: ogiltigt värde '${raw}' i ${MONTHS[m]}.`), (ok = false))
    })
    if (ok) rows.push({ resource, team: get(cols.team) || null, assignment, object: get(cols.object) || null, hours })
  })
  return { rows, errors }
}

// ---------- Routes ----------
const routes = []
const on = (method, pattern, fn) => routes.push({ method, re: new RegExp(`^${pattern.replace(/:id/g, '(\\d+)')}$`), fn })

on('GET', '/api/health', () => ({ status: 'ok' }))
on('GET', '/api/version', () => ({
  version: releaseNotes[0]?.version ?? '0.0.0',
  commit: null,
  buildDate: null,
  environment: 'Demo',
  startedAt,
}))
on('GET', '/api/releases', () => releaseNotes)

on('GET', '/api/auth/me', () => meDto(me()))
// SSO (v1.26) finns inte i demoläget.
on('GET', '/api/auth/config', () => ({ sso: false, ssoButton: null, ssoSignOut: false }))
on('POST', '/api/auth/login', (_, b) => {
  const u = db.users.find((x) => x.userName === String(b.userName ?? '').trim().toLowerCase() && x.isActive)
  if (!u || u.password !== b.password) fail('Fel användarnamn eller lösenord.', 401)
  u.lastLoginAt = nowIso()
  db.session = u.id
  return meDto(u)
})
on('POST', '/api/auth/logout', () => {
  db.session = null
  return null
})
on('POST', '/api/auth/password', (_, b) => {
  const u = requireRole('Lasare', 'Teammedlem', 'Planerare', 'Admin')
  if (u.password !== b.currentPassword) fail('Nuvarande lösenord stämmer inte.')
  if ((b.newPassword ?? '').length < 6) fail('Lösenordet måste vara minst 6 tecken.')
  u.password = b.newPassword
  u.mustChangePassword = false
  log('Användare', u.id, 'Ändrad', `${u.displayName} bytte lösenord`)
  return null
})
// Visningsval (sortering, gruppering m.m.) på kontot, som Services/UserPreferences.cs. Loggas inte.
on('PUT', '/api/auth/preferences', (_, b) => {
  const u = requireRole('Lasare', 'Teammedlem', 'Planerare', 'Admin')
  if (!b || typeof b !== 'object' || Array.isArray(b)) fail('Skicka valen som ett objekt.')
  const next = { ...(u.preferences ?? {}) }
  for (const [k, v] of Object.entries(b)) {
    if (!/^[a-z0-9][a-z0-9._-]{0,59}$/.test(k)) fail(`Ogiltigt namn på visningsval: ${k.slice(0, 40)}`)
    if (v === null) delete next[k]
    else next[k] = v
  }
  if (Object.keys(next).length > 50) fail('Högst 50 visningsval kan sparas.')
  if (JSON.stringify(next).length > 8000) fail('Visningsvalen är för stora för att sparas.')
  u.preferences = next
  return next
})
on('POST', '/api/demo/reset', () => {
  db = seed(new Date().getFullYear())
  return null
})

on('GET', '/api/planning', (q) => planning(Number(q.get('year')) || new Date().getFullYear()))
on('GET', '/api/settings', () => settingsDto())
on('GET', '/api/admin/sso', () => {
  requireRole('Admin')
  return {
    enabled: false, authority: null, clientId: null, secretSet: false,
    redirectUri: `${location.origin}/signin-oidc`, postLogoutRedirectUri: `${location.origin}/signout-callback-oidc`,
    buttonText: 'Logga in med SSO', signOutAtProvider: true, groupsClaim: 'groups',
    groups: { admin: null, planerare: null, teammedlem: null, lasare: null, utbildningssamordnare: null },
  }
})
on('PUT', '/api/settings', (_, b) => {
  admin()
  const s = db.settings
  const before = settingsDto()
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, Number(v)))
  if (clean(b.organizationName)) s.organizationName = b.organizationName.trim()
  if (b.standardCapacity != null) s.standardCapacity = clamp(b.standardCapacity, 0, 400)
  if (b.planningCeilingPercent != null) s.planningCeilingPercent = clamp(b.planningCeilingPercent, 10, 100)
  if (Array.isArray(b.monthFactors) && b.monthFactors.length === 12) s.monthFactors = b.monthFactors.map((f) => clamp(f || 0, 0, 2))
  for (const k of ['thresholdLow', 'thresholdHigh', 'thresholdCritical']) if (b[k] != null) s[k] = clamp(b[k], 0, 300)
  if (b.requireLoginToView != null) s.requireLoginToView = !!b.requireLoginToView
  if (b.changeLogRetentionMonths != null) s.changeLogRetentionMonths = clamp(b.changeLogRetentionMonths, 1, 120)
  if (b.autoWorkdays != null) s.autoWorkdays = !!b.autoWorkdays
  if (!(s.thresholdLow <= s.thresholdHigh && s.thresholdHigh <= s.thresholdCritical)) {
    Object.assign(s, before)
    fail('Tröskelvärdena måste vara i stigande ordning.')
  }
  log('Inställningar', 1, 'Ändrad', withDiff('Inställningar ändrades', diff(
    ['Standardkapacitet', before.standardCapacity, s.standardCapacity],
    ['Planeringstak %', before.planningCeilingPercent, s.planningCeilingPercent],
    ['Månadsfaktorer', before.monthFactors.join(' '), s.monthFactors.join(' ')],
    ['Räkna arbetsdagarna automatiskt', !!before.autoWorkdays, !!s.autoWorkdays],
    ['Trösklar', `${before.thresholdLow}/${before.thresholdHigh}/${before.thresholdCritical}`, `${s.thresholdLow}/${s.thresholdHigh}/${s.thresholdCritical}`],
  )))
  return settingsDto()
})

// Avvikande arbetsdagar (v1.35), samma som WorkdayEndpoints.cs men utan loggens detaljer.
const workdays = () => (db.workdays ??= { normalHours: 8, days: [] })
on('GET', '/api/workdays', () => JSON.parse(JSON.stringify(workdays())))
on('GET', '/api/workdays/:year/suggest', (_, __, year) => {
  admin()
  return suggestWorkdays(Number(year), workdays().normalHours)
})
on('PUT', '/api/workdays/:year', (_, b, year) => {
  admin()
  const y = String(year)
  const normal = Number(b.normalHours ?? workdays().normalHours)
  if (!(normal >= 1 && normal <= 12)) fail('En normal arbetsdag ska vara 1–12 timmar.')
  const days = (b.days ?? []).map((d) => {
    if (!d.date?.startsWith(`${y}-`)) fail(`${d.date} hör inte till ${y}.`)
    if (!isPlainWorkday(d.date)) fail(`${d.date} är redan ledig eller en helgdag.`)
    if (!(d.hours >= 0 && d.hours < normal)) fail(`${d.date}: timmarna ska vara 0 (klämdag) eller 1–${normal - 1}.`)
    return { date: d.date, hours: Number(d.hours), name: d.name?.trim() || (d.hours ? 'Förkortad arbetsdag' : 'Klämdag') }
  })
  const w = workdays()
  w.normalHours = normal
  w.days = [...w.days.filter((d) => !d.date.startsWith(`${y}-`)), ...days].sort((a, c) => a.date.localeCompare(c.date))
  setWorkdayExceptions(w)
  log('Avvikande arbetsdagar', Number(y), 'Ändrad', `Avvikande arbetsdagar ${y}: ${days.length} dagar`)
  return JSON.parse(JSON.stringify(w))
})

// Team
on('GET', '/api/teams', () => [...db.teams].sort((a, b) => a.sortOrder - b.sortOrder))
on('POST', '/api/teams', (_, b) => {
  admin()
  const name = clean(b.name) ?? fail('Teamet måste ha ett namn.')
  if (db.teams.some((t) => t.name === name)) fail(`Det finns redan ett team som heter ${name}.`, 409)
  const t = { id: nextId('teams'), name, lead: clean(b.lead), description: clean(b.description), color: b.color || '#4f6bed', sortOrder: b.sortOrder ?? db.teams.length + 1, isActive: b.isActive ?? true, links: [] }
  t.slug = uniqueSlug('team', slugify(name), 'team')
  db.teams.push(t)
  log('Team', t.id, 'Skapad', `Team ${t.name} skapades`)
  return t
})
on('PUT', '/api/teams/:id', (_, b, id) => {
  admin()
  const t = db.teams.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const name = clean(b.name) ?? fail('Teamet måste ha ett namn.')
  if (db.teams.some((x) => x.name === name && x.id !== id)) fail(`Det finns redan ett team som heter ${name}.`, 409)
  let d = diff(['Namn', t.name, name], ['Teamledare', t.lead, clean(b.lead)], ['Aktiv', t.isActive, b.isActive ?? t.isActive])
  const oldSlug = t.slug
  followRename('team', t, t.name, name)
  if (oldSlug !== t.slug) d += `${d ? ', ' : ''}adress: /team/${oldSlug} → /team/${t.slug}`
  Object.assign(t, { name, lead: clean(b.lead), description: clean(b.description), color: b.color || t.color, sortOrder: b.sortOrder ?? t.sortOrder, isActive: b.isActive ?? t.isActive })
  log('Team', id, 'Ändrad', withDiff(`Team ${t.name} ändrades`, d))
  return t
})
on('DELETE', '/api/teams/:id', (_, __, id) => {
  admin()
  const t = db.teams.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  db.teams = db.teams.filter((x) => x.id !== id)
  db.aliases = db.aliases.filter((a) => !(a.kind === 'team' && a.targetId === id))
  db.resources.forEach((r) => r.teamId === id && (r.teamId = null))
  db.applications.forEach((x) => x.teamId === id && (x.teamId = null))
  db.objects.forEach((o) => o.responsibleTeamId === id && (o.responsibleTeamId = null))
  log('Team', id, 'Borttagen', `Team ${t.name} togs bort (resurserna ligger kvar utan team)`)
  return null
})

// Resurser
function validResource(b) {
  if (!clean(b.name)) fail('Resursen måste ha ett namn.')
  if (b.employmentPercent != null && (b.employmentPercent < 0 || b.employmentPercent > 100)) fail('Sysselsättningsgraden måste vara 0–100 %.')
  if (b.capacityPerMonth != null && (b.capacityPerMonth < 0 || b.capacityPerMonth > 400)) fail('Kapaciteten måste vara 0–400 h/mån.')
  if (b.startDate && b.endDate && b.endDate < b.startDate) fail('Slutdatum kan inte vara före startdatum.')
}
const applyResource = (r, b) =>
  Object.assign(r, {
    name: b.name.trim(),
    teamId: b.teamId ?? null,
    role: clean(b.role),
    type: b.type ?? r.type ?? 'Intern',
    capacityPerMonth: b.capacityPerMonth ?? null,
    employmentPercent: b.employmentPercent ?? r.employmentPercent ?? 100,
    startDate: b.startDate || null,
    endDate: b.endDate || null,
    isActive: b.isActive ?? r.isActive ?? true,
    notes: clean(b.notes),
    sortOrder: b.sortOrder ?? r.sortOrder ?? db.resources.length + 1,
  })
on('GET', '/api/resources', (q) => db.resources.map((r) => resourceDto(r, Number(q.get('year')) || new Date().getFullYear())))
on('POST', '/api/resources', (_, b) => {
  admin()
  validResource(b)
  const periods = parsePeriods(b.employmentPeriods)
  const r = applyResource({ id: nextId('resources') }, b)
  r.employmentPeriods = periods
  r.slug = uniqueSlug('person', slugify(r.name), 'person')
  db.resources.push(r)
  log('Resurs', r.id, 'Skapad', `Resurs ${r.name} skapades${periods.length ? ` (sysselsättning: ${periods.map(periodLogText).join(', ')})` : ''}`, { resourceId: r.id })
  return resourceDto(r, new Date().getFullYear())
})
on('PUT', '/api/resources/:id', (_, b, id) => {
  admin()
  validResource(b)
  const r = db.resources.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  let d = diff(
    ['Namn', r.name, b.name.trim()],
    ['Team', nameOf(db.teams, r.teamId), nameOf(db.teams, b.teamId)],
    ['Roll', r.role, clean(b.role)],
    ['Kapacitet', r.capacityPerMonth, b.capacityPerMonth ?? null],
    ['Sysselsättning %', r.employmentPercent, b.employmentPercent ?? r.employmentPercent],
    ['Start', r.startDate, b.startDate || null],
    ['Slut', r.endDate, b.endDate || null],
    ['Aktiv', r.isActive, b.isActive ?? r.isActive],
  )
  const oldSlug = r.slug
  followRename('person', r, r.name, b.name.trim())
  if (oldSlug !== r.slug) d += `${d ? ', ' : ''}adress: /person/${oldSlug} → /person/${r.slug}`
  const periods = b.employmentPeriods == null ? null : parsePeriods(b.employmentPeriods)
  applyResource(r, b)
  const change = periods && replacePeriods(r, periods)
  if (change) d += `${d ? ', ' : ''}sysselsättning: ${change}`
  log('Resurs', id, 'Ändrad', withDiff(`Resurs ${r.name} ändrades`, d), { resourceId: id })
  return resourceDto(r, new Date().getFullYear())
})
// Sysselsättning i perioder (v1.15): planerare och admin. Listan ersätter alla perioder.
on('PUT', '/api/resources/:id/employment', (q, b, id) => {
  planner()
  const periods = parsePeriods(b.periods)
  const r = db.resources.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const change = replacePeriods(r, periods)
  if (change) log('Kapacitet', id, 'Ändrad', `${r.name}: sysselsättning ${change}`, { resourceId: id })
  return resourceDto(r, Number(q.get('year')) || new Date().getFullYear())
})
on('DELETE', '/api/resources/:id', (_, __, id) => {
  admin()
  const r = db.resources.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const ids = db.allocations.filter((a) => a.resourceId === id).map((a) => a.id)
  db.months = db.months.filter((m) => !ids.includes(m.allocationId))
  db.allocations = db.allocations.filter((a) => a.resourceId !== id)
  db.overrides = db.overrides.filter((o) => o.resourceId !== id)
  db.objects.forEach((o) => o.responsibleResourceId === id && (o.responsibleResourceId = null))
  db.resources = db.resources.filter((x) => x.id !== id)
  db.aliases = db.aliases.filter((a) => !(a.kind === 'person' && a.targetId === id))
  db.users.forEach((u) => u.resourceId === id && (u.resourceId = null))
  delete db.photos[id]
  log('Resurs', id, 'Borttagen', `Resurs ${r.name} togs bort${ids.length ? ` (${ids.length} uppdragsrader togs också bort)` : ''}`, { resourceId: id })
  return null
})
on('PUT', '/api/resources/:id/absences', (_, b, id) => {
  planner()
  if (b.month < 1 || b.month > 12) fail('Ogiltig månad.')
  const r = db.resources.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const label = `${MONTHS[b.month - 1]} ${b.year}`
  const existing = db.overrides.find((o) => o.resourceId === id && o.year === b.year && o.month === b.month)
  if (b.hours === null || b.hours === undefined) {
    if (!existing) return null
    db.overrides = db.overrides.filter((o) => o !== existing)
    log('Kapacitet', id, 'Borttagen', `${r.name}: avvikande kapacitet ${label} togs bort`, { resourceId: id })
  } else {
    const o = existing ?? (db.overrides.push({ resourceId: id, year: b.year, month: b.month }), db.overrides.at(-1))
    o.hours = Math.max(0, Math.min(744, Number(b.hours)))
    o.reason = clean(b.reason)
    log('Kapacitet', id, 'Ändrad', `${r.name}: kapacitet ${label} satt till ${o.hours} h${o.reason ? ` (${o.reason})` : ''}`, { resourceId: id })
  }
  return null
})

// Objekt
// Som ResponsibleErrorAsync: ansvarigt team eller ansvarig resurs (v1.36), aldrig båda.
function objectResponsible(b) {
  const responsibleTeamId = b.responsibleTeamId ?? null
  const responsibleResourceId = b.responsibleResourceId ?? null
  if (responsibleTeamId && responsibleResourceId) fail('Välj antingen ett ansvarigt team eller en ansvarig resurs, inte båda.')
  if (responsibleTeamId && !db.teams.some((t) => t.id === responsibleTeamId)) fail('Det ansvariga teamet finns inte.')
  if (responsibleResourceId && !db.resources.some((r) => r.id === responsibleResourceId)) fail('Den ansvariga resursen finns inte.')
  return { responsibleTeamId, responsibleResourceId }
}
const responsibleText = (x) =>
  x.responsibleTeamId ? `team ${db.teams.find((t) => t.id === x.responsibleTeamId)?.name}` : x.responsibleResourceId ? db.resources.find((r) => r.id === x.responsibleResourceId)?.name : null
on('GET', '/api/objects', () => [...db.objects].sort((a, b) => a.name.localeCompare(b.name, 'sv')))
on('POST', '/api/objects', (_, b) => {
  admin()
  const name = clean(b.name) ?? fail('Objektet måste ha ett namn.')
  if (db.objects.some((o) => o.name === name)) fail(`Det finns redan ett objekt som heter ${name}.`, 409)
  const timeCode = baseCode(b.timeCode, null)
  const resp = objectResponsible(b)
  const o = { id: nextId('objects'), name, type: b.type ?? 'Forvaltning', owner: clean(b.owner), budgetHoursPerYear: b.budgetHoursPerYear ?? null, description: clean(b.description), color: b.color || '#0f9d8a', isActive: b.isActive ?? true, timeCode, ...resp }
  db.objects.push(o)
  log('Objekt', o.id, 'Skapad', `${o.type === 'Projekt' ? 'Projekt' : 'Förvaltningsobjekt'} ${o.name} skapades${timeCode ? ` (grund-tidkod ${timeCode.text})` : ''}${responsibleText(o) ? `, ansvarig ${responsibleText(o)}` : ''}`)
  return o
})
on('PUT', '/api/objects/:id', (_, b, id) => {
  admin()
  const o = db.objects.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const name = clean(b.name) ?? fail('Objektet måste ha ett namn.')
  if (db.objects.some((x) => x.name === name && x.id !== id)) fail(`Det finns redan ett objekt som heter ${name}.`, 409)
  const timeCode = baseCode(b.timeCode, o.timeCode)
  const resp = objectResponsible(b)
  let d = diff(['Namn', o.name, name], ['Ägare', o.owner, clean(b.owner)], ['Ansvarig', responsibleText(o), responsibleText(resp)], ['Budget h/år', o.budgetHoursPerYear, b.budgetHoursPerYear ?? null], ['Grund-tidkod', o.timeCode?.text ?? null, timeCode?.text ?? null], ['Aktiv', o.isActive, b.isActive ?? o.isActive])
  if ((o.timeCode?.description ?? null) !== (timeCode?.description ?? null)) d = [d, 'anteckningen om grund-tidkoden ändrades'].filter(Boolean).join(', ')
  Object.assign(o, { name, type: b.type ?? o.type, owner: clean(b.owner), budgetHoursPerYear: b.budgetHoursPerYear ?? null, description: clean(b.description), color: b.color || o.color, isActive: b.isActive ?? o.isActive, timeCode, ...resp })
  log('Objekt', id, 'Ändrad', withDiff(`${o.name} ändrades`, d))
  return o
})
on('DELETE', '/api/objects/:id', (_, __, id) => {
  admin()
  const o = db.objects.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  db.objects = db.objects.filter((x) => x.id !== id)
  db.assignments.forEach((a) => a.objectId === id && (a.objectId = null))
  db.applications.forEach((x) => x.objectId === id && (x.objectId = null))
  log('Objekt', id, 'Borttagen', `${o.name} togs bort (uppdragen ligger kvar utan objekt)`)
  return null
})

// Uppdrag
function validAssignment(b) {
  if (!clean(b.name)) fail('Uppdraget måste ha ett namn.')
  if (b.estimatedHours != null && (b.estimatedHours < 0 || b.estimatedHours > 1e6)) fail('Ogiltigt estimat.')
  if (b.startDate && b.endDate && b.endDate < b.startDate) fail('Slutdatum kan inte vara före startdatum.')
}
const applyAssignment = (a, b) =>
  Object.assign(a, {
    name: b.name.trim(),
    objectId: b.objectId ?? null,
    estimatedHours: b.estimatedHours ?? a.estimatedHours ?? 0,
    startDate: b.startDate || null,
    endDate: b.endDate || null,
    requester: clean(b.requester),
    responsible: clean(b.responsible),
    description: clean(b.description),
  })
on('GET', '/api/assignments', () => [...db.assignments].sort((a, b) => a.priority - b.priority).map((a) => asgDto(a, 0)))
on('POST', '/api/assignments', (_, b) => {
  planner()
  validAssignment(b)
  const codes = b.timeCodes ? cleanCodes(b.timeCodes) : null
  const appIds = b.applicationIds ? checkAppIds(b.applicationIds) : null
  const a = applyAssignment({ id: nextId('assignments'), createdAt: nowIso(), timeCodes: [] }, b)
  if (codes) setCodes(a, codes)
  if (appIds) linkApps(a, appIds)
  a.status = b.status ?? 'Backlogg'
  a.priority = b.priority ?? Math.max(0, ...db.assignments.map((x) => x.priority)) + 1
  db.assignments.push(a)
  const extra = a.timeCodes.length ? `, tidkod ${describeCodes(a.timeCodes)}` : ''
  log('Uppdrag', a.id, 'Skapad', `Uppdrag ${a.name} skapades (${a.estimatedHours} h, ${STATUS[a.status]}${extra})`, { assignmentId: a.id })
  return asgDto(a, 0)
})
on('PUT', '/api/assignments/order', (_, ids) => {
  planner()
  const byId = new Map(db.assignments.map((a) => [a.id, a]))
  let moved = false
  ids.forEach((id, i) => {
    const a = byId.get(id)
    if (a) (moved ||= a.priority !== i + 1), (a.priority = i + 1)
  })
  db.assignments.filter((a) => !ids.includes(a.id)).sort((a, b) => a.priority - b.priority).forEach((a, i) => (a.priority = ids.length + i + 1))
  if (moved) log('Backlogg', null, 'Omprioriterad', `Backloggen omprioriterades. Topp 3: ${ids.slice(0, 3).map((id) => byId.get(id)?.name).filter(Boolean).join(', ')}`)
  return null
})
on('PUT', '/api/assignments/:id', (_, b, id) => {
  planner()
  validAssignment(b)
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const status = b.status ?? a.status
  const oldCodes = describeCodes(a.timeCodes)
  const oldNotes = codeNotes(a.timeCodes)
  const oldApps = appNamesOf(id)
  if (b.timeCodes) setCodes(a, cleanCodes(b.timeCodes))
  if (b.applicationIds) linkApps(a, checkAppIds(b.applicationIds))
  let d = diff(
    ['Namn', a.name, b.name.trim()],
    ['Objekt', nameOf(db.objects, a.objectId), nameOf(db.objects, b.objectId)],
    ['Estimat', a.estimatedHours, b.estimatedHours ?? a.estimatedHours],
    ['Status', STATUS[a.status], STATUS[status]],
    ['Beställare', a.requester, clean(b.requester)],
    ['Tidkoder', oldCodes, describeCodes(a.timeCodes)],
    ['Applikationer', oldApps, appNamesOf(id)],
  )
  // Beskrivningarna kan vara långa, så loggen säger bara att de ändrats.
  if (oldNotes !== codeNotes(a.timeCodes)) d = [d, 'anteckningen om en tidkod ändrades'].filter(Boolean).join(', ')
  applyAssignment(a, b)
  a.status = status
  a.priority = b.priority ?? a.priority
  log('Uppdrag', id, 'Ändrad', withDiff(`Uppdrag ${a.name} ändrades`, d), { assignmentId: id })
  return asgDto(a, 0)
})
on('DELETE', '/api/assignments/:id', (_, __, id) => {
  planner()
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const ids = db.allocations.filter((x) => x.assignmentId === id).map((x) => x.id)
  db.months = db.months.filter((m) => !ids.includes(m.allocationId))
  db.allocations = db.allocations.filter((x) => x.assignmentId !== id)
  db.assignments = db.assignments.filter((x) => x.id !== id)
  db.applications.forEach((x) => (x.assignmentIds = x.assignmentIds.filter((aid) => aid !== id)))
  log('Uppdrag', id, 'Borttagen', `Uppdrag ${a.name} togs bort${ids.length ? ` (${ids.length} resursrader togs också bort)` : ''}`, { assignmentId: id })
  return null
})

// Allokeringar
on('POST', '/api/allocations', (_, b) => {
  planner()
  const r = db.resources.find((x) => x.id === b.resourceId)
  const a = db.assignments.find((x) => x.id === b.assignmentId)
  if (!r || !a) fail('Resursen eller uppdraget finns inte.', 404)
  const year = b.year ?? new Date().getFullYear()
  let al = db.allocations.find((x) => x.resourceId === r.id && x.assignmentId === a.id)
  const isNew = !al
  if (!al) db.allocations.push((al = { id: nextId('allocations'), resourceId: r.id, assignmentId: a.id, note: clean(b.note), createdAt: nowIso() }))
  let total = 0
  ;(b.hours ?? []).slice(0, 12).forEach((h, i) => {
    h = Math.max(0, Math.min(744, Number(h) || 0))
    if (h) setHours(al.id, year, i + 1, h, true), (total += h)
  })
  let note = ''
  if (a.status === 'Backlogg') (a.status = 'Planerad'), (note = ' – uppdraget flyttades från backloggen till Planerad')
  log('Allokering', null, isNew ? 'Tilldelad' : 'Ändrad', `${a.name} tilldelades ${r.name}${total ? ` (${total} h ${year})` : ''}${note}`, { resourceId: r.id, assignmentId: a.id })
  return allocDto(al, year)
})
on('PUT', '/api/allocations/cells', (_, b) => {
  planner()
  const year = b.year
  if ((b.cells ?? []).some((c) => c.month < 1 || c.month > 12)) fail('Ogiltig månad.')
  if ((b.cells ?? []).some((c) => c.hours < 0 || c.hours > 744)) fail('Timmar måste vara mellan 0 och 744.')
  const conflicts = []
  const changes = new Map()
  for (const c of b.cells ?? []) {
    const al = db.allocations.find((x) => x.id === c.allocationId)
    if (!al) continue
    const existing = cell(al.id, year, c.month)
    const current = existing?.hours ?? 0
    if (!b.force && c.expected != null && c.expected !== current && current !== c.hours) {
      conflicts.push({ allocationId: al.id, month: c.month, current, attempted: c.hours, changedBy: existing?.updatedBy ?? null, changedAt: existing?.updatedAt ?? null })
      continue
    }
    if (current === c.hours) continue
    setHours(al.id, year, c.month, c.hours)
    if (!changes.has(al.id)) changes.set(al.id, [])
    changes.get(al.id).push(`${MONTHS[c.month - 1]} ${current}→${c.hours}`)
  }
  for (const [id, list] of changes) {
    const al = db.allocations.find((x) => x.id === id)
    const a = db.assignments.find((x) => x.id === al.assignmentId)
    if (a?.status === 'Backlogg') a.status = 'Planerad'
    log('Allokering', id, 'Ändrad', `${nameOf(db.resources, al.resourceId)} · ${a?.name} (${year}): ${list.join(', ')}`, { resourceId: al.resourceId, assignmentId: al.assignmentId })
  }
  const ids = [...new Set((b.cells ?? []).map((c) => c.allocationId))]
  return { updated: ids.map((id) => db.allocations.find((x) => x.id === id)).filter(Boolean).map((al) => allocDto(al, year)), conflicts }
})
on('PUT', '/api/allocations/:id/move', (_, b, id) => {
  planner()
  const src = db.allocations.find((x) => x.id === id)
  const target = db.resources.find((x) => x.id === b.resourceId)
  if (!src || !target) fail('Hittades inte.', 404)
  if (src.resourceId === target.id) return { id }
  const from = nameOf(db.resources, src.resourceId)
  const existing = db.allocations.find((x) => x.resourceId === target.id && x.assignmentId === src.assignmentId)
  let resultId = src.id
  if (!existing) src.resourceId = target.id
  else {
    for (const m of db.months.filter((x) => x.allocationId === src.id)) setHours(existing.id, m.year, m.month, m.hours, true)
    db.months = db.months.filter((x) => x.allocationId !== src.id)
    db.allocations = db.allocations.filter((x) => x !== src)
    resultId = existing.id
  }
  log('Allokering', resultId, 'Flyttad', `${nameOf(db.assignments, src.assignmentId)} flyttades från ${from} till ${target.name}${existing ? ' (timmarna slogs ihop med befintlig rad)' : ''}`, { resourceId: target.id, assignmentId: src.assignmentId })
  return { id: resultId }
})
on('PUT', '/api/allocations/:id/note', (_, b, id) => {
  planner()
  const al = db.allocations.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  al.note = clean(b.note)
  log('Allokering', id, 'Ändrad', `${nameOf(db.resources, al.resourceId)} · ${nameOf(db.assignments, al.assignmentId)}: kommentar ändrad`, { resourceId: al.resourceId, assignmentId: al.assignmentId })
  return null
})
on('DELETE', '/api/allocations/:id', (_, __, id) => {
  planner()
  const al = db.allocations.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const hours = db.months.filter((m) => m.allocationId === id).reduce((s, m) => s + m.hours, 0)
  db.months = db.months.filter((m) => m.allocationId !== id)
  db.allocations = db.allocations.filter((x) => x.id !== id)
  log('Allokering', id, 'Borttagen', `${nameOf(db.assignments, al.assignmentId)} togs bort från ${nameOf(db.resources, al.resourceId)}${hours ? ` (${hours} h totalt)` : ''}`, { resourceId: al.resourceId, assignmentId: al.assignmentId })
  return null
})
on('POST', '/api/allocations/copy-year', (_, b) => {
  planner()
  if (b.fromYear === b.toYear) fail('Välj två olika år.')
  const src = db.months.filter((m) => m.year === b.fromYear && m.hours > 0)
  if (db.months.some((m) => m.year === b.toYear && m.hours > 0) && !b.overwrite)
    fail(`${b.toYear} har redan planerade timmar. Välj att skriva över om du vill fortsätta.`, 409)
  db.months = db.months.filter((m) => m.year !== b.toYear)
  src.forEach((m) => db.months.push({ ...m, year: b.toYear, updatedAt: nowIso(), updatedBy: me()?.displayName }))
  const copied = src.reduce((s, m) => s + m.hours, 0)
  log('Planering', null, 'Kopierad', `Planen för ${b.fromYear} kopierades till ${b.toYear} (${copied} h)`)
  return { copiedHours: copied }
})

// Ändringslogg
on('GET', '/api/changes', (q) => {
  let list = [...db.changes].reverse().filter(cpVisible)
  const before = Number(q.get('before'))
  if (before) list = list.filter((c) => c.id < before)
  if (q.get('entityType')) list = list.filter((c) => c.entityType === q.get('entityType'))
  if (q.get('resourceId')) list = list.filter((c) => c.resourceId === Number(q.get('resourceId')))
  if (q.get('assignmentId')) list = list.filter((c) => c.assignmentId === Number(q.get('assignmentId')))
  const term = q.get('q')?.trim().toLowerCase()
  if (term) list = list.filter((c) => `${c.summary} ${c.user}`.toLowerCase().includes(term))
  return list.slice(0, Math.min(500, Number(q.get('take')) || 50))
})
on('GET', '/api/changes/latest', () => {
  const c = db.changes.filter(cpVisible).at(-1)
  if (!c) return null
  // Utan inloggning bara att något har ändrats (v1.39.5).
  return me() ? { id: c.id, timestamp: c.timestamp, user: c.user, summary: c.summary, entityType: c.entityType } : { id: c.id, timestamp: c.timestamp }
})

// Användare
on('GET', '/api/users', () => (admin(), [...db.users].sort((a, b) => a.displayName.localeCompare(b.displayName, 'sv')).map(userDto)))
on('POST', '/api/users', (_, b) => {
  admin()
  const userName = String(b.userName ?? '').trim().toLowerCase()
  if (userName.length < 2) fail('Användarnamnet måste vara minst 2 tecken.')
  if ((b.password ?? '').length < 6) fail('Lösenordet måste vara minst 6 tecken.')
  if (db.users.some((u) => u.userName === userName)) fail(`Användarnamnet ${userName} är upptaget.`, 409)
  const role = b.role ?? 'Lasare'
  const { roles: extraRoles, error } = validateExtraRoles(b.extraRoles)
  if (error) fail(error)
  const resourceId = b.resourceId > 0 ? b.resourceId : null
  validateResourceLink(null, resourceId, role)
  const u = { id: nextId('users'), userName, displayName: clean(b.displayName) ?? userName, role, extraRoles, isActive: b.isActive ?? true, mustChangePassword: b.mustChangePassword ?? true, password: b.password, createdAt: nowIso(), lastLoginAt: null, resourceId }
  db.users.push(u)
  const rn = nameOf(db.resources, resourceId)
  log('Användare', u.id, 'Skapad', `Användare ${u.displayName} (${roleLabel(u, ROLES)}) skapades${rn ? `, kopplad till ${rn}` : ''}`, { resourceId })
  return userDto(u)
})
on('PUT', '/api/users/:id', (_, b, id) => {
  admin()
  const u = db.users.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const role = b.role ?? u.role
  const active = b.isActive ?? u.isActive
  if (u.role === 'Admin' && (role !== 'Admin' || !active) && db.users.filter((x) => x.role === 'Admin' && x.isActive).length <= 1)
    fail('Det måste finnas minst en aktiv admin.')
  if (b.password && b.password.length < 6) fail('Lösenordet måste vara minst 6 tecken.')
  // Tilläggsroller: null eller utelämnat = oförändrade, [] = inga.
  const oldExtra = extraRolesOf(u)
  let newExtra = oldExtra
  if (b.extraRoles != null) {
    const { roles, error } = validateExtraRoles(b.extraRoles)
    if (error) fail(error)
    newExtra = roles
  }
  const resourceId = b.resourceId === undefined || b.resourceId === null ? (u.resourceId ?? null) : b.resourceId === 0 ? null : b.resourceId
  validateResourceLink(u.id, resourceId, role)
  const d = diff(
    ['Namn', u.displayName, clean(b.displayName) ?? u.displayName],
    ['Roll', ROLES[u.role], ROLES[role]],
    ['Aktiv', u.isActive, active],
    ['Kopplad resurs', nameOf(db.resources, u.resourceId), nameOf(db.resources, resourceId)],
  )
  const roleChanges = extraRoleChanges(oldExtra, newExtra)
  Object.assign(u, { displayName: clean(b.displayName) ?? u.displayName, role, extraRoles: newExtra, isActive: active, mustChangePassword: b.mustChangePassword ?? u.mustChangePassword, resourceId })
  if (b.password) u.password = b.password
  const changes = [d + (b.password ? `${d ? ', ' : ''}lösenord återställt` : ''), ...roleChanges].filter(Boolean).join(', ')
  // Bara tilläggsroller: "Anna Svensson fick tilläggsrollen Utbildningssamordnare".
  log('Användare', id, 'Ändrad', !d && !b.password && roleChanges.length ? `${u.displayName} ${roleChanges.join(' och ')}` : withDiff(`Användare ${u.displayName} ändrades`, changes))
  return userDto(u)
})
on('DELETE', '/api/users/:id', (_, __, id) => {
  const current = admin()
  const u = db.users.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  if (current.id === id) fail('Du kan inte ta bort dig själv.')
  if (u.role === 'Admin' && db.users.filter((x) => x.role === 'Admin' && x.isActive).length <= 1) fail('Det måste finnas minst en aktiv admin.')
  db.users = db.users.filter((x) => x.id !== id)
  log('Användare', id, 'Borttagen', `Användare ${u.displayName} togs bort`)
  return null
})

// Import
on('POST', '/api/import/planning', (_, b) => {
  admin()
  const { rows, errors } = parseImport(b.text)
  const result = { rows: rows.length, cells: 0, hours: 0, newTeams: [], newResources: [], newObjects: [], newAssignments: [], errors, applied: !b.dryRun }
  if (!rows.length) return { ...result, errors: errors.length ? errors : ['Inga rader hittades.'], applied: false }
  const snapshot = JSON.stringify(db)
  const same = (a, x) => a.trim().toLowerCase() === String(x ?? '').trim().toLowerCase()
  const sums = new Map()
  for (const row of rows) {
    let team = null
    if (row.team) {
      team = db.teams.find((t) => same(t.name, row.team))
      if (!team) db.teams.push((team = { id: nextId('teams'), name: row.team, color: '#4f6bed', sortOrder: db.teams.length + 1, isActive: true })), result.newTeams.push(row.team)
    }
    let r = db.resources.find((x) => same(x.name, row.resource))
    if (!r) db.resources.push((r = applyResource({ id: nextId('resources') }, { name: row.resource, teamId: team?.id ?? null }))), result.newResources.push(row.resource)
    let o = null
    if (row.object) {
      o = db.objects.find((x) => same(x.name, row.object))
      if (!o) db.objects.push((o = { id: nextId('objects'), name: row.object, type: /^projekt/i.test(row.object) ? 'Projekt' : 'Forvaltning', color: '#0f9d8a', isActive: true })), result.newObjects.push(row.object)
    }
    let a = db.assignments.find((x) => same(x.name, row.assignment) && (!o || x.objectId === o.id))
    if (!a) {
      a = { id: nextId('assignments'), name: row.assignment, objectId: o?.id ?? null, estimatedHours: 0, status: 'Pagaende', priority: Math.max(0, ...db.assignments.map((x) => x.priority)) + 1, createdAt: nowIso(), timeCodes: [], _new: true }
      db.assignments.push(a)
      result.newAssignments.push(row.assignment + (o ? ` (${o.name})` : ''))
    }
    const k = `${r.id}:${a.id}`
    if (!sums.has(k)) sums.set(k, { r, a, h: new Array(12).fill(0) })
    row.hours.forEach((h, m) => (sums.get(k).h[m] += h))
  }
  for (const { r, a, h } of sums.values()) {
    let al = db.allocations.find((x) => x.resourceId === r.id && x.assignmentId === a.id)
    if (!al) db.allocations.push((al = { id: nextId('allocations'), resourceId: r.id, assignmentId: a.id, createdAt: nowIso() }))
    h.forEach((v, m) => {
      if ((cell(al.id, b.year, m + 1)?.hours ?? 0) !== v) (result.cells++, setHours(al.id, b.year, m + 1, v))
    })
    result.hours += h.reduce((s, v) => s + v, 0)
    if (a._new) a.estimatedHours += h.reduce((s, v) => s + v, 0)
  }
  db.assignments.forEach((a) => delete a._new)
  if (b.dryRun) {
    db = JSON.parse(snapshot)
    return result
  }
  log('Import', null, 'Importerad', `Import ${b.year}: ${rows.length} rader, ${result.cells} celler, ${result.hours} h. Nya: ${result.newResources.length} resurser, ${result.newTeams.length} team, ${result.newObjects.length} objekt, ${result.newAssignments.length} uppdrag`)
  return result
})

// ---------- Teamsidor, personsidor och sök (samma regler som PageEndpoints.cs och Search.cs) ----------
const TEAM_SECTIONS = ['belaggning', 'uppdrag', 'kompetenser', 'om-oss', 'applikationer', 'teknik', 'onskemal', 'lankar', 'bestall']
// Teamledaren (kontot som valts på teamet) ändrar sitt teams sida, som Endpoints/PageEndpoints.cs (v1.40).
const canEditTeam = (t) => isPlanner() || (!!me() && t.leadUserId === me().id)
const PERSON_SECTIONS = ['uppdrag', 'belaggning', 'kompetenser', 'andringar']
const isSlug = (s) => /^[a-z0-9]+(-[a-z0-9]+)*$/.test(s ?? '') && s.length <= 60
const isLinkUrl = (u) => /^(https?:\/\/[^\s]+|mailto:[^\s]+)$/i.test(u ?? '') && u.length <= 500
// Länkar från ett formulär (team- och personsidor), som ParseLinks i PageEndpoints.cs.
function parseLinks(list, max) {
  const links = []
  for (const l of list ?? []) {
    let label = (l.label ?? '').trim()
    const url = (l.url ?? '').trim()
    if (!label && !url) continue
    if (!label) label = url
    if (label.length > 80) fail('Länktexten får vara högst 80 tecken.')
    if (!isLinkUrl(url)) fail(`Länken "${label}" behöver en adress som börjar med https://, http:// eller mailto:.`)
    links.push({ label, url })
  }
  if (links.length > max) fail(`Högst ${max} länkar.`)
  return links
}
const linkDtos = (links) => (links ?? []).map((l, i) => ({ id: i + 1, label: l.label, url: l.url }))
const listOf = (kind) => (kind === 'team' ? db.teams : kind === 'app' ? db.applications : db.resources)

// Demodata från före v1.7 saknar adresser, länkar och bilder.
function migrate(d) {
  if (!d) return null
  d.aliases ??= []
  d.photos ??= {}
  for (const [kind, list] of [['team', d.teams], ['person', d.resources]]) {
    const taken = new Set([...list.map((x) => x.slug).filter(Boolean), ...d.aliases.filter((a) => a.kind === kind).map((a) => a.slug)])
    for (const x of list) {
      if (x.slug) continue
      x.slug = uniqueFrom(taken, slugify(x.name), kind)
      taken.add(x.slug)
    }
  }
  d.teams.forEach((t) => (t.links ??= []))
  // Teammedlemmen kalle finns i demodata från v1.7.
  const kalle = d.resources.find((r) => r.name === 'Kalle Anka')
  if (kalle && !d.users.some((u) => u.userName === 'kalle') && !d.users.some((u) => u.resourceId === kalle.id)) {
    d.seq.users = Math.max(d.seq.users ?? 0, ...d.users.map((u) => u.id)) + 1
    d.users.push({ id: d.seq.users, userName: 'kalle', displayName: 'Kalle Anka', role: 'Teammedlem', isActive: true, mustChangePassword: false, password: 'kalle', createdAt: new Date().toISOString(), lastLoginAt: null, resourceId: kalle.id })
  }
  // Demodata från före v1.11 saknar förslag.
  d.feedback ??= seedFeedback(d)
  // Demodata från före v1.14 saknar kontaktregistret.
  d.contacts ??= seedContacts(d)
  // Demodata från före v1.16 saknar kompetenskatalogen.
  if (!d.skillCatalog) seedSkills(d)
  // Par med liknande namn som markerats som olika (v1.16.1).
  d.skillDistinct ??= []
  // Demodata från före v1.17 saknar fokusområden.
  if (!d.focusAreas) seedFocus(d)
  // Demodata från före v1.19 saknar kompetensmatrisen.
  if (!d.cmNodes) seedCompetency(d)
  // Demodata från före v1.20 saknar kompetensplanerna.
  if (!d.cpPeriods) seedCompetencyPlans(d)
  // Demodata från före v1.21 saknar kursintresse, prioriteter på nyckelkompetenserna och Annas och Lisas planer.
  if (!d.cmInterests) seedInsights(d)
  // Demodata från före v1.8 saknar tidkoder och applikationsregistret.
  if (!d.appFields) seedRegister(d)
  // Demodata från före v1.9 saknar livscykel på fältvärdena.
  else if (!d.appFields.some((f) => f.options.some((o) => 'lifecycle' in o))) seedLifecycle(d)
  // Demodata från före v1.24 saknar kopplingarna till endoflife.date.
  if (d.appFields && !d.eolSeeded) seedEol(d)
  // Demodata från före v1.31: Ramverk får flera värden, som i migreringen.
  if (d.appFields && !d.appFields.some((f) => 'multiple' in f)) for (const f of d.appFields) f.multiple = f.name === 'Ramverk' && f.type === 'Lista'
  // Demodata från före v1.37 saknar kompetensbehov.
  if (d.skillCatalog && !d.needsSeeded) seedNeeds(d)
  return d
}
function uniqueFrom(taken, base, fallback) {
  const b = base || fallback
  let c = b
  for (let i = 2; taken.has(c); i++) c = `${b}-${i}`
  return c
}
const takenSlugs = (kind) => new Set([...listOf(kind).map((x) => x.slug), ...db.aliases.filter((a) => a.kind === kind).map((a) => a.slug)])
const uniqueSlug = (kind, base, fallback) => uniqueFrom(takenSlugs(kind), base, fallback)

function resolveSlug(kind, raw) {
  const slug = String(raw ?? '').trim().toLowerCase()
  const hit = listOf(kind).find((x) => x.slug === slug)
  if (hit) return hit
  const alias = db.aliases.find((a) => a.kind === kind && a.slug === slug)
  if (alias) return listOf(kind).find((x) => x.id === alias.targetId) ?? null
  return /^\d+$/.test(slug) ? (listOf(kind).find((x) => x.id === Number(slug)) ?? null) : null
}
// Ny adress: den gamla blir ett alias så att gamla länkar fortsätter att fungera.
function changeSlug(kind, entity, slug) {
  if (!slug || slug === entity.slug) return
  db.aliases = db.aliases.filter((a) => !(a.kind === kind && a.slug === slug))
  if (entity.slug) db.aliases.push({ kind, slug: entity.slug, targetId: entity.id })
  entity.slug = slug
}
// Adressen följer med vid namnbyte om den var automatisk.
function followRename(kind, entity, oldName, newName) {
  if (oldName === newName || !entity.slug) return
  const auto = slugify(oldName)
  if (entity.slug !== auto && !new RegExp(`^${auto}-\\d+$`).test(entity.slug)) return
  const taken = takenSlugs(kind)
  taken.delete(entity.slug)
  const next = uniqueFrom(taken, slugify(newName), kind)
  changeSlug(kind, entity, next)
}

function validateResourceLink(userId, resourceId, role) {
  if (resourceId) {
    if (!db.resources.some((r) => r.id === resourceId)) fail('Resursen finns inte.')
    const other = db.users.find((u) => u.resourceId === resourceId && u.id !== userId)
    if (other) fail(`Resursen är redan kopplad till kontot ${other.userName}.`, 409)
  } else if (role === 'Teammedlem') fail('En teammedlem måste vara kopplad till en resurs.')
}

const photoVersion = (id) => (db.photos[id] ? new Date(db.photos[id].updatedAt).getTime() : null)
const isPlanner = () => ['Planerare', 'Admin'].includes(me()?.role)
function canEditPerson(id) {
  const u = me()
  if (!u) return false
  if (u.role === 'Admin') return true
  return u.resourceId === id && ['Teammedlem', 'Planerare'].includes(u.role)
}
const splitSkills = (s) => (s ?? '').split('\n').map((x) => x.trim()).filter(Boolean)
const parseSections = (stored, known) => [...new Set((stored ?? '').split(',').map((x) => x.trim()).filter((x) => known.includes(x)))]
function joinSections(hidden, known) {
  const unknown = (hidden ?? []).find((h) => !known.includes(String(h).trim().toLowerCase()))
  if (unknown) fail(`Okänd del av sidan: ${unknown}.`)
  const list = [...new Set((hidden ?? []).map((h) => String(h).trim().toLowerCase()))]
  return list.length ? list.join(',') : null
}
const currentStatus = (r) => (!r.status || (r.statusUntil && new Date(r.statusUntil) <= new Date()) ? null : r.status)

function upcoming(n = 3) {
  const now = new Date()
  return Array.from({ length: n }, (_, i) => {
    const d = new Date(now.getFullYear(), now.getMonth() + i, 1)
    return { year: d.getFullYear(), month: d.getMonth() + 1 }
  })
}
const yearMonths = (y) => MONTHS.map((_, i) => ({ year: y, month: i + 1 }))
function loadWindow(resources, months) {
  const zeros = () => new Array(months.length).fill(0)
  const caps = new Map()
  const capOf = (r, y) => {
    const k = `${r.id}:${y}`
    if (!caps.has(k)) caps.set(k, capacity(r, y))
    return caps.get(k)
  }
  const capacityBy = new Map(resources.map((r) => [r.id, months.map((m) => capOf(r, m.year)[m.month - 1])]))
  const ids = new Set(resources.map((r) => r.id))
  const allocById = new Map(db.allocations.map((a) => [a.id, a]))
  const index = new Map(months.map((m, i) => [`${m.year}-${m.month}`, i]))
  const allocated = new Map()
  const byAsg = new Map()
  for (const c of db.months) {
    const i = index.get(`${c.year}-${c.month}`)
    const a = allocById.get(c.allocationId)
    if (i === undefined || !c.hours || !a || !ids.has(a.resourceId)) continue
    if (!allocated.has(a.resourceId)) allocated.set(a.resourceId, zeros())
    allocated.get(a.resourceId)[i] += c.hours
    const k = `${a.resourceId}:${a.assignmentId}`
    if (!byAsg.has(k)) byAsg.set(k, zeros())
    byAsg.get(k)[i] += c.hours
  }
  return {
    months,
    capacityOf: (id) => capacityBy.get(id) ?? zeros(),
    allocatedOf: (id) => allocated.get(id) ?? zeros(),
    byAsg: (rid, aid) => byAsg.get(`${rid}:${aid}`) ?? null,
    hasAsg: (rid, aid) => byAsg.has(`${rid}:${aid}`),
  }
}
const sumRows = (rows, n) => rows.reduce((acc, r) => acc.map((v, i) => v + r[i]), new Array(n).fill(0))
const total = (a) => a.reduce((s, v) => s + v, 0)
function leadOf(team) {
  if (!team.lead?.trim()) return null
  const name = team.lead.trim().toLowerCase()
  return db.resources.filter((r) => r.name.trim().toLowerCase() === name).sort((a, b) => (b.teamId === team.id) - (a.teamId === team.id) || b.isActive - a.isActive)[0] ?? null
}
const personRef = (r) => (r ? { id: r.id, name: r.name, slug: r.slug, photoVersion: photoVersion(r.id) } : null)
function lastEdit(entityType, id) {
  const c = [...db.changes].reverse().find((x) => x.entityType === entityType && x.entityId === id)
  return c ? { user: c.user, timestamp: c.timestamp } : null
}
const byOrder = (a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'sv')

on('GET', '/api/teams/pages', () => {
  const teams = db.teams.filter((t) => isPlanner() || t.isActive).sort(byOrder)
  const members = db.resources.filter((r) => r.isActive && r.teamId)
  const w = loadWindow(members, upcoming())
  return teams.map((t) => {
    const own = members.filter((r) => r.teamId === t.id)
    const show = !parseSections(t.hiddenSections, TEAM_SECTIONS).includes('belaggning')
    const asgs = new Set(db.allocations.filter((a) => own.some((r) => r.id === a.resourceId) && total(w.byAsg(a.resourceId, a.assignmentId) ?? [0]) > 0).map((a) => a.assignmentId))
    return {
      id: t.id, name: t.name, slug: t.slug, lead: t.lead ?? null, leadPerson: personRef(leadOf(t)), description: t.description ?? null,
      color: t.color, isActive: t.isActive, sortOrder: t.sortOrder, people: own.length, assignments: asgs.size, months: w.months,
      allocated: show ? sumRows(own.map((r) => w.allocatedOf(r.id)), 3) : null,
      capacity: show ? sumRows(own.map((r) => w.capacityOf(r.id)), 3) : null,
    }
  })
})

on('GET', '/api/teams/page/([^/]+)', (_, __, slug) => {
  const t = resolveSlug('team', slug)
  if (!t || (!t.isActive && !isPlanner())) fail('Hittades inte.', 404)
  const hidden = parseSections(t.hiddenSections, TEAM_SECTIONS)
  const members = db.resources.filter((r) => r.teamId === t.id && r.isActive).sort(byOrder)
  const lead = leadOf(t)
  const w = loadWindow(members, upcoming())
  const show = !hidden.includes('belaggning')
  let assignments = null
  if (!hidden.includes('uppdrag')) {
    const rows = db.allocations.filter((a) => members.some((m) => m.id === a.resourceId))
    assignments = [...new Set(rows.map((r) => r.assignmentId))]
      .map((aid) => db.assignments.find((a) => a.id === aid))
      .filter(Boolean)
      .map((a) => {
        const people = [...new Set(rows.filter((r) => r.assignmentId === a.id).map((r) => r.resourceId))].map((id) => members.find((m) => m.id === id)).sort(byOrder)
        const hours = total(people.map((p) => total(w.byAsg(p.id, a.id) ?? [0])))
        return { a, people, hours }
      })
      .filter((x) => x.hours > 0 || ['Pagaende', 'Planerad'].includes(x.a.status))
      .sort((x, y) => y.hours - x.hours || x.a.priority - y.a.priority)
      .map(({ a, people, hours }) => {
        const o = db.objects.find((x) => x.id === a.objectId)
        return { id: a.id, name: a.name, objectName: o?.name ?? null, objectColor: o?.color ?? null, status: a.status, people: people.map((p) => ({ id: p.id, name: p.name, slug: p.slug })), hours, timeCodes: codeDtos(a.timeCodes), inheritedCode: inheritedOf(a) }
      })
  }
  return {
    id: t.id, name: t.name, slug: t.slug, lead: t.lead ?? null, leadPerson: personRef(lead), description: t.description ?? null, color: t.color,
    isActive: t.isActive, about: t.about ?? null, orderInfo: t.orderInfo ?? null, links: linkDtos(t.links),
    hiddenSections: hidden, months: w.months,
    members: members.map((r) => ({
      id: r.id, name: r.name, slug: r.slug, role: r.role ?? null, type: r.type, employmentPercent: r.employmentPercent, isLead: lead?.id === r.id,
      photoVersion: photoVersion(r.id), allocated: show ? w.allocatedOf(r.id) : null, capacity: show ? w.capacityOf(r.id) : null,
      employmentNow: currentPercent(r.employmentPercent, r.employmentPeriods ?? []), focusAreas: focusOf(r),
    })),
    totalAllocated: show ? sumRows(members.map((r) => w.allocatedOf(r.id)), 3) : null,
    totalCapacity: show ? sumRows(members.map((r) => w.capacityOf(r.id)), 3) : null,
    assignments, canEdit: canEditTeam(t), canEditBasics: isPlanner(), lastEdit: lastEdit('Teamsida', t.id),
    layout: normalizeTeamLayout(t.pageLayout),
    // Applikationer som teamet förvaltar. Dolda delar lämnas inte ut.
    applications: hidden.includes('applikationer') ? [] : db.applications
      .filter((x) => x.teamId === t.id && x.isActive)
      .sort((x, y) => svSort(x.name, y.name))
      .map((x) => {
        const codes = orderedAsgs(x).flatMap((a) => orderedCodes(a.timeCodes))
        return { id: x.id, name: x.name, slug: x.slug, timeCode: codes[0] ? codeDto(codes[0]) : null, moreTimeCodes: Math.max(0, codes.length - 1), assignments: x.assignmentIds.length }
      }),
    // Teknik som behöver uppgraderas i teamets applikationer.
    tech: hidden.includes('teknik') ? [] : lifecycleUses(t.id).map((u) => ({
      optionId: u.o.id, label: lcLabel(u.f, u.o), lifecycle: u.effective, supportEndsOn: u.o.supportEndsOn ?? null,
      text: describeLifecycle(u.effective, u.o.supportEndsOn ?? null), applications: u.apps.map((a) => a.name),
    })),
    skills: hidden.includes('kompetenser') ? null : teamSkills(members),
  }
})

// Kompetenser i teamet (v1.16.1): medlemmarna som visar sina kompetenser, vanligast först.
function teamSkills(members) {
  const bySkill = new Map()
  for (const r of members) {
    if (parseSections(r.hiddenSections, PERSON_SECTIONS).includes('kompetenser')) continue
    for (const n of splitSkills(r.skills)) {
      const s = findSkill(n)
      if (!s) continue
      if (!bySkill.has(s.id)) bySkill.set(s.id, { id: s.id, name: s.name, category: s.category ?? null, members: [] })
      const x = bySkill.get(s.id)
      if (!x.members.includes(r.id)) x.members.push(r.id)
    }
  }
  return [...bySkill.values()].sort((a, b) => b.members.length - a.members.length || a.name.localeCompare(b.name, 'sv'))
}

on('PUT', '/api/teams/:id/page', (_, b, id) => {
  if (!me()) fail('Logga in först.', 401)
  const t = db.teams.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  if (!canEditTeam(t)) fail('Du har inte behörighet.', 403)
  if (!isPlanner()) b = { ...b, name: t.name, lead: t.lead, slug: t.slug }
  if (b.layout && teamLayoutError(b.layout)) fail(teamLayoutError(b.layout))
  const layout = !b.layout ? (t.pageLayout ?? null) : isDefaultTeamLayout(b.layout) ? null : normalizeTeamLayout({
    ...b.layout, boxes: b.layout.boxes.map((x) => ({ ...x, title: x.title.trim(), text: (x.text ?? '').trim().replace(/\r\n/g, '\n') })),
  })
  const name = clean(b.name) ?? fail('Teamet måste ha ett namn.')
  if (db.teams.some((x) => x.name === name && x.id !== id)) fail(`Det finns redan ett team som heter ${name}.`, 409)
  const slug = clean(b.slug)?.toLowerCase() ?? t.slug
  if (!isSlug(slug)) fail('Adressen får bara innehålla a–z, 0–9 och bindestreck.')
  const owner = db.teams.find((x) => x.slug === slug && x.id !== id) ?? db.aliases.find((a) => a.kind === 'team' && a.slug === slug && a.targetId !== id)
  if (owner) fail(`Adressen /team/${slug} används redan.`, 409)
  if (b.color && !/^#[0-9a-f]{6}$/i.test(b.color)) fail('Färgen måste anges som #rrggbb.')
  const about = clean(b.about)?.replace(/\r\n/g, '\n') ?? null
  const orderInfo = clean(b.orderInfo)?.replace(/\r\n/g, '\n') ?? null
  if (about?.length > 4000) fail('Om oss får vara högst 4 000 tecken.')
  if (orderInfo?.length > 2000) fail('Så beställer du arbete av oss får vara högst 2 000 tecken.')
  const links = parseLinks(b.links, 20)
  const hidden = joinSections(b.hiddenSections, TEAM_SECTIONS)
  const d = diff(['Namn', t.name, name], ['Teamledare', t.lead, clean(b.lead)], ['Beskrivning', t.description, clean(b.description)], ['Färg', t.color, b.color || t.color], ['Adress', t.slug, slug], ['Dolda delar', t.hiddenSections, hidden])
  const texts = []
  if ((t.about ?? null) !== about) texts.push('Om oss')
  if ((t.orderInfo ?? null) !== orderInfo) texts.push('Så beställer du')
  if (JSON.stringify(t.links ?? []) !== JSON.stringify(links)) texts.push(`länkar (${links.length})`)
  if (JSON.stringify(t.pageLayout ?? null) !== JSON.stringify(layout)) texts.push('upplägg och egna rutor')
  const summary = [d, texts.length ? `ändrat: ${texts.join(', ')}` : ''].filter(Boolean).join(', ')
  changeSlug('team', t, slug)
  Object.assign(t, { name, lead: clean(b.lead), description: clean(b.description), color: b.color || t.color, about, orderInfo, links, hiddenSections: hidden, pageLayout: layout })
  log('Teamsida', t.id, 'Ändrad', `Teamsidan för ${t.name} ändrades${summary ? `: ${summary}` : ''}`)
  return { id: t.id, slug: t.slug }
})

// Alla personer (/utvecklare). Det som är dolt på personsidan visas inte; inaktiva bara för planerare.
on('GET', '/api/people', () => {
  const people = db.resources.filter((r) => isPlanner() || r.isActive).sort((a, b) => a.name.localeCompare(b.name, 'sv'))
  const w = loadWindow(people, upcoming())
  const leads = new Set(db.teams.map((t) => leadOf(t)?.id).filter(Boolean))
  return {
    months: w.months,
    people: people.map((r) => {
      const hidden = parseSections(r.hiddenSections, PERSON_SECTIONS)
      const team = db.teams.find((t) => t.id === r.teamId)
      const occ = !hidden.includes('belaggning')
      return {
        id: r.id, name: r.name, slug: r.slug, role: r.role ?? null, type: r.type, isActive: r.isActive,
        team: team ? { id: team.id, name: team.name, slug: team.slug, color: team.color } : null, isTeamLead: leads.has(r.id),
        status: currentStatus(r), skills: hidden.includes('kompetenser') ? [] : splitSkills(r.skills), photoVersion: photoVersion(r.id),
        allocated: occ ? w.allocatedOf(r.id) : null, capacity: occ ? w.capacityOf(r.id) : null, focusAreas: focusOf(r),
      }
    }),
  }
})

// Önskemål i planeringen (v1.22): bara planerare och admin. Samma regler som Services/Wishes.cs. Registreras före
// personsidan så att /api/people/wishes inte tolkas som en adress.
// ---------- Kompetensbehov på uppdrag (v1.37), som Endpoints/AssignmentEndpoints.cs och Services/SkillNeeds.cs ----------
const appsFor = (a) => {
  const fields = orderedFields()
  return db.applications
    .filter((x) => x.assignmentIds.includes(a.id))
    .map((x) => ({
      id: x.id,
      name: x.name,
      values: fields.filter((f) => x.values[f.id] != null).flatMap((f) => valuesOf(x.values[f.id]).map((value) => ({ field: f.name, type: f.type, value }))),
    }))
}
on('PUT', '/api/assignments/:id/skills', (_, b, id) => {
  planner()
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const list = Array.isArray(b) ? b : []
  if (list.length > 30) fail('Ett uppdrag kan ha högst 30 kompetensbehov.')
  const before = needDtos(a)
  const next = []
  for (const n of list) {
    let s
    if (n.skillId) s = db.skillCatalog.find((x) => x.id === n.skillId) ?? fail('En av kompetenserna finns inte i katalogen.')
    else {
      const name = cleanSkillName(n.name) ?? fail('Ange ett namn på kompetensen.')
      s = findSkill(name)
      if (!s) db.skillCatalog.push((s = { id: nextId('skills'), name: name.slice(0, 40), category: null, aliases: [] }))
    }
    const kept = next.find((x) => x.skillId === s.id)
    if (kept) kept.required ||= !!n.required
    else next.push({ skillId: s.id, required: !!n.required })
  }
  a.needs = next
  const text = (xs) => xs.map((x) => (x.required ? `${x.name} (Måste)` : x.name)).join(', ')
  const was = text(before)
  const now = text(needDtos(a))
  if (was !== now) log('Uppdrag', a.id, 'Ändrad', `Kompetensbehov på ${a.name}: ${now || 'inga'}${was ? ` (förut ${was})` : ''}`, { assignmentId: a.id })
  pruneSkills()
  save()
  return needDtos(a)
})
on('GET', '/api/assignments/:id/skills/suggestions', (_, __, id) => {
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const target = wishTarget(a, appsFor(a), a.upgradeOptionId ? (optionById(a.upgradeOptionId)?.o.value ?? null) : null)
  const existing = new Set((a.needs ?? []).map((n) => n.skillId))
  const out = []
  for (const s of [...db.skillCatalog].sort((x, y) => svSort(x.name, y.name))) {
    if (existing.has(s.id)) continue
    for (const name of [s.name, ...s.aliases]) {
      const hit = target.texts.find((t) => containsWords(t.words, wishWords(name)))
      if (!hit) continue
      out.push({ skillId: s.id, name: s.name, on: hit.label })
      break
    }
  }
  return out
})
on('GET', '/api/assignments/:id/matches', (q, __, id) => {
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const now = new Date()
  const y = Number(q.get('year')) >= 2000 && Number(q.get('year')) <= 2100 ? Number(q.get('year')) : now.getFullYear()
  let from = y === now.getFullYear() ? now.getMonth() + 1 : 1
  if (a.startDate && new Date(a.startDate).getFullYear() === y) from = Math.max(from, new Date(a.startDate).getMonth() + 1)
  let to = a.endDate && new Date(a.endDate).getFullYear() === y ? new Date(a.endDate).getMonth() + 1 : 12
  if (to < from) to = from
  const needs = needDtos(a)
  const plan = planning(y)
  const used = new Map()
  for (const row of plan.allocations) {
    const sum = used.get(row.resourceId) ?? new Array(12).fill(0)
    row.hours.forEach((h, m) => (sum[m] += h))
    used.set(row.resourceId, sum)
  }
  // Jobbat med appen: tid på andra uppdrag för samma applikationer, året och två år bakåt.
  const apps = db.applications.filter((x) => x.assignmentIds.includes(a.id))
  const others = new Map()
  for (const app of apps) for (const aid of app.assignmentIds) if (aid !== a.id && !others.has(aid)) others.set(aid, app.name)
  const exp = new Map()
  for (const al of db.allocations.filter((x) => others.has(x.assignmentId))) {
    const hours = db.months.filter((m) => m.allocationId === al.id && m.year >= y - 2 && m.year <= y).reduce((s, m) => s + m.hours, 0)
    if (!hours) continue
    const e = exp.get(al.resourceId) ?? { hours: 0, best: null }
    e.hours += hours
    if (!e.best || e.best.hours < hours) e.best = { hours, assignmentId: al.assignmentId }
    exp.set(al.resourceId, e)
  }
  let wishesBy = new Map()
  if (isPlanner()) {
    const target = wishTarget(a, appsFor(a), a.upgradeOptionId ? (optionById(a.upgradeOptionId)?.o.value ?? null) : null)
    const lookup = {
      skills: db.skillCatalog,
      nodeSkills: new Map((db.cmNodes ?? []).map((n) => [n.id, n.skillIds ?? []])),
      nodeTitles: new Map((db.cmNodes ?? []).map((n) => [n.id, n.title])),
    }
    const today = cpToday()
    for (const p of db.cpPlans ?? []) {
      const period = db.cpPeriods.find((x) => x.id === p.periodId)
      if (!period || period.opensOn > today) continue
      const prev = wishesBy.get(p.resourceId)
      if (prev && prev.opensOn >= period.opensOn) continue
      wishesBy.set(p.resourceId, { opensOn: period.opensOn, matches: wishMatches(p.wishes.filter((w) => w.stillRelevant !== false), target, lookup) })
    }
  }
  const teamName = (tid) => db.teams.find((t) => t.id === tid)?.name ?? null
  const people = plan.resources
    .filter((r) => r.isActive)
    .map((r) => {
      const names = new Set(splitSkills(r.skills).map(skillKey))
      const u = used.get(r.id) ?? new Array(12).fill(0)
      let free = 0
      for (let m = from - 1; m < to; m++) free += r.capacity[m] - u[m]
      const e = exp.get(r.id)
      return {
        resourceId: r.id, name: r.name, slug: r.slug ?? '', teamId: r.teamId ?? null, teamName: teamName(r.teamId), type: r.type, role: r.role ?? null,
        skillIds: needs.filter((n) => names.has(skillKey(n.name))).map((n) => n.skillId),
        focus: [],
        experience: e ? { hours: e.hours, assignment: db.assignments.find((x) => x.id === e.best.assignmentId)?.name ?? '', application: others.get(e.best.assignmentId) } : null,
        free,
        wishes: wishesBy.get(r.id)?.matches ?? [],
      }
    })
    .sort((x, z) => svSort(x.name, z.name))
  const o = db.objects.find((x) => x.id === a.objectId)
  return { assignmentId: a.id, year: y, fromMonth: from, toMonth: to, responsibleTeamId: o?.responsibleTeamId ?? null, needs, people }
})

on('GET', '/api/people/wishes', (q) => {
  if (!me()) fail('Du behöver logga in.', 401)
  if (!isPlanner()) fail('Du saknar behörighet för detta.', 403)
  const teamId = q.get('team') ? Number(q.get('team')) : null
  const assignmentId = q.get('assignment') ? Number(q.get('assignment')) : null
  let target = null
  if (assignmentId) {
    const a = db.assignments.find((x) => x.id === assignmentId) ?? fail('Hittades inte.', 404)
    const fields = orderedFields()
    const apps = db.applications
      .filter((x) => x.assignmentIds.includes(a.id))
      .map((x) => ({
        id: x.id,
        name: x.name,
        values: fields.filter((f) => x.values[f.id] != null).flatMap((f) => valuesOf(x.values[f.id]).map((value) => ({ field: f.name, type: f.type, value }))),
      }))
    target = wishTarget(a, apps, a.upgradeOptionId ? (optionById(a.upgradeOptionId)?.o.value ?? null) : null)
  }
  const lookup = {
    skills: db.skillCatalog,
    nodeSkills: new Map((db.cmNodes ?? []).map((n) => [n.id, n.skillIds ?? []])),
    nodeTitles: new Map((db.cmNodes ?? []).map((n) => [n.id, n.title])),
  }
  const today = cpToday()
  const latest = new Map()
  for (const p of db.cpPlans ?? []) {
    const period = db.cpPeriods.find((x) => x.id === p.periodId)
    const r = db.resources.find((x) => x.id === p.resourceId)
    if (!period || period.opensOn > today || !r?.isActive || (teamId && r.teamId !== teamId)) continue
    const prev = latest.get(r.id)
    if (!prev || prev.period.opensOn < period.opensOn || (prev.period.opensOn === period.opensOn && prev.period.id < period.id))
      latest.set(r.id, { p, period, r })
  }
  const order = ['VillInte', 'Mindre', 'Mer', 'ByggaUpp', 'HallaKurs']
  const people = []
  for (const { p, period, r } of latest.values()) {
    const wishes = p.wishes
      .filter((w) => w.stillRelevant !== false)
      .map((w, i) => ({ w, i }))
      .sort((a, b) => order.indexOf(a.w.kind) - order.indexOf(b.w.kind) || a.i - b.i)
      .map((x) => x.w)
    const comments = p.wishComments ?? {}
    if (!wishes.length && !Object.keys(comments).length && !p.goalNow?.trim() && !p.targetRole?.trim() && !p.teachWillingness) continue
    people.push({
      resourceId: r.id, name: r.name, slug: r.slug, teamId: r.teamId ?? null, periodName: period.name, goalNow: p.goalNow ?? null,
      targetRole: p.targetRole ?? null, teachWillingness: p.teachWillingness ?? null, comments,
      wishes: wishes.map((w) => ({ kind: w.kind, text: w.text, nodeId: w.nodeId ?? null, skillId: w.skillId ?? null, applicationId: w.applicationId ?? null })),
      matches: target ? wishMatches(wishes, target, lookup) : [],
    })
  }
  return { assignmentId, people: people.sort((a, b) => a.name.localeCompare(b.name, 'sv')) }
})

on('GET', '/api/people/([^/]+)', (q, __, slug) => {
  const r = resolveSlug('person', slug)
  if (!r || (!r.isActive && !isPlanner())) fail('Hittades inte.', 404)
  const canEdit = canEditPerson(r.id)
  const account = db.users.find((u) => u.resourceId === r.id && u.isActive)
  const hidden = parseSections(r.hiddenSections, PERSON_SECTIONS)
  const show = (s) => canEdit || !hidden.includes(s)
  const y = Number(q.get('year')) >= 2000 && Number(q.get('year')) <= 2100 ? Number(q.get('year')) : new Date().getFullYear()
  const w = loadWindow([r], upcoming())
  const yl = loadWindow([r], yearMonths(y))
  const team = db.teams.find((t) => t.id === r.teamId)
  let assignments = null
  if (show('uppdrag')) {
    assignments = [...new Set(db.allocations.filter((a) => a.resourceId === r.id).map((a) => a.assignmentId))]
      .map((aid) => db.assignments.find((a) => a.id === aid))
      .filter(Boolean)
      .map((a) => ({ a, hours: w.byAsg(r.id, a.id) ?? [0, 0, 0] }))
      .filter((x) => total(x.hours) > 0 || ['Pagaende', 'Planerad'].includes(x.a.status))
      .sort((x, y2) => total(y2.hours) - total(x.hours) || x.a.priority - y2.a.priority)
      .map(({ a, hours }) => {
        const o = db.objects.find((x) => x.id === a.objectId)
        return { id: a.id, name: a.name, objectName: o?.name ?? null, objectColor: o?.color ?? null, status: a.status, hours, timeCodes: codeDtos(a.timeCodes), inheritedCode: inheritedOf(a) }
      })
  }
  const first = new Date(new Date().getFullYear(), new Date().getMonth(), 1)
  const until = new Date(first.getFullYear(), first.getMonth() + 12, 1)
  const absences = db.overrides
    .filter((o) => o.resourceId === r.id && new Date(o.year, o.month - 1, 1) >= first && new Date(o.year, o.month - 1, 1) < until)
    .sort((a, b) => a.year - b.year || a.month - b.month)
    .slice(0, 6)
    .map((o) => ({ year: o.year, month: o.month, hours: o.hours, reason: seesReason(r) ? o.reason ?? null : null }))
  const skills = splitSkills(r.skills)
  let suggested = null
  if (canEdit) {
    const counts = new Map()
    for (const x of db.resources.filter((x) => x.id !== r.id && (!r.teamId || x.teamId === r.teamId)))
      for (const s of splitSkills(x.skills)) {
        const k = s.toLowerCase()
        counts.set(k, { s: counts.get(k)?.s ?? s, n: (counts.get(k)?.n ?? 0) + 1 })
      }
    suggested = [...counts.entries()]
      .sort((a, b) => b[1].n - a[1].n || a[0].localeCompare(b[0]))
      .map(([, v]) => v.s)
      .filter((s) => !skills.some((x) => x.toLowerCase() === s.toLowerCase()))
      .slice(0, 6)
  }
  return {
    id: r.id, name: r.name, slug: r.slug, role: r.role ?? null, type: r.type, employmentPercent: r.employmentPercent, startDate: r.startDate, endDate: r.endDate,
    isActive: r.isActive, team: team ? { id: team.id, name: team.name, slug: team.slug, color: team.color } : null, isTeamLead: !!team && leadOf(team)?.id === r.id,
    status: currentStatus(r), statusUntil: canEdit ? (r.statusUntil ?? null) : null, aboutHtml: r.aboutHtml ?? null, skills: show('kompetenser') ? skills : [],
    coverColor: r.coverColor ?? null, coverPattern: r.coverPattern ?? 'lines', hiddenSections: hidden, photoVersion: photoVersion(r.id), canEdit,
    isSelf: !!account && account.id === me()?.id, accountRole: me() ? (account?.role ?? null) : null,
    months: w.months, assignments,
    windowAllocated: show('belaggning') ? w.allocatedOf(r.id) : null, windowCapacity: show('belaggning') ? w.capacityOf(r.id) : null,
    year: y, yearAllocated: show('belaggning') ? yl.allocatedOf(r.id) : null, yearCapacity: show('belaggning') ? yl.capacityOf(r.id) : null,
    absences: show('belaggning') ? absences : [],
    recentChanges: show('andringar') ? [...db.changes].reverse().filter((c) => c.resourceId === r.id && cpVisible(c)).slice(0, 6) : null,
    suggestedSkills: suggested, lastEdit: lastEdit('Personsida', r.id), links: linkDtos(r.links),
    employmentNow: currentPercent(r.employmentPercent, r.employmentPeriods ?? []), employmentPeriods: periodDtos(r, canEdit || isPlanner()),
    focusAreas: focusOf(r),
  }
})

function editablePerson(id) {
  const r = db.resources.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  if (!me()) fail('Du behöver logga in.', 401)
  if (!canEditPerson(id)) fail('Du saknar behörighet för detta.', 403)
  return r
}

on('PUT', '/api/people/:id/profile', (_, b, id) => {
  const r = editablePerson(id)
  const status = clean(b.status)?.replace(/\s+/g, ' ') ?? null
  if (status?.length > 80) fail('Statusen får vara högst 80 tecken.')
  const about = sanitizeHtml(b.aboutHtml) || null
  if (about?.length > 20000) fail('Texten är för lång.')
  const skills = []
  for (const s of b.skills ?? []) {
    const v = cleanSkillName(s)
    if (v && !skills.some((x) => skillKey(x) === skillKey(v))) skills.push(v)
  }
  if (skills.length > 30) fail('Högst 30 kompetenser.')
  const long = skills.find((s) => s.length > 40)
  if (long) fail(`Kompetensen "${long}" är för lång (högst 40 tecken).`)
  const cover = clean(b.coverColor)
  if (cover && !/^#[0-9a-f]{6}$/i.test(cover)) fail('Omslagets färg måste anges som #rrggbb.')
  const pattern = clean(b.coverPattern)?.toLowerCase() ?? null
  if (pattern && !['none', 'lines', 'dots'].includes(pattern)) fail('Okänt mönster. Välj none, lines eller dots.')
  const hidden = joinSections(b.hiddenSections, PERSON_SECTIONS)
  const until = status && b.statusUntil ? new Date(b.statusUntil).toISOString() : null
  // links saknas = lämna länkarna orörda (som backend).
  const links = b.links ? parseLinks(b.links, 10) : null
  // Kompetenserna kopplas till katalogen (v1.16): en annan stavning blir kompetensen som finns, nya läggs till.
  // Fokusområden (v1.17): saknas de lämnas de orörda. Felet kommer före alla ändringar.
  const oldFocus = focusOf(r).map((f) => f.name).join(', ')
  if (b.focusAreas) {
    const error = setFocus(r, b.focusAreas)
    if (error) fail(error)
  }
  const newFocus = focusOf(r).map((f) => f.name).join(', ')
  const oldSkills = r.skills ?? null
  const added = setSkills(r, skills)
  const parts = []
  if ((r.status ?? null) !== status || (status && (r.statusUntil ?? null) !== until)) parts.push('Just nu')
  if ((r.aboutHtml ?? null) !== about) parts.push('Om mig')
  if (oldSkills !== (r.skills ?? null)) parts.push(added.length ? `kompetenser, ny i katalogen: ${added.join(', ')}` : 'kompetenser')
  if (oldFocus !== newFocus) parts.push(`fokusområden: ${newFocus || 'inga'}`)
  if ((r.coverColor ?? null) !== cover || (r.coverPattern ?? 'lines') !== (pattern ?? 'lines')) parts.push('omslag')
  if ((r.hiddenSections ?? null) !== hidden) parts.push('vad som visas')
  const linksChanged = links && JSON.stringify(r.links ?? []) !== JSON.stringify(links)
  if (linksChanged) parts.push(`länkar (${links.length})`)
  Object.assign(r, { status, statusUntil: until, aboutHtml: about, coverColor: cover, coverPattern: pattern, hiddenSections: hidden })
  if (linksChanged) r.links = links
  if (parts.length) {
    const self = me()?.resourceId === id
    log('Personsida', id, 'Ändrad', `${self ? `${r.name} uppdaterade sin sida` : `Personsidan för ${r.name} ändrades`} (${parts.join(', ')})`, { resourceId: id })
  }
  pruneSkills()
  return null
})

// ---------- Kompetenskatalogen (v1.16), som Services/SkillCatalog.cs och Endpoints/SkillEndpoints.cs ----------
// Personernas kompetenser är text med katalogens namn, så kopplingen är namnet.
const SKILL = 'Kompetens'
const peopleText = (n) => (n === 1 ? '1 person' : `${n} personer`)
const findSkill = (name) => {
  const key = skillKey(name)
  return db.skillCatalog.find((s) => skillKey(s.name) === key || s.aliases.some((a) => skillKey(a) === key)) ?? null
}
const holders = (s) => db.resources.filter((r) => splitSkills(r.skills).some((n) => skillKey(n) === skillKey(s.name)))
// Sätter personens kompetenser med katalogens namn. Nya läggs till i katalogen. Returnerar de nya.
function setSkills(r, names) {
  const out = []
  const added = []
  for (const n of names) {
    let s = findSkill(n)
    if (!s) {
      s = { id: nextId('skills'), name: n.slice(0, 40), category: null, aliases: [] }
      db.skillCatalog.push(s)
      added.push(s.name)
    }
    if (!out.includes(s.name)) out.push(s.name)
  }
  r.skills = out.length ? out.join('\n') : null
  return added
}
// Byter namn i personernas text: from → to (null tar bort). Har personen redan to behålls den första platsen.
function renameInPeople(from, to) {
  for (const r of db.resources) {
    const list = splitSkills(r.skills)
    const i = list.findIndex((n) => skillKey(n) === skillKey(from))
    if (i < 0) continue
    const next = []
    list.forEach((n, j) => {
      const name = j === i ? to : n
      if (name && !next.some((x) => skillKey(x) === skillKey(name))) next.push(name)
    })
    r.skills = next.length ? next.join('\n') : null
  }
}
// Kompetenser som ingen har och som saknar kategori och andra stavningar tas bort.
function pruneSkills() {
  const needed = new Set(db.assignments.flatMap((a) => (a.needs ?? []).map((n) => n.skillId)))
  db.skillCatalog = db.skillCatalog.filter((s) => s.category || s.aliases.length || holders(s).length || needed.has(s.id))
  dropPairs()
}
// Par med liknande namn som markerats som olika: [lägre id, högre id]. Paren försvinner med kompetenserna.
const pairOf = (a, b) => [Math.min(a, b), Math.max(a, b)]
const hasPair = (a, b) => db.skillDistinct.some(([x, y]) => x === Math.min(a, b) && y === Math.max(a, b))
function dropPairs() {
  const ids = new Set(db.skillCatalog.map((s) => s.id))
  db.skillDistinct = db.skillDistinct.filter(([a, b]) => ids.has(a) && ids.has(b))
}
// Var varje område ligger i kompetensmatrisen (v1.25), som SkillCatalog.MatrixPlacesAsync.
function matrixPlaces() {
  const out = new Map()
  let order = 0
  const walk = (pid, path, keyId, key) => {
    for (const n of cmKids(pid)) {
      if (out.has(n.id)) continue
      const p = [...path, n.title]
      const [k, kt] = n.isKeyCompetency ? [n.id, n.title] : [keyId, key]
      out.set(n.id, { id: n.id, title: n.title, path: p, keyId: k, key: kt, order: ++order })
      walk(n.id, p, k, kt)
    }
  }
  walk(null, [], null, null)
  return out
}
function skillDtos() {
  const planner = isPlanner()
  const places = matrixPlaces()
  return db.skillCatalog
    .map((s) => {
      const all = holders(s)
      const people = all.filter((r) => r.isActive && !parseSections(r.hiddenSections, PERSON_SECTIONS).includes('kompetenser')).length
      const distinct = db.skillDistinct.flatMap(([a, b]) => (a === s.id ? [b] : b === s.id ? [a] : [])).sort((a, b) => a - b)
      const nodes = (db.cmNodes ?? []).filter((n) => n.skillIds?.includes(s.id)).map((n) => places.get(n.id)).filter(Boolean).sort((a, b) => a.order - b.order)
      return { id: s.id, name: s.name, category: s.category, aliases: [...s.aliases].sort((a, b) => a.localeCompare(b, 'sv')), people, total: planner ? all.length : null, distinct: planner ? distinct : null, nodes }
    })
    .filter((s) => planner || s.people > 0 || s.category || s.aliases.length)
    .sort((a, b) => a.name.localeCompare(b.name, 'sv'))
}
const skillDto = (id) => skillDtos().find((s) => s.id === id) ?? null
const skillById = (id) => db.skillCatalog.find((s) => s.id === id) ?? fail('Hittades inte.', 404)

on('GET', '/api/skills', () => skillDtos())
on('PUT', '/api/skills/:id', (_, b, id) => {
  planner()
  const skill = skillById(id)
  const old = { name: skill.name, category: skill.category, aliases: [...skill.aliases].sort().join(', ') }
  let name = skill.name
  if (b.name != null) {
    name = cleanSkillName(b.name) ?? fail('Kompetensen måste ha ett namn.')
    if (name.length > 40) fail('Namnet får vara högst 40 tecken.')
    const other = findSkill(name)
    if (other && other !== skill)
      fail(skillKey(other.name) === skillKey(name) ? `Det finns redan en kompetens som heter ${other.name}. Slå ihop dem i stället.` : `${name} är en annan stavning av ${other.name}. Slå ihop dem i stället.`, 409)
  }
  let category = skill.category
  if (b.category != null) {
    category = b.category.trim().split(/\s+/).join(' ') || null
    if (category?.length > 40) fail('Kategorin får vara högst 40 tecken.')
  }
  const aliases = []
  for (const raw of b.aliases ?? skill.aliases) {
    const a = cleanSkillName(raw)
    if (!a || skillKey(a) === skillKey(name) || aliases.some((x) => skillKey(x) === skillKey(a))) continue
    if (a.length > 40) fail(`Stavningen "${a}" är för lång (högst 40 tecken).`)
    const other = findSkill(a)
    if (other && other !== skill) fail(`${a} används redan av kompetensen ${other.name}. Slå ihop dem i stället.`, 409)
    aliases.push(a)
  }
  if (aliases.length > 20) fail('Högst 20 andra stavningar.')
  // Områdena i kompetensmatrisen (v1.25), samma koppling som under ✎ på ett område.
  const places = matrixPlaces()
  const nodeText = (ids) => ids.map((i) => places.get(i)).filter(Boolean).sort((a, b) => a.order - b.order).map((n) => n.path.join(' › ')).join(', ') || null
  const oldNodes = nodeText((db.cmNodes ?? []).filter((n) => n.skillIds?.includes(id)).map((n) => n.id))
  let newNodes = oldNodes
  if (Array.isArray(b.nodeIds)) {
    const ids = [...new Set(b.nodeIds)]
    if (ids.some((i) => !places.has(i))) fail('Området finns inte i kompetensmatrisen.')
    for (const n of db.cmNodes ?? []) {
      const has = n.skillIds?.includes(id)
      if (ids.includes(n.id) && !has) n.skillIds = [...(n.skillIds ?? []), id]
      else if (!ids.includes(n.id) && has) n.skillIds = n.skillIds.filter((x) => x !== id)
    }
    newNodes = nodeText(ids)
  }
  const renamed = name !== skill.name ? holders(skill).length : 0
  if (name !== skill.name) renameInPeople(skill.name, name)
  Object.assign(skill, { name, category, aliases })
  const changes = diff(['Namn', old.name, name], ['Kategori', old.category, category], ['Andra stavningar', old.aliases, [...aliases].sort().join(', ')], ['Område i kompetensmatrisen', oldNodes, newNodes])
  if (changes) log(SKILL, id, 'Ändrad', `Kompetensen ${name} ändrades: ${changes}${renamed ? ` (namnet ändrades för ${peopleText(renamed)})` : ''}`)
  pruneSkills()
  return { skill: skillDto(id), people: renamed, message: renamed ? `Kompetensen sparades. Namnet ändrades för ${peopleText(renamed)}.` : 'Kompetensen sparades.' }
})
on('POST', '/api/skills/:id/merge', (_, b, id) => {
  planner()
  if (!b.intoId || b.intoId === id) fail('Välj en annan kompetens att slå ihop med.')
  const from = skillById(id)
  const into = skillById(b.intoId)
  const n = holders(from).length
  renameInPeople(from.name, into.name)
  for (const a of [from.name, ...from.aliases])
    if (skillKey(a) !== skillKey(into.name) && !into.aliases.some((x) => skillKey(x) === skillKey(a))) into.aliases.push(a)
  into.category ??= from.category
  // Kompetenser som markerats som olika från from är också olika från into.
  for (const [a, b] of db.skillDistinct.filter(([a, b]) => a === from.id || b === from.id)) {
    const other = a === from.id ? b : a
    if (other !== into.id && !hasPair(into.id, other)) db.skillDistinct.push(pairOf(into.id, other))
  }
  // Kopplingarna i kompetensmatrisen (v1.19) flyttas till into.
  for (const n of db.cmNodes ?? []) if (n.skillIds?.includes(from.id)) n.skillIds = [...new Set(n.skillIds.map((x) => (x === from.id ? into.id : x)))]
  // Behoven på uppdragen (v1.37) flyttas till into. Måste vinner.
  for (const a of db.assignments) {
    const old = (a.needs ?? []).find((x) => x.skillId === from.id)
    if (!old) continue
    const kept = a.needs.find((x) => x.skillId === into.id)
    if (kept) kept.required ||= old.required
    a.needs = a.needs.filter((x) => x !== old)
    if (!kept) a.needs.push({ skillId: into.id, required: old.required })
  }
  db.skillCatalog = db.skillCatalog.filter((s) => s !== from)
  dropPairs()
  log(SKILL, into.id, 'Ändrad', `Kompetensen ${from.name} slogs ihop med ${into.name} (${peopleText(n)})`)
  return {
    skill: skillDto(into.id),
    people: n,
    message: `${from.name} slogs ihop med ${into.name}. ${peopleText(n).replace(/^./, (c) => c.toUpperCase())} berördes, och ${from.name} sparades som en annan stavning.`,
  }
})
on('DELETE', '/api/skills/:id', (_, __, id) => {
  planner()
  const skill = skillById(id)
  const n = holders(skill).length
  renameInPeople(skill.name, null)
  for (const n of db.cmNodes ?? []) if (n.skillIds?.includes(skill.id)) n.skillIds = n.skillIds.filter((x) => x !== skill.id)
  for (const a of db.assignments) if (a.needs) a.needs = a.needs.filter((x) => x.skillId !== skill.id)
  db.skillCatalog = db.skillCatalog.filter((s) => s !== skill)
  dropPairs()
  log(SKILL, id, 'Borttagen', `Kompetensen ${skill.name} togs bort${n ? ` från ${peopleText(n)}` : ''}`)
  return null
})
// Liknande namn som inte är samma, t.ex. Java och JavaScript (v1.16.1).
on('POST', '/api/skills/:id/distinct', (_, b, id) => {
  planner()
  if (!b.otherId || b.otherId === id) fail('Välj två olika kompetenser.')
  const a = skillById(id)
  const other = skillById(b.otherId)
  if (!hasPair(id, other.id)) {
    db.skillDistinct.push(pairOf(id, other.id))
    log(SKILL, id, 'Ändrad', `Kompetenserna ${a.name} och ${other.name} markerades som olika och föreslås inte för sammanslagning`)
  }
  return { skill: skillDto(id), people: 0, message: `${a.name} och ${other.name} föreslås inte längre för sammanslagning.` }
})
on('DELETE', '/api/skills/:id/distinct/(\\d+)', (_, __, id, otherId) => {
  planner()
  const a = skillById(id)
  const other = skillById(otherId)
  if (hasPair(id, otherId)) {
    const [x, y] = pairOf(id, otherId)
    db.skillDistinct = db.skillDistinct.filter(([p, q]) => p !== x || q !== y)
    log(SKILL, id, 'Ändrad', `Kompetenserna ${a.name} och ${other.name} kan föreslås för sammanslagning igen`)
  }
  return null
})

// ---------- Fokusområden (v1.17), som Services/FocusAreas.cs och Endpoints/FocusAreaEndpoints.cs ----------
const FOCUS = 'Fokusområde'
const FOCUS_MAX = 3
const focusName = (s) => (typeof s === 'string' ? s.split(/\s+/).filter(Boolean).join(' ') : '') || null
const sameFocus = (a, b) => a.toLocaleLowerCase('sv') === b.toLocaleLowerCase('sv')
const focusById = (id) => db.focusAreas.find((a) => a.id === id)
const linksOf = (r) => (r.focusLinks ??= [])
function findFocus(list, raw) {
  const n = focusName(raw)
  if (!n) return null
  return list.find((a) => sameFocus(a.name, n)) ?? list.find((a) => a.slug === slugify(n)) ?? null
}
// Personens aktiva fokusområden: de personen är ansvarig för först, sedan i personens ordning.
function focusOf(r) {
  return linksOf(r)
    .map((l) => ({ l, a: focusById(l.areaId) }))
    .filter((x) => x.a?.isActive)
    .sort((x, y) => y.l.isResponsible - x.l.isResponsible || x.l.sortOrder - y.l.sortOrder || x.a.sortOrder - y.a.sortOrder)
    .map(({ l, a }) => ({ id: a.id, name: a.name, slug: a.slug, isResponsible: l.isResponsible }))
}
// Som FocusAreas.SetForPerson: ansvariga områden och inaktiva lämnas kvar. Returnerar ett fel eller null.
function setFocus(r, names) {
  const chosen = []
  for (const raw of names) {
    const n = focusName(raw)
    if (!n) continue
    const a = findFocus(db.focusAreas.filter((x) => x.isActive), n)
    if (!a) return `Fokusområdet ${n} finns inte.`
    if (!chosen.includes(a)) chosen.push(a)
  }
  const active = (l) => focusById(l.areaId)?.isActive ?? true
  const isChosen = (l) => chosen.some((a) => a.id === l.areaId)
  const responsible = linksOf(r).filter((l) => l.isResponsible && active(l))
  const count = chosen.length + responsible.filter((l) => !isChosen(l)).length
  if (count > Math.max(FOCUS_MAX, responsible.length)) return `Högst ${FOCUS_MAX} fokusområden.`
  r.focusLinks = linksOf(r).filter((l) => l.isResponsible || !active(l) || isChosen(l))
  let order = 1
  const placed = new Set()
  for (const a of chosen) {
    let l = r.focusLinks.find((x) => x.areaId === a.id)
    if (!l) r.focusLinks.push((l = { areaId: a.id, isResponsible: false, sortOrder: 0 }))
    l.sortOrder = order++
    placed.add(l)
  }
  for (const l of r.focusLinks.filter((x) => !placed.has(x)).sort((x, y) => x.sortOrder - y.sortOrder)) l.sortOrder = order++
  return null
}
const focusHolders = (a) => db.resources.filter((r) => linksOf(r).some((l) => l.areaId === a.id))
const responsibleOf = (a) => db.resources.filter((r) => linksOf(r).some((l) => l.areaId === a.id && l.isResponsible))
function focusDto(a, planner = isPlanner()) {
  return {
    id: a.id, name: a.name, slug: a.slug, description: a.description ?? null, sortOrder: a.sortOrder, isActive: a.isActive,
    responsible: responsibleOf(a).filter((r) => planner || r.isActive).sort((x, y) => x.name.localeCompare(y.name, 'sv')).map((r) => ({ id: r.id, name: r.name, slug: r.slug })),
    people: focusHolders(a).filter((r) => r.isActive).length,
  }
}
function focusDtos(planner = isPlanner()) {
  return db.focusAreas
    .filter((a) => planner || a.isActive)
    .sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name, 'sv'))
    .map((a) => focusDto(a, planner))
}
function validFocus(rawName, rawDescription, self) {
  const name = focusName(rawName) ?? fail('Fokusområdet måste ha ett namn.')
  const description = clean(rawDescription)
  if (name.length > 40) fail('Namnet får vara högst 40 tecken.')
  if (description?.length > 200) fail('Beskrivningen får vara högst 200 tecken.')
  const other = db.focusAreas.find((a) => a !== self && sameFocus(a.name, name))
  if (other) fail(`Det finns redan ett fokusområde som heter ${other.name}.`, 409)
  return { name, description }
}
const focusSlug = (name, self = null) => uniqueFrom(new Set(db.focusAreas.filter((a) => a !== self).map((a) => a.slug)), slugify(name), 'omrade')
const nextFocusOrder = () => Math.max(0, ...db.focusAreas.map((a) => a.sortOrder)) + 1

on('GET', '/api/focus-areas', () => focusDtos())
on('POST', '/api/focus-areas', (_, b) => {
  admin()
  const { name, description } = validFocus(b.name, b.description, null)
  const a = { id: nextId('focusAreas'), name, slug: focusSlug(name), description, sortOrder: nextFocusOrder(), isActive: b.isActive ?? true, createdAt: nowIso() }
  db.focusAreas.push(a)
  log(FOCUS, a.id, 'Skapad', `Fokusområdet ${a.name} lades till`)
  return focusDto(a, true)
})
on('POST', '/api/focus-areas/suggested', () => {
  admin()
  const added = []
  for (const [name, description] of focusSuggestions().filter(([n]) => !db.focusAreas.some((a) => sameFocus(a.name, n)))) {
    const a = { id: nextId('focusAreas'), name, slug: focusSlug(name), description, sortOrder: nextFocusOrder(), isActive: true, createdAt: nowIso() }
    db.focusAreas.push(a)
    added.push(a.name)
  }
  if (added.length) log(FOCUS, null, 'Skapad', `Fokusområdena lades till: ${added.join(', ')}`)
  return focusDtos(true)
})
on('PUT', '/api/focus-areas/order', (_, b) => {
  admin()
  const ids = [...new Set(b.ids ?? [])]
  if (ids.length !== db.focusAreas.length || ids.some((id) => !focusById(id))) fail('Skicka med alla fokusområden i den nya ordningen.')
  let changed = false
  ids.forEach((id, i) => {
    const a = focusById(id)
    if (a.sortOrder !== i + 1) changed = true
    a.sortOrder = i + 1
  })
  if (changed) log(FOCUS, null, 'Ändrad', `Fokusområdena sorterades: ${ids.map((id) => focusById(id).name).join(', ')}`)
  return focusDtos(true)
})
on('PUT', '/api/focus-areas/:id', (_, b, id) => {
  admin()
  const a = focusById(id) ?? fail('Hittades inte.', 404)
  const { name, description } = validFocus(b.name ?? a.name, b.description ?? a.description ?? '', a)
  const isActive = b.isActive ?? a.isActive
  const d = diff(['Namn', a.name, name], ['Beskrivning', a.description, description], ['Aktivt', a.isActive, isActive])
  if (name !== a.name) a.slug = focusSlug(name, a)
  Object.assign(a, { name, description, isActive })
  if (d) log(FOCUS, id, 'Ändrad', `Fokusområdet ${a.name} ändrades: ${d}`)
  return focusDto(a, true)
})
// Områdesansvariga: ersätter listan. Den som inte längre är ansvarig behåller området som fokusområde.
on('PUT', '/api/focus-areas/:id/responsible', (_, b, id) => {
  planner()
  const a = focusById(id) ?? fail('Hittades inte.', 404)
  const ids = [...new Set(b.resourceIds ?? [])]
  const people = ids.map((rid) => db.resources.find((r) => r.id === rid))
  if (people.some((r) => !r)) fail('En av personerna finns inte.')
  const names = (list) => list.map((r) => r.name).sort((x, y) => x.localeCompare(y, 'sv'))
  const before = names(responsibleOf(a))
  for (const r of db.resources) for (const l of linksOf(r)) if (l.areaId === id && !ids.includes(r.id)) l.isResponsible = false
  for (const r of people) {
    let l = linksOf(r).find((x) => x.areaId === id)
    if (!l) r.focusLinks.push((l = { areaId: id, isResponsible: true, sortOrder: Math.max(0, ...r.focusLinks.map((x) => x.sortOrder)) + 1 }))
    l.isResponsible = true
  }
  const after = names(people)
  if (before.join('\n') !== after.join('\n'))
    log(FOCUS, id, 'Ändrad', `Områdesansvariga för ${a.name}: ${after.length ? after.join(', ') : 'ingen'}${before.length ? ` (tidigare ${before.join(', ')})` : ''}`, { resourceId: ids.length === 1 ? ids[0] : null })
  return focusDto(a, true)
})
on('DELETE', '/api/focus-areas/:id', (_, __, id) => {
  admin()
  const a = focusById(id) ?? fail('Hittades inte.', 404)
  const n = focusHolders(a).length
  for (const r of db.resources) r.focusLinks = linksOf(r).filter((l) => l.areaId !== id)
  db.focusAreas = db.focusAreas.filter((x) => x !== a)
  log(FOCUS, id, 'Borttagen', `Fokusområdet ${a.name} togs bort${n ? ` från ${peopleText(n)}` : ''}`)
  return null
})

on('PUT', '/api/people/:id/photo', async (_, blob, id) => {
  const r = editablePerson(id)
  if (!(blob instanceof Blob)) fail('Bilden saknas.')
  if (blob.size > 2 * 1024 * 1024) fail('Bilden är för stor (högst 2 MB).', 413)
  if (!['image/jpeg', 'image/png', 'image/webp'].includes(blob.type)) fail('Bilden måste vara JPG, PNG eller WebP.', 415)
  const data = await new Promise((resolve, reject) => {
    const fr = new FileReader()
    fr.onload = () => resolve(fr.result)
    fr.onerror = () => reject(new ApiError('Kunde inte läsa bilden.', 400))
    fr.readAsDataURL(blob)
  })
  const isNew = !db.photos[id]
  db.photos[id] = { data, updatedAt: nowIso() }
  log('Personsida', id, 'Ändrad', `${r.name}: profilbilden ${isNew ? 'lades till' : 'byttes'}`, { resourceId: id })
  return { photoVersion: photoVersion(id) }
})
on('DELETE', '/api/people/:id/photo', (_, __, id) => {
  const r = editablePerson(id)
  if (!db.photos[id]) return null
  delete db.photos[id]
  log('Personsida', id, 'Ändrad', `${r.name}: profilbilden togs bort`, { resourceId: id })
  return null
})

on('POST', '/api/users/bulk', (_, b) => {
  admin()
  const role = b.role ?? 'Teammedlem'
  const ids = [...new Set(b.resourceIds ?? [])]
  if (!ids.length) fail('Välj minst en resurs.')
  if (ids.length > 200) fail('Högst 200 konton åt gången.')
  const resources = ids.map((id) => db.resources.find((r) => r.id === id))
  if (resources.some((r) => !r)) fail('En eller flera resurser finns inte.')
  const linked = resources.filter((r) => db.users.some((u) => u.resourceId === r.id))
  if (linked.length) fail(`Har redan konto: ${linked.map((r) => r.name).join(', ')}.`, 409)
  const taken = new Set(db.users.map((u) => u.userName))
  const chars = 'abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
  const part = (n) => Array.from(crypto.getRandomValues(new Uint32Array(n)), (x) => chars[x % chars.length]).join('')
  return resources.map((r) => {
    const base = slugify(r.name).split('-').filter(Boolean).join('.') || 'anvandare'
    let userName = base
    for (let i = 2; taken.has(userName); i++) userName = `${base}${i}`
    taken.add(userName)
    const password = `${part(3)}-${part(4)}-${part(3)}`
    const u = { id: nextId('users'), userName, displayName: r.name, role, isActive: true, mustChangePassword: true, password, createdAt: nowIso(), lastLoginAt: null, resourceId: r.id }
    db.users.push(u)
    log('Användare', u.id, 'Skapad', `Användare ${u.displayName} (${ROLES[role]}) skapades, kopplad till ${r.name}`, { resourceId: r.id })
    return { id: u.id, resourceId: r.id, displayName: u.displayName, userName, password }
  })
})

// Sök: namn först (exakt 100, början 90, ord 85, del 75), annars 40 + fältets vikt.
on('GET', '/api/search', (q) => {
  const term = (q.get('q') ?? '').trim()
  if (term.length < 2) return { query: term, total: 0, groups: [] }
  const planner = isPlanner()
  const t = term.toLowerCase()
  const cands = []
  const statusName = (s) => STATUS[s] ?? s
  // Applikationer där en person är kontaktperson (matchas på namn).
  const visibleApps = db.applications.filter((x) => planner || x.isActive)
  const contactOf = (name) => [...new Set(visibleApps.filter((x) => x.contacts.some((c) => contactKey(c.name) === contactKey(name))).map((x) => x.name))].join(', ')
  // Kontaktregistret (v1.14): roll, organisation och ersättare för namnen.
  const inRegistry = (name) => db.contacts.find((c) => contactKey(c.name) === contactKey(name)) ?? null
  const substituteOf = (c) => (c?.substituteId != null ? nameOf(db.contacts, c.substituteId) : null)
  for (const r of db.resources.filter((r) => planner || r.isActive)) {
    const hidden = parseSections(r.hiddenSections, PERSON_SECTIONS)
    const team = db.teams.find((x) => x.id === r.teamId)
    const asgNames = hidden.includes('uppdrag')
      ? null
      : [...new Set(db.allocations.filter((a) => a.resourceId === r.id).map((a) => db.assignments.find((x) => x.id === a.assignmentId)).filter((a) => a && a.status !== 'Klar').map((a) => a.name))].join(', ')
    const role = (r.role ?? '') + (r.type === 'Konsult' ? ', konsult' : r.type === 'Praktikant' ? ', praktikant' : '')
    cands.push({
      type: 'person', id: r.id, title: r.name, sub: [role, team?.name].filter(Boolean).join(' · '), href: `/person/${r.slug}`,
      fields: [['roll', r.role, 12], ['kompetenser', hidden.includes('kompetenser') ? null : splitSkills(r.skills).join(', '), 15], ['fokusområden', focusOf(r).map((f) => f.name).join(', '), 14], ['uppdrag', asgNames, 10], ['kontaktperson för', contactOf(r.name), 8], ['ersättare', substituteOf(inRegistry(r.name)), 4], ['team', team?.name, 5], ['just nu', currentStatus(r), 2], ['om mig', plainText(r.aboutHtml), 0]],
      badge: r.isActive ? null : 'Inaktiv', badgeKind: 'chip', photoVersion: photoVersion(r.id), color: team?.color ?? null,
    })
  }
  const names = new Set(db.resources.map((r) => contactKey(r.name)))
  const contacts = new Map()
  const addContact = (name, role) => {
    const k = contactKey(name)
    if (!k || names.has(k)) return
    if (!contacts.has(k)) contacts.set(k, { name: cleanText(name), roles: [] })
    if (role && !contacts.get(k).roles.includes(role)) contacts.get(k).roles.push(role)
  }
  // Registrets namn först, så att namnet skrivs som i registret. Även de som inte används någonstans hittas.
  db.contacts.forEach((c) => addContact(c.name, ''))
  db.objects.filter((o) => planner || o.isActive).forEach((o) => addContact(o.owner, `objektägare ${o.name}`))
  db.teams.filter((x) => planner || x.isActive).forEach((x) => addContact(x.lead, `teamledare ${x.name}`))
  db.assignments.filter((a) => a.status !== 'Klar').forEach((a) => (addContact(a.requester, `beställare ${a.name}`), addContact(a.responsible, `ansvarig ${a.name}`)))
  for (const x of visibleApps) [...x.contacts].sort((a, b) => a.sortOrder - b.sortOrder).forEach((c) => addContact(c.name, `kontaktperson ${c.kind === 'It' ? 'IT' : 'verksamheten'} ${x.name}`))
  const cap = (s) => s[0].toUpperCase() + s.slice(1)
  for (const { name, roles } of contacts.values()) {
    const req = roles.filter((x) => x.startsWith('beställare')).length
    const appContact = roles.filter((x) => x.startsWith('kontaktperson'))
    const entry = inRegistry(name)
    const sub = [
      entry?.role, entry?.organization,
      ...roles.filter((x) => x.startsWith('objektägare')).map(cap),
      ...roles.filter((x) => x.startsWith('teamledare')).map(cap),
      req ? `beställare för ${req} uppdrag` : null,
      appContact.length === 1 ? cap(appContact[0]) : appContact.length > 1 ? `kontaktperson för ${appContact.length} applikationer` : null,
    ].filter(Boolean).join(' · ')
    // Används namnet ingenstans leder träffen till registret (planerare) eller till sökningen.
    const href = roles.length ? `/uppdrag?q=${encodeURIComponent(name)}` : planner ? `/admin/kontaktpersoner?q=${encodeURIComponent(name)}` : `/sok?q=${encodeURIComponent(name)}`
    const fields = [['roller', roles.join(', '), 10], ['roll', entry?.role, 12], ['organisation', entry?.organization, 8], ['e-post', entry?.email, 4], ['telefon', entry?.phone, 4], ['ersättare', substituteOf(entry), 4]]
    cands.push({ type: 'person', id: null, title: name, sub, href, fields, badge: 'Kontaktperson', badgeKind: 'chip' })
  }
  for (const x of db.teams.filter((x) => planner || x.isActive)) {
    const n = db.resources.filter((r) => r.teamId === x.id && r.isActive).length
    cands.push({
      type: 'team', id: x.id, title: x.name, sub: [x.description, `${n} ${n === 1 ? 'person' : 'personer'}`].filter(Boolean).join(' · '), href: `/team/${x.slug}`,
      fields: [['adress', `/team/${x.slug}`, 10], ['teamledare', x.lead, 10], ['beskrivning', x.description, 2], ['om teamet', x.about, 0], ['så beställer du', x.orderInfo, 0]],
      badge: x.isActive ? null : 'Inaktivt', badgeKind: 'chip', color: x.color,
    })
  }
  for (const x of visibleApps) {
    const team = db.teams.find((y) => y.id === x.teamId)
    const o = db.objects.find((y) => y.id === x.objectId)
    // Uppdragens tidkoder, och grund-tidkoden för uppdrag som saknar egen (v1.12).
    const linked = x.assignmentIds.map((id) => db.assignments.find((a) => a.id === id)).filter(Boolean)
    const codes = [...new Set([...linked.flatMap((a) => orderedCodes(a.timeCodes)).map(codeText), ...linked.map((a) => inheritedOf(a)?.text).filter(Boolean)])]
    const tech = orderedFields().filter((f) => x.values[f.id] != null).map((f) => `${f.name}: ${showValue(x.values[f.id])}`)
    const people = [...x.contacts].sort((a, b) => (a.kind === b.kind ? 0 : a.kind === 'It' ? -1 : 1) || a.sortOrder - b.sortOrder).map((c) => c.name)
    cands.push({
      type: 'applikation', id: x.id, title: x.name, sub: [team?.name, o?.name].filter(Boolean).join(' · '), href: `/applikationer/${x.slug}`,
      fields: [['tidkod', codes.join(', '), 14], ['projektkod', x.projKod, 14], ['teknik', tech.join(', '), 12], ['kontaktpersoner', people.join(', '), 10], ['uppdrag', x.assignmentIds.map((id) => nameOf(db.assignments, id)).filter(Boolean).join(', '), 8], ['team', team?.name, 5], ['objekt', o?.name, 5], ['beskrivning', x.description, 0], ['beskrivning av projektkoden', x.projKodDescription, 0]],
      badge: x.isActive ? null : 'Inaktiv', badgeKind: 'chip', color: team?.color ?? null, timeCode: codes[0] ?? null,
    })
  }
  for (const a of db.assignments) {
    const o = db.objects.find((x) => x.id === a.objectId)
    const people = [...new Set(db.allocations.filter((x) => x.assignmentId === a.id).map((x) => db.resources.find((r) => r.id === x.resourceId)).filter((r) => r && (planner || r.isActive)).map((r) => r.name))]
    cands.push({
      type: 'uppdrag', id: a.id, title: a.name, sub: [o?.name, a.requester ? `beställare ${a.requester}` : null].filter(Boolean).join(' · '), href: `/uppdrag/${a.id}`,
      fields: [
        ['tidkod', orderedCodes(a.timeCodes).map((c) => codeText(c) + (c.label ? ` (${c.label})` : '')).join(', '), 14],
        ['objekt', o?.name, 10], ['beställare', a.requester, 8], ['ansvarig', a.responsible, 8],
        ['applikationer', visibleApps.filter((x) => x.assignmentIds.includes(a.id)).map((x) => x.name).join(', '), 6],
        ['resurser', people.join(', '), 5], ['beskrivning', a.description, 0],
        ['beskrivning på tidkod', orderedCodes(a.timeCodes).map((c) => c.label).filter(Boolean).join(', '), 12],
        ['anteckning om tidkod', orderedCodes(a.timeCodes).map((c) => c.description).filter(Boolean).join(' '), 0],
        // Grund-tidkoden från objektet gäller när uppdraget inte har en egen tidkod (v1.12).
        [o?.type === 'Projekt' ? 'tidkod från projektet' : 'tidkod från förvaltningsobjektet', inheritedOf(a)?.text, 12],
      ],
      badge: statusName(a.status), badgeKind: `st-${a.status}`, color: o?.color ?? null, timeCode: orderedCodes(a.timeCodes)[0] ? codeText(orderedCodes(a.timeCodes)[0]) : (inheritedOf(a)?.text ?? null),
    })
  }
  for (const o of db.objects.filter((o) => planner || o.isActive)) {
    const n = db.assignments.filter((a) => a.objectId === o.id && a.status !== 'Klar').length
    cands.push({
      type: 'objekt', id: o.id, title: o.name, sub: [o.type === 'Projekt' ? 'Projekt' : 'Förvaltningsobjekt', o.owner ? `ägare ${o.owner}` : null, `${n} uppdrag`].filter(Boolean).join(' · '),
      href: `/uppdrag?q=${encodeURIComponent(o.name)}`, fields: [['tidkod', o.timeCode?.text, 14], ['ägare', o.owner, 10], ['beskrivning', o.description, 0], ['anteckning om grund-tidkoden', o.timeCode?.description, 0]], badge: o.isActive ? null : 'Inaktivt', badgeKind: 'chip', color: o.color, timeCode: o.timeCode?.text ?? null,
    })
  }
  // Kompetenser (v1.16): leder till Utvecklare med filtret. Bara de som syns hos någon.
  for (const sk of skillDtos().filter((x) => x.people > 0)) {
    cands.push({
      type: 'kompetens', id: sk.id, title: sk.name, sub: [peopleText(sk.people), sk.category].filter(Boolean).join(' · '),
      href: `/utvecklare?kompetens=${encodeURIComponent(sk.name)}`, fields: [['andra stavningar', sk.aliases.join(', '), 12], ['kategori', sk.category, 5]],
    })
  }
  // Fokusområden (v1.17): leder till Utvecklare med filtret. Bara aktiva.
  for (const a of focusDtos(planner).filter((x) => x.isActive)) {
    const resp = a.responsible.map((r) => r.name)
    cands.push({
      type: 'fokus', id: a.id, title: a.name,
      sub: [resp.length ? `${resp.length === 1 ? 'områdesansvarig' : 'områdesansvariga'} ${resp.join(', ')}` : null, peopleText(a.people)].filter(Boolean).join(' · '),
      href: `/utvecklare?fokus=${a.slug}`, fields: [['områdesansvarig', resp.join(', '), 8], ['beskrivning', a.description, 4]],
    })
  }
  // Kompetensmatrisen (v1.21): områden och kurser (kurser som inte har varit, och de senaste 90 dagarna).
  for (const n of db.cmNodes ?? []) {
    const root = ciRoot(n.id)
    const sub = [n.parentId != null ? cmPath(n).split(' › ').slice(0, -1).join(' › ') : 'Träd', n.priority ? `prioritet ${priorityLabel(n.priority).toLowerCase()}` : null, n.isKeyCompetency ? 'nyckelkompetens' : null].filter(Boolean).join(' · ')
    cands.push({ type: 'omrade', id: n.id, title: n.title, sub, href: `/kompetensmatris?trad=${root}&omrade=${n.id}`, fields: [['kompetenstyp', n.competencyType, 6], ['beskrivning', plainText(n.descriptionHtml), 4]] })
  }
  const nowD = new Date()
  for (const c of (db.cmCourses ?? []).filter((c) => new Date(c.end ?? c.start) >= new Date(nowD.getTime() - 90 * 864e5))) {
    const teacher = c.teacherResourceId ? db.resources.find((r) => r.id === c.teacherResourceId)?.name : c.teacherName
    const node = db.cmNodes.find((n) => n.id === c.nodeId)
    const past = new Date(c.end ?? c.start) < nowD
    cands.push({
      type: 'kurs', id: c.id, title: c.title,
      sub: [new Date(c.start).toLocaleDateString('sv-SE', { day: 'numeric', month: 'short', year: 'numeric' }), node?.title, teacher ? `kursledare ${teacher}` : null].filter(Boolean).join(' · '),
      href: `/kompetensmatris?trad=${ciRoot(c.nodeId)}&kurs=${c.id}`, fields: [['kursledare', teacher, 8], ['beskrivning', c.description, 4]],
      badge: past ? 'Har varit' : null, badgeKind: past ? 'chip' : null,
    })
  }
  const snippet = (value, needle) => {
    const flat = value.split(/\s+/).filter(Boolean).join(' ')
    const i = flat.toLowerCase().indexOf(needle)
    const start = Math.max(0, i - 28)
    const end = Math.min(flat.length, i + needle.length + 44)
    return (start > 0 ? '…' : '') + flat.slice(start, end) + (end < flat.length ? '…' : '')
  }
  // Söker man på en tidkod med punkter eller bindestreck görs den om till formatet "71420 3120 0418".
  // ProjKod kan ha bokstäver, så "994144IT · 3120" fungerar också.
  const codeQuery = /\d/.test(term) && /^[\p{L}\p{N}\s·.\-/]+$/u.test(term) ? t.split(/[\s·.\-/]+/).filter(Boolean).join(' ') : null
  const isCode = (key) => key.startsWith('tidkod')
  const needleOf = (key) => (isCode(key) && codeQuery ? codeQuery : t)
  const hits = []
  for (const c of cands) {
    const i = c.title.toLowerCase().indexOf(t)
    let score
    let field = null
    let snip = null
    if (i >= 0) score = c.title.length === term.length ? 100 : i === 0 ? 90 : !/[\p{L}\p{N}]/u.test(c.title[i - 1]) ? 85 : 75
    else {
      const best = c.fields.filter(([k, v]) => v && v.toLowerCase().includes(needleOf(k))).sort((a, b) => b[2] - a[2])[0]
      if (!best) continue
      score = 40 + best[2]
      field = best[0]
      snip = snippet(best[1], needleOf(best[0]))
    }
    // Träff på en tidkod: visa den koden (med kopieringsknapp), inte standardkoden.
    let timeCode = c.timeCode ?? null
    if (field && isCode(field))
      timeCode = c.fields.find(([k]) => k === field)[1].split(', ').map((x) => x.split(' (')[0]).find((x) => x.toLowerCase().includes(codeQuery ?? t)) ?? timeCode
    const { fields: _f, ...rest } = c
    hits.push({ badge: null, badgeKind: null, photoVersion: null, color: null, ...rest, field, snippet: snip, score, timeCode })
  }
  const labels = [['person', 'Personer'], ['team', 'Team'], ['applikation', 'Applikationer'], ['uppdrag', 'Uppdrag'], ['objekt', 'Objekt'], ['kompetens', 'Kompetenser'], ['fokus', 'Fokusområden'], ['omrade', 'Kompetensmatris'], ['kurs', 'Kurser']]
  const groups = labels
    .map(([key, label]) => ({ key, label, items: hits.filter((h) => h.type === key).sort((a, b) => b.score - a.score || a.title.localeCompare(b.title, 'sv')) }))
    .filter((g) => g.items.length)
    .sort((a, b) => b.items[0].score - a.items[0].score)
    .map((g) => ({ ...g, total: g.items.length }))
  return { query: term, total: hits.length, groups }
})

// ---------- Applikationsregistret och tidkoder (samma regler som ApplicationEndpoints.cs, TimeCodes.cs och ApplicationImport.cs) ----------
const FIELD_TYPES = { Lista: 'Lista', Text: 'Text', Lank: 'Länk' }
const KIND_NAMES = { It: 'IT', Verksamhet: 'Verksamheten' }
const svSort = (a, b) => a.localeCompare(b, 'sv', { sensitivity: 'base' })
const same = (a, b) => String(a ?? '').toLowerCase() === String(b ?? '').toLowerCase()
const show = (v) => (v === null || v === undefined || String(v).trim() === '' ? '–' : v)
// Som ApplicationViews.Clean: trimmar och slår ihop blanksteg.
const cleanText = (s) => (typeof s === 'string' && s.trim() ? s.trim().split(/\s+/).join(' ') : null)
const isHttpUrl = (s) => !!s && s.length <= 500 && /^https?:\/\/\S+$/i.test(s)
const isEmail = (s) => !!s && s.length <= 200 && /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(s)

// Som TimeCodes.Text: SpecKod är valfri och saknas den blir koden "71420 3120".
const codeText = (c) => (c.specKod ? `${c.projKod} ${c.vhtKod} ${c.specKod}` : `${c.projKod} ${c.vhtKod}`)
const sameCode = (a, b) => a.projKod === b.projKod && a.vhtKod === b.vhtKod && (a.specKod ?? '') === (b.specKod ?? '')
// Samma kod och beskrivning (v1.14.1): koden kan finnas flera gånger på ett uppdrag med olika beskrivning.
const sameRow = (a, b) => sameCode(a, b) && (a.label ?? '').toLowerCase() === (b.label ?? '').toLowerCase()
const orderedCodes = (codes) => [...(codes ?? [])].sort((a, b) => Number(b.isDefault) - Number(a.isDefault) || a.sortOrder - b.sortOrder || a.id - b.id)
const codeDto = (c) => ({ id: c.id, projKod: c.projKod, vhtKod: c.vhtKod, specKod: c.specKod, label: c.label ?? null, isDefault: c.isDefault, description: c.description ?? null, text: codeText(c) })
// Som TimeCodes.CleanDescription och AppProjKodError (v1.12).
const cleanNote = (v) => (typeof v === 'string' && v.trim() ? v.trim().replace(/\r\n/g, '\n') : null)
const codeNotes = (codes) => orderedCodes(codes).filter((c) => c.description).map((c) => `${codeText(c)}: ${c.description}`).join('\n')
function appProjKodError(v) {
  if (!v) return null
  if (!/^[0-9A-Z]+$/.test(v)) return `Projektkoden får bara innehålla siffror och bokstäver A–Z (${v}).`
  return v.length > 12 ? 'Projektkoden får vara högst 12 tecken.' : null
}
// Som TimeCodes.CleanProjKodFields: null lämnar orört, tom text tar bort. Beskrivningen kräver en projektkod.
function projKodFields(b, current) {
  const projKod = b.projKod == null ? (current.projKod ?? null) : cleanProjKod(b.projKod) || null
  const err = appProjKodError(projKod)
  if (err) fail(err)
  let projKodDescription = b.projKodDescription == null ? (current.projKodDescription ?? null) : cleanNote(b.projKodDescription)
  if (!projKod && b.projKodDescription == null) projKodDescription = null
  if (projKodDescription && projKodDescription.length > 500) fail('Beskrivningen av projektkoden får vara högst 500 tecken.')
  if (!projKod && projKodDescription) fail('Ange projektkoden som beskrivningen gäller.')
  return { projKod, projKodDescription }
}
// Som TimeCodes.Inherited: objektets grund-tidkod för ett uppdrag utan egen tidkod (v1.12).
function inheritedOf(a) {
  const o = db.objects.find((x) => x.id === a.objectId)
  return !a.timeCodes?.length && o?.timeCode ? { ...o.timeCode, objectId: o.id, objectName: o.name, objectType: o.type } : null
}
// Som TimeCodes.ApplyBase: grund-tidkoden på ett objekt. Null lämnar den orörd, en helt tom kod tar bort den.
function baseCode(r, current) {
  if (r == null) return current ?? null
  const p = cleanPart(r.projKod)
  const v = cleanPart(r.vhtKod)
  const s = cleanPart(r.specKod)
  const description = cleanNote(r.description)
  if (!p && !v && !s) {
    if (description) fail('Ange grund-tidkoden som anteckningen gäller.')
    return null
  }
  const err = codePartError('ProjKod', p) ?? codePartError('VHTKod', v) ?? codePartError('SpecKod', s)
  if (err) fail(`Grund-tidkoden: ${err}`)
  if (description && description.length > 500) fail('Anteckningen om grund-tidkoden får vara högst 500 tecken.')
  return { projKod: p, vhtKod: v, specKod: s, description, text: codeText({ projKod: p, vhtKod: v, specKod: s }) }
}
const codeDtos = (codes) => orderedCodes(codes).map(codeDto)
const describeCodes = (codes) => orderedCodes(codes).map((c) => codeText(c) + (c.label ? ` (${c.label})` : '')).join(', ')
// Som TimeCodes.CleanPart: alla delar kan ha bokstäver och sparas med versaler (VHTKod och SpecKod från v1.12.1).
const cleanPart = (v) => String(v ?? '').trim().toUpperCase()
const cleanProjKod = cleanPart
function codePartError(name, v) {
  if (!v) return name === 'SpecKod' ? null : 'ProjKod och VHTKod behövs. SpecKod är valfri.'
  if (!/^[0-9A-Z]+$/.test(v)) return `${name} får bara innehålla siffror och bokstäver A–Z (${v}).`
  if (v.length > 12) return `${name} får vara högst 12 tecken.`
  return null
}
// Rensar och kontrollerar tidkoder från formuläret. Exakt en blir standard.
function cleanCodes(list) {
  const out = []
  for (const r of list ?? []) {
    const p = cleanPart(r.projKod)
    const v = cleanPart(r.vhtKod)
    const s = cleanPart(r.specKod)
    const label = clean(r.label)
    const description = cleanNote(r.description)
    if (!p && !v && !s && !label && !description) continue
    const err = codePartError('ProjKod', p) ?? codePartError('VHTKod', v) ?? codePartError('SpecKod', s)
    if (err) fail(err)
    if (label && label.length > 40) fail('Beskrivningen får vara högst 40 tecken.')
    if (description && description.length > 500) fail(`Anteckningen om tidkoden ${codeText({ projKod: p, vhtKod: v, specKod: s })} får vara högst 500 tecken.`)
    const code = { projKod: p, vhtKod: v, specKod: s, label, description, isDefault: !!r.isDefault, sortOrder: out.length + 1 }
    if (out.some((c) => sameRow(c, code)))
      fail(`Tidkoden ${codeText(code)} finns två gånger${label ? ` med beskrivningen ${label}` : ''}. Ge raderna olika beskrivning om koden ska finnas flera gånger.`)
    out.push(code)
  }
  if (out.length > 10) fail('Högst 10 tidkoder per uppdrag.')
  const first = out.find((c) => c.isDefault) ?? out[0]
  out.forEach((c) => (c.isDefault = c === first))
  return out
}
// Samma tidkod får finnas på flera uppdrag (v1.33.1). Rader som finns kvar behåller sitt id: först samma kod och
// beskrivning, sedan samma kod (beskrivningen ändrades).
function setCodes(a, wanted) {
  const old = [...(a.timeCodes ?? [])]
  const take = (same) => (w) => {
    const i = old.findIndex((o) => same(o, w))
    return i < 0 ? undefined : old.splice(i, 1)[0].id
  }
  const ids = wanted.map(take(sameRow))
  a.timeCodes = wanted.map((w, i) => ({ id: ids[i] ?? take(sameCode)(w) ?? nextId('timeCodes'), ...w }))
}
function checkAppIds(list) {
  const ids = [...new Set(list)]
  if (ids.some((id) => !db.applications.some((x) => x.id === id))) fail('En av applikationerna finns inte.')
  return ids
}
function linkApps(a, ids) {
  for (const x of db.applications) {
    const has = x.assignmentIds.includes(a.id)
    const want = ids.includes(x.id)
    if (has && !want) x.assignmentIds = x.assignmentIds.filter((id) => id !== a.id)
    if (!has && want) x.assignmentIds.push(a.id)
  }
}
const appIdsOf = (asgId) => db.applications.filter((x) => x.assignmentIds.includes(asgId)).map((x) => x.id)
const appNamesOf = (asgId) => db.applications.filter((x) => x.assignmentIds.includes(asgId)).map((x) => x.name).sort(svSort).join(', ')

const orderedFields = () => [...db.appFields].sort((a, b) => a.sortOrder - b.sortOrder || svSort(a.name, b.name))
// Uppdragen i den ordning de visas: pågående och planerade först, sedan efter prioritet.
const orderedAsgs = (app) =>
  app.assignmentIds
    .map((id) => db.assignments.find((a) => a.id === id))
    .filter(Boolean)
    .sort((a, b) => Number(a.status === 'Klar') - Number(b.status === 'Klar') || a.priority - b.priority || svSort(a.name, b.name))
const contactNames = (app, kind) => app.contacts.filter((c) => c.kind === kind).sort((a, b) => a.sortOrder - b.sortOrder).map((c) => c.name)
const splitNames = (cell) => {
  const out = []
  for (const n of String(cell ?? '').split(/[;\n\r]/).map(cleanText).filter(Boolean)) if (!out.some((x) => same(x, n))) out.push(n)
  return out
}

function appListDto(app) {
  return {
    id: app.id, name: app.name, slug: app.slug, teamId: app.teamId ?? null, objectId: app.objectId ?? null, devOpsUrl: app.devOpsUrl ?? null,
    description: app.description ?? null, isActive: app.isActive, fields: { ...app.values },
    projKod: app.projKod ?? null, projKodDescription: app.projKodDescription ?? null,
    assignments: orderedAsgs(app).map((a) => ({ id: a.id, name: a.name, status: a.status, timeCodes: codeDtos(a.timeCodes) })),
    contactsIt: contactNames(app, 'It'), contactsBusiness: contactNames(app, 'Verksamhet'),
  }
}
const appRef = (x) => ({ id: x.id, name: x.name, slug: x.slug, teamId: x.teamId ?? null, objectId: x.objectId ?? null, isActive: x.isActive })

// Flera värden i samma fält (v1.31) sparas ett per rad, som i backend.
const hasValue = (stored, value) => valuesOf(stored).some((v) => same(v, value))
const replaceValue = (stored, old, next) => {
  const out = []
  for (const v of valuesOf(stored).map((v) => (same(v, old) ? next : v))) if (!out.some((x) => same(x, v))) out.push(v)
  return out.join('\n')
}
const showValue = (stored, sep = ', ') => valuesOf(stored).join(sep) || null

// Sätter ett fältvärde. Tomt tar bort det. I ett listfält läggs ett nytt värde till i listan. Returnerar ett fel eller null.
// Ett fält med flera värden (v1.31) tar emot dem ett per rad eller avgränsade med semikolon.
function setValue(app, field, raw, added) {
  const parts = field.type === 'Lista' && field.multiple ? splitNames(raw) : [cleanText(raw)].filter(Boolean)
  let value = parts[0]
  if (!value) {
    delete app.values[field.id]
    return null
  }
  if (field.type === 'Lista') {
    const chosen = []
    for (const part of parts) {
      if (part.length > 100) return `${field.name}: värdet får vara högst 100 tecken.`
      let o = field.options.find((x) => same(x.value, part))
      if (!o) {
        field.options.push((o = { id: nextId('fieldOptions'), value: part, sortOrder: field.options.length + 1 }))
        added?.push(`${field.name}: ${part}`)
      }
      chosen.push(o.value)
    }
    value = sortValues(chosen).join('\n')
    if (value.length > 500) return `${field.name}: för många värden (högst 500 tecken sammanlagt).`
  } else if (field.type === 'Lank') {
    if (!isLinkUrl(value)) return `${field.name}: länken måste börja med https://, http:// eller mailto:.`
  } else if (value.length > 500) return `${field.name}: värdet får vara högst 500 tecken.`
  app.values[field.id] = value
  return null
}
// Ersätter kontaktpersonerna av ett slag. Vid import (keepDetails) behålls roll och e-post för namn som finns kvar.
function replaceContacts(app, kind, wanted, keepDetails = false) {
  const old = app.contacts.filter((c) => c.kind === kind)
  const next = wanted.map((w, i) => {
    const o = old.find((c) => same(c.name, w.name))
    return {
      id: o?.id ?? nextId('contacts'), kind, name: w.name, sortOrder: i + 1,
      role: keepDetails ? (w.role ?? o?.role ?? null) : (w.role ?? null),
      email: keepDetails ? (w.email ?? o?.email ?? null) : (w.email ?? null),
    }
  })
  app.contacts = [...app.contacts.filter((c) => c.kind !== kind), ...next]
}
// Läsbar bild av en applikation, fält för fält, för ändringsloggen.
const appSnapshot = (app) => [
  ['Namn', app.name],
  ['Adress', app.slug],
  ['Team', nameOf(db.teams, app.teamId)],
  ['Objekt', nameOf(db.objects, app.objectId)],
  ['DevOps', app.devOpsUrl],
  ['Projektkod', app.projKod ?? null],
  ['Aktiv', app.isActive ? 'ja' : 'nej'],
  ...orderedFields().map((f) => [f.name, showValue(app.values[f.id])]),
  ['Kontaktpersoner IT', contactNames(app, 'It').join(', ')],
  ['Kontaktpersoner verksamheten', contactNames(app, 'Verksamhet').join(', ')],
  ['Uppdrag', app.assignmentIds.map((id) => nameOf(db.assignments, id)).filter(Boolean).sort(svSort).join(', ')],
]
const newApp = (name) => ({
  id: nextId('applications'), name, slug: uniqueSlug('app', slugify(name), 'applikation'), teamId: null, objectId: null, devOpsUrl: null,
  description: null, projKod: null, projKodDescription: null, isActive: true, createdAt: nowIso(), values: {}, contacts: [], assignmentIds: [],
})

// Kontrollerar och sparar formulärets värden. Returnerar en sammanfattning av ändringarna för ändringsloggen.
function applyApp(app, b) {
  const name = cleanText(b.name) ?? fail('Applikationen måste ha ett namn.')
  if (name.length > 120) fail('Namnet får vara högst 120 tecken.')
  if (db.applications.some((x) => x.id !== app.id && same(x.name, name))) fail(`Det finns redan en applikation som heter ${name}.`, 409)
  const before = appSnapshot(app)
  const oldName = app.name
  const oldDescription = app.description ?? null
  const oldProjKodDescription = app.projKodDescription ?? null
  if (b.teamId && !db.teams.some((t) => t.id === b.teamId)) fail('Teamet finns inte.')
  // Projektkoden (v1.12): null lämnar den orörd, tom text tar bort den.
  const { projKod, projKodDescription } = projKodFields(b, app)
  if (b.objectId && !db.objects.some((o) => o.id === b.objectId)) fail('Objektet finns inte.')
  const devOps = cleanText(b.devOpsUrl)
  if (devOps && !isHttpUrl(devOps)) fail('Länken till DevOps måste börja med https:// eller http://.')
  const description = typeof b.description === 'string' && b.description.trim() ? b.description.trim().replace(/\r\n/g, '\n') : null
  if (description && description.length > 2000) fail('Beskrivningen får vara högst 2000 tecken.')
  const slug = typeof b.slug === 'string' && b.slug.trim() ? b.slug.trim().toLowerCase() : null
  if (slug && slug !== app.slug) {
    if (!isSlug(slug)) fail('Adressen får bara innehålla a–z, 0–9 och bindestreck (högst 60 tecken), t.ex. plattform eller team-1.')
    if (db.applications.some((x) => x.slug === slug && x.id !== app.id)) fail(`Adressen ${slug} används redan.`, 409)
  }
  // Kontaktpersoner: hela listan skickas, uppdelad på IT och verksamheten.
  let contacts = null
  if (b.contacts) {
    contacts = { It: [], Verksamhet: [] }
    for (const c of b.contacts) {
      const cn = cleanText(c.name)
      const role = cleanText(c.role)
      const email = cleanText(c.email)
      if (!cn && !role && !email) continue
      if (!cn) fail('Varje kontaktperson behöver ett namn.')
      if (cn.length > 120 || (role && role.length > 120)) fail(`Kontaktpersonen ${cn}: namn och roll får vara högst 120 tecken.`)
      if (email && !isEmail(email)) fail(`E-postadressen för ${cn} ser inte rätt ut.`)
      const kind = c.kind === 'Verksamhet' ? 'Verksamhet' : 'It'
      if (contacts[kind].some((x) => same(x.name, cn))) fail(`${cn} finns två gånger bland kontaktpersonerna (${KIND_NAMES[kind]}).`)
      contacts[kind].push({ name: cn, role, email })
    }
    if (contacts.It.length + contacts.Verksamhet.length > 30) fail('Högst 30 kontaktpersoner.')
  }
  const assignmentIds = b.assignmentIds ? [...new Set(b.assignmentIds)] : null
  if (assignmentIds?.some((x) => !db.assignments.some((a) => a.id === x))) fail('Ett av uppdragen finns inte.')

  Object.assign(app, { name, teamId: b.teamId || null, objectId: b.objectId || null, devOpsUrl: devOps, description, projKod, projKodDescription, isActive: b.isActive ?? app.isActive })
  for (const [fid, value] of Object.entries(b.fields ?? {})) {
    const field = db.appFields.find((f) => f.id === Number(fid)) ?? fail('Ett av fälten finns inte längre. Ladda om sidan.')
    const err = setValue(app, field, value)
    if (err) fail(err)
  }
  if (contacts) for (const kind of ['It', 'Verksamhet']) replaceContacts(app, kind, contacts[kind])
  if (assignmentIds) app.assignmentIds = [...app.assignmentIds.filter((x) => assignmentIds.includes(x)), ...assignmentIds.filter((x) => !app.assignmentIds.includes(x))]
  // Adressen: vald adress, annars följer den namnet om den var automatisk.
  if (app.id) {
    if (slug && slug !== app.slug) changeSlug('app', app, slug)
    else if (!slug && oldName) followRename('app', app, oldName, name)
  } else if (slug) app.slug = slug

  const after = appSnapshot(app)
  const parts = before
    .map(([label, v], i) => [label, v, after[i][1]])
    .filter(([, a, z]) => (a ?? '') !== (z ?? ''))
    .map(([label, a, z]) => `${label}: ${show(a)} → ${show(z)}`)
  if (oldDescription !== description) parts.push('beskrivningen ändrades')
  if (oldProjKodDescription !== projKodDescription) parts.push('beskrivningen av projektkoden ändrades')
  return parts.join(', ')
}

on('GET', '/api/applications', () =>
  db.applications
    .filter((a) => isPlanner() || a.isActive)
    .sort((a, b) => svSort(a.name, b.name))
    .map(appListDto),
)
on('GET', '/api/applications/page/([^/]+)', (q, __, slug) => {
  const app = resolveSlug('app', slug)
  if (!app || (!app.isActive && !isPlanner())) fail('Hittades inte.', 404)
  const y = Number(q.get('year')) >= 2000 && Number(q.get('year')) <= 2100 ? Number(q.get('year')) : new Date().getFullYear()
  const team = db.teams.find((t) => t.id === app.teamId)
  const obj = db.objects.find((o) => o.id === app.objectId)
  const assignments = orderedAsgs(app).map((a) => {
    const own = db.allocations.filter((x) => x.assignmentId === a.id)
    const ids = new Set(own.map((x) => x.id))
    const months = db.months.filter((m) => ids.has(m.allocationId))
    const o = db.objects.find((x) => x.id === a.objectId)
    const people = [...new Set(own.map((x) => x.resourceId))]
      .map((id) => db.resources.find((r) => r.id === id))
      .filter((r) => r && (r.isActive || isPlanner()))
      .sort(byOrder)
      .map((p) => ({ id: p.id, name: p.name, slug: p.slug }))
    return {
      id: a.id, name: a.name, status: a.status, objectName: o?.name ?? null, objectColor: o?.color ?? null, timeCodes: codeDtos(a.timeCodes), inheritedCode: inheritedOf(a), people,
      estimatedHours: a.estimatedHours, plannedYear: total(months.filter((m) => m.year === y).map((m) => m.hours)), plannedTotal: total(months.map((m) => m.hours)),
      otherApplications: db.applications.filter((x) => x.id !== app.id && x.assignmentIds.includes(a.id)).length,
      upgradeOptionId: a.upgradeOptionId ?? null,
    }
  })
  return {
    id: app.id, name: app.name, slug: app.slug, isActive: app.isActive,
    team: team ? { id: team.id, name: team.name, slug: team.slug, color: team.color } : null,
    object: obj ? { id: obj.id, name: obj.name, owner: obj.owner ?? null, color: obj.color } : null,
    devOpsUrl: app.devOpsUrl ?? null, description: app.description ?? null,
    projKod: app.projKod ?? null, projKodDescription: app.projKodDescription ?? null,
    fields: orderedFields().map((f) => {
      const stored = app.values[f.id] ?? null
      if (f.type !== 'Lista' || stored == null) return { fieldId: f.id, name: f.name, type: f.type, value: stored, multiple: !!f.multiple, values: null }
      const views = valuesOf(stored).map((value) => {
        const o = f.options.find((x) => same(x.value, value))
        const lifecycle = o ? lcEffective(o) : null
        return {
          value, optionId: o?.id ?? null, lifecycle, supportEndsOn: o?.supportEndsOn ?? null,
          lifecycleText: o ? describeLifecycle(lifecycle, o.supportEndsOn ?? null) : null,
          eolRef: o && !o.eolPaused ? refOf(o, f) : null, eolSyncedAt: o?.eolSyncedAt ?? null,
        }
      })
      // Larmet utgår från det värde som först når slutdatum.
      const first = views.filter((v) => v.optionId).sort((a, b) => LC_RANK[b.lifecycle] - LC_RANK[a.lifecycle] || (a.supportEndsOn ?? '9999').localeCompare(b.supportEndsOn ?? '9999'))[0]
      return {
        fieldId: f.id, name: f.name, type: f.type, optionId: null, lifecycle: null, supportEndsOn: null, lifecycleText: null, eolRef: null, eolSyncedAt: null,
        ...first, value: showValue(stored), multiple: !!f.multiple, values: f.multiple || views.length > 1 ? views : null,
      }
    }),
    contacts: [...app.contacts]
      .sort((a, b) => (a.kind === b.kind ? 0 : a.kind === 'It' ? -1 : 1) || a.sortOrder - b.sortOrder)
      .map((c) => ({ id: c.id, kind: c.kind, name: c.name, role: c.role ?? null, email: c.email ?? null })),
    assignments, year: y,
    recentChanges: db.changes.filter((c) => c.entityType === 'Applikation' && c.entityId === app.id).reverse().slice(0, 6),
    canEdit: isPlanner(), lastEdit: lastEdit('Applikation', app.id),
  }
})
on('POST', '/api/applications', (_, b) => {
  planner()
  const app = { id: 0, name: null, slug: null, teamId: null, objectId: null, devOpsUrl: null, description: null, projKod: null, projKodDescription: null, isActive: true, createdAt: nowIso(), values: {}, contacts: [], assignmentIds: [] }
  applyApp(app, b)
  app.slug ??= uniqueSlug('app', slugify(app.name), 'applikation')
  app.id = nextId('applications')
  db.applications.push(app)
  log('Applikation', app.id, 'Skapad', `Applikationen ${app.name} skapades${app.teamId ? ` (${nameOf(db.teams, app.teamId)})` : ''}`)
  return { id: app.id, slug: app.slug }
})
on('PUT', '/api/applications/:id', (_, b, id) => {
  planner()
  const app = db.applications.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const summary = applyApp(app, b)
  log('Applikation', app.id, 'Ändrad', `Applikationen ${app.name} ändrades${summary ? `: ${summary}` : ''}`)
  return { id: app.id, slug: app.slug }
})
on('DELETE', '/api/applications/:id', (_, __, id) => {
  planner()
  const app = db.applications.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  db.applications = db.applications.filter((x) => x.id !== id)
  db.aliases = db.aliases.filter((a) => !(a.kind === 'app' && a.targetId === id))
  log('Applikation', id, 'Borttagen', `Applikationen ${app.name} togs bort`)
  return null
})

// Fälten som admin styr
function fieldDtos() {
  const issues = new Map(eolReview().filter((i) => isIssue(i.kind)).map((i) => [i.optionId, i]))
  return orderedFields().map((f) => {
    const own = db.applications.map((a) => a.values[f.id]).filter((v) => v != null)
    return {
      id: f.id, name: f.name, type: f.type, showInTable: f.showInTable, sortOrder: f.sortOrder, used: own.length, eolProduct: f.eolProduct ?? null, multiple: !!f.multiple,
      options: [...f.options]
        .sort((a, b) => a.sortOrder - b.sortOrder || svSort(a.value, b.value))
        .map((o) => {
          const effective = lcEffective(o)
          return {
            id: o.id, value: o.value, used: own.filter((v) => hasValue(v, o.value)).length, lifecycle: o.lifecycle ?? 'Aktuell',
            supportEndsOn: o.supportEndsOn ?? null, effective, text: describeLifecycle(effective, o.supportEndsOn ?? null),
            eolProduct: o.eolProduct ?? null, eolRelease: o.eolRelease ?? null, eolRef: o.eolPaused ? null : refOf(o, f), eolPaused: !!o.eolPaused,
            eolSyncedAt: o.eolSyncedAt ?? null, eolChangedAt: o.eolChangedAt ?? null, eolPreviousEndsOn: o.eolPreviousEndsOn ?? null,
            eolIgnore: !!o.eolIgnore, issue: issues.get(o.id)?.kind ?? null, issueHint: issues.get(o.id)?.why ?? null,
          }
        }),
    }
  })
}
// Ett värde med id byter namn (och applikationernas värden följer med), ett utan id läggs till och ett som saknas
// tas bort, men bara om ingen applikation använder det.
function applyOptions(field, options, changes) {
  const wanted = []
  for (const o of options ?? []) {
    const v = cleanText(o.value)
    if (!v) continue
    if (v.length > 100) fail(`Värdet ${v} är för långt (högst 100 tecken).`)
    if (wanted.some((w) => same(w.value, v))) fail(`Värdet ${v} finns två gånger.`)
    const year = o.supportEndsOn ? Number(String(o.supportEndsOn).slice(0, 4)) : null
    if (o.supportEndsOn && !(/^\d{4}-\d{2}-\d{2}$/.test(o.supportEndsOn) && year >= 2000 && year <= 2100)) fail(`${v}: datumet när supporten upphör ser inte rätt ut.`)
    if (o.lifecycle && !LC_LOG[o.lifecycle]) fail(`${v}: okänd livscykel.`)
    wanted.push({ existing: o.id ? (field.options.find((x) => x.id === o.id) ?? null) : null, value: v, request: o })
  }
  let removed = field.options.filter((x) => !wanted.some((w) => w.existing === x))
  for (const r of removed) {
    if (wanted.some((w) => !w.existing && same(w.value, r.value))) continue
    const n = db.applications.filter((a) => hasValue(a.values[field.id], r.value)).length
    if (n) fail(`Värdet ${r.value} används av ${n} ${n === 1 ? 'applikation' : 'applikationer'} och kan inte tas bort. Byt värde på dem först.`, 409)
  }
  wanted.forEach(({ existing, value, request }, i) => {
    existing ??= removed.find((r) => same(r.value, value)) ?? null
    if (!existing) {
      const added = { id: nextId('fieldOptions'), value, sortOrder: i + 1, lifecycle: 'Aktuell', supportEndsOn: null }
      setLifecycle(added, request)
      field.options.push(added)
      const lc = added.lifecycle !== 'Aktuell' || added.supportEndsOn ? ` (${lcLogText(added.lifecycle, added.supportEndsOn)})` : ''
      changes?.push(`nytt värde ${value}${lc}`)
      return
    }
    removed = removed.filter((r) => r !== existing)
    if (existing.value !== value) {
      changes?.push(`${existing.value} → ${value}`)
      db.applications.forEach((a) => hasValue(a.values[field.id], existing.value) && (a.values[field.id] = replaceValue(a.values[field.id], existing.value, value)))
      existing.value = value
    }
    const before = lcLogText(existing.lifecycle, existing.supportEndsOn)
    // Ändrar admin ett hämtat datum tar admin över det (v1.24): det hämtas inte längre.
    if (request?.lifecycle && (request.supportEndsOn || null) !== (existing.supportEndsOn ?? null) && !existing.eolPaused && linkOf(existing, field)) {
      existing.eolPaused = true
      existing.eolChangedAt = null
      changes?.push(`${value}: datumet sätts för hand i stället för från endoflife.date`)
    }
    setLifecycle(existing, request)
    const after = lcLogText(existing.lifecycle, existing.supportEndsOn)
    if (before !== after) changes?.push(`${value}: ${before} → ${after}`)
    existing.sortOrder = i + 1
  })
  for (const r of removed) {
    field.options = field.options.filter((x) => x !== r)
    clearUpgrades([r.id])
    changes?.push(`tog bort ${r.value}`)
  }
}
// Utan livscykel i anropet (äldre klient) behålls den som finns.
function setLifecycle(option, req) {
  if (req?.lifecycle) Object.assign(option, { lifecycle: req.lifecycle, supportEndsOn: req.supportEndsOn || null })
  else if (req?.supportEndsOn) option.supportEndsOn = req.supportEndsOn
}
// Uppgraderingsuppdrag för ett värde som tas bort blir vanliga uppdrag.
const clearUpgrades = (optionIds) => db.assignments.forEach((a) => optionIds.includes(a.upgradeOptionId) && (a.upgradeOptionId = null))
on('GET', '/api/applications/fields', () => fieldDtos())
on('POST', '/api/applications/fields', (_, b) => {
  admin()
  const name = cleanText(b.name) ?? fail('Fältet måste ha ett namn.')
  if (name.length > 60) fail('Namnet får vara högst 60 tecken.')
  if (db.appFields.length >= 40) fail('Högst 40 fält.')
  if (db.appFields.some((f) => same(f.name, name))) fail(`Det finns redan ett fält som heter ${name}.`, 409)
  const f = { id: nextId('appFields'), name, type: b.type ?? 'Lista', showInTable: b.showInTable ?? true, multiple: (b.type ?? 'Lista') === 'Lista' && !!b.multiple, sortOrder: Math.max(0, ...db.appFields.map((x) => x.sortOrder)) + 1, options: [] }
  if (f.type === 'Lista') applyOptions(f, b.options)
  db.appFields.push(f)
  log('Applikationsfält', f.id, 'Skapad', `Fältet ${f.name} (${FIELD_TYPES[f.type]}) lades till i applikationsregistret`)
  return fieldDtos().find((x) => x.id === f.id)
})
on('PUT', '/api/applications/fields/order', (_, ids) => {
  admin()
  const order = [...new Set([...ids, ...orderedFields().map((f) => f.id)])]
  db.appFields.forEach((f) => (f.sortOrder = order.indexOf(f.id) + 1))
  log('Applikationsfält', null, 'Omprioriterad', `Ordningen på applikationsfälten ändrades: ${orderedFields().map((f) => f.name).join(', ')}`)
  return null
})
on('PUT', '/api/applications/fields/:id', (_, b, id) => {
  admin()
  const f = db.appFields.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const name = cleanText(b.name) ?? f.name
  if (name.length > 60) fail('Namnet får vara högst 60 tecken.')
  if (db.appFields.some((x) => x.id !== id && same(x.name, name))) fail(`Det finns redan ett fält som heter ${name}.`, 409)
  const type = b.type ?? f.type
  const changes = []
  const multiple = type === 'Lista' && (b.multiple ?? !!f.multiple)
  // Flera värden kan bara stängas av när ingen applikation har mer än ett (v1.31).
  const many = db.applications.filter((a) => valuesOf(a.values[id]).length > 1).length
  if (f.multiple && !multiple && many) fail(`${many} ${many === 1 ? 'applikation har' : 'applikationer har'} flera värden i ${f.name}. Välj ett värde på dem först.`, 409)
  const d = diff(['Namn', f.name, name], ['Typ', FIELD_TYPES[f.type], FIELD_TYPES[type]], ['Kolumn i registret', f.showInTable, b.showInTable ?? f.showInTable], ['Flera värden', !!f.multiple, multiple])
  if (d) changes.push(d)
  if (b.eolProduct != null) {
    const product = b.eolProduct.trim() || null
    if (product && !isValidProduct(product)) fail('Produkten ska skrivas som på endoflife.date, t.ex. nodejs.')
    if (product !== (f.eolProduct ?? null)) changes.push(product ? `följer ${product} på endoflife.date` : 'följer inte längre endoflife.date')
    f.eolProduct = product
  }
  if (type === 'Lista' && b.options) applyOptions(f, b.options, changes)
  else if (type === 'Lista' && f.type !== 'Lista') {
    // Från text till lista: värdena som redan finns blir listans värden.
    const values = []
    for (const v of db.applications.flatMap((a) => valuesOf(a.values[id])).filter((v) => v.length <= 100)) if (!values.some((x) => same(x, v))) values.push(v)
    for (const v of values.sort(svSort)) if (!f.options.some((o) => same(o.value, v))) f.options.push({ id: nextId('fieldOptions'), value: v, sortOrder: f.options.length + 1 })
  }
  Object.assign(f, { name, type, showInTable: b.showInTable ?? f.showInTable, multiple })
  if (changes.length) log('Applikationsfält', f.id, 'Ändrad', `Fältet ${f.name} ändrades: ${changes.join(', ')}`)
  if (f.eolProduct && b.eolProduct != null) eolRun((o) => f.options.includes(o))
  return fieldDtos().find((x) => x.id === f.id)
})
on('DELETE', '/api/applications/fields/:id', (_, __, id) => {
  admin()
  const f = db.appFields.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const used = db.applications.filter((a) => a.values[id] != null).length
  db.appFields = db.appFields.filter((x) => x.id !== id)
  clearUpgrades(f.options.map((o) => o.id))
  db.applications.forEach((a) => delete a.values[id])
  log('Applikationsfält', id, 'Borttagen', `Fältet ${f.name} togs bort${used ? ` (${used} applikationer hade ett värde)` : ''}`)
  return null
})

// ---------- endoflife.date (v1.24), samma regler som Endpoints/EndOfLifeEndpoints.cs ----------
// Demoläget når inte endoflife.date. Svaren kommer från en liten egen lista med de verkliga datumen, där .NET 10
// har fått ett nytt datum så att sammanfattningen efter en hämtning visar något.
const rel = (name, eolFrom, extra = {}) => ({ name, label: name, releaseDate: null, isLts: false, eolFrom, isEol: !!eolFrom && eolFrom <= todayStr(), eoasFrom: null, ...extra })
const todayStr = () => new Date().toISOString().slice(0, 10)
const DEMO_EOL = {
  dotnet: { label: '.NET', releases: () => [rel('10.0', '2028-11-10', { isLts: true }), rel('9.0', '2026-11-10'), rel('8.0', '2026-11-10', { isLts: true }), rel('6.0', '2024-11-12'), rel('3.1', '2022-12-13')] },
  dotnetfx: { label: '.NET Framework', releases: () => [rel('4.8.1', null), rel('4.8', null), rel('4.7.2', null), rel('4.6.1', '2022-04-26')] },
  nodejs: { label: 'Node.js', releases: () => [rel('24', '2028-04-30', { isLts: true }), rel('22', '2027-04-30', { isLts: true }), rel('20', '2026-04-30', { isLts: true }), rel('18', '2025-04-30', { isLts: true })] },
  vue: { label: 'Vue', releases: () => [rel('3', null), rel('2', '2023-12-31')] },
  angularjs: { label: 'AngularJS', releases: () => [rel('1', '2021-12-31')] },
  angular: { label: 'Angular', releases: () => [rel('20', '2026-11-28'), rel('19', '2026-05-19'), rel('18', '2025-11-21')] },
  react: { label: 'React', releases: () => [rel('19', null), rel('18', null), rel('17', null)] },
  'spring-boot': { label: 'Spring Boot', releases: () => [rel('3.5', '2026-06-30'), rel('3.4', '2025-12-31')] },
  'eclipse-temurin': { label: 'Eclipse Temurin', releases: () => [rel('25', '2031-09-30', { isLts: true }), rel('21', '2029-12-31', { isLts: true }), rel('17', '2027-10-31', { isLts: true })] },
  postgresql: { label: 'PostgreSQL', releases: () => [rel('17', '2029-11-08'), rel('16', '2028-11-09')] },
}
const eolProduct = (p) => {
  const x = DEMO_EOL[p]
  return x ? { name: p, label: x.label, releases: x.releases() } : null
}
function eolReview() {
  const values = db.applications.flatMap((a) =>
    db.appFields.filter((f) => a.values[f.id] != null).flatMap((f) => valuesOf(a.values[f.id]).map((value) => ({ fieldId: f.id, value, appId: a.id, appName: a.name }))),
  )
  const releases = Object.fromEntries(Object.keys(DEMO_EOL).map((p) => [p, eolProduct(p).releases]))
  return reviewItems(orderedFields(), values, releases)
}
// Hämtar datumen för de kopplade värdena (alla, eller de som only väljer). Ett nytt datum gäller direkt.
function eolRun(only = null) {
  const started = Date.now()
  const linked = db.appFields
    .filter((f) => f.type === 'Lista')
    .flatMap((f) => f.options.map((o) => ({ f, o, link: linkOf(o, f) })))
    .filter((x) => x.link && (!only || only(x.o)))
  const todo = linked.filter((x) => !x.o.eolPaused)
  const products = [...new Set(todo.map((x) => x.link.product))]
  const changes = []
  const errors = []
  let unchanged = 0
  for (const { f, o, link } of todo) {
    const label = optionLabel(f.name, o.value)
    const p = eolProduct(link.product)
    if (!p) {
      errors.push({ optionId: o.id, label, reason: `Produkten ${link.product} finns inte på endoflife.date.` })
      continue
    }
    const r = matchRelease(p.releases, link.release)
    if (!r) {
      errors.push({ optionId: o.id, label, reason: `Versionen ${link.release} finns inte för ${p.name} på endoflife.date.` })
      continue
    }
    o.eolSyncedAt = nowIso()
    const before = lcEffective(o)
    let lifecycle = o.lifecycle ?? 'Aktuell'
    if (r.isEol && !r.eolFrom) lifecycle = 'EjSupporterad'
    if ((r.eolFrom ?? null) === (o.supportEndsOn ?? null) && lifecycle === (o.lifecycle ?? 'Aktuell')) {
      unchanged++
      continue
    }
    const from = o.supportEndsOn ?? null
    if ((r.eolFrom ?? null) !== from) Object.assign(o, { eolPreviousEndsOn: from, supportEndsOn: r.eolFrom ?? null, eolChangedAt: nowIso() })
    o.lifecycle = lifecycle
    const after = lcEffective(o)
    changes.push({ optionId: o.id, label, from, to: r.eolFrom ?? null, effective: after, text: describeLifecycle(after, r.eolFrom ?? null), lifecycleChanged: before !== after })
  }
  return {
    at: new Date(started).toISOString(), by: me()?.displayName ?? 'System', seconds: 0.4, checked: todo.length, products: products.length,
    newDates: changes.filter((c) => c.from !== c.to).length, lifecycleChanged: changes.filter((c) => c.lifecycleChanged).length,
    failed: errors.length, unchanged, paused: linked.length - todo.length, changes, errors,
  }
}
function eolStatus() {
  const linked = db.appFields.filter((f) => f.type === 'Lista').flatMap((f) => f.options.filter((o) => linkOf(o, f)))
  return {
    lastRun: db.eol?.lastRun ?? null, lastRunBy: db.eol?.lastRunBy ?? null, lastResult: db.eol?.lastResult ?? null,
    linked: linked.filter((o) => !o.eolPaused).length, paused: linked.filter((o) => o.eolPaused).length,
    toReview: eolReview().filter((i) => isIssue(i.kind)).length,
  }
}
const optionWithField = (id) => optionById(id) ?? fail('Hittades inte.', 404)
const D = (d) => d ?? '–'
function eolLink(f, o, product, release) {
  Object.assign(o, { eolProduct: f.eolProduct === product && !release ? null : product, eolRelease: release ?? null, eolPaused: false, eolIgnore: false })
  const link = linkOf(o, f)
  if (!link) return 'Värdet har ingen version att koppla.'
  if (!eolProduct(link.product)) return `Produkten ${link.product} finns inte på endoflife.date. Kopplingen sparades.`
  const r = eolRun((x) => x === o)
  return r.errors[0]?.reason ?? null
}
on('GET', '/api/applications/endoflife/status', () => {
  admin()
  return eolStatus()
})
on('POST', '/api/applications/endoflife/sync', () => {
  admin()
  const result = eolRun()
  db.eol = { lastRun: result.at, lastRunBy: result.by, lastResult: result }
  const details = [...result.changes.map((c) => `${c.label}: ${D(c.from)} → ${D(c.to)}`), ...result.errors.map((e) => `${e.label}: ${e.reason}`)]
  log('Applikationsfält', null, 'Hämtat', `Livscykeln hämtades från endoflife.date: ${result.checked} värden kontrollerade, ${syncShort(result)}${details.length ? `. ${details.join(', ')}` : ''}`)
  return eolStatus()
})
on('GET', '/api/applications/endoflife/products', (q) => {
  admin()
  const query = squash(q.get('q') ?? '')
  const all = Object.keys(DEMO_EOL).map((name) => ({ name, label: DEMO_EOL[name].label }))
  const rank = (p) => (squash(p.name) === query || squash(p.label) === query ? 0 : squash(p.name).startsWith(query) || squash(p.label).startsWith(query) ? 1 : 2)
  const products = (query ? all.filter((p) => squash(p.name).includes(query) || squash(p.label).includes(query)) : all).sort((a, b) => rank(a) - rank(b) || a.name.localeCompare(b.name))
  const value = q.get('value')
  const suggested = []
  if (value) {
    const p = parseValue(value)
    if (p.product) {
      const r = p.version ? defaultRelease(p.product.slug, p.version) : null
      suggested.push({ value, text: `${p.product.slug}${r ? ` ${r}` : ''}`, product: p.product.slug, release: r })
    }
  }
  return { products: products.slice(0, 30), suggested, error: null }
})
on('GET', '/api/applications/endoflife/products/([^/]+)', (_, __, name) => {
  admin()
  const p = eolProduct(name) ?? fail(`Produkten ${name} finns inte på endoflife.date.`, 404)
  return {
    name: p.name, label: p.label, error: null, fetchedAt: nowIso(),
    releases: p.releases.map((r) => {
      const effective = effectiveLifecycle(r.isEol && !r.eolFrom ? 'EjSupporterad' : 'Aktuell', r.eolFrom)
      return { ...r, effective, text: describeLifecycle(effective, r.eolFrom) }
    }),
  }
})
on('POST', '/api/applications/endoflife/link', (_, b) => {
  admin()
  const { f, o } = optionWithField(b.optionId)
  const label = optionLabel(f.name, o.value)
  let message = null
  if (!b.product?.trim()) {
    Object.assign(o, { eolProduct: null, eolRelease: null, eolPaused: !!f.eolProduct, eolSyncedAt: null, eolChangedAt: null })
    log('Applikationsfält', f.id, 'Ändrad', `${label} följer inte längre endoflife.date`)
  } else {
    if (!isValidProduct(b.product.trim())) fail('Välj en produkt.')
    message = eolLink(f, o, b.product.trim(), b.release?.trim() || null)
    log('Applikationsfält', f.id, 'Ändrad', `${label} kopplades till ${b.product.trim()}${b.release ? ` ${b.release}` : ''} på endoflife.date`)
  }
  return { field: fieldDtos().find((x) => x.id === f.id), message }
})
on('POST', '/api/applications/endoflife/keep/:id', (_, __, id) => {
  admin()
  const { f, o } = optionWithField(id)
  const from = o.supportEndsOn ?? null
  Object.assign(o, { supportEndsOn: o.eolPreviousEndsOn ?? null, eolPaused: true, eolChangedAt: null })
  log('Applikationsfält', f.id, 'Ändrad', `${optionLabel(f.name, o.value)}: tog över datumet från endoflife.date och behöll ${D(o.supportEndsOn)} (i stället för ${D(from)})`)
  return fieldDtos().find((x) => x.id === f.id)
})
on('POST', '/api/applications/endoflife/seen/:id', (_, __, id) => {
  admin()
  optionWithField(id).o.eolChangedAt = null
  return null
})
on('GET', '/api/applications/fields/review', () => {
  admin()
  return eolReview()
})
on('POST', '/api/applications/fields/review/apply', (_, b) => {
  admin()
  const { f, o } = optionWithField(b.optionId)
  const old = o.value
  const usedBy = (value) => db.applications.filter((a) => hasValue(a.values[f.id], value))
  const merge = (into) => {
    const apps = usedBy(o.value)
    apps.forEach((a) => (a.values[f.id] = replaceValue(a.values[f.id], o.value, into.value)))
    db.assignments.forEach((a) => a.upgradeOptionId === o.id && (a.upgradeOptionId = into.id))
    f.options = f.options.filter((x) => x !== o)
    return `${old} slogs ihop med ${into.value} (${apps.length} ${apps.length === 1 ? 'applikation' : 'applikationer'} flyttades)`
  }
  let text
  let message = null
  if (b.action === 'rename') {
    const value = clean(b.value) ?? fail('Ange ett nytt namn.')
    if (value.length > 100) fail('Namnet får vara högst 100 tecken.')
    const existing = f.options.find((x) => x !== o && same(x.value, value))
    if (existing) text = merge(existing)
    else {
      usedBy(old).forEach((a) => (a.values[f.id] = replaceValue(a.values[f.id], old, value)))
      o.value = value
      text = `${old} heter nu ${value}`
      if (b.product && isValidProduct(b.product)) {
        message = eolLink(f, o, b.product, b.release ?? null)
        text += ` och följer ${b.product}${b.release ? ` ${b.release}` : ''} på endoflife.date`
      }
    }
  } else if (b.action === 'merge') {
    const into = f.options.find((x) => x.id === b.intoOptionId && x !== o) ?? fail('Välj ett värde i samma fält att slå ihop med.')
    text = merge(into)
  } else if (b.action === 'link') {
    if (!b.product || !isValidProduct(b.product)) fail('Välj en produkt.')
    message = eolLink(f, o, b.product, b.release ?? null)
    text = `${old} kopplades till ${b.product}${b.release ? ` ${b.release}` : ''} på endoflife.date`
  } else if (b.action === 'ignore') {
    o.eolIgnore = b.ignore ?? true
    text = o.eolIgnore ? `${old} markerades som satt för hand med flit` : `${old} räknas som otolkat igen`
  } else if (b.action === 'split') {
    const chosen = Object.entries(b.versions ?? {}).map(([appId, v]) => [Number(appId), clean(v)]).filter(([, v]) => v)
    if (!chosen.length) fail('Välj version för minst en applikation.')
    const parts = []
    for (const [appId, value] of chosen) {
      const a = db.applications.find((x) => x.id === appId && hasValue(x.values[f.id], old))
      if (!a) continue
      let target = f.options.find((x) => same(x.value, value))
      if (!target) {
        target = { id: nextId('fieldOptions'), value, sortOrder: f.options.length + 1, lifecycle: 'Aktuell', supportEndsOn: null }
        f.options.push(target)
        const p = parseValue(value, f.eolProduct)
        if (!f.eolProduct && p.product && p.version) message = eolLink(f, target, p.product.slug, defaultRelease(p.product.slug, p.version)) ?? message
      }
      a.values[f.id] = replaceValue(a.values[f.id], old, target.value)
      parts.push(`${a.name}: ${target.value}`)
    }
    text = `${old} fick version per applikation (${parts.join(', ')})`
    if (!usedBy(old).length) {
      f.options = f.options.filter((x) => x !== o)
      text += `, och ${old} togs bort ur listan`
    }
  } else fail('Okänd åtgärd.')
  log('Applikationsfält', f.id, 'Ändrad', `Fältet ${f.name}: ${text}`)
  return { text, items: eolReview(), message }
})

// ---------- Livscykel och uppgraderingsuppdrag (v1.9), samma regler som Endpoints/LifecycleEndpoints.cs ----------
const LC_LOG = { Aktuell: 'Aktuell', Utgaende: 'Utgående', EjSupporterad: 'Ej supporterad' }
const LC_RANK = { Aktuell: 0, Utgaende: 1, EjSupporterad: 2 }
const lcLogText = (lc, endsOn) => LC_LOG[lc ?? 'Aktuell'] + (endsOn ? `, support upphör ${endsOn}` : '')
const lcEffective = (o) => effectiveLifecycle(o.lifecycle ?? 'Aktuell', o.supportEndsOn ?? null)
const lcLabel = (f, o) => optionLabel(f.name, o.value)
function optionById(id) {
  for (const f of db.appFields) {
    const o = f.options.find((x) => x.id === id)
    if (o) return { f, o }
  }
  return null
}
const upgradeLabel = (id) => {
  const x = id ? optionById(id) : null
  return x ? lcLabel(x.f, x.o) : null
}
// Listvärden som i dag är utgående eller inte supporteras och som används av minst en aktiv applikation.
function lifecycleUses(teamId = null, applicationId = null) {
  const apps = db.applications.filter((a) => a.isActive && (teamId == null || a.teamId === teamId) && (applicationId == null || a.id === applicationId))
  return db.appFields
    .filter((f) => f.type === 'Lista')
    .flatMap((f) => f.options.map((o) => ({ f, o, effective: lcEffective(o) })))
    .filter((u) => u.effective !== 'Aktuell')
    .map((u) => ({ ...u, apps: apps.filter((a) => hasValue(a.values[u.f.id], u.o.value)).sort((a, b) => svSort(a.name, b.name)) }))
    .filter((u) => u.apps.length)
    .sort((a, b) => LC_RANK[b.effective] - LC_RANK[a.effective] || b.apps.length - a.apps.length || svSort(lcLabel(a.f, a.o), lcLabel(b.f, b.o)))
}
// "Vue" för "Vue 2", ".NET" för ".NET Framework 4.8": värden i samma familj föreslås först.
const lcFamily = (value) => {
  const first = value.split(' ')[0]
  let end = 0
  while (end < first.length && !/[0-9]/.test(first[end])) end++
  return first.slice(0, end).toLowerCase()
}
function lcTargets(o, f) {
  const family = lcFamily(o.value)
  const list = f.options
    .filter((x) => x.id !== o.id && lcEffective(x) === 'Aktuell')
    .sort((a, b) => (lcFamily(b.value) === family) - (lcFamily(a.value) === family) || (b.supportEndsOn ?? '').localeCompare(a.supportEndsOn ?? '') || b.sortOrder - a.sortOrder)
  return { targets: list.map((x) => x.value), suggested: list.find((x) => lcFamily(x.value) === family)?.value ?? null }
}
on('GET', '/api/applications/lifecycle', (q) => {
  const teamId = Number(q.get('teamId')) || null
  const applicationId = Number(q.get('applicationId')) || null
  const upgrades = db.assignments.filter((a) => a.upgradeOptionId && a.status !== 'Klar').sort((a, b) => a.priority - b.priority)
  return {
    rows: lifecycleUses(teamId, applicationId).map((u) => {
      const own = upgrades.filter((a) => a.upgradeOptionId === u.o.id)
      const { targets, suggested } = lcTargets(u.o, u.f)
      return {
        optionId: u.o.id, fieldId: u.f.id, fieldName: u.f.name, value: u.o.value, label: lcLabel(u.f, u.o), lifecycle: u.effective,
        supportEndsOn: u.o.supportEndsOn ?? null, text: describeLifecycle(u.effective, u.o.supportEndsOn ?? null),
        eolRef: u.o.eolPaused ? null : refOf(u.o, u.f),
        applications: u.apps.map((a) => ({
          id: a.id, name: a.name, slug: a.slug, teamId: a.teamId, objectId: a.objectId, assignmentIds: own.filter((x) => a.assignmentIds.includes(x.id)).map((x) => x.id),
        })),
        assignments: own.map((a) => ({ id: a.id, name: a.name, status: a.status, objectId: a.objectId ?? null, estimatedHours: a.estimatedHours, applicationIds: appIdsOf(a.id) })),
        targets, suggestedTarget: suggested,
      }
    }),
    activeApplications: db.applications.filter((a) => a.isActive && (teamId == null || a.teamId === teamId)).length,
  }
})
on('POST', '/api/applications/upgrades', (_, b) => {
  planner()
  const found = optionById(b.optionId) ?? fail('Värdet finns inte längre. Ladda om sidan.', 404)
  const label = lcLabel(found.f, found.o)
  const target = cleanText(b.target)
  if (target && target.length > 100) fail('Värdet att uppgradera till är för långt.')
  const targetLabel = target ? optionLabel(found.f.name, target) : null
  const requester = cleanText(b.requester)
  if (requester && requester.length > 120) fail('Beställaren får vara högst 120 tecken.')
  const items = b.items ?? []
  let linkIds = [...new Set(b.linkApplicationIds ?? [])]
  if (!items.length && !linkIds.length) fail('Välj minst ett uppdrag att skapa.')
  if (items.length > 50) fail('Högst 50 uppdrag åt gången.')
  const appName = (id) => db.applications.find((a) => a.id === id)?.name
  const created = items.map((item) => {
    const name = cleanText(item.name) ?? fail('Varje uppdrag behöver ett namn.')
    if (name.length > 160) fail(`Namnet ${name.slice(0, 40)}… är för långt (högst 160 tecken).`)
    const hours = item.estimatedHours ?? 0
    if (!Number.isInteger(hours) || hours < 0 || hours > 1_000_000) fail(`${name}: ogiltigt estimat.`)
    const ids = [...new Set(item.applicationIds ?? [])]
    if (ids.some((id) => !appName(id))) fail('En av applikationerna finns inte längre. Ladda om sidan.')
    const objectId = item.objectId || null
    if (objectId && !db.objects.some((o) => o.id === objectId)) fail('Objektet finns inte.')
    return {
      a: {
        id: 0, name, objectId, estimatedHours: hours, status: 'Backlogg', priority: 0, startDate: null, endDate: null, requester, responsible: null,
        description: targetLabel ? `Uppgradering från ${label} till ${targetLabel}.` : `Uppgradering från ${label}.`, createdAt: nowIso(), timeCodes: [],
        upgradeOptionId: found.o.id,
      },
      ids,
    }
  })
  let linkTo = null
  if (linkIds.length) {
    linkTo = db.assignments.find((a) => a.id === b.linkAssignmentId) ?? fail('Uppdraget finns inte längre. Ladda om sidan.', 404)
    if (linkTo.status === 'Klar') fail(`${linkTo.name} är klart och kan inte få fler applikationer.`)
    if (linkIds.some((id) => !appName(id))) fail('En av applikationerna finns inte längre. Ladda om sidan.')
    linkIds = linkIds.filter((id) => !db.applications.find((a) => a.id === id).assignmentIds.includes(linkTo.id))
    for (const id of linkIds) db.applications.find((a) => a.id === id).assignmentIds.push(linkTo.id)
  }
  // Överst: de nya får prioritet 1, 2 … och resten flyttas ner. Sist: efter det som finns.
  if (b.place === 'top') {
    db.assignments.forEach((a) => (a.priority += created.length))
    created.forEach((c, i) => (c.a.priority = i + 1))
  } else {
    const max = Math.max(0, ...db.assignments.map((a) => a.priority))
    created.forEach((c, i) => (c.a.priority = max + i + 1))
  }
  const to = targetLabel ? ` till ${targetLabel}` : ''
  for (const c of created) {
    c.a.id = nextId('assignments')
    db.assignments.push(c.a)
    for (const id of c.ids) db.applications.find((a) => a.id === id).assignmentIds.push(c.a.id)
    const apps = c.ids.length ? ', ' + c.ids.map(appName).sort(svSort).join(', ') : ''
    log('Uppdrag', c.a.id, 'Skapad', `Uppgraderingsuppdrag ${c.a.name} skapades (${c.a.estimatedHours} h, Backlogg${apps}): ${label}${to}`, { assignmentId: c.a.id })
  }
  if (linkTo && linkIds.length)
    log('Uppdrag', linkTo.id, 'Ändrad', `${linkIds.map(appName).sort(svSort).join(', ')} kopplades till uppdrag ${linkTo.name} (uppgradering av ${label})`, { assignmentId: linkTo.id })
  return { created: created.map((c) => asgDto(c.a, 0)), linkedAssignmentId: linkTo?.id ?? null, linkedApplicationIds: linkIds }
})
// Ångra direkt efter att uppdragen skapades: tar bort dem och kopplingarna som lades till.
on('POST', '/api/applications/upgrades/undo', (_, b) => {
  planner()
  const ids = b.assignmentIds ?? []
  const remove = db.assignments.filter((a) => ids.includes(a.id) && a.upgradeOptionId)
  for (const a of remove) {
    const allocs = db.allocations.filter((x) => x.assignmentId === a.id).map((x) => x.id)
    db.months = db.months.filter((m) => !allocs.includes(m.allocationId))
    db.allocations = db.allocations.filter((x) => x.assignmentId !== a.id)
    db.assignments = db.assignments.filter((x) => x !== a)
    db.applications.forEach((x) => (x.assignmentIds = x.assignmentIds.filter((id) => id !== a.id)))
    log('Uppdrag', a.id, 'Borttagen', `Uppgraderingsuppdrag ${a.name} togs bort (ångrat)`, { assignmentId: a.id })
  }
  let unlinked = 0
  const linkTo = b.linkAssignmentId ? db.assignments.find((a) => a.id === b.linkAssignmentId) : null
  if (linkTo && b.linkApplicationIds?.length) {
    const apps = db.applications.filter((x) => b.linkApplicationIds.includes(x.id) && x.assignmentIds.includes(linkTo.id))
    apps.forEach((x) => (x.assignmentIds = x.assignmentIds.filter((id) => id !== linkTo.id)))
    unlinked = apps.length
    if (unlinked) log('Uppdrag', linkTo.id, 'Ändrad', `${apps.map((x) => x.name).sort(svSort).join(', ')} kopplades bort från uppdrag ${linkTo.name} (ångrat)`, { assignmentId: linkTo.id })
  }
  return { removed: remove.length, unlinked }
})

// Import av uppdragsmatrisen. Applikationer matchas på namn, tidkoden kopplar till uppdraget som har den.
on('POST', '/api/import/applications', (_, b) => {
  const isAdmin = planner().role === 'Admin'
  const columns = (b.columns ?? []).map((c) => String(c ?? 'skip').trim())
  const rows = b.rows ?? []
  if (!rows.length) fail('Inga rader att importera.')
  if (rows.length > 1000) fail('Högst 1000 rader åt gången.')
  const count = (k) => columns.filter((c) => c === k).length
  if (count('name') !== 1) fail('Koppla exakt en kolumn till Namn.')
  for (const k of ['team', 'object', 'devops', 'description', 'contactsIt', 'contactsBusiness', 'projKod', 'vhtKod', 'specKod']) if (count(k) > 1) fail('Samma fält är kopplat till två kolumner.')
  const fieldCols = columns.filter((c) => c.startsWith('field:'))
  if (new Set(fieldCols).size !== fieldCols.length) fail('Samma fält är kopplat till två kolumner.')
  if (!isAdmin && columns.some((c) => c.startsWith('newField:'))) fail('Bara admin kan lägga till nya fält. Koppla kolumnen till ett befintligt fält eller hoppa över den.')
  // Tidkoden: ProjKod och VHTKod behövs, SpecKod är valfri.
  const hasCode = columns.includes('projKod') && columns.includes('vhtKod')
  if (!hasCode && ['projKod', 'vhtKod', 'specKod'].some((k) => columns.includes(k))) fail('Koppla kolumnerna för tidkoden: ProjKod och VHTKod, och SpecKod om den finns.')
  if (b.teamId && !db.teams.some((t) => t.id === b.teamId)) fail('Teamet finns inte.')
  if (b.objectId && !db.objects.some((o) => o.id === b.objectId)) fail('Objektet finns inte.')

  const snapshot = JSON.stringify(db)
  const newFields = []
  const createdFields = new Set()
  const fieldOf = new Map()
  columns.forEach((c, i) => {
    if (c.startsWith('field:')) fieldOf.set(i, db.appFields.find((x) => x.id === Number(c.slice(6))) ?? fail('Ett av fälten finns inte längre. Ladda om sidan.'))
    else if (c.startsWith('newField:')) {
      const name = cleanText(c.slice(9))
      if (!name || name.length > 60) fail('Ogiltigt namn på nytt fält.')
      let f = db.appFields.find((x) => same(x.name, name))
      if (!f) {
        f = { id: nextId('appFields'), name, type: 'Lista', showInTable: true, sortOrder: Math.max(0, ...db.appFields.map((x) => x.sortOrder)) + 1, options: [] }
        db.appFields.push(f)
        createdFields.add(f)
        newFields.push(name)
      }
      fieldOf.set(i, f)
    }
  })
  const cell = (row, key) => {
    const i = columns.indexOf(key)
    return i >= 0 && i < row.length ? String(row[i] ?? '').trim() : ''
  }
  const created = new Map()
  const createdApps = new Set()
  const newAssignments = []
  const newValues = []
  const items = []
  const touched = []
  // Samma applikation kan stå på flera rader (en per uppdrag). Raderna läggs ihop.
  const seen = new Map()
  let links = 0

  rows.forEach((row, r) => {
    const rowNo = r + 2 // Rad 1 är rubrikerna.
    if (row.every((x) => !String(x ?? '').trim())) return
    const option = b.rowOptions?.[rowNo] ?? null
    const warnings = []
    const changes = []
    const failRow = (name, error) =>
      items.push({ row: rowNo, name, status: 'Fel', changes: [], warnings: [], error, timeCode: null, assignmentState: null, assignmentId: null, assignmentName: null, keptAssignments: [], objectId: null, objectName: null, isNew: false })
    const name = cleanText(cell(row, 'name'))
    if (!name) return failRow(null, 'Namn saknas. Raden hoppas över.')
    if (name.length > 120) return failRow(name, 'Namnet är för långt. Raden hoppas över.')
    if (seen.has(name.toLowerCase())) warnings.push(`Samma applikation som på rad ${seen.get(name.toLowerCase())}. Raderna läggs ihop.`)
    else seen.set(name.toLowerCase(), rowNo)

    let app = db.applications.find((a) => same(a.name, name))
    if (!app) {
      app = newApp(name)
      db.applications.push(app)
      createdApps.add(app)
    }
    // Nya applikationer visar inga ändringar, bara att de skapas.
    const isNew = createdApps.has(app)

    // Team: kolumnen, annars valt team för nya applikationer och för dem som saknar team.
    const teamCell = cell(row, 'team')
    let team = null
    if (teamCell) {
      team = db.teams.find((t) => same(t.name, teamCell) || same(t.slug, teamCell)) ?? null
      if (!team) warnings.push(`Teamet ${teamCell} finns inte. Teamet ändras inte.`)
    } else if (b.teamId && !app.teamId) team = db.teams.find((t) => t.id === b.teamId)
    if (team && app.teamId !== team.id) {
      if (!isNew) changes.push(`Team: ${nameOf(db.teams, app.teamId) ?? '–'} → ${team.name}`)
      app.teamId = team.id
    }
    // Objekt: val på raden, kolumnen, annars valt objekt för nya och dem som saknar objekt.
    const objectCell = cell(row, 'object')
    let obj = null
    if (option?.objectId) obj = db.objects.find((o) => o.id === option.objectId) ?? null
    else if (objectCell) {
      obj = db.objects.find((o) => same(o.name, objectCell)) ?? null
      if (!obj) warnings.push(`Objektet ${objectCell} finns inte. Objektet ändras inte.`)
    } else if (b.objectId && !app.objectId) obj = db.objects.find((o) => o.id === b.objectId)
    if (obj && app.objectId !== obj.id) {
      if (!isNew) changes.push(`Objekt: ${nameOf(db.objects, app.objectId) ?? '–'} → ${obj.name}`)
      app.objectId = obj.id
    }
    const devOps = cleanText(cell(row, 'devops'))
    if (devOps) {
      if (!isHttpUrl(devOps)) warnings.push('Länken till DevOps börjar inte med https:// och hoppas över.')
      else if (app.devOpsUrl !== devOps) {
        if (!isNew) changes.push('DevOps-länken ändras')
        app.devOpsUrl = devOps
      }
    }
    const description = cell(row, 'description')
    if (description && app.description !== description) {
      if (description.length > 2000) warnings.push('Beskrivningen är för lång och hoppas över.')
      else {
        if (!isNew) changes.push('beskrivningen ändras')
        app.description = description
      }
    }
    for (const [i, field] of fieldOf) {
      const value = cleanText(i < row.length ? String(row[i] ?? '') : null)
      if (!value || value === '–' || value === '-') continue
      const old = app.values[field.id] ?? null
      if (old !== null && same(old, value)) continue
      const isNewOption = field.type === 'Lista' && !field.options.some((o) => same(o.value, value))
      const added = []
      const err = setValue(app, field, value, added)
      if (err) {
        warnings.push(`${err} Värdet hoppas över.`)
        continue
      }
      if (isNewOption && !createdFields.has(field)) warnings.push(`Värdet ”${value}” finns inte för ${field.name} och läggs till som nytt värde.`)
      added.forEach((a) => !newValues.includes(a) && newValues.push(a))
      if (!isNew) changes.push(`${field.name}: ${old ?? '–'} → ${value}`)
    }
    for (const [key, kind, label] of [
      ['contactsIt', 'It', 'Kontaktpersoner IT'],
      ['contactsBusiness', 'Verksamhet', 'Kontaktpersoner verksamheten'],
    ]) {
      const c = cell(row, key)
      if (!c) continue
      const names = splitNames(c)
      const tooLong = names.find((n) => n.length > 120)
      if (tooLong) {
        warnings.push(`${label}: namnet ${tooLong.slice(0, 20)}… är för långt och hoppas över.`)
        continue
      }
      const old = contactNames(app, kind).join(', ')
      if (same(old, names.join(', '))) continue
      replaceContacts(app, kind, names.map((n) => ({ name: n })), true)
      if (!isNew) changes.push(`${label}: ${old || '–'} → ${names.join(', ')}`)
    }

    // Tidkoden kopplar applikationen till uppdraget som har den.
    let timeCode = null
    let state = null
    let asgId = null
    let asgName = null
    let kept = []
    if (hasCode) {
      const code = { projKod: cleanPart(cell(row, 'projKod')), vhtKod: cleanPart(cell(row, 'vhtKod')), specKod: cleanPart(cell(row, 'specKod')) }
      if (code.projKod || code.vhtKod || code.specKod) {
        const err = codePartError('ProjKod', code.projKod) ?? codePartError('VHTKod', code.vhtKod) ?? codePartError('SpecKod', code.specKod)
        if (err) warnings.push(`Tidkoden hoppas över: ${err}`)
        else {
          timeCode = codeText(code)
          let target = db.assignments.find((a) => (a.timeCodes ?? []).some((c) => sameCode(c, code))) ?? null
          if (target) state = 'link'
          else {
            const choice = String(option?.assignment ?? 'create')
            if (choice === 'none') state = 'none'
            else if (/^\d+$/.test(choice)) {
              target = db.assignments.find((a) => a.id === Number(choice)) ?? null
              if (!target) warnings.push('Det valda uppdraget finns inte.')
              else {
                state = 'existing'
                target.timeCodes = [...(target.timeCodes ?? [])]
                target.timeCodes.push({ id: nextId('timeCodes'), ...code, label: null, isDefault: target.timeCodes.length === 0, sortOrder: target.timeCodes.length + 1 })
              }
            } else {
              state = 'create'
              target = {
                id: nextId('assignments'), name, objectId: app.objectId ?? null, estimatedHours: 0, status: 'Backlogg',
                priority: Math.max(0, ...db.assignments.map((x) => x.priority)) + 1, startDate: null, endDate: null, requester: null, responsible: null,
                description: null, createdAt: nowIso(), timeCodes: [{ id: nextId('timeCodes'), ...code, label: null, isDefault: true, sortOrder: 1 }],
              }
              db.assignments.push(target)
              created.set(timeCode, target)
              newAssignments.push(`${name} (${timeCode})`)
            }
          }
          if (target) {
            asgId = [...created.values()].includes(target) ? null : target.id
            asgName = target.name
            if (app.assignmentIds.includes(target.id)) state = 'linked'
            else {
              app.assignmentIds.push(target.id)
              links++
              if (!isNew) changes.push(`kopplas till ${target.name}`)
            }
            kept = app.assignmentIds.filter((id) => id !== target.id).map((id) => nameOf(db.assignments, id)).filter(Boolean)
          } else if (state === 'none') warnings.push('Inget uppdrag har tidkoden. Applikationen sparas utan uppdrag.')
        }
      }
    }

    const status = isNew ? 'Ny' : changes.length ? 'Uppdateras' : 'Oförändrad'
    const earlier = touched.find((t) => t.app === app)
    if (earlier) earlier.changes.push(...changes)
    else if (isNew || changes.length) touched.push({ app, isNew, changes: [...changes] })
    items.push({
      row: rowNo, name, status, changes, warnings, error: null, timeCode, assignmentState: state, assignmentId: asgId, assignmentName: asgName,
      keptAssignments: kept, objectId: app.objectId ?? null, objectName: nameOf(db.objects, app.objectId), isNew,
    })
  })

  // Räknas per applikation, inte per rad.
  const matched = new Set(items.filter((i) => i.status !== 'Fel').map((i) => i.name.toLowerCase())).size
  const nNew = touched.filter((t) => t.isNew).length
  const nUpdated = touched.length - nNew
  const result = {
    rows: items.length, new: nNew, updated: nUpdated, unchanged: matched - nNew - nUpdated, errors: items.filter((i) => i.status === 'Fel').length,
    warnings: items.filter((i) => i.warnings.length).length, links, newAssignments, newValues, newFields, items, applied: !b.dryRun,
  }
  if (b.dryRun) {
    db = JSON.parse(snapshot)
    return result
  }
  for (const t of touched)
    log('Applikation', t.app.id, t.isNew ? 'Skapad' : 'Ändrad', t.isNew ? `Applikationen ${t.app.name} importerades från uppdragsmatrisen` : `Applikationen ${t.app.name} uppdaterades från uppdragsmatrisen: ${t.changes.join(', ')}`)
  for (const a of created.values())
    log('Uppdrag', a.id, 'Skapad', `Uppdrag ${a.name} skapades i backloggen vid import av uppdragsmatrisen (tidkod ${describeCodes(a.timeCodes)})`, { assignmentId: a.id })
  log('Import', null, 'Importerad', `Uppdragsmatrisen importerades: ${nNew} nya och ${nUpdated} uppdaterade applikationer, ${links} kopplingar till uppdrag${newAssignments.length ? `, ${newAssignments.length} nya uppdrag i backloggen` : ''}`)
  return result
})

// ---------- Uppdragssidan (v1.11, samma som AssignmentEndpoints.cs) ----------
on('GET', '/api/assignments/:id/page', (q, _, id) => {
  const a = db.assignments.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const planner = isPlanner()
  const y = Number(q.get('year')) >= 2000 && Number(q.get('year')) <= 2100 ? Number(q.get('year')) : new Date().getFullYear()
  const teamRef = (teamId) => {
    const t = db.teams.find((x) => x.id === teamId)
    return t && (t.isActive || planner) ? { id: t.id, name: t.name, slug: t.slug, color: t.color } : null
  }
  const applications = db.applications
    .filter((x) => x.assignmentIds.includes(id) && (planner || x.isActive))
    .sort((p, r) => svSort(p.name, r.name))
    .map((x) => ({ id: x.id, name: x.name, slug: x.slug, isActive: x.isActive, team: teamRef(x.teamId), projKod: x.projKod ?? null, projKodDescription: x.projKodDescription ?? null }))
  const rows = db.allocations.filter((x) => x.assignmentId === id)
  const rowIds = new Set(rows.map((r) => r.id))
  const months = db.months.filter((m) => rowIds.has(m.allocationId))
  const people = rows
    .map((r) => ({ r, res: db.resources.find((x) => x.id === r.resourceId) }))
    .filter((x) => x.res && (x.res.isActive || planner))
    .map(({ r, res }) => {
      const own = months.filter((m) => m.allocationId === r.id)
      const hours = new Array(12).fill(0)
      own.filter((m) => m.year === y).forEach((m) => (hours[m.month - 1] += m.hours))
      return {
        id: res.id, name: res.name, slug: res.slug, role: res.role ?? null, isActive: res.isActive, team: teamRef(res.teamId),
        photoVersion: photoVersion(res.id), note: r.note ?? null, hours, yearHours: total(hours), totalHours: total(own.map((m) => m.hours)),
      }
    })
    .sort((p, r) => r.yearHours - p.yearHours || r.totalHours - p.totalHours || svSort(p.name, r.name))
  const monthTotals = new Array(12).fill(0)
  months.filter((m) => m.year === y).forEach((m) => (monthTotals[m.month - 1] += m.hours))
  // Teamen som arbetar med uppdraget eller förvaltar applikationerna, flest personer först.
  const byTeam = new Map()
  for (const t of [...people.map((p) => p.team), ...applications.map((x) => x.team)].filter(Boolean)) {
    const e = byTeam.get(t.id) ?? { t, n: 0 }
    e.n++
    byTeam.set(t.id, e)
  }
  const o = db.objects.find((x) => x.id === a.objectId)
  const allocatedTotal = total(months.map((m) => m.hours))
  return {
    id: a.id, name: a.name, status: a.status, priority: a.priority,
    backlogRank: a.status === 'Backlogg' ? db.assignments.filter((x) => x.status === 'Backlogg' && (x.priority < a.priority || (x.priority === a.priority && x.id < a.id))).length + 1 : null,
    object: o
      ? {
          id: o.id,
          name: o.name,
          type: o.type,
          owner: o.owner ?? null,
          color: o.color,
          timeCode: o.timeCode ?? null,
          // Ansvarigt team eller ansvarig resurs (v1.36).
          responsibleTeam: teamRef(o.responsibleTeamId),
          responsiblePerson: (() => {
            const r = db.resources.find((x) => x.id === o.responsibleResourceId)
            return r && (r.isActive || planner) ? { id: r.id, name: r.name, slug: r.slug, photoVersion: null } : null
          })(),
        }
      : null,
    estimatedHours: a.estimatedHours, allocatedTotal, allocatedYear: total(monthTotals), remaining: a.estimatedHours - allocatedTotal,
    startDate: a.startDate ?? null, endDate: a.endDate ?? null, requester: a.requester ?? null, responsible: a.responsible ?? null,
    description: a.description ?? null, createdAt: a.createdAt, timeCodes: codeDtos(a.timeCodes), applications, people,
    teams: [...byTeam.values()].sort((p, r) => r.n - p.n || svSort(p.t.name, r.t.name)).map((e) => e.t),
    year: y, monthTotals, upgradeOptionId: a.upgradeOptionId ?? null, upgradeFrom: upgradeLabel(a.upgradeOptionId),
    recentChanges: db.changes.filter((c) => c.assignmentId === id || (c.entityType === 'Uppdrag' && c.entityId === id)).reverse().slice(0, 8),
    canEdit: planner, lastEdit: lastEdit('Uppdrag', id), inheritedCode: inheritedOf(a), skills: needDtos(a),
  }
})

// ---------- Förslag (v1.11, samma som FeedbackEndpoints.cs) ----------
const FB_KINDS = { Funktion: 'Ny funktion', Forbattring: 'Förbättring', Fel: 'Fel' }
const FB_STATUS = { Ny: 'Ny', Planerad: 'Planerad', Pagaende: 'Pågår', Klar: 'Klar', Avvisad: 'Avvisad' }
const FB_ORDER = Object.keys(FB_STATUS)
const fbOpen = (s) => ['Ny', 'Planerad', 'Pagaende'].includes(s)
const fbLine = (s) => (typeof s === 'string' && s.trim() ? s.trim().split(/\s+/).join(' ') : null)
const fbText = (s) => (typeof s === 'string' && s.trim() ? s.replace(/\r\n/g, '\n').trim() : null)
const fbPage = (s) => {
  const p = fbLine(s)
  return p && p.startsWith('/') && !p.startsWith('//') ? p.slice(0, 200) : null
}
// eslint-disable-next-line no-unused-vars
const fbDto = ({ userId, ...f }) => f
const fbSort = (a, b) => FB_ORDER.indexOf(a.status) - FB_ORDER.indexOf(b.status) || b.createdAt.localeCompare(a.createdAt) || b.id - a.id
function fbCheck(title, description, reply) {
  if (!title) fail('Skriv en kort rubrik för förslaget.')
  if (title.length > 120) fail('Rubriken får vara högst 120 tecken.')
  if (description && description.length > 4000) fail('Beskrivningen får vara högst 4000 tecken.')
  if (reply && reply.length > 2000) fail('Svaret får vara högst 2000 tecken.')
}
on('POST', '/api/feedback', (_, b) => {
  const title = fbLine(b.title)
  const description = fbText(b.description)
  fbCheck(title, description)
  const u = me()
  const name = u ? u.displayName : fbLine(b.name)?.slice(0, 120) ?? null
  const f = {
    id: nextId('feedback'), kind: FB_KINDS[b.kind] ? b.kind : 'Funktion', title, description, page: fbPage(b.page),
    appVersion: releaseNotes[0]?.version ?? null, userId: u?.id ?? null, submittedBy: name, createdAt: nowIso(),
    status: 'Ny', reply: null, doneInVersion: null, updatedAt: null,
  }
  db.feedback.push(f)
  log('Förslag', f.id, 'Skapad', `Nytt förslag (${FB_KINDS[f.kind]}): ${f.title}`)
  db.changes.at(-1).user = name ?? 'Anonym'
  return fbDto(f)
})
on('GET', '/api/feedback/mine', () => {
  const u = me() ?? fail('Du behöver logga in.', 401)
  return db.feedback.filter((f) => f.userId === u.id).sort((a, b) => b.createdAt.localeCompare(a.createdAt) || b.id - a.id).map(fbDto)
})
on('GET', '/api/feedback/summary', () => {
  admin()
  return { new: db.feedback.filter((f) => f.status === 'Ny').length, open: db.feedback.filter((f) => fbOpen(f.status)).length }
})
on('GET', '/api/feedback', () => {
  admin()
  return [...db.feedback].sort(fbSort).map(fbDto)
})
on('PUT', '/api/feedback/:id', (_, b, id) => {
  admin()
  const f = db.feedback.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const title = b.title == null ? f.title : fbLine(b.title)
  const description = b.description == null ? f.description : fbText(b.description)
  const reply = b.reply == null ? f.reply : fbText(b.reply)
  const version = b.doneInVersion == null ? f.doneInVersion : fbLine(b.doneInVersion)
  fbCheck(title, description, reply)
  if (version && version.length > 40) fail('Versionen får vara högst 40 tecken.')
  const status = FB_STATUS[b.status] ? b.status : f.status
  const kind = FB_KINDS[b.kind] ? b.kind : f.kind
  const parts = [
    diff(['Status', FB_STATUS[f.status], FB_STATUS[status]], ['Typ', FB_KINDS[f.kind], FB_KINDS[kind]], ['Rubrik', f.title, title], ['Klar i version', f.doneInVersion, version]),
    (f.description ?? null) !== (description ?? null) ? 'beskrivningen ändrades' : '',
    (f.reply ?? null) !== (reply ?? null) ? (reply ? `svar: ${reply.split('\n')[0].slice(0, 80)}` : 'svaret togs bort') : '',
  ].filter(Boolean)
  if (!parts.length) return fbDto(f)
  Object.assign(f, { status, kind, title, description, reply, doneInVersion: version, updatedAt: nowIso() })
  log('Förslag', f.id, 'Ändrad', `Förslaget ${f.title} ändrades: ${parts.join(', ')}`)
  return fbDto(f)
})
on('DELETE', '/api/feedback/:id', (_, __, id) => {
  admin()
  const f = db.feedback.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  db.feedback = db.feedback.filter((x) => x.id !== id)
  log('Förslag', id, 'Borttagen', `Förslaget ${f.title} togs bort`)
  return null
})

// ---------- Kontaktregistret (samma regler som ContactEndpoints.cs och Contacts.cs, v1.14) ----------
const CONTACT = 'Kontaktperson'
const isPhone = (s) => !!s && s.length <= 40 && /^\+?[0-9][0-9 ()\-]{1,38}$/.test(s)
const places = (n) => (n === 1 ? 'ett ställe' : `${n} ställen`)
const listText = (items) => (items.length <= 1 ? items.join('') : `${items.slice(0, -1).join(', ')} och ${items.at(-1)}`)
const contactDto = (c) => ({
  id: c.id, name: c.name, role: c.role ?? null, organization: c.organization ?? null, email: c.email ?? null, phone: c.phone ?? null,
  substituteId: c.substituteId ?? null, hasSubstitute: c.substituteId != null, roles: splitRoles(c.role),
})
const contactList = () => [...db.contacts].sort((a, b) => svSort(a.name, b.name)).map(contactDto)

// Ersättaren måste finnas, får inte vara personen själv och får inte ge en ring av ersättare.
function substituteError(self, subId, byId) {
  if (subId == null) return null
  const sub = byId.get(subId)
  if (!sub) return 'Ersättaren finns inte bland kontaktpersonerna.'
  if (self.id && subId === self.id) return 'En kontaktperson kan inte vara sin egen ersättare.'
  if (!self.id) return null
  const chain = [self.name, sub.name]
  const seen = new Set([self.id, sub.id])
  for (let cur = sub; cur.substituteId != null; ) {
    const next = cur.substituteId
    if (next === self.id)
      return chain.length === 2
        ? `${sub.name} har redan ${self.name} som ersättare. Två personer kan inte vara varandras ersättare.`
        : `Det blir en ring av ersättare: ${chain.join(' → ')} → ${self.name}. Välj någon annan.`
    if (seen.has(next) || !byId.has(next)) break
    seen.add(next)
    cur = byId.get(next)
    chain.push(cur.name)
  }
  return null
}
function applyContact(c, b) {
  const name = cleanText(b.name) ?? fail('Kontaktpersonen måste ha ett namn.')
  if (name.length > 120) fail('Namnet får vara högst 120 tecken.')
  const role = Array.isArray(b.roles) ? joinRoles(b.roles) : joinRoles([b.role ?? ''])
  const organization = cleanText(b.organization)
  if ((role?.length ?? 0) > 120) fail(`${name}: rollerna får vara högst 120 tecken tillsammans.`)
  if ((organization?.length ?? 0) > 120) fail(`${name}: organisationen får vara högst 120 tecken.`)
  const email = cleanText(b.email)
  if (email && !isEmail(email)) fail(`E-postadressen för ${name} ser inte rätt ut.`)
  const phone = cleanText(b.phone)
  if (phone && !isPhone(phone)) fail(`Telefonnumret för ${name} ser inte rätt ut. Använd siffror, mellanslag, + och -.`)
  if (db.contacts.some((x) => x.id !== c.id && contactKey(x.name) === contactKey(name))) fail(`Det finns redan en kontaktperson som heter ${name}.`, 409)
  let subId = b.substituteId ? Number(b.substituteId) : null
  if (b.hasSubstitute === false) subId = null
  else if (b.hasSubstitute === true && !subId) fail('Välj ersättaren, eller ta bort kryssrutan Har ersättare.')
  const self = { id: c.id ?? 0, name, substituteId: subId }
  const byId = new Map([...db.contacts.filter((x) => x.id !== c.id), self].map((x) => [x.id, x]))
  const error = substituteError(self, subId, byId)
  if (error) fail(error)
  Object.assign(c, { name, role, organization, email, phone, substituteId: subId })
}
// Byter namn där det gamla namnet används. Returnerar antalet ändrade ställen.
function renameUses(oldName, newName) {
  const key = contactKey(oldName)
  const newKey = contactKey(newName)
  const match = (s) => s != null && contactKey(s) === key && s !== newName
  let n = 0
  for (const t of db.teams) if (match(t.lead)) (t.lead = newName), n++
  for (const o of db.objects) if (match(o.owner)) (o.owner = newName), n++
  for (const a of db.assignments) {
    if (match(a.requester)) (a.requester = newName), n++
    if (match(a.responsible)) (a.responsible = newName), n++
  }
  for (const app of db.applications) {
    for (const c of [...app.contacts].filter((x) => match(x.name))) {
      // Står det nya namnet redan som kontaktperson av samma slag räcker det med den raden.
      if (key !== newKey && app.contacts.some((x) => x !== c && x.kind === c.kind && contactKey(x.name) === newKey)) app.contacts = app.contacts.filter((x) => x !== c)
      else c.name = newName
      n++
    }
  }
  return n
}
on('GET', '/api/contacts', () => contactList())
on('GET', '/api/contacts/usage', () => {
  planner()
  const map = new Map()
  for (const c of db.contacts) map.set(contactKey(c.name), { name: c.name, contactId: c.id, uses: [] })
  const add = (name, kind, label, href) => {
    const k = contactKey(name)
    if (!k) return
    if (!map.has(k)) map.set(k, { name: cleanText(name), contactId: null, uses: [] })
    map.get(k).uses.push({ kind, label, href })
  }
  ;[...db.teams].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)).forEach((t) => add(t.lead, 'Teamledare', t.name, `/team/${t.slug}`))
  ;[...db.objects].sort((a, b) => svSort(a.name, b.name)).forEach((o) => add(o.owner, 'Objektägare', o.name, `/uppdrag?q=${encodeURIComponent(o.name)}`))
  for (const a of [...db.assignments].sort((x, y) => svSort(x.name, y.name))) {
    add(a.requester, 'Beställare', a.name, `/uppdrag/${a.id}`)
    add(a.responsible, 'Ansvarig', a.name, `/uppdrag/${a.id}`)
  }
  for (const app of [...db.applications].sort((a, b) => svSort(a.name, b.name)))
    for (const c of [...app.contacts].sort((a, b) => (a.kind === b.kind ? a.sortOrder - b.sortOrder : a.kind === 'It' ? -1 : 1)))
      add(c.name, c.kind === 'It' ? 'Kontaktperson IT' : 'Kontaktperson verksamheten', app.name, `/applikationer/${app.slug}`)
  return [...map.values()].sort((a, b) => (a.contactId == null) - (b.contactId == null) || svSort(a.name, b.name))
})
on('POST', '/api/contacts', (_, b) => {
  planner()
  const c = { id: null, createdAt: nowIso() }
  applyContact(c, b)
  c.id = nextId('contactPeople')
  db.contacts.push(c)
  const sub = db.contacts.find((x) => x.id === c.substituteId)
  log(CONTACT, c.id, 'Skapad', `Kontaktpersonen ${c.name} lades till` + (sub ? ` med ersättaren ${sub.name}` : ''))
  return { contact: contactDto(c), renamed: 0, message: null }
})
on('PUT', '/api/contacts/:id', (_, b, id) => {
  planner()
  const c = db.contacts.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const subName = (sid) => (sid == null ? null : nameOf(db.contacts, sid))
  const before = { ...c, sub: subName(c.substituteId) }
  applyContact(c, b)
  const renamed = before.name !== c.name ? renameUses(before.name, c.name) : 0
  let d = diff(['Namn', before.name, c.name], ['Roller', before.role, c.role], ['Organisation', before.organization, c.organization], ['E-post', before.email, c.email], ['Telefon', before.phone, c.phone], ['Ersättare', before.sub, subName(c.substituteId)])
  if (renamed) d += ` (namnet ändrades på ${places(renamed)} där kontaktpersonen används)`
  if (d) log(CONTACT, c.id, 'Ändrad', `Kontaktpersonen ${c.name} ändrades: ${d}`)
  return { contact: contactDto(c), renamed, message: renamed ? `Kontaktpersonen sparades. Namnet ändrades också på ${places(renamed)} där den används.` : null }
})
on('DELETE', '/api/contacts/:id', (_, __, id) => {
  planner()
  const c = db.contacts.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  // De som hade personen som ersättare får ingen ersättare.
  const replaced = db.contacts.filter((x) => x.substituteId === id)
  replaced.forEach((x) => (x.substituteId = null))
  db.contacts = db.contacts.filter((x) => x.id !== id)
  log(CONTACT, id, 'Borttagen', `Kontaktpersonen ${c.name} togs bort` + (replaced.length ? `. ${listText(replaced.map((x) => x.name))} har inte längre någon ersättare` : ''))
  return null
})
on('POST', '/api/contacts/bulk', (_, b) => {
  planner()
  const names = []
  for (const n of (b.names ?? []).map(cleanText).filter(Boolean)) if (!names.some((x) => contactKey(x) === contactKey(n))) names.push(n)
  if (names.length > 500) fail('Högst 500 namn på en gång.')
  const tooLong = names.find((n) => n.length > 120)
  if (tooLong) fail(`Namnet ${tooLong.slice(0, 20)}… är för långt (högst 120 tecken).`)
  const existing = new Set(db.contacts.map((c) => contactKey(c.name)))
  const added = names.filter((n) => !existing.has(contactKey(n))).sort(svSort)
  for (const name of added) db.contacts.push({ id: nextId('contactPeople'), name, role: null, organization: null, email: null, phone: null, substituteId: null, createdAt: nowIso() })
  if (added.length) log(CONTACT, null, 'Skapad', added.length === 1 ? `Kontaktpersonen ${added[0]} lades till` : `${added.length} kontaktpersoner lades till: ${added.join(', ')}`)
  return { added: added.length, names: added }
})


// ---------- Kompetensmatrisen (v1.19), samma regler som CompetencyEndpoints.cs ----------
const CM = 'Kompetensmatris'
const COURSE = 'Kurs'
const DEFAULT_LEVELS = [
  'Ingen erfarenhet eller vill lämna området',
  'Väldigt lite erfarenhet, kan göra lite själv',
  'Grundläggande förståelse, kan göra mer själv men behöver lite stöd',
  'Kan använda i enklare projekt, mesta delen utan stöd',
  'Självständig och trygg, kan göra allt utan stöd',
  'Expert, kan stötta och lära ut till andra',
]
const DEFAULT_TYPES = ['Kärnkompetens', 'Breddkompetens']
function coordinator() {
  const u = me()
  if (!u) fail('Du behöver logga in.', 401)
  if (u.role !== 'Admin' && !extraRolesOf(u).includes('Utbildningssamordnare')) fail('Du saknar behörighet för detta.', 403)
  return u
}
const cmNode = (id) => db.cmNodes.find((n) => n.id === id) ?? fail('Hittades inte.', 404)
const cmKids = (pid) => db.cmNodes.filter((n) => (n.parentId ?? null) === (pid ?? null)).sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id)
function cmSubtree(id) {
  const out = new Set([id])
  const walk = (pid) => cmKids(pid).forEach((c) => (out.add(c.id), walk(c.id)))
  walk(id)
  return out
}
function cmPath(n) {
  const parts = [n.title]
  for (let p = n; p.parentId != null && parts.length < 50; ) {
    p = db.cmNodes.find((x) => x.id === p.parentId)
    if (!p) break
    parts.unshift(p.title)
  }
  return parts.join(' › ')
}
function cmKeyCheck() {
  const byId = new Map(db.cmNodes.map((n) => [n.id, n]))
  for (const n of db.cmNodes.filter((x) => x.isKeyCompetency))
    for (let p = byId.get(n.parentId), g = 0; p && g < 1000; p = byId.get(p.parentId), g++)
      if (p.isKeyCompetency) fail(`${n.title} kan inte vara nyckelkompetens eftersom den ligger under nyckelkompetensen ${p.title}.`)
}
const cmRenumber = (list) => list.forEach((n, i) => (n.sortOrder = i + 1))
const cmTitle = (t) => {
  const v = clean(t)?.replace(/\s+/g, ' ') ?? fail('Området måste ha ett namn.')
  if (v.length > 200) fail('Namnet får vara högst 200 tecken.')
  return v
}
const cmLevels = () => db.cmSettings.levels ?? DEFAULT_LEVELS
const cmTypes = () => db.cmSettings.types ?? DEFAULT_TYPES
const cmNodeDto = (n) => ({
  id: n.id, parentId: n.parentId ?? null, title: n.title, priority: n.priority ?? null, descriptionHtml: n.descriptionHtml ?? null,
  sortOrder: n.sortOrder, isKeyCompetency: !!n.isKeyCompetency, competencyType: n.competencyType ?? null, focusAreaId: n.focusAreaId ?? null,
  links: n.links ?? [], skillIds: [...(n.skillIds ?? [])].sort((a, b) => a - b),
})
function cmCourseDto(c) {
  const r = c.teacherResourceId ? db.resources.find((x) => x.id === c.teacherResourceId) : null
  // Kursintresse (v1.21): antalet för alla, vilka bara för samordnaren och admin.
  const people = (db.cmInterests ?? [])
    .filter((x) => x.courseId === c.id)
    .map((x) => db.resources.find((y) => y.id === x.resourceId))
    .filter(Boolean)
    .sort((a, b) => a.name.localeCompare(b.name, 'sv'))
  const own = me()?.resourceId ?? null
  return {
    id: c.id, nodeId: c.nodeId, title: c.title, start: c.start, end: c.end ?? null, url: c.url ?? null, teacherName: c.teacherName ?? null,
    teacherResource: r ? { id: r.id, name: r.name, slug: r.slug } : null, description: c.description ?? null,
    interested: people.length,
    interest: !!own && people.some((x) => x.id === own),
    interestedPeople: cpIsCoordinator() ? people.map((x) => ({ id: x.id, name: x.name, slug: x.slug })) : null,
  }
}
/** Behov och täckning (v1.21): antal aktiva personer som visar någon av områdets kopplade kompetenser. */
function cmCoverage() {
  const out = {}
  for (const n of db.cmNodes.filter((x) => x.skillIds?.length)) {
    const ids = new Set()
    for (const sid of n.skillIds) {
      const sk = db.skillCatalog.find((x) => x.id === sid)
      if (!sk) continue
      holders(sk)
        .filter((r) => r.isActive && !parseSections(r.hiddenSections, PERSON_SECTIONS).includes('kompetenser'))
        .forEach((r) => ids.add(r.id))
    }
    out[n.id] = ids.size
  }
  return out
}
function cmModel() {
  const skillIds = new Set(db.cmNodes.flatMap((n) => n.skillIds ?? []))
  const all = skillDtosAll()
  const focusIds = new Set(db.cmNodes.map((n) => n.focusAreaId).filter(Boolean))
  return {
    nodes: [...db.cmNodes].sort((a, b) => (a.parentId ?? 0) - (b.parentId ?? 0) || a.sortOrder - b.sortOrder).map(cmNodeDto),
    courses: [...db.cmCourses].sort((a, b) => new Date(a.start) - new Date(b.start)).map(cmCourseDto),
    levels: cmLevels(),
    types: cmTypes(),
    skills: all.filter((s) => skillIds.has(s.id)).map((s) => ({ id: s.id, name: s.name, people: s.people })),
    focusAreas: focusDtos(false).filter((a) => focusIds.has(a.id)).map((a) => ({ id: a.id, name: a.name, slug: a.slug, responsible: a.responsible })),
    coverage: cmCoverage(),
    courseCandidateThreshold: db.cmSettings.threshold ?? 3,
    followUpWindowDays: db.cmSettings.windowDays ?? 14,
    hasResource: !!me()?.resourceId,
  }
}
// Antal per kompetens som i katalogen, utan att filtrera bort de kompetenser som ingen visar.
function skillDtosAll() {
  return db.skillCatalog.map((s) => ({
    id: s.id, name: s.name,
    people: holders(s).filter((r) => r.isActive && !parseSections(r.hiddenSections, PERSON_SECTIONS).includes('kompetenser')).length,
  }))
}
function cmLinks(list) {
  const out = []
  for (const l of list ?? []) {
    const url = clean(l.url)
    if (!url) continue
    if (!/^(https?:|mailto:)/i.test(url)) fail('Länken måste börja med http:// eller https://')
    out.push({ title: clean(l.title) ?? url, url })
  }
  if (out.length > 20) fail('Högst 20 länkar.')
  return out
}
function cmApply(n, b) {
  const title = cmTitle(b.title)
  const priority = parsePriority(b.priority)
  if (priority === undefined) fail('Prioriteten måste vara Hög, Medel, Låg eller Ingen.')
  const links = cmLinks(b.links)
  const isKey = !!b.isKeyCompetency
  let type = null
  if (isKey) {
    type = clean(b.competencyType)
    if (!type || !cmTypes().includes(type)) fail(`Välj kompetenstyp: ${cmTypes().join(', ')}.`)
  }
  const skillIds = [...new Set(b.skillIds ?? [])]
  if (skillIds.some((id) => !db.skillCatalog.some((s) => s.id === id))) fail('En av kompetenserna finns inte i katalogen.')
  if (b.focusAreaId && !focusById(b.focusAreaId)) fail('Fokusområdet finns inte.')
  Object.assign(n, {
    title, priority, descriptionHtml: sanitizeHtml(b.descriptionHtml ?? '') || null, links, isKeyCompetency: isKey,
    competencyType: type, skillIds, focusAreaId: b.focusAreaId || null,
  })
}
function cmDescribe(n) {
  const names = (n.skillIds ?? []).map((id) => db.skillCatalog.find((s) => s.id === id)?.name).filter(Boolean).sort((a, b) => a.localeCompare(b, 'sv'))
  return [
    ['Namn', n.title], ['Prioritet', n.priority ? priorityLabel(n.priority) : null],
    ['Beskrivning', n.descriptionHtml ? plainText(n.descriptionHtml) : null], ['Länkar', (n.links ?? []).map((l) => l.title).join(', ') || null],
    ['Nyckelkompetens', n.isKeyCompetency ? n.competencyType || 'ja' : null], ['Kopplade kompetenser', names.join(', ') || null],
    ['Fokusområde', n.focusAreaId ? focusById(n.focusAreaId)?.name : null],
  ]
}
const cmNextOrder = (pid) => Math.max(0, ...cmKids(pid).map((n) => n.sortOrder)) + 1
function cmAddOutline(parentId, items) {
  const created = []
  const add = (pid, list, start) => {
    let order = start
    for (const item of list) {
      const n = { id: nextId('cmNodes'), parentId: pid, title: item.title, priority: item.priority, sortOrder: ++order, links: [], skillIds: [] }
      db.cmNodes.push(n)
      created.push(n)
      add(n.id, item.children, 0)
    }
  }
  add(parentId, items, cmNextOrder(parentId) - 1)
  return created
}

on('GET', '/api/competency/model', () => cmModel())
on('POST', '/api/competency/nodes/outline', (_, b) => {
  coordinator()
  const parent = b.parentId != null ? cmNode(b.parentId) : null
  let items
  try {
    items = parseOutline(b.text ?? '')
  } catch (e) {
    fail(e.message)
  }
  if (!items.length) fail('Texten innehåller inga rader.')
  const created = cmAddOutline(parent?.id ?? null, items)
  const n = created.length === 1 ? '1 område' : `${created.length} områden`
  log(CM, parent?.id ?? null, 'Skapad', parent ? `${n} klistrades in under ${cmPath(parent)}` : `${n} klistrades in som nya träd: ${items.map((i) => i.title).join(', ')}`)
  return created.map(cmNodeDto)
})
on('POST', '/api/competency/nodes', (_, b) => {
  coordinator()
  if (b.parentId != null) cmNode(b.parentId)
  const n = { id: nextId('cmNodes'), parentId: b.parentId ?? null, sortOrder: cmNextOrder(b.parentId ?? null), links: [], skillIds: [] }
  cmApply(n, b)
  db.cmNodes.push(n)
  cmKeyCheck()
  log(CM, n.id, 'Skapad', n.parentId == null ? `Trädet ${n.title} skapades i kompetensmatrisen` : `Området ${cmPath(n)} lades till i kompetensmatrisen`)
  return cmNodeDto(n)
})
on('PUT', '/api/competency/nodes/:id', (_, b, id) => {
  coordinator()
  const n = cmNode(id)
  const before = cmDescribe(n)
  cmApply(n, b)
  cmKeyCheck()
  const after = cmDescribe(n)
  const d = diff(...before.map(([l, v], i) => [l, v, after[i][1]]))
  if (d) log(CM, id, 'Ändrad', `Området ${cmPath(n)} ändrades: ${d}`)
  return cmNodeDto(n)
})
on('POST', '/api/competency/nodes/:id/move', (_, b, id) => {
  coordinator()
  const n = cmNode(id)
  const pid = b.parentId ?? null
  if (pid != null) {
    cmNode(pid)
    if (cmSubtree(id).has(pid)) fail('Ett område kan inte flyttas in under sig självt.')
  }
  const from = cmPath(n)
  const old = n.parentId ?? null
  const siblings = cmKids(pid).filter((x) => x !== n)
  siblings.splice(Math.max(0, Math.min(b.index ?? 0, siblings.length)), 0, n)
  n.parentId = pid
  cmRenumber(siblings)
  if (old !== pid) cmRenumber(cmKids(old))
  cmKeyCheck()
  log(CM, id, 'Ändrad', old === pid ? `Området ${from} fick plats ${siblings.indexOf(n) + 1} av ${siblings.length}` : `Området ${from} flyttades till ${pid != null ? cmPath(cmNode(pid)) : 'ett eget träd'}`)
  return cmNodeDto(n)
})
on('DELETE', '/api/competency/nodes/:id', (_, __, id) => {
  coordinator()
  const n = cmNode(id)
  const path = cmPath(n)
  const ids = cmSubtree(id)
  const courses = db.cmCourses.filter((c) => ids.has(c.nodeId)).length
  db.cmCourses = db.cmCourses.filter((c) => !ids.has(c.nodeId))
  db.cmNodes = db.cmNodes.filter((x) => !ids.has(x.id))
  cmRenumber(cmKids(n.parentId ?? null))
  const extra = [ids.size > 1 && `${ids.size - 1} underområden`, courses && (courses === 1 ? '1 kurs' : `${courses} kurser`)].filter(Boolean)
  log(CM, id, 'Borttagen', `${n.parentId == null ? 'Trädet' : 'Området'} ${path} togs bort${extra.length ? ` med ${extra.join(' och ')}` : ''}`)
  return null
})
on('PUT', '/api/competency/trees/:id', (_, b, id) => {
  coordinator()
  const root = cmNode(id)
  if (root.parentId != null) fail('Det är inte roten i ett träd.')
  const items = b.nodes ?? []
  if (!items.length || items[0].key !== String(id) || items[0].parentKey != null) fail('Första raden måste vara trädets namn.')
  const tree = cmSubtree(id)
  const byKey = new Map()
  const order = new Map()
  let created = 0, renamed = 0, moved = 0, reprioritized = 0
  const plan = []
  for (const [i, item] of items.entries()) {
    const key = String(item.key ?? '')
    if (!/^[A-Za-z0-9_-]{1,40}$/.test(key)) fail('Ogiltig nyckel.')
    if (byKey.has(key)) fail(`Nyckeln ${key} förekommer flera gånger.`)
    const title = cmTitle(item.title)
    const priority = parsePriority(item.priority)
    if (priority === undefined) fail(`Okänd prioritet på ${title}.`)
    let parent = null
    if (i > 0 && (item.parentKey == null || !(parent = byKey.get(String(item.parentKey))))) fail(`${title} måste ligga under en rad ovanför sig.`)
    let n
    if (/^\d+$/.test(key)) {
      const nid = Number(key)
      if (!tree.has(nid)) fail(db.cmNodes.some((x) => x.id === nid) ? `Området ${nid} tillhör ett annat träd.` : `Området ${nid} finns inte.`)
      n = cmNode(nid)
      if (n.title !== title) renamed++
      if ((n.priority ?? null) !== priority) reprioritized++
    } else {
      n = { id: nextId('cmNodes'), links: [], skillIds: [], isNew: true }
      db.cmNodes.push(n)
      created++
    }
    if (parent) {
      if (!n.isNew && n.parentId !== parent.id) moved++
      order.set(parent.id, (order.get(parent.id) ?? 0) + 1)
      plan.push([n, parent.id, order.get(parent.id)])
    }
    Object.assign(n, { title, priority })
    delete n.isNew
    byKey.set(key, n)
  }
  for (const [n, pid, so] of plan) Object.assign(n, { parentId: pid, sortOrder: so })
  if (!root.sortOrder) root.sortOrder = 1
  const kept = new Set([...byKey.values()].map((n) => n.id))
  const removed = [...tree].filter((x) => !kept.has(x))
  const removedCourses = db.cmCourses.filter((c) => removed.includes(c.nodeId)).length
  db.cmCourses = db.cmCourses.filter((c) => !removed.includes(c.nodeId))
  db.cmNodes = db.cmNodes.filter((n) => !removed.includes(n.id))
  cmKeyCheck()
  const count = (n, one, many) => n && `${n} ${n === 1 ? one : many}`
  const parts = [
    count(created, 'nytt område', 'nya områden'), count(renamed, 'nytt namn', 'nya namn'), count(moved, 'flyttat', 'flyttade'),
    count(reprioritized, 'ny prioritet', 'nya prioriteter'), count(removed.length, 'borttaget', 'borttagna'),
    count(removedCourses, 'borttagen kurs', 'borttagna kurser'),
  ].filter(Boolean)
  log(CM, id, 'Ändrad', `Trädet ${root.title} ändrades i Kod-vyn: ${parts.length ? parts.join(', ') : 'ny ordning'}`)
  return cmModel()
})
on('PUT', '/api/competency/settings', (_, b) => {
  coordinator()
  const oldLevels = cmLevels()
  const oldTypes = cmTypes()
  let levels = oldLevels
  if (b.levels) {
    levels = b.levels.map((l) => clean(l) ?? '')
    if (levels.length !== 6 || levels.some((l) => !l)) fail('Fyll i en text för varje nivå, 0–5.')
  }
  let types = oldTypes
  const renames = []
  if (b.types) {
    types = []
    for (const t of b.types) {
      const name = clean(t.name)
      if (!name) continue
      if (name.length > 40) fail('En kompetenstyp får vara högst 40 tecken.')
      if (types.some((x) => x.toLowerCase() === name.toLowerCase())) fail(`Kompetenstypen ${name} finns två gånger.`)
      types.push(name)
      if (t.previous && oldTypes.includes(t.previous) && t.previous !== name) renames.push([t.previous, name])
    }
    if (!types.length) fail('Det måste finnas minst en kompetenstyp.')
  }
  for (const [from, to] of renames) db.cmNodes.filter((n) => n.competencyType === from).forEach((n) => (n.competencyType = to))
  for (const t of oldTypes.filter((t) => !types.includes(t) && !renames.some(([f]) => f === t))) {
    const used = db.cmNodes.filter((n) => n.competencyType === t).length
    if (used) fail(`Kompetenstypen ${t} används av ${used === 1 ? '1 nyckelkompetens' : `${used} nyckelkompetenser`}. Byt typ på dem först.`)
  }
  const oldThreshold = db.cmSettings.threshold ?? 3
  const oldWindow = db.cmSettings.windowDays ?? 14
  const threshold = b.courseCandidateThreshold ?? oldThreshold
  const windowDays = b.followUpWindowDays ?? oldWindow
  if (!Number.isInteger(threshold) || threshold < 1 || threshold > 50) fail('Flera vill samma ska vara 1–50 personer.')
  if (!Number.isInteger(windowDays) || windowDays < 0 || windowDays > 365) fail('Att följa upp ska vara 0–365 dagar.')
  db.cmSettings = { levels, types, threshold, windowDays }
  const changes = levels.map((l, i) => l !== oldLevels[i] && `nivå ${i}: ${l}`).filter(Boolean)
  if (types.join('\n') !== oldTypes.join('\n')) changes.push(`kompetenstyper: ${types.join(', ')}`)
  if (threshold !== oldThreshold) changes.push(`flera vill samma från ${threshold} personer`)
  if (windowDays !== oldWindow) changes.push(`att följa upp ${windowDays} dagar framåt`)
  if (changes.length) log(CM, null, 'Ändrad', `Inställningarna för kompetensmatrisen ändrades: ${changes.join('; ')}`)
  return { levels, types, courseCandidateThreshold: threshold, followUpWindowDays: windowDays }
})
const cmWhen = (c) => {
  const s = new Date(c.start)
  const pad = (x) => String(x).padStart(2, '0')
  return `${s.getFullYear()}-${pad(s.getMonth() + 1)}-${pad(s.getDate())} ${pad(s.getHours())}:${pad(s.getMinutes())}`
}
function cmApplyCourse(c, b) {
  if (!b.nodeId || !db.cmNodes.some((n) => n.id === b.nodeId)) fail('Kursen måste höra till ett område.')
  const title = clean(b.title) ?? fail('Kursen måste ha ett namn.')
  if (!b.start) fail('Kursen måste ha en starttid.')
  if (b.end && new Date(b.end) < new Date(b.start)) fail('Sluttiden kan inte vara före starttiden.')
  const url = clean(b.url)
  if (url && !/^(https?:|mailto:)/i.test(url)) fail('Möteslänken måste börja med http:// eller https://')
  if (b.teacherResourceId && !db.resources.some((r) => r.id === b.teacherResourceId)) fail('Kursledaren finns inte.')
  Object.assign(c, {
    nodeId: b.nodeId, title, start: new Date(b.start).toISOString(), end: b.end ? new Date(b.end).toISOString() : null, url,
    teacherResourceId: b.teacherResourceId || null, teacherName: b.teacherResourceId ? null : clean(b.teacherName), description: clean(b.description),
  })
}
on('POST', '/api/competency/courses', (_, b) => {
  coordinator()
  const c = { id: nextId('cmCourses') }
  cmApplyCourse(c, b)
  db.cmCourses.push(c)
  log(COURSE, c.id, 'Skapad', `Kursen ${c.title} lades till (${cmWhen(c)})`)
  return cmCourseDto(c)
})
on('PUT', '/api/competency/courses/:id', (_, b, id) => {
  coordinator()
  const c = db.cmCourses.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const before = cmWhen(c)
  const old = { ...c }
  cmApplyCourse(c, b)
  const d = diff(['Namn', old.title, c.title], ['Tid', before, cmWhen(c)], ['Möteslänk', old.url, c.url], ['Beskrivning', old.description, c.description])
  if (d) log(COURSE, id, 'Ändrad', `Kursen ${c.title} ändrades: ${d}`)
  return cmCourseDto(c)
})
on('DELETE', '/api/competency/courses/:id', (_, __, id) => {
  coordinator()
  const c = db.cmCourses.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  db.cmCourses = db.cmCourses.filter((x) => x !== c)
  db.cmInterests = (db.cmInterests ?? []).filter((x) => x.courseId !== id)
  log(COURSE, id, 'Borttagen', `Kursen ${c.title} (${cmWhen(c)}) togs bort`)
  return null
})
// Jag är intresserad (v1.21): den inloggade personen, för kurser som inte har varit.
function cmInterestTarget(id) {
  const u = me() ?? fail('Du behöver logga in.', 401)
  const c = db.cmCourses.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const r = db.resources.find((x) => x.id === u.resourceId) ?? fail('Ditt konto är inte kopplat till en person. Be admin koppla det under Admin › Användare.')
  return { c, r }
}
on('POST', '/api/competency/courses/:id/interest', (_, __, id) => {
  const { c, r } = cmInterestTarget(id)
  if (new Date(c.end ?? c.start) < new Date()) fail('Kursen har redan varit.')
  db.cmInterests ??= []
  if (!db.cmInterests.some((x) => x.courseId === id && x.resourceId === r.id)) {
    db.cmInterests.push({ id: nextId('cmInterests'), courseId: id, resourceId: r.id, createdAt: nowIso() })
    log(COURSE, id, 'Ändrad', `${r.name} är intresserad av kursen ${c.title}`, { resourceId: r.id })
  }
  const dto = cmCourseDto(c)
  return { interested: dto.interested, interest: true }
})
on('DELETE', '/api/competency/courses/:id/interest', (_, __, id) => {
  const { c, r } = cmInterestTarget(id)
  if ((db.cmInterests ?? []).some((x) => x.courseId === id && x.resourceId === r.id)) {
    db.cmInterests = db.cmInterests.filter((x) => !(x.courseId === id && x.resourceId === r.id))
    log(COURSE, id, 'Ändrad', `${r.name} är inte längre intresserad av kursen ${c.title}`, { resourceId: r.id })
  }
  return { interested: cmCourseDto(c).interested, interest: false }
})

// Importen från den gamla appen (Admin). I demoläget: samma regler, utan att läsa en riktig fil från servern.
function cmImport(b, dryRun) {
  admin()
  const data = b.data
  const nodes = data?.nodes
  if (!Array.isArray(nodes) || !nodes.length) fail('Filen innehåller inga områden. Välj JSON-filen från den gamla kompetensmatrisen.')
  const ids = new Set()
  for (const n of nodes) {
    if (!n.id || ids.has(n.id)) fail('Alla områden i filen måste ha ett unikt id.')
    if (!clean(n.title)) fail(`Området ${n.id} saknar namn.`)
    ids.add(n.id)
  }
  const byOld = new Map(nodes.map((n) => [n.id, n]))
  for (const n of nodes) if (n.parentId && !ids.has(n.parentId)) fail(`Området ${n.title} pekar på ett område som inte finns.`)
  const oldPath = (n) => {
    const parts = [clean(n.title)]
    for (let p = n.parentId, g = 0; p && g < 1000; p = byOld.get(p).parentId, g++) parts.unshift(clean(byOld.get(p).title))
    return parts.join(' › ')
  }
  const responsible = []
  const skipped = new Set()
  const focusFor = new Map()
  for (const n of nodes.filter((x) => x.parentId && clean(x.title)?.toLowerCase() === 'områdesansvarig')) {
    const parent = byOld.get(n.parentId)
    const suggested = db.focusAreas.find((a) => sameFocus(a.name, clean(parent.title)))?.id ?? null
    const chosen = b.focusAreas && n.id in b.focusAreas ? b.focusAreas[n.id] : suggested
    const hasKids = nodes.some((x) => x.parentId === n.id)
    if (chosen && !hasKids) {
      skipped.add(n.id)
      focusFor.set(parent.id, chosen)
    }
    responsible.push({ externalId: n.id, path: oldPath(parent), description: clean(n.description), suggestedFocusAreaId: suggested, focusAreaId: hasKids ? null : chosen })
  }
  const prio = { 1: 'Hog', 2: 'Medel', 3: 'Lag' }
  const counts = { high: 0, medium: 0, low: 0, noPriority: 0 }
  let created = 0
  const map = new Map()
  const warnings = []
  for (const o of nodes.filter((x) => !skipped.has(x.id))) {
    let n = db.cmNodes.find((x) => x.externalId === o.id)
    if (!n) {
      n = { id: nextId('cmNodes'), externalId: o.id, links: [], skillIds: [] }
      db.cmNodes.push(n)
      created++
    }
    map.set(o.id, n)
    n.title = clean(o.title)
    n.priority = prio[o.priority] ?? null
    counts[{ 1: 'high', 2: 'medium', 3: 'low' }[o.priority] ?? 'noPriority']++
    n.descriptionHtml = clean(o.description)
      ? o.description.split(/\n\n+/).map((p) => `<p>${p.trim().replace(/[&<>]/g, (ch) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;' })[ch]).replace(/\n/g, '<br>')}</p>`).join('')
      : null
    n.links = (o.links ?? []).filter((l) => {
      const ok = /^(https?:|mailto:)/i.test(l.url ?? '')
      if (!ok && l.url) warnings.push(`${oldPath(o)}: Länken måste börja med http:// eller https:// (${l.url})`)
      return ok
    }).map((l) => ({ title: clean(l.title) ?? l.url, url: l.url }))
    if (focusFor.has(o.id)) n.focusAreaId = focusFor.get(o.id)
  }
  const orderOf = new Map()
  const rootBase = Math.max(0, ...db.cmNodes.filter((n) => n.parentId == null && !n.externalId).map((n) => n.sortOrder ?? 0))
  for (const o of nodes.filter((x) => !skipped.has(x.id))) {
    const n = map.get(o.id)
    n.parentId = o.parentId ? map.get(o.parentId).id : null
    const k = o.parentId ?? ''
    orderOf.set(k, (orderOf.get(k) ?? 0) + 1)
    n.sortOrder = orderOf.get(k) + (o.parentId ? 0 : rootBase)
  }
  cmKeyCheck()
  let newCourses = 0
  for (const o of data.courses ?? []) {
    let c = db.cmCourses.find((x) => x.externalId === o.id)
    if (!c) {
      c = { id: nextId('cmCourses'), externalId: o.id }
      db.cmCourses.push(c)
      newCourses++
    }
    const nodeKey = skipped.has(o.nodeId) ? byOld.get(o.nodeId).parentId : o.nodeId
    const teacher = clean(o.teacher)
    const r = teacher ? db.resources.find((x) => x.name.toLowerCase() === teacher.toLowerCase()) : null
    Object.assign(c, {
      nodeId: map.get(nodeKey).id, title: clean(o.title), start: new Date(o.start).toISOString(), end: o.end ? new Date(o.end).toISOString() : null,
      url: /^(https?:|mailto:)/i.test(o.url ?? '') ? o.url : null, teacherResourceId: r?.id ?? null, teacherName: r ? null : teacher, description: clean(o.description),
    })
  }
  const total = nodes.length - skipped.size
  if (!dryRun)
    log(CM, null, 'Importerad', `Kompetensmatrisen importerades från den gamla appen: ${total} områden (${created} nya), ${(data.courses ?? []).length} kurser (${newCourses} nya)${skipped.size ? `, ${skipped.size} områdesansvariga blev kopplingar till fokusområden` : ''}`)
  const result = {
    applied: !dryRun, error: null, nodes: total, newNodes: created, courses: (data.courses ?? []).length, newCourses,
    trees: nodes.filter((n) => !n.parentId).map((n) => clean(n.title)), ...counts, responsible, warnings,
  }
  // Förhandsvisningen ändrar inget: mockRequest återställer bara vid fel, så det görs här.
  if (dryRun) throw Object.assign(new Error('preview'), { preview: result })
  return result
}
on('POST', '/api/competency/import/preview', (_, b) => {
  const snapshot = JSON.stringify(db)
  try {
    return cmImport(b, true)
  } catch (e) {
    db = JSON.parse(snapshot)
    if (e.preview) return e.preview
    throw e
  }
})
on('POST', '/api/competency/import', (_, b) => cmImport(b, false))

// Demons kompetensmatris: samma exempelträd som Seed.cs, med kopplingar och två kurser.
function seedCompetency(d) {
  const CM_DEMO = `Systemutvecklare
  Generell utvecklarkunskap
    Dokumentstandarder
    git
    Mjukvaruarkitekturer
    Arkitekturmönster
    Felsökningsmetodik
    Säker utveckling
  Grunder i C#
    [Hög] Async/await
    [Hög] Arrayer / Collections
    [Hög] Generics
    [Hög] Interfaces
    [Låg] Delegates/events/action/func
    [Hög] Exception (try/catch/finally)
  Frontend/klient
    [Hög] HTML
    [Hög] CSS
    [Medel] JavaScript
    Ramverk
    Tillgänglighet
    UX
  Backend/server
    [Hög] Webbgrunder
    [Hög] API:er
    Autentisering & auktorisering
    [Medel] Databas
    Loggning
  Test
    [Hög] Enhetstester
    [Medel] End-to-End-tester
  Stödtjänster
    Containerisering
    DevOps
    [Ingen] AI
`
  d.cmNodes = []
  d.cmCourses = []
  d.cmSettings = {}
  d.seq.cmNodes = 0
  d.seq.cmCourses = 0
  const add = (pid, items) =>
    items.forEach((item, i) => {
      const n = { id: ++d.seq.cmNodes, parentId: pid, title: item.title, priority: item.priority, sortOrder: i + 1, links: [], skillIds: [] }
      d.cmNodes.push(n)
      add(n.id, item.children)
    })
  add(null, parseOutline(CM_DEMO))
  const node = (t) => d.cmNodes.find((n) => n.title === t)
  for (const [t, type] of [['Grunder i C#', 'Kärnkompetens'], ['Frontend/klient', 'Kärnkompetens'], ['Backend/server', 'Kärnkompetens'], ['Test', 'Kärnkompetens'], ['Stödtjänster', 'Breddkompetens']])
    Object.assign(node(t), { isKeyCompetency: true, competencyType: type })
  node('Grunder i C#').descriptionHtml = '<p>Språket och plattformen som de flesta av våra system är byggda i.</p>'
  node('Grunder i C#').links = [{ title: 'C#-dokumentationen', url: 'https://learn.microsoft.com/dotnet/csharp/' }]
  node('Test').descriptionHtml = '<p>Automatiserade tester på alla nivåer. Fråga områdesansvarig om testmiljöerna.</p>'
  for (const [t, area] of [['Frontend/klient', 'Frontend'], ['Backend/server', 'Backend'], ['Test', 'Test']])
    node(t).focusAreaId = d.focusAreas?.find((a) => a.name === area)?.id ?? null
  const skill = (name) => d.skillCatalog?.find((s) => s.name === name)?.id
  for (const [t, names] of [['Grunder i C#', ['.NET']], ['Ramverk', ['Vue', 'React', 'Angular']], ['JavaScript', ['TypeScript']], ['End-to-End-tester', ['Playwright']], ['Tillgänglighet', ['Tillgänglighet']], ['DevOps', ['Azure DevOps']]])
    node(t).skillIds = names.map(skill).filter(Boolean)
  const today = new Date()
  today.setHours(0, 0, 0, 0)
  const nextWeek = new Date(today)
  nextWeek.setDate(today.getDate() + 7 - today.getDay() + 2)
  const at = (day, h) => new Date(day.getTime() + h * 3600e3).toISOString()
  const ago = new Date(today.getTime() - 30 * 864e5)
  const kalle = d.resources.find((r) => r.name === 'Kalle Anka')
  d.cmCourses.push(
    { id: ++d.seq.cmCourses, nodeId: node('Async/await').id, title: 'Async/await i praktiken', start: at(nextWeek, 13), end: at(nextWeek, 15), url: 'https://teams.microsoft.com/', teacherResourceId: kalle?.id ?? null, teacherName: kalle ? null : 'Kalle Anka', description: 'Vi går igenom async/await med exempel från våra egna system. Ta med en dator.' },
    { id: ++d.seq.cmCourses, nodeId: node('Enhetstester').id, title: 'Introduktion till enhetstester', start: at(ago, 9), end: at(ago, 11), url: null, teacherResourceId: null, teacherName: 'Extern kursledare', description: null },
  )
}

// ---------- Kompetensplaner (v1.20, samma regler som CompetencyPlanEndpoints.cs) ----------
// Excel-exporten finns inte i demoläget; knappen döljs.
const cpToday = () => new Date().toISOString().slice(0, 10)
const cpIsOpen = (p) => !p.closedAt && p.opensOn <= cpToday()
const cpIsCoordinator = () => {
  const u = me()
  return !!u && (u.role === 'Admin' || extraRolesOf(u).includes('Utbildningssamordnare'))
}
const cpOwnResource = () => me()?.resourceId ?? null
function cpAccess(resourceId) {
  const u = me()
  if (!u) return { access: 'none', self: false }
  const self = u.resourceId === resourceId
  if (self || cpIsCoordinator()) return { access: 'full', self }
  return { access: u.role === 'Planerare' || u.role === 'Admin' ? 'wishes' : 'none', self: false }
}
const cpTypes = (p) => (p.resourceTypes?.length ? p.resourceTypes : ['Intern'])
const cpInScope = (p, r) => r.isActive && cpTypes(p).includes(r.type ?? 'Intern') && (!p.teamIds?.length || p.teamIds.includes(r.teamId))
const cpPeriodDto = (p, plans) => ({
  ...p,
  resourceTypes: cpTypes(p),
  teamIds: p.teamIds ?? [],
  isOpen: cpIsOpen(p),
  plans: plans ?? null,
})
const cpCurrent = () =>
  [...db.cpPeriods].filter(cpIsOpen).sort((a, b) => b.opensOn.localeCompare(a.opensOn) || b.id - a.id)[0] ?? null
const cpRoots = () => cmKids(null)
function cpKeys(treeId) {
  const out = []
  const walk = (pid) => cmKids(pid).forEach((c) => (c.isKeyCompetency && out.push(c), walk(c.id)))
  if (treeId) walk(treeId)
  return out
}
const cpEmpty = (r) => r.current == null && r.target == null && r.previousTarget == null && !r.howText && !(r.followUps ?? []).length
function cpSync(plan) {
  const byId = new Map(db.cmNodes.map((n) => [n.id, n]))
  if (plan.treeId && !byId.has(plan.treeId)) plan.treeId = null
  if (plan.otherRoleTreeId && !byId.has(plan.otherRoleTreeId)) plan.otherRoleTreeId = null
  const sync = (kind, treeId, group) => {
    const keys = cpKeys(treeId)
    const ids = new Set(keys.map((k) => k.id))
    plan.rows = plan.rows.filter((r) => {
      if (r.kind !== kind) return true
      if (r.nodeId && ids.has(r.nodeId)) {
        const n = byId.get(r.nodeId)
        r.title = n.title
        r.group = group(n)
        return true
      }
      if (r.nodeId && !byId.has(r.nodeId)) r.nodeId = null
      return !cpEmpty(r)
    })
    for (const k of keys) {
      if (plan.rows.some((r) => r.kind === kind && r.nodeId === k.id)) continue
      // En egen rad som är kopplad till området blir raden från trädet (v1.23).
      const own = plan.rows.find((r) => r.kind === 'Egen' && r.nodeId === k.id)
      if (own) Object.assign(own, { kind, title: k.title, group: group(k) })
      else
        plan.rows.push({ id: nextId('cpRows'), kind, nodeId: k.id, title: k.title, group: group(k), current: null, target: null, previousCurrent: null, previousTarget: null, howText: null, hindrance: null, hindranceText: null, followUpOn: null, moveStatus: null, followUps: [], sortOrder: 0, addedAt: nowIso() })
    }
  }
  sync('Trad', plan.treeId, (n) => n.competencyType || 'Nyckelkompetenser')
  const other = plan.otherRoleTreeId ? byId.get(plan.otherRoleTreeId)?.title : ''
  sync('AnnanRoll', plan.otherRoleTreeId, () => `Mot rollen ${other}`)
  cpOrder(plan)
}
function cpOrder(plan) {
  const pos = new Map()
  for (const root of cpRoots()) cpKeys(root.id).forEach((n, i) => pos.set(n.id, i))
  const types = db.cmSettings?.types ?? DEFAULT_TYPES
  const kindIx = { Trad: 0, AnnanRoll: 1, Egen: 2 }
  const typeIx = (g) => (types.indexOf(g) >= 0 ? types.indexOf(g) : 100)
  plan.rows.sort(
    (a, b) =>
      kindIx[a.kind] - kindIx[b.kind] ||
      (a.kind === 'Trad' ? typeIx(a.group) - typeIx(b.group) : 0) ||
      (a.kind === 'Egen' ? a.sortOrder - b.sortOrder : (pos.get(a.nodeId) ?? 1e4) - (pos.get(b.nodeId) ?? 1e4)) ||
      a.id - b.id,
  )
  plan.rows.forEach((r, i) => (r.sortOrder = i))
}
function cpPrevious(period, resourceId) {
  return db.cpPlans
    .filter((p) => p.resourceId === resourceId && p.periodId !== period.id)
    .map((p) => ({ p, period: db.cpPeriods.find((x) => x.id === p.periodId) }))
    .filter((x) => x.period && x.period.opensOn < period.opensOn)
    .sort((a, b) => b.period.opensOn.localeCompare(a.period.opensOn))[0] ?? null
}
function cpCreate(period, resourceId) {
  const prev = cpPrevious(period, resourceId)?.p
  const roots = cpRoots()
  const defaultTree = roots.find((r) => cpKeys(r.id).length)?.id ?? roots[0]?.id ?? null
  const plan = {
    id: nextId('cpPlans'),
    resourceId,
    periodId: period.id,
    treeId: prev?.treeId && roots.some((r) => r.id === prev.treeId) ? prev.treeId : defaultTree,
    otherRoleTreeId: prev?.otherRoleTreeId ?? null,
    status: 'Utkast',
    submittedAt: null,
    reviewedAt: null,
    reviewedBy: null,
    reviewNotesHtml: null,
    goalNow: prev?.goalNow ?? null,
    goalTomorrow: prev?.goalTomorrow ?? null,
    goalFuture: prev?.goalFuture ?? null,
    targetRole: prev?.targetRole ?? null,
    teachWillingness: prev?.teachWillingness ?? null,
    teachComment: prev?.teachComment ?? null,
    wishComments: { ...(prev?.wishComments ?? {}) },
    wishes: (prev?.wishes ?? []).map((w) => ({ ...w, id: nextId('cpWishes'), stillRelevant: true })),
    rows: [],
    createdAt: nowIso(),
    updatedAt: nowIso(),
    updatedBy: me()?.displayName ?? 'System',
  }
  if (plan.otherRoleTreeId === plan.treeId) plan.otherRoleTreeId = null
  for (const r of prev?.rows ?? []) {
    if (r.kind === 'Trad' || (r.kind === 'AnnanRoll' && !plan.otherRoleTreeId)) continue
    plan.rows.push({ ...r, id: nextId('cpRows'), current: null, target: null, previousCurrent: r.current, previousTarget: r.target, howText: null, hindrance: null, hindranceText: null, followUpOn: null, moveStatus: null, followUps: [] })
  }
  cpSync(plan)
  for (const row of plan.rows) {
    const p = row.kind !== 'Egen' && row.nodeId ? prev?.rows.find((x) => x.nodeId === row.nodeId) : null
    if (p) Object.assign(row, { previousCurrent: p.current, previousTarget: p.target })
  }
  db.cpPlans.push(plan)
  return plan
}
// Nytt sedan inlämningen (v1.34): rader från trädet som kom in efter att planen lämnades in.
const cpIsNew = (plan, r) => r.kind !== 'Egen' && !!plan.submittedAt && !!r.addedAt && new Date(r.addedAt) > new Date(plan.submittedAt)
const cpReopened = (p) => p.status === 'Utkast' && !!p.reopenedAt && !!p.submittedAt
const cpChanged = (p) => p.status === 'Avstamd' && p.reviewedAt && new Date(p.updatedAt) - new Date(p.reviewedAt) > 5000
// Personens kompetenser som hör till området eller områden under det (v1.25), i personens ordning.
function cpRowSkills(resource, nodeId, self) {
  if (!resource || !nodeId) return null
  if (!self && parseSections(resource.hiddenSections, PERSON_SECTIONS).includes('kompetenser')) return []
  const ids = new Set([...cmSubtree(nodeId)].flatMap((id) => db.cmNodes.find((n) => n.id === id)?.skillIds ?? []))
  return splitSkills(resource.skills).filter((name) => {
    const s = findSkill(name)
    return s && ids.has(s.id)
  })
}
function cpRowDto(r, resource = null, self = false, plan = null) {
  const node = r.nodeId ? db.cmNodes.find((n) => n.id === r.nodeId) : null
  const priority = node?.priority ?? null
  return {
    ...r,
    priority,
    expectedLevel: priority ? { Hog: '4–5', Medel: '3', Lag: '1–2', Ingen: '0' }[priority] : null,
    change: planChange(r.current, r.target),
    isMove: isMove(r.current, r.target),
    result: planResult(r.previousCurrent, r.previousTarget, r.current),
    followUps: [...(r.followUps ?? [])].sort((a, b) => a.date.localeCompare(b.date) || a.id - b.id),
    skills: cpRowSkills(resource, r.nodeId, self),
    isNew: !!plan && cpIsNew(plan, r),
  }
}
function cpDto(plan, access, self) {
  const full = access === 'full'
  const period = db.cpPeriods.find((p) => p.id === plan.periodId)
  const r = db.resources.find((x) => x.id === plan.resourceId)
  const tree = (id) => (id ? db.cmNodes.find((n) => n.id === id) : null)
  const ref = (n) => (n ? { id: n.id, title: n.title } : null)
  const prev = full ? cpPrevious(period, r.id) : null
  return {
    id: plan.id,
    resourceId: r.id,
    resourceName: r.name,
    resourceSlug: r.slug,
    teamName: db.teams.find((t) => t.id === r.teamId)?.name ?? null,
    period: cpPeriodDto(period),
    access,
    isSelf: self,
    canEdit: full && !period.closedAt,
    canReview: full && cpIsCoordinator(),
    tree: full ? ref(tree(plan.treeId)) : null,
    otherRoleTree: full ? ref(tree(plan.otherRoleTreeId)) : null,
    trees: full ? cpRoots().map(ref) : [],
    status: full ? plan.status : null,
    submittedAt: full ? plan.submittedAt : null,
    reviewedAt: full ? plan.reviewedAt : null,
    reviewedBy: full ? plan.reviewedBy : null,
    reviewNotesHtml: full ? plan.reviewNotesHtml : null,
    changedAfterReview: full && cpChanged(plan),
    updatedAt: full ? plan.updatedAt : null,
    updatedBy: full ? plan.updatedBy : null,
    rows: full ? plan.rows.map((x) => cpRowDto(x, r, self, plan)) : [],
    reopenedAt: full ? (plan.reopenedAt ?? null) : null,
    newRows: full ? plan.rows.filter((x) => cpIsNew(plan, x)).length : 0,
    moves: full ? countMoves(plan.rows) : null,
    goalNow: plan.goalNow,
    goalTomorrow: plan.goalTomorrow,
    goalFuture: plan.goalFuture,
    targetRole: plan.targetRole,
    teachWillingness: plan.teachWillingness,
    teachComment: plan.teachComment,
    wishComments: plan.wishComments ?? {},
    wishes: plan.wishes,
    previousPeriodName: prev?.period.name ?? null,
    levels: db.cmSettings?.levels ?? DEFAULT_LEVELS,
    periods: full
      ? db.cpPlans
          .filter((p) => p.resourceId === r.id)
          .map((p) => db.cpPeriods.find((x) => x.id === p.periodId))
          .sort((a, b) => b.opensOn.localeCompare(a.opensOn))
          .map((p) => ({ id: p.id, name: p.name, isOpen: cpIsOpen(p) }))
      : [],
  }
}
/** Personen, perioden och planen, med samma behörighet och 404 som backend. */
function cpLoad(key, q, { create = true, write = false } = {}) {
  const r = resolveSlug('person', String(key))
  if (!r) fail('Hittades inte.', 404)
  const { access, self } = cpAccess(r.id)
  if (access === 'none' || (write && access !== 'full')) fail('Hittades inte.', 404)
  const pid = Number(q.get('period')) || null
  const period = pid
    ? db.cpPeriods.find((p) => p.id === pid)
    : cpCurrent() ??
      db.cpPlans
        .filter((p) => p.resourceId === r.id)
        .map((p) => db.cpPeriods.find((x) => x.id === p.periodId))
        .sort((a, b) => b.opensOn.localeCompare(a.opensOn))[0]
  if (!period) {
    if (pid) fail('Hittades inte.', 404)
    return { none: true }
  }
  let plan = db.cpPlans.find((p) => p.resourceId === r.id && p.periodId === period.id)
  if (!plan) {
    if (access !== 'full' || !create) fail('Hittades inte.', 404)
    if (!cpIsOpen(period) && !(cpIsCoordinator() && !period.closedAt)) fail('Hittades inte.', 404)
    if (!cpIsCoordinator() && !cpInScope(period, r)) fail('Hittades inte.', 404)
    plan = cpCreate(period, r.id)
    save()
  } else if (!period.closedAt && access === 'full') cpSync(plan)
  if (write && period.closedAt) fail('Planperioden är stängd.')
  return { r, plan, period, access, self }
}
function cpLogChange(plan, r, period) {
  const actor = me()?.displayName
  const since = Date.now() - 30 * 60e3
  const recent = [...db.changes].reverse().find((c) => c.entityType === 'Kompetensplan' && c.entityId === plan.id && c.action === 'Ändrad' && c.user === actor && new Date(c.timestamp) > since)
  if (recent) recent.timestamp = nowIso()
  else log('Kompetensplan', plan.id, 'Ändrad', `${period.name} för ${r.name} ändrades`, { resourceId: r.id })
}
/** Ändringsloggen: rader om kompetensplaner bara för samordnare, admin och personen själv. */
const cpVisible = (c) => c.entityType !== 'Kompetensplan' || cpIsCoordinator() || (cpOwnResource() && c.resourceId === cpOwnResource())

on('GET', '/api/competency/periods', () => {
  coordinator()
  return [...db.cpPeriods]
    .sort((a, b) => b.opensOn.localeCompare(a.opensOn) || b.id - a.id)
    .map((p) => cpPeriodDto(p, db.cpPlans.filter((x) => x.periodId === p.id).length))
})
on('GET', '/api/competency/periods/current', () => {
  if (!me()) fail('Du behöver logga in.', 401)
  const p = cpCurrent()
  if (!p) return null
  const r = db.resources.find((x) => x.id === cpOwnResource())
  return { period: cpPeriodDto(p), inScope: !!r && cpInScope(p, r), status: db.cpPlans.find((x) => x.periodId === p.id && x.resourceId === r?.id)?.status ?? null }
})
function cpApplyPeriod(p, b) {
  const name = clean(b.name)
  if (!name) fail('Planperioden behöver ett namn.')
  if (name.length > 80) fail('Namnet får vara högst 80 tecken.')
  if (!b.opensOn || !b.dueOn) fail('Ange när planperioden öppnar och sista dag.')
  if (b.dueOn < b.opensOn) fail('Sista dag kan inte vara före öppningsdagen.')
  if (b.recommendedMoves != null && (b.recommendedMoves < 1 || b.recommendedMoves > 20)) fail('Rekommenderat antal förflyttningar ska vara 1–20.')
  if (db.cpPeriods.some((x) => x.id !== p.id && x.name.toLowerCase() === name.toLowerCase())) fail(`Det finns redan en planperiod som heter ${name}.`)
  Object.assign(p, {
    name,
    opensOn: b.opensOn,
    dueOn: b.dueOn,
    instructionsHtml: sanitizeHtml(b.instructionsHtml) || null,
    recommendedMoves: b.recommendedMoves ?? p.recommendedMoves ?? 3,
    defaultFollowUpOn: b.defaultFollowUpOn || null,
  })
  if (b.resourceTypes) p.resourceTypes = b.resourceTypes.length ? b.resourceTypes : ['Intern']
  if (b.teamIds) p.teamIds = b.teamIds
  if (b.closed != null) p.closedAt = b.closed ? (p.closedAt ?? nowIso()) : null
}
on('POST', '/api/competency/periods', (_, b) => {
  coordinator()
  const p = { id: nextId('cpPeriods'), closedAt: null, recommendedMoves: 3, resourceTypes: ['Intern'], teamIds: [], createdAt: nowIso() }
  cpApplyPeriod(p, b)
  db.cpPeriods.push(p)
  log('Planperiod', p.id, 'Skapad', `Planperioden ${p.name} skapades (${p.opensOn} – ${p.dueOn})`)
  return cpPeriodDto(p, 0)
})
on('PUT', '/api/competency/periods/:id', (_, b, id) => {
  coordinator()
  const p = db.cpPeriods.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const wasClosed = !!p.closedAt
  const before = { ...p }
  cpApplyPeriod(p, b)
  const d = diff(['Namn', before.name, p.name], ['Öppnar', before.opensOn, p.opensOn], ['Sista dag', before.dueOn, p.dueOn], ['Rekommenderat', before.recommendedMoves, p.recommendedMoves], ['Uppföljning', before.defaultFollowUpOn, p.defaultFollowUpOn])
  log('Planperiod', p.id, 'Ändrad', !!p.closedAt !== wasClosed ? `Planperioden ${p.name} ${p.closedAt ? 'stängdes' : 'öppnades igen'}` : withDiff(`Planperioden ${p.name} ändrades`, d))
  return cpPeriodDto(p, db.cpPlans.filter((x) => x.periodId === p.id).length)
})
on('DELETE', '/api/competency/periods/:id', (_, __, id) => {
  coordinator()
  const p = db.cpPeriods.find((x) => x.id === id) ?? fail('Hittades inte.', 404)
  const plans = db.cpPlans.filter((x) => x.periodId === id)
  const latest = [...db.cpPeriods].sort((a, b) => b.opensOn.localeCompare(a.opensOn) || b.id - a.id).slice(0, 2).map((x) => x.id)
  if (plans.length && latest.includes(id)) fail('Innevarande och förra planperioden behålls. Äldre planperioder kan tas bort.')
  db.cpPeriods = db.cpPeriods.filter((x) => x.id !== id)
  db.cpPlans = db.cpPlans.filter((x) => x.periodId !== id)
  log('Planperiod', id, 'Borttagen', `Planperioden ${p.name} togs bort${plans.length ? ` med ${plans.length} planer` : ''}`)
})
on('GET', '/api/competency/plans', (q) => {
  coordinator()
  const periods = [...db.cpPeriods].sort((a, b) => b.opensOn.localeCompare(a.opensOn) || b.id - a.id)
  const pid = Number(q.get('period')) || null
  const period = pid ? periods.find((p) => p.id === pid) : (cpCurrent() ?? periods[0])
  if (pid && !period) fail('Hittades inte.', 404)
  if (!period) return { period: null, periods: periods.map((p) => cpPeriodDto(p)), plans: [] }
  const plans = db.cpPlans.filter((p) => p.periodId === period.id)
  const items = db.resources
    .filter((r) => cpInScope(period, r) || plans.some((p) => p.resourceId === r.id))
    .map((r) => {
      const plan = plans.find((p) => p.resourceId === r.id)
      const filled = plan ? plan.rows.filter((x) => x.current != null || x.target != null).length : 0
      const status = !plan || (plan.status === 'Utkast' && !filled && !plan.wishes.length && !plan.goalNow) ? 'EjPaborjad' : plan.status
      const next = plan?.rows.filter((x) => isMove(x.current, x.target) && x.followUpOn && !['Klar', 'Struken'].includes(x.moveStatus)).map((x) => x.followUpOn).sort()[0] ?? null
      return {
        resourceId: r.id,
        name: r.name,
        slug: r.slug,
        teamName: db.teams.find((t) => t.id === r.teamId)?.name ?? null,
        planId: plan?.id ?? null,
        status,
        filled,
        total: plan?.rows.length ?? 0,
        moves: plan ? countMoves(plan.rows) : 0,
        nextFollowUp: next,
        submittedAt: plan?.submittedAt ?? null,
        reviewedAt: plan?.reviewedAt ?? null,
        changedAfterReview: !!plan && cpChanged(plan),
        hasAccount: db.users.some((u) => u.isActive && u.resourceId === r.id),
        inScope: cpInScope(period, r),
        reopened: !!plan && cpReopened(plan),
        newRows: plan ? plan.rows.filter((x) => cpIsNew(plan, x)).length : 0,
      }
    })
    .sort((a, b) => (a.teamName ?? '￿').localeCompare(b.teamName ?? '￿', 'sv') || a.name.localeCompare(b.name, 'sv'))
  return { period: cpPeriodDto(period, plans.length), periods: periods.map((p) => cpPeriodDto(p)), plans: items }
})
on('GET', '/api/people/([^/]+)/competency-plan', (q, __, key) => {
  const c = cpLoad(key, q)
  return c.none ? null : cpDto(c.plan, c.access, c.self)
})
on('PUT', '/api/people/([^/]+)/competency-plan', (q, b, key) => {
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true })
  const before = JSON.stringify(plan)
  if (b.treeId && b.treeId !== plan.treeId) {
    if (!cpRoots().some((x) => x.id === b.treeId)) fail('Trädet finns inte.')
    plan.treeId = b.treeId
    plan.rows = plan.rows.filter((x) => x.kind !== 'Trad' || !cpEmpty(x))
    cpSync(plan)
  }
  if (b.rows) {
    const seen = new Set()
    let own = 0
    const next = []
    for (const rr of b.rows) {
      let row = rr.id ? plan.rows.find((x) => x.id === rr.id) : null
      if (rr.id && !row) fail('Raden finns inte i planen. Ladda om sidan.')
      if (!row) row = { id: nextId('cpRows'), kind: 'Egen', nodeId: null, group: 'Egna rader', previousCurrent: null, previousTarget: null, followUps: [] }
      seen.add(row.id)
      if (row.kind === 'Egen' && row.nodeId && db.cmNodes.some((n) => n.id === row.nodeId)) {
        // En kopplad egen rad har områdets namn (v1.23).
        own++
        row.sortOrder = 1000 + own
      } else if (row.kind === 'Egen') {
        own++
        const t = clean(rr.title)
        if (!t) fail('En egen rad behöver ett namn.')
        row.title = t
        row.sortOrder = 1000 + own
      }
      for (const v of [rr.current, rr.target]) if (v != null && (v < 0 || v > 5)) fail(v === rr.current ? 'Nu ska vara 0–5.' : 'Mål ska vara 0–5.')
      const wasMove = isMove(row.current, row.target)
      Object.assign(row, {
        current: rr.current ?? null,
        target: rr.target ?? null,
        howText: clean(rr.howText),
        hindrance: rr.hindrance || null,
        hindranceText: clean(rr.hindranceText),
        followUpOn: rr.followUpOn || null,
        moveStatus: rr.moveStatus || null,
      })
      if (!wasMove && isMove(row.current, row.target)) {
        row.followUpOn ??= period.defaultFollowUpOn ?? null
        row.moveStatus ??= 'Planerad'
      }
      next.push(row)
    }
    if (own > 5) fail('Högst 5 egna rader.')
    plan.rows = [...plan.rows.filter((x) => x.kind !== 'Egen' && !seen.has(x.id)), ...next]
    cpOrder(plan)
  }
  for (const k of ['goalNow', 'goalTomorrow', 'goalFuture', 'targetRole', 'teachComment']) if (b[k] !== undefined && b[k] !== null) plan[k] = clean(b[k])
  if (b.teachWillingness !== undefined && b.teachWillingness !== null) plan.teachWillingness = b.teachWillingness || null
  if (b.wishComments) plan.wishComments = Object.fromEntries(Object.entries(b.wishComments).filter(([, v]) => clean(v)).map(([k, v]) => [k, clean(v)]))
  if (b.wishes) {
    const list = []
    for (const w of b.wishes) {
      const text = clean(w.text)
      if (!text) fail('Ett önskemål saknar text.')
      if (list.some((x) => x.kind === w.kind && x.text.toLowerCase() === text.toLowerCase())) continue
      list.push({ id: plan.wishes.find((x) => x.kind === w.kind && x.text === text)?.id ?? nextId('cpWishes'), kind: w.kind, nodeId: w.nodeId ?? null, skillId: w.skillId ?? null, applicationId: w.applicationId ?? null, text, stillRelevant: w.stillRelevant ?? null })
    }
    plan.wishes = list
  }
  const contentChanged = JSON.stringify(plan) !== before
  let reviewChanged = false
  if (b.reviewNotesHtml !== undefined && b.reviewNotesHtml !== null && cpIsCoordinator()) {
    const notes = sanitizeHtml(b.reviewNotesHtml) || null
    reviewChanged = notes !== plan.reviewNotesHtml
    plan.reviewNotesHtml = notes
  }
  if (contentChanged) Object.assign(plan, { updatedAt: nowIso(), updatedBy: me().displayName })
  if (reviewChanged && !contentChanged) log('Kompetensplan', plan.id, 'Ändrad', `Anteckningarna från avstämningen i ${period.name} för ${r.name} ändrades`, { resourceId: r.id })
  else if (contentChanged) cpLogChange(plan, r, period)
  return cpDto(plan, access, self)
})
// Flytta in i trädet (v1.23), som LinkOwnRow i Services/CompetencyPlans.cs.
function cpLinkOwn(plan, row, node) {
  const byId = new Map(db.cmNodes.map((n) => [n.id, n]))
  let root = node
  for (let g = 0; root.parentId != null && g < 1000; g++) root = byId.get(root.parentId)
  const kind = !node.isKeyCompetency ? 'Egen' : root.id === plan.treeId ? 'Trad' : root.id === plan.otherRoleTreeId ? 'AnnanRoll' : 'Egen'
  const other = plan.rows.find((r) => r !== row && r.nodeId === node.id && r.kind === kind)
  if (other) {
    if (!cpEmpty(other)) return `Planen har redan en rad för ${node.title}.`
    plan.rows = plan.rows.filter((r) => r !== other)
  }
  const group = kind === 'Trad' ? node.competencyType || 'Nyckelkompetenser' : kind === 'AnnanRoll' ? `Mot rollen ${root.title}` : 'Egna rader'
  Object.assign(row, { kind, nodeId: node.id, title: node.title, group })
  cpOrder(plan)
  return null
}
on('POST', '/api/people/([^/]+)/competency-plan/rows/(\\d+)/to-tree', (q, b, key, rowId) => {
  coordinator()
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true, create: false })
  const row = plan.rows.find((x) => x.id === Number(rowId)) ?? fail('Hittades inte.', 404)
  if (row.kind !== 'Egen') fail('Bara egna rader kan flyttas in i trädet.')
  if (row.nodeId && db.cmNodes.some((n) => n.id === row.nodeId)) fail('Raden är redan kopplad till ett område i kompetensmatrisen.')
  let node
  if (b.nodeId) {
    node = db.cmNodes.find((n) => n.id === b.nodeId) ?? fail('Området finns inte.')
    if (node.parentId == null) fail('Välj ett område, inte ett helt träd.')
  } else {
    const parent = (b.parentId && db.cmNodes.find((n) => n.id === b.parentId)) || fail('Välj var i trädet området ska ligga.')
    const same = cmKids(parent.id).find((n) => skillKey(n.title) === skillKey(row.title))
    if (same) fail(`Det finns redan ett område som heter ${same.title} under ${parent.title}. Koppla raden till det i stället.`)
    node = { id: nextId('cmNodes'), parentId: parent.id, sortOrder: cmNextOrder(parent.id), links: [], skillIds: [] }
    cmApply(node, { title: row.title, priority: b.priority, isKeyCompetency: b.isKeyCompetency, competencyType: b.competencyType })
    db.cmNodes.push(node)
    try {
      cmKeyCheck()
    } catch (e) {
      db.cmNodes = db.cmNodes.filter((n) => n !== node)
      throw e
    }
    log(CM, node.id, 'Skapad', `Området ${cmPath(node)} lades till i kompetensmatrisen från en egen rad i en kompetensplan`)
  }
  const ownKey = skillKey(row.title)
  const error = cpLinkOwn(plan, row, node)
  if (error) fail(error)
  log('Kompetensplan', plan.id, 'Ändrad', `En egen rad i ${period.name} kopplades till ${cmPath(node)} i kompetensmatrisen för ${r.name}`, { resourceId: r.id })
  let others = 0
  for (const p of db.cpPlans) {
    if (p === plan || db.cpPeriods.find((x) => x.id === p.periodId)?.closedAt) continue
    const match = p.rows.find((x) => x.kind === 'Egen' && !x.nodeId && skillKey(x.title) === ownKey)
    if (!match || cpLinkOwn(p, match, node)) continue
    others++
    const res = db.resources.find((x) => x.id === p.resourceId)
    log('Kompetensplan', p.id, 'Ändrad', `En egen rad i ${db.cpPeriods.find((x) => x.id === p.periodId).name} kopplades till ${cmPath(node)} i kompetensmatrisen för ${res?.name}`, { resourceId: p.resourceId })
  }
  return { plan: cpDto(plan, access, self), node: cmNodeDto(node), otherPlans: others }
})
on('POST', '/api/people/([^/]+)/competency-plan/other-role', (q, b, key) => {
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true })
  if (b.treeId) {
    const tree = cpRoots().find((x) => x.id === b.treeId) ?? fail('Trädet finns inte.')
    if (b.treeId === plan.treeId) fail('Välj ett annat träd än planens eget.')
    if (!cpKeys(b.treeId).length) fail(`Trädet ${tree.title} har inga nyckelkompetenser än.`)
    plan.rows = plan.rows.filter((x) => x.kind !== 'AnnanRoll')
    plan.otherRoleTreeId = b.treeId
    log('Kompetensplan', plan.id, 'Ändrad', `Rader mot en annan roll lades till i ${period.name} för ${r.name}`, { resourceId: r.id })
  } else if (plan.otherRoleTreeId) {
    plan.rows = plan.rows.filter((x) => x.kind !== 'AnnanRoll')
    plan.otherRoleTreeId = null
    log('Kompetensplan', plan.id, 'Ändrad', `Raderna mot en annan roll togs bort i ${period.name} för ${r.name}`, { resourceId: r.id })
  }
  cpSync(plan)
  Object.assign(plan, { updatedAt: nowIso(), updatedBy: me().displayName })
  return cpDto(plan, access, self)
})
on('POST', '/api/people/([^/]+)/competency-plan/submit', (q, _, key) => {
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true })
  if (plan.status !== 'Utkast') fail('Planen är redan inlämnad.')
  const again = plan.submittedAt ? ' igen' : ''
  Object.assign(plan, { status: 'Inlamnad', submittedAt: nowIso() })
  log('Kompetensplan', plan.id, 'Inlämnad', self ? `${r.name} lämnade in ${period.name}${again}` : `${period.name} för ${r.name} lämnades in${again}`, { resourceId: r.id })
  return cpDto(plan, access, self)
})
on('POST', '/api/people/([^/]+)/competency-plan/reopen', (q, _, key) => {
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true })
  if (plan.status === 'Utkast') fail('Planen är inte inlämnad.')
  if (plan.status === 'Avstamd') fail('Planen är avstämd. Ångra avstämningen först.')
  Object.assign(plan, { status: 'Utkast', reopenedAt: nowIso() })
  log('Kompetensplan', plan.id, 'Öppnad igen', self ? `${r.name} öppnade ${period.name} igen` : `${period.name} för ${r.name} öppnades igen`, { resourceId: r.id })
  return cpDto(plan, access, self)
})
on('POST', '/api/people/([^/]+)/competency-plan/review', (q, b, key) => {
  const { r, plan, period, access, self } = cpLoad(key, q, { write: true })
  if (!cpIsCoordinator()) fail('Hittades inte.', 404)
  if (b.notesHtml != null) plan.reviewNotesHtml = sanitizeHtml(b.notesHtml) || null
  if (b.reviewed !== false) {
    Object.assign(plan, { status: 'Avstamd', submittedAt: plan.submittedAt ?? nowIso(), reviewedAt: nowIso(), reviewedBy: me().displayName })
    log('Kompetensplan', plan.id, 'Avstämd', `${period.name} för ${r.name} stämdes av`, { resourceId: r.id })
  } else {
    const draft = !plan.submittedAt || (plan.reopenedAt && new Date(plan.reopenedAt) > new Date(plan.submittedAt))
    Object.assign(plan, { status: draft ? 'Utkast' : 'Inlamnad', reviewedAt: null, reviewedBy: null })
    log('Kompetensplan', plan.id, 'Avstämd', `Avstämningen av ${period.name} för ${r.name} ångrades`, { resourceId: r.id })
  }
  return cpDto(plan, access, self)
})
on('POST', '/api/competency/rows/:id/follow-ups', (_, b, id) => {
  const plan = db.cpPlans.find((p) => p.rows.some((x) => x.id === id)) ?? fail('Hittades inte.', 404)
  if (cpAccess(plan.resourceId).access !== 'full') fail('Hittades inte.', 404)
  const period = db.cpPeriods.find((p) => p.id === plan.periodId)
  if (period.closedAt) fail('Planperioden är stängd.')
  const row = plan.rows.find((x) => x.id === id)
  const text = clean(b.text) ?? fail('Skriv vad som har hänt.')
  const f = { id: nextId('cpFollowUps'), date: b.date || cpToday(), authorName: me().displayName, text, statusAfter: b.statusAfter || null }
  row.followUps = [...(row.followUps ?? []), f]
  if (f.statusAfter) row.moveStatus = f.statusAfter
  Object.assign(plan, { updatedAt: nowIso(), updatedBy: me().displayName })
  const r = db.resources.find((x) => x.id === plan.resourceId)
  log('Kompetensplan', plan.id, 'Uppföljning', `Uppföljning i ${period.name} för ${r.name}`, { resourceId: r.id })
  return f
})
// ---------- Uppföljning och översikt (v1.21, samma regler som CompetencyInsights.cs) ----------
// Excel-exporten av matrisen finns inte i demoläget; länken döljs.
const CI_MIN = 3
const CI_STRONG = 4
const ciSv = (a, b) => a.localeCompare(b, 'sv')
const ciExpected = (p) => (p ? { Hog: '4–5', Medel: '3', Lag: '1–2', Ingen: '0' }[p] : null)
const ciStatus = (plan) =>
  !plan || (plan.status === 'Utkast' && !plan.rows.some((x) => x.current != null || x.target != null) && !plan.wishes.length && !plan.goalNow)
    ? 'EjPaborjad'
    : plan.status
const ciAfter = (r) => (r.moveStatus === 'Struken' ? r.current : (r.target ?? r.current))
const ciRaises = (r) => r.current != null && r.target != null && r.target > r.current && r.moveStatus !== 'Struken'
const ciPerson = (res, row) => ({ resourceId: res.id, name: res.name, slug: res.slug, current: row.current, target: row.target })
const ciRef = (res) => ({ id: res.id, name: res.name, slug: res.slug })
function ciRoot(id) {
  let n = db.cmNodes.find((x) => x.id === id)
  while (n?.parentId != null) n = db.cmNodes.find((x) => x.id === n.parentId)
  return n?.id ?? 0
}
/** Planperioden (angiven, innevarande eller senaste), aktiva personer (i teamet) och deras planer. */
function ciLoad(q) {
  const periods = [...db.cpPeriods].sort((a, b) => b.opensOn.localeCompare(a.opensOn) || b.id - a.id)
  const pid = Number(q.get('period')) || null
  const period = pid ? (periods.find((p) => p.id === pid) ?? fail('Hittades inte.', 404)) : (cpCurrent() ?? periods[0] ?? null)
  const team = Number(q.get('team')) || null
  const resources = new Map(db.resources.filter((r) => r.isActive && (!team || r.teamId === team)).map((r) => [r.id, r]))
  const plans = period ? db.cpPlans.filter((p) => p.periodId === period.id && resources.has(p.resourceId)) : []
  const rows = plans.flatMap((p) => p.rows.filter((r) => r.kind !== 'Egen' && r.nodeId).map((row) => ({ res: resources.get(p.resourceId), plan: p, row })))
  return { period, periods, resources, plans, rows, today: cpToday() }
}
const ciPeriodDto = (d) => (d.period ? cpPeriodDto(d.period, d.plans.length) : null)
const ciPeople = (d) => {
  const by = new Map(d.plans.map((p) => [p.resourceId, p]))
  return d.period ? [...d.resources.values()].filter((r) => cpInScope(d.period, r) || by.has(r.id)) : []
}
on('GET', '/api/competency/overview', (q) => {
  coordinator()
  const d = ciLoad(q)
  const threshold = db.cmSettings.threshold ?? 3
  const windowDays = db.cmSettings.windowDays ?? 14
  const periods = d.periods.map((p) => cpPeriodDto(p))
  if (!d.period) return { period: null, periods, status: null, followUps: [], overdue: 0, candidates: [], otherRoles: [], vulnerabilities: [], hindrances: [], threshold, windowDays }
  const by = new Map(d.plans.map((p) => [p.resourceId, p]))
  const people = ciPeople(d).map((r) => ({ r, status: ciStatus(by.get(r.id)) }))
  const count = (teamId, name, list) => ({
    teamId, name, total: list.length,
    notStarted: list.filter((x) => x.status === 'EjPaborjad').length, draft: list.filter((x) => x.status === 'Utkast').length,
    submitted: list.filter((x) => x.status === 'Inlamnad').length, reviewed: list.filter((x) => x.status === 'Avstamd').length,
  })
  const teamMap = new Map()
  for (const x of people) {
    const k = x.r.teamId ?? 0
    if (!teamMap.has(k)) teamMap.set(k, [])
    teamMap.get(k).push(x)
  }
  const teams = [...teamMap.entries()]
    .map(([k, list]) => count(k || null, db.teams.find((t) => t.id === k)?.name ?? 'Utan team', list))
    .sort((a, b) => (a.teamId == null) - (b.teamId == null) || ciSv(a.name, b.name))
  const all = count(null, 'Alla', people)
  const days = Math.round((new Date(d.period.dueOn) - new Date(d.today)) / 864e5)
  const status = { ...all, daysLeft: days, teams }
  delete status.teamId
  delete status.name

  const until = new Date(new Date(d.today).getTime() + windowDays * 864e5).toISOString().slice(0, 10)
  const followUps = d.plans
    .flatMap((p) => p.rows.map((row) => ({ p, row })))
    .filter(({ row }) => isMove(row.current, row.target) && row.followUpOn && row.followUpOn <= until && !['Klar', 'Struken'].includes(row.moveStatus))
    .map(({ p, row }) => {
      const r = d.resources.get(p.resourceId)
      const last = (row.followUps ?? []).map((f) => f.date).sort().at(-1) ?? null
      return {
        rowId: row.id, planId: p.id, resourceId: r.id, name: r.name, slug: r.slug, teamName: db.teams.find((t) => t.id === r.teamId)?.name ?? null,
        title: row.title, current: row.current, target: row.target, followUpOn: row.followUpOn, moveStatus: row.moveStatus,
        overdue: row.followUpOn < d.today, howText: row.howText, lastFollowUp: last,
      }
    })
    .sort((a, b) => a.followUpOn.localeCompare(b.followUpOn) || ciSv(a.name, b.name))

  const now = new Date()
  const teach = d.plans.flatMap((p) => p.wishes.filter((w) => w.kind === 'HallaKurs').map((w) => ({ res: d.resources.get(p.resourceId), w })))
  const groups = new Map()
  for (const x of d.rows.filter((x) => ciRaises(x.row))) {
    if (!groups.has(x.row.nodeId)) groups.set(x.row.nodeId, [])
    groups.get(x.row.nodeId).push(x)
  }
  const candidates = [...groups.entries()]
    .filter(([id, list]) => list.length >= threshold && db.cmNodes.some((n) => n.id === id))
    .map(([id, list]) => {
      const node = db.cmNodes.find((n) => n.id === id)
      const teachers = [...new Map(teach.filter((t) => t.w.nodeId === id || (t.w.text ?? '').toLowerCase() === node.title.toLowerCase()).map((t) => [t.res.id, ciRef(t.res)])).values()]
      return {
        nodeId: id, title: node.title, path: cmPath(node), treeId: ciRoot(id), priority: node.priority ?? null,
        people: list.map((x) => ciPerson(x.res, x.row)).sort((a, b) => ciSv(a.name, b.name)), teachers,
        upcomingCourses: db.cmCourses.filter((c) => c.nodeId === id && new Date(c.end ?? c.start) >= now).length,
      }
    })
    .sort((a, b) => b.people.length - a.people.length || ciSv(a.title, b.title))

  const roleMap = new Map()
  for (const p of d.plans.filter((p) => p.otherRoleTreeId && db.cmNodes.some((n) => n.id === p.otherRoleTreeId))) {
    if (!roleMap.has(p.otherRoleTreeId)) roleMap.set(p.otherRoleTreeId, [])
    roleMap.get(p.otherRoleTreeId).push(ciRef(d.resources.get(p.resourceId)))
  }
  const otherRoles = [...roleMap.entries()]
    .map(([treeId, people]) => ({ treeId, title: db.cmNodes.find((n) => n.id === treeId).title, people: people.sort((a, b) => ciSv(a.name, b.name)) }))
    .sort((a, b) => b.people.length - a.people.length || ciSv(a.title, b.title))

  const vmap = new Map()
  for (const x of d.rows.filter((x) => x.row.current != null)) {
    if (!vmap.has(x.row.nodeId)) vmap.set(x.row.nodeId, [])
    vmap.get(x.row.nodeId).push(x)
  }
  const byName = (a, b) => ciSv(a.name, b.name)
  const vulnerabilities = [...vmap.entries()]
    .map(([id, list]) => ({ node: db.cmNodes.find((n) => n.id === id), list }))
    .filter(({ node }) => node?.isKeyCompetency && ['Hog', 'Medel'].includes(node.priority))
    .map(({ node, list }) => ({
      nodeId: node.id, title: node.title, path: cmPath(node), priority: node.priority, answers: list.length,
      now: list.filter((x) => x.row.current >= CI_STRONG).map((x) => ciPerson(x.res, x.row)).sort(byName),
      after: list.filter((x) => ciAfter(x.row) >= CI_STRONG).map((x) => ciPerson(x.res, x.row)).sort(byName),
      leaving: list.filter((x) => x.row.current >= CI_STRONG && ciAfter(x.row) < CI_STRONG).map((x) => ciPerson(x.res, x.row)).sort(byName),
    }))
    .filter((v) => v.now.length <= 1 || v.after.length <= 1)
    .sort((a, b) => (a.priority === 'Hog' ? 0 : 1) - (b.priority === 'Hog' ? 0 : 1) || Math.min(a.now.length, a.after.length) - Math.min(b.now.length, b.after.length) || ciSv(a.title, b.title))

  const hmap = new Map()
  for (const p of d.plans)
    for (const row of p.rows.filter((r) => r.hindrance)) {
      if (!hmap.has(row.hindrance)) hmap.set(row.hindrance, [])
      const r = d.resources.get(p.resourceId)
      hmap.get(row.hindrance).push({ resourceId: r.id, name: r.name, slug: r.slug, title: row.title, text: row.hindranceText ?? null })
    }
  const kinds = HINDRANCES.map((h) => h.value)
  const hindrances = [...hmap.entries()]
    .map(([kind, items]) => ({ kind, label: HINDRANCES.find((h) => h.value === kind)?.label ?? kind, count: items.length, items: items.sort(byName) }))
    .sort((a, b) => b.count - a.count || kinds.indexOf(a.kind) - kinds.indexOf(b.kind))

  return {
    period: ciPeriodDto(d), periods, status, followUps, overdue: followUps.filter((f) => f.overdue).length, candidates, otherRoles,
    vulnerabilities, hindrances, threshold, windowDays,
  }
})
on('GET', '/api/competency/levels', (q) => {
  if (!me()) fail('Du behöver logga in.', 401)
  const names = cpIsCoordinator()
  if (!names && !isPlanner()) fail('Du saknar behörighet för detta.', 403)
  const d = ciLoad(q)
  const nodes = []
  for (const root of cpRoots())
    for (const node of cpKeys(root.id)) {
      const list = d.rows.filter((x) => x.row.nodeId === node.id && x.row.current != null)
      const visible = names || list.length >= CI_MIN
      nodes.push({
        nodeId: node.id, title: node.title, treeId: root.id, competencyType: node.competencyType ?? null, priority: node.priority ?? null,
        expectedLevel: ciExpected(node.priority), answers: list.length,
        counts: visible ? [0, 1, 2, 3, 4, 5].map((l) => list.filter((x) => x.row.current === l).length) : null,
        raise: visible ? list.filter((x) => ciRaises(x.row)).length : null,
        people: names ? list.map((x) => ciPerson(x.res, x.row)).sort((a, b) => b.current - a.current || ciSv(a.name, b.name)) : null,
      })
    }
  return { period: d.period ? { id: d.period.id, name: d.period.name, isOpen: cpIsOpen(d.period) } : null, minAnswers: CI_MIN, names, nodes }
})
on('GET', '/api/competency/matrix', (q) => {
  coordinator()
  const d = ciLoad(q)
  const used = new Set(d.plans.flatMap((p) => [p.treeId, p.otherRoleTreeId]).filter(Boolean))
  const types = cmTypes()
  const typeIx = (t) => (types.indexOf(t ?? '') >= 0 ? types.indexOf(t ?? '') : 1e4)
  const columns = cpRoots()
    .filter((r) => used.has(r.id) || !used.size)
    .flatMap((root) =>
      cpKeys(root.id)
        .map((n, i) => ({ root, n, i }))
        .sort((a, b) => typeIx(a.n.competencyType) - typeIx(b.n.competencyType) || a.i - b.i),
    )
    .map(({ root, n }) => {
      const list = d.rows.filter((x) => x.row.nodeId === n.id && x.row.current != null)
      return {
        nodeId: n.id, title: n.title, treeId: root.id, tree: root.title, competencyType: n.competencyType ?? null, priority: n.priority ?? null,
        expectedLevel: ciExpected(n.priority), atLeast4: list.filter((x) => x.row.current >= CI_STRONG).length, answers: list.length,
      }
    })
  const by = new Map(d.plans.map((p) => [p.resourceId, p]))
  const rows = ciPeople(d)
    .map((r) => {
      const plan = by.get(r.id)
      const cells = {}
      for (const x of plan?.rows ?? [])
        if (x.kind !== 'Egen' && x.nodeId && (x.current != null || x.target != null) && !(x.nodeId in cells)) cells[x.nodeId] = { current: x.current, target: x.target }
      const team = db.teams.find((t) => t.id === r.teamId)
      return { resourceId: r.id, name: r.name, slug: r.slug, teamId: r.teamId ?? null, teamName: team?.name ?? null, status: ciStatus(plan), cells }
    })
    .sort((a, b) => ciSv(a.teamName ?? '￿', b.teamName ?? '￿') || ciSv(a.name, b.name))
  return { period: ciPeriodDto(d), periods: d.periods.map((p) => cpPeriodDto(p)), columns, rows }
})

// Mina anteckningar: bara den egna resursen, och inget i ändringsloggen.
function cpNoteOwner() {
  if (!me()) fail('Du behöver logga in.', 401)
  return cpOwnResource() ?? fail('Hittades inte.', 404)
}
function cpNoteDto(n) {
  const row = db.cpPlans.flatMap((p) => p.rows).find((x) => x.id === n.rowId)
  return { ...n, rowTitle: row?.title ?? null }
}
function cpCheckNote(b, rid) {
  const text = clean(b.text) ?? fail('Skriv något i anteckningen.')
  if (b.rowId && !db.cpPlans.some((p) => p.resourceId === rid && p.rows.some((x) => x.id === b.rowId))) fail('Förflyttningen finns inte i din plan.')
  return text
}
on('GET', '/api/me/notes', () => {
  const rid = cpNoteOwner()
  return db.cpNotes.filter((n) => n.resourceId === rid).sort((a, b) => b.createdAt.localeCompare(a.createdAt)).map(cpNoteDto)
})
on('POST', '/api/me/notes', (_, b) => {
  const rid = cpNoteOwner()
  const n = { id: nextId('cpNotes'), resourceId: rid, rowId: b.rowId ?? null, text: cpCheckNote(b, rid), createdAt: nowIso(), updatedAt: nowIso() }
  db.cpNotes.push(n)
  return cpNoteDto(n)
})
on('PUT', '/api/me/notes/:id', (_, b, id) => {
  const rid = cpNoteOwner()
  const n = db.cpNotes.find((x) => x.id === id && x.resourceId === rid) ?? fail('Hittades inte.', 404)
  Object.assign(n, { text: cpCheckNote(b, rid), rowId: b.rowId ?? null, updatedAt: nowIso() })
  return cpNoteDto(n)
})
on('DELETE', '/api/me/notes/:id', (_, __, id) => {
  const rid = cpNoteOwner()
  if (!db.cpNotes.some((x) => x.id === id && x.resourceId === rid)) fail('Hittades inte.', 404)
  db.cpNotes = db.cpNotes.filter((x) => x.id !== id)
})

// Demons planperiod och Kalle Ankas plan (samma som Seed.cs). Körs också för demodata från före v1.20.
// Funktionen anropas innan resten av modulen har lästs in, så den använder bara sina parametrar.
function seedCompetencyPlans(d) {
  d.cpPeriods = []
  d.cpPlans = []
  d.cpNotes = []
  const id = (c) => (d.seq[c] = (d.seq[c] ?? 0) + 1)
  const day = (offset) => {
    const t = new Date()
    t.setDate(t.getDate() + offset)
    return t.toISOString().slice(0, 10)
  }
  const year = new Date().getFullYear()
  const follow = new Date()
  follow.setMonth(follow.getMonth() + 5)
  const period = {
    id: id('cpPeriods'),
    name: `Kompetensplan ${year}`,
    opensOn: day(-7),
    dueOn: day(30),
    closedAt: null,
    recommendedMoves: 3,
    defaultFollowUpOn: follow.toISOString().slice(0, 10),
    resourceTypes: ['Intern'],
    teamIds: [],
    instructionsHtml:
      '<p>Fyll i var du står i dag (Nu) och vart du vill (Mål) för nyckelkompetenserna. Förflyttningarna ska vara <b>få, balanserade och möjliga att nå</b>, och skriv hur du har tänkt nå dit. Lämna in planen före sista dag, så bokar vi en kort avstämning.</p>',
    createdAt: new Date().toISOString(),
  }
  d.cpPeriods.push(period)
  const kalle = d.resources.find((r) => r.name === 'Kalle Anka')
  const root = (d.cmNodes ?? []).find((n) => n.parentId == null)
  if (!kalle || !root) return
  const keys = []
  const walk = (pid) =>
    d.cmNodes
      .filter((n) => n.parentId === pid)
      .sort((a, b) => a.sortOrder - b.sortOrder)
      .forEach((n) => (n.isKeyCompetency && keys.push(n), walk(n.id)))
  walk(root.id)
  const values = {
    'Grunder i C#': [4, 4, null],
    'Frontend/klient': [2, 3, 'Kursen i Vue i vår och ett eget litet projekt i UppdragY.'],
    'Backend/server': [3, 4, 'Para med Anna på API:erna i UppdragX.'],
    Test: [2, 2, null],
  }
  const types = ['Kärnkompetens', 'Breddkompetens']
  const rows = keys
    .map((n) => {
      const [current, target, howText] = values[n.title] ?? [null, null, null]
      const move = current != null && target != null && current !== target
      return { id: id('cpRows'), kind: 'Trad', nodeId: n.id, title: n.title, group: n.competencyType || 'Nyckelkompetenser', current, target, previousCurrent: null, previousTarget: null, howText, hindrance: null, hindranceText: null, followUpOn: move ? period.defaultFollowUpOn : null, moveStatus: move ? 'Planerad' : null, followUps: [], sortOrder: 0 }
    })
    .sort((a, b) => types.indexOf(a.group) - types.indexOf(b.group))
  rows.forEach((r, i) => (r.sortOrder = i))
  const ramverk = d.cmNodes.find((n) => n.title === 'Ramverk')
  d.cpPlans.push({
    id: id('cpPlans'),
    resourceId: kalle.id,
    periodId: period.id,
    treeId: root.id,
    otherRoleTreeId: null,
    status: 'Utkast',
    submittedAt: null,
    reviewedAt: null,
    reviewedBy: null,
    reviewNotesHtml: null,
    goalNow: 'Bli trygg i frontend så att jag kan ta fler uppgifter i UppdragY.',
    goalTomorrow: 'Kunna ta helheten i ett uppdrag, både frontend och backend.',
    goalFuture: null,
    targetRole: null,
    teachWillingness: 'KanTankaMig',
    teachComment: 'Gärna en kort genomgång av async/await.',
    wishComments: {},
    wishes: [
      { id: id('cpWishes'), kind: 'Mer', nodeId: null, skillId: null, applicationId: null, text: 'Vue', stillRelevant: null },
      { id: id('cpWishes'), kind: 'Mer', nodeId: ramverk?.id ?? null, skillId: null, applicationId: null, text: 'Ramverk', stillRelevant: null },
      { id: id('cpWishes'), kind: 'VillInte', nodeId: null, skillId: null, applicationId: null, text: 'CMS', stillRelevant: null },
      { id: id('cpWishes'), kind: 'HallaKurs', nodeId: null, skillId: null, applicationId: null, text: 'Async/await', stillRelevant: null },
    ],
    rows,
    createdAt: new Date().toISOString(),
    updatedAt: new Date().toISOString(),
    updatedBy: 'Kalle Anka',
  })
  seedInsights(d)
}

// v1.21: prioriteter på nyckelkompetenserna, Annas och Lisas planer och Lisas kursintresse (samma som Seed.cs), så att
// översikten har något att visa. Körs också för demodata från före v1.21, och använder bara sina parametrar.
function seedInsights(d) {
  d.cmInterests = []
  d.seq.cmInterests = 0
  const node = (t) => (d.cmNodes ?? []).find((n) => n.title === t)
  for (const [t, p] of [['Grunder i C#', 'Hog'], ['Frontend/klient', 'Medel'], ['Backend/server', 'Hog'], ['Test', 'Medel'], ['Stödtjänster', 'Lag']])
    if (node(t)) node(t).priority = p
  const period = (d.cpPeriods ?? []).find((p) => !p.closedAt)
  const root = (d.cmNodes ?? []).find((n) => n.parentId == null)
  if (!period || !root) return
  const id = (c) => (d.seq[c] = (d.seq[c] ?? 0) + 1)
  const day = (offset) => {
    const t = new Date()
    t.setDate(t.getDate() + offset)
    return t.toISOString().slice(0, 10)
  }
  const ago = (days) => new Date(Date.now() - days * 864e5).toISOString()
  const keys = []
  const walk = (pid) =>
    d.cmNodes
      .filter((n) => n.parentId === pid)
      .sort((a, b) => a.sortOrder - b.sortOrder)
      .forEach((n) => (n.isKeyCompetency && keys.push(n), walk(n.id)))
  walk(root.id)
  const types = d.cmSettings?.types ?? ['Kärnkompetens', 'Breddkompetens']
  const make = (name, values, extra) => {
    const r = d.resources.find((x) => x.name === name)
    if (!r || d.cpPlans.some((p) => p.resourceId === r.id && p.periodId === period.id)) return null
    const rows = keys
      .map((n) => {
        const [current, target, howText, followUp] = values[n.title] ?? [null, null, null, null]
        const move = current != null && target != null && current !== target
        return { id: id('cpRows'), kind: 'Trad', nodeId: n.id, title: n.title, group: n.competencyType || 'Nyckelkompetenser', current, target, previousCurrent: null, previousTarget: null, howText, hindrance: null, hindranceText: null, followUpOn: move ? (followUp ?? period.defaultFollowUpOn) : null, moveStatus: move ? 'Planerad' : null, followUps: [], sortOrder: 0 }
      })
      .sort((a, b) => types.indexOf(a.group) - types.indexOf(b.group))
    rows.forEach((x, i) => (x.sortOrder = i))
    const plan = {
      id: id('cpPlans'), resourceId: r.id, periodId: period.id, treeId: root.id, otherRoleTreeId: null, status: 'Utkast', submittedAt: null,
      reviewedAt: null, reviewedBy: null, reviewNotesHtml: null, goalNow: null, goalTomorrow: null, goalFuture: null, targetRole: null,
      teachWillingness: null, teachComment: null, wishComments: {}, wishes: [], rows, createdAt: ago(7), updatedAt: ago(7), updatedBy: name,
    }
    extra(plan, (t) => rows.find((x) => x.title === t))
    d.cpPlans.push(plan)
    return r
  }
  make(
    'Anna Svensson',
    {
      'Grunder i C#': [5, 5],
      'Frontend/klient': [2, 3, 'Gå Vue-kursen och ta frontenduppgifterna i UppdragX.', day(7)],
      'Backend/server': [5, 3, 'Lämna över API-ansvaret till Kalle under våren.'],
      Test: [3, 3],
      Stödtjänster: [3, 4, 'Sätta upp pipelines för Projekt Nova.'],
    },
    (p) =>
      Object.assign(p, {
        goalNow: 'Mer tid för arkitektur och mindre egen kodning.',
        teachWillingness: 'Garna',
        wishes: [
          { id: id('cpWishes'), kind: 'HallaKurs', nodeId: node('Backend/server')?.id ?? null, skillId: null, applicationId: null, text: 'Backend/server', stillRelevant: null },
          // v1.22: Anna vill göra mindre .NET, som syns när ett uppdrag med .NET bemannas.
          { id: id('cpWishes'), kind: 'Mindre', nodeId: null, skillId: null, applicationId: null, text: '.NET', stillRelevant: null },
        ],
        status: 'Inlamnad',
        submittedAt: ago(2),
        updatedAt: ago(2),
      }),
  )
  const lisa = make(
    'Lisa Berg',
    {
      'Grunder i C#': [2, 2],
      'Frontend/klient': [4, 5, 'Leda arbetet med tillgänglighet i webben.'],
      'Backend/server': [1, 2, 'Para med Johan en dag i veckan.'],
      Test: [2, 3, 'End-to-end-tester i Playwright för våra webbar.', day(-10)],
      Stödtjänster: [1, 1],
    },
    (p, row) => {
      Object.assign(row('Test') ?? {}, { hindrance: 'Tiden', hindranceText: 'Mycket i UppdragY just nu.' })
      Object.assign(p, {
        status: 'Avstamd', submittedAt: ago(5), reviewedAt: ago(1), updatedAt: ago(1), reviewedBy: 'Pia Planerare',
        reviewNotesHtml: '<p>Bra plan. Vi tittar på testkursen igen i vår.</p>',
        // v1.22: önskemål som syns på teamsidan och när ett uppdrag bemannas.
        wishes: [
          { id: id('cpWishes'), kind: 'Mer', nodeId: null, skillId: null, applicationId: null, text: 'Vue', stillRelevant: null },
          { id: id('cpWishes'), kind: 'ByggaUpp', nodeId: null, skillId: null, applicationId: null, text: 'Playwright', stillRelevant: null },
        ],
      })
    },
  )
  const course = (d.cmCourses ?? []).find((c) => c.title === 'Async/await i praktiken')
  if (lisa && course) d.cmInterests.push({ id: id('cmInterests'), courseId: course.id, resourceId: lisa.id, createdAt: new Date().toISOString() })
}

export async function mockRequest(method, url, body) {
  await new Promise((r) => setTimeout(r, 60))
  const u = new URL(url, 'http://demo.local')
  for (const route of routes) {
    if (route.method !== method) continue
    const m = u.pathname.match(route.re)
    if (!m) continue
    const isRead = method === 'GET' && !u.pathname.startsWith('/api/auth') && !['/api/version', '/api/releases', '/api/health'].includes(u.pathname)
    if (isRead && db.settings.requireLoginToView && !me()) fail('Du behöver logga in.', 401)
    const before = JSON.stringify(db)
    try {
      const args = m.slice(1).map((v) => (v === undefined ? undefined : /^\d+$/.test(v) ? Number(v) : decodeURIComponent(v)))
      const result = await route.fn(u.searchParams, body ?? {}, ...args)
      if (method !== 'GET') save()
      return result === undefined ? null : JSON.parse(JSON.stringify(result))
    } catch (e) {
      if (method !== 'GET') db = JSON.parse(before)
      throw e
    }
  }
  fail('Hittades inte.', 404)
}

// Kontaktregistret i demodatan (samma som Seed.cs, v1.14). Karin Holm är föräldraledig, så Maria Lund är hennes ersättare.
// Körs också för demodata från före v1.14, innan resten av modulen har lästs in.
// Kompetenskatalogen (v1.16) med kategorier och andra stavningar, som demodatan i Seed.cs. Personernas text kopplas till
// den som SkillCatalog.SyncAsync gör vid start: Johans "VueJS" och "Node.js" blir Vue och Node, och nya läggs till.
function seedSkills(d) {
  const list = [
    ['.NET', 'Ramverk'], ['C#', 'Språk'], ['Entity Framework', 'Ramverk', ['EF Core']], ['Vue', 'Ramverk', ['Vue.js']],
    ['SQL Server', 'Data', ['MSSQL']], ['Azure DevOps', 'Plattform och moln'], ['Azure', 'Plattform och moln'], ['Arkitektur', 'Metod'],
    ['Scrum', 'Metod'], ['Angular', 'Ramverk'], ['TypeScript', 'Språk'], ['Node', 'Plattform och moln', ['Node.js']], ['Java', 'Språk'],
    ['Spring Boot', 'Ramverk'], ['Kafka', 'Data'], ['Testautomation', 'Test'], ['Playwright', 'Test'], ['Tillgänglighet', 'Metod'],
    ['Integrationer', 'Plattform och moln'], ['Azure Service Bus', 'Plattform och moln'], ['UX', 'Metod'], ['Figma', 'Övrigt'], ['React', 'Ramverk'],
  ]
  d.skillCatalog = list.map(([name, category, aliases = []], i) => ({ id: i + 1, name, category, aliases }))
  d.skillDistinct = []
  d.seq.skills = d.skillCatalog.length
  const find = (n) => d.skillCatalog.find((s) => skillKey(s.name) === skillKey(n) || s.aliases.some((a) => skillKey(a) === skillKey(n)))
  for (const r of d.resources) {
    const out = []
    for (const raw of (r.skills ?? '').split('\n')) {
      const n = cleanSkillName(raw)
      if (!n) continue
      let sk = find(n)
      if (!sk) d.skillCatalog.push((sk = { id: ++d.seq.skills, name: n.slice(0, 40), category: null, aliases: [] }))
      if (!out.includes(sk.name)) out.push(sk.name)
    }
    r.skills = out.length ? out.join('\n') : null
  }
}

// Fokusområden (v1.17), som demodatan i Seed.cs: förslagen och vilka som valt vad. Kopplingarna ligger på resursen
// (r.focusLinks: { areaId, isResponsible, sortOrder }). Körs också för demodata från före v1.17.
function focusSuggestions() {
  return [
    ['Frontend', 'Webbgränssnitt, komponenter och designsystem.'], ['Backend', 'API:er, tjänster och databaser.'],
    ['Integration', 'Kopplingar mellan system, meddelanden och API-hantering.'],
    ['Arkitektur', 'Helheten, riktlinjer och tekniska vägval.'], ['Säkerhet', 'Inloggning, behörigheter och säker kod.'],
    ['Test', 'Testautomation, testmiljöer och kvalitet.'], ['Data', 'Rapporter, dataflöden och databaser.'],
    ['DevOps och drift', 'Bygge, driftsättning och övervakning.'],
    ['UX och tillgänglighet', 'Användarupplevelse, design och tillgänglighet.'],
  ]
}
function seedFocus(d) {
  const created = new Date().toISOString()
  d.focusAreas = focusSuggestions().map(([name, description], i) => ({
    id: i + 1, name, slug: slugify(name), description, sortOrder: i + 1, isActive: true, createdAt: created,
  }))
  d.seq.focusAreas = d.focusAreas.length
  const chosen = {
    'Kalle Anka': [['Backend'], ['DevOps och drift']],
    'Anna Svensson': [['Arkitektur', true], ['Backend']],
    'Erik Lindqvist': [['Frontend']],
    'Joe Doe': [['Backend'], ['Integration']],
    'Sara Nilsson': [['Test', true]],
    'Mohammed Ali': [['Integration', true], ['Backend']],
    'Lisa Berg': [['UX och tillgänglighet', true], ['Frontend']],
    'Johan Ek': [['Frontend', true]],
  }
  for (const r of d.resources)
    r.focusLinks = (chosen[r.name] ?? []).map(([name, responsible = false], i) => ({
      areaId: d.focusAreas.find((a) => a.name === name).id, isResponsible: responsible, sortOrder: i + 1,
    }))
}

function seedContacts(d) {
  const t = new Date().toISOString()
  const c = (id, name, role, organization, email, phone = null, substituteId = null) => ({ id, name, role, organization, email, phone, substituteId, createdAt: t })
  d.seq.contactPeople = 4
  return [
    c(1, 'Maria Lund', 'Förvaltningsledare', 'Verksamhetsstöd', 'maria.lund@exempel.se', '010-123 45 68'),
    c(2, 'Karin Holm', 'Objektägare', 'Verksamhetsstöd', 'karin.holm@exempel.se', '010-123 45 67', 1),
    c(3, 'Per Ström', 'Förvaltningsledare', 'Kundtjänst', 'per.strom@exempel.se'),
    c(4, 'Ola Dahl', 'Projektägare', 'Digitalisering', 'ola.dahl@exempel.se'),
  ]
}

// Förslag i demodatan (samma som Seed.cs).
function seedFeedback(d) {
  const day = (n) => new Date(Date.now() - n * 86400000).toISOString()
  const userId = (name) => d.users.find((u) => u.userName === name)?.id ?? null
  d.seq.feedback = 3
  return [
    {
      id: 1, kind: 'Funktion', title: 'Se min beläggning per vecka',
      description: 'Månaderna är bra för planeringen, men jag vill också se ungefär hur mycket jag är bokad vecka för vecka den närmaste månaden.',
      page: '/person/kalle-anka', appVersion: '1.10.0', userId: userId('kalle'), submittedBy: 'Kalle Anka', createdAt: day(1),
      status: 'Ny', reply: null, doneInVersion: null, updatedAt: null,
    },
    {
      id: 2, kind: 'Forbattring', title: 'Kopiera ett uppdrag',
      description: 'Vi skapar liknande uppdrag varje år. Det vore smidigt att kunna kopiera ett uppdrag med tidkoder och applikationer.',
      page: '/backlogg', appVersion: '1.10.0', userId: userId('planerare'), submittedBy: 'Pia Planerare', createdAt: day(3),
      status: 'Planerad', reply: 'Bra idé! Vi tittar på det till nästa version.', doneInVersion: null, updatedAt: day(2),
    },
    {
      id: 3, kind: 'Fel', title: 'Långa uppdragsnamn klipps på mobilen', description: null, page: '/uppdrag', appVersion: '1.9.0',
      userId: null, submittedBy: 'Besökare', createdAt: day(9), status: 'Klar', reply: 'Rättat. Tack för tipset!', doneInVersion: '1.10.0', updatedAt: day(6),
    },
  ]
}

// ---------- Demodata (samma som Seed.cs) ----------
function seed(year) {
  const d = {
    seq: {},
    session: null,
    settings: {
      organizationName: 'Systemutveckling',
      standardCapacity: 160,
      planningCeilingPercent: 90,
      monthFactors: [1, 1, 1, 1, 1, 0.9, 0.25, 0.9, 1, 1, 1, 0.85],
      thresholdLow: 80,
      thresholdHigh: 100,
      thresholdCritical: 110,
      requireLoginToView: false,
      changeLogRetentionMonths: 24,
      autoWorkdays: false,
    },
    teams: [],
    resources: [],
    overrides: [],
    objects: [],
    assignments: [],
    allocations: [],
    months: [],
    changes: [],
    users: [],
    aliases: [],
    photos: {},
  }
  const id = (c) => (d.seq[c] = (d.seq[c] ?? 0) + 1)
  const t = nowIso()
  d.users.push(
    { id: id('users'), userName: 'admin', displayName: 'Administratör', role: 'Admin', isActive: true, mustChangePassword: false, password: 'admin', createdAt: t, lastLoginAt: null },
    { id: id('users'), userName: 'planerare', displayName: 'Pia Planerare', role: 'Planerare', extraRoles: ['Utbildningssamordnare'], isActive: true, mustChangePassword: false, password: 'planerare', createdAt: t, lastLoginAt: null },
  )
  const team = (name, lead, color, description, slug, about, orderInfo = null, links = []) => {
    const x = { id: id('teams'), name, lead, color, description, sortOrder: d.teams.length + 1, isActive: true, slug, about, orderInfo, links, hiddenSections: null }
    d.teams.push(x)
    return x
  }
  const t1 = team(
    'Team 1',
    'Anna Svensson',
    '#4f6bed',
    'Plattform och kärnsystem',
    'plattform',
    'Vi förvaltar och vidareutvecklar kärnsystemen: ärendehantering, inloggning, rapporter och dokumentarkiv. ' +
      'Vi ansvarar också för den gemensamma plattformen som de andra teamen bygger på.\n' +
      'Vi arbetar i tvåveckorssprintar med demo varannan fredag. Alla är välkomna.',
    'Beskriv behovet i formuläret under Länkar.\nVi återkommer med en första bedömning inom en vecka.\nPrioritering sker med objektägaren på månadsavstämningen.',
    [
      { label: 'Teamets board', url: 'https://dev.azure.com/exempel/plattform' },
      { label: 'Teams-kanal', url: 'https://teams.microsoft.com/l/channel/exempel-plattform' },
      { label: 'Wiki och rutiner', url: 'https://wiki.exempel.se/plattform' },
    ],
  )
  const t2 = team('Team 2', 'Sara Nilsson', '#0f9d8a', 'Integration och e-tjänster', 'integration', 'Vi bygger och förvaltar integrationer och e-tjänster. Fråga oss om API:er, meddelandeflöden och e-legitimation.')
  const t3 = team('Team 3', 'Lisa Berg', '#c2410c', 'Webb och UX', 'webb', 'Vi gör kundportalen och hjälper andra team med UX och tillgänglighet.')
  const obj = (name, type, owner, color, budget = null) => {
    const x = { id: id('objects'), name, type, owner, color, budgetHoursPerYear: budget, description: null, isActive: true, timeCode: null, responsibleTeamId: null, responsibleResourceId: null }
    d.objects.push(x)
    return x
  }
  const areaA = obj('Område A', 'Forvaltning', 'Karin Holm', '#4f6bed')
  const areaB = obj('Område B', 'Forvaltning', 'Per Ström', '#0f9d8a')
  const areaC = obj('Område C', 'Forvaltning', 'Karin Holm', '#7c3aed')
  const nova = obj('Projekt Nova', 'Projekt', 'Ola Dahl', '#c2410c', 4000)
  // Grund-tidkod (v1.12): uppdrag i projektet utan egen tidkod rapporterar här.
  nova.timeCode = { projKod: '90210', vhtKod: '4100', specKod: '', description: 'Projekt Nova. Uppdrag i projektet utan egen tidkod rapporterar här.', text: '90210 4100' }
  const res = (name, tm, role, type = 'Intern', employment = 100, skills = null) => {
    const x = {
      id: id('resources'),
      name,
      teamId: tm.id,
      role,
      type,
      capacityPerMonth: null,
      employmentPercent: employment,
      startDate: null,
      endDate: null,
      isActive: true,
      notes: null,
      sortOrder: d.resources.length + 1,
      slug: slugify(name),
      skills,
      status: null,
      statusUntil: null,
      aboutHtml: null,
      coverColor: null,
      coverPattern: null,
      hiddenSections: null,
      employmentPeriods: [],
    }
    d.resources.push(x)
    return x
  }
  const kalle = res('Kalle Anka', t1, 'Systemutvecklare', 'Intern', 100, '.NET\nC#\nEntity Framework\nVue\nSQL Server\nAzure DevOps')
  const anna = res('Anna Svensson', t1, 'Lösningsarkitekt', 'Intern', 100, 'Arkitektur\n.NET\nAzure\nScrum')
  const erik = res('Erik Lindqvist', t1, 'Systemutvecklare', 'Konsult', 100, 'Angular\nTypeScript\nNode')
  const joe = res('Joe Doe', t2, 'Systemutvecklare', 'Intern', 100, 'Java\nSpring Boot\nKafka')
  const sara = res('Sara Nilsson', t2, 'Testledare', 'Intern', 100, 'Testautomation\nPlaywright\nTillgänglighet')
  const mohammed = res('Mohammed Ali', t2, 'Systemutvecklare', 'Intern', 100, '.NET\nIntegrationer\nAzure Service Bus')
  const lisa = res('Lisa Berg', t3, 'UX-designer', 'Intern', 100, 'UX\nFigma\nTillgänglighet\nVue\nReact 18')
  const johan = res('Johan Ek', t3, 'Systemutvecklare', 'Intern', 80, 'VueJS\nReact\nNode.js')
  // Ansvarigt team eller ansvarig resurs (v1.36). Område C får ingen.
  areaA.responsibleTeamId = t1.id
  areaB.responsibleTeamId = t2.id
  nova.responsibleResourceId = anna.id
  // Sysselsättning i perioder (v1.15): föräldraledig på deltid, och tillbaka till heltid från nästa år.
  d.seq.employmentPeriods = 2
  mohammed.employmentPeriods = [{ id: 1, startDate: `${year}-03-15`, endDate: `${year}-08-31`, percent: 75, note: 'Föräldraledig 25 %' }]
  johan.employmentPeriods = [{ id: 2, startDate: `${year + 1}-01-01`, endDate: null, percent: 100, note: null }]
  // Personsidor (exempel)
  kalle.status = 'Release av UppdragY i januari.'
  kalle.aboutHtml =
    '<p>Hej! Jag är systemutvecklare i Team 1 och jobbar mest med <b>UppdragX</b> och <b>UppdragY</b>.</p>' +
    '<h3>Fråga mig gärna om</h3><ul><li>Backend i .NET och Entity Framework</li>' +
    '<li>Hur vi bygger och driftsätter i Azure DevOps</li></ul>' +
    '<blockquote>Bästa sättet att nå mig är i Teams.</blockquote>'
  lisa.coverColor = '#be185d'
  lisa.coverPattern = 'dots'
  kalle.links = [
    { label: 'Boka tid med mig', url: 'https://outlook.office.com/bookwithme' },
    { label: 'Mina anteckningar i wikin', url: 'https://wiki.example.se/kalle' },
  ]
  // Teammedlem som får redigera sin egen sida.
  d.users.push({ id: id('users'), userName: 'kalle', displayName: 'Kalle Anka', role: 'Teammedlem', isActive: true, mustChangePassword: false, password: 'kalle', createdAt: t, lastLoginAt: null, resourceId: kalle.id })
  // Teamledaren anna (v1.40): ser sitt team på Översikt och kan anpassa startsidan.
  const annaRes = d.resources.find((r) => r.name === 'Anna Svensson')
  if (annaRes) {
    const u = { id: id('users'), userName: 'anna', displayName: 'Anna Svensson', role: 'Teammedlem', isActive: true, mustChangePassword: false, password: 'anna', createdAt: t, lastLoginAt: null, resourceId: annaRes.id }
    d.users.push(u)
    const lead = d.teams.find((x) => x.lead === 'Anna Svensson')
    if (lead) lead.leadUserId = u.id
  }
  const asg = (name, o, estimate, status, requester = null) => {
    const x = { id: id('assignments'), name, objectId: o.id, estimatedHours: estimate, status, priority: d.assignments.length + 1, startDate: null, endDate: null, requester, responsible: null, description: null, createdAt: t }
    d.assignments.push(x)
    return x
  }
  const x = asg('UppdragX', areaA, 1800, 'Pagaende', 'Karin Holm')
  const y = asg('UppdragY', areaA, 2400, 'Pagaende', 'Karin Holm')
  const z = asg('UppdragZ', areaB, 300, 'Pagaende', 'Per Ström')
  const portal = asg('Kundportal 2.0', nova, 4600, 'Pagaende', 'Ola Dahl')
  const integration = asg('Integrationsplattform', areaB, 1600, 'Planerad', 'Per Ström')
  asg('Ny inloggningstjänst (e-legitimation)', areaA, 400, 'Backlogg', 'Karin Holm')
  asg('Migrering till .NET 10', areaB, 600, 'Backlogg', 'Per Ström')
  asg('Tillgänglighetsanpassning webb', nova, 320, 'Backlogg', 'Ola Dahl')
  asg('Rapportmodul', areaC, 250, 'Backlogg', 'Karin Holm')
  asg('API för öppna data', areaC, 180, 'Backlogg')
  seedRegister(d)
  const alloc = (r, a, ...hours) => {
    const al = { id: id('allocations'), resourceId: r.id, assignmentId: a.id, note: null, createdAt: t }
    d.allocations.push(al)
    hours.forEach((h, i) => h && d.months.push({ allocationId: al.id, year, month: i + 1, hours: h, updatedAt: t, updatedBy: 'Demodata' }))
  }
  const _ = 0
  alloc(kalle, x, 100, 100, 100, 100, 100, 50, _, 75, 75, 75, 75, 75)
  alloc(kalle, y, 50, 50, 50, 50, 50, 20, _, 75, 75, 75, 75, 75)
  alloc(joe, z, 20, 20, 20, 20, 20, 20)
  alloc(joe, y, 90, 90, 90, 90, 90, 90, _, 90, 90, 90)
  alloc(anna, portal, 80, 80, 80, 80, 80, 70, 20, 70, 80, 80, 80, 70)
  alloc(anna, integration, 40, 40, 40, 40, 40, 30, _, 40, 40, 40, 40, 30)
  alloc(erik, portal, 140, 140, 140, 140, 140, 130, 40, 130, 140, 140, 140, 120)
  alloc(sara, x, 60, 60, 60, 60, 60, 50, _, 50, 60, 60, 60, 50)
  alloc(sara, portal, 60, 60, 60, 60, 60, 50, _, 50, 60, 30, 60, 50)
  alloc(mohammed, integration, _, _, 120, 120, 120, 110, 30, 110, 120, 120, 120, 100)
  alloc(lisa, portal, 100, 100, 100, 100, 100, 90, _, 90, 100, 100, 100, 90)
  alloc(johan, y, 60, 60, 60, 60, 60, 50, _, 50, 60, 60, 60, 50)
  alloc(johan, z, 40, 40, 40, 40, 40)
  d.overrides.push(
    { resourceId: kalle.id, year, month: 7, hours: 0, reason: 'Semester' },
    { resourceId: sara.id, year, month: 10, hours: 60, reason: 'Utbildning' },
    { resourceId: lisa.id, year, month: 7, hours: 0, reason: 'Semester' },
  )
  d.changes.push({ id: id('changes'), timestamp: t, user: 'System', entityType: 'System', entityId: null, action: 'Skapad', summary: `Demodata skapades för ${year} (3 team, 8 resurser, 10 uppdrag, 10 applikationer)`, resourceId: null, assignmentId: null })
  d.feedback = seedFeedback(d)
  d.contacts = seedContacts(d)
  seedSkills(d)
  seedFocus(d)
  seedCompetency(d)
  seedCompetencyPlans(d)
  seedNeeds(d)
  return d
}
// Kompetensbehov på några uppdrag (v1.37), som Seed.cs. Används också för demodata från före v1.37.
function seedNeeds(d) {
  d.needsSeeded = true
  const skill = (name) => {
    let s = d.skillCatalog.find((x) => skillKey(x.name) === skillKey(name) || x.aliases.some((a) => skillKey(a) === skillKey(name)))
    if (!s) d.skillCatalog.push((s = { id: (d.seq.skills = (d.seq.skills ?? 0) + 1), name, category: null, aliases: [] }))
    return s.id
  }
  for (const [name, needs] of [
    ['UppdragX', [['C#', true], ['Vue', false], ['SQL Server', false]]],
    ['Ny inloggningstjänst (e-legitimation)', [['.NET', true], ['OpenID Connect', true], ['Tillgänglighet', false]]],
    ['Tillgänglighetsanpassning webb', [['Tillgänglighet', true], ['Vue', false], ['React', false]]],
    ['Migrering till .NET 10', [['.NET', true], ['Azure DevOps', false]]],
  ]) {
    const a = d.assignments.find((x) => x.name === name)
    if (a && !a.needs) a.needs = needs.map(([n, required]) => ({ skillId: skill(n), required }))
  }
}

// Tidkoder och applikationsregistret i demodatan (samma som Seed.cs). Används också för demodata från före v1.8.
// Körs innan resten av modulen har lästs in, så bara funktioner och importer används här.
function seedRegister(d) {
  const id = (c) => (d.seq[c] = (d.seq[c] ?? 0) + 1)
  const t = new Date().toISOString()
  d.appFields = ['Ramverk', 'JS-ramverk (Frontend)', 'Node-version', 'Container'].map((name, i) => ({ id: id('appFields'), name, type: 'Lista', showInTable: true, sortOrder: i + 1, options: [] }))
  d.applications = []
  const asg = (name) => d.assignments.find((a) => a.name === name)
  const codes = (a, list) => {
    if (!a || a.timeCodes?.length) return
    const taken = (p, v, s) => d.assignments.some((x) => (x.timeCodes ?? []).some((c) => c.projKod === p && c.vhtKod === v && c.specKod === s))
    a.timeCodes = list
      .filter(([p, v, s]) => !taken(p, v, s))
      .map(([projKod, vhtKod, specKod, label = null], i) => ({ id: id('timeCodes'), projKod, vhtKod, specKod, label, isDefault: i === 0, sortOrder: i + 1 }))
  }
  codes(asg('UppdragX'), [['71420', '3120', '0418', 'Utveckling'], ['71420', '3120', '0419', 'Förvaltning']])
  // Beskrivning av en tidkod (v1.12), som i Data/Seed.cs.
  const forvaltning = asg('UppdragX')?.timeCodes?.find((c) => c.specKod === '0419')
  if (forvaltning) forvaltning.description = 'Fel och driftstöd i befintliga funktioner. Ny funktionalitet rapporteras på Utveckling.'
  codes(asg('UppdragY'), [['71420', '3120', '0420']])
  codes(asg('UppdragZ'), [['80115', '3300', '0614']])
  codes(asg('Kundportal 2.0'), [['90210', '4100', '0101', 'Projekt'], ['90210', '4100', '0102', 'Test']])
  codes(asg('Integrationsplattform'), [['80115', '3300', '0620']])
  codes(asg('Ny inloggningstjänst (e-legitimation)'), [['71420', '3120', '0430']])
  codes(asg('Rapportmodul'), [['71480', '3150', '0210']])
  d.assignments.forEach((a) => (a.timeCodes ??= []))

  const team = (slug, name) => (d.teams.find((x) => x.slug === slug) ?? d.teams.find((x) => x.name === name))?.id ?? null
  const obj = (name) => d.objects.find((o) => o.name === name)?.id ?? null
  // tech: ett värde per standardfält i ordning (Ramverk, JS-ramverk, Node-version, Container). Tomt = inget värde.
  const app = (name, [teamSlug, teamName], objectName, description, tech, it, business, asgNames = [], isActive = true) => {
    const a = {
      id: id('applications'), name, slug: slugify(name), teamId: team(teamSlug, teamName), objectId: obj(objectName),
      devOpsUrl: `https://dev.azure.com/exempel/${slugify(name)}`, description, isActive, createdAt: t, values: {}, contacts: [],
      assignmentIds: asgNames.map(asg).filter(Boolean).map((x) => x.id),
    }
    tech.forEach((v, i) => {
      if (!v) return
      const f = d.appFields[i]
      // Flera värden (v1.31) står ett per rad.
      for (const x of v.split('\n')) if (!f.options.some((o) => o.value === x)) f.options.push({ id: id('fieldOptions'), value: x, sortOrder: f.options.length + 1 })
      a.values[f.id] = v
    })
    for (const [kind, names] of [['It', it], ['Verksamhet', business]])
      names.forEach((n, i) => a.contacts.push({ id: id('contacts'), kind, name: n, role: null, email: null, sortOrder: i + 1 }))
    d.applications.push(a)
  }
  const t1 = ['plattform', 'Team 1']
  const t2 = ['integration', 'Team 2']
  const t3 = ['webb', 'Team 3']
  app('Ärendehantering', t1, 'Område A', 'Handläggning av ärenden från e-tjänster, e-post och telefon.', ['.NET 10', 'Vue 3', '22', 'Ja'], ['Kalle Anka', 'Anna Svensson'], ['Karin Holm'], ['UppdragX', 'UppdragY'])
  app('Rapporttjänst', t1, 'Område C', 'Rapporter och uttag för verksamheten.', ['.NET 8', 'Vue 3', '20', 'Ja'], ['Kalle Anka'], ['Karin Holm'], ['Rapportmodul'])
  app('Inloggningstjänst', t1, 'Område A', 'Inloggning med e-legitimation för interna och externa tjänster.', ['.NET 10', '', '', 'Ja'], ['Anna Svensson'], ['Karin Holm'], ['UppdragY', 'Ny inloggningstjänst (e-legitimation)'])
  app('Dokumentarkiv', t1, 'Område A', 'Arkiv för ärendedokument.', ['.NET Framework 4.8', 'AngularJS', '', 'Nej'], ['Erik Lindqvist'], ['Karin Holm'])
  app('Integrationsplattform', t2, 'Område B', 'Meddelanden och API:er mellan systemen.', ['.NET 8\n.NET 9\n.NET 10', '', '', 'Ja'], ['Mohammed Ali', 'Joe Doe'], ['Per Ström'], ['Integrationsplattform', 'UppdragZ'])
  app('E-tjänster', t2, 'Område B', 'Formulär och e-tjänster för invånare.', ['Java 21 (Spring Boot)', 'React 18', '20', 'Ja'], ['Joe Doe'], ['Per Ström'], ['UppdragZ'])
  app('Öppna data-API', t2, 'Område C', 'Öppna data för externa utvecklare.', ['.NET 10', '', '', 'Ja'], ['Mohammed Ali'], [])
  app('Mina sidor', t3, 'Projekt Nova', 'Kundportalen där invånare ser sina ärenden.', ['.NET 10', 'Vue 3', '22', 'Ja'], ['Johan Ek', 'Lisa Berg'], ['Ola Dahl'], ['Kundportal 2.0'])
  app('Intranät', t3, 'Område C', 'Intern webbplats med nyheter och rutiner.', ['', 'React 18', '20', 'Nej'], ['Johan Ek'], ['Karin Holm'])
  app('Bokning', t3, 'Projekt Nova', 'Bokning av tider och lokaler.', ['.NET 8', 'Vue 2', '18', 'Ja'], ['Lisa Berg'], ['Ola Dahl'], ['Kundportal 2.0'], false)
  // Applikationens egen projektkod (v1.12), som i Data/Seed.cs.
  Object.assign(d.applications.find((a) => a.name === 'Ärendehantering'), {
    projKod: '994144IT',
    projKodDescription: 'Förvaltningsprojektet för ärendehanteringen. Licenser och drift bokas här.',
  })
  d.applications.find((a) => a.name === 'Mina sidor').projKod = '90200'
  seedLifecycle(d)
  seedEol(d)
}

// Livscykel på de tekniska valen (v1.9), samma som backend (Data/Seed.cs). Körs när modulen laddas, därför en
// funktionsdeklaration.
// endoflife.date (v1.24): Node-version följer nodejs, och några värden är kopplade var för sig. Datumen är de som
// gällde vid senaste hämtningen för tolv dagar sedan.
function seedEol(d) {
  d.eolSeeded = true
  const synced = new Date(Date.now() - 12 * 86400000).toISOString()
  const node = d.appFields.find((f) => f.name === 'Node-version')
  if (node) {
    node.eolProduct = 'nodejs'
    node.options.forEach((o) => (o.eolSyncedAt = synced))
  }
  const link = (fieldName, value, product, release) => {
    const o = d.appFields.find((f) => f.name === fieldName)?.options.find((x) => x.value === value)
    if (o) Object.assign(o, { eolProduct: product, eolRelease: release, eolSyncedAt: synced })
  }
  link('Ramverk', '.NET 10', 'dotnet', '10.0')
  link('Ramverk', '.NET 8', 'dotnet', '8.0')
  link('Ramverk', '.NET 9', 'dotnet', '9.0')
  link('JS-ramverk (Frontend)', 'Vue 2', 'vue', '2')
  link('JS-ramverk (Frontend)', 'AngularJS', 'angularjs', '1')
}

function seedLifecycle(d) {
  const set = (fieldName, value, lifecycle, supportEndsOn = null) => {
    const f = d.appFields.find((x) => x.name === fieldName && x.type === 'Lista')
    if (!f) return null
    let o = f.options.find((x) => x.value === value)
    if (!o) f.options.push((o = { id: (d.seq.fieldOptions = (d.seq.fieldOptions ?? 0) + 1), value, sortOrder: f.options.length + 1 }))
    Object.assign(o, { lifecycle, supportEndsOn })
    return o
  }
  for (const f of d.appFields) for (const o of f.options) o.lifecycle ??= 'Aktuell'
  set('Ramverk', '.NET 10', 'Aktuell', '2028-11-14')
  const net8 = set('Ramverk', '.NET 8', 'Aktuell', '2026-11-10')
  set('Ramverk', '.NET 9', 'Aktuell', '2026-11-10')
  set('Ramverk', '.NET Framework 4.8', 'Utgaende')
  set('JS-ramverk (Frontend)', 'AngularJS', 'EjSupporterad', '2021-12-31')
  set('JS-ramverk (Frontend)', 'Vue 2', 'EjSupporterad', '2023-12-31')
  set('Node-version', '18', 'Aktuell', '2025-04-30')
  set('Node-version', '20', 'Aktuell', '2026-04-30')
  set('Node-version', '22', 'Aktuell', '2027-04-30')
  set('Node-version', '24', 'Aktuell', '2028-04-30')
  // Migreringen i backloggen gäller .NET 8 men är inte kopplad till någon applikation än.
  const migration = d.assignments.find((a) => a.name === 'Migrering till .NET 10')
  if (migration && net8 && !migration.upgradeOptionId) migration.upgradeOptionId = net8.id
}
