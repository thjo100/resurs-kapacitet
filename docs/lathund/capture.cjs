const { chromium, open, launch } = require('./lib.cjs')
const fs = require('fs')
const META = fs.existsSync('meta.json') ? JSON.parse(fs.readFileSync('meta.json')) : {}
const only = process.argv.slice(2)
const want = (n) => !only.length || only.some((o) => n.startsWith(o))
const H = 1300

async function box(p, t) {
  if (!t) return null
  if (Array.isArray(t)) {
    const bs = (await Promise.all(t.map((x) => box(p, x)))).filter(Boolean)
    if (!bs.length) return null
    const x = Math.min(...bs.map((b) => b.x)), y = Math.min(...bs.map((b) => b.y))
    return { x, y, width: Math.max(...bs.map((b) => b.x + b.width)) - x, height: Math.max(...bs.map((b) => b.y + b.height)) - y }
  }
  if (t.x != null) return t
  const l = t.first()
  if (!(await l.count())) return null
  return l.boundingBox()
}
async function hideFloating(p) {
  await p.evaluate(() => {
    document.querySelectorAll('.toast, [class*="toast"]').forEach((e) => (e.style.display = 'none'))
    for (const e of document.querySelectorAll('body *')) {
      const s = getComputedStyle(e)
      if ((s.position === 'sticky' || s.position === 'fixed') && !['TH', 'TD', 'TR', 'THEAD', 'TFOOT'].includes(e.tagName) && e.offsetWidth > 400 && e.getBoundingClientRect().top > 120 && !e.closest('[role=dialog],.modal,.drawer') && e.offsetHeight < 140) e.style.visibility = 'hidden'
    }
  })
}
/** Ta en bild av ett område och spara var målen ligger (i bildens koordinater, CSS-pixlar). */
async function fig(p, name, region, targets = {}, { pad = 12, scroll = true, top = 70, minY = 52 } = {}) {
  if (!want(name)) return
  try {
    if (scroll && region && !Array.isArray(region) && region.x == null) {
      await region.first().evaluate((el, top) => { const r = el.getBoundingClientRect(); if (getComputedStyle(el).position !== 'fixed') window.scrollBy(0, r.top - top) }, top)
      await p.waitForTimeout(250)
    }
    await hideFloating(p)
    let r = await box(p, region)
    if (!r) throw new Error('region saknas')
    const vw = p.viewportSize().width
    const x = Math.max(0, r.x - pad), y = Math.max(minY, r.y - pad)
    const clip = { x, y, width: Math.min(vw - x, r.width + pad * 2), height: Math.min(H - y, r.height + pad * 2 - (y - (r.y - pad))) }
    await p.screenshot({ path: `shots/${name}.png`, clip })
    const t = {}
    for (const [k, v] of Object.entries(targets)) {
      const b = await box(p, v)
      if (!b) { console.log(`  ! ${name}: målet ${k} saknas`); continue }
      t[k] = [b.x - clip.x, b.y - clip.y, b.width, b.height].map((n) => Math.round(n))
    }
    META[name] = { w: Math.round(clip.width), h: Math.round(clip.height), t }
    console.log('ok', name, META[name].w, 'x', META[name].h)
  } catch (e) {
    console.log('FEL', name, e.message.split('\n')[0])
  }
}
const txt = (p, s, o = {}) => p.getByText(s, { exact: true, ...o })
const card = (p, heading) => p.locator('section, .card').filter({ has: p.getByRole('heading', { name: heading, exact: true }) })

