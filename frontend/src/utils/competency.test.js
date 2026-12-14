import { describe, expect, it } from 'vitest'
import {
  activeCourses,
  countMoves,
  filledRows,
  groupRows,
  isMove,
  movesText,
  planChange,
  planResult,
  recalcRow,
  buildIndex,
  courseStatus,
  describePlan,
  expectedLevel,
  indentText,
  keyCompetencyConflict,
  parseOutline,
  parsePriority,
  pathText,
  planOutline,
  searchTree,
  similarity,
  treeToText,
  vulnerabilityText,
  matrixCellText,
  levelsText,
  coursesFor,
} from './competency.js'

const nodes = [
  { id: 1, parentId: null, title: 'Systemutvecklare', priority: null, sortOrder: 1 },
  { id: 2, parentId: 1, title: 'Frontend', priority: null, sortOrder: 1, isKeyCompetency: true },
  { id: 3, parentId: 2, title: 'HTML', priority: 'Hog', sortOrder: 1 },
  { id: 4, parentId: 2, title: 'CSS', priority: null, sortOrder: 2 },
  { id: 5, parentId: 1, title: 'Backend', priority: 'Medel', sortOrder: 2 },
  { id: 6, parentId: 5, title: 'Databas', priority: null, sortOrder: 1 },
]
const index = buildIndex(nodes)

describe('prioriteter', () => {
  it('tolkar nya och gamla prioriteter', () => {
    expect(parsePriority('Hög')).toBe('Hog')
    expect(parsePriority('1')).toBe('Hog')
    expect(parsePriority('2')).toBe('Medel')
    expect(parsePriority('låg')).toBe('Lag')
    expect(parsePriority('Ingen')).toBe('Ingen')
    expect(parsePriority('')).toBe(null)
    expect(parsePriority('kanske')).toBe(undefined)
  })
  it('ger förväntad nivå som i Excel', () => {
    expect(expectedLevel('Hog')).toBe('4–5')
    expect(expectedLevel('Lag')).toBe('1–2')
    expect(expectedLevel(null)).toBe(null)
  })
})

describe('parseOutline', () => {
  it('tolkar indrag, punkter och prioriteter', () => {
    const [root] = parseOutline('Rot\n  - [Hög] A\n    [2] A1\n  * (låg) B\n\n  3. [Ingen] C\n')
    expect(root.title).toBe('Rot')
    expect(root.children.map((c) => [c.title, c.priority])).toEqual([
      ['A', 'Hog'],
      ['B', 'Lag'],
      ['C', 'Ingen'],
    ])
    expect(root.children[0].children[0]).toMatchObject({ title: 'A1', priority: 'Medel', line: 3 })
  })
  it('säger vilken rad som är för lång', () => {
    expect(() => parseOutline(`Rot\n  ${'x'.repeat(201)}`)).toThrow('Rad 2')
  })
})

describe('trädet', () => {
  it('skriver trädet som text och tillbaka', () => {
    const text = treeToText(index, 1)
    expect(text).toBe('Systemutvecklare\n  Frontend\n    [Hög] HTML\n    CSS\n  [Medel] Backend\n    Databas\n')
    expect(planOutline(index, 1, text).unchanged).toBe(true)
  })
  it('visar sökvägen och hittar sökträffar', () => {
    expect(pathText(index, 3)).toBe('Systemutvecklare › Frontend › HTML')
    const { matches, open } = searchTree(index, 1, 'css')
    expect(matches).toEqual([4])
    expect([...open]).toEqual([1, 2])
  })
  it('säger när ett område inte kan bli nyckelkompetens', () => {
    expect(keyCompetencyConflict(index, 3)).toContain('Frontend')
    expect(keyCompetencyConflict(index, 1)).toContain('Frontend')
    expect(keyCompetencyConflict(index, 6)).toBe(null)
  })
})

