// endoflife.date (v1.24). Samma tolkning som backend (Services/EndOfLife.cs och Services/OptionReview.cs), så att
// demoläget beter sig som servern. Texter och sammanfattningar för admin finns också här.

/** Kända produkter: namnet på endoflife.date, namnet vi visar, andra stavningar och versionen när den saknas. */
export const KNOWN = [
  { slug: 'dotnet', display: '.NET', aliases: ['.NET', '.NET Core', 'dotnet', 'dotnet core', 'net core', 'netcore', 'ASP.NET Core'] },
  { slug: 'dotnetfx', display: '.NET Framework', aliases: ['.NET Framework', 'net framework', 'netfx', 'dotnetfx', 'dotnet framework'] },
  { slug: 'nodejs', display: 'Node', aliases: ['Node', 'Node.js', 'nodejs', 'node js'] },
  { slug: 'vue', display: 'Vue', aliases: ['Vue', 'Vue.js', 'vuejs'] },
  { slug: 'angularjs', display: 'AngularJS', aliases: ['AngularJS', 'Angular.js', 'Angular JS'], defaultRelease: '1' },
  { slug: 'angular', display: 'Angular', aliases: ['Angular'] },
  { slug: 'react', display: 'React', aliases: ['React', 'React.js', 'reactjs'] },
  { slug: 'spring-boot', display: 'Spring Boot', aliases: ['Spring Boot', 'springboot', 'spring-boot'] },
  { slug: 'eclipse-temurin', display: 'Java', aliases: ['Java', 'OpenJDK', 'Temurin', 'Eclipse Temurin', 'JDK'] },
  { slug: 'mssqlserver', display: 'SQL Server', aliases: ['SQL Server', 'MSSQL', 'MS SQL', 'Microsoft SQL Server'] },
  { slug: 'postgresql', display: 'PostgreSQL', aliases: ['PostgreSQL', 'Postgres'] },
  { slug: 'mysql', display: 'MySQL', aliases: ['MySQL'] },
  { slug: 'python', display: 'Python', aliases: ['Python'] },
  { slug: 'php', display: 'PHP', aliases: ['PHP'] },
  { slug: 'django', display: 'Django', aliases: ['Django'] },
  { slug: 'laravel', display: 'Laravel', aliases: ['Laravel'] },
  { slug: 'kubernetes', display: 'Kubernetes', aliases: ['Kubernetes', 'k8s'] },
  { slug: 'redis', display: 'Redis', aliases: ['Redis'] },
  { slug: 'nginx', display: 'nginx', aliases: ['nginx'] },
  { slug: 'jquery', display: 'jQuery', aliases: ['jQuery'] },
  { slug: 'nextjs', display: 'Next.js', aliases: ['Next.js', 'nextjs'] },
  { slug: 'nuxt', display: 'Nuxt', aliases: ['Nuxt', 'Nuxt.js', 'nuxtjs'] },
  { slug: 'ruby', display: 'Ruby', aliases: ['Ruby'] },
  { slug: 'go', display: 'Go', aliases: ['Go', 'Golang'] },
]

/** Gemener utan mellanslag, bindestreck och understreck: "Vue 3" och "vue3" blir lika. */
export const squash = (value) => String(value ?? '').trim().toLowerCase().replace(/[\s_-]/g, '')

const ALIASES = KNOWN.flatMap((p) => p.aliases.map((a) => [squash(a), p])).sort((a, b) => b[0].length - a[0].length)
export const knownBySlug = (slug) => KNOWN.find((p) => p.slug === slug) ?? null
export const isValidProduct = (p) => typeof p === 'string' && /^[a-z0-9][a-z0-9._-]{0,79}$/.test(p)

function findAlias(squashed) {
  for (const [alias, product] of ALIASES) {
    if (!squashed.startsWith(alias)) continue
    const rest = squashed.slice(alias.length)
    // "Java" ska inte träffa "JavaScript": efter namnet kommer en version eller inget.
    if (!rest || /[0-9]/.test(rest[0]) || rest[0] === 'v' || rest[0] === '.') return { product, rest: rest.replace(/^\.+/, '') }
  }
  return { product: null, rest: squashed }
}

/** Tolkar ett värde: { product, version, extra, second }. Har fältet en produkt är värdet en version. */
export function parseValue(value, fieldProduct = null) {
  let main = String(value ?? '').trim()
  let second = null
  const paren = /^(.*?)\s*\((.*)\)\s*$/.exec(main)
  if (paren) {
    main = paren[1]
    second = findAlias(squash(paren[2])).product
  }
  const squashed = squash(main)
  let product
  let rest
  if (fieldProduct) {
    const known = knownBySlug(fieldProduct)
    const found = findAlias(squashed)
    product = known ?? { slug: fieldProduct, display: fieldProduct, aliases: [] }
    rest = found.product && (!known || found.product.slug === known.slug) ? found.rest : squashed
  } else ({ product, rest } = findAlias(squashed))
  if (!product) return { product: null, version: null, extra: squashed, second }
  if (!rest) return { product, version: product.defaultRelease ?? null, extra: '', second }
  const m = /^v?(\d+(?:\.\d+)*)(?:\.x)?(.*)$/i.exec(rest)
  if (!m) return { product, version: null, extra: rest, second }
  return { product, version: m[1], extra: m[2], second }
}

