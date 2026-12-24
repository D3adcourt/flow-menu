/* ============================================================
   Cloudflare Pages Functions handler for /owner/*
     /owner                  -> serves owner/index.html
     /owner/login            -> Discord OAuth authorize redirect
     /owner/callback         -> OAuth code -> session cookie
     /owner/logout           -> clears session, back to gate
     /owner/api/me           -> { user, role }
     /owner/api/people       -> GET list, POST add
     /owner/api/people/:id   -> PATCH role, DELETE remove
     /owner/api/rules        -> GET list
     /owner/api/rules/:id    -> PATCH on
     /owner/api/log          -> GET
     /owner/api/stats        -> GET

   Session: HTTP-only cookie `flow_sess`, HMAC-signed JSON
   payload { id, name, avatar, tag, iat, exp }. Verified every
   request. 24h lifetime. Served Secure, SameSite=Lax so the
   OAuth callback can set it.

   Storage: bound KV namespace `OWNER_KV` with keys
     person:<id>     -> { id, name, tag, role, added_at, last_seen }
     rule:<id>       -> { id, name, desc, on, danger }
     log:<ts>:<rand> -> { at, who, action, target, denied, note }

   Env:
     DISCORD_CLIENT_ID
     DISCORD_CLIENT_SECRET
     SESSION_SECRET           any random 32+ bytes
     OWNERS                   comma-separated Discord user IDs
                              (bootstrap set — anyone here is
                              owner even before KV is populated)
     SITE_ORIGIN              e.g. https://flow-menu.com
   ============================================================ */

interface Env {
  OWNER_KV: KVNamespace;
  ASSETS: Fetcher;
  DISCORD_CLIENT_ID: string;
  DISCORD_CLIENT_SECRET: string;
  SESSION_SECRET: string;
  OWNERS: string;
  SITE_ORIGIN: string;
}

type Role = 'owner' | 'admin' | 'member';
interface Person { id: string; name: string; tag?: string; role: Role; added_at: number; last_seen?: number; }
interface Rule   { id: string; name: string; desc: string; on: boolean; danger?: boolean; }
interface Event_ { id: string; at: number; who: string; action: string; target?: string; denied?: boolean; note?: string; }
interface Session { id: string; name: string; tag?: string; avatar?: string; iat: number; exp: number; }

const JSON_H = { 'content-type': 'application/json; charset=utf-8' };
const SESS_COOKIE = 'flow_sess';
const SESS_TTL = 24 * 60 * 60 * 1000;

const DEFAULT_RULES: Rule[] = [
  { id: 'public_lobbies', name: 'Public lobby lockdown', desc: 'Flow turns itself off in public lobbies.', on: true,  danger: false },
  { id: 'gruesome',       name: 'Gruesome by default',   desc: 'The gore mod is available to everyone.', on: false, danger: true  },
  { id: 'voice_sound',    name: 'Soundboard voice',      desc: 'Soundboard plays through voice chat.',   on: true,  danger: false },
  { id: 'anon_log',       name: 'Anonymous activity',    desc: "Show Discord IDs as masked in the log.", on: false, danger: false },
];

/* ============================================================ */

export const onRequest: PagesFunction<Env> = async (ctx) => {
  const { request, env, next } = ctx;
  const url = new URL(request.url);
  const path = url.pathname;

  try {
    if (path === '/owner' || path === '/owner/')      return servePage(ctx);
    if (path === '/owner/login')                      return login(ctx);
    if (path === '/owner/callback')                   return callback(ctx);
    if (path === '/owner/logout')                     return logout(ctx);
    if (path.startsWith('/owner/api/'))               return api(ctx);
    // asset: fall through to the static asset handler
    return next();
  } catch (e: any) {
    const status = typeof e?.status === 'number' ? e.status : 500;
    return json({ error: e.message || 'server error' }, status);
  }
};

/* ============================================================
   Static page — always serves the gate+panel HTML. The HTML
   itself asks /owner/api/me to decide which view to show.
   ============================================================ */
async function servePage(ctx: EventContext<Env, any, any>) {
  // Let the static asset pipeline deliver /owner/index.html
  const u = new URL(ctx.request.url);
  u.pathname = '/owner/index.html';
  return ctx.env.ASSETS.fetch(new Request(u.toString(), ctx.request));
}

/* ============================================================
   Discord OAuth2
   ============================================================ */
