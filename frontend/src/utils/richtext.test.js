import { describe, expect, it } from 'vitest'
import { linkify, noteImageId, plainText, safeHref, sanitizeHtml, slugify, isValidSlug } from './richtext.js'

describe('sanitizeHtml', () => {
  it.each([
    ['<p>Hej <b>du</b></p>', '<p>Hej <b>du</b></p>'],
    ['<p onclick="alert(1)">Hej</p>', '<p>Hej</p>'],
    ['<script>alert(1)</script><p>Text</p>', '<p>Text</p>'],
    ['<a href="javascript:alert(1)">länk</a>', 'länk'],
    ['<h1>Rubrik</h1><div>rad</div><strong>f</strong><em>k</em>', '<h3>Rubrik</h3><p>rad</p><b>f</b><i>k</i>'],
    ['<b>öppen', '<b>öppen</b>'],
    ['1 < 2 & 3 > 2', '1 &lt; 2 &amp; 3 &gt; 2'],
    ['<img src=x onerror=alert(1)>bild', 'bild'],
    ['<svg><script>alert(1)</script></svg>ok', 'ok'],
    ['<p><span style="color:red">röd</span></p><!-- kommentar -->', '<p>röd</p>'],
    ['<p> </p><br>', ''],
  ])('%s', (input, expected) => expect(sanitizeHtml(input)).toBe(expected))

  it('behåller säkra länkar och lägger till target och rel', () => {
    expect(sanitizeHtml('<a href="https://wiki.exempel.se/a?b=1&amp;c=2" style="x">wiki</a>')).toBe(
      '<a href="https://wiki.exempel.se/a?b=1&amp;c=2" target="_blank" rel="noopener noreferrer">wiki</a>',
    )
  })

  it('rensar text från Word', () => {
    const word =
      '<html><head><style>p{}</style></head><body><p class=MsoNormal style="margin:0"><span lang=SV>Hej&nbsp;<o:p></o:p></span></p></body></html>'
    expect(sanitizeHtml(word)).toBe('<p>Hej </p>')
  })

  it('ger samma text som ren text', () => {
    expect(plainText('<h3>Rubrik</h3><p>Text och <b>fet</b></p>')).toBe('Rubrik Text och fet')
  })
})

describe('safeHref', () => {
  it('tillåter bara http, https och mailto', () => {
    expect(safeHref('https://x.se')).toBe('https://x.se')
    expect(safeHref('mailto:a@b.se')).toBe('mailto:a@b.se')
    expect(safeHref('javascript:alert(1)')).toBeNull()
    expect(safeHref('java\tscript:alert(1)')).toBeNull()
    expect(safeHref('/relativ')).toBeNull()
  })
})

describe('linkify', () => {
  it('gör länkar av adresser men inte av skiljetecken', () => {
    expect(linkify('Se https://wiki.exempel.se/plattform. Mejla kalle@exempel.se!')).toEqual([
      { text: 'Se ' },
      { text: 'https://wiki.exempel.se/plattform', href: 'https://wiki.exempel.se/plattform' },
      { text: '. Mejla ' },
      { text: 'kalle@exempel.se', href: 'mailto:kalle@exempel.se' },
      { text: '!' },
    ])
  })
  it('lägger till https för www-adresser', () => {
    expect(linkify('www.exempel.se')).toEqual([{ text: 'www.exempel.se', href: 'https://www.exempel.se' }])
  })
  it('lämnar vanlig text som den är', () => {
    expect(linkify('Inga länkar <b>här</b>')).toEqual([{ text: 'Inga länkar <b>här</b>' }])
  })
})

describe('slugify', () => {
  it.each([
    ['Kalle Anka', 'kalle-anka'],
    ['  Åsa Östlund-Ärlig ', 'asa-ostlund-arlig'],
    ['René Müller', 'rene-muller'],
    ['Team 1', 'team-1'],
    ['!!!', ''],
  ])('%s → %s', (name, slug) => expect(slugify(name)).toBe(slug))

  it('kontrollerar adresser', () => {
    expect(isValidSlug('team-1')).toBe(true)
    expect(isValidSlug('Team 1')).toBe(false)
    expect(isValidSlug('-team')).toBe(false)
  })
})

describe('bilder i info från chefen (v1.38)', () => {
  it('behåller bara uppladdade bilder när det är tillåtet', () => {
    const html = '<p>Hej</p><img src="/api/info/images/7" alt="Fika"><img src="https://evil.example/x.png" onerror="x()">'
    expect(sanitizeHtml(html, { allowImages: true })).toBe('<p>Hej</p><img src="/api/info/images/7" alt="Fika">')
    expect(sanitizeHtml(html)).toBe('<p>Hej</p>')
  })
  it('en fullständig adress räknas efter sökvägen', () => {
    expect(noteImageId('https://puls.local/api/info/images/3')).toBe(3)
    expect(noteImageId('/api/info/images/3x')).toBe(null)
  })
})