/** Värdet vi föreslår: ".NET 8", ".NET Core 3.1", "Vue 3". Har fältet en produkt är det bara versionen. */
export function canonicalValue(p, fieldHasProduct) {
  if (!p.product || !p.version) return p.product?.defaultRelease && !fieldHasProduct ? p.product.display : null
  if (fieldHasProduct) return p.version
  if (p.product.defaultRelease && p.version === p.product.defaultRelease) return p.product.display
  if (p.product.slug === 'dotnet') {
    const major = Number(p.version.split('.')[0]) || 0
    if (major > 0 && major < 5) return `.NET Core ${p.version}`
    return `.NET ${p.version.endsWith('.0') ? p.version.slice(0, -2) : p.version}`
  }
  return `${p.product.display} ${p.version}`
}

/** Versionen på endoflife.date när vi inte har listan: .NET 8 är "8.0", annars som den står. */
export const defaultRelease = (product, version) => (product === 'dotnet' && !version.includes('.') ? `${version}.0` : version)

/** Versionen i listan som motsvarar värdets version: "8" hittar "8.0", "22.0" hittar "22". */
export function matchRelease(releases, version) {
  return (
    releases.find((r) => r.name === version) ??
    releases.find((r) => r.name === `${version}.0`) ??
    releases.find((r) => `${r.name}.0` === version) ??
    releases.find((r) => r.name.toLowerCase() === String(version).toLowerCase()) ??
    null
  )
}

/** Kopplingen för ett värde: { product, release }, eller null. Värdets egen koppling går före fältets produkt. */
export function linkOf(option, field) {
  if (option.eolProduct) return { product: option.eolProduct, release: option.eolRelease ?? parseValue(option.value, option.eolProduct).version ?? option.value }
  if (field.eolProduct) {
    const p = parseValue(option.value, field.eolProduct)
    if (p.version && p.extra === '') return { product: field.eolProduct, release: defaultRelease(field.eolProduct, p.version) }
  }
  return null
}
export const refOf = (option, field) => {
  const l = linkOf(option, field)
  return l ? `${l.product} ${l.release}` : null
}

export const KIND_NAMES = {
  dubblett: 'dubblett',
  namnet: 'namnet',
  version: 'version saknas',
  tva: 'två tekniker',
  okand: 'okänd',
  koppla: 'kan kopplas',
}
/** Kinds som räknas som otolkade (koppla är tolkat, bara inte kopplat). */
export const isIssue = (kind) => kind !== 'koppla'

const count = (n) => (n === 1 ? '1 app' : `${n} appar`)
const eqi = (a, b) => String(a ?? '').toLowerCase() === String(b ?? '').toLowerCase()

/**
 * Värden att se över, som OptionReview.Compute. fields: [{ id, name, type, eolProduct, options: [...] }],
 * values: [{ fieldId, value, appId, appName }], releases: { produkt: [{ name, isEol }] }.
 */
