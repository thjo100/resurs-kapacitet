import { describe, expect, it } from 'vitest'
import { matchLead } from './absence.js'

const users = [
  { id: 1, name: 'jimmy', resourceName: 'Jimmy Larsson' },
  { id: 2, name: 'Anna Svensson', resourceName: null },
  { id: 3, name: 'Erik', resourceName: 'Erik Lind' },
  { id: 4, name: 'Erik 2', resourceName: 'Erik Lind' },
]

describe('matchLead', () => {
  it('hittar kontot via personens namn', () => expect(matchLead(' jimmy larsson ', users)).toBe(1))
  it('hittar kontot via visningsnamnet', () => expect(matchLead('Anna Svensson', users)).toBe(2))
  it('ger null vid flera träffar', () => expect(matchLead('Erik Lind', users)).toBeNull())
  it('ger null utan namn eller träff', () => {
    expect(matchLead('', users)).toBeNull()
    expect(matchLead('Okänd', users)).toBeNull()
  })
})
