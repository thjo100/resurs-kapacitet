const { launch } = require('./lib.cjs')
const path = require('path')
;(async () => {
  const b = await launch()
  const p = await b.newPage({ viewport: { width: 1123, height: 794 } })
  await p.goto('file://' + path.resolve('lathund.html'))
  await p.waitForSelector('body[data-ready="1"]')
  const r = await p.evaluate(() => [...document.querySelectorAll('.page')].flatMap((pg, i) => {
    const R = pg.getBoundingClientRect()
    return [...pg.querySelectorAll('.content *')].filter(e => { const q = e.getBoundingClientRect(); return q.width && q.right - R.left > 1092 }).slice(0, 3).map(e => `${i + 1}: ${e.className || e.tagName} ${Math.round(e.getBoundingClientRect().right - R.left)} ${(e.textContent || '').slice(0, 30)}`)
  }))
  console.log(r.join('\n'))
  await b.close()
})()
