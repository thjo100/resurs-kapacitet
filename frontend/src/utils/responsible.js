// Ansvarigt team eller ansvarig resurs för ett objekt (v1.36). Objektet har det ena eller det andra, aldrig båda.
// I listan väljs det som en nyckel: "team:3" eller "resource:5". null betyder ingen ansvarig.

export function responsibleKey(o) {
  if (o?.responsibleTeamId) return `team:${o.responsibleTeamId}`
  if (o?.responsibleResourceId) return `resource:${o.responsibleResourceId}`
  return null
}

export function responsibleBody(key) {
  const [kind, id] = String(key ?? '').split(':')
  return {
    responsibleTeamId: kind === 'team' ? Number(id) : null,
    responsibleResourceId: kind === 'resource' ? Number(id) : null,
  }
}

const sv = (a, b) => a.name.localeCompare(b.name, 'sv')

// Valen i listan, grupperade på Team och Resurser. Inaktiva visas bara om de redan är valda.
export function responsibleOptions(teams = [], resources = [], current = null) {
  const keep = (kind) => (x) => x.isActive !== false || current === `${kind}:${x.id}`
  const opt = (kind) => (x) => ({ value: `${kind}:${x.id}`, label: x.isActive === false ? `${x.name} (inaktiv)` : x.name })
  return [
    { group: 'Team', options: teams.filter(keep('team')).sort(sv).map(opt('team')) },
    { group: 'Resurser', options: resources.filter(keep('resource')).sort(sv).map(opt('resource')) },
  ].filter((g) => g.options.length)
}

// Den ansvariga för objektet med namn och adress, eller null. teams och resources är Map med id som nyckel.
export function responsibleOf(o, teams, resources) {
  if (o?.responsibleTeamId) {
    const t = teams?.get(o.responsibleTeamId)
    return t ? { kind: 'team', id: t.id, name: t.name, to: t.slug ? `/team/${t.slug}` : null, color: t.color } : null
  }
  if (o?.responsibleResourceId) {
    const r = resources?.get(o.responsibleResourceId)
    return r ? { kind: 'resource', id: r.id, name: r.name, to: r.slug ? `/person/${r.slug}` : null } : null
  }
  return null
}

// "Ansvarigt team" eller "Ansvarig resurs".
export const responsibleLabel = (r) => (r?.kind === 'team' ? 'Ansvarigt team' : 'Ansvarig resurs')
