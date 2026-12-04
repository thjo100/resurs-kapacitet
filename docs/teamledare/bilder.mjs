// Skärmbilder till PDF:en, tagna i demoläget (frontend/dist-demo) med påhittad exempeldata.
// Varje bild får en lista med markeringar (siffror i bilden) som sparas i bilder.json.
import { createRequire } from 'node:module'
import { writeFileSync, existsSync, mkdirSync } from 'node:fs'
import { join } from 'node:path'

const require = createRequire(import.meta.url)
const { chromium } = require('playwright')

// Ett fast datum så att "kommande månader" har data i demoplanen (demodatan gäller innevarande år).
const DATUM = '2026-09-14T09:12:00'
const BRED = 1440
const MENY = 224 // sidomenyns bredd i px

// Markering: n = siffran i bilden, loc = elementet, box = rita en ram runt elementet.
const m = (n, loc, opt = {}) => ({ n, loc, ...opt })

// Ett kort (card) med en viss rubrik.
const kort = (p, rubrik) => p.locator('.card').filter({ has: p.getByRole('heading', { name: rubrik, exact: true }) })
// Detaljbilder visar bara innehållet: utan sidomenyn och toppmenyn.
const INNEHALL = { x: MENY, y: 52 }

const BILDER = [
  {
    namn: 'oversikt',
    till: '/',
    hojd: 1040,
    markeringar: [
      m(1, (p) => p.locator('.kpis'), { box: true }),
      m(2, (p) => p.locator('section.tech'), { box: true }),
      m(3, (p) => p.locator('.chart-card'), { box: true }),
      m(4, (p) => kort(p, 'Att hålla koll på'), { box: true }),
      m(5, (p) => p.locator('.topbar .year'), { box: true }),
      m(6, (p) => p.locator('.topbar').getByPlaceholder(/Sök personer/), { box: true }),
      m(7, (p) => p.locator('.sidebar nav, aside nav, nav').first(), { box: true }),
    ],
  },
  {
    namn: 'planering',
    till: '/planering',
    hojd: 812,
    klipp: INNEHALL,
    forbered: async (p) => {
      // Dölj backloggen så att hela året syns, fäll ut Kalle Anka och markera en cell.
      await p.getByRole('button', { name: 'Backlogg', exact: true }).click()
      await p.waitForTimeout(400)
      await p.locator('.res-row', { hasText: 'Kalle Anka' }).locator('.res-toggle').click()
      await p.waitForTimeout(500)
      await p.locator('.asg-row').first().locator('.hc').nth(8).click()
      await p.waitForTimeout(300)
      await p.evaluate(() => document.querySelectorAll('*').forEach((e) => e.scrollLeft > 0 && (e.scrollLeft = 0)))
      await p.waitForTimeout(300)
    },
    markeringar: [
      m(1, (p) => p.locator('.team-row').first(), { box: true }),
      m(2, (p) => p.locator('.res-row', { hasText: 'Kalle Anka' }), { box: true }),
      m(3, (p) => p.locator('.asg-row').first(), { box: true }),
      m(4, (p) => p.locator('.distbar'), { box: true }),
      m(5, (p) => p.getByRole('group', { name: 'Visa som' }), { box: true }),
      m(6, (p) => p.getByRole('group', { name: 'Filtrera på team' }), { box: true }),
      m(7, (p) => p.getByRole('group', { name: 'Ångra och gör om' }), { box: true }),
    ],
  },
  {
    namn: 'backlogg',
    till: '/backlogg',
    hojd: 720,
    klipp: INNEHALL,
    // Global .cover (personsidornas omslag) krockar med rutan i Räcker kapaciteten? – visa rutan som den är tänkt.
    css: '.side .cover { background: none !important; }',
    markeringar: [
      m(1, (p) => p.locator('.card.main').locator('.bcard, .backlog-card, article, li').first(), { box: true }),
      m(2, (p) => p.getByRole('button', { name: 'Tilldela' }).first(), { box: true }),
      m(3, (p) => p.locator('.card.main select').first(), { box: true }),
      m(4, (p) => p.locator('aside.side'), { box: true }),
    ],
  },
  {
    namn: 'tilldela',
    till: '/backlogg',
    hojd: 900,
    forbered: async (p) => {
      await p.getByRole('button', { name: 'Tilldela' }).first().click()
      await p.waitForTimeout(700)
      // Välj en person med ledig tid så att förhandsvisningen syns.
      const sel = p.locator('.backdrop select').filter({ has: p.locator('option', { hasText: 'Välj resurs' }) })
      const varde = await sel.locator('option', { hasText: 'Mohammed Ali' }).getAttribute('value')
      await sel.selectOption(varde)
      await p.waitForTimeout(500)
    },
    element: (p) => p.locator('.backdrop .panel').first(),
    markeringar: [],
  },
  {
    namn: 'uppdrag',
    till: '/uppdrag',
    hojd: 720,
    klipp: INNEHALL,
    markeringar: [
      m(1, (p) => p.locator('.asg-grid .team-row').first(), { box: true }),
      m(2, (p) => p.locator('.a-row').first().locator('.a-info'), { box: true }),
      m(3, (p) => p.locator('.a-row').first().locator('.tc').first(), { box: true }),
      m(4, (p) => p.locator('.a-row').first().locator('.kv'), { box: true }),
      m(5, (p) => p.getByRole('group', { name: 'Filtrera på status' }), { box: true }),
      m(6, (p) => p.getByRole('group', { name: 'Visa uppdragen' }), { box: true }),
    ],
  },
  {
    namn: 'teamsida',
    till: '/team/plattform',
    hojd: 1420,
    klipp: INNEHALL,
    markeringar: [
      m(1, (p) => p.locator('section.hero'), { box: true }),
      m(2, (p) => kort(p, 'Om oss'), { box: true }),
      m(3, (p) => kort(p, /^Medlemmar/), { box: true }),
      m(4, (p) => kort(p, 'Länkar'), { box: true }),
      m(5, (p) => kort(p, 'Så beställer du arbete av oss'), { box: true }),
      m(6, (p) => kort(p, 'Uppdrag vi arbetar med'), { box: true }),
      m(7, (p) => p.locator('.hero-actions'), { box: true }),
      m(8, (p) => kort(p, 'Applikationer vi förvaltar'), { box: true }),
    ],
  },
  {
    namn: 'utvecklare',
    till: '/utvecklare',
    hojd: 900,
    klipp: { ...INNEHALL, height: 420 },
    markeringar: [
      m(1, (p) => p.locator('.filters'), { box: true }),
      m(2, (p) => p.locator('.pc-head').first(), { box: true }),
      m(3, (p) => p.locator('.occ-row').first(), { box: true }),
    ],
  },
  {
    namn: 'person',
    till: '/person/kalle-anka',
    hojd: 830,
    klipp: INNEHALL,
    markeringar: [
      m(4, (p) => p.locator('.profile-head'), { box: true }),
      m(5, (p) => kort(p, 'Om mig'), { box: true }),
      m(6, (p) => p.locator('section.card').filter({ has: p.locator('.tc') }).first(), { box: true }),
      m(7, (p) => kort(p, 'Kompetenser'), { box: true }),
      m(8, (p) => kort(p, 'Länkar'), { box: true }),
    ],
  },
  {
    namn: 'applikationer',
    till: '/applikationer',
    hojd: 860,
    klipp: INNEHALL,
    markeringar: [
      m(1, (p) => p.locator('.filters'), { box: true }),
      m(2, (p) => p.getByText('Bara teknik som behöver uppgraderas'), { box: true }),
      m(3, (p) => p.locator('tbody tr').nth(1).locator('td').nth(3), { box: true }),
      m(4, (p) => p.locator('tbody tr').first().locator('td').nth(4), { box: true }),
      m(5, (p) => p.locator('.lc-legend'), { box: true }),
    ],
  },
  {
    namn: 'applikation',
    till: '/applikationer/arendehantering',
    hojd: 940,
    klipp: INNEHALL,
    markeringar: [
      m(1, (p) => p.locator('.notice').first(), { box: true }),
      m(2, (p) => kort(p, 'Uppdrag och tidkoder'), { box: true }),
      m(3, (p) => kort(p, 'Kontaktpersoner'), { box: true }),
      m(4, (p) => kort(p, 'Teknik'), { box: true }),
      m(5, (p) => p.locator('.hero-actions'), { box: true }),
    ],
  },
  {
    namn: 'sok',
    till: '/sok?q=71420',
    hojd: 760,
    klipp: { ...INNEHALL, width: 820, height: 600 },
    markeringar: [],
  },
  {
    namn: 'mobil',
    till: '/team/plattform',
    bredd: 390,
    hojd: 844,
    markeringar: [],
  },
  {
    namn: 'morkt',
    till: '/',
    hojd: 900,
    tema: 'dark',
    markeringar: [],
  },
  {
    namn: 'andringar',
    till: '/andringar',
    hojd: 600,
    klipp: { ...INNEHALL, width: 980, height: 400 },
    // Några ändringar som planerare, så att loggen har innehåll.
    forbered: async (p) => {
      await go(p, '/planering')
      const rad = p.locator('.res-row', { hasText: 'Johan Ek' })
      await rad.locator('.res-toggle').click()
      await p.waitForTimeout(500)
      const cell = p.locator('.res', { hasText: 'Johan Ek' }).locator('.asg-row').first().locator('.hc').nth(9)
      await cell.click()
      await p.keyboard.type('80')
      await p.keyboard.press('Tab')
      await p.keyboard.type('80')
      await p.keyboard.press('Enter')
      await p.waitForTimeout(1500)
      await go(p, '/andringar')
    },
    markeringar: [],
  },
]

