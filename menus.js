/* Draws Flow's menus from the mod's own numbers.
   Themes: a port of Themes/ThemeRenderer.cs. Glass menu: Menus/HandMenu/HandMenu.cs.
   PC menu and Deck OS: Menus/PcMenu/DesktopMenu.cs and Menus/DeckOS/DeckOS.cs. */
const FONT = 'Arimo, "Liberation Sans", Arial, sans-serif';
const CAP = 0.716;            // capital height of the menu font
const VERSION = 'v0.1.0';

/* ---------- icons (Drawing/Icons.cs, 24x24 grid, 2 unit strokes) ---------- */
const ICONS = {
  Home: 'M3.5 11 12 3.8 20.5 11M6 9V20H18V9',
  Search: 'M4 10.5a6.5 6.5 0 1 0 13 0a6.5 6.5 0 1 0-13 0M15.3 15.3 20.5 20.5',
  Mods: 'M5 3.5H9A1.5 1.5 0 0 1 10.5 5V9A1.5 1.5 0 0 1 9 10.5H5A1.5 1.5 0 0 1 3.5 9V5A1.5 1.5 0 0 1 5 3.5ZM15 3.5H19A1.5 1.5 0 0 1 20.5 5V9A1.5 1.5 0 0 1 19 10.5H15A1.5 1.5 0 0 1 13.5 9V5A1.5 1.5 0 0 1 15 3.5ZM5 13.5H9A1.5 1.5 0 0 1 10.5 15V19A1.5 1.5 0 0 1 9 20.5H5A1.5 1.5 0 0 1 3.5 19V15A1.5 1.5 0 0 1 5 13.5ZM15 13.5H19A1.5 1.5 0 0 1 20.5 15V19A1.5 1.5 0 0 1 19 20.5H15A1.5 1.5 0 0 1 13.5 19V15A1.5 1.5 0 0 1 15 13.5Z',
  Players: 'M8 8a4 4 0 1 0 8 0a4 4 0 1 0-8 0M4.5 21a7.5 7 0 0 1 15 0',
  Settings: 'M3 6H21M3 12H21M3 18H21',
  Sound: 'M9 18V5L21 3V16M3 18a3 3 0 1 0 6 0a3 3 0 1 0-6 0M15 16a3 3 0 1 0 6 0a3 3 0 1 0-6 0',
  Folder: 'M3 19V5H9L11 7.5H21V19Z',
  Left: 'M15 18 9 12 15 6', Right: 'M9 18 15 12 9 6',
  Back: 'M20 12H4M10 6 4 12 10 18',
  Logout: 'M9 21H5V3H9M16 17 21 12 16 7M21 12H9',
  Close: 'M6 6 18 18M18 6 6 18',
  Refresh: 'M16 5.07A8 8 0 1 1 6.86 5.87M16 1.8V5.4H12.4'
};
const DOTS = { Settings: [[8, 6], [16, 12], [10, 18]] };
const icon = (n, s, c = '#fff') => `<svg viewBox="0 0 24 24" width="${s}" height="${s}" fill="none" stroke="${c}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${ICONS[n]}"/>${(DOTS[n] || []).map(d => `<circle cx="${d[0]}" cy="${d[1]}" r="2.6" fill="${c}" stroke="none"/>`).join('')}</svg>`;
function canvasIcon(g, n, x, y, s, c) {
  g.save(); g.translate(x - s / 2, y - s / 2); g.scale(s / 24, s / 24);
  g.strokeStyle = g.fillStyle = c; g.lineWidth = 2; g.lineCap = g.lineJoin = 'round';
  g.stroke(new Path2D(ICONS[n]));
  for (const d of DOTS[n] || []) { g.beginPath(); g.arc(d[0], d[1], 2.6, 0, 7); g.fill(); }
  g.restore();
}

