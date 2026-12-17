// Bygger lathund.html: sidor i A4 liggande med skärmbilder, pilar, förklaringar och förstoringar.
const fs = require('fs')
const META = JSON.parse(fs.readFileSync('meta.json', 'utf8'))

const esc = (s) => String(s)
const fig = (shot, w, o = {}) =>
  `<div class="fig${o.cls ? ' ' + o.cls : ''}" data-shot="${shot}" data-w="${w}"${o.crop ? ` data-crop='${JSON.stringify(o.crop)}'` : ''} data-gl="${o.gl ?? 0}" data-gr="${o.gr ?? 0}" data-gt="${o.gt ?? 0}" data-gb="${o.gb ?? 0}" data-notes='${JSON.stringify(o.notes ?? []).replace(/'/g, '&#39;')}' data-zooms='${JSON.stringify(o.zooms ?? []).replace(/'/g, '&#39;')}'></div>${o.cap ? `<p class="cap">${o.cap}</p>` : ''}`
const steps = (list, cls = '') => `<ol class="steps ${cls}">${list.map((x) => `<li><div>${x}</div></li>`).join('')}</ol>`
const tip = (t, kind = 'tip') => `<div class="box ${kind}">${t}</div>`

const SECTIONS = {
  intro: { name: 'Översikt', color: '#334155' },
  roller: { name: 'Roller', color: '#475569' },
  komp: { name: 'Kompetenser', color: '#0f766e' },
  matris: { name: 'Kompetensmatrisen', color: '#4338ca' },
  plan: { name: 'Min kompetensplan', color: '#1d4ed8' },
  samord: { name: 'Utbildningssamordnaren', color: '#7e22ce' },
  ref: { name: 'Snabbreferens', color: '#334155' },
}
const pages = []
const page = (sec, title, lead, body, o = {}) => pages.push({ sec, title, lead, body, o })

// ---------------------------------------------------------------- Omslag
pages.push({ cover: true })

// ---------------------------------------------------------------- Så hänger det ihop
page(
  'intro',
  'Så hänger det ihop',
  'Fyra delar som bygger på varandra. Exemplen i lathunden kommer från demodatan: Kalle Anka i Team 1 och trädet Systemutvecklare.',
  `
<div class="flow">
  <div class="fbox c-komp"><span class="fnum">1</span><h3>Kompetenser</h3><p class="q">Vad kan jag?</p>
    <p>Varje person väljer sina kompetenser ur en gemensam katalog på <b>Redigera min sida</b>.</p>
    <div class="ex"><span class="chip">.NET</span><span class="chip">Vue</span><span class="chip">Azure DevOps</span><small>Kalle Anka</small></div></div>
  <div class="farrow"><span>kopplas till<br>områden</span></div>
  <div class="fbox c-matris"><span class="fnum">2</span><h3>Kompetensmatrisen</h3><p class="q">Vad behöver vi kunna?</p>
    <p>Ett träd med områden, prioritet och <b>nyckelkompetenser</b>. Kurser läggs på områdena.</p>
    <div class="ex mono">Systemutvecklare<br>&nbsp;› <b>Frontend/klient</b> <span class="pill">Medel</span><br>&nbsp;&nbsp;&nbsp;› Ramverk ← Vue</div></div>
  <div class="farrow"><span>nyckel&shy;kompetenser<br>blir rader</span></div>
  <div class="fbox c-plan"><span class="fnum">3</span><h3>Kompetensplanen</h3><p class="q">Var står jag, vart vill jag?</p>
    <p>En plan per person och planperiod: <b>Nu</b> och <b>Mål</b> (0–5) och hur man når dit.</p>
    <div class="ex">Frontend/klient<br><span class="lv">2</span> → <span class="lv on">3</span> <small>Liten ökad kunskap</small></div></div>
  <div class="farrow"><span>planerna<br>summeras</span></div>
  <div class="fbox c-samord"><span class="fnum">4</span><h3>Uppföljning</h3><p class="q">Vad säger planerna tillsammans?</p>
    <p>Utbildningssamordnaren ser status, uppföljningar och var det behövs kurser.</p>
    <div class="ex">Frontend/klient: <b>3 vill höja sig</b><br><small>→ Skapa kurs</small></div></div>
</div>

<h2 class="h2">Året i fem steg</h2>
<div class="cycle">
  <div><span class="cn">1</span><b>Planperioden öppnar</b><small>Samordnaren skapar t.ex. <i>Kompetensplan 2027</i> med sista dag.</small></div>
  <div><span class="cn">2</span><b>Alla fyller i</b><small>Nu, Mål och <i>Hur når jag dit?</i> för nyckelkompetenserna, och önskemål.</small></div>
  <div><span class="cn">3</span><b>Lämna in</b><small>Status går från Utkast till Inlämnad.</small></div>
  <div><span class="cn">4</span><b>Avstämning</b><small>Ett samtal. Samordnaren markerar planen som Avstämd och skriver anteckningar.</small></div>
  <div><span class="cn">5</span><b>Uppföljning</b><small>Under året följs förflyttningarna upp. Nästa period tar med förra målen.</small></div>
</div>

<div class="two" style="margin-top:14px">
  ${tip(`<b>Personerna i exemplen</b><br>
  <b>Kalle Anka</b>, Teammedlem i Team 1, fyller i sin egen plan.<br>
  <b>Pia Planerare</b> är Planerare och har tilläggsrollen Utbildningssamordnare.<br>
  <b>Anna Svensson</b> och <b>Lisa Berg</b> har lämnat in sina planer.`, 'info')}
  ${tip(`<b>Prova själv i demon</b><br>Logga in med användarnamn och lösenord <b>kalle</b>/kalle (teammedlem), <b>planerare</b>/planerare (planerare och samordnare) eller <b>admin</b>/admin. Allt du ändrar sparas bara i din webbläsare, och <i>Återställ demodata</i> i användarmenyn börjar om.`, 'tip')}
</div>`,
)

// ---------------------------------------------------------------- Roller
const Y = '<span class="y">✓</span>', N = '<span class="n">–</span>'
const roleRows = [
  ['Se kompetensmatrisen, kurser och andras kompetenser', Y, Y, Y, Y, ''],
  ['Välja egna kompetenser och fokusområden', N, Y, 'om kopplad', Y, ''],
  ['Fylla i egen kompetensplan och Mina anteckningar', 'om kopplad', Y, 'om kopplad', 'om kopplad', ''],
  ['Jag är intresserad på en kurs', 'om kopplad', Y, 'om kopplad', 'om kopplad', ''],
  ['Se andras <b>önskemål</b> (planen, teamsidan, Tilldela uppdrag)', N, N, Y, Y, Y],
  ['Linsen <b>Nivåer</b> i kompetensmatrisen', N, N, 'siffror¹', 'med namn', 'med namn'],
  ['Städa kompetenskatalogen, utse områdesansvariga', N, N, Y, Y, ''],
  ['Ändra kompetensmatrisen, kurser och inställningar', N, N, N, Y, Y],
  ['Se och avstämma <b>andras planer</b>, planperioder', N, N, N, Y, Y],
  ['Sidan Kompetensplaner: uppföljning, matris, Excel', N, N, N, Y, Y],
  ['Användare och roller', N, N, N, Y, N],
]
page(
  'roller',
  'Roller: vem kan vad?',
  'Varje konto har en <b>grundroll</b>. Ovanpå den kan kontot ha <b>tilläggsrollen Utbildningssamordnare</b>, som lägger till det som rör kompetensplanerna och matrisen.',
  `
<div class="cols" style="grid-template-columns: 590px 1fr">
  <div>
    <table class="roles">
      <thead><tr><th></th><th>Läsare</th><th>Team&shy;medlem</th><th>Planerare</th><th>Admin</th><th class="plus">+ Utbildnings&shy;samordnare</th></tr></thead>
      <tbody>${roleRows.map((r) => `<tr><td>${r[0]}</td>${r.slice(1).map((c, i) => `<td class="${i === 4 ? 'plus' : ''}">${c || (i === 4 ? '<span class="n">·</span>' : '')}</td>`).join('')}</tr>`).join('')}</tbody>
    </table>
    <p class="fine"><b>om kopplad</b>: kontot måste vara kopplat till en person (resurs) under Admin › Användare. En teammedlem är alltid kopplad.
    <b>·</b> i kolumnen + Utbildningssamordnare: tilläggsrollen lägger inte till något, grundrollen gäller.
    ¹ Planerare ser bara antal, och först när minst 3 har svarat. Aldrig vilka.</p>
    ${tip('<b>Exempel:</b> Pia Planerare har grundrollen <b>Planerare</b> och tilläggsrollen <b>Utbildningssamordnare</b>. Hon kan alltså både ändra planeringen och sköta kompetensplanerna. Kalle Anka är <b>Teammedlem</b>: han ändrar sin egen sida och sin egen plan, inget annat.', 'info')}
  </div>
  <div>
    ${fig('r-anvandare', 285, {
      gr: 150, crop: [0, 0, 519, 652],
      notes: [
        { t: [20, 88, 478, 60], h: 'Kopplad resurs', x: 'Kopplar kontot till en person. Krävs för egen sida och egen plan.' },
        { t: [20, 245, 478, 262], h: 'Grundroll', x: 'Exakt en: Läsare, Teammedlem, Planerare eller Admin.' },
        { t: [20, 522, 478, 98], h: 'Tilläggsroller', x: 'Utbildningssamordnare och Funktionschef kan kombineras med vilken grundroll som helst.' },
      ],
    })}
    <p class="cap">Admin › Användare › Redigera (bara Admin)</p>
    ${tip('<b>Funktionschef</b> är den andra tilläggsrollen. Den ger medarbetarsamtalen och Mina medarbetare för personerna där kontot är satt som chef, men inget i kompetensplanerna. Se <i>Kom igång › Roller</i> i appen.', 'tip')}

  </div>
</div>`,
)

