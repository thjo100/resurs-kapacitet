// Bygger PDF:en för teamledare.
//   1. Skärmbilder från demoläget (bilder.mjs) – kräver `npm run build:demo` i frontend.
//   2. Layout i underlag.html, som Chromium skriver ut till PDF.
//   3. Ifyllbara fält (pdf-lib) där mallen har rutor: .f (text), .cb (kryssruta), .rb (alternativ).
// Kör: node bygg.mjs            (allt)
//      node bygg.mjs --utan-bilder   (återanvänd skärmbilderna i .bygg/bilder)
import { createRequire } from 'node:module'
import { readFileSync, writeFileSync, mkdirSync, copyFileSync, existsSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { PDFDocument, PDFName, StandardFonts, rgb } from 'pdf-lib'
import { taBilder } from './bilder.mjs'

const require = createRequire(import.meta.url)
const { chromium } = require('playwright')

const HAR = dirname(fileURLToPath(import.meta.url))
const ROT = resolve(HAR, '../..')
const BYGG = join(HAR, '.bygg')
const UT = join(HAR, 'Resurs-och-Kapacitet-underlag-teamledare.pdf')
const DEMO = join(ROT, 'frontend/dist-demo/resurs-kapacitet-demo.html')

const args = process.argv.slice(2)
mkdirSync(join(BYGG, 'bilder'), { recursive: true })

// 1. Skärmbilder
if (!args.includes('--utan-bilder')) {
  console.log('Tar skärmbilder …')
  await taBilder(DEMO, join(BYGG, 'bilder'), args.filter((a) => !a.startsWith('--')))
}
const bilder = JSON.parse(readFileSync(join(BYGG, 'bilder/bilder.json'), 'utf8'))

// 2. Mallen med data: bilder, ikoner från appen och versionen från release notes.
const ikonKalla = readFileSync(join(ROT, 'frontend/src/components/Icon.vue'), 'utf8')
const ikoner = {}
for (const [, namn, d] of ikonKalla.matchAll(/^\s+'?([\w-]+)'?:\s*\n?\s*'([^']+)'/gm)) ikoner[namn] = d
const version = JSON.parse(readFileSync(join(ROT, 'backend/src/ResursKapacitet.Api/ReleaseNotes.json'), 'utf8'))[0].version
const mall = readFileSync(join(HAR, 'underlag.html'), 'utf8').replace(
  '/*DATA*/',
  `window.BILDER = ${JSON.stringify(bilder)}; window.IKONER = ${JSON.stringify(ikoner)}; window.VERSION = ${JSON.stringify(version)};`,
)
writeFileSync(join(BYGG, 'underlag.html'), mall)
copyFileSync(join(ROT, 'frontend/src/styles/tokens.css'), join(BYGG, 'tokens.css'))

console.log('Skriver ut PDF …')
const browser = await chromium.launch()
let pdfBytes, falt, varningar
try {
  const page = await browser.newPage({ viewport: { width: 1000, height: 1200 } })
  await page.emulateMedia({ media: 'print' })
  await page.goto('file://' + join(BYGG, 'underlag.html'))
  await page.waitForFunction(() => window.KLAR && [...document.images].every((i) => i.complete && i.naturalWidth > 0))
  await page.evaluate(() => document.fonts.ready)

  const res = await page.evaluate(() => {
    const mm = (px) => (px * 25.4) / 96
    const sidor = [...document.querySelectorAll('.page')]
    // Innehåll som går in i sidfoten eller utanför sidan.
    const varningar = []
    // Kontrollera synligt innehåll (inte det som klipps med flit, som skärmbilderna i små rutor).
    const delar = '.f, .cb, .rb, p, li, td, th, h1, h2, h3, label, figure, .ruta, .kort, .fraga, .app-block, .mer-kort, .tack'
    sidor.forEach((s, i) => {
      const sr = s.getBoundingClientRect()
      const fot = s.querySelector('.pf')?.getBoundingClientRect().top ?? sr.bottom
      let max = 0
      s.querySelectorAll(delar).forEach((e) => {
        if (e.closest('.pf, .bildyta, .skarm')) return
        max = Math.max(max, e.getBoundingClientRect().bottom)
      })
      if (max > fot - 2) varningar.push(`sida ${i + 1}: innehållet går ${mm(max - fot + 2).toFixed(1)} mm för långt`)
    })
    const falt = [...document.querySelectorAll('.f[data-f], .cb[data-cb], .rb[data-rb]')].map((e) => {
      const s = e.closest('.page')
      const r = e.getBoundingClientRect()
      const sr = s.getBoundingClientRect()
      const typ = e.classList.contains('f') ? (e.classList.contains('ml') ? 'ml' : 'text') : e.classList.contains('cb') ? 'kryss' : 'val'
      return {
        typ,
        namn: e.dataset.f || e.dataset.cb || e.dataset.rb,
        varde: e.dataset.v,
        sida: sidor.indexOf(s),
        x: mm(r.left - sr.left),
        y: mm(r.top - sr.top),
        w: mm(r.width),
        h: mm(r.height),
      }
    })
    return { varningar, falt }
  })
  falt = res.falt
  varningar = res.varningar
  pdfBytes = await page.pdf({ preferCSSPageSize: true, printBackground: true, tagged: true, outline: true })
  if (args.includes('--png')) await page.screenshot({ path: join(BYGG, 'forhandsvisning.png'), fullPage: true })
} finally {
  await browser.close()
}
for (const v of varningar) console.warn('  ! ' + v)

// 3. Ifyllbara fält
const pdf = await PDFDocument.load(pdfBytes)
const form = pdf.getForm()
const font = await pdf.embedFont(StandardFonts.Helvetica)
const sidor = pdf.getPages()
const pt = (mm) => (mm * 72) / 25.4
const TEXT = rgb(0.1, 0.11, 0.14)
const VIT = rgb(1, 1, 1)
const textFalt = new Map()
const valGrupper = new Map()
for (const f of falt) {
  const sida = sidor[f.sida]
  const inset = f.typ === 'kryss' || f.typ === 'val' ? 0.45 : 0.35
  const box = {
    x: pt(f.x + inset),
    y: sida.getHeight() - pt(f.y + f.h - inset),
    width: pt(f.w - 2 * inset),
    height: pt(f.h - 2 * inset),
    borderWidth: 0,
    backgroundColor: VIT,
    textColor: TEXT,
    font,
  }
  if (f.typ === 'text' || f.typ === 'ml') {
    let tf = textFalt.get(f.namn)
    if (!tf) {
      tf = form.createTextField(f.namn)
      if (f.typ === 'ml') tf.enableMultiline()
      textFalt.set(f.namn, tf)
    }
    tf.addToPage(sida, box)
    tf.setFontSize(f.typ === 'ml' ? 9 : f.h < 6.4 ? 8 : 9.5)
  } else if (f.typ === 'kryss') {
    form.createCheckBox(f.namn).addToPage(sida, box)
  } else {
    let rg = valGrupper.get(f.namn)
    if (!rg) valGrupper.set(f.namn, (rg = form.createRadioGroup(f.namn)))
    rg.addOptionToPage(f.varde, sida, box)
  }
}
form.updateFieldAppearances(font)
// Tabb-ordning rad för rad.
for (const s of sidor) s.node.set(PDFName.of('Tabs'), PDFName.of('R'))
pdf.setTitle('Resurs & Kapacitet – introduktion och underlag för teamledare')
pdf.setSubject('Introduktion till Resurs & Kapacitet och underlag att fylla i för varje team')
pdf.setAuthor('Resurs & Kapacitet')
pdf.setCreator('Resurs & Kapacitet ' + version)
pdf.setLanguage('sv-SE')
pdf.setKeywords(['resursplanering', 'kapacitet', 'teamledare'])
writeFileSync(UT, await pdf.save())
console.log(`Klart: ${UT} (${sidor.length} sidor, ${falt.length} fält, ${(readFileSync(UT).length / 1024 / 1024).toFixed(1)} MB)`)
