// Lägger pilar, förklaringar och förstoringar ovanpå skärmbilderna. Körs i webbläsaren innan PDF:en skrivs ut.
/* global META */
const ACC = '#e0480b'
const NS = 'http://www.w3.org/2000/svg'
const svgEl = (tag, attrs) => {
  const e = document.createElementNS(NS, tag)
  for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, v)
  return e
}
const clamp = (v, a, b) => Math.max(a, Math.min(b, v))

function marker(svg) {
  const defs = svgEl('defs', {})
  const m = svgEl('marker', { id: 'ah', viewBox: '0 0 10 10', refX: '8.5', refY: '5', markerWidth: '7', markerHeight: '7', orient: 'auto-start-reverse' })
  m.appendChild(svgEl('path', { d: 'M0,0 L10,5 L0,10 z', fill: ACC }))
  defs.appendChild(m)
  svg.appendChild(defs)
}

function layoutFig(el) {
  const shot = el.dataset.shot
  const m = META[shot]
  if (!m) {
    el.textContent = `Bild saknas: ${shot}`
    return
  }
  // Beskärning: [x, y, b, h] i bildens punkter. Målen räknas om till den beskurna bilden.
  const crop = el.dataset.crop ? JSON.parse(el.dataset.crop) : [0, 0, m.w, m.h]
  const [cx0, cy0, cw, ch] = crop
  const w = +el.dataset.w
  const s = w / cw
  const ih = ch * s
  const gl = +(el.dataset.gl || 0), gr = +(el.dataset.gr || 0), gt = +(el.dataset.gt || 0), gb = +(el.dataset.gb || 0)
  const notes = JSON.parse(el.dataset.notes || '[]')
  const zooms = JSON.parse(el.dataset.zooms || '[]')
  el.style.width = `${gl + w + gr}px`

  const img = document.createElement('div')
  img.className = 'shot'
  Object.assign(img.style, {
    left: `${gl}px`, top: `${gt}px`, width: `${w}px`, height: `${ih}px`,
    backgroundImage: `url(shots/${shot}.png)`, backgroundSize: `${m.w * s}px ${m.h * s}px`,
    backgroundPosition: `${-cx0 * s}px ${-cy0 * s}px`, backgroundRepeat: 'no-repeat',
  })
  el.appendChild(img)

  const under = svgEl('svg', { class: 'ov' })
  el.appendChild(under)
  const rectOf = (t, pad = 0) => {
    const r = typeof t === 'string' ? m.t[t] : t
    if (!r) {
      console.warn('saknar mål', shot, t)
      return null
    }
    return [gl + (r[0] - cx0 - pad) * s, gt + (r[1] - cy0 - pad) * s, (r[2] + pad * 2) * s, (r[3] + pad * 2) * s]
  }

  // Förstoringar: en ruta med samma bild, större, och en streckad linje till källan.
  for (const z of zooms) {
    const src = typeof z.t === 'string' ? m.t[z.t] : z.t
    if (!src) continue
    const pad = z.pad ?? 6
    const [sx, sy, sw, sh] = [src[0] - pad, src[1] - pad, src[2] + pad * 2, src[3] + pad * 2]
    const f = z.f ?? 2
    const zw = sw * s * f, zh = sh * s * f
    const zx = gl + z.at[0], zy = gt + z.at[1]
    const R = rectOf([sx, sy, sw, sh])
    under.appendChild(svgEl('rect', { x: R[0], y: R[1], width: R[2], height: R[3], rx: 5, fill: 'none', stroke: ACC, 'stroke-width': 2, 'stroke-dasharray': '5 4' }))
    const c1 = [R[0] + R[2] / 2, R[1] + R[3] / 2]
    const c2 = [zx + zw / 2, zy + zh / 2]
    // Linjen går från källans kant till förstoringens kant.
    const edge = (rect, from, to) => {
      const [x, y, ww, hh] = rect
      const dx = to[0] - from[0], dy = to[1] - from[1]
      const tx = dx ? (dx > 0 ? x + ww - from[0] : x - from[0]) / dx : Infinity
      const ty = dy ? (dy > 0 ? y + hh - from[1] : y - from[1]) / dy : Infinity
      const t = Math.min(Math.abs(tx), Math.abs(ty))
      return [from[0] + dx * t, from[1] + dy * t]
    }
    const p1 = edge(R, c1, c2)
    const p2 = edge([zx, zy, zw, zh], c2, c1)
    under.appendChild(svgEl('line', { x1: p1[0], y1: p1[1], x2: p2[0], y2: p2[1], stroke: ACC, 'stroke-width': 2, 'stroke-dasharray': '5 4' }))
    const d = document.createElement('div')
    d.className = 'zoom'
    Object.assign(d.style, {
      left: `${zx}px`, top: `${zy}px`, width: `${zw}px`, height: `${zh}px`,
      backgroundImage: `url(shots/${shot}.png)`,
      backgroundSize: `${m.w * s * f}px ${m.h * s * f}px`,
      backgroundPosition: `${-sx * s * f}px ${-sy * s * f}px`,
    })
    const tag = document.createElement('span')
    tag.className = 'zoom-tag'
    tag.textContent = z.label ?? `Förstoring ×${f}`
    d.appendChild(tag)
    el.appendChild(d)
  }

  const over = svgEl('svg', { class: 'ov' })
  marker(over)
  el.appendChild(over)

  // Förklaringarna
  const items = []
  notes.forEach((n, i) => {
    const R = rectOf(n.t, n.pad ?? 3)
    if (!R) return
    const side = n.s || 'r'
    const lab = document.createElement('div')
    lab.className = `note side-${side}`
    lab.innerHTML = `<span class="num">${n.n ?? i + 1}</span><div>${n.h ? `<b>${n.h}</b>` : ''}${n.x ? `<span>${n.x}</span>` : ''}</div>`
    let lw = n.lw
    if (side === 'l') lw = lw ?? gl - 34
    if (side === 'r') lw = lw ?? gr - 34
    lw = lw ?? 200
    lab.style.width = `${lw}px`
    el.appendChild(lab)
    const h = lab.offsetHeight
    let x, y
    if (side === 'l') x = gl - 34 - lw + 6
    if (side === 'r') x = gl + w + 28
    if (side === 'l' || side === 'r') y = (n.y != null ? gt + n.y * s : R[1] + R[3] / 2 - 14)
    if (side === 't') (x = n.x0 != null ? gl + n.x0 : R[0] + R[2] / 2 - lw / 2), (y = 0)
    if (side === 'b') (x = n.x0 != null ? gl + n.x0 : R[0] + R[2] / 2 - lw / 2), (y = gt + ih + 30)
    if (side === 'in') (x = gl + n.at[0]), (y = gt + n.at[1])
    items.push({ n, R, side, lab, lw, h, x, y })
  })
  // Undvik överlapp i kolumnerna
  for (const side of ['l', 'r']) {
    const list = items.filter((i) => i.side === side && i.n.y == null).sort((a, b) => a.y - b.y)
    let bottom = -Infinity
    for (const it of list) {
      it.y = Math.max(it.y, bottom + 10, 0)
      bottom = it.y + it.h
    }
  }
  for (const side of ['t', 'b']) {
    const list = items.filter((i) => i.side === side && i.n.x0 == null).sort((a, b) => a.x - b.x)
    let right = -Infinity
    for (const it of list) {
      it.x = Math.max(it.x, right + 12, gl - 10)
      right = it.x + it.lw
    }
  }
  // Numrera i den ordning läsaren ser dem: vänster, ovanför, höger, nedanför, inuti.
  if (!notes.some((n) => n.n != null)) {
    const order = { l: 0, t: 1, r: 2, b: 3, in: 4 }
    const key = (it) => (it.side === 't' || it.side === 'b' ? it.x : it.y)
    items
      .slice()
      .sort((a, b) => order[a.side] - order[b.side] || key(a) - key(b))
      .forEach((it, i) => (it.lab.querySelector('.num').textContent = i + 1))
  }
  let maxB = gt + ih + gb
  for (const it of items) {
    it.lab.style.left = `${it.x}px`
    it.lab.style.top = `${it.y}px`
    maxB = Math.max(maxB, it.y + it.h)
  }
  el.style.height = `${maxB + 4}px`

  for (const it of items) {
    const { R, side, n } = it
    if (n.hl !== false) over.appendChild(svgEl('rect', { x: R[0], y: R[1], width: R[2], height: R[3], rx: 6, fill: 'rgba(224,72,11,0.07)', stroke: ACC, 'stroke-width': 2.2 }))
    const by = it.y + 11 // mitt på siffran
    let a, b
    if (side === 'l') (a = [it.x + it.lw + 4, by]), (b = [R[0] - 2, clamp(by, R[1] + 3, R[1] + R[3] - 3)])
    if (side === 'r') (a = [it.x - 4, by]), (b = [R[0] + R[2] + 2, clamp(by, R[1] + 3, R[1] + R[3] - 3)])
    if (side === 't') (a = [it.x + 11, it.y + it.h + 3]), (b = [clamp(it.x + 11, R[0] + 4, R[0] + R[2] - 4), R[1] - 2])
    if (side === 'b') (a = [it.x + 11, it.y - 3]), (b = [clamp(it.x + 11, R[0] + 4, R[0] + R[2] - 4), R[1] + R[3] + 2])
    if (side === 'in') {
      const cx = it.x + it.lw / 2, cy = it.y + it.h / 2
      b = [clamp(cx, R[0], R[0] + R[2]), clamp(cy, R[1], R[1] + R[3])]
      if (b[1] === R[1] || b[1] === R[1] + R[3]) b[1] += b[1] === R[1] ? -2 : 2
      else b[0] += b[0] === R[0] ? -2 : 2
      a = [clamp(b[0], it.x, it.x + it.lw), clamp(b[1], it.y, it.y + it.h)]
      if (a[1] === it.y || a[1] === it.y + it.h) a[1] += a[1] === it.y ? -3 : 3
      else a[0] += a[0] === it.x ? -3 : 3
    }
    if (n.arrow === false) continue
    let d
    if (side === 'l' || side === 'r') {
      const mx = (a[0] + b[0]) / 2
      d = `M${a[0]},${a[1]} C${mx},${a[1]} ${mx},${b[1]} ${b[0]},${b[1]}`
    } else if (side === 't' || side === 'b') {
      const my = (a[1] + b[1]) / 2
      d = `M${a[0]},${a[1]} C${a[0]},${my} ${b[0]},${my} ${b[0]},${b[1]}`
    } else d = `M${a[0]},${a[1]} L${b[0]},${b[1]}`
    over.appendChild(svgEl('path', { d, fill: 'none', stroke: 'white', 'stroke-width': 5, 'stroke-linecap': 'round' }))
    over.appendChild(svgEl('path', { d, fill: 'none', stroke: ACC, 'stroke-width': 2, 'marker-end': 'url(#ah)' }))
  }
}

window.addEventListener('load', () => {
  document.querySelectorAll('.fig').forEach(layoutFig)
  document.body.dataset.ready = '1'
})