describe('Kod-vyns diff', () => {
  it('känner igen nya, namnbyten och nya prioriteter', () => {
    const plan = planOutline(
      index,
      1,
      'Systemutvecklare\n  Frontend\n    [Hög] HTML\n    [Låg] CSS\n    Databaser\n  Backend\n    API:er\n',
    )
    // Databas finns inte kvar under Backend, och API:er är den enda nya raden där: den räknas som ett namnbyte.
    expect(plan.renamed.map((i) => [i.key, i.title])).toEqual([['6', 'API:er']])
    expect(plan.created.map((i) => i.title)).toEqual(['Databaser'])
    expect(plan.deleted).toEqual([])
    expect(plan.reprioritized.map((i) => i.title)).toEqual(['CSS', 'Backend'])
    expect(plan.nodes[4]).toEqual({ key: 'n1', parentKey: '2', title: 'Databaser', priority: null })
    expect(describePlan(plan)).toBe('1 nytt · 1 nytt namn · 2 nya prioriteter')
  })
  it('behåller id vid namnbyte under samma förälder och vid flytt', () => {
    const plan = planOutline(index, 1, 'Systemutvecklare\n  Frontend\n    [Hög] HTML5\n    CSS\n    Databas\n  [Medel] Backend\n')
    expect(plan.renamed.map((i) => [i.key, i.title])).toEqual([['3', 'HTML5']])
    expect(plan.moved.map((i) => [i.key, i.title])).toEqual([['6', 'Databas']])
    expect(plan.deleted).toEqual([])
    expect(describePlan(plan)).toBe('1 nytt namn · 1 flyttat')
  })
  it('tar bort det som inte finns med', () => {
    const plan = planOutline(index, 1, 'Systemutvecklare\n  Frontend\n    [Hög] HTML\n    CSS\n')
    expect(plan.deleted.map((n) => n.title)).toEqual(['Backend', 'Databas'])
  })
  it('kräver ett träd med en rot', () => {
    expect(() => planOutline(index, 1, '')).toThrow('tom')
    expect(() => planOutline(index, 1, 'A\nB')).toThrow('Rad 2')
  })
  it('jämför namn', () => {
    expect(similarity('Databas', 'databas')).toBe(1)
    expect(similarity('HTML', 'HTML5')).toBeGreaterThan(0.5)
  })
  it('drar in och ut rader', () => {
    expect(indentText('A\nB\n', 2, 2, false)).toEqual({ value: 'A\n  B\n', start: 4, end: 4 })
    expect(indentText('A\n  B\n', 5, 5, true)).toEqual({ value: 'A\nB\n', start: 3, end: 3 })
    expect(indentText('A\nB\nC', 0, 5, false).value).toBe('  A\n  B\n  C')
    expect(indentText('A', 0, 0, true)).toBe(null)
  })
})

describe('kurser', () => {
  const now = new Date('2027-01-20T12:00:00')
  const courses = [
    { id: 1, nodeId: 3, start: '2027-01-25T13:00:00', end: '2027-01-25T15:00:00' },
    { id: 2, nodeId: 3, start: '2027-01-20T11:00:00', end: '2027-01-20T13:00:00' },
    { id: 3, nodeId: 4, start: '2027-01-02T09:00:00' },
  ]
  it('vet vad som pågår, kommer och har varit', () => {
    expect(courseStatus(courses[0], now)).toBe('upcoming')
    expect(courseStatus(courses[1], now)).toBe('live')
    expect(courseStatus(courses[2], now)).toBe('past')
    expect(activeCourses(courses, [3, 4], now).map((c) => c.id)).toEqual([2, 1])
  })
})

describe('kalenderfil', () => {
  it('skriver kursen som .ics med escapade tecken', async () => {
    const { courseIcs } = await import('./competency.js')
    const ics = courseIcs({ id: 7, title: 'Generics, del 1', start: '2027-02-03T12:00:00Z', teacherName: 'Extern', url: 'https://teams.microsoft.com/x' })
    expect(ics).toContain('DTSTART:20270203T120000Z')
    expect(ics).toContain('DTEND:20270203T130000Z')
    expect(ics).toContain('SUMMARY:Generics\\, del 1')
    expect(ics).toContain('Kursledare: Extern')
  })
})

