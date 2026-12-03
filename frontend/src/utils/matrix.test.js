import { describe, expect, it } from 'vitest'
import { guessColumns, parseTable } from './matrix.js'

describe('uppdragsmatrisen', () => {
  it('läser tabbseparerad text från Excel med radbrytning i en cell', () => {
    const text = 'Applikation(Namn)\tKontaktpersoner IT\tProjKod\r\nÄrendehantering\t"Kalle Anka\nAnna Svensson"\t71420\r\n\r\nRapport\t\t0418\r\n'
    expect(parseTable(text)).toEqual([
      ['Applikation(Namn)', 'Kontaktpersoner IT', 'ProjKod'],
      ['Ärendehantering', 'Kalle Anka\nAnna Svensson', '71420'],
      ['Rapport', '', '0418'],
    ])
  })

  it('läser semikolonseparerad CSV och fyller ut korta rader', () => {
    expect(parseTable('Namn;Team\nA;"Team; 1"\nB')).toEqual([
      ['Namn', 'Team'],
      ['A', 'Team; 1'],
      ['B', ''],
    ])
  })

  it('kopplar matrisens rubriker till fälten', () => {
    const fields = [
      { id: 1, name: 'Ramverk' },
      { id: 2, name: 'JS-ramverk (Frontend)' },
      { id: 3, name: 'Node-version' },
      { id: 4, name: 'Container' },
    ]
    const headers = [
      'Applikation(Namn)',
      'Ramverk',
      'JS-ramverk (Frontend)',
      'Node version',
      'Länk till DevOps',
      'Kontaktpersoner IT',
      'Kontaktpersoner Verksamheten',
      'ProjKod',
      'VHTKod',
      'SpecKod',
      'Container',
      'Övrigt',
      'Namn',
    ]
    expect(guessColumns(headers, fields)).toEqual([
      'name',
      'field:1',
      'field:2',
      'field:3',
      'devops',
      'contactsIt',
      'contactsBusiness',
      'projKod',
      'vhtKod',
      'specKod',
      'field:4',
      'skip',
      'skip',
    ])
  })
})
