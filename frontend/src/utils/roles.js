// Grundroll och tilläggsroller (v1.18). Samma regler som backend/src/ResursKapacitet.Api/Services/Roles.cs.
// Grundrollen är en av Läsare, Teammedlem, Planerare och Admin. Tilläggsrollerna läggs ovanpå den.

export const ROLE_ORDER = ['Lasare', 'Teammedlem', 'Planerare', 'Admin']

/** Tilläggsrollerna som går att ge, med vad rollen får. */
export const EXTRA_ROLES = [
  {
    key: 'Utbildningssamordnare',
    label: 'Utbildningssamordnare',
    short: 'Samordnare',
    description: 'Ser och kommenterar allas kompetensplaner, håller planperioderna och ändrar kompetensmatrisen och kurserna.',
  },
  {
    key: 'Funktionschef',
    label: 'Funktionschef',
    short: 'Chef',
    description:
      'Chef för personerna där kontot är satt som chef: medarbetarsamtal, Mina medarbetare, info till dem överst på Översikt, frånvaro åt dem och egna godkännanderegler, ledningsgruppen och säkerhetslarm om dem. Skapar samtalsperioder.',
  },
]

/** Roller som kommer senare. Visas avstängda i formuläret och går inte att ge än. */
export const FUTURE_ROLES = []

const EXTRA_KEYS = EXTRA_ROLES.map((r) => r.key)

/** De kända tilläggsrollerna i ett konto, i fast ordning. */
export const extraRolesOf = (user) => EXTRA_KEYS.filter((k) => (user?.extraRoles ?? []).includes(k))

/** Har kontot rollen, som grundroll eller tilläggsroll? */
export const userHasRole = (user, role) => !!user && (user.role === role || extraRolesOf(user).includes(role))

/** Utbildningssamordnare eller admin: ser allas kompetensplaner och ändrar kompetensmatrisen. */
export const userIsCoordinator = (user) => userHasRole(user, 'Admin') || userHasRole(user, 'Utbildningssamordnare')

/** För filtret i Admin › Användare: tomt filter visar alla. */
export const matchesRole = (user, filter) => !filter || userHasRole(user, filter)

/** Grundrollen och tilläggsrollerna, t.ex. "Planerare + Utbildningssamordnare". */
export const roleLabel = (user, names) => [names[user.role] ?? user.role, ...extraRolesOf(user)].join(' + ')

/**
 * Kontrollerar tilläggsroller (för demoläget). Stavningen rättas.
 * Returnerar { roles } eller { error } om någon roll är okänd.
 */
export function validateExtraRoles(list) {
  const chosen = new Set()
  for (const raw of list ?? []) {
    const name = String(raw ?? '').trim()
    if (!name) continue
    const known = EXTRA_KEYS.find((k) => k.toLowerCase() === name.toLowerCase())
    if (!known) return { error: `Okänd tilläggsroll: ${name}. Det går att ge ${EXTRA_KEYS.join(', ')}.` }
    chosen.add(known)
  }
  return { roles: EXTRA_KEYS.filter((k) => chosen.has(k)) }
}

/** "fick tilläggsrollen X" och "har inte längre tilläggsrollen Y", för ändringsloggen. */
export const extraRoleChanges = (before, after) => [
  ...after.filter((r) => !before.includes(r)).map((r) => `fick tilläggsrollen ${r}`),
  ...before.filter((r) => !after.includes(r)).map((r) => `har inte längre tilläggsrollen ${r}`),
]