/* ---------- theme files ---------- */
const hex = h => [0, 2, 4, 6].map(i => parseInt(h.slice(i, i + 2) || 'FF', 16));
const css = c => `rgba(${c[0] | 0},${c[1] | 0},${c[2] | 0},${c[3] / 255})`;
const HOME = ['Mods', 'Shaders', 'Mini Games', 'Soundboard', 'Settings', 'Players', 'Friends'];
const MODSUBS = ['Favourites', 'Enabled Mods', 'Movement', 'Help & Safety', 'VR Rig', 'Room', 'Macros', 'Multiplayer', 'Visual', 'Misc', 'Rig', 'Fun'];

function themeView(t) {
  const has = r => t.parts.some(p => p.role === r);
  if (has('category')) return { rows: MODSUBS, cats: [...HOME, 'Search'], on: 0 };
  return { rows: has('search') ? HOME : ['Search', ...HOME], cats: [] };
}
function shown(p, v) {
  const i = p.index || 0;
  if (p.role === 'slot' || p.role === 'slotmark') return i < v.rows.length;
  if (p.role === 'category' || p.role === 'categorymark') return i < v.cats.length;
  return true;
}
function themeBounds(t) {
  const v = themeView(t); let x0 = 9, x1 = -9, y0 = 9, y1 = -9;
  for (const p of t.parts) {
    if (p.kind === 'text' || !shown(p, v)) continue;
    x0 = Math.min(x0, p.x - p.w / 2); x1 = Math.max(x1, p.x + p.w / 2);
    y0 = Math.min(y0, p.y - p.h / 2); y1 = Math.max(y1, p.y + p.h / 2);
  }
  return { x0, x1, y0, y1 };
}
/* Turns the row-by-row outline into a path. Neighbouring rows are joined edge to edge so it stays smooth. */
const shapeCache = new WeakMap();
function shapePath(p) {
  let path = shapeCache.get(p); if (path) return path;
  path = new Path2D();
  const rows = p.shape.split(';').map(r => r ? r.split(',').map(s => s.split('-').map(Number)) : []);
  const n = rows.length;
  const used = rows.map(r => r.map(() => false));
  for (let y = 0; y < n; y++) for (let k = 0; k < rows[y].length; k++) {
    if (used[y][k]) continue;
    const run = []; let cy = y, ck = k;
    while (true) {                       // follow this strip upwards while it stays one piece
      used[cy][ck] = true; run.push([cy, rows[cy][ck]]);
      if (cy + 1 >= n) break;
      const [a, b] = rows[cy][ck];
      const next = rows[cy + 1].map((r, i) => [r, i]).filter(([r]) => r[0] < b && r[1] > a);
      if (next.length !== 1 || used[cy + 1][next[0][1]]) break;
      const back = rows[cy].filter(r => r[0] < next[0][0][1] && r[1] > next[0][0][0]);
      if (back.length !== 1) break;
      const [c, d] = next[0][0];
      if (Math.abs(c - a) > n / 6 || Math.abs(d - b) > n / 6) break;   // a real step, not a curve
      cy++; ck = next[0][1];
    }
    const e = 0.06, f = run[0], l = run[run.length - 1];
    path.moveTo(f[1][0], f[0] - e);
    for (const [ry, r] of run) path.lineTo(r[0], ry + .5);
    path.lineTo(l[1][0], l[0] + 1 + e); path.lineTo(l[1][1], l[0] + 1 + e);
    for (let i = run.length - 1; i >= 0; i--) path.lineTo(run[i][1][1], run[i][0] + .5);
    path.lineTo(f[1][1], f[0] - e); path.closePath();
  }
  path.n = n; shapeCache.set(p, path); return path;
}
function cycleAt(list, period, time) {
  const k = list.split(',').map(s => hex(s.trim())), f = ((time / period) % 1) * k.length;
  const a = Math.floor(f) % k.length, b = (a + 1) % k.length, u = f - Math.floor(f);
  return k[a].map((v, i) => v + (k[b][i] - v) * u);
}
/* layer: undefined = everything, 'body' = background only, 'top' = buttons, words and icons, 'edge' = button shapes only */
function drawTheme(g, t, s, ox, oy, time = 0, layer) {
  const v = themeView(t), X = x => ox + x * s, Y = y => oy - y * s;
  const isBody = p => p.role === 'decor';
  const labelled = new Set(), width = {}, area = {};
  const key = p => p.role + '#' + (p.index || 0);
  for (const p of t.parts) {
    if (p.kind === 'text' || p.kind === 'icon') labelled.add(key(p));
    else width[key(p)] = Math.max(width[key(p)] || 0, p.w);
  }
  const widest = Math.max(.1, 1.15 * Math.max(0, ...t.parts.filter(p => p.role === 'slot' && p.kind !== 'text').map(p => p.w))) || .2;
  const words = [];
  for (const p of t.parts) {
    if (!shown(p, v)) continue;
    if (layer === 'body' && !isBody(p) || (layer === 'top' || layer === 'edge') && isBody(p) || layer === 'edge' && (p.kind === 'text' || p.kind === 'icon')) continue;
    const x = X(p.x - p.w / 2), y = Y(p.y + p.h / 2), w = p.w * s, h = p.h * s;
    if (p.kind === 'text') {
      const text = p.role === 'title' ? 'Flow' : p.role === 'version' ? VERSION : p.role === 'disconnect' ? 'Disconnect'
        : p.role === 'slot' ? v.rows[p.index || 0] : p.role === 'category' ? v.cats[p.index || 0]
        : p.role === 'return' ? (p.text ? 'Home' : '') : p.text || '';
      if (!text) continue;
      let room = p.w; const bw = width[key(p)];
      if (!['title', 'version', 'decor'].includes(p.role) && bw && room < bw * .5) room = bw * .92;
      room = Math.min(Math.max(room, .01), widest);
      let fs = Math.min((p.cap || p.h) / CAP, p.h * 1.2 / 1.15);
      const str = p.caps ? text.toUpperCase() : text;
      const style = `${p.italic ? 'italic ' : ''}${p.bold ? 700 : 400} `;
      g.font = style + `100px ${FONT}`;
      const need = g.measureText(str).width / 100 * fs;
      if (need > room) fs *= Math.max(.45, room / need);
      words.push({ p, str, style, fs, room });
      continue;
    }
    if (p.kind === 'icon') {
      const n = { home: 'Home', search: 'Search', back: 'Back', left: 'Left', right: 'Right', logout: 'Logout', close: 'Close' }[p.icon];
      if (n) words.push({ icon: n, x: X(p.x), y: Y(p.y), s: Math.min(w, h) * .8, c: css(hex(p.color)) });
      continue;
    }
    (area[key(p)] = area[key(p)] || []).push(p);
    if (p.role === 'category' && (p.index || 0) === v.on && p.kind !== 'frame') continue;   // an open one hides its button
    let a = hex(p.color || 'FFFFFFFF'), b = p.color2 ? hex(p.color2) : a;
    if (p.cycle && p.cycleTime) { a = cycleAt(p.cycle, p.cycleTime, time); b = p.cycle2 ? cycleAt(p.cycle2, p.cycleTime, time) : a; }
    let fill = css(a);
    if (b !== a) {
      const gr = p.kind === 'shape' ? g.createLinearGradient(0, Y(p.y + p.h / 2), 0, Y(p.y - p.h / 2)) : g.createLinearGradient(0, y, 0, y + h);
      gr.addColorStop(0, css(a)); gr.addColorStop(1, css(b)); fill = gr;
    }
    if (p.kind === 'shape') {
      const path = shapePath(p), n = path.n, m = new Path2D();
      m.addPath(path, new DOMMatrix([w / n, 0, 0, -h / n, x, y + h]));
      g.fillStyle = fill; g.fill(m);
    } else if (p.kind === 'frame') {
      const th = Math.max(.0005, p.thickness || 0) * s; g.strokeStyle = fill; g.lineWidth = th;
      g.strokeRect(x + th / 2, y + th / 2, w - th, h - th);
    } else {
      g.fillStyle = fill; g.beginPath(); g.roundRect(x, y, w, h, Math.min((p.radius || 0) * s, w / 2, h / 2)); g.fill();
    }
  }
  // every row the same size, like the game does
  for (const r of ['slot', 'category']) {
    const l = words.filter(o => o.p && o.p.role === r); if (!l.length) continue;
    const m = Math.min(...l.map(o => o.fs)); l.forEach(o => o.fs = m);
  }
  g.textBaseline = 'alphabetic';
  for (const o of words) {
    if (o.icon) { canvasIcon(g, o.icon, o.x, o.y, o.s, o.c); continue; }
    const { p } = o; g.font = o.style + o.fs * s + `px ${FONT}`; g.fillStyle = css(hex(p.color || 'FFFFFFFF'));
    const al = p.align || 'center'; g.textAlign = al;
    const x = al === 'left' ? p.x - o.room / 2 : al === 'right' ? p.x + o.room / 2 : p.x;
    g.fillText(o.str, X(x), Y(p.y) + o.fs * s * CAP / 2);
  }
  if (layer === 'body' || layer === 'edge') return;
  // buttons with no picture of their own get a plain one
  const tc = t.parts.find(p => p.kind === 'text' && p.role === 'disconnect') || t.parts.find(p => p.kind === 'text' && p.role === 'slot') || t.parts.find(p => p.kind === 'text');
  const col = tc ? css(hex(tc.color || 'FFFFFFFF')) : '#fff';
  for (const k in area) {
    if (labelled.has(k)) continue;
    const role = k.split('#')[0], p = area[k][0], big = Math.max(p.w, p.h);
    let n = { return: 'Back', disconnect: 'Logout', search: 'Search', home: 'Home' }[role], sz = Math.min(p.w, p.h) * .6;
    if (role === 'disconnect' && big > .03) n = null;
    if ((role === 'prev' || role === 'next')) {
      if (p.h > p.w * 2.5) { n = role === 'prev' ? 'Left' : 'Right'; sz = p.w * .55; }
      else { g.font = `700 ${p.h * .7 * s}px ${FONT}`; g.textAlign = 'center'; g.fillStyle = col; g.fillText(role === 'prev' ? '<' : '>', X(p.x), Y(p.y) + p.h * .24 * s); }
    }
    if (n) canvasIcon(g, n, X(p.x), Y(p.y), sz * s, col);
  }
}

