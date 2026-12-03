import { describe, expect, it } from 'vitest'
import { highlight, topHits } from './search.js'

describe('highlight', () => {
  it('markerar alla förekomster oavsett skiftläge', () => {
    expect(highlight('Kalle och kalle', 'KALLE')).toEqual([
      { text: 'Kalle', mark: true },
      { text: ' och ' },
      { text: 'kalle', mark: true },
    ])
  })
  it('lämnar texten orörd utan sökord', () => {
    expect(highlight('Team 1', ' ')).toEqual([{ text: 'Team 1' }])
  })
})

describe('topHits', () => {
  it('tar de bästa träffarna från alla grupper', () => {
    const r = {
      groups: [
        { key: 'person', items: [{ title: 'A', score: 90 }, { title: 'B', score: 50 }] },
        { key: 'team', items: [{ title: 'C', score: 75 }] },
      ],
    }
    expect(topHits(r, 2).map((x) => x.title)).toEqual(['A', 'C'])
  })
})
