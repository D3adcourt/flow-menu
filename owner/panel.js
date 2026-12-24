/* ============================================================
   Flow owner — panel.js
   Vanilla SPA. No framework, no bundler. Loads once, drives
   the authenticated panel against /owner/api/*. All requests
   carry the session cookie (set by /owner/callback).
   ============================================================ */

'use strict';

const $  = (q, el = document) => el.querySelector(q);
const $$ = (q, el = document) => [...el.querySelectorAll(q)];
const esc = s => String(s ?? '').replace(/[&<>"]/g, c =>
  ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));

/* ------------------------------------------------------------
   HTTP helpers — every request carries the owner session cookie.
   Responses:
     200 -> JSON
     401 -> not logged in, show gate
     403 -> logged in but not allowed, show denied
     4xx/5xx -> throw with server-provided { error } if any
   ------------------------------------------------------------ */
async function api(path, opts = {}) {
  const res = await fetch(`/owner/api${path}`, {
    credentials: 'same-origin',
    headers: { 'accept': 'application/json', ...(opts.headers || {}) },
    ...opts,
  });
  if (res.status === 401) { show('gate'); throw new UnauthenticatedError(); }
  if (res.status === 403) {
    const me = await res.json().catch(() => ({}));
    showDenied(me.user?.name);
    throw new ForbiddenError(me);
  }
  const ct = res.headers.get('content-type') || '';
  const body = ct.includes('application/json') ? await res.json() : await res.text();
  if (!res.ok) throw new Error(body?.error || `${res.status} ${res.statusText}`);
  return body;
}
class UnauthenticatedError extends Error {}
class ForbiddenError extends Error {}

const get   = p          => api(p);
const post  = (p, body)  => api(p, { method: 'POST',   body: JSON.stringify(body), headers: { 'content-type': 'application/json' } });
const patch = (p, body)  => api(p, { method: 'PATCH',  body: JSON.stringify(body), headers: { 'content-type': 'application/json' } });
const del   = p          => api(p, { method: 'DELETE' });

/* ------------------------------------------------------------
   Toast
   ------------------------------------------------------------ */
let toastTimer = 0;
function toast(msg, kind) {
  const t = $('#toast');
  t.textContent = msg;
  t.classList.toggle('err', kind === 'err');
  t.classList.add('on');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => t.classList.remove('on'), 2400);
}

/* ------------------------------------------------------------
   View switcher
   ------------------------------------------------------------ */
function show(view) {
  for (const id of ['gate', 'denied', 'panel']) {
    const el = document.getElementById(`${id}-root`);
    if (el) el.classList.toggle('hide', id !== view);
  }
}
function showDenied(name) {
  const w = $('#denied-who');
  if (w) w.textContent = name || 'this account';
  show('denied');
}

/* ------------------------------------------------------------
   Time formatter — relative first, absolute on hover
   ------------------------------------------------------------ */
const S = 1000, M = 60 * S, H = 60 * M, D = 24 * H;
function rel(ts) {
  const d = Date.now() - new Date(ts).getTime();
  if (d < 45 * S) return 'just now';
  if (d < 90 * S) return 'a minute ago';
  if (d < 45 * M) return `${Math.round(d / M)}m ago`;
  if (d < 90 * M) return 'an hour ago';
  if (d < 22 * H) return `${Math.round(d / H)}h ago`;
  if (d < 48 * H) return 'yesterday';
  if (d < 14 * D) return `${Math.round(d / D)}d ago`;
  return new Date(ts).toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
}
function abs(ts) {
  return new Date(ts).toLocaleString(undefined, {
    year: 'numeric', month: 'short', day: 'numeric',
    hour: '2-digit', minute: '2-digit',
  });
}

/* ------------------------------------------------------------
   App state
   ------------------------------------------------------------ */
const S0 = {
  me:     null,                 // { id, name, avatar, role }
  people: [],                   // [{ id, name, tag, role, added_at, last_seen, meta }]
  rules:  [],                   // [{ id, name, desc, on, danger }]
  log:    [],                   // [{ id, at, who, action, target, denied, note }]
  logFilter: '',
};

/* ------------------------------------------------------------
   Load / render — each slice fetches and renders itself.
   ------------------------------------------------------------ */
async function boot() {
  try {
    const { user, role } = await get('/me');
    S0.me = { ...user, role };
    $('#who-name').textContent = `${user.name}  ·  ${role}`;
    show('panel');
    await Promise.all([loadPeople(), loadRules(), loadLog(), loadStats()]);
  } catch (e) {
    if (e instanceof UnauthenticatedError || e instanceof ForbiddenError) return;
    bannerErr(`Couldn't load the panel: ${e.message}`);
  }
}