// ---------------------------------------------------------------- Kompetenser
page(
  'komp',
  'Dina kompetenser: så fyller du i',
  'Kompetenserna visar vad du kan. De syns på din sida, går att söka på och hjälper dig när du fyller i kompetensplanen.',
  `
<div class="cols" style="grid-template-columns: 290px 1fr">
  <div>
    ${steps([
      '<b>Öppna din sida</b><br>Klicka på ditt namn uppe till höger och välj <i>Min sida</i>. Tryck <i>Redigera min sida</i>.',
      '<b>Skriv en kompetens</b><br>Förslagen kommer ur katalogen. Skriver du <i>node.js</i> sparas den som <i>Node</i>, så att alla stavar lika.',
      '<b>Eller klicka på ett förslag</b><br><i>Vanliga i teamet</i> och <i>Bläddra bland alla</i> visar vad andra har valt.',
      '<b>Välj fokusområden</b><br>Upp till tre breda områden där du har din tyngdpunkt, t.ex. Backend.',
      '<b>Spara</b> längst ned på sidan.',
    ])}
    ${tip('<b>Finns inte kompetensen?</b> Skriv den ändå. Den läggs till i katalogen, och en planerare städar katalogen vid behov.')}
  </div>
  <div>
    ${fig('k-edit-skriv', 520, {
      gr: 215, crop: [0, 0, 688, 285],
      notes: [
        { t: [30, 75, 600, 30], h: 'Dina kompetenser', x: 'Krysset tar bort en.' },
        { t: [30, 106, 628, 30], h: 'Skriv här', x: 'Förslagen kommer medan du skriver.' },
        { t: [33, 145, 253, 50], h: 'Förslaget', x: '<i>node.js</i> blir <b>Node</b>. 2 personer har den.' },
        { t: [28, 200, 530, 30], h: 'Vanliga i teamet', x: 'Ett klick lägger till.' },
        { t: [28, 233, 172, 22], h: 'Bläddra bland alla', x: 'Hela katalogen, se nästa sida.' },
      ],
    })}
    <div style="height:14px"></div>
    ${fig('k-edit-fokus', 520, {
      gr: 215,
      notes: [
        { t: 'val', h: 'Fokusområde', x: 'Valt område har en bock. Klicka igen för att ta bort.' },
        { t: 'antal', h: 'Högst 3', x: 'Områdesansvar som en planerare har gett dig räknas in.' },
      ],
    })}
  </div>
</div>`,
)

page(
  'komp',
  'Bläddra bland alla: grupperat efter kompetensmatrisen',
  'Under <i>Bläddra bland alla</i> visas katalogen i samma struktur som kompetensmatrisen: en grupp per nyckelkompetens och en rad per område.',
  `
<div class="cols" style="grid-template-columns: 690px 1fr">
  <div>
    ${fig('k-edit-bladdra', 450, {
      gr: 230, crop: [0, 200, 688, 464],
      notes: [
        { t: [38, 248, 266, 36], h: 'Sök bland alla', x: 'Filtrerar listan medan du skriver.' },
        { t: [38, 290, 210, 34], h: 'Två sätt att gruppera', x: '<i>Kompetensmatrisen</i> eller <i>Kategori</i> (Språk, Ramverk …).' },
        { t: [40, 403, 236, 24], h: 'Nyckelkompetens', x: 'En grupp per nyckelkompetens i matrisen.' },
        { t: [50, 466, 384, 26], h: 'Område och kompetens', x: 'Vue är kopplad till området Ramverk. 3 personer har Vue, bocken visar att du har den.' },
        { t: [40, 535, 190, 24], h: 'Fälld grupp', x: 'Pilen fäller ut. Siffran är antal kompetenser.' },
      ],
    })}
  </div>
  <div>
    <h3 class="h3">Varför spelar kopplingen roll?</h3>
    <p>En kompetens i katalogen kan vara kopplad till ett område i kompetensmatrisen. Kopplingen görs av den som sköter matrisen eller katalogen, och syns på tre ställen:</p>
    ${steps([
      '<b>På din sida</b> grupperas kompetenserna under nyckelkompetenserna, när du har fem eller fler.',
      '<b>I kompetensplanen</b> visas <i>Dina kompetenser</i> på raden för nyckelkompetensen, som stöd när du sätter Nu och Mål.',
      '<b>I kompetensmatrisen</b> visar linsen <i>Behov och täckning</i> hur många som har områdets kompetenser.',
    ], 'small')}
    <div class="ex-card">
      <div class="ex-title">Exempel</div>
      <div class="exrow"><span class="chip">Vue</span> → <b>Frontend/klient › Ramverk</b></div>
      <div class="exrow"><span class="chip">TypeScript</span> → <b>Frontend/klient › JavaScript</b></div>
      <div class="exrow"><span class="chip">.NET</span> → <b>Grunder i C#</b></div>
      <div class="exrow"><span class="chip">C#</span> → <span class="muted">inte kopplad, hamnar under Språk</span></div>
    </div>
  </div>
</div>`,
)

page(
  'komp',
  'Där kompetenserna syns',
  'Kompetenserna syns på personsidan och i Utvecklare. Ett klick på en kompetens visar alla som har den.',
  `
<div class="cols" style="grid-template-columns: 525px 1fr">
  <div>
    ${fig('k-person', 330, {
      gr: 190, crop: [500, 140, 536, 845],
      notes: [
        { t: [512, 212, 172, 36], h: 'Redigera min sida', x: 'Här ändrar du kompetenser och fokusområden.' },
        { t: [690, 290, 330, 292], h: 'Kompetenser', x: 'Grupperade under nyckelkompetenserna (Grunder i C#, Frontend/klient …), Övrigt sist. Klicka på en för att se alla som har den.' },
        { t: [690, 825, 330, 150], h: 'Kompetensplan', x: 'Status för din plan och knappen <i>Fyll i din plan</i>.' },
      ],
    })}
  </div>
  <div>
    ${fig('k-utvecklare', 345, {
      gr: 155, crop: [0, 0, 1036, 615],
      notes: [
        { t: [10, 138, 642, 36], h: 'Filtret', x: 'Vue är vald. Välj flera för att hitta personer som har alla.' },
        { t: [10, 205, 560, 64], h: 'Vanligast i urvalet', x: 'Klicka för att lägga till i filtret.' },
        { t: [352, 308, 328, 300], h: 'Träffarna', x: '3 personer av 8 har Vue. Vald kompetens står först.' },
      ],
    })}
    <div style="height:10px"></div>
    ${tip('<b>Snabbt sätt:</b> klicka på en kompetens på någons sida, t.ex. <span class="chip">Vue</span>. Då öppnas Utvecklare filtrerat på den. Sökrutan högst upp (Ctrl K) hittar också kompetenser, även andra stavningar som <i>Vue.js</i>.')}
    ${tip('<b>Dolt är dolt:</b> den som döljer sina kompetenser under <i>Vad visas på min sida?</i> räknas inte och hittas inte på dem.', 'info')}
  </div>
</div>`,
)

