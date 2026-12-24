const $ = (q, el = document) => el.querySelector(q), $$ = (q, el = document) => [...el.querySelectorAll(q)];
const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const mod = (a, n) => ((a % n) + n) % n;
const calm = matchMedia('(prefers-reduced-motion: reduce)');
const MAPS = [['forest', 'Forest'], ['canyon', 'Canyons'], ['beach', 'Beach'], ['ice', 'Ice map']];
const shot = (map, look) => `maps/${map}/${look}.webp`;   // look '00' is the game without shaders
let D;

fetch('data.json?v=12').then(r => r.json()).then(async d => {
  D = d; D.themes.unshift({ id: 'flow', name: 'Flow' });
  try { await Promise.all([document.fonts.load('400 20px Arimo'), document.fonts.load('700 20px Arimo')]); } catch (e) {}
  demo(); shaders(); themes(); modList();
});

/* ================= the menus ================= */
function demo() {
  const stage = $('#stage'), fit = $('#fit'), screen = $('#screen'), scene = $('#scene'), laser = $('#laser'), note = $('#demo-note');
  const S = { mode: 'pc', cat: 'Home', sub: {}, on: new Set(['Speed Boost', 'Long Arms']), fav: ['Speed Boost', 'Long Arms', 'Platforms', 'Third Person'], page: 0, q: '', look: -1, tab: 0, map: 'forest', room: true };
  const subsOf = c => c === 'Mods' ? { Favourites: S.fav.map(find), 'Enabled Mods': [...S.on].map(find).filter(Boolean), ...D.mods }
    : c === 'Shaders' ? { Shaders: D.shaders } : c === 'Mini Games' ? D.games
    : c === 'Soundboard' ? Object.fromEntries(Object.entries(D.sounds).map(([k, v]) => [k, v.map(n => [n, k, 'S'])]))
    : c === 'Settings' ? { Settings: [['Theme', 'How the hand menu looks. Everyone with Flow sees your theme.', 'V', 'Flow'], ['Buttons per page', 'Fewer = bigger buttons.', 'V', '5'], ['Menu hand', 'Which hand holds the menu.', 'V', 'Left'], ['Follow you', 'Drifts back in front of you when you turn away.', 'V', 'On'], ['Opacity', 'How solid the panel is.', 'V', '100%'], ['Size', 'Or drag the bottom-right corner of the PC menu.', 'V', '100%']] } : {};
  const all = () => [...Object.values(D.mods).flat(), ...D.shaders];
  const find = n => all().find(m => m[0] === n);
  const CATS = [['Home', 'Home'], ['Mods', 'Mods'], ['Shaders', 'Folder'], ['Mini Games', 'Folder'], ['Soundboard', 'Sound'], ['Players', 'Players'], ['Settings', 'Settings'], ['Friends', 'Players']];
  const isOn = m => m[0] === 'Shaders' ? S.look >= 0 : S.on.has(m[0]);
  const label = m => m[0] === 'Next look' && S.look >= 0 ? 'Next look' : m[0];
  const desc = m => m[0] === 'Next look' && S.look >= 0 ? 'Now: ' + D.looks[S.look][1] + '. F8.' : m[1];
  const subName = () => S.sub[S.cat] || Object.keys(subsOf(S.cat))[S.cat === 'Mods' ? 2 : 0];
  const items = () => S.q ? all().filter(m => (m[0] + m[1]).toLowerCase().includes(S.q.toLowerCase())) : subsOf(S.cat)[subName()] || [];
  const title = () => S.q ? 'Search' : S.cat === 'Home' ? 'Dashboard' : S.cat;
  const HINT = { Home: 'Your room at a glance', Players: 'Join a room to see players', Settings: 'Change how the menus look and work', Soundboard: 'Click a sound to play it, click again to stop', Friends: 'Sign in to see your friends' };
  const stats = () => [['Room', S.room ? 'FLOW' : '-'], ['Lobby', S.room ? 'Private' : 'Offline'], ['Players', S.room ? '4' : '0'], ['Refresh rate', '90 Hz']];
  const act = (a, v) => `data-a="${a}" data-v="${esc(v)}"`;

  /* ----- PC menu, 980 x 620 ----- */
  function pcCards(list) {
    if (!list.length) return `<p class="none">${S.q ? 'No buttons match that' : 'Nothing here yet'}</p>`;
    return `<div class="pc-cards">${list.map(m => `<button class="${isOn(m) ? 'on' : ''}" ${act('use', m[0])}><b>${esc(label(m))}</b><span>${esc(desc(m))}</span>${m[2] === 'V' ? `<i>${m[3]}</i>` : isOn(m) ? '<i>ON</i>' : ''}</button>`).join('')}</div>`;
  }
  const pcDash = () => `<div class="pc-stats">${stats().map(s => `<div><span>${s[0]}</span><b>${s[1]}</b></div>`).join('')}</div>
    <h4>Favourite mods</h4><div class="pc-favs">${S.fav.map(n => `<button class="${S.on.has(n) ? 'on' : ''}" ${act('use', n)}>${n}${S.on.has(n) ? '<i>ON</i>' : ''}</button>`).join('')}</div>
    <h4>Room &amp; player</h4><div class="pc-room"><div><span>Colour code</span><p><em>9 4 1</em><em class="pill">Apply</em></p><span>Type 3 digits (0-9) for red, green and blue.</span></div><div><span>Join a room</span><p><em>Room code</em><button class="pill" ${act('join', '')}>Join</button></p></div></div>`;
  const pcBody = () => {
    const subs = Object.keys(subsOf(S.cat));
    const tabs = !S.q && subs.length > 1 ? `<div class="pc-tabs">${subs.map(s => `<button class="${s === subName() ? 'on' : ''}" ${act('sub', s)}>${s}</button>`).join('')}</div>` : '';
    return tabs + `<div class="pc-scroll">${!S.q && S.cat === 'Home' ? pcDash() : pcCards(items())}</div>`;
  };
  const pcSub = () => S.q ? `Results for "${esc(S.q)}"` : HINT[S.cat] || 'Click to switch on. Click the name for settings';
  function pc() {
    return `<div class="pc"><div class="pc-side"><b class="t">Flow</b><span>${VERSION}</span><div class="pc-nav">${CATS.map(([c, i]) => `<button class="${c === S.cat && !S.q ? 'on' : ''}" ${act('cat', c)}>${icon(i, 20)}${c}</button>`).join('')}</div><div class="pc-status">Online</div></div>
      <div class="pc-main"><div class="pc-head"><div><h3>${title()}</h3><p>${pcSub()}</p></div><label>${icon('Search', 16, '#b8c2d9')}<input type="text" placeholder="Search mods" aria-label="Search mods" maxlength="24" value="${esc(S.q)}"></label><button class="pill" ${act('off', '')}>Disconnect</button></div><div class="pc-body">${pcBody()}</div></div></div>`;
  }

  /* ----- Deck OS, 1000 x 600 (1 unit = 1 mm) ----- */
  function deck() {
    const subs = Object.keys(subsOf(S.cat)), hasTabs = subs.length > 1, list = S.cat === 'Home' ? [] : items();
    const pages = Math.max(1, Math.ceil(list.length / 9)); S.page = Math.min(S.page, pages - 1);
    const VIS = 5, cur = subs.indexOf(subName()); S.tab = Math.max(0, Math.min(S.tab, Math.max(0, subs.length - VIS)));
    const cards = list.slice(S.page * 9, S.page * 9 + 9).map(m => `<button class="${isOn(m) ? 'on' : ''}" ${act('use', m[0])}><b class="${m[0].length > 15 ? 'sm' : ''}">${esc(label(m))}</b><span>${esc(m[2] === 'V' ? m[3] : desc(m))}</span></button>`).join('');
    return `<div class="dk"><div class="dk-side"><b class="t">Flow</b><span>${VERSION}</span><div class="dk-nav">${CATS.map(([c, i]) => `<button class="${c === S.cat ? 'on' : ''}" ${act('cat', c)}>${icon(i, 21)}${c}</button>`).join('')}</div><div class="dk-status${S.room ? ' in' : ''}">${S.room ? 'Private lobby' : 'Offline'}</div></div>
      <div class="dk-main"><div class="dk-head"><div><h3>${S.cat === 'Home' ? 'Dashboard' : S.cat}</h3><p>${HINT[S.cat] || 'Click to switch on. Hold grip + click for settings'}</p></div><span class="b">${icon('Refresh', 18)}Recenter</span><span class="b">${icon('Search', 18)}Search</span><button class="b" ${act('off', '')}>Disconnect</button></div>
      ${hasTabs ? `<div class="dk-tabs"><button class="ar" aria-label="Scroll tabs left" ${act('tab', -1)}>${icon('Left', 21)}</button>${subs.slice(S.tab, S.tab + VIS).map(s => `<button class="${s === subs[cur] ? 'on' : ''}" ${act('sub', s)}>${s}</button>`).join('')}<button class="ar end" aria-label="Scroll tabs right" ${act('tab', 1)}>${icon('Right', 21)}</button></div>` : ''}
      ${S.cat === 'Home' ? `<div class="dk-stats">${stats().map(s => `<div><span>${s[0]}</span><b>${s[1]}</b></div>`).join('')}</div><h4>Favourite mods</h4><div class="dk-favs">${S.fav.map(n => `<button class="${S.on.has(n) ? 'on' : ''}" ${act('use', n)}>${n}${S.on.has(n) ? '<i>On</i>' : ''}</button>`).join('')}</div>`
        : list.length ? `<div class="dk-cards">${cards}</div>` : '<p class="none">Nothing here yet</p>'}
      ${pages > 1 ? `<div class="dk-pages"><button aria-label="Previous page" ${act('page', -1)}>${icon('Left', 20)}</button><span>${S.page + 1} / ${pages}</span><button aria-label="Next page" ${act('page', 1)}>${icon('Right', 20)}</button></div>` : ''}</div></div>`;
  }

  /* ----- hand menu as a solid 3D slab ----- */
  let rx = 6, ry = -24;
  function hand() {
    fit.innerHTML = '<div class="slab" role="img" aria-label="Flow hand menu, drag to turn it"></div>';
    const slab = $('.slab', fit), t = D.themes.find(x => x.id === 'flow'), w = 380, h = 580;
    const layer = (z, l, shade) => {
      const c = document.createElement('canvas'); paintTheme(c, t, w, h, 6, 0, l);
      if (shade) { const g = c.getContext('2d'); g.setTransform(1, 0, 0, 1, 0, 0); g.globalCompositeOperation = 'source-atop'; g.fillStyle = `rgba(4,5,10,${shade})`; g.fillRect(0, 0, c.width, c.height); }
      c.style.transform = `translateZ(${z}px)`; slab.append(c);
    };
    for (let z = -14; z < 0; z += 1) layer(z, 'body', .5);
    layer(0, 'body');
    for (let z = 0; z < 6; z += 1) layer(z, 'edge', .45);
    layer(6, 'top'); turn();
  }
  const turn = () => { const s = $('.slab', fit); if (s) s.style.transform = `rotateX(${rx}deg) rotateY(${ry}deg)`; };
  let drag = null;
  stage.addEventListener('pointerdown', e => { if (S.mode === 'hand') { drag = [e.clientX, e.clientY]; stage.setPointerCapture(e.pointerId); } });
  stage.addEventListener('pointermove', e => {
    if (drag) { ry = Math.max(-62, Math.min(62, ry + (e.clientX - drag[0]) * .35)); rx = Math.max(-35, Math.min(35, rx - (e.clientY - drag[1]) * .3)); drag = [e.clientX, e.clientY]; turn(); }
    if (S.mode === 'deck' && e.pointerType === 'mouse') {
      const r = stage.getBoundingClientRect(), x = e.clientX - r.left, y = e.clientY - r.top, ox = r.width * .86, oy = r.height + 10;
      laser.hidden = false; laser.style.cssText = `left:${ox}px;top:${oy}px;width:${Math.hypot(x - ox, y - oy)}px;transform:rotate(${Math.atan2(y - oy, x - ox)}rad)`;
    }
  });
  const drop = () => drag = null;
  stage.addEventListener('pointerup', drop); stage.addEventListener('pointercancel', drop);
  stage.addEventListener('pointerleave', () => laser.hidden = true);

  function size() {
    const [w, h] = { pc: [980, 620], deck: [1000, 600], hand: [380, 580] }[S.mode];
    const W = stage.clientWidth, H = stage.clientHeight, m = W < 700 ? 12 : W * .035;
    let k = Math.min((W - m * 2) / w, (H - m * 2) / h, 1.15) * (S.mode === 'hand' ? .88 : 1);
    if (W < 700 && S.mode !== 'hand') k = Math.max(k, .6);   // phones: readable, swipe sideways
    fit.style.cssText = `width:${w * k}px;height:${h * k}px`; fit.firstElementChild.style.scale = k;
  }
  const NOTES = { pc: 'Click around, it works. Turn on Shaders and the scene behind it changes.', deck: 'In VR you point a laser at this from your other hand.', hand: 'Drag to turn it.' };
  function render() {
    const act = document.activeElement, keep = fit.contains(act) && act.dataset.a ? [act.dataset.a, act.dataset.v] : null;
    const sc = $('.pc-scroll', fit), st = sc ? sc.scrollTop : 0, tb = $('.pc-tabs', fit), tl = tb ? tb.scrollLeft : 0;
    if (S.mode === 'hand') hand(); else fit.innerHTML = S.mode === 'pc' ? pc() : deck();
    if (sc && $('.pc-scroll', fit) && !S.moved) $('.pc-scroll', fit).scrollTop = st;
    if ($('.pc-tabs', fit)) $('.pc-tabs', fit).scrollLeft = tl;
    S.moved = false; size();
    if (keep) { const b = $$('[data-a]', fit).find(b => b.dataset.a === keep[0] && b.dataset.v === keep[1]); if (b) b.focus({ preventScroll: true }); }
  }
  function look(i) { S.look = i; scene.src = shot(S.map, i < 0 ? '00' : D.looks[i][0]); }
  fit.addEventListener('click', e => {
    const b = e.target.closest('[data-a]'); if (!b) return; const { a, v } = b.dataset;
    if (a === 'cat') { S.cat = v; S.q = ''; S.page = 0; S.tab = 0; S.moved = true; }
    if (a === 'sub') { S.sub[S.cat] = v; S.page = 0; S.moved = true; }
    if (a === 'tab') S.tab += +v;
    if (a === 'page') S.page = Math.max(0, S.page + +v);
    if (a === 'off') S.room = false;
    if (a === 'join') S.room = true;
    if (a === 'use') {
      if (v === 'Shaders') look(S.look < 0 ? 0 : -1);
      else if (v === 'Next look') look(mod(S.look + 1, 40));
      else if (v === 'Previous look') look(mod(S.look < 0 ? 39 : S.look - 1, 40));
      else { const m = find(v); if (m && m[2] === 'T') S.on.has(v) ? S.on.delete(v) : S.on.add(v); }
    }
    render();
  });
  fit.addEventListener('input', e => { S.q = e.target.value; $('.pc-head h3', fit).textContent = title(); $('.pc-head p', fit).textContent = S.q ? `Results for "${S.q}"` : HINT[S.cat] || 'Click to switch on. Click the name for settings'; $('.pc-body', fit).innerHTML = pcBody(); });
  $$('#modes button').forEach(b => b.addEventListener('click', () => {
    S.mode = stage.dataset.mode = b.dataset.mode; laser.hidden = true; S.q = ''; screen.scrollLeft = 0;
    $$('#modes button').forEach(o => o.setAttribute('aria-pressed', o === b)); note.textContent = NOTES[S.mode]; render();
  }));
  const maps = $('#maps');
  maps.innerHTML = MAPS.map(([id, n]) => `<button data-map="${id}" aria-pressed="${id === S.map}">${n}</button>`).join('');
  maps.addEventListener('click', e => { const b = e.target.closest('button'); if (!b) return; S.map = b.dataset.map; $$('button', maps).forEach(o => o.setAttribute('aria-pressed', o === b)); look(S.look); });
  note.textContent = NOTES.pc; render(); new ResizeObserver(size).observe(stage);
}