export function reviewItems(fields, values, releases = {}) {
  const items = []
  for (const f of fields.filter((x) => x.type === 'Lista')) {
    const fp = f.eolProduct ?? null
    const options = [...f.options].sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0) || a.value.localeCompare(b.value, 'sv'))
    const parsed = new Map(options.map((o) => [o.id, parseValue(o.value, fp)]))
    if (!fp && options.every((o) => !o.eolProduct && !parsed.get(o.id).product)) continue
    const appsOf = (o) =>
      values
        .filter((v) => v.fieldId === f.id && eqi(v.value, o.value))
        .sort((a, b) => a.appName.localeCompare(b.appName, 'sv'))
        .map((v) => ({ id: v.appId, name: v.appName }))
    const canonicalOf = (o) => canonicalValue(parsed.get(o.id), !!fp)
    const keyOf = (o) => {
      const p = parsed.get(o.id)
      const c = canonicalOf(o)
      return p.product && (p.extra === '' || p.extra === '.x') && !p.second && c ? squash(c) : squash(o.value)
    }
    const groups = new Map()
    for (const o of options) groups.set(keyOf(o), [...(groups.get(keyOf(o)) ?? []), o])
    const chosen = new Map()
    for (const [k, g] of groups)
      if (g.length > 1)
        chosen.set(
          k,
          [...g].sort(
            (a, b) =>
              (b.value === canonicalOf(b)) - (a.value === canonicalOf(a)) || appsOf(b).length - appsOf(a).length || (a.sortOrder ?? 0) - (b.sortOrder ?? 0),
          )[0],
        )

    for (const o of options) {
      if (o.eolIgnore) continue
      const p = parsed.get(o.id)
      const apps = appsOf(o)
      const canonical = canonicalOf(o)
      const item = (kind, why, suggestions, versions = []) =>
        items.push({ optionId: o.id, fieldId: f.id, fieldName: f.name, value: o.value, kind, why, apps, suggestions, versions })
      const into = chosen.get(keyOf(o))
      if (into && into.id !== o.id) {
        item('dubblett', `Samma som ${into.value}, bara skrivet på ett annat sätt.`, [
          { value: into.value, text: `${into.value} (${count(appsOf(into).length)})`, intoOptionId: into.id },
        ])
        continue
      }
      if (o.eolProduct) continue
      if (fp) {
        if (!p.version) item('okand', `Inte en version av ${fp}. Fältet följer ${fp} på endoflife.date.`, [])
        else if (canonical && canonical !== o.value)
          item('namnet', `Fältet följer ${fp}, och värdet ska bara vara versionen.`, [
            { value: canonical, text: `${canonical} (förslag)`, product: fp, release: defaultRelease(fp, p.version) },
          ])
        continue
      }
      if (!p.product) {
        item('okand', 'Finns inte bland produkterna vi känner igen. Vanligt för egna och mindre kända produkter. Koppla för hand om den finns på endoflife.date.', [])
        continue
      }
      if (p.second) {
        const s = []
        if (canonical) {
          const rel = defaultRelease(p.product.slug, p.version)
          s.push({ value: canonical, text: `${canonical} (${p.product.slug} ${rel})`, product: p.product.slug, release: rel })
        }
        s.push({ value: p.second.display, text: `${p.second.display} (ange version per applikation)` })
        item('tva', 'Två tekniker i ett värde. Ett värde kan bara följa en produkt.', s)
        continue
      }
      if (!p.version) {
        const versions = (releases[p.product.slug] ?? [])
          .filter((r) => !r.isEol)
          .map((r) => canonicalValue({ product: p.product, version: r.name, extra: '', second: null }, false))
          .slice(0, 8)
        for (const other of options)
          if (other.id !== o.id && parsed.get(other.id).product?.slug === p.product.slug && parsed.get(other.id).version && !versions.includes(other.value))
            versions.push(other.value)
        item('version', 'Versionen saknas. Utan version går det inte att veta när supporten upphör.', [], versions)
        continue
      }
      const release = defaultRelease(p.product.slug, p.version)
      if (canonical && canonical !== o.value) {
        item('namnet', 'Namnet följer inte stavningen som känns igen. Med förslaget kan värdet kopplas.', [
          { value: canonical, text: `${canonical} (förslag, ${p.product.slug} ${release})`, product: p.product.slug, release },
        ])
        continue
      }
      item('koppla', `Känns igen som ${p.product.slug} ${release} men är inte kopplat.`, [
        { value: o.value, text: `Koppla till ${p.product.slug} ${release}`, product: p.product.slug, release },
      ])
    }
  }
  return items
}

/** Kortversionen vid knappen: "2 nya datum, 1 gick inte att hämta". */
export function syncShort(r) {
  if (!r) return ''
  const parts = []
  if (r.newDates > 0) parts.push(r.newDates === 1 ? '1 nytt datum' : `${r.newDates} nya datum`)
  if (r.lifecycleChanged > 0) parts.push(r.lifecycleChanged === 1 ? '1 ändrad livscykel' : `${r.lifecycleChanged} ändrade livscykel`)
  if (r.failed > 0) parts.push(`${r.failed} gick inte att hämta`)
  return parts.length ? parts.join(', ') : 'inga ändringar'
}

const pad = (n) => String(n).padStart(2, '0')
/** "i dag 09:12", "i går 16:40" eller "3 dec 2026" för en tidpunkt (ISO). */
export function whenText(iso, now = new Date()) {
  if (!iso) return ''
  const d = new Date(iso)
  const day = (x) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime()
  const diff = Math.round((day(now) - day(d)) / 86400000)
  const time = `${pad(d.getHours())}:${pad(d.getMinutes())}`
  if (diff === 0) return `i dag ${time}`
  if (diff === 1) return `i går ${time}`
  const months = ['jan', 'feb', 'mar', 'apr', 'maj', 'jun', 'jul', 'aug', 'sep', 'okt', 'nov', 'dec']
  return `${d.getDate()} ${months[d.getMonth()]} ${d.getFullYear()}`
}

/** Dagar sedan en tidpunkt, för att påminna om att hämta igen. */
export const daysSince = (iso, now = new Date()) => (iso ? Math.floor((now - new Date(iso)) / 86400000) : null)