page(
  'komp',
  'Planerare: håll ordning på katalogen',
  'Under <b>Admin › Kompetenser</b> slår planerare och admin ihop dubbletter, sätter kategori och andra stavningar och kopplar kompetenser till områden i matrisen.',
  `
${fig('a-kompetenser', 740, {
  gr: 270,
  notes: [
    { t: [28, 100, 180, 30], h: 'Liknande namn', x: 'Förslag på dubbletter: <i>React 18</i> och <i>React</i>.' },
    { t: [795, 100, 176, 32], h: 'Inte samma · Slå ihop', x: 'Slå ihop: alla som har React 18 får React. Inte samma: paret föreslås inte igen.' },
    { t: [28, 240, 188, 32], h: 'Alla områden', x: 'Filtret <i>Inte kopplade</i> visar kompetenser utan område i matrisen.' },
    { t: [343, 322, 250, 75], h: 'Område i kompetensmatrisen', x: 'Var kompetensen hör hemma, t.ex. Frontend/klient › Ramverk.' },
    { t: [343, 460, 128, 26], h: 'Koppla till område', x: 'Väljer ett eller flera områden.' },
    { t: [922, 325, 85, 25], h: 'Ändra · Slå ihop · Ta bort', x: 'Pennan ändrar namn, kategori och andra stavningar.' },
  ],
})}
<div class="two" style="margin-top:14px">
  ${tip('<b>Bra rutin:</b> titta på <i>Liknande namn</i> och filtret <i>Inte kopplade</i> en gång i månaden. Varje ändring skrivs i ändringsloggen.')}
  ${tip('<b>Fokusområden</b> (fliken bredvid) är en kort lista som admin håller. Planerare utser <b>områdesansvariga</b>. Området räknas då in bland personens tre.', 'info')}
</div>`,
)

// ---------------------------------------------------------------- Kompetensmatrisen
page(
  'matris',
  'Kompetensmatrisen: kartan',
  'Menyvalet <b>Kompetensmatris</b> visar vad funktionen behöver kunna, som en karta. Alla kan läsa den.',
  `
${fig('m-karta', 640, {
  gl: 205,
  gr: 205,
  notes: [
    { t: 'sok', s: 'l', h: 'Sök område', x: 'Markerar träffarna i kartan.' },
    { t: 'remsa', s: 'l', h: 'Kommande kurser', x: 'Klicka för att se kursen.' },
    { t: 'prio', s: 'l', h: 'Prioritet', x: 'Hög, Medel eller Låg. Avgör förväntad nivå.' },
    { t: 'kursetikett', s: 'l', h: 'Kurs på området', x: 'Datumet för nästa kurs.' },
    { t: [782, 27, 238, 30], s: 'r', h: 'Karta, Lista, Kod, Inställningar', x: 'På mobilen visas alltid Lista.' },
    { t: 'lins', s: 'r', h: 'Lins', x: 'Lägger till siffror på rutorna. Se nästa sidor.' },
    { t: 'expandera', s: 'r', h: 'Expandera alla / Fäll ihop', x: '− under en ruta fäller ihop den.' },
    { t: 'rot', s: 'r', h: 'Trädet', x: 'Ett träd per roll, här Systemutvecklare.' },
    { t: 'nyckel', s: 'r', h: 'Nyckel = nyckelkompetens', x: 'Blir en rad i allas kompetensplan.' },
  ],
  zooms: [{ t: [290, 322, 176, 30], f: 2, at: [360, 300], pad: 3 }],
})}
<div class="legend">
  <span><b>Prioritet → förväntad nivå:</b></span>
  <span><span class="pill hi">Hög</span> 4–5</span><span><span class="pill">Medel</span> 3</span><span><span class="pill lo">Låg</span> 1–2</span><span><span class="pill lo">Ingen</span> 0</span>
  <span class="sep"></span><span><b>Klicka på en ruta</b> för att se mer om området.</span>
</div>`,
)

page(
  'matris',
  'Ett område och en kurs',
  'Klicka på rutan för att öppna panelen. Klicka på en kursetikett för att se kursen.',
  `
<div class="cols" style="grid-template-columns: 510px 1fr">
  <div>
    <h3 class="h3"><span class="badge">A</span> Panelen för Frontend/klient</h3>
    ${fig('m-panel', 330, {
      gr: 190,
      notes: [
        { t: [22, 88, 178, 36], h: 'Prioritet', x: 'Medel ger förväntad nivå 3.' },
        { t: [200, 88, 140, 36], h: 'Nyckelkompetens', x: 'Typen Kärnkompetens styr gruppen i planen.' },
        { t: [22, 135, 330, 40], h: 'Fokusområde', x: 'Med områdesansvarig att fråga: Johan Ek.' },
        { t: [22, 188, 200, 40], h: 'Kommande kurser', x: 'Inga än för Frontend/klient.' },
        { t: [22, 240, 400, 72], h: 'Underområden', x: 'Klicka för att gå vidare.' },
      ],
    })}
    <p class="fine">Panelen visar också beskrivning, länkar, kopplade kompetenser (med antal personer) och kommande kurser när området har det.</p>
  </div>
  <div>
    <h3 class="h3"><span class="badge">B</span> Kursen <i>Async/await i praktiken</i></h3>
    ${fig('m-kurs', 360, {
      gr: 160,
      notes: [
        { t: 'ledare', h: 'Kursledare', x: 'En kollega länkas till sin sida.' },
        { t: [36, 190, 120, 20], h: 'Intresserade', x: 'Antalet syns för alla. Samordnaren ser vilka.' },
        { t: 'teams', h: 'Anslut i Teams', x: 'Länken till mötet.' },
        { t: 'kalender', h: 'Lägg till i kalender', x: 'Laddar ned en .ics-fil.' },
        { t: 'intresse', h: 'Jag är intresserad', x: 'Klicka igen för att ångra.' },
      ],
    })}
    ${steps([
      'Klicka på kursen i remsan överst eller på etiketten på rutan.',
      'Tryck <b>Jag är intresserad</b>. Knappen visar då <i>Du är intresserad</i>.',
      'Samordnaren ser dig bland de intresserade och kan planera kursen därefter.',
    ], 'small')}
    ${tip('Knappen finns för den som är inloggad och kopplad till en person, och bara för kurser som inte har varit.', 'info')}
  </div>
</div>`,
)