/* ---------- Flow's own glass hand menu ---------- */
function drawGlassHand(g, s, ox, oy, layer) {
  const face = !layer || layer === 'top';
  const W = .2, H = .28, E = .01, G = .0045, Sq = .028, R = .014, C = .0045;
  const X = x => ox + x * s, Y = y => oy - y * s;
  const box = (x, y, w, h, r, a, b) => { const gr = g.createLinearGradient(0, Y(y + h / 2), 0, Y(y - h / 2)); gr.addColorStop(0, a); gr.addColorStop(1, b); g.fillStyle = gr; g.beginPath(); g.roundRect(X(x - w / 2), Y(y + h / 2), w * s, h * s, r * s); g.fill(); };
  const btn = (x, y, w, h) => box(x, y, w, h, C, 'rgb(74,82,107)', 'rgb(50,56,74)');
  const pic = (...a) => { if (face) canvasIcon(...a); };
  const text = (t, x, y, sz, al, c, b) => { if (!face) return; g.font = `${b ? 700 : 400} ${sz * s}px ${FONT}`; g.textAlign = al; g.fillStyle = c; g.fillText(t, X(x), Y(y) + sz * s * CAP / 2); };
  g.textBaseline = 'alphabetic';
  if (!layer || layer === 'body') {
  box(0, 0, W, H, R, '#2b3042', '#12141f');
  g.strokeStyle = 'rgba(255,255,255,.07)'; g.lineWidth = Math.max(1, s * .0006); g.beginPath(); g.roundRect(X(-W / 2), Y(H / 2), W * s, H * s, R * s); g.stroke();
  }
  if (layer === 'body') return;
  const top = H / 2 - E - .018, bot = -top, right = W / 2 - E - .002, hx = right - Sq / 2, sx = hx - Sq - G, px = sx - Sq - G, dr = px - Sq / 2 - G, dl = -right;
  const sub = '#b8c2d9';
  btn((dl + dr) / 2, top, dr - dl, Sq); text('Disconnect', (dl + dr) / 2, top, .0102, 'center', '#fff', 1);
  for (const [n, x] of [['Players', px], ['Search', sx], ['Home', hx]]) { btn(x, top, Sq, Sq); pic(g, n, X(x), Y(top + (n === 'Home' ? .0015 : 0)), Sq * .5 * s, '#fff'); }
  if (face) box(hx, top - Sq * .36, Sq * .32, .0013, .0006, '#fff', '#fff');
  const ct = top - Sq / 2 - .0032, inner = W - E * 2;
  text('Home', -inner / 2, ct - .0065, .0107, 'left', sub, 1);
  if (face) box(inner / 2 - .0225, ct - .0065, .011, .005, .0025, sub, sub); if (face) box(inner / 2 - .0115, ct - .0065, .005, .005, .0025, 'rgba(184,194,217,.3)', 'rgba(184,194,217,.3)');
  const lt = ct - .0158, lb = bot + .025, n = 5, bh = (lt - lb - (n - 1) * G) / n;
  [['Mods', '18 sections'], ['Shaders', '9 buttons'], ['Mini Games', '4 sections'], ['Soundboard', '4 sections'], ['Settings', '10 sections']].forEach(([a, b], i) => {
    const y = lt - bh / 2 - i * (bh + G); btn(0, y, inner, bh);
    text(a, -inner / 2 + .009, y + bh * .15, .0105, 'left', '#fff', 1); text(b, -inner / 2 + .009, y - bh * .22, .0072, 'left', sub, 0);
    pic(g, 'Right', X(inner / 2 - .015), Y(y), .013 * s, sub);
  });
  btn(-right + Sq / 2, bot, Sq, Sq); pic(g, 'Left', X(-right + Sq / 2), Y(bot), Sq * .5 * s, '#fff');
  btn(hx, bot, Sq, Sq); pic(g, 'Right', X(hx), Y(bot), Sq * .5 * s, '#fff');
  btn(0, bot, right * 2 - Sq * 2 - G * 2, Sq); text('Home', 0, bot, .0102, 'center', '#fff', 1);
}
/* Fits a theme into a canvas of w x h css pixels. */
function paintTheme(cv, t, w, h, pad = 0, time = 0, layer) {
  const d = Math.min(2, window.devicePixelRatio || 1) * (w < 200 ? 1.5 : 1);
  if (cv.width !== Math.round(w * d) || cv.height !== Math.round(h * d)) { cv.width = Math.round(w * d); cv.height = Math.round(h * d); }
  const g = cv.getContext('2d'); g.setTransform(d, 0, 0, d, 0, 0); g.clearRect(0, 0, w, h);
  const b = t.parts ? themeBounds(t) : { x0: -.1, x1: .1, y0: -.14, y1: .14 };
  const s = Math.min((w - pad * 2) / (b.x1 - b.x0), (h - pad * 2) / (b.y1 - b.y0));
  const ox = w / 2 - (b.x0 + b.x1) / 2 * s, oy = h / 2 + (b.y0 + b.y1) / 2 * s;
  if (t.parts) drawTheme(g, t, s, ox, oy, time, layer); else drawGlassHand(g, s, ox, oy, layer);
}