function bannerErr(msg) {
  const slot = $('#banner-slot');
  slot.innerHTML = `<div class="banner">${esc(msg)}</div>`;
}

/* ---------- People ---------- */
async function loadPeople() {
  try {
    S0.people = await get('/people');
    renderPeople();
  } catch (e) { bannerErr(e.message); }
}
function roleClass(r) { return r === 'owner' ? 'role owner' : r === 'admin' ? 'role admin' : 'role'; }
function renderPeople() {
  const ul = $('#people-list');
  if (!S0.people.length) { ul.innerHTML = `<li class="empty">No one yet. Add someone above.</li>`; return; }
  const canEditRoles = S0.me?.role === 'owner';
  ul.innerHTML = S0.people.map(p => `
    <li class="person" data-id="${esc(p.id)}">
      <div class="line">
        <div>
          <div class="name">${esc(p.name)}${p.tag ? `<span class="soft" style="font-weight:400">#${esc(p.tag)}</span>` : ''}</div>
          <div class="meta">
            ${esc(p.id)}${p.last_seen ? ` · seen ${esc(rel(p.last_seen))}` : ''}${p.added_at ? ` · added ${esc(rel(p.added_at))}` : ''}
          </div>
        </div>
        <span class="${roleClass(p.role)}">${esc(p.role)}</span>
      </div>
      <div class="acts">
        <button data-act="role" ${canEditRoles ? '' : 'disabled'}>Change role</button>
        <button data-act="remove" class="fill">Remove</button>
      </div>
    </li>
  `).join('');
}

$('#people-list').addEventListener('click', ev => {
  const btn = ev.target.closest('button[data-act]');
  if (!btn) return;
  const li = btn.closest('.person'); if (!li) return;
  const person = S0.people.find(p => p.id === li.dataset.id); if (!person) return;
  const act = btn.dataset.act;
  if (act === 'role')   openRoleDialog(person);
  if (act === 'remove') openConfirmDialog(person);
});

$('#add-btn').addEventListener('click', async () => {
  const input = $('#add-input');
  const v = input.value.trim(); if (!v) { input.focus(); return; }
  const btn = $('#add-btn'); btn.disabled = true;
  try {
    const p = await post('/people', { id_or_tag: v });
    S0.people.unshift(p);
    renderPeople();
    input.value = '';
    toast(`Added ${p.name}`);
    loadStats(); loadLog();
  } catch (e) {
    toast(e.message, 'err');
  } finally { btn.disabled = false; }
});

/* ---------- Rules ---------- */
async function loadRules() {
  try {
    S0.rules = await get('/rules');
    renderRules();
  } catch (e) { bannerErr(e.message); }
}
function renderRules() {
  const ul = $('#rules-list');
  if (!S0.rules.length) { ul.innerHTML = `<li class="empty">No rules configured.</li>`; return; }
  ul.innerHTML = S0.rules.map(r => `
    <li class="rule" data-id="${esc(r.id)}">
      <div>
        <b>${esc(r.name)}</b>
        <span>${esc(r.desc)}</span>
      </div>
      <button class="sw ${r.danger ? 'danger' : ''}" role="switch" aria-checked="${r.on ? 'true' : 'false'}" aria-label="${esc(r.name)}"></button>
    </li>
  `).join('');
}
$('#rules-list').addEventListener('click', async ev => {
  const sw = ev.target.closest('.sw'); if (!sw) return;
  const li = sw.closest('.rule'); const id = li.dataset.id;
  const rule = S0.rules.find(r => r.id === id); if (!rule) return;
  const want = !rule.on;
  sw.setAttribute('aria-busy', 'true');
  try {
    const updated = await patch(`/rules/${encodeURIComponent(id)}`, { on: want });
    Object.assign(rule, updated);
    sw.setAttribute('aria-checked', rule.on ? 'true' : 'false');
    toast(`${rule.name} ${rule.on ? 'on' : 'off'}`);
    loadLog();
  } catch (e) {
    toast(e.message, 'err');
  } finally { sw.removeAttribute('aria-busy'); }
});

/* ---------- Log ---------- */
async function loadLog() {
  try {
    S0.log = await get('/log');
    renderLog();
  } catch (e) { bannerErr(e.message); }
}
function renderLog() {
  const ul = $('#log-list');
  const q = S0.logFilter.toLowerCase();
  const rows = q
    ? S0.log.filter(e =>
        [e.who, e.action, e.target, e.note].filter(Boolean).some(v => v.toLowerCase().includes(q)))
    : S0.log;
  if (!rows.length) { ul.innerHTML = `<li class="empty">No events${q ? ' match your search' : ''}.</li>`; return; }
  ul.innerHTML = rows.map(e => `
    <li class="${e.denied ? 'denied' : ''}">
      <div>
        <b>${esc(e.action)}</b>
        <div>${esc(e.who)}${e.target ? ` → ${esc(e.target)}` : ''}${e.note ? ` · ${esc(e.note)}` : ''}</div>
      </div>
      <time title="${esc(abs(e.at))}">${esc(rel(e.at))}</time>
    </li>
  `).join('');
}
$('#log-search').addEventListener('input', ev => {
  S0.logFilter = ev.target.value;
  renderLog();
});

/* ---------- Stats ---------- */
async function loadStats() {
  try {
    const s = await get('/stats');
    $('#stat-owners').textContent  = s.owners ?? 0;
    $('#stat-admins').textContent  = s.admins ?? 0;
    $('#stat-members').textContent = s.members ?? 0;
    $('#stat-today').textContent   = s.events_today ?? 0;
    $('#stat-denied').textContent  = s.denied_today ?? 0;
  } catch (e) { /* non-fatal */ }
}

/* ------------------------------------------------------------
   Role dialog
   ------------------------------------------------------------ */
let dlgTarget = null;
function openRoleDialog(person) {
  dlgTarget = person;
  $('#dlg-title').textContent = 'Change role';
  $('#dlg-sub').textContent   = `Set the role for ${person.name}.`;
  const err = $('#dlg-err'); err.classList.add('hide'); err.textContent = '';
  for (const r of $$('input[name=role]')) r.checked = (r.value === person.role);
  $('#role-dlg').showModal();
}
$('#dlg-cancel').addEventListener('click', () => { $('#role-dlg').close(); dlgTarget = null; });
$('#dlg-ok').addEventListener('click', async () => {
  if (!dlgTarget) return;
  const choice = $$('input[name=role]').find(x => x.checked)?.value;
  if (!choice) { showDlgErr('Pick a role.'); return; }
  const ok = $('#dlg-ok'); ok.disabled = true;
  try {
    const updated = await patch(`/people/${encodeURIComponent(dlgTarget.id)}`, { role: choice });
    const i = S0.people.findIndex(p => p.id === dlgTarget.id);
    if (i >= 0) S0.people[i] = updated;
    renderPeople();
    $('#role-dlg').close();
    toast(`Updated ${updated.name} to ${updated.role}`);
    loadStats(); loadLog();
    dlgTarget = null;
  } catch (e) {
    showDlgErr(e.message);
  } finally { ok.disabled = false; }
});
function showDlgErr(msg) { const e = $('#dlg-err'); e.textContent = msg; e.classList.remove('hide'); }

/* ------------------------------------------------------------
   Remove dialog
   ------------------------------------------------------------ */
let confirmTarget = null;
function openConfirmDialog(person) {
  confirmTarget = person;
  $('#confirm-title').textContent = 'Remove person';
  $('#confirm-sub').textContent   = `${person.name} will lose access to Flow features gated on roles. This can't be undone.`;
  const err = $('#confirm-err'); err.classList.add('hide'); err.textContent = '';
  $('#confirm-dlg').showModal();
}
$('#confirm-cancel').addEventListener('click', () => { $('#confirm-dlg').close(); confirmTarget = null; });
$('#confirm-ok').addEventListener('click', async () => {
  if (!confirmTarget) return;
  const ok = $('#confirm-ok'); ok.disabled = true;
  try {
    await del(`/people/${encodeURIComponent(confirmTarget.id)}`);
    S0.people = S0.people.filter(p => p.id !== confirmTarget.id);
    renderPeople();
    $('#confirm-dlg').close();
    toast(`Removed ${confirmTarget.name}`);
    loadStats(); loadLog();
    confirmTarget = null;
  } catch (e) {
    const err = $('#confirm-err'); err.textContent = e.message; err.classList.remove('hide');
  } finally { ok.disabled = false; }
});

/* ------------------------------------------------------------
   Escape closes any open dialog (built-in) + Ctrl+K focuses search
   ------------------------------------------------------------ */
document.addEventListener('keydown', ev => {
  if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 'k') {
    ev.preventDefault();
    $('#log-search')?.focus();
  }
});

/* ------------------------------------------------------------
   Go
   ------------------------------------------------------------ */
boot();

/* Refresh log every 30s while the tab is visible — lightweight. */
setInterval(() => { if (document.visibilityState === 'visible') { loadLog(); loadStats(); } }, 30_000);
