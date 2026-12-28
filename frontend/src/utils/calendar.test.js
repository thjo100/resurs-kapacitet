import { describe, expect, it } from 'vitest'
import { absenceCounts, eventIcs, icsFileName, monthWeekLayout, eventLanes, listDays, locationsInTeam, monthWeeks, periodText, upcomingFor, weekDays, dayLabel } from './calendar.js'

const ev = (id, title, startDate, endDate = startDate) => ({ id, title, startDate, endDate })

describe('kalendern', () => {
  it('skriver perioden som servern', () => {
    expect(periodText('2027-01-11', '2027-01-12')).toBe('11–12 januari 2027')
    expect(periodText('2027-01-30', '2027-02-02')).toBe('30 januari–2 februari 2027')
    expect(periodText('2026-12-30', '2027-01-02')).toBe('30 december 2026–2 januari 2027')
    expect(periodText('2027-01-13', '2027-01-13')).toBe('13 januari 2027')
    expect(periodText('2027-01-13', '2027-01-14', 2027)).toBe('13–14 januari')
  })

  it('ger veckans dagar från måndagen', () => {
    expect(weekDays('2027-01-14')).toEqual(['2027-01-11', '2027-01-12', '2027-01-13', '2027-01-14', '2027-01-15'])
    expect(weekDays('2027-01-14', 7)).toHaveLength(7)
    expect(dayLabel('2027-01-11')).toBe('Mån 11 jan')
  })

  it('ger månadens veckor från måndag till söndag', () => {
    const w = monthWeeks(2027, 1)
    expect(w[0][0]).toBe('2026-12-28')
    expect(w.at(-1).at(-1)).toBe('2027-01-31')
    expect(w).toHaveLength(5)
  })

  it('lägger händelser över flera dagar som ett block och i egna rader när de krockar', () => {
    const days = weekDays('2027-01-11')
    const lanes = eventLanes(days, [ev(1, 'Release', '2027-01-11'), ev(2, 'Konferens', '2027-01-13', '2027-01-14'), ev(3, 'Seminarium', '2027-01-14'), ev(4, 'Förra veckan', '2027-01-04')])
    expect(lanes).toHaveLength(2)
    expect(lanes[0].map((x) => [x.event.id, x.start, x.span])).toEqual([[1, 0, 1], [2, 2, 2]])
    expect(lanes[1].map((x) => [x.event.id, x.start, x.span])).toEqual([[3, 3, 1]])
  })

  it('klipper en händelse som börjar före veckan', () => {
    const lanes = eventLanes(weekDays('2027-01-11'), [ev(1, 'Lång', '2027-01-08', '2027-01-12')])
    expect(lanes[0][0]).toMatchObject({ start: 0, span: 2 })
  })

  it('filtrerar bara annan ort på team', () => {
    const locs = [{ id: 1, teamId: 1 }, { id: 2, teamId: 2 }]
    expect(locationsInTeam(locs, 0)).toHaveLength(2)
    expect(locationsInTeam(locs, 2).map((l) => l.id)).toEqual([2])
  })

  it('visar kommande annan ort för personen och listan dag för dag', () => {
    const locs = [
      { id: 1, resourceId: 5, resourceName: 'Kalle', startDate: '2027-01-04', endDate: '2027-01-05' },
      { id: 2, resourceId: 5, resourceName: 'Kalle', startDate: '2027-01-18', endDate: '2027-01-19' },
      { id: 3, resourceId: 5, resourceName: 'Kalle', startDate: '2027-01-11', endDate: '2027-01-12' },
      { id: 4, resourceId: 6, resourceName: 'Sara', startDate: '2027-01-11', endDate: '2027-01-11' },
    ]
    expect(upcomingFor(locs, 5, '2027-01-12').map((l) => l.id)).toEqual([3, 2])
    const list = listDays('2027-01-11', '2027-01-13', [ev(9, 'Release', '2027-01-13')], locs)
    expect(list.map((d) => d.day)).toEqual(['2027-01-11', '2027-01-12', '2027-01-13'])
    expect(list[0].locations.map((l) => l.resourceName)).toEqual(['Kalle', 'Sara'])
    expect(list[2].events[0].title).toBe('Release')
  })
})

