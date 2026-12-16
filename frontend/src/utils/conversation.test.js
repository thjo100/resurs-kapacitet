import { describe, expect, it } from 'vitest'
import { groupQuestions, mailBody, mailtoLink, stepOf, MAILTO_LIMIT } from './conversation.js'

const conv = {
  period: { name: 'Medarbetarsamtal 2027' },
  resourceName: 'Sara Berg',
  employeeName: 'Sara Berg',
  managerName: 'Maria Lind',
  scheduledAt: '2027-02-15T09:00:00Z',
  checksumShort: '3f9a-12bc-77de',
  questions: [
    { id: 1, group: 'Tillbakablick', text: 'Vad är du mest nöjd med?', kind: 'Text', audience: 'Medarbetare' },
    { id: 2, group: 'Mående', text: 'Arbetsbelastning', kind: 'Skala', audience: 'Medarbetare' },
    { id: 3, group: 'Checklista för chefen', text: 'Bisysslor', kind: 'Checklista', audience: 'Chef' },
  ],
  answers: [
    { questionId: 1, author: 'Medarbetare', value: null, text: 'Releasen i maj' },
    { questionId: 2, author: 'Medarbetare', value: 2, text: 'Mycket i höstas' },
    { questionId: 3, author: 'Chef', value: 1, text: null },
  ],
  actions: [
    { text: 'Kurs i Kubernetes', owner: 'Medarbetaren', dueOn: '2027-06-30', status: 'Planerad' },
    { text: 'Struken sak', owner: 'Chefen', dueOn: null, status: 'Struken' },
  ],
}

describe('mejlet', () => {
  it('har överenskommelserna och kontrollsumman, men inte strukna rader', () => {
    const body = mailBody(conv)
    expect(body).toContain('- Kurs i Kubernetes (Medarbetaren, 2027-06-30, Planerad)')
    expect(body).not.toContain('Struken sak')
    expect(body).toContain('Kontrollsumma: 3f9a-12bc-77de')
    expect(body).not.toContain('Releasen i maj')
  })

  it('tar med mående bara när personen väljer det (beslut 7a), och aldrig chefens checklista', () => {
    const withAnswers = mailBody(conv, { answers: true })
    expect(withAnswers).toContain('Vad är du mest nöjd med?: Releasen i maj')
    expect(withAnswers).not.toContain('Arbetsbelastning')
    expect(withAnswers).not.toContain('Bisysslor')
    expect(mailBody(conv, { answers: true, mood: true })).toContain('Arbetsbelastning: 2/5 · Mycket i höstas')
  })

  it('kortar texten så att mailto-länken ryms', () => {
    const long = 'Å'.repeat(5000)
    const { link, shortened } = mailtoLink(['sara@example.se', 'maria@example.se'], 'Ämne', long)
    expect(shortened).toBe(true)
    expect(link.length).toBeLessThanOrEqual(MAILTO_LIMIT)
    expect(decodeURIComponent(link)).toContain('…se bifogad fil')
    const short = mailtoLink(['a@b.se'], 'Ämne', 'Kort')
    expect(short.shortened).toBe(false)
    expect(short.link).toBe('mailto:a%40b.se?subject=%C3%84mne&body=Kort')
  })
})

describe('frågor och steg', () => {
  it('grupperar i mallens ordning', () => {
    expect(groupQuestions(conv.questions).map((g) => g.name)).toEqual(['Tillbakablick', 'Mående', 'Checklista för chefen'])
  })

  it('räknar steget från status och delning', () => {
    expect(stepOf({ status: 'Forbereder' })).toBe(1)
    expect(stepOf({ status: 'Delat', sharedByEmployeeAt: 'x' })).toBe(2)
    expect(stepOf({ status: 'Genomfort' })).toBe(3)
    expect(stepOf({ status: 'Overens' })).toBe(4)
    expect(stepOf({ status: 'Uppfoljt' })).toBe(5)
  })
})