page(
  'matris',
  'Linserna: täckning och nivåer',
  'Välj en lins i menyn ovanför kartan. Linsen lägger till ett märke på rutorna. Klicka på en ruta för att se mer.',
  `
<div class="cols" style="grid-template-columns: 1fr 330px">
  <div>
    <h3 class="h3"><span class="badge">A</span> Behov och täckning <span class="muted small">· alla</span></h3>
    ${fig('m-tackning', 360, {
      gr: 300, crop: [280, 0, 560, 485],
      notes: [
        { t: [473, 5, 210, 30], h: 'Välj linsen', x: '<i>Lins: Behov och täckning</i>' },
        { t: [456, 274, 38, 24], h: 'Antal personer', x: 'som har någon av områdets kopplade kompetenser. Grunder i C#: 3.' },
        { t: [718, 455, 46, 26], h: 'Grått märke', x: 'Ramverk: 4 personer har Vue, Angular eller React.' },
        { t: [783, 414, 48, 28], h: 'Rött märke', x: 'Prioritet Hög eller Medel och högst en person. JavaScript: 1.' },
      ],
      zooms: [{ t: [640, 410, 192, 34], f: 1.8, at: [4, 222], pad: 2 }],
    })}
    <h3 class="h3" style="margin-top:4px"><span class="badge">B</span> Nivåer <span class="muted small">· planerare, samordnare, admin</span></h3>
    ${fig('m-nivaer', 360, {
      gr: 300, crop: [280, 0, 620, 345],
      notes: [
        { t: [570, 5, 208, 30], h: 'Lins: Nivåer', x: 'Visar nivåerna i planerna för perioden.' },
        { t: [786, 5, 104, 30], h: 'Alla team', x: 'Visa nivåerna för ett team.' },
        { t: [804, 309, 56, 26], h: 'Staplar', x: 'Hur många som står på nivå 0–5 (Nu). <b>↑3</b>: 3 vill höja sig.' },
      ],
      zooms: [{ t: [608, 306, 254, 32], f: 1.7, at: [4, 108], pad: 2 }],
    })}
  </div>
  <div>
    <h3 class="h3">Klicka på rutan: vilka?</h3>
    ${fig('m-nivaer-panel', 310, {
      gb: 4,
      notes: [
        { t: [20, 130, 300, 108], s: 'b', lw: 300, x0: 0, h: 'Nivåer i planerna', x: '2 på nivå 2, 1 på nivå 4, 3 vill höja sig. Samordnare och admin ser namnen: <i>Lisa Berg 4 → 5</i>.' },
      ],
    })}
    <div style="height:8px"></div>
    ${tip('<b>Skyddad integritet:</b> en planerare ser bara antal, och bara när minst <b>3</b> har svarat på nyckelkompetensen i urvalet. Annars står det <i>Färre än 3 svar</i>. Planerare ser aldrig vilka.', 'warn')}
  </div>
</div>`,
)

page(
  'matris',
  'Samordnaren ändrar matrisen',
  'Utbildningssamordnare och admin ändrar träden, kurserna och inställningarna. Håll musen över en ruta så visas knapparna.',
  `
<div class="cols" style="grid-template-columns: 430px 1fr">
  <div>
    <h3 class="h3"><span class="badge">A</span> Knapparna på en ruta</h3>
    ${fig('m-redigera-ruta', 400, {
      gb: 0, crop: [36, 34, 330, 56],
      notes: [
        { t: [208, 57, 22, 24], s: 'b', lw: 95, x0: 0, h: 'Nyckel', x: 'Visar att det är en nyckel&shy;kompetens' },
        { t: [232, 57, 22, 24], s: 'b', lw: 95, x0: 102, h: '+', x: 'Nytt underområde' },
        { t: [255, 57, 22, 24], s: 'b', lw: 95, x0: 204, h: 'Penna', x: 'Öppnar dialogen till höger' },
        { t: [278, 57, 45, 24], s: 'b', lw: 95, x0: 306, h: 'Pilar', x: 'Flytta bland syskonen' },
        { t: [325, 57, 22, 24], s: 'b', lw: 95, x0: 306, y: 0, h: 'Papperskorg', x: 'Ta bort' , hide: 1},
      ].filter((n) => !n.hide),
    })}
    <p class="fine">Papperskorgen längst till höger tar bort området, efter en fråga.</p>
    <div style="height:8px"></div>
    ${steps([
      '<b>Dra och släpp</b> en ruta på en annan för att flytta den dit.',
      'Klistra in flera rader i <b>+</b> för att lägga till många områden på en gång.',
      'Kompetensplanerna behåller sina rader med namnet, även om ett område tas bort.',
    ], 'small')}
  </div>
  <div>
    <h3 class="h3"><span class="badge">B</span> Dialogen för ett område</h3>
    ${fig('m-redigera-dialog', 380, {
      gr: 220, crop: [0, 0, 720, 690],
      notes: [
        { t: [24, 152, 218, 60], h: 'Prioritet', x: 'Medel (förväntad nivå 3).' },
        { t: [250, 152, 220, 60], h: 'Fokusområde', x: 'Kopplar området till ett fokusområde med områdesansvariga.' },
        { t: [24, 222, 330, 28], h: 'Nyckelkompetens', x: 'Blir en rad i allas kompetensplan.' },
        { t: [24, 258, 218, 60], h: 'Kompetenstyp', x: 'Kärnkompetens eller Breddkompetens. Grupperar raderna i planen.' },
        { t: [24, 325, 672, 252], h: 'Beskrivning', x: 'Vad ingår, och hur lär man sig det? Visas i panelen.' },
        { t: [24, 588, 672, 92], h: 'Kopplade kompetenser', x: 'Sök i katalogen. Kopplingen syns i täckningen och i planen.' },
      ],
    })}
  </div>
</div>`,
)

page(
  'matris',
  'Kod-vyn och inställningarna',
  'Kod-vyn (F7) visar trädet som text. Det går fort att ändra mycket på en gång. Inställningarna gäller alla planer.',
  `
<div class="cols" style="grid-template-columns: 1fr 1fr">
  <div>
    <h3 class="h3"><span class="badge">A</span> Kod</h3>
    ${fig('m-kod', 330, {
      gr: 175, crop: [0, 120, 640, 500],
      notes: [
        { t: [20, 132, 610, 42], h: 'Hjälptext', x: 'Kortkommandona står alltid ovanför rutan.' },
        { t: [80, 212, 240, 24], h: 'Indraget = nivån', x: '<b>Tab</b> drar in, <b>Skift+Tab</b> drar ut.' },
        { t: [95, 380, 165, 24], h: '[Hög] först på raden', x: 'sätter prioritet. Även [Medel], [Låg] och [Ingen].' },
      ],
    })}
    ${steps([
      'Skriv eller klistra in. Tab och Skift+Tab flyttar in och ut.',
      'Spara med <b>Ctrl+S</b>. Du ser först vad som ändras, t.ex. <i>1 nytt · 1 ny prioritet</i>.',
      'Byter ett område namn eller plats behåller det beskrivning, kopplingar och kurser.',
    ], 'small')}
  </div>
  <div>
    <h3 class="h3"><span class="badge">B</span> Inställningar</h3>
    ${fig('m-installningar', 320, {
      gr: 185, crop: [0, 110, 780, 775],
      notes: [
        { t: [15, 125, 760, 370], h: 'Nivåskalan 0–5', x: 'Texterna som visas när man väljer Nu och Mål.' },
        { t: [15, 512, 760, 195], h: 'Kompetenstyper', x: 'T.ex. Kärnkompetens och Breddkompetens.' },
        { t: [15, 722, 760, 160], h: 'Översikten', x: '<i>Flera vill samma</i> från 3 personer. <i>Att följa upp</i> 14 dagar framåt.' },
      ],
    })}
  </div>
</div>`,
)

