// Formaterad text ("Om mig") och enkel text med länkar ("Om oss", "Så beställer du").
// Samma regler som backend (Services/RichText.cs): utdata byggs om från grunden, så bara tillåtna
// taggar kommer med, all text kodas om och länkar måste vara http, https eller mailto.
// Rena funktioner utan DOM, så de kan testas med vitest och användas både för visning och inklistring.

const ALLOWED = new Set(['p', 'h3', 'ul', 'ol', 'li', 'blockquote', 'b', 'i', 'a'])
const MAP = { strong: 'b', em: 'i', div: 'p', h1: 'h3', h2: 'h3', h4: 'h3', h5: 'h3', h6: 'h3' }
const DROP_WITH_CONTENT = new Set([
  'script', 'style', 'template', 'iframe', 'object', 'embed', 'noscript', 'textarea', 'title', 'head', 'svg', 'math', 'select', 'xml',
])
const BLOCKS = new Set(['p', 'h3', 'ul', 'ol', 'li', 'blockquote', 'br'])
const MAX_DEPTH = 24

const NAMED = { amp: '&', lt: '<', gt: '>', quot: '"', apos: "'", nbsp: ' ', shy: '' }

export function decodeEntities(s) {
  return String(s).replace(/&(#x[0-9a-f]+|#[0-9]+|[a-z]+);/gi, (m, e) => {
    if (e[0] === '#') {
      const n = e[1] === 'x' || e[1] === 'X' ? parseInt(e.slice(2), 16) : parseInt(e.slice(1), 10)
      return n > 0 && n <= 0x10ffff && !(n >= 0xd800 && n <= 0xdfff) ? String.fromCodePoint(n) : ''
    }
    const v = NAMED[e.toLowerCase()]
    return v === undefined ? m : v
  })
}

export const escapeHtml = (s) =>
  String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;')

/** Tillåten länkadress eller null. */
export function safeHref(raw) {
  if (raw === null || raw === undefined) return null
  const href = decodeEntities(raw).trim()
  // eslint-disable-next-line no-control-regex
  if (!href || href.length > 500 || /[\u0000-\u001f\u007f]/.test(href)) return null
  return /^(https?:\/\/[^\s]+|mailto:[^\s]+)$/i.test(href) ? href : null
}

/** Tolerant uppdelning i text, starttaggar och sluttaggar (som Tokenize i RichText.cs). */
function* tokenize(s) {
  let i = 0
  while (i < s.length) {
    const lt = s.indexOf('<', i)
    if (lt < 0) {
      yield { kind: 'text', value: s.slice(i) }
      return
    }
    if (lt > i) yield { kind: 'text', value: s.slice(i, lt) }

    if (s.startsWith('<!--', lt)) {
      const end = s.indexOf('-->', lt + 4)
      i = end < 0 ? s.length : end + 3
      continue
    }
    let p = lt + 1
    const isEnd = s[p] === '/'
    if (isEnd) p++
    if (s[p] === '!' || s[p] === '?') {
      const gt = s.indexOf('>', p)
      i = gt < 0 ? s.length : gt + 1
      continue
    }
    if (p >= s.length || !/[a-z]/i.test(s[p])) {
      yield { kind: 'text', value: '<' }
      i = lt + 1
      continue
    }
    const nameStart = p
    while (p < s.length && /[a-z0-9:-]/i.test(s[p])) p++
    const name = s.slice(nameStart, p).toLowerCase()

    let href = null
    let src = null
    let alt = null
    let closed = false
    while (p < s.length) {
      const c = s[p]
      if (c === '>') {
        closed = true
        p++
        break
      }
      if (/\s/.test(c) || c === '/') {
        p++
        continue
      }
      const an = p
      while (p < s.length && !/[\s=>/]/.test(s[p])) p++
      const attr = s.slice(an, p).toLowerCase()
      while (p < s.length && /\s/.test(s[p])) p++
      let value = null
      if (s[p] === '=') {
        p++
        while (p < s.length && /\s/.test(s[p])) p++
        if (s[p] === '"' || s[p] === "'") {
          const close = s.indexOf(s[p], p + 1)
          if (close < 0) {
            p = s.length
            break
          }
          value = s.slice(p + 1, close)
          p = close + 1
        } else {
          const vs = p
          while (p < s.length && !/[\s>]/.test(s[p])) p++
          value = s.slice(vs, p)
        }
      }
      if (attr === 'href') href = value
      else if (attr === 'src') src = value
      else if (attr === 'alt') alt = value
      if (an === p) p++
    }
    if (!closed) return
    i = p

    if (!isEnd && DROP_WITH_CONTENT.has(name)) {
      const endTag = s.toLowerCase().indexOf('</' + name, i)
      if (endTag < 0) return
      const gt = s.indexOf('>', endTag)
      i = gt < 0 ? s.length : gt + 1
      continue
    }
    yield { kind: isEnd ? 'end' : 'start', value: name, href, src, alt }
  }
}

/** Adressen till en bild som laddats upp i en info från funktionschefen (v1.38), som RichText.NoteImagePrefix. */
export const NOTE_IMAGE_PREFIX = '/api/info/images/'