describe('kompetensplaner (samma fall som backend)', () => {
  it('förändringen räknas från Nu och Mål', () => {
    const cases = [
      [2, 2, 'Ingen förändring'],
      [2, 3, 'Liten ökad kunskap'],
      [1, 3, 'Medel ökad kunskap'],
      [0, 5, 'Stor ökad kunskap'],
      [4, 3, 'Liten nedtrappning'],
      [4, 2, 'Medel nedtrappning'],
      [5, 0, 'Stor nedtrappning'],
      [null, 3, null],
      [3, null, null],
    ]
    for (const [now, target, expected] of cases) {
      expect(planChange(now, target)).toBe(expected)
      expect(isMove(now, target)).toBe(expected !== null && expected !== 'Ingen förändring')
    }
  })

  it('förra målet blir Uppnått, Delvis eller Inte uppnått', () => {
    const cases = [
      [2, 4, 4, 'Uppnått'],
      [2, 4, 5, 'Uppnått'],
      [2, 4, 3, 'Delvis'],
      [2, 4, 2, 'Inte uppnått'],
      [2, 4, 1, 'Inte uppnått'],
      [4, 2, 2, 'Uppnått'],
      [4, 2, 3, 'Delvis'],
      [4, 2, 4, 'Inte uppnått'],
      [3, 3, 3, null],
      [null, 3, 3, 'Uppnått'],
      [null, 3, 2, 'Inte uppnått'],
      [2, null, 3, null],
      [2, 4, null, null],
    ]
    for (const [pn, pt, now, expected] of cases) expect(planResult(pn, pt, now)).toBe(expected)
  })

  it('räknar förflyttningar och grupperar raderna', () => {
    const rows = [
      { group: 'Kärnkompetens', current: 2, target: 3 },
      { group: 'Kärnkompetens', current: 3, target: 3 },
      { group: 'Breddkompetens', current: 1, target: 0 },
      { group: 'Egna rader', current: null, target: 2 },
    ]
    expect(countMoves(rows)).toBe(2)
    expect(filledRows(rows)).toBe(4)
    expect(groupRows(rows).map((g) => [g.group, g.rows.length])).toEqual([
      ['Kärnkompetens', 2],
      ['Breddkompetens', 1],
      ['Egna rader', 1],
    ])
    expect(movesText(4, 3)).toEqual({ text: '4 förflyttningar · rekommenderat 1–3', over: true })
    expect(movesText(1, 3)).toEqual({ text: '1 förflyttning · rekommenderat 1–3', over: false })
  })

  it('räknar om en rad', () => {
    const row = recalcRow({ current: 3, target: 4, previousCurrent: 2, previousTarget: 4 })
    expect(row).toMatchObject({ change: 'Liten ökad kunskap', isMove: true, result: 'Delvis' })
  })
})

describe('översikten (v1.21, samma texter som backend)', () => {
  const p = (name) => ({ name })
  it('beskriver en sårbarhet', () => {
    expect(vulnerabilityText({ now: [p('Erik')], after: [], leaving: [p('Erik')] })).toBe('Bara Erik på 4 eller mer, och Erik vill trappa ned')
    expect(vulnerabilityText({ now: [], after: [], leaving: [] })).toBe('Ingen på 4 eller mer')
    expect(vulnerabilityText({ now: [p('Erik')], after: [p('Erik'), p('Bo')], leaving: [] })).toBe('Bara Erik på 4 eller mer, efter förflyttningarna 2')
  })
  it('skriver matrisens celler', () => {
    expect(matrixCellText({ current: 3, target: 4 })).toBe('3 → 4')
    expect(matrixCellText({ current: 3, target: 3 })).toBe('3')
    expect(matrixCellText({ current: null, target: 2 })).toBe('2')
    expect(matrixCellText(null)).toBe('')
  })
  it('döljer nivåerna under tre svar', () => {
    expect(levelsText({ answers: 2, counts: null, raise: null })).toBe('Färre än 3 svar')
    expect(levelsText({ answers: 0, counts: null })).toBe('Inga svar än')
    expect(levelsText({ answers: 3, counts: [0, 1, 2, 0, 0, 0], raise: 2 })).toBe('1 på nivå 1, 2 på nivå 2 · 2 vill höja sig')
  })
  it('hittar kommande kurser på området och under det', () => {
    const index = buildIndex([
      { id: 1, parentId: null, title: 'Rot', sortOrder: 1 },
      { id: 2, parentId: 1, title: 'Frontend', sortOrder: 1 },
      { id: 3, parentId: 2, title: 'Vue', sortOrder: 1 },
      { id: 4, parentId: 1, title: 'Backend', sortOrder: 2 },
    ])
    const now = new Date('2027-02-01T10:00:00Z')
    const courses = [
      { id: 1, nodeId: 3, start: '2027-03-01T09:00:00Z', end: '2027-03-01T11:00:00Z' },
      { id: 2, nodeId: 2, start: '2027-01-01T09:00:00Z', end: '2027-01-01T11:00:00Z' },
      { id: 3, nodeId: 4, start: '2027-03-01T09:00:00Z' },
    ]
    expect(coursesFor(index, courses, 2, now).map((c) => c.id)).toEqual([1])
    expect(coursesFor(index, courses, null, now)).toEqual([])
  })
})
