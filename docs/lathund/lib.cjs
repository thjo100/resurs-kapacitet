const { chromium } = require('playwright')
const DEMO = 'file://' + require('path').resolve(__dirname, '../../frontend/dist-demo/resurs-kapacitet-demo.html')
async function open(b, user, { width = 1280, height = 820, scale = 1, dark = false } = {}) {
  const ctx = await b.newContext({ viewport: { width, height }, deviceScaleFactor: scale, colorScheme: dark ? 'dark' : 'light', locale: 'sv-SE' })
  const p = await ctx.newPage()
  p.errors = []
  p.on('pageerror', (e) => p.errors.push(e.message))
  await p.goto(DEMO)
  await p.waitForTimeout(700)
  p.go = async (to, wait = 1100) => {
    await p.evaluate((t) => document.querySelector('#app').__vue_app__.config.globalProperties.$router.push(t), to)
    await p.waitForTimeout(wait)
  }
  if (user) {
    await p.go('/logga-in', 400)
    await p.fill('input[autocomplete="username"]', user)
    await p.fill('input[type="password"]', user)
    await p.keyboard.press('Enter')
    await p.waitForTimeout(900)
    // Stäng välkomstmeddelandet
    await p.evaluate(() => document.querySelectorAll('.toast button, [class*=toast] button').forEach((b) => b.click()))
    await p.waitForTimeout(300)
  }
  return { ctx, p }
}
const launch = () => chromium.launch({ args: ['--lang=sv-SE'], env: { ...process.env, LANG: 'sv_SE.UTF-8', LANGUAGE: 'sv' } })
module.exports = { chromium, open, launch }
