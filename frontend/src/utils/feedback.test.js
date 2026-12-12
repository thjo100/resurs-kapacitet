import { describe, expect, it } from 'vitest'
import { feedbackMarkdown, isOpen } from './feedback.js'

const f = {
  id: 12,
  kind: 'Funktion',
  title: 'Exportera till PDF',
  description: 'Vore bra\nför möten.',
  page: '/uppdrag/3',
  appVersion: '1.11.0',
  submittedBy: 'Kalle Anka',
  createdAt: '2026-12-07T10:00:00Z',
  status: 'Ny',
  reply: null,
  doneInVersion: null,
}

describe('förslag', () => {
  it('är öppna tills de är klara eller avvisade', () => {
    expect(['Ny', 'Planerad', 'Pagaende', 'Klar', 'Avvisad'].map((status) => isOpen({ status }))).toEqual([true, true, true, false, false])
  })

  it('kopieras som en uppgift i Markdown', () => {
    expect(feedbackMarkdown([f], { task: true })).toBe(
      [
        'Implementera förslaget nedan i Resurs & Kapacitet. Följ CLAUDE.md.',
        '',
        '## Förslag #12: Exportera till PDF',
        '',
        '- Typ: Ny funktion',
        '- Status: Ny',
        '- Lämnat av: Kalle Anka, 2026-12-07',
        '- Sida: /uppdrag/3',
        '- Version: 1.11.0',
        '',
        'Vore bra',
        'för möten.',
        '',
      ].join('\n'),
    )
  })

  it('tar med svar och version, och klarar förslag utan namn och sida', () => {
    const text = feedbackMarkdown([f, { ...f, id: 13, kind: 'Fel', submittedBy: null, page: null, description: null, status: 'Klar', reply: 'Rättat.', doneInVersion: '1.11.0' }])
    expect(text.startsWith('# Förslag (2 st)\n\n## Förslag #12')).toBe(true)
    expect(text).toContain('## Förslag #13: Exportera till PDF\n\n- Typ: Fel\n- Status: Klar (klar i 1.11.0)\n- Lämnat av: Anonym, 2026-12-07\n- Version: 1.11.0\n\nSvar: Rättat.\n')
    expect(feedbackMarkdown([])).toBe('')
  })
})
