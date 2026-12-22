import { describe, expect, it } from 'vitest'
import { allRoles, buildContactIndex, contactDetails, joinRoles, splitRoles, contactKey, contactSuggestions, findContact, missingContacts, substituteFor } from './contacts.js'

const contacts = [
  { id: 1, name: 'Karin Holm', role: 'Objektägare', organization: 'Verksamhetsstöd', substituteId: 2 },
  { id: 2, name: 'Maria Lund', role: 'Förvaltningsledare', organization: 'Verksamhetsstöd', substituteId: null },
  { id: 3, name: 'Per Ström', role: null, organization: 'Kundtjänst', substituteId: null },
]
const index = buildContactIndex(contacts)

describe('contactKey', () => {
  it('räknar stora och små bokstäver och extra mellanslag lika', () => {
    expect(contactKey('  Karin   HOLM ')).toBe('karin holm')
    expect(contactKey(null)).toBe('')
  })
})

describe('findContact och substituteFor', () => {
  it('hittar kontaktpersonen och ersättaren på namnet', () => {
    expect(findContact(index, 'karin holm')?.id).toBe(1)
    expect(substituteFor(index, 'Karin  Holm')?.name).toBe('Maria Lund')
  })
  it('ger null utan ersättare eller utan registret', () => {
    expect(substituteFor(index, 'Maria Lund')).toBeNull()
    expect(substituteFor(index, 'Okänd Person')).toBeNull()
    expect(substituteFor(null, 'Karin Holm')).toBeNull()
  })
  it('klarar en ersättare som tagits bort', () => {
    const i = buildContactIndex([{ id: 5, name: 'A', substituteId: 99 }])
    expect(substituteFor(i, 'A')).toBeNull()
  })
})

describe('contactDetails', () => {
  it('visar roll och organisation', () => {
    expect(contactDetails(contacts[0])).toBe('Objektägare · Verksamhetsstöd')
    expect(contactDetails(contacts[2])).toBe('Kundtjänst')
    expect(contactDetails(null)).toBe('')
  })
})

describe('contactSuggestions', () => {
  it('visar alla i bokstavsordning utan text', () => {
    expect(contactSuggestions(contacts, '').map((c) => c.name)).toEqual(['Karin Holm', 'Maria Lund', 'Per Ström'])
  })
  it('träff i början av namnet först, sedan ord, roll och organisation', () => {
    expect(contactSuggestions(contacts, 'ma').map((c) => c.name)).toEqual(['Maria Lund'])
    expect(contactSuggestions(contacts, 'holm').map((c) => c.name)).toEqual(['Karin Holm'])
    expect(contactSuggestions(contacts, 'verksamhet').map((c) => c.name)).toEqual(['Karin Holm', 'Maria Lund'])
  })
  it('tar med övriga namn som inte finns i registret, sist', () => {
    const list = contactSuggestions(contacts, 'a', ['Anna Svensson', 'karin holm', 'Anna Svensson'])
    expect(list.map((c) => c.name)).toEqual(['Karin Holm', 'Maria Lund', 'Anna Svensson'])
    expect(list.at(-1).extra).toBe(true)
  })
  it('föreslår inte namnet som redan står i fältet när det är den enda träffen', () => {
    expect(contactSuggestions(contacts, 'Per Ström')).toEqual([])
  })
})

describe('missingContacts', () => {
  it('visar namn utanför registret, flest användningar först', () => {
    const usage = [
      { name: 'Karin Holm', contactId: 1, uses: [{}, {}] },
      { name: 'Sara Nilsson', contactId: null, uses: [{}] },
      { name: 'Anna Svensson', contactId: null, uses: [{}, {}] },
    ]
    expect(missingContacts(usage).map((u) => u.name)).toEqual(['Anna Svensson', 'Sara Nilsson'])
  })
})

describe('flera roller (v1.37.3)', () => {
  it('delar texten på kommatecken och tar bort tomma och dubbletter', () => {
    expect(splitRoles(' Systemutvecklare ,Mjukvaruarkitekt, systemutvecklare,, ')).toEqual(['Systemutvecklare', 'Mjukvaruarkitekt'])
    expect(splitRoles(null)).toEqual([])
  })
  it('sätter ihop rollerna till en text', () => {
    expect(joinRoles(['Systemutvecklare', ' Mjukvaruarkitekt '])).toBe('Systemutvecklare, Mjukvaruarkitekt')
    expect(joinRoles([])).toBeNull()
  })
  it('listar alla roller i registret i bokstavsordning', () => {
    expect(allRoles([{ role: 'Objektägare, Beställare' }, { role: 'beställare' }, { role: null }])).toEqual(['Beställare', 'Objektägare'])
  })
})