async function go(page, to) {
  await page.evaluate((to) => document.querySelector('#app').__vue_app__.config.globalProperties.$router.push(to), to)
  await page.waitForTimeout(900)
}

export async function taBilder(demoFil, utKatalog, bara = []) {
  if (!existsSync(demoFil)) throw new Error(`Hittar inte ${demoFil}. Kör först: cd frontend && npm run build:demo`)
  mkdirSync(utKatalog, { recursive: true })
  const browser = await chromium.launch()
  const resultat = {}
  try {
    const ctx = await browser.newContext({ viewport: { width: BRED, height: 900 }, deviceScaleFactor: 2, locale: 'sv-SE' })
    const page = await ctx.newPage()
    await page.clock.setFixedTime(new Date(DATUM))
    await page.goto('file://' + demoFil)
    await page.waitForTimeout(1200)
    // Logga in som planerare så att knapparna för att ändra syns.
    await go(page, '/logga-in')
    await page.getByLabel('Användarnamn').fill('planerare')
    await page.getByLabel('Lösenord').fill('planerare')
    await page.getByRole('button', { name: 'Logga in' }).click()
    await page.waitForTimeout(1000)
    // Inga toaster eller dialoger i bilderna.
    await page.addStyleTag({ content: '.toasts, .toast-stack, [class*="toast"] { display: none !important; }' })

    for (const b of BILDER) {
      if (bara.length && !bara.includes(b.namn)) continue
      const bredd = b.bredd ?? BRED
      await page.setViewportSize({ width: bredd, height: b.hojd ?? 900 })
      if (b.tema) await page.evaluate((t) => document.documentElement.setAttribute('data-theme', t), b.tema)
      await go(page, b.till)
      await page.keyboard.press('Escape')
      const css = b.css ? await page.addStyleTag({ content: b.css }) : null
      if (b.forbered) await b.forbered(page)
      let klipp = { x: 0, y: 0, ...b.klipp }
      klipp.width = b.klipp?.width ?? bredd - klipp.x
      klipp.height = b.klipp?.height ?? (b.hojd ?? 900) - klipp.y
      if (b.element) {
        const e = await b.element(page).boundingBox()
        klipp = { x: Math.max(0, e.x - 1), y: Math.max(0, e.y - 1), width: e.width + 2, height: e.height + 2 }
      }
      const markeringar = []
      for (const mk of b.markeringar ?? []) {
        const box = await mk.loc(page).first().boundingBox().catch(() => null)
        if (!box) {
          console.warn(`  ! ${b.namn}: hittar inte markering ${mk.n}`)
          continue
        }
        markeringar.push({
          n: mk.n,
          box: !!mk.box,
          x: ((box.x - klipp.x) / klipp.width) * 100,
          y: ((box.y - klipp.y) / klipp.height) * 100,
          w: (box.width / klipp.width) * 100,
          h: (box.height / klipp.height) * 100,
          sida: mk.sida,
        })
      }
      const fil = join(utKatalog, `${b.namn}.jpg`)
      await page.screenshot({ path: fil, type: 'jpeg', quality: 86, clip: klipp })
      resultat[b.namn] = { fil: `${b.namn}.jpg`, bredd: klipp.width, hojd: klipp.height, markeringar }
      if (b.tema) await page.evaluate(() => document.documentElement.setAttribute('data-theme', 'light'))
      if (css) await css.evaluate((e) => e.remove())
      if (b.element) await page.keyboard.press('Escape')
      console.log(`  bild ${b.namn} (${markeringar.length} markeringar)`)
    }
  } finally {
    await browser.close()
  }
  const jsonFil = join(utKatalog, 'bilder.json')
  const tidigare = bara.length && existsSync(jsonFil) ? JSON.parse(await import('node:fs').then((fs) => fs.readFileSync(jsonFil, 'utf8'))) : {}
  writeFileSync(jsonFil, JSON.stringify({ ...tidigare, ...resultat }, null, 2))
  return resultat
}