/* ================= shader looks ================= */
function shaders() {
  const box = $('#compare'), a = $('#cmp-after'), b = $('#cmp-before'), r = $('#cmp-range'), list = $('#looks'), N = D.looks.length;
  let look = 0, map = 0;
  const cut = () => box.style.setProperty('--x', r.value + '%');
  r.addEventListener('input', cut); cut();
  list.innerHTML = D.looks.map((l, i) => `<button data-i="${i}"><i style="background-position:${(l[0] - 1) % 8 / 7 * 100}% ${Math.floor((l[0] - 1) / 8) / 4 * 100}%"></i><span>${l[1]}</span></button>`).join('');
  const thumbs = () => $$('i', list).forEach(t => t.style.backgroundImage = `url(maps/${MAPS[map][0]}/thumbs.webp)`);   // one picture holds all 40, so changing map is one request
  function show() {
    const l = D.looks[look], [id, name] = MAPS[map];
    a.src = shot(id, l[0]); a.alt = `${name} with the ${l[1]} shader`; b.src = shot(id, '00'); b.alt = `${name} without shaders`;
    $('#map-name').textContent = name; $('#look-name').textContent = l[1]; $('#look-desc').textContent = l[2]; $('#look-count').textContent = `${look + 1} / ${N}`;
    $('#map-prev').setAttribute('aria-label', 'Previous map: ' + MAPS[mod(map - 1, 4)][1]); $('#map-next').setAttribute('aria-label', 'Next map: ' + MAPS[mod(map + 1, 4)][1]);
    $$('button', list).forEach((x, k) => x.setAttribute('aria-pressed', k === look));
    for (const [m, k] of [[map, look + 1], [map, look - 1], [map + 1, look], [map - 1, look]]) new Image().src = shot(MAPS[mod(m, 4)][0], D.looks[mod(k, N)][0]);   // the next click is instant
  }
  const goLook = d => { look = mod(look + d, N); show(); }, goMap = d => { map = mod(map + d, 4); thumbs(); show(); };
  $('#map-prev').addEventListener('click', () => goMap(-1)); $('#map-next').addEventListener('click', () => goMap(1));
  $('#look-prev').addEventListener('click', () => goLook(-1)); $('#look-next').addEventListener('click', () => goLook(1));
  list.addEventListener('click', e => { const x = e.target.closest('button'); if (x) { look = +x.dataset.i; show(); } });
  thumbs(); show();
}