async function login({ request, env }: EventContext<Env, any, any>) {
  const state = crypto.randomUUID();
  const redirect_uri = `${env.SITE_ORIGIN}/owner/callback`;
  const auth = new URL('https://discord.com/oauth2/authorize');
  auth.searchParams.set('client_id', env.DISCORD_CLIENT_ID);
  auth.searchParams.set('redirect_uri', redirect_uri);
  auth.searchParams.set('response_type', 'code');
  auth.searchParams.set('scope', 'identify');
  auth.searchParams.set('state', state);

  const headers = new Headers({ location: auth.toString() });
  headers.append('set-cookie', cookie('flow_oauth', state, 300, true));
  return new Response(null, { status: 302, headers });
}

async function callback({ request, env }: EventContext<Env, any, any>) {
  const url = new URL(request.url);
  const code  = url.searchParams.get('code');
  const state = url.searchParams.get('state');
  const expected = readCookie(request.headers.get('cookie'), 'flow_oauth');
  if (!code || !state || state !== expected) {
    return html(gateError('OAuth state mismatch. Try again.'), 400);
  }

  // exchange code -> access token
  const form = new URLSearchParams();
  form.set('client_id', env.DISCORD_CLIENT_ID);
  form.set('client_secret', env.DISCORD_CLIENT_SECRET);
  form.set('grant_type', 'authorization_code');
  form.set('code', code);
  form.set('redirect_uri', `${env.SITE_ORIGIN}/owner/callback`);

  const tok = await fetch('https://discord.com/api/oauth2/token', {
    method: 'POST',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: form,
  }).then(r => r.json<any>());
  if (!tok?.access_token) return html(gateError('Discord declined the login.'), 403);

  // get the user
  const user = await fetch('https://discord.com/api/users/@me', {
    headers: { authorization: `Bearer ${tok.access_token}` },
  }).then(r => r.json<any>());

  const sess: Session = {
    id:     user.id,
    name:   user.global_name || user.username,
    tag:    user.discriminator && user.discriminator !== '0' ? user.discriminator : undefined,
    avatar: user.avatar ? `https://cdn.discordapp.com/avatars/${user.id}/${user.avatar}.png` : undefined,
    iat:    Date.now(),
    exp:    Date.now() + SESS_TTL,
  };
  const signed = await signSession(sess, env.SESSION_SECRET);

  const headers = new Headers({ location: '/owner' });
  headers.append('set-cookie', cookie(SESS_COOKIE, signed, SESS_TTL / 1000, true));
  headers.append('set-cookie', cookie('flow_oauth', '', 0, true));  // clear state cookie
  return new Response(null, { status: 302, headers });
}

async function logout({ request }: EventContext<Env, any, any>) {
  const headers = new Headers({ location: '/owner' });
  headers.append('set-cookie', cookie(SESS_COOKIE, '', 0, true));
  return new Response(null, { status: 302, headers });
}

/* ============================================================
   API — session-gated by role
   ============================================================ */
async function api(ctx: EventContext<Env, any, any>) {
  const { request, env } = ctx;
  const url = new URL(request.url);
  const path = url.pathname.slice('/owner/api'.length);  // e.g. /people/123
  const method = request.method.toUpperCase();

  // every call starts with session resolve
  const sess = await verifySession(request, env);
  if (!sess) return json({ error: 'unauthenticated' }, 401);

  const role = await resolveRole(sess.id, env);
  const me = { user: { id: sess.id, name: sess.name, tag: sess.tag, avatar: sess.avatar }, role };

  // /me is special — tell the client what we see, even when not permitted
  if (path === '/me') {
    if (role === 'member') return json(me, 403);
    return json(me);
  }
  if (role === 'member') return json({ error: 'forbidden', ...me }, 403);

  // bump last_seen each API call from an owner/admin
  touchLastSeen(sess.id, env).catch(() => {});

  // route
  if (path === '/people'  && method === 'GET')  return json(await listPeople(env));
  if (path === '/people'  && method === 'POST') return json(await addPerson(await request.json(), sess, env));
  const pm = path.match(/^\/people\/([^/]+)$/);
  if (pm && method === 'PATCH')  return json(await changeRole(pm[1], await request.json(), sess, role, env));
  if (pm && method === 'DELETE') return json(await removePerson(pm[1], sess, role, env));

  if (path === '/rules'   && method === 'GET')  return json(await listRules(env));
  const rm = path.match(/^\/rules\/([^/]+)$/);
  if (rm && method === 'PATCH')  return json(await toggleRule(rm[1], await request.json(), sess, env));

  if (path === '/log'     && method === 'GET')  return json(await listLog(env));
  if (path === '/stats'   && method === 'GET')  return json(await stats(env));

  return json({ error: 'not found' }, 404);
}

/* ============================================================
   Role resolution — OWNERS env is the bootstrap set so that
   whoever first signs in can seed the KV. KV wins for everyone
   else.
   ============================================================ */