// ---------------------------------------------------------------- Kompetensplanen
page(
  'plan',
  'Min kompetensplan: kom igång',
  'Varje planperiod fyller du i din plan. Den sparas automatiskt medan du skriver.',
  `
<div class="cols" style="grid-template-columns: 430px 1fr">
  <div>
    <h3 class="h3"><span class="badge">1</span> Öppna planen</h3>
    ${fig('k-meny', 220, {
      gr: 200,
      notes: [
        { t: 'roll', h: 'Ditt konto', x: 'kalle · Teammedlem' },
        { t: 'min', h: 'Min kompetensplan', x: 'Finns när kontot är kopplat till dig.' },
        { t: [51, 145, 206, 40], h: 'Kom igång', x: 'Korta guider. Fliken Roller visar dina roller.' },
      ],
    })}
    <p class="fine">Du kan också använda knappen <i>Fyll i din plan</i> på din sida.</p>
  </div>
  <div>
    <h3 class="h3"><span class="badge">2</span> Överst i planen</h3>
    ${fig('pl-huvud', 590, {
      gb: 0,
      notes: [
        { t: [36, 90, 52, 22], s: 'b', lw: 110, x0: 0, h: 'Status', x: 'Utkast tills du lämnar in.' },
        { t: [100, 90, 236, 22], s: 'b', lw: 110, x0: 118, h: 'Sista dag', x: 'och dagar kvar.' },
        { t: [345, 90, 122, 22], s: 'b', lw: 110, x0: 236, h: 'Ifyllda rader', x: '4 av 5.' },
        { t: [475, 90, 230, 22], s: 'b', lw: 112, x0: 354, h: 'Förflyttningar', x: 'Rekommenderat 1–3.' },
        { t: [36, 152, 960, 82], s: 'b', lw: 112, x0: 474, h: 'Instruktion', x: 'Samordnarens text för perioden.' },
        { t: [822, 27, 178, 36], s: 't', lw: 220, x0: 250, h: 'Lämna in · Skriv ut', x: 'när planen är klar.' },
      ],
      gt: 46,
    })}
  </div>
</div>
<h2 class="h2">Planen har fem delar</h2>
<div class="parts">
  <div><b>Nyckelkompetenser</b><small>Nu och Mål 0–5 för varje nyckelkompetens i ditt träd.</small></div>
  <div><b>Förflyttningar</b><small>Rader där Mål skiljer sig från Nu. Hur når du dit, och när följer ni upp?</small></div>
  <div><b>Önskemål</b><small>Mål på kort och lång sikt, och vad du vill göra mer eller mindre av.</small></div>
  <div><b>Mina anteckningar</b><small>Privata. Bara du ser dem.</small></div>
  <div><b>Avstämning</b><small>Samordnarens anteckningar efter samtalet.</small></div>
</div>`,
)

page(
  'plan',
  'Steg 3: Nu och Mål för nyckelkompetenserna',
  'Klicka på en siffra under <b>Nu</b> (var du står i dag) och under <b>Mål</b> (vart du vill till nästa period). Texten under siffran förklarar nivån.',
  `
<div class="cols" style="grid-template-columns: 1fr 210px; gap: 18px">
<div>
${fig('pl-rader', 560, {
  gr: 260, crop: [0, 0, 1032, 905],
  notes: [
    { t: [14, 92, 1004, 26], h: 'Grupp', x: 'Kompetenstypen: Kärnkompetens först, sedan Breddkompetens.' },
    { t: [28, 160, 140, 42], h: 'Dina kompetenser', x: 'Det du valt på din sida som hör till området.' },
    { t: [376, 218, 172, 26], h: 'Nu: 2', x: 'Grundläggande förståelse.' },
    { t: [562, 218, 172, 26], h: 'Mål: 3', x: 'Kan använda i enklare projekt.' },
    { t: [748, 218, 220, 44], h: 'Förändring · Uppföljning', x: 'Räknas ut: <i>Liten ökad kunskap</i>. Datum och status.' },
    { t: [976, 132, 28, 26], h: 'Fäll ut', x: 'Mer om raden, se nästa sida.' },
    { t: [28, 300, 975, 100], h: 'Hur når jag dit?', x: 'Visas när Mål skiljer sig från Nu. Skriv konkret.' },
    { t: [28, 740, 220, 100], h: 'Inte ifylld än', x: 'Stödtjänster saknar Nu. <i>Ta hjälp av dem när du sätter Nu.</i>' },
    { t: [28, 866, 92, 30], h: 'Egen rad', x: 'Upp till 5 egna rader för sådant som inte finns i matrisen.' },
  ],
  zooms: [{ t: [376, 216, 360, 80], f: 1.3, at: [290, 292], pad: 4 }],
})}
</div>
<div>
  <h3 class="h3">Så gör du</h3>
  ${steps([
    'Klicka på siffran under <b>Nu</b>. Läs texten under och välj den som stämmer bäst.',
    'Klicka på siffran under <b>Mål</b>. Samma siffra = ingen förändring.',
    'Skiljer sig Mål från Nu? Skriv <b>Hur når jag dit?</b>',
    'Föreslå ett datum för uppföljningen när du fäller ut raden.',
  ], 'small')}
  ${tip('<b>Prioriteten</b> (Medel, nivå 3) visar vad funktionen förväntar sig. Det är inget krav på dig, utan ett stöd när du väljer mål.', 'info')}
  ${tip('<b>Förra målet</b> visar vad du satte som Mål förra perioden.')}
</div>
</div>`,
)

page(
  'plan',
  'Steg 4: förflyttningen',
  'En rad där Mål skiljer sig från Nu är en <b>förflyttning</b>. Fäll ut raden med pilen till höger för att se mer.',
  `
${fig('pl-detalj', 660, {
  gr: 260,
  notes: [
    { t: [972, 18, 34, 34], h: 'Fäll ut', x: 'Pilen visar mer om raden.' },
    { t: [28, 105, 975, 100], h: 'Hur når jag dit?', x: '<i>Kursen i Vue i vår och ett eget litet projekt i UppdragY.</i>' },
    { t: [356, 228, 318, 200], h: 'Nivåerna', x: 'Hela skalan. Nu (2) och Mål (3) är markerade.' },
    { t: [686, 228, 170, 182], h: 'Så kan du lära dig', x: 'Underområdena i matrisen och en länk dit.' },
    { t: [26, 375, 272, 54], h: 'Uppföljning och status', x: 'Datum och Planerad, Pågår, Klar, Pausad eller Struken.' },
    { t: [26, 442, 380, 72], h: 'Uppföljningslogg', x: 'Datum, vad som har hänt och ny status. <i>Lägg till</i>.' },
  ],
})}
<div class="two" style="margin-top:10px">
  ${tip('<b>Få, balanserade och möjliga att nå.</b> 1–3 förflyttningar räcker. En stor förändring (+3) är svår att hinna på en period.')}
  ${tip('<b>Kursen passar din förflyttning:</b> finns en kommande kurs på området visas den direkt på raden. Klicka för att se kursen och anmäla intresse.', 'info')}
</div>`,
)

page(
  'plan',
  'Steg 5: önskemål',
  'Önskemålen hjälper planeraren att ge dig rätt uppdrag. De syns för dig, planerare, utbildningssamordnare och admin.',
  `
<div class="cols" style="grid-template-columns: 1fr 300px">
  <div>
  ${fig('pl-onskemal', 440, {
    gr: 240,
    notes: [
      { t: [24, 72, 982, 106], h: 'Mål', x: 'Nu (6 månader), Imorgon (1–2 år) och Framtid (5–10 år).' },
      { t: [24, 190, 982, 60], h: 'Roll jag vill utvecklas mot', x: 'T.ex. Testare eller Projektledare.' },
      { t: [24, 276, 265, 52], h: 'Vill inte jobba med', x: 'Kalle: CMS. Skriv och tryck Enter.' },
      { t: [24, 505, 360, 52], h: 'Vill göra mer', x: 'Kalle: Vue och Ramverk.' },
      { t: [24, 735, 355, 66], h: 'Kan hålla kurser i', x: 'Gärna, Kan tänka mig eller Helst inte, och i vad.' },
      { t: [24, 802, 982, 34], h: 'Kommentar', x: 'Valfri, under varje fråga.' },
    ],
  })}
  </div>
  <div>
    <h3 class="h3">Var syns önskemålen?</h3>
    ${steps([
      '<b>Tilldela uppdrag:</b> planeraren ser t.ex. <i>Vill göra mer: Vue</i> bredvid ditt namn.',
      '<b>Teamsidan:</b> kortet <i>Teamets önskemål</i> för planerare och admin.',
      '<b>Utvecklare:</b> planerare kan filtrera på <i>Vill göra mer av</i>.',
      '<b>Flera vill samma:</b> den som kan hålla kurs föreslås som kursledare.',
    ], 'small')}
    ${fig('t-onskemal', 220, { gb: 0, notes: [] })}
    <p class="cap">Teamets önskemål på teamsidan (Team 1)</p>
  </div>
</div>`,
)