/* ================= themes ================= */
function themes() {
  const T = D.themes, N = T.length, cv = $$('#covers canvas'), name = $('#theme-name'), root = $('#carousel');
  let cur = 0, seen = false;   // Flow's own look is first
  const paint = (time = 0, only) => [-1, 0, 1].forEach((o, i) => { if (only && o) return; const c = cv[i], w = c.clientWidth, h = c.clientHeight; if (w) paintTheme(c, T[mod(cur + o, N)], w, h, 0, time); });
  function go(i) {
    cur = mod(i, N); name.textContent = T[cur].name; $('#theme-canvas').setAttribute('aria-label', T[cur].name + ' hand menu');
    $('.prev').setAttribute('aria-label', 'Previous theme: ' + T[mod(cur - 1, N)].name); $('.next').setAttribute('aria-label', 'Next theme: ' + T[mod(cur + 1, N)].name);
    paint(performance.now() / 1000);
  }
  $('.prev').addEventListener('click', () => go(cur - 1)); $('.next').addEventListener('click', () => go(cur + 1));
  new IntersectionObserver(e => seen = e[0].isIntersecting, { threshold: .4 }).observe(root);
  addEventListener('keydown', e => { if (!seen || /INPUT|TEXTAREA/.test(e.target.tagName)) return; if (e.key === 'ArrowLeft') go(cur - 1); if (e.key === 'ArrowRight') go(cur + 1); });
  let sx = null; root.addEventListener('touchstart', e => sx = e.touches[0].clientX, { passive: true });
  root.addEventListener('touchend', e => { const d = e.changedTouches[0].clientX - sx; if (Math.abs(d) > 45) go(cur + (d < 0 ? 1 : -1)); });
  new ResizeObserver(() => paint()).observe($('#covers'));
  setInterval(() => { if (seen && !calm.matches && !document.hidden && T[cur].parts && T[cur].parts.some(p => p.cycle)) paint(performance.now() / 1000, true); }, 50);   // some themes change colour
  go(cur);
}

function modList() {
  const rows = { ...D.mods, Soundboard: Object.values(D.sounds).flat().map(n => [n]) };
  $('#mod-list').innerHTML = Object.entries(rows).map(([k, v]) => `<div><dt>${k}</dt><dd>${v.map(m => esc(m[0])).join(', ')}</dd></div>`).join('');
}