async function resolveRole(discordId: string, env: Env): Promise<Role> {
  const envOwners = (env.OWNERS || '').split(',').map(s => s.trim()).filter(Boolean);
  if (envOwners.includes(discordId)) return 'owner';
  const p = await env.OWNER_KV.get<Person>(`person:${discordId}`, 'json');
  return p?.role === 'owner' || p?.role === 'admin' ? p.role : 'member';
}

/* ============================================================
   People
   ============================================================ */
async function listPeople(env: Env): Promise<Person[]> {
  const out: Person[] = [];
  let cursor: string | undefined;
  do {
    const page = await env.OWNER_KV.list({ prefix: 'person:', cursor });
    for (const k of page.keys) {
      const p = await env.OWNER_KV.get<Person>(k.name, 'json');
      if (p) out.push(p);
    }
    cursor = page.list_complete ? undefined : page.cursor;
  } while (cursor);
  return out.sort((a, b) => (b.added_at ?? 0) - (a.added_at ?? 0));
}

async function addPerson(body: { id_or_tag?: string }, sess: Session, env: Env): Promise<Person> {
  const raw = (body.id_or_tag || '').trim();
  if (!raw) throw new HttpError(400, 'Enter a Discord ID or username#tag.');

  // 17–19 digit Discord ID?
  const id = /^\d{17,20}$/.test(raw) ? raw : null;
  if (!id) throw new HttpError(400, 'Use a 17–19 digit Discord ID (Discord doesn\'t let apps resolve username#tag anymore).');

  if (await env.OWNER_KV.get(`person:${id}`)) throw new HttpError(409, 'Already on the list.');
  const p: Person = { id, name: id, role: 'member', added_at: Date.now() };
  await env.OWNER_KV.put(`person:${id}`, JSON.stringify(p));
  await writeLog(env, { who: sess.name, action: 'Added person', target: id });
  return p;
}

async function changeRole(id: string, body: { role?: Role }, sess: Session, role: Role, env: Env): Promise<Person> {
  if (role !== 'owner') throw new HttpError(403, 'Only owners can change roles.');
  const next = body.role;
  if (!next || !['owner', 'admin', 'member'].includes(next)) throw new HttpError(400, 'Pick owner, admin, or member.');
  if (id === sess.id && next !== 'owner') throw new HttpError(400, "You can't take your own owner role off.");
  const p = await env.OWNER_KV.get<Person>(`person:${id}`, 'json');
  const updated: Person = p
    ? { ...p, role: next }
    : { id, name: id, role: next, added_at: Date.now() };
  await env.OWNER_KV.put(`person:${id}`, JSON.stringify(updated));
  await writeLog(env, { who: sess.name, action: `Set role: ${next}`, target: id });
  return updated;
}

async function removePerson(id: string, sess: Session, role: Role, env: Env): Promise<{ ok: true }> {
  if (role !== 'owner') throw new HttpError(403, 'Only owners can remove people.');
  if (id === sess.id) throw new HttpError(400, "You can't remove yourself.");
  await env.OWNER_KV.delete(`person:${id}`);
  await writeLog(env, { who: sess.name, action: 'Removed person', target: id });
  return { ok: true };
}

async function touchLastSeen(id: string, env: Env) {
  const p = await env.OWNER_KV.get<Person>(`person:${id}`, 'json');
  if (!p) return;
  p.last_seen = Date.now();
  await env.OWNER_KV.put(`person:${id}`, JSON.stringify(p));
}

/* ============================================================
   Rules
   ============================================================ */
async function listRules(env: Env): Promise<Rule[]> {
  const stored: Record<string, Rule> = {};
  const page = await env.OWNER_KV.list({ prefix: 'rule:' });
  for (const k of page.keys) {
    const r = await env.OWNER_KV.get<Rule>(k.name, 'json');
    if (r) stored[r.id] = r;
  }
  return DEFAULT_RULES.map(d => stored[d.id] || d);
}

async function toggleRule(id: string, body: { on?: boolean }, sess: Session, env: Env): Promise<Rule> {
  const def = DEFAULT_RULES.find(r => r.id === id);
  if (!def) throw new HttpError(404, 'Rule not found.');
  const cur = (await env.OWNER_KV.get<Rule>(`rule:${id}`, 'json')) || def;
  const next: Rule = { ...cur, on: !!body.on };
  await env.OWNER_KV.put(`rule:${id}`, JSON.stringify(next));
  await writeLog(env, { who: sess.name, action: `${next.on ? 'Enabled' : 'Disabled'} rule`, target: next.name });
  return next;
}

/* ============================================================
   Log
   ============================================================ */
