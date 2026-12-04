// Länkar på team- och personsidor: visning och redigering.
import { safeHref } from './richtext.js'

/** Det som visas under länktexten: värddatorn, eller adressen för mejl. */
export function linkHost(url) {
  if (url.startsWith('mailto:')) return url.slice(7)
  try {
    return new URL(url).host
  } catch {
    return url
  }
}

/** Ikon efter typ av länk: mejl, Teams eller annan webbsida. */
export function linkIcon(url) {
  if (url.startsWith('mailto:')) return 'mail'
  return /teams\.microsoft/.test(url) ? 'message' : 'external'
}

/** Felet som visas under adressfältet, eller tom text. Ett tomt fält är inget fel. */
export function linkError(l) {
  const url = l.url.trim()
  return url && url !== 'https://' && !safeHref(url) ? 'Adressen ska börja med https://, http:// eller mailto:' : ''
}

let keySeq = 0
/** Länkar från servern som redigerbara rader (med en nyckel för listan). */
export function editableLinks(links) {
  return (links ?? []).map((l) => newLink(l.label, l.url))
}
export function newLink(label = '', url = 'https://') {
  return { key: ++keySeq, label, url }
}

/** Det som skickas till servern: tomma rader och bara "https://" hoppas över. */
export function cleanLinks(links) {
  return links
    .filter((l) => l.label.trim() || (l.url.trim() && l.url.trim() !== 'https://'))
    .map((l) => ({ label: l.label.trim(), url: l.url.trim() }))
}
