import { describe, expect, it } from 'vitest'
import { cleanLinks, editableLinks, linkError, linkHost, linkIcon } from './links.js'

describe('länkar', () => {
  it('visar värddatorn eller mejladressen', () => {
    expect(linkHost('https://dev.azure.com/org/projekt')).toBe('dev.azure.com')
    expect(linkHost('mailto:kalle@example.se')).toBe('kalle@example.se')
    expect(linkHost('inte en adress')).toBe('inte en adress')
  })

  it('väljer ikon efter typ av länk', () => {
    expect(linkIcon('mailto:a@b.se')).toBe('mail')
    expect(linkIcon('https://teams.microsoft.com/l/channel/x')).toBe('message')
    expect(linkIcon('https://github.com/kalle')).toBe('external')
  })

  it('godtar bara https, http och mailto', () => {
    expect(linkError({ url: 'https://github.com/kalle' })).toBe('')
    expect(linkError({ url: '' })).toBe('')
    expect(linkError({ url: 'https://' })).toBe('')
    expect(linkError({ url: 'javascript:alert(1)' })).not.toBe('')
    expect(linkError({ url: 'ftp://server' })).not.toBe('')
  })

  it('hoppar över tomma rader när länkarna sparas', () => {
    const rows = editableLinks([{ label: 'GitHub', url: 'https://github.com/kalle' }])
    rows.push({ key: 99, label: '', url: 'https://' }, { key: 100, label: ' Blogg ', url: ' https://blogg.se ' })
    expect(new Set(rows.map((r) => r.key)).size).toBe(3)
    expect(cleanLinks(rows)).toEqual([
      { label: 'GitHub', url: 'https://github.com/kalle' },
      { label: 'Blogg', url: 'https://blogg.se' },
    ])
  })
})