async function listLog(env: Env): Promise<Event_[]> {
  const out: Event_[] = [];
  const page = await env.OWNER_KV.list({ prefix: 'log:', limit: 200 });
  // keys sort ascending; newest first = reverse
  for (const k of page.keys.reverse()) {
    const e = await env.OWNER_KV.get<Event_>(k.name, 'json');
    if (e) out.push(e);
  }
  return out;
}

async function writeLog(env: Env, e: Omit<Event_, 'id' | 'at'> & { at?: number }) {
  const at = e.at ?? Date.now();
  const id = `${at}-${crypto.randomUUID().slice(0, 6)}`;
  const full: Event_ = { id, at, who: e.who, action: e.action, target: e.target, denied: e.denied, note: e.note };
  await env.OWNER_KV.put(`log:${id}`, JSON.stringify(full), { expirationTtl: 60 * 60 * 24 * 30 });
  return full;
}

/* ============================================================
   Stats
   ============================================================ */
async function stats(env: Env) {
  const people = await listPeople(env);
  const log = await listLog(env);
  const dayAgo = Date.now() - 24 * 60 * 60 * 1000;
  return {
    owners:       people.filter(p => p.role === 'owner').length,
    admins:       people.filter(p => p.role === 'admin').length,
    members:      people.filter(p => p.role === 'member').length,
    events_today: log.filter(e => e.at >= dayAgo).length,
    denied_today: log.filter(e => e.at >= dayAgo && e.denied).length,
  };
}

/* ============================================================
   Session: sign & verify HS256-style (HMAC-SHA256)
   payload: base64url(JSON) + '.' + base64url(HMAC)
   ============================================================ */
async function signSession(s: Session, secret: string): Promise<string> {
  const body = b64urlEncode(new TextEncoder().encode(JSON.stringify(s)));
  const mac  = b64urlEncode(new Uint8Array(await hmac(secret, body)));
  return `${body}.${mac}`;
}

async function verifySession(req: Request, env: Env): Promise<Session | null> {
  const raw = readCookie(req.headers.get('cookie'), SESS_COOKIE);
  if (!raw) return null;
  const [body, mac] = raw.split('.');
  if (!body || !mac) return null;
  const expect = b64urlEncode(new Uint8Array(await hmac(env.SESSION_SECRET, body)));
  if (!timingEq(mac, expect)) return null;
  try {
    const s = JSON.parse(new TextDecoder().decode(b64urlDecode(body))) as Session;
    if (s.exp < Date.now()) return null;
    return s;
  } catch { return null; }
}

async function hmac(secret: string, msg: string) {
  const key = await crypto.subtle.importKey(
    'raw', new TextEncoder().encode(secret),
    { name: 'HMAC', hash: 'SHA-256' }, false, ['sign'],
  );
  return crypto.subtle.sign('HMAC', key, new TextEncoder().encode(msg));
}

/* ============================================================
   Small helpers
   ============================================================ */
function b64urlEncode(u8: Uint8Array) {
  let s = ''; for (const b of u8) s += String.fromCharCode(b);
  return btoa(s).replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
}
function b64urlDecode(s: string) {
  s = s.replace(/-/g, '+').replace(/_/g, '/'); while (s.length % 4) s += '=';
  const bin = atob(s); const u8 = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) u8[i] = bin.charCodeAt(i);
  return u8;
}
function timingEq(a: string, b: string) {
  if (a.length !== b.length) return false;
  let diff = 0; for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}
function cookie(name: string, value: string, maxAgeSeconds: number, httpOnly: boolean) {
  const parts = [`${name}=${value}`, `path=/`, `max-age=${maxAgeSeconds}`, 'SameSite=Lax', 'Secure'];
  if (httpOnly) parts.push('HttpOnly');
  return parts.join('; ');
}
function readCookie(header: string | null, name: string): string | null {
  if (!header) return null;
  for (const bit of header.split(';')) {
    const [k, ...rest] = bit.trim().split('=');
    if (k === name) return rest.join('=');
  }
  return null;
}

function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: JSON_H });
}
function html(body: string, status = 200) {
  return new Response(body, { status, headers: { 'content-type': 'text/html; charset=utf-8' } });
}
function gateError(msg: string) {
  return `<!doctype html><meta charset=utf-8><title>Flow owner</title>
    <link rel="stylesheet" href="/owner/panel.css">
    <div class="bg-scene"></div>
    <main><div class="gate">
      <div class="mark">Flow</div>
      <h1 class="no">Can't sign in</h1>
      <p>${msg.replace(/[<>&]/g, c => ({'<':'&lt;','>':'&gt;','&':'&amp;'}[c]!))}</p>
      <a class="btn hot" href="/owner">Try again</a>
    </div></main>`;
}

class HttpError extends Error {
  constructor(public status: number, message: string) { super(message); }
}
