import { describe, expect, it } from 'vitest'
import {
  distinctPairs,
  buildSkillIndex,
  cleanSkillName,
  findSkill,
  groupByMatrix,
  groupPersonSkills,
  groupSkills,
  placeText,
  skillPlaces,
  isSimilarKey,
  searchSkills,
  similarSkills,
  skillKey,
  splitSkills,
  topSkills,
} from './skills.js'

const catalog = [
  { id: 1, name: 'Vue', category: 'Ramverk', aliases: ['Vue.js'], people: 7 },
  { id: 2, name: 'TypeScript', category: 'Språk', aliases: ['TS'], people: 4 },
  { id: 3, name: 'TypeScript 5', category: null, aliases: [], people: 1 },
  { id: 4, name: 'Azure DevOps', category: 'Plattform och moln', aliases: [], people: 3 },
  { id: 5, name: 'Azure', category: 'Plattform och moln', aliases: [], people: 5 },
  { id: 6, name: 'Agnular', category: null, aliases: [], people: 1, total: 1 },
  { id: 7, name: 'Angular', category: 'Ramverk', aliases: [], people: 2, total: 3 },
  { id: 8, name: 'Java', category: 'Språk', aliases: [], people: 2 },
  { id: 9, name: 'JavaScript', category: 'Språk', aliases: [], people: 6 },
  { id: 10, name: 'Lean', category: 'Ledarskap', aliases: [], people: 1 },
]

describe('Kompetenskatalogen', () => {
  it('jämför på samma nyckel som backend', () => {
    expect(skillKey('Vue.js')).toBe('vuejs')
    expect(skillKey('VueJS')).toBe('vuejs')
    expect(skillKey('vue js')).toBe('vuejs')
    expect(skillKey('  Spring_Boot ')).toBe('springboot')
    expect(skillKey('.NET')).toBe('net')
    expect(skillKey('C#')).toBe('c#')
    expect(cleanSkillName('  Spring   Boot ')).toBe('Spring Boot')
    expect(cleanSkillName(' - . ')).toBeNull()
    expect(splitSkills('Vue, React;\n .NET ,, ...')).toEqual(['Vue', 'React', '.NET'])
  })

  it('hittar kompetensen på namn och andra stavningar', () => {
    const index = buildSkillIndex(catalog)
    expect(findSkill(index, 'vuejs').name).toBe('Vue')
    expect(findSkill(index, 'ts').name).toBe('TypeScript')
    expect(findSkill(index, 'Blazor')).toBeNull()
  })

  it('söker: samma nyckel, början av namnet, början av ett ord, del av namnet – vanligast först', () => {
    const names = (q, opts) => searchSkills(catalog, q, opts).map((h) => h.skill.name)
    expect(names('azure')).toEqual(['Azure', 'Azure DevOps'])
    expect(names('devops')).toEqual(['Azure DevOps'])
    expect(names('java')).toEqual(['Java', 'JavaScript'])
    expect(names('script')).toEqual(['JavaScript', 'TypeScript', 'TypeScript 5'])
    expect(names('vuejs')).toEqual(['Vue'])
    expect(searchSkills(catalog, 'vue.j')[0].via).toBe('Vue.js')
    expect(names('azure', { exclude: ['AZURE'] })).toEqual(['Azure DevOps'])
    expect(names(' . ')).toEqual([])
    expect(names('re')).toEqual([])
    expect(names('ure')).toEqual(['Azure', 'Azure DevOps'])
  })

  it('grupperar på kategori i förslagslistans ordning, utan kategori sist', () => {
    const groups = groupSkills(catalog)
    expect(groups.map((g) => g.category)).toEqual(['Språk', 'Ramverk', 'Plattform och moln', 'Ledarskap', 'Utan kategori'])
    expect(groups[0].skills.map((s) => s.name)).toEqual(['JavaScript', 'TypeScript', 'Java'])
    expect(groupSkills(catalog, 'vuejs').map((g) => g.category)).toEqual(['Ramverk'])
  })

  it('räknar de vanligaste kompetenserna bland personerna', () => {
    const people = [{ skills: ['Vue', 'C#'] }, { skills: ['Vue', '.NET'] }, { skills: ['C#', 'Vue'] }, { skills: [] }]
    expect(topSkills(people, 2)).toEqual([
      { name: 'Vue', count: 3 },
      { name: 'C#', count: 2 },
    ])
    expect(topSkills(people, 12, ['vue']).map((s) => s.name)).toEqual(['C#', '.NET'])
  })

  it('hittar liknande namn: version efter, js efter och stavfel', () => {
    expect(isSimilarKey('typescript', 'typescript5')).toBe(true)
    expect(isSimilarKey('node', 'nodejs')).toBe(true)
    expect(isSimilarKey('angular', 'agnular')).toBe(true)
    expect(isSimilarKey('java', 'javascript')).toBe(false)
    expect(isSimilarKey('azure', 'azuredevops')).toBe(false)
    expect(isSimilarKey('c#', 'c++')).toBe(false)
    const pairs = similarSkills(catalog).map((p) => `${p.merge.name} → ${p.keep.name}`)
    expect(pairs).toEqual(['Agnular → Angular', 'TypeScript 5 → TypeScript'])
  })

  it('hoppar över par som markerats som olika och listar dem', () => {
    const marked = catalog.map((s) => (s.id === 2 ? { ...s, distinct: [3] } : s.id === 3 ? { ...s, distinct: [2] } : s))
    expect(similarSkills(marked).map((p) => p.merge.name)).toEqual(['Agnular'])
    expect(distinctPairs(marked).map((p) => `${p.a.name} | ${p.b.name}`)).toEqual(['TypeScript | TypeScript 5'])
    // Räcker att den ena har paret, och kompetenser som inte finns i listan hoppas över.
    const oneSided = catalog.map((s) => (s.id === 7 ? { ...s, distinct: [6, 99] } : s))
    expect(similarSkills(oneSided).map((p) => p.merge.name)).toEqual(['TypeScript 5'])
    expect(distinctPairs(oneSided).map((p) => `${p.a.name} | ${p.b.name}`)).toEqual(['Agnular | Angular'])
    expect(distinctPairs(null)).toEqual([])
  })
})