describe('Visa frånvaro', () => {
  const resources = [
    { id: 1, teamId: 1 },
    { id: 2, teamId: 1 },
    { id: 3, teamId: 2 },
    { id: 4, teamId: 2, isActive: false },
  ]
  const absences = [
    { resourceId: 1, startDate: '2027-01-11', endDate: '2027-01-12', status: 'Godkand' },
    { resourceId: 3, startDate: '2027-01-12', endDate: '2027-01-12', status: 'Vantar' },
    { resourceId: 2, startDate: '2027-01-12', endDate: '2027-01-12', status: 'InteGodkand' },
    { resourceId: 4, startDate: '2027-01-12', endDate: '2027-01-12', status: 'Godkand' },
  ]
  const days = ['2027-01-11', '2027-01-12', '2027-01-16']
  const workday = (d) => d !== '2027-01-16'

  it('räknar planerad frånvaro och Borta i dag, men inte avslagen, inaktiva eller helger', () => {
    const c = absenceCounts(days, { absences, dayAbsences: [{ resourceId: 2, startDate: '2027-01-11', returnDate: null }], today: '2027-01-11', resources, workday })
    expect(c.get('2027-01-11').count).toBe(2)
    expect(c.get('2027-01-12').count).toBe(2)
    expect(c.has('2027-01-16')).toBe(false)
  })

  it('följer teamvalet och varnar under gränsen', () => {
    const views = [{ startDate: '2027-01-01', endDate: '2027-01-31', minPresent: 2, teamIds: [1] }]
    const c = absenceCounts(days, { absences, resources, teamId: 1, views, workday })
    expect(c.get('2027-01-12')).toMatchObject({ count: 1, total: 2, present: 1, low: true })
    const all = absenceCounts(days, { absences, resources, teamId: 2, views, workday })
    expect(all.get('2027-01-12')).toMatchObject({ count: 1, low: false })
  })
})

describe('Månadsvyn med staplar och +N till (v1.44.4)', () => {
  const week = ['2027-03-08', '2027-03-09', '2027-03-10', '2027-03-11', '2027-03-12', '2027-03-13', '2027-03-14']
  const ev = (id, s, e) => ({ id, title: `H${id}`, startDate: s, endDate: e })
  const loc = (id, name, s, e = s) => ({ id, resourceName: name, startDate: s, endDate: e })

  it('lägger händelser över flera dagar som en stapel och annan ort under', () => {
    const l = monthWeekLayout(week, [ev(1, '2027-03-01', '2027-03-09')], [loc(1, 'Maja', '2027-03-08'), loc(2, 'Oskar', '2027-03-11')])
    expect(l.bars).toHaveLength(1)
    expect(l.bars[0]).toMatchObject({ start: 0, span: 2, row: 0, cont: true, goes: false })
    expect(l.locs.find((x) => x.loc.id === 1)).toMatchObject({ col: 0, row: 1 })
    expect(l.locs.find((x) => x.loc.id === 2)).toMatchObject({ col: 3, row: 0 })
    expect(l.more.every((n) => n === 0)).toBe(true)
  })

  it('räknar det som inte får plats i tre rader', () => {
    const events = [ev(1, '2027-03-10', '2027-03-10'), ev(2, '2027-03-10', '2027-03-10')]
    const locs = ['A', 'B', 'C', 'D'].map((n, i) => loc(i + 1, n, '2027-03-10'))
    const l = monthWeekLayout(week, events, locs)
    expect(l.locs.filter((x) => x.col === 2)).toHaveLength(1)
    expect(l.more[2]).toBe(3)
    expect(l.dots[2]).toBe(4)
    expect(l.mobileMore[2]).toBe(0)
  })
})

describe('Lägg till i Outlook (v1.44.4)', () => {
  it('blir en heldagshändelse med slutdagen efter sista dagen', () => {
    const ics = eventIcs({ id: 7, title: 'Konf, dag 1; två', place: 'Göteborg', startDate: '2027-03-18', endDate: '2027-03-19', url: 'https://ex.se', description: 'Rad 1\nRad 2' }, new Date('2027-01-01T10:00:00Z'))
    expect(ics).toContain('DTSTART;VALUE=DATE:20270318\r\n')
    expect(ics).toContain('DTEND;VALUE=DATE:20270320\r\n')
    expect(ics).toContain('SUMMARY:Konf\\, dag 1\\; två\r\n')
    expect(ics).toContain('UID:puls-handelse-7@puls')
    expect(ics).toContain('DTSTAMP:20270101T100000Z')
    expect(ics).toContain('DESCRIPTION:Rad 1\\nRad 2\\n\\nhttps://ex.se')
    expect(ics.split('\r\n').every((r) => new TextEncoder().encode(r).length <= 75)).toBe(true)
  })
  it('viker långa rader och ger ett säkert filnamn', () => {
    const ics = eventIcs({ id: 1, title: 'Å'.repeat(60), startDate: '2027-01-01', endDate: '2027-01-01' })
    expect(ics).toContain('\r\n ')
    expect(icsFileName('a/b:c?')).toBe('a b c.ics')
    expect(icsFileName('')).toBe('Händelse.ics')
  })
})