page(
  'plan',
  'Steg 6 och 7: anteckningar och lämna in',
  'Skriv privata anteckningar när du vill. När planen är klar trycker du <b>Lämna in</b>.',
  `
<div class="cols" style="grid-template-columns: 1fr 1fr">
  <div>
    <h3 class="h3"><span class="badge">6</span> Mina anteckningar och Vem ser vad</h3>
    ${fig('pl-anteckningar', 360, {
      gr: 175, crop: [0, 0, 640, 505],
      notes: [
        { t: [28, 72, 612, 30], h: 'Bara du', x: 'Inte samordnaren och inte admin.' },
        { t: [28, 112, 612, 80], h: 'Skriv', x: 'Tankar inför samtalet, idéer, frågor.' },
        { t: [28, 200, 612, 32], h: 'Koppla till förflyttning', x: 'Valfritt.' },
        { t: [12, 305, 628, 200], h: 'Vem ser vad', x: 'Hela planen: du, samordnare och admin. Önskemålen: också planerare.' },
      ],
    })}
  </div>
  <div>
    <h3 class="h3"><span class="badge">7</span> Lämna in</h3>
    ${fig('pl-inlamnad', 490, {
      gb: 0, crop: [0, 0, 1032, 190],
      notes: [
        { t: [36, 90, 64, 22], s: 'b', lw: 200, x0: 0, h: 'Inlämnad', x: 'Status efter Lämna in. Knappen försvinner.' },
        { t: [730, 90, 145, 22], s: 'b', lw: 160, x0: 300, h: 'Datum', x: 'Dagen du lämnade in.' },
      ],
    })}
    ${steps([
      'Tryck <b>Lämna in</b> överst i planen.',
      'Saknar en förflyttning <i>Hur</i>, eller har du fler förflyttningar än rekommenderat, frågar appen först. Du kan lämna in ändå.',
      'Status blir <b>Inlämnad</b>. Samordnaren bokar en avstämning.',
      'Du kan fortsätta ändra. Ändras planen efter avstämningen märks den för samordnaren.',
    ], 'small')}
    ${tip('<b>Skriv ut</b> använder webbläsarens utskrift. <b>Exportera till Excel</b> (i den riktiga appen) ger planen som en .xlsx-fil.', 'info')}
  </div>
</div>`,
)

// ---------------------------------------------------------------- Samordnaren
page(
  'samord',
  'Planperioder: öppna en ny period',
  'Sidan <b>Kompetensplaner</b> finns i menyn för utbildningssamordnare och admin. Fliken <b>Planperioder</b> styr när planerna fylls i.',
  `
<div class="cols" style="grid-template-columns: 1fr 470px">
  <div>
    ${fig('s-perioder', 550, {
      gt: 50, gb: 0, crop: [0, 80, 1036, 165],
      notes: [
        { t: [12, 85, 815, 32], s: 't', lw: 520, x0: 0, h: 'Sju flikar', x: 'Planperioden · Att följa upp · Flera vill samma · Sårbarheter · Matris · Hinder · Planperioder' },
        { t: [12, 134, 142, 32], s: 'b', lw: 150, x0: 0, h: 'Ny planperiod', x: 'Öppnar dialogen till höger.' },
        { t: [12, 180, 760, 52], s: 'b', lw: 190, x0: 175, h: 'Perioden', x: 'Status Öppen, datum, rekommendation och uppföljning.' },
        { t: [838, 190, 170, 30], s: 'b', lw: 170, x0: 400, h: 'Ändra · Stäng', x: 'Papperskorgen tar bort en äldre period.' },
      ],
    })}
    <div style="height:14px"></div>
    ${steps([
      'Tryck <b>Ny planperiod</b> och skriv ett <b>namn</b>, t.ex. Kompetensplan 2027.',
      'Välj <b>Öppnar</b> och <b>Sista dag</b>. Planerna kan fyllas i från öppningsdagen.',
      'Sätt <b>rekommenderat antal förflyttningar</b> (visas som 1–3) och ett förslag på <b>uppföljning</b>.',
      '<b>Vilka ingår</b>: resurstyper och team. Inget team valt = alla team.',
      'Skriv en <b>instruktion</b>. Alla ser den överst i sin plan.',
      'Tryck <b>Skapa</b>. Varje plan skapas första gången personen öppnar den. Förra periodens mål följer med som <i>Förra målet</i>.',
    ], 'small')}
  </div>
  <div>
    ${fig('s-ny-period', 300, {
      gr: 150, crop: [0, 0, 640, 712],
      notes: [
        { t: [24, 78, 592, 56], h: 'Namn' },
        { t: [24, 145, 592, 58], h: 'Öppnar · Sista dag' },
        { t: [24, 212, 592, 58], h: 'Förflyttningar · Uppföljning', x: 'Högst 3, uppföljning 1 juni.' },
        { t: [24, 282, 592, 90], h: 'Vilka ingår', x: 'Här: Interna, alla team.' },
        { t: [24, 384, 592, 272], h: 'Instruktion' },
        { t: [545, 668, 72, 32], h: 'Skapa' },
      ],
    })}
  </div>
</div>`,
)

page(
  'samord',
  'Planperioden: vem har lämnat in?',
  'Startfliken visar status för hela perioden, per team och per person.',
  `
${fig('s-perioden', 680, {
  gr: 280, crop: [0, 0, 1036, 615],
  notes: [
    { t: [12, 85, 120, 32], h: 'Planperioden', x: 'Första fliken.' },
    { t: [24, 147, 262, 30], h: 'Planperiod', x: 'Byt period. Datum och dagar kvar till sista dag står bredvid.' },
    { t: [28, 188, 466, 66], h: 'Status', x: '4 Ej påbörjad, 1 Utkast, 1 Inlämnad, 1 Avstämd.' },
    { t: [28, 262, 720, 110], h: 'Per team', x: 'Stapeln visar hur stor del som är inlämnad eller avstämd.' },
    { t: [12, 388, 582, 34], h: 'Sök och filtrera', x: 'På person, team och status.' },
    { t: [22, 470, 102, 26], h: 'Personen', x: 'Klicka för att öppna planen, t.ex. Anna Svensson.' },
    { t: [124, 471, 80, 24], h: 'inget konto', x: 'Personen kan inte logga in än. Admin skapar konton.' },
    { t: [640, 470, 120, 26], h: 'Nästa uppföljning', x: 'Den närmaste i personens förflyttningar.' },
  ],
})}`,
)

page(
  'samord',
  'Avstämningen',
  'När en plan är inlämnad bokar du ett samtal. Efteråt markerar du planen som avstämd och skriver vad ni kom fram till.',
  `
<div class="cols" style="grid-template-columns: 280px 1fr">
  <div>
    ${steps([
      '<b>Öppna planen</b> från listan på Kompetensplaner, t.ex. Anna Svensson.',
      '<b>Gå igenom planen</b> tillsammans: Nu, Mål, Hur och önskemålen.',
      'Tryck <b>Markera som avstämd</b>. Det går att ångra.',
      '<b>Skriv anteckningar</b> från avstämningen. Personen ser dem i sin plan.',
    ])}
    ${tip('Ändrar personen planen efter avstämningen märks den med <i>Ändrad efter avstämningen</i> i listan.', 'info')}
  </div>
  <div>
    ${fig('av-huvud', 530, {
      gr: 215,
      notes: [
        { t: [714, 28, 196, 34], h: 'Markera som avstämd', x: 'Status blir Avstämd, med datum och ditt namn.' },
        { t: [36, 90, 66, 22], s: 'b', lw: 260, x0: 0, h: 'Inlämnad', x: 'Anna har lämnat in. Datumet står till höger.' },
      ],
    })}
    <div style="height:12px"></div>
    ${fig('av-anteckningar', 530, {
      gr: 215, crop: [0, 0, 1032, 210],
      notes: [{ t: [28, 72, 975, 130], h: 'Anteckningar från avstämningen', x: 'T.ex. <i>Bra plan. Vi tittar på testkursen igen i vår.</i>' }],
    })}
  </div>
</div>`,
)