;(async () => {
  const b = await launch()
  const W = { width: 1280, height: H, scale: 2 }

  // ---------------- Kalle (Teammedlem) ----------------
  let { ctx, p } = await open(b, 'kalle', W)
  await p.go('/person/kalle-anka')
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'k-person', { x: 236, y: 96, width: 1036, height: 990 }, {
    komp: card(p, 'Kompetenser'),
    grupp: txt(p, 'Frontend/klient', { exact: false }).filter({ hasText: /^frontend\/klient$/i }),
    vue: card(p, 'Kompetenser').getByText('Vue', { exact: true }),
    plan: card(p, 'Kompetensplan'),
    fyll: p.getByRole('link', { name: 'Fyll i din plan' }).or(p.getByRole('button', { name: 'Fyll i din plan' })),
    redigera: p.getByRole('link', { name: /Redigera min sida/ }).or(p.getByRole('button', { name: /Redigera min sida/ })),
  }, { pad: 0, scroll: false })
  await fig(p, 'k-fakta', card(p, 'Fakta'), { fokus: txt(p, 'Fokusområden'), backend: card(p, 'Fakta').getByText('Backend', { exact: true }) })

  // Användarmenyn
  await p.go('/person/kalle-anka')
  await p.evaluate(() => window.scrollTo(0, 0))
  await p.locator('.user-btn').click(); await p.waitForTimeout(400)
  await fig(p, 'k-meny', { x: 1000, y: 52, width: 272, height: 260 }, {
    min: p.getByRole('link', { name: 'Min kompetensplan' }), roll: p.locator('.menu-head'),
  }, { pad: 0, scroll: false })
  await p.locator('.user-btn').click(); await p.waitForTimeout(400)

  // Redigera min sida: kompetenser
  await p.go('/person/kalle-anka/redigera')
  const kc = card(p, 'Kompetenser')
  await kc.first().evaluate((el) => window.scrollBy(0, el.getBoundingClientRect().top - 70))
  const inp = kc.locator('input').first()
  await inp.click(); await inp.type('node.js', { delay: 40 }); await p.waitForTimeout(700)
  const kb = await kc.first().boundingBox()
  await fig(p, 'k-edit-skriv', { x: kb.x, y: kb.y, width: kb.width, height: kb.height + 170 }, {
    ruta: inp, forslag: p.locator('[role=listbox], [role=option]').first(),
    sparas: p.getByText(/Sparas som/).first(), vanliga: kc.getByText('Vanliga i teamet'), chips: kc.locator('.chip, .tag').first(),
  }, { scroll: false })
  await inp.fill(''); await p.keyboard.press('Escape'); await p.waitForTimeout(300)
  await kc.getByText(/Bläddra bland alla/).click(); await p.waitForTimeout(700)
  await kc.first().evaluate((el) => window.scrollBy(0, el.getBoundingClientRect().top - 70)); await p.waitForTimeout(300)
  const kb2 = await kc.first().boundingBox()
  await fig(p, 'k-edit-bladdra', { x: kb2.x, y: kb2.y, width: kb2.width, height: 640 }, {
    bladdra: kc.getByText(/Bläddra bland alla/), grupp: kc.getByText(/Frontend\/klient/).first(), kategori: kc.getByRole('button', { name: /Kategori/ }),
  })
  await fig(p, 'k-edit-fokus', card(p, 'Fokusområden'), { val: card(p, 'Fokusområden').getByRole('button', { name: /Backend/ }), antal: card(p, 'Fokusområden').getByText('2 av 3') })

  // Utvecklare filtrerat på Vue
  await p.go('/utvecklare?kompetens=Vue', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'k-utvecklare', { x: 236, y: 52, width: 1036, height: 640 }, {
    filter: p.getByRole('button', { name: /Vue/ }).first(), kort: p.locator('.person-card, .card, article').filter({ hasText: 'Kalle Anka' }).last(),
  }, { pad: 0, scroll: false })

  // Kompetensmatrisen, karta
  await p.go('/kompetensmatris', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'm-karta', { x: 236, y: 60, width: 1036, height: 760 }, {
    lagen: p.getByRole('button', { name: 'Karta', exact: true }).or(p.getByRole('tab', { name: 'Karta' })),
    sok: p.getByPlaceholder(/Sök område/), lins: p.locator('.lens-pick select').first(), expandera: p.getByRole('button', { name: /Expandera alla/ }),
    remsa: p.locator('.strip-item').first(), prio: p.locator('.box .prio').first(),
    nyckel: p.locator('.box .keymark').first(), kursetikett: p.locator('.box .course-badge').first(),
    rot: p.locator('.box.d0').first(),
  }, { pad: 0, scroll: false })

  // Panelen för Frontend/klient
  await p.locator('.box .title', { hasText: 'Frontend/klient' }).first().click(); await p.waitForTimeout(800)
  const drawer = p.locator('[role=dialog]').last()
  await fig(p, 'm-panel', [drawer.locator('header, .head').first(), drawer.locator('section').last()], {
    prio: drawer.getByText('Prioritet', { exact: true }), nyckel: drawer.getByText('Nyckelkompetens', { exact: true }),
    kopplade: drawer.getByText('Kopplade kompetenser'), fokus: drawer.getByText('Fokusområde', { exact: true }),
    kurser: drawer.getByText('Kommande kurser'), under: drawer.getByText('Underområden'),
  }, { pad: 0, scroll: false, minY: 0 })
  await p.keyboard.press('Escape'); await p.waitForTimeout(400)

  // Kurspopup och Jag är intresserad
  await p.go('/kompetensmatris?kurs=1', 1500)
  const dlg = p.locator('[role=dialog]').last()
  await fig(p, 'm-kurs', dlg, {
    teams: dlg.getByText(/Anslut i Teams/), kalender: dlg.getByText(/Lägg till i kalender/), intresse: dlg.getByRole('button', { name: /Jag är intresserad/ }),
    antal: dlg.getByText(/intresserad/).first(), ledare: dlg.getByText(/Kursledare/),
  }, { pad: 0, scroll: false })
  await p.keyboard.press('Escape'); await p.waitForTimeout(300)

  // Linsen Behov och täckning
  await p.go('/kompetensmatris?lins=tackning', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'm-tackning', { x: 236, y: 140, width: 1036, height: 620 }, {
    lins: p.locator('.lens-pick select').first(), chip: p.locator('.lens-chip').first(), rod: p.locator('.lens-chip.thin').first(), hint: p.locator('.lens-hint'),
  }, { pad: 0, scroll: false })

  // Planen
  await p.go('/person/kalle-anka/kompetensplan', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  await p.getByRole('button', { name: 'Instruktion' }).click(); await p.waitForTimeout(500)
  const head = p.locator('.card, section').filter({ has: p.getByRole('heading', { name: /Kompetensplan 20/ }) }).first()
  await fig(p, 'pl-huvud', head, {
    status: head.getByText('Utkast', { exact: true }), sista: head.getByText(/Sista dag/), fyllda: head.getByText(/rader ifyllda/),
    forfl: head.getByText(/förflyttningar/), lamna: head.getByRole('button', { name: 'Lämna in' }), instr: head.getByRole('button', { name: 'Instruktion' }),
    skriv: head.getByRole('button', { name: /Skriv ut/ }),
  })
  await p.getByRole('button', { name: 'Instruktion' }).click(); await p.waitForTimeout(300)
  const rows = card(p, 'Nyckelkompetenser')
  await fig(p, 'pl-rader', rows, {
    nu: rows.locator('.c-level').nth(2), mal: rows.locator('.c-level').nth(3), prio: rows.locator('.c-prio').nth(1),
    dina: rows.getByText('Dina kompetenser:').first(), forandring: rows.locator('.c-change').nth(1), uppf: rows.locator('.c-follow').nth(1),
    hur: rows.getByText('Hur når jag dit?').first(), egen: rows.getByRole('button', { name: /Egen rad/ }), grupp: rows.getByText(/kärnkompetens/i).first(),
  })
  await rows.getByRole('button', { name: /Visa mer om Frontend\/klient/ }).click(); await p.waitForTimeout(700)
  const fe = rows.locator('.tr', { hasText: 'Frontend/klient' }).first()
  await fe.evaluate((el) => window.scrollBy(0, el.getBoundingClientRect().top - 70)); await p.waitForTimeout(300)
  const detail = [fe, rows.locator('.followups').first()]
  await fig(p, 'pl-detalj', detail, {
    status: rows.getByText('Status', { exact: true }).first(), datum: rows.getByText(/Uppföljning/).nth(1), hinder: rows.getByText(/står i vägen|hindra/i).first(),
    lara: rows.getByText('Så kan du lära dig').first(), logg: rows.getByText('Uppföljningslogg').first(),
  }, { scroll: false })
  const wishes = card(p, 'Önskemål')
  await fig(p, 'pl-onskemal', wishes, {
    mal: wishes.getByText('Nu (6 månader)'), roll: wishes.getByText('Roll jag vill utvecklas mot'), inte: wishes.getByText('Vill inte jobba med'),
    mer: wishes.getByText('Vill göra mer', { exact: true }), kurs: wishes.getByText('Kan hålla kurser i'), synlig: wishes.getByText(/Syns för dig/),
  })
  await card(p, 'Mina anteckningar').first().evaluate((el) => window.scrollBy(0, el.getBoundingClientRect().top - 70)); await p.waitForTimeout(300)
  await fig(p, 'pl-anteckningar', [card(p, 'Mina anteckningar'), card(p, 'Vem ser vad')], {
    bara: p.getByText(/Bara du ser detta/), vem: card(p, 'Vem ser vad'),
  })
  await p.evaluate(() => window.scrollTo(0, 0))
  await p.getByRole('button', { name: 'Lämna in' }).click(); await p.waitForTimeout(1200)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'pl-inlamnad', head, { status: head.getByText('Inlämnad', { exact: true }) })
  console.log('kalle', p.errors)
  await ctx.close()

  // ---------------- Pia (Planerare + Utbildningssamordnare) ----------------
  ;({ ctx, p } = await open(b, 'planerare', W))
  await p.go('/admin/kompetenser', 1300)
  await fig(p, 'a-kompetenser', { x: 236, y: 190, width: 1036, height: 480 }, {
    liknande: p.getByText('Liknande namn', { exact: true }), slaihop: p.getByRole('button', { name: /Slå ihop/ }).first(),
    omrade: p.getByText('Område i kompetensmatrisen', { exact: false }).first(), koppla: p.getByText(/Koppla till område/).first(),
    filter: p.locator('select').filter({ hasText: 'Alla områden' }),
  }, { pad: 0, scroll: false })

  await p.go('/kompetensmatris?lins=nivaer', 1500)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'm-nivaer', { x: 236, y: 140, width: 1036, height: 600 }, {
    lins: p.locator('.lens-pick select').first(), team: p.locator('.lens-pick select').nth(1), chip: p.locator('.lens-chip.levels').nth(1), hint: p.locator('.lens-hint'),
  }, { pad: 0, scroll: false })
  await p.locator('.box .title', { hasText: 'Frontend/klient' }).first().click(); await p.waitForTimeout(800)
  const dr2 = p.locator('[role=dialog]').last()
  await fig(p, 'm-nivaer-panel', [dr2.locator('header, .head').first(), dr2.locator('section').last()], { nivaer: dr2.getByText('Nivåer i planerna'), vilka: dr2.locator('section', { hasText: 'Nivåer i planerna' }).locator('li').first() }, { pad: 0, scroll: false, minY: 0 })
  await p.keyboard.press('Escape'); await p.waitForTimeout(400)

  await p.go('/kompetensmatris', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  const fbox = p.locator('.box', { hasText: 'Frontend/klient' }).first()
  await fbox.hover(); await p.waitForTimeout(400)
  await fig(p, 'm-redigera-ruta', fbox, { plus: fbox.locator('.actions button').nth(0), penna: fbox.locator('.actions button').nth(1), flytta: fbox.locator('.actions button').nth(2), ta: fbox.locator('.actions button').last() }, { pad: 40, scroll: false })
  await fbox.locator('.actions button').nth(1).click(); await p.waitForTimeout(800)
  const nd = p.locator('[role=dialog]').last()
  await fig(p, 'm-redigera-dialog', nd, {
    prio: nd.getByText('Prioritet', { exact: true }).first(), nyckel: nd.getByText(/Nyckelkompetens/).first(), typ: nd.getByText(/Kompetenstyp/).first(),
    kopplade: nd.getByText(/Kopplade kompetenser/).first(), fokus: nd.getByText(/Fokusområde/).first(),
  }, { pad: 0, scroll: false })
  await p.keyboard.press('Escape'); await p.waitForTimeout(500)

  await p.go('/kompetensmatris?vy=kod', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'm-kod', { x: 236, y: 60, width: 1036, height: 640 }, {
    text: p.locator('textarea, .cm-editor, .code').first(), hog: p.getByText('[Hög]').first(), spara: p.getByRole('button', { name: /Spara/ }).first(),
  }, { pad: 0, scroll: false })

  await p.go('/kompetensmatris?vy=installningar', 1400)
  await fig(p, 'm-installningar', { x: 236, y: 60, width: 1036, height: 900 }, {
    nivaer: p.getByText('Nivåskalan', { exact: true }), typer: p.getByText(/Kompetenstyper/).first(), oversikt: p.getByText(/Översikten för utbildningssamordnaren/).first(),
  }, { pad: 0, scroll: false })

  // Kompetensplaner: flikarna
  for (const [flik, extra] of [['', {}], ['uppfolj', {}], ['flera', {}], ['sarbar', {}], ['matris', {}], ['hinder', {}], ['perioder', {}]]) {
    await p.go('/kompetensplaner' + (flik ? `?flik=${flik}` : ''), 1400)
    await p.evaluate(() => window.scrollTo(0, 0))
    const tabs = p.locator('[role=tablist], .tabs').first()
    const t = { flikar: tabs }
    if (!flik) Object.assign(t, { period: p.locator('select').first(), status: p.getByText('Ej påbörjad', { exact: true }).first(), team: p.getByRole('link', { name: 'Team 2' }).first(), lista: p.getByRole('link', { name: 'Anna Svensson' }), konto: p.getByText('inget konto').first() })
    if (flik === 'uppfolj') Object.assign(t, { passerat: p.getByText(/dagar sedan/).first(), knapp: p.getByRole('button', { name: /Lägg till uppföljning/ }).first(), person: p.getByRole('link', { name: 'Lisa Berg' }).first() })
    if (flik === 'flera') Object.assign(t, { omrade: p.getByText('3 vill höja sig').first(), skapa: p.getByRole('button', { name: /Skapa kurs/ }).first(), ledare: p.getByText(/hålla kurs/).first() })
    if (flik === 'sarbar') Object.assign(t, { forst: p.getByText(/Bara Anna Svensson/).first(), efter: p.getByText(/Efter förflyttningarna/).first(), ingen: p.getByText('Ingen på 4 eller mer').first() })
    if (flik === 'matris') Object.assign(t, { cell: p.locator('td.cell.lv5').first(), pil: p.locator('td.cell', { hasText: '→' }).first(), fot: p.getByText(/Nivå 4 eller mer/).first(), excel: p.getByRole('link', { name: /Excel/ }), filter: p.locator('select').first() })
    if (flik === 'hinder') Object.assign(t, { typ: p.getByText('Tiden räckte inte').first() })
    if (flik === 'perioder') Object.assign(t, { ny: p.getByRole('button', { name: /Ny planperiod/ }).first() })
    await fig(p, `s-${flik || 'perioden'}`, { x: 236, y: 60, width: 1036, height: flik === 'matris' ? 720 : flik === 'hinder' ? 330 : 640 }, t, { pad: 0, scroll: false })
  }
  await p.go('/kompetensplaner?flik=uppfolj', 1300)
  await p.getByRole('button', { name: /Lägg till uppföljning/ }).first().click(); await p.waitForTimeout(700)
  const um = p.locator('[role=dialog]').last()
  await fig(p, 's-uppfolj-dialog', um, { datum: um.locator('input[type=date]'), text: um.locator('textarea, input:not([type=date])').first(), status: um.locator('select').first(), spara: um.getByRole('button').last() }, { pad: 0, scroll: false })
  await p.keyboard.press('Escape'); await p.waitForTimeout(400)
  await p.go('/kompetensplaner?flik=perioder', 1300)
  await p.getByRole('button', { name: /Ny planperiod/ }).first().click(); await p.waitForTimeout(700)
  const pd = p.locator('[role=dialog]').last()
  await fig(p, 's-ny-period', pd, { namn: pd.getByText('Namn', { exact: false }).first(), sista: pd.getByText(/Sista dag/).first(), rek: pd.getByText(/Rekommenderat/).first(), typer: pd.getByText(/Resurstyper/).first() }, { pad: 0, scroll: false })
  await p.keyboard.press('Escape'); await p.waitForTimeout(400)

  // Annas plan: avstämning
  await p.go('/person/anna-svensson/kompetensplan', 1400)
  await p.evaluate(() => window.scrollTo(0, 0))
  const ah = p.locator('.card, section').filter({ has: p.getByRole('heading', { name: /Kompetensplan 20/ }) }).first()
  await fig(p, 'av-huvud', ah, { status: ah.getByText('Inlämnad', { exact: true }), avstamd: ah.getByRole('button', { name: /avstämd/i }), excel: ah.getByRole('button', { name: /Excel/ }).or(ah.getByRole('link', { name: /Excel/ })) })
  const an = card(p, 'Anteckningar från avstämningen')
  await fig(p, 'av-anteckningar', an, { editor: an.locator('.editor, [contenteditable], textarea').first() })

  // Översikten och sökningen
  await p.go('/', 1500)
  const koll = card(p, 'Att hålla koll på')
  await fig(p, 'o-koll', koll, { komp: koll.getByText('Kompetensplaner', { exact: true }), rad: koll.getByText(/uppföljning/).first(), flera: koll.getByText(/vill höja sig/).first() })
  const kk = card(p, 'Kommande kurser')
  await fig(p, 'o-kurser', kk, { kurs: kk.getByRole('link').nth(1) })
  await p.go('/sok?q=async', 1300)
  await p.evaluate(() => window.scrollTo(0, 0))
  await fig(p, 'o-sok', { x: 236, y: 60, width: 1036, height: 470 }, { omrade: p.getByText('Kompetensmatris', { exact: false }).nth(1), kurs: p.getByRole('link', { name: /Async\/await i praktiken/ }).first() }, { pad: 0, scroll: false })

  // Teamsidan: Teamets önskemål
  await p.go('/team/plattform', 1400)
  const to = card(p, 'Teamets önskemål')
  await fig(p, 't-onskemal', to, { mer: to.getByText(/Vill göra mer/).first() })
  console.log('pia', p.errors)
  await ctx.close()

  // ---------------- Admin ----------------
  ;({ ctx, p } = await open(b, 'admin', W))
  await p.go('/admin/anvandare', 1300)
  await p.getByRole('button', { name: 'Redigera Pia Planerare' }).click(); await p.waitForTimeout(800)
  const ud = p.locator('[role=dialog]').last()
  await fig(p, 'r-anvandare', [ud.locator('header, .head').first(), ud.getByText(/Funktionschef/).first()], { grund: ud.getByText('Grundroll').first(), tillagg: ud.getByText(/Tilläggsroller/).first(), samord: ud.getByText('Utbildningssamordnare').first() }, { pad: 0, scroll: false, minY: 0 })
  await ctx.close()

  fs.writeFileSync('meta.json', JSON.stringify(META, null, 1))
  await b.close()
})()
