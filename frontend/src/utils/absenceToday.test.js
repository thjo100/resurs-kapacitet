import { describe, expect, it } from 'vitest'
import {
  activeViews,
  awayAsAbsences,
  leavePart,
  leaveReturnLabel,
  minPresentFor,
  periodSub,
  periodTabs,
  plannedCount,
  weekCell,
  weeksOf,
  nextWorkday,
  presentByTeam,
  presentLevel,
  returnLabel,
  todayRows,
} from './absenceToday.js'

// Tisdag 29 december 2026. Nyårsafton (torsdag) räknas som ledig dag, nyårsdagen är helgdag.
const today = '2026-12-29'
const teams = [
  { id: 1, name: 'Team Alfa' },
  { id: 2, name: 'Team Beta' },
  { id: 3, name: 'Team Gamma' },
]

describe('Frånvaro i dag', () => {
  it('räknar nästa arbetsdag över helger och helgdagar', () => {
    expect(nextWorkday('2026-12-29')).toBe('2026-12-30')
    expect(nextWorkday('2026-12-30')).toBe('2027-01-04')
    expect(nextWorkday('2027-03-05')).toBe('2027-03-08')
  })

  it('skriver åter som i morgon, i eftermiddag, ett datum eller okänt', () => {
    expect(returnLabel('2026-12-30', 'HelaDagen', today)).toBe('I morgon')
    expect(returnLabel('2026-12-30', 'Formiddag', today)).toBe('I eftermiddag')
    expect(returnLabel('2027-01-04', 'HelaDagen', '2026-12-30')).toBe('I morgon')
    expect(returnLabel('2027-01-07', 'HelaDagen', today)).toBe('7 januari 2027')
    expect(returnLabel('2026-12-31', 'HelaDagen', '2026-12-01')).toBe('31 december')
    expect(returnLabel(null, 'HelaDagen', today)).toBe('Okänt')
  })

  it('räknar åter för planerad frånvaro från sista dagen', () => {
    expect(leaveReturnLabel({ endDate: '2027-01-08' }, today)).toBe('11 januari 2027')
    expect(leaveReturnLabel({ endDate: today }, today)).toBe('I morgon')
    expect(leaveReturnLabel({ endDate: today, halfDayEnd: true }, today)).toBe('I eftermiddag')
    expect(leavePart({ startDate: today, endDate: '2027-01-08', halfDayStart: true }, today)).toBe('Halvdag')
    expect(leavePart({ startDate: '2026-12-21', endDate: '2027-01-08' }, today)).toBe('Hela dagen')
  })

  it('visar Borta i dag och godkänd ledighet sorterat på team och namn, en rad per person', () => {
    const items = [
      { id: 1, resourceId: 10, resourceName: 'Oskar Dahl', teamId: 2, part: 'HelaDagen', returnDate: null, message: null },
      { id: 2, resourceId: 11, resourceName: 'Anna Berg', teamId: 1, part: 'HelaDagen', returnDate: '2026-12-30', message: 'Hej', reportedBy: 'Thomas' },
    ]
    const leaves = [
      { id: 7, resourceId: 12, resourceName: 'Erik Lind', teamId: 1, status: 'Godkand', startDate: '2026-12-21', endDate: '2027-01-08' },
      { id: 8, resourceId: 13, resourceName: 'Lena Sjö', teamId: 3, status: 'Vantar', startDate: '2026-12-21', endDate: '2027-01-08' },
      { id: 9, resourceId: 11, resourceName: 'Anna Berg', teamId: 1, status: 'Godkand', startDate: today, endDate: today },
      { id: 10, resourceId: 14, resourceName: 'Maja Ek', teamId: 1, status: 'Godkand', startDate: '2027-01-04', endDate: '2027-01-05' },
    ]
    const rows = todayRows(items, leaves, teams, today)
    expect(rows.map((r) => [r.teamName, r.name, r.kind])).toEqual([
      ['Team Alfa', 'Anna Berg', 'away'],
      ['Team Alfa', 'Erik Lind', 'leave'],
      ['Team Beta', 'Oskar Dahl', 'away'],
    ])
    expect(rows[0]).toMatchObject({ part: 'Hela dagen', back: 'I morgon', message: 'Hej', reportedBy: 'Thomas' })
    expect(rows[2].back).toBe('Okänt')
  })

  it('räknar på plats per team och tar gränsen från frånvarovyerna som gäller i dag', () => {
    const resources = [1, 2, 3, 4].map((id) => ({ id, teamId: 1 })).concat([{ id: 5, teamId: 2 }])
    const rows = [{ resourceId: 1 }, { resourceId: 2 }]
    expect(presentByTeam(resources, rows, teams)).toEqual([
      { id: 1, name: 'Team Alfa', total: 4, present: 2 },
      { id: 2, name: 'Team Beta', total: 1, present: 1 },
    ])
    const views = [
      { id: 1, startDate: '2026-12-21', endDate: '2027-01-08', teamIds: [], minPresent: 3, isArchived: false },
      { id: 2, startDate: '2026-12-21', endDate: '2027-01-08', teamIds: [2], minPresent: 2, isArchived: false },
      { id: 3, startDate: '2027-06-01', endDate: '2027-08-31', teamIds: [], minPresent: 5, isArchived: false },
      { id: 4, startDate: '2026-12-01', endDate: '2027-01-31', teamIds: [], minPresent: 1, isArchived: true },
    ]
    expect(activeViews(views, today).map((v) => v.id)).toEqual([1, 2])
    expect(minPresentFor(views, 1, today)).toBe(3)
    expect(minPresentFor(views, 2, today)).toBe(2)
    expect(minPresentFor([], 1, today)).toBeNull()
    expect(presentLevel(2, 3)).toBe('no')
    expect(presentLevel(3, 3)).toBe('low')
    expect(presentLevel(4, 3)).toBe('ok')
    expect(presentLevel(0, null)).toBe('ok')
  })

  it('gör Borta i dag till frånvaro i kalendern från i dag, aldrig bakåt', () => {
    const list = awayAsAbsences(
      [
        { id: 1, resourceId: 10, resourceName: 'Oskar Dahl', part: 'HelaDagen', returnDate: null },
        { id: 2, resourceId: 11, resourceName: 'Anna Berg', part: 'Formiddag', returnDate: '2027-01-07' },
      ],
      today,
    )
    expect(list[0]).toMatchObject({ away: true, startDate: today, endDate: today, status: 'Borta' })
    expect(list[1]).toMatchObject({ startDate: today, endDate: '2027-01-06', halfDayStart: true })
  })

  it('visar pågående perioder före kommande och döljer avslutade och arkiverade', () => {
    const views = [
      { id: 1, name: 'Sommar', startDate: '2027-06-14', endDate: '2027-08-20', isArchived: false },
      { id: 2, name: 'Jul', startDate: '2026-12-21', endDate: '2027-01-08', isArchived: false },
      { id: 3, name: 'Höstlov', startDate: '2026-10-26', endDate: '2026-10-30', isArchived: false },
      { id: 4, name: 'Sportlov', startDate: '2027-02-15', endDate: '2027-02-19', isArchived: true },
    ]
    const tabs = periodTabs(views, today)
    expect(tabs.map((t) => [t.id, t.state])).toEqual([
      [2, 'pagar'],
      [1, 'kommer'],
    ])
    expect(periodSub(tabs[0], today)).toBe('pågår till 8 jan')
    expect(periodSub(tabs[1], today)).toBe('från 14 juni 2027')
  })

  it('delar en kommande period i veckor och visar vem som har planerat', () => {
    const weeks = weeksOf('2027-06-14', '2027-07-02')
    expect(weeks.map((w) => w.label)).toEqual(['v 24', 'v 25', 'v 26'])
    // Midsommarafton 25 juni är ledig dag.
    expect(weeks[1].days).toEqual(['2027-06-21', '2027-06-22', '2027-06-23', '2027-06-24'])
    const absences = [
      { resourceId: 1, status: 'Godkand', startDate: '2027-06-21', endDate: '2027-06-22' },
      { resourceId: 2, status: 'Vantar', startDate: '2027-06-14', endDate: '2027-06-25' },
      { resourceId: 3, status: 'InteGodkand', startDate: '2027-06-14', endDate: '2027-06-25' },
    ]
    expect(weekCell(absences, 1, weeks[0])).toBeNull()
    expect(weekCell(absences, 1, weeks[1])).toBe('ok')
    expect(weekCell(absences, 2, weeks[1])).toBe('wait')
    expect(weekCell(absences, 3, weeks[1])).toBeNull()
    const people = [{ id: 1 }, { id: 2 }, { id: 3 }, { id: 4 }]
    expect(plannedCount(people, absences, '2027-06-14', '2027-08-20')).toEqual({ planned: 2, total: 4 })
  })
})
