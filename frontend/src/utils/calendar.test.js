import { describe, expect, it } from 'vitest'
import { absenceCounts, eventLanes, listDays, locationsInTeam, monthWeeks, periodText, upcomingFor, weekDays, dayLabel } from './calendar.js'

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