/** Id:t i adressen till en uppladdad bild, eller null. En fullständig adress räknas efter sökvägen. */
export function noteImageId(src) {
  if (!src) return null
  let v = decodeEntities(src).trim()
  const abs = v.match(/^https?:\/\/[^/]+(\/.*)$/i)
  if (abs) v = abs[1]
  if (!v.startsWith(NOTE_IMAGE_PREFIX)) return null
  const rest = v.slice(NOTE_IMAGE_PREFIX.length)
  return /^\d{1,9}$/.test(rest) ? Number(rest) : null
}

/**
 * Sanerad HTML, eller tom sträng om det inte finns någon text kvar.
 * allowImages (v1.38): behåll bilder som laddats upp i appen, ta bort andra. En text med bara bilder räknas som innehåll.
 */
export function sanitizeHtml(html, { allowImages = false } = {}) {
  if (!html || !String(html).trim()) return ''
  const out = []
  const stack = []
  let hasText = false
  for (const tok of tokenize(String(html))) {
    if (tok.kind === 'text') {
      const text = decodeEntities(tok.value)
      if (text.trim()) hasText = true
      out.push(escapeHtml(text).replace(/&#39;/g, "'"))
    } else if (tok.kind === 'start') {
      const name = MAP[tok.value] ?? tok.value
      if (name === 'br') {
        out.push('<br>')
        continue
      }
      if (name === 'img') {
        const id = allowImages ? noteImageId(tok.src) : null
        if (id !== null) {
          out.push(`<img src="${NOTE_IMAGE_PREFIX}${id}" alt="${escapeHtml(decodeEntities(tok.alt ?? '').slice(0, 200))}">`)
          hasText = true
        }
        continue
      }
      if (!ALLOWED.has(name) || stack.length >= MAX_DEPTH) continue
      if (name === 'a') {
        const href = safeHref(tok.href)
        if (!href) {
          stack.push('#a')
          continue
        }
        out.push(`<a href="${escapeHtml(href)}" target="_blank" rel="noopener noreferrer">`)
      } else out.push(`<${name}>`)
      stack.push(name)
    } else {
      const name = MAP[tok.value] ?? tok.value
      const i = name === 'a' ? stack.findLastIndex((x) => x === 'a' || x === '#a') : stack.lastIndexOf(name)
      if (i < 0) continue
      for (let k = stack.length - 1; k >= i; k--) if (stack[k] !== '#a') out.push(`</${stack[k]}>`)
      stack.length = i
    }
  }
  for (let k = stack.length - 1; k >= 0; k--) if (stack[k] !== '#a') out.push(`</${stack[k]}>`)
  return hasText ? out.join('').trim() : ''
}

/** Texten utan formatering. */
export function plainText(html) {
  if (!html) return ''
  const parts = []
  for (const tok of tokenize(String(html))) {
    if (tok.kind === 'text') parts.push(decodeEntities(tok.value))
    else if (BLOCKS.has(MAP[tok.value] ?? tok.value)) parts.push(' ')
  }
  return parts.join('').split(/\s+/).filter(Boolean).join(' ')
}

/**
 * Delar upp enkel text i bitar där webbadresser och e-postadresser blir länkar.
 * Returnerar [{ text }, { text, href }] – visas utan v-html, så texten kan aldrig bli HTML.
 */
export function linkify(text) {
  const s = String(text ?? '')
  const re = /\b(https?:\/\/[^\s<>"]+|www\.[^\s<>"]+|mailto:[^\s<>"]+|[\w.+-]+@[\w-]+(?:\.[\w-]+)+)/gi
  const out = []
  let last = 0
  for (const m of s.matchAll(re)) {
    let raw = m[0]
    // Skiljetecken direkt efter adressen hör till meningen, inte länken.
    const trail = raw.match(/[.,;:!?)\]'"]+$/)
    if (trail && !(trail[0].startsWith(')') && raw.includes('('))) raw = raw.slice(0, raw.length - trail[0].length)
    if (!raw) continue
    if (m.index > last) out.push({ text: s.slice(last, m.index) })
    const href = /^www\./i.test(raw) ? `https://${raw}` : raw.includes('@') && !/^[a-z]+:/i.test(raw) ? `mailto:${raw}` : raw
    out.push(safeHref(href) ? { text: raw, href } : { text: raw })
    last = m.index + raw.length
  }
  if (last < s.length) out.push({ text: s.slice(last) })
  return out
}

/** Läsbar adress av ett namn, som Slugs.Slugify i backend: "Åsa Öberg" → "asa-oberg". */
export function slugify(name) {
  return String(name ?? '')
    .toLowerCase()
    .replace(/[åä]/g, 'a')
    .replace(/[öø]/g, 'o')
    .replace(/æ/g, 'ae')
    .replace(/ß/g, 'ss')
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 60)
    .replace(/-+$/g, '')
}

export const isValidSlug = (s) => /^[a-z0-9]+(-[a-z0-9]+)*$/.test(s ?? '') && s.length <= 60