page(
  'samord',
  'Att följa upp',
  'Förflyttningar vars uppföljning har passerat, eller kommer inom 14 dagar. Klara och strukna visas inte.',
  `
${fig('s-uppfolj', 620, {
  gr: 260,
  notes: [
    { t: 'passerat', h: '10 dagar sedan', x: 'Rött när uppföljningen har passerat.' },
    { t: [171, 190, 400, 60], h: 'Vem och vad', x: 'Lisa Berg, Test 2 → 3, med Hur.' },
    { t: 'knapp', h: 'Lägg till uppföljning', x: 'Öppnar dialogen nedan.' },
  ],
})}
<div class="cols" style="grid-template-columns: 1fr 1fr; margin-top: 14px">
  <div>
    ${fig('s-uppfolj-dialog', 300, {
      gr: 200,
      notes: [
        { t: 'datum', h: 'Datum', x: 'I dag som förslag.' },
        { t: 'text', h: 'Vad har hänt?', x: 'Skrivs i radens logg.' },
        { t: 'status', h: 'Ny status', x: 'T.ex. Pågår eller Klar.' },
      ],
    })}
  </div>
  <div>
    ${tip('<b>Samma logg överallt:</b> uppföljningen syns i personens plan under <i>Uppföljningslogg</i>, och för samordnare och admin.', 'info')}
    ${tip('<b>Översikten</b> visar samordnaren raden <i>1 uppföljning har passerat</i> under <i>Att hålla koll på</i>.')}
    ${tip('Antalet dagar framåt (14) ändras under Kompetensmatris › Inställningar.', 'info')}
  </div>
</div>`,
)

page(
  'samord',
  'Flera vill samma, Sårbarheter och Hinder',
  'Tre flikar som sammanfattar vad planerna säger. Allt räknas på planperioden.',
  `
<div class="cols" style="grid-template-columns: 1fr 215px; gap: 20px">
  <div>
    <h3 class="h3"><span class="badge">A</span> Flera vill samma</h3>
    ${fig('s-flera', 560, {
      gr: 260, crop: [0, 135, 1036, 165],
      notes: [
        { t: [26, 190, 200, 40], h: 'Frontend/klient', x: 'Området där flera vill höja sig.' },
        { t: [800, 192, 202, 30], h: '3 vill höja sig · Skapa kurs', x: 'Öppnar kursdialogen för området.' },
        { t: [26, 235, 410, 22], h: 'Vilka', x: 'Anna 2 → 3, Kalle 2 → 3, Lisa 4 → 5.' },
        { t: [26, 262, 290, 20], h: 'Kursledare?', x: 'Visar den som kan hålla kurs i området.' },
      ],
    })}
    <h3 class="h3" style="margin-top:12px"><span class="badge">B</span> Sårbarheter</h3>
    ${fig('s-sarbar', 560, {
      gr: 260, crop: [0, 135, 1036, 315],
      notes: [
        { t: [26, 190, 480, 66], h: 'Backend/server · Hög', x: 'Bara Anna är på 4 eller mer, och hon vill trappa ned. Efter förflyttningarna: Kalle.' },
        { t: [26, 282, 240, 66], h: 'Test · Medel', x: 'Ingen på 4 eller mer, varken nu eller efter förflyttningarna.' },
        { t: [26, 372, 280, 66], h: 'Frontend/klient · Medel', x: 'Bara Lisa Berg. Svart text: inte akut.' },
      ],
    })}
    <h3 class="h3" style="margin-top:12px"><span class="badge">C</span> Hinder</h3>
    ${fig('s-hinder', 560, {
      gr: 260, crop: [0, 135, 1036, 115],
      notes: [
        { t: [26, 190, 400, 22], h: 'Tiden räckte inte · 1', x: 'Typ av hinder och hur många.' },
        { t: [30, 215, 275, 22], h: 'Lisa Berg · Test', x: '<i>Mycket i UppdragY just nu.</i>' },
      ],
    })}
  </div>
  <div>
    ${tip('<b>Flera vill samma</b> visar områden där minst 3 vill höja sig. Ett bra underlag för att planera en kurs. Gränsen ändras i Inställningar.', 'info')}
    ${tip('<b>Sårbarhet</b> = en nyckelkompetens med prioritet Hög eller Medel där högst en person har nivå 4 eller mer, nu eller efter de planerade förflyttningarna.', 'warn')}
    ${tip('<b>Hinder</b> kommer från nästa periods plan. Där visar <i>Förra målet</i> om målet nåddes. Nåddes det inte, eller bara delvis, väljer personen vad som hindrade: <i>Tiden räckte inte, Uppdragen gav inget tillfälle, Ingen passande kurs, Ändrade prioriteringar</i> eller <i>Annat</i>.')}
  </div>
</div>`,
)

page(
  'samord',
  'Matrisen: alla planer på en gång',
  'Personer mot nyckelkompetenser. Cellen visar Nu → Mål och färgen visar Nu: ju mörkare, desto högre nivå.',
  `
<div class="cols" style="grid-template-columns: 1fr 250px; gap: 20px">
<div>
${fig('s-matris', 525, {
  gr: 250, crop: [0, 80, 1036, 590],
  notes: [
    { t: [712, 146, 292, 32], h: 'Filter', x: 'Team och kompetenstyp.' },
    { t: [278, 218, 138, 42], h: 'Anna, Grunder i C#: 5', x: 'Mörkast = nivå 5. Ingen förändring.' },
    { t: [418, 262, 162, 40], h: 'Kalle, Frontend: 2 → 3', x: 'Nu 2, Mål 3: en förflyttning.' },
    { t: [582, 218, 168, 42], h: 'Anna, Backend: 5 → 3', x: 'Nedtrappning. Därför en sårbarhet.' },
    { t: [12, 300, 260, 170], h: 'Tomma rader', x: 'Joe, Mohammed, Sara och Johan har inte påbörjat sina planer.' },
    { t: [12, 518, 1008, 100], h: 'Summering', x: 'Nivå 4 eller mer (rött när för få), förväntad nivå och antal svar.' },
    { t: [30, 630, 730, 24], h: 'Färgskala 0–5', x: '' },
  ],
})}
</div>
<div>
  <h3 class="h3">Läs matrisen så här</h3>
  ${steps(['Leta efter <b>röda siffror</b> i summeringen: där behövs fler på nivå 4.', 'Följ en <b>kolumn</b> för att se hela gruppen i en nyckelkompetens.', 'Följ en <b>rad</b> för att se en persons hela plan i korthet.'], 'small')}
  ${tip('<b>Exportera till Excel</b> (i den riktiga appen, inte i demon): filen <i>Kompetensmatris 2026.xlsx</i> med flikarna Sammanfattning, Matris, Planer (med filter, bra för pivottabeller) och Uppföljningar.', 'info')}
  ${tip('Klicka på ett namn för att öppna personens plan.')}
</div>
</div>`,
)

