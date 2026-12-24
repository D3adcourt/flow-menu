# Flow — owner panel

A rebuild of `/owner` using the visual grammar recovered from the
original gate page. Discord OAuth gate, authenticated panel for
People / Rules / Activity, HMAC-signed session cookies, KV-backed
storage.

## Files

```
owner/
  index.html                  Gate + authenticated panel in one HTML (JS decides view)
  panel.css                   Full design system (dark, glassmorphic, forest bg blur)
  panel.js                    Vanilla SPA: fetch, render, dialogs, toast, log search
  functions/owner/[[path]].ts Cloudflare Pages Functions router for /owner/*
  README.md                   you are here
```

## Deploy on Cloudflare Pages (what the original /owner was)

### 1. Put the files in a repo

Drop this `owner/` folder at the root of the repo that deploys
`flow-menu.com`. The Pages project should already serve static
files; the `functions/` folder is picked up automatically.

### 2. Create a Discord app

- https://discord.com/developers/applications → New Application
- OAuth2 → Redirects → add `https://flow-menu.com/owner/callback`
- Copy the **Client ID** and **Client Secret**

### 3. Create a KV namespace

```
wrangler kv namespace create OWNER_KV
```

Bind it in your Pages project:

- Pages dashboard → Settings → Functions → KV namespace bindings
- Variable name: `OWNER_KV`  →  the namespace you just made

### 4. Set environment variables

Pages dashboard → Settings → Environment variables (production):

| name                     | value                                                              |
| ------------------------ | ------------------------------------------------------------------ |
| `DISCORD_CLIENT_ID`      | the Discord app Client ID                                          |
| `DISCORD_CLIENT_SECRET`  | the Discord app Client Secret (encrypt)                            |
| `SESSION_SECRET`         | random 32+ byte string — `openssl rand -base64 48`                 |
| `OWNERS`                 | your Discord user ID (bootstrap owner, comma-separate for several) |
| `SITE_ORIGIN`            | `https://flow-menu.com`                                            |

### 5. Deploy

```
git push    # or: wrangler pages deploy .
```

Visit `https://flow-menu.com/owner`, hit **Log in with Discord**.
The first sign-in from any ID listed in `OWNERS` sets you as owner
via the bootstrap set; use the panel to add other people after that.

## Deploy on anything else

### Plain Node + Express

Port `functions/owner/[[path]].ts` to Express by:

- Replace `env` reads with `process.env`
- Replace `env.OWNER_KV` with any KV-ish store (Redis, SQLite, a
  JSON file, Postgres)
- Replace `env.ASSETS.fetch` with `express.static('./owner')`
- Mount the handler at `app.all('/owner/*', handler)`

### Vercel / Netlify

Drop the handler into `api/owner/[[...path]].ts`. The code reads
`request.headers.get('cookie')` so it works in any
`Request`/`Response` runtime unchanged.

## API surface

All JSON. All require the session cookie. All mutating calls are
restricted to the appropriate role.

```
GET    /owner/api/me                      -> { user, role }
GET    /owner/api/people                  -> Person[]
POST   /owner/api/people { id_or_tag }    -> Person   (adds, defaults role=member)
PATCH  /owner/api/people/:id { role }     -> Person   (owners only)
DELETE /owner/api/people/:id              -> { ok }   (owners only)

GET    /owner/api/rules                   -> Rule[]
PATCH  /owner/api/rules/:id { on }        -> Rule     (owners and admins)

GET    /owner/api/log                     -> Event[]  (latest 200)
GET    /owner/api/stats                   -> { owners, admins, members, events_today, denied_today }
```

Types:

```ts
type Role = 'owner' | 'admin' | 'member';

interface Person { id: string; name: string; tag?: string; role: Role; added_at: number; last_seen?: number; }
interface Rule   { id: string; name: string; desc: string; on: boolean; danger?: boolean; }
interface Event_ { id: string; at: number; who: string; action: string; target?: string; denied?: boolean; note?: string; }
```

## Default rules shipped

Edit `DEFAULT_RULES` in the TS file to change what the panel shows.
The stored KV value overrides the default for anyone who flips a
toggle; the defaults define the LIST of rules that exist.

```
public_lobbies   Public lobby lockdown     on  by default
gruesome         Gruesome by default       off by default (danger)
voice_sound      Soundboard voice          on
anon_log         Anonymous activity        off
```

## Local dev

```
npm i -g wrangler
wrangler pages dev . --kv OWNER_KV
# with env:
# wrangler pages dev . --kv OWNER_KV --compatibility-date=2026-01-01 \
#   --local --ip 127.0.0.1 --port 8788
```

In `wrangler.toml` (local only — Pages ignores it in prod):

```toml
name = "flow-menu"
compatibility_date = "2026-01-01"
pages_build_output_dir = "."

[vars]
SITE_ORIGIN = "http://localhost:8788"
OWNERS = "YOUR_DISCORD_ID"

[[kv_namespaces]]
binding = "OWNER_KV"
id = "your-local-kv-id"
```

Discord doesn't allow `http://localhost` as an OAuth redirect, so
for local dev add a Redirect URL of `http://127.0.0.1:8788/owner/callback`
to the Discord app, and set `SITE_ORIGIN=http://127.0.0.1:8788`.

## Hardening you may want next

- **CSRF on mutating endpoints** — the SameSite=Lax cookie covers
  most of it; add a double-submit cookie or `Sec-Fetch-Site: same-origin`
  check if the panel gets more traffic.
- **Rate-limit `/owner/login`** — Cloudflare WAF rule, 10 req/min
  per IP is plenty.
- **Audit log append-only** — store events outside KV in Durable
  Objects or D1 if you want tamper-evidence.
- **2FA step-up for Owner actions** — add a Discord bot DM
  confirmation before role changes and removes.

## What this rebuild cannot know

The JS of the original authenticated panel wasn't captured, so the
exact API endpoint names, request shapes and role behavior are a
best read of the CSS and DOM vocabulary the gate revealed. If the
original panel talked to different endpoints, rename the routes in
`panel.js` (`fetch('/owner/api/...')`) and in the TS handler to
match — the panel UI itself matches the design system exactly.