describe('kompetensmatrisen (v1.25)', () => {
  const node = (id, path, key, keyId, order) => ({ id, title: path.at(-1), path, key, keyId, order })
  const ramverk = node(10, ['Systemutvecklare', 'Frontend/klient', 'Ramverk'], 'Frontend/klient', 2, 3)
  const js = node(11, ['Systemutvecklare', 'Frontend/klient', 'JavaScript'], 'Frontend/klient', 2, 2)
  const csharp = node(1, ['Systemutvecklare', 'Grunder i C#'], 'Grunder i C#', 1, 1)
  const devops = node(20, ['Systemutvecklare', 'Stödtjänster', 'DevOps'], null, null, 9)
  const cat = [
    { id: 1, name: 'Vue', category: 'Ramverk', aliases: ['Vue.js'], people: 7, nodes: [ramverk] },
    { id: 2, name: 'React', category: 'Ramverk', aliases: [], people: 3, nodes: [ramverk] },
    { id: 3, name: 'TypeScript', category: 'Språk', aliases: [], people: 4, nodes: [js, ramverk] },
    { id: 4, name: '.NET', category: 'Plattform och moln', aliases: [], people: 9, nodes: [csharp] },
    { id: 5, name: 'Azure DevOps', category: null, aliases: [], people: 2, nodes: [devops] },
    { id: 6, name: 'Scrum', category: 'Metod', aliases: [], people: 2, nodes: [] },
  ]

  it('visar området utan roten när det finns ett träd', () => {
    expect(placeText(ramverk)).toBe('Frontend/klient › Ramverk')
    expect(placeText(ramverk, true)).toBe('Systemutvecklare › Frontend/klient › Ramverk')
    expect(placeText(node(9, ['Testare'], null, null, 1))).toBe('Testare')
    expect(skillPlaces(cat[2])).toBe('Frontend/klient › JavaScript, Frontend/klient › Ramverk')
    expect(skillPlaces(cat[5])).toBe('')
  })

  it('grupperar efter nyckelkompetens i trädets ordning', () => {
    const { groups, outside } = groupByMatrix(cat)
    expect(groups.map((g) => g.title)).toEqual(['Grunder i C#', 'Frontend/klient', 'Stödtjänster'])
    expect(groups[0].rows).toEqual([{ id: 1, title: '', order: 1, skills: [cat[3]] }])
    const fe = groups[1]
    expect(fe.isKey).toBe(true)
    expect(fe.rows.map((r) => [r.title, r.skills.map((s) => s.name)])).toEqual([
      ['JavaScript', ['TypeScript']],
      ['Ramverk', ['Vue', 'TypeScript', 'React']],
    ])
    expect(groups[2].isKey).toBe(false)
    expect(outside).toEqual([{ category: 'Metod', skills: [cat[5]] }])
  })

  it('filtrerar på namn och andra stavningar', () => {
    const { groups, outside } = groupByMatrix(cat, 'vue.js')
    expect(groups.map((g) => g.rows.flatMap((r) => r.skills.map((s) => s.name)))).toEqual([['Vue']])
    expect(outside).toEqual([])
  })

  it('tar med roten när det finns flera träd', () => {
    const testare = node(30, ['Testare', 'Testautomation'], 'Testautomation', 30, 20)
    const { groups } = groupByMatrix([...cat, { id: 7, name: 'Playwright', aliases: [], people: 1, nodes: [testare] }])
    expect(groups.map((g) => g.title)).toEqual([
      'Systemutvecklare › Grunder i C#',
      'Systemutvecklare › Frontend/klient',
      'Systemutvecklare › Stödtjänster',
      'Testare › Testautomation',
    ])
  })

  it('grupperar personens kompetenser och behåller ordningen', () => {
    expect(groupPersonSkills(['Vue', 'Scrum', '.NET', 'vue.js', 'TypeScript', 'Okänd'], cat)).toEqual([
      { title: 'Grunder i C#', skills: ['.NET'] },
      { title: 'Frontend/klient', skills: ['Vue', 'vue.js', 'TypeScript'] },
      { title: 'Övrigt', skills: ['Scrum', 'Okänd'] },
    ])
  })
})