page(
  'samord',
  'Översikten och sökningen',
  'Det viktigaste kommer till dig: samordnaren får egna rader på Översikten, och sökningen hittar områden och kurser.',
  `
<div class="cols" style="grid-template-columns: 455px 1fr">
  <div>
    <h3 class="h3"><span class="badge">A</span> Översikt › Att hålla koll på</h3>
    ${fig('o-koll', 250, {
      gr: 205, crop: [0, 0, 422, 300],
      notes: [
        { t: [26, 70, 330, 22], h: 'Kompetensplaner', x: 'Bara för samordnare och admin, överst i kortet.' },
        { t: [26, 100, 200, 28], h: 'Uppföljningar', x: 'som har passerat.' },
        { t: [26, 135, 330, 28], h: 'Inte inlämnade', x: '5 planer, sista dag 14 januari.' },
        { t: [26, 168, 230, 28], h: 'Flera vill samma', x: 'Frontend/klient. Klicka för fliken.' },
        { t: [26, 200, 380, 95], h: 'Planeringen', x: 'Det vanliga för planerare: överbeläggning med mera.' },
      ],
    })}
  </div>
  <div>
    <h3 class="h3"><span class="badge">B</span> Sök efter <i>async</i></h3>
    ${fig('o-sok', 370, {
      gr: 200, crop: [0, 80, 680, 360],
      notes: [
        { t: [12, 84, 660, 50], h: 'Sök', x: 'Ctrl K överallt i appen.' },
        { t: [12, 155, 360, 38], h: 'Flikar', x: 'Alla, Kompetensmatris, Kurser …' },
        { t: [12, 212, 660, 105], h: 'Kompetensmatris', x: 'Området Async/await. Öppnar panelen i matrisen.' },
        { t: [12, 332, 660, 100], h: 'Kurser', x: 'Kursen med datum och kursledare.' },
      ],
    })}
    <h3 class="h3" style="margin-top:8px"><span class="badge">C</span> Kommande kurser <span class="muted small">· för alla, på Översikten</span></h3>
    ${fig('o-kurser', 370, { gr: 200, notes: [
      { t: [26, 72, 980, 30], h: 'Kursen', x: 'Klicka för att se den och anmäla intresse.' },
    ] })}
  </div>
</div>`,
)

// ---------------------------------------------------------------- Snabbreferens
page(
  'ref',
  'Snabbreferens',
  'Skalor, statusar och vanliga frågor på ett ställe.',
  `
<div class="cols" style="grid-template-columns: 1fr 1fr 1fr">
  <div>
    <h3 class="h3">Nivåskalan</h3>
    <table class="ref">
      ${['Ingen erfarenhet eller vill lämna området', 'Väldigt lite erfarenhet, kan göra lite själv', 'Grundläggande förståelse, kan göra mer själv men behöver lite stöd', 'Kan använda i enklare projekt, mesta delen utan stöd', 'Självständig och trygg, kan göra allt utan stöd', 'Expert, kan stötta och lära ut till andra'].map((t, i) => `<tr><td><span class="lv lv${i}">${i}</span></td><td>${t}</td></tr>`).join('')}
    </table>
    <p class="fine">Texterna ändras under Kompetensmatris › Inställningar.</p>
    <h3 class="h3">Prioritet och förväntad nivå</h3>
    <table class="ref">
      <tr><td><span class="pill hi">Hög</span></td><td>4–5</td></tr>
      <tr><td><span class="pill">Medel</span></td><td>3</td></tr>
      <tr><td><span class="pill lo">Låg</span></td><td>1–2</td></tr>
      <tr><td><span class="pill lo">Ingen</span></td><td>0</td></tr>
    </table>
  </div>
  <div>
    <h3 class="h3">Förändring (Mål − Nu)</h3>
    <table class="ref">
      <tr><td>0</td><td>Ingen förändring</td></tr>
      <tr><td>+1</td><td>Liten ökad kunskap</td></tr>
      <tr><td>+2</td><td>Medel ökad kunskap</td></tr>
      <tr><td>+3 eller mer</td><td>Stor ökad kunskap</td></tr>
      <tr><td>−1 …</td><td>Liten, Medel eller Stor nedtrappning</td></tr>
    </table>
    <h3 class="h3">Planens status</h3>
    <table class="ref">
      <tr><td><b>Ej påbörjad</b></td><td>Ingen plan, eller en tom plan</td></tr>
      <tr><td><b>Utkast</b></td><td>Påbörjad, inte inlämnad</td></tr>
      <tr><td><b>Inlämnad</b></td><td>Personen har lämnat in</td></tr>
      <tr><td><b>Avstämd</b></td><td>Samtalet är gjort</td></tr>
    </table>
    <h3 class="h3">Förflyttningens status</h3>
    <p class="small">Planerad · Pågår · Klar · Pausad · Struken</p>
    <h3 class="h3">Vad hindrade? <span class="muted small">(när förra målet inte nåddes)</span></h3>
    <p class="small">Tiden räckte inte · Uppdragen gav inget tillfälle · Ingen passande kurs · Ändrade prioriteringar · Annat</p>
  </div>
  <div>
    <h3 class="h3">Vanliga frågor</h3>
    <dl class="faq">
      <dt>Jag hittar inte Min kompetensplan.</dt><dd>Ditt konto är inte kopplat till en person. Be admin koppla det under Admin › Användare.</dd>
      <dt>Planen säger att jag inte ingår.</dt><dd>Planperioden gäller vissa resurstyper och team. Fråga utbildningssamordnaren.</dd>
      <dt>Vem läser min plan?</dt><dd>Du, utbildningssamordnare och admin. Planerare ser bara önskemålen. Mina anteckningar ser bara du.</dd>
      <dt>Syns det i ändringsloggen?</dt><dd>Bara att planen ändrades, inte vad, och bara för samma personer.</dd>
      <dt>Varför ser jag bara siffror i Nivåer?</dt><dd>Planerare ser antal, och först vid minst 3 svar. Namnen ser bara samordnare och admin.</dd>
      <dt>Min kompetens finns inte i matrisen.</dt><dd>Lägg till en <i>Egen rad</i> i planen. Samordnaren kan flytta in den i trädet.</dd>
    </dl>
  </div>
</div>`,
)

// ---------------------------------------------------------------- HTML
const total = pages.length
const toc = []
pages.forEach((p, i) => {
  if (p.cover) return
  const last = toc[toc.length - 1]
  if (!last || last.sec !== p.sec) toc.push({ sec: p.sec, page: i + 1, titles: [p.title] })
  else last.titles.push(p.title)
})

const body = pages
  .map((p, i) => {
    if (p.cover)
      return `<section class="page cover">
  <div class="cover-left">
    <div class="brand"><span class="logo"><i></i><i></i><i></i></span> PULS <span style="font-weight:500;opacity:.75">· Planering, Uppdrag, Lärande, Samtal</span></div>
    <h1>Lathund<br><span>Kompetenser, kompetensmatrisen och kompetensplaner</span></h1>
    <p class="sub">Så fungerar det – steg för steg, med bilder och exempel. För alla medarbetare, planerare och utbildningssamordnare.</p>
    <ol class="toc">${toc.map((t) => `<li style="--c:${SECTIONS[t.sec].color}"><span class="tn">${SECTIONS[t.sec].name}</span><span class="tt">${t.titles.length > 1 ? `${t.titles.length} sidor` : t.titles[0]}</span><span class="tp">${t.page}</span></li>`).join('')}</ol>
    <p class="ver">Version 1.30 · december 2026 · Skärmbilderna är från demoversionen.</p>
  </div>
  <div class="cover-right">
    <img src="shots/m-karta.png" class="c1">
    <img src="shots/s-matris.png" class="c2">
    <img src="shots/pl-rader.png" class="c3">
  </div>
</section>`
    const S = SECTIONS[p.sec]
    return `<section class="page" style="--c:${S.color}">
  <header class="ph"><span class="sec">${S.name}</span><h1>${p.title}</h1></header>
  ${p.lead ? `<p class="lead">${p.lead}</p>` : ''}
  <div class="content">${p.body}</div>
  <footer class="pf"><span>Lathund · Kompetenser, kompetensmatrisen och kompetensplaner</span><span>${i + 1} / ${total}</span></footer>
</section>`
  })
  .join('\n')

const html = `<!DOCTYPE html><html lang="sv"><head><meta charset="utf-8"><title>Lathund – kompetenser och kompetensplaner</title>
<link rel="stylesheet" href="style.css"></head><body>
${body}
<script>const META = ${JSON.stringify(META)};</script>
<script src="engine.js"></script>
</body></html>`
fs.writeFileSync('lathund.html', html)
console.log('sidor', total)
