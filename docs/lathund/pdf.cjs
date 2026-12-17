// Skriver lathund.pdf och en PNG per sida för granskning.
const { launch } = require('./lib.cjs')
const path = require('path')
const fs = require('fs')
;(async () => {
  const b = await launch()
  const p = await b.newPage({ viewport: { width: 1123, height: 794 }, deviceScaleFactor: 1 })
  const warns = []
  p.on('console', (m) => warns.push(m.text()))
  p.on('pageerror', (e) => warns.push('FEL ' + e.message))
  await p.goto('file://' + path.resolve('lathund.html'))
  await p.waitForSelector('body[data-ready="1"]')
  await p.evaluate(() => document.fonts.ready)
  await p.waitForTimeout(500)
  // Kontrollera att inget går utanför sidan
  const over = await p.evaluate(() =>
    [...document.querySelectorAll('.page')].map((pg, i) => {
      const r = pg.getBoundingClientRect()
      let maxB = 0, maxR = 0
      pg.querySelectorAll('.content *').forEach((e) => {
        const q = e.getBoundingClientRect()
        if (q.width && q.height) (maxB = Math.max(maxB, q.bottom - r.top)), (maxR = Math.max(maxR, q.right - r.left))
      })
      return { i: i + 1, maxB: Math.round(maxB), maxR: Math.round(maxR) }
    }).filter((x) => x.maxB > 770 || x.maxR > 1105),
  )
  console.log('utanför:', JSON.stringify(over))
  console.log('varningar:', warns.join(' | '))
  fs.mkdirSync('pages', { recursive: true })
  const n = await p.locator('.page').count()
  for (let i = 0; i < n; i++) await p.locator('.page').nth(i).screenshot({ path: `pages/p${String(i + 1).padStart(2, '0')}.png` })
  await p.emulateMedia({ media: 'print' })
  await p.pdf({ path: 'lathund.pdf', format: 'A4', landscape: true, printBackground: true, preferCSSPageSize: true })
  await b.close()
  console.log('klar', n)
})()
