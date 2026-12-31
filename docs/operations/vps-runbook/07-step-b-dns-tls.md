# 07 – Step B: DNS, TLS and the preview gate for masar-tech.io (p10 m4 t7)

Written 2026-12-31 by the Tech Lead. Status 2026-12-31 11:55 UTC: **B0–B6 done.** `https://masar-tech.io` is live
behind the gate (prelaunch, tag `9d8ac0e`, 7/7, Let's Encrypt for apex + www, HSTS 1 day, 80/443 open), all 12 checks
pass (run log `docs/testing/runs/2026-12-31-r1-m4a.md`, "Step B"). **Client decision 2026-12-31: the app moves to
`design-app.masar-tech.io`** (apex kept free) → §7a. **Switched 2026-12-31 12:10 UTC:** `https://design-app.masar-tech.io`
live behind the gate (tag `b7805af`, 7/7, own certificate, 12/12 checks). Apex A + `www` already gone from DNS. Next =
B7 on the new name (client + tester, §5.5) → "site OK".
Client pushes `infra/vps/harden.sh` (finding T7-1, health-check URLs). Before step B: tag `4ab9c38`, SSH tunnel only.

What step B gives: `https://masar-tech.io` reachable from the internet with a Let's Encrypt certificate, but **only
behind the preview gate** (browser login + `noindex`). The app stays in `APP_MODE=prelaunch` (email codes still go
to the server's dev outbox); real providers and `APP_MODE=production` are step C. The mobile app can't pass the gate:
mobile tests stay on staging until launch (decision 2026-12-31).

Rules: no passwords, tokens or `.env` values in chat, docs or git. The client types the gate password themselves
(hidden input). The team never logs in as root and changes nothing in Cloudflare.

## 1. Order of step B

| # | Who | What | Done when |
|---|---|---|---|
| B0 | TL (repo only) – **done 2026-12-31** | Small code changes this step needs (§6). The client pushes them | **done**: pushed, VPS repo at `9d8ac0e` (live tag still `4ab9c38`) |
| B1 | **Client** | Adds the DNS records in Cloudflare (§2) and leaves the other settings alone (§3) | **done 2026-12-31**: "DNS added", evidence `07-step2.png` (5 records, A + CNAME DNS only) |
| B2 | TL | Checks propagation (§5.1) | **done 2026-12-31** (§5.1 result) |
| B3 | **Client** (as `khalid`) | Runs `gate-password.sh` (hidden input) and sets `ACCESS_GATE=basic` (§5.2) | client says **"gate set"** |
| B4 | Client | Gives the gate user + password **privately** to the tester (never in the team chat) | – |
| B5 | TL (as `deploy`) | Domain values in `.env`, `harden.sh --open-web`, deploy, certificate, HSTS 1 day, health check over https (§5.3) | 7/7 healthy, certificate issued |
| B6 | TL | Checks (§5.4): 401 without login, 200 with, valid certificate, noindex, redirects, closed ports, T5-8 client IP | all rows pass, run log written |
| B7 | **Client + tester** | Open the site in a browser and try it (§5.5) | client says **"site OK"** (or lists problems) |

If anything goes wrong after B5, the TL goes back to the tunnel-only setup (§5.6). The DNS records can stay.

## 2. Client: DNS records in Cloudflare (click by click)

1. Open <https://dash.cloudflare.com> and sign in.
2. On **Account home**, click **masar-tech.io**.
3. In the left menu click **DNS → Records**.
4. **Look first.** If records already exist for `masar-tech.io` (`@`) or `www` of type **A, AAAA or CNAME** (for
   example parking records), take a screenshot, then delete them (`Edit` → `Delete`). Keep any **MX** records only if
   you set up email yourself (then tell us, §4). Do not touch NS records (they are not editable anyway).
5. For **each row** of the table below: click **Add record**, choose the **Type**, fill **Name** and the content
   field, set **Proxy status** to **DNS only** (the cloud icon must be **grey**, not orange), leave **TTL = Auto**,
   click **Save**.

| # | Type | Name | Content field(s) | Proxy status | TTL |
|---|---|---|---|---|---|
| 1 | A | `@` | IPv4 address: `152.53.179.190` | **DNS only (grey)** | Auto |
| 2 | CNAME | `www` | Target: `masar-tech.io` | **DNS only (grey)** | Auto |
| 3 | CAA | `@` | Flags `0` · Tag **"Only allow specific hostnames"** (`issue`) · CA domain name `letsencrypt.org` | (no proxy option) | Auto |
| 4 | TXT | `@` | Content: `v=spf1 -all` | (no proxy option) | Auto |
| 5 | TXT | `_dmarc` | Content: `v=DMARC1; p=reject; sp=reject; adkim=s; aspf=s` | (no proxy option) | Auto |

**Do not add:** any **AAAA** record (the VPS has no IPv6 set up for the app; an AAAA would break the certificate
and visitors on IPv6), any **MX** record yet, and no second `v=spf1` record (a domain may have only one).

**Optional (skip for now):** CAA tag **"Send violation reports to URL"** (`iodef`) with `mailto:support@masar-tech.io`.
Add it only once that mailbox exists (§7).

6. When you are done, the list shows exactly these 5 records (plus NS, which Cloudflare shows separately). Cloudflare
   may show a yellow hint such as "no MX record" or "no AAAA record": ignore it.

Why these records:

- **A `@`** points the domain at the VPS. **CNAME `www`** lets `www.masar-tech.io` work; the server redirects it to
  `https://masar-tech.io`.
- **CAA** allows only Let's Encrypt (what our server uses) to issue certificates for the domain.
- **SPF `-all` + DMARC `reject`**: nobody may send email **as** `@masar-tech.io` yet, so spammers can't fake it. These
  records do **not** stop receiving mail; receiving needs MX records, added when a mailbox provider is chosen (§7).
  Until then the app sends from the test Gmail address (step C), which these records don't affect.
- **DNS only (grey cloud)**: our server gets its own certificate, runs the preview gate and the live chat
  (WebSocket) itself. Through Cloudflare's proxy, traffic and TLS would end at Cloudflare first (decision 2026-12-29:
  proxy off at first).

## 3. Client: Cloudflare settings to leave alone

With every record on **DNS only**, Cloudflare's website features do nothing for our site. Do **not** switch them on:

- **Proxy status** (orange cloud) on `@` or `www`: keep **grey**.
- **SSL/TLS** page (encryption mode, Edge certificates): leave as it is. In particular do **not** turn on **Always Use
  HTTPS**, **HTTP Strict Transport Security (HSTS)**, **Automatic HTTPS Rewrites** or **Opportunistic Encryption**
  there. Our server does HTTPS and HSTS itself.
- **Security → Bots / Bot Fight Mode**, **WAF rules**, **Page Rules / Redirect Rules**, **Caching**, **Speed**
  (Rocket Loader, minify): leave off/unchanged.
- **Email → Email Routing**: don't enable it now. It adds its own MX and SPF records and would change §2 rows 4–5.
  It is one option for `support@masar-tech.io` later (§7).
- **DNSSEC**: if it is already on (Cloudflare Registrar often turns it on), leave it on; if it is off, leave it off
  during step B (we can turn it on later in one click).
- **Domain registration → Auto-renew**: make sure it is **on** (not part of step B, but a lapsed domain takes the site down).

## 4. What the client tells us

- After §2–§3: **"DNS added"**. Please add one screenshot of the DNS record list (it contains no secrets), and say if
  you deleted or kept any old records (and whether there are MX records you created).
- After §5.2: **"gate set"** (never the password itself).
- After §5.5: **"site OK"**, or what went wrong (screenshot of the error page, the time, which browser).

## 5. Details of each step

### 5.1 B2 – TL: propagation check (from this server and from the VPS)

```bash
for r in "A masar-tech.io" "CNAME www.masar-tech.io" "CAA masar-tech.io" "TXT masar-tech.io" "TXT _dmarc.masar-tech.io" "AAAA masar-tech.io" "MX masar-tech.io"; do
  set -- $r; for ns in 1.1.1.1 8.8.8.8; do echo "$1 $2 @$ns: $(dig +short "$1" "$2" @"$ns" | paste -sd' ')"; done; done
```

Expect A = `152.53.179.190` (also for `www` through the CNAME), CAA `0 issue "letsencrypt.org"`, the two TXT values,
**AAAA empty, MX empty**. Records usually appear within minutes. If not after 1 hour: check the record names in
Cloudflare (Name `@`, not `masar-tech.io.masar-tech.io`). Run the same `dig` on the VPS (it uses its own resolver).

**Result 2026-12-31 (TL, `dig` on the VPS against 1.1.1.1, 8.8.8.8 and the VPS's own resolver; DNS tools on the
Windows server need approval, so not run there):** A `masar-tech.io` = `152.53.179.190` (all three); `www` = CNAME
`masar-tech.io.` → `152.53.179.190`; TXT `v=spf1 -all`; `_dmarc` = `v=DMARC1; p=reject; sp=reject; adkim=s; aspf=s`;
AAAA and MX empty. **CAA** answers `0 issue "letsencrypt.org"` **plus** `issue`/`issuewild` for comodoca.com,
digicert.com, pki.goog and ssl.com, and `issuewild "letsencrypt.org"`. Those extra entries are added by Cloudflare
itself because its Universal SSL is on for the zone; that is what the warning icon next to the CAA record in the
dashboard means. **It does not matter for us:** Let's Encrypt is allowed, so Caddy can get its certificate; the
proxy being off doesn't change it. The only effect is that the CAA list is wider than "Let's Encrypt only"
(acceptable). Leave it as it is (switching Universal SSL off would remove the extras, but would break HTTPS if the
proxy is ever turned on).

### 5.2 B3 – Client: gate password and `ACCESS_GATE=basic` (as `khalid`)

Log in as `khalid` (`ssh khalid@152.53.179.190`), then copy-paste:

```bash
sudo sed -i 's/^ACCESS_GATE=.*/ACCESS_GATE=basic/' /opt/masar/.env
sudo grep -c '^ACCESS_GATE=basic$' /opt/masar/.env
sudo bash /opt/masar/repo/infra/vps/gate-password.sh --user masar-preview --apply
```

- Line 2 must print `1`.
- Line 3 asks for the password twice; nothing is shown while you type. It writes `GATE_USER`, the bcrypt hash and
  the gate token into `/opt/masar/.env`, checks the `.env`, and with `--apply` recreates **only** the Caddy
  container (a few seconds; the app is not restarted, no migration). From then on the gate is on, also on the SSH
  tunnel (`http://localhost:8080` asks for this login). The domain is switched on later by the TL (B5).
- Use a long password (≥ 16 characters, from a password manager). Give it to the tester privately; never in the team
  chat. Then tell us **"gate set"**.
- If line 3 stops with an error, nothing is applied: send us the error text (it contains no secret).
- Changing it later = run line 3 again (this also signs out everyone holding the 7-day gate cookie).

Note: `--apply` loads the pulled B0 Caddyfile/compose (validated in §6) with the current images; the TL then checks
through the tunnel: 401 without the login, 200 with the gate header, `/healthz` from the server still 200.

### 5.3 B5 – TL: switch on the domain (as `deploy`, after "DNS added" + "gate set" + B0 pulled)

1. `cd /opt/masar/repo && git pull --ff-only`; `sha256sum /opt/masar/.env` (note before/after); `status.sh`.
2. In `/opt/masar/.env` (with `sudo sed -i`, one key at a time, never printing the file): `DOMAIN=masar-tech.io`,
   `PUBLIC_BIND_IP=0.0.0.0`, `HTTP_PORT=80`, `HTTPS_PORT=443`, `PUBLIC_URL=https://masar-tech.io`,
   `ALLOWED_HOSTS=masar-tech.io`, `HSTS_MAX_AGE=86400` (B0-1; empty gives the same). **Keep** `APP_MODE=prelaunch` and `PUBLIC_LAUNCH` empty
   (deploy.sh allows prelaunch with a domain only with `ACCESS_GATE=basic`).
3. `sudo bash infra/vps/harden.sh --open-web` → nftables opens 80/tcp, 443/tcp, 443/udp (22 stays; fail2ban ignore
   list kept; it also installs the B0-3 health check). Re-run → 0 changes.
4. `sudo bash infra/vps/deploy.sh` (**full**: B0-1 changed the web image) → 7/7 healthy, live tag = HEAD.
5. `sudo docker logs masar-caddy-1 2>&1 | grep -i "certificate obtained"` → one line each for `masar-tech.io` and
   `www.masar-tech.io`. If ACME fails: check DNS/CAA, ports, then wait (Caddy retries; Let's Encrypt allows 5
   failures per hour per name).
6. Health check over https (B0-3, automatic once `DOMAIN` is set): `sudo masar-healthcheck` once → OK (it calls
   `https://masar-tech.io/healthz` with `--resolve masar-tech.io:443:127.0.0.1`), then check the 5-minute timer
   still writes OK lines to the journal. Before the certificate exists it reports CRIT (expected for a few minutes).
7. Backups: `caddy-data` is not backed up (B0-5, accepted): after a restore/move Caddy gets new certificates.

### 5.4 B6 – TL: checks (write each result into a run log `docs/testing/runs/<date>-r1-m4b.md`)

| # | Check (from this Windows server = outside, unless noted) | Expect |
|---|---|---|
| 1 | `curl -sI https://masar-tech.io/` | `401`, `WWW-Authenticate: Basic`, `X-Robots-Tag: noindex, nofollow`, **no** `Set-Cookie` |
| 2 | Same with the gate header (token read on the VPS into a shell variable, never printed): `curl -sI -H "X-Masar-Gate: $T" https://masar-tech.io/` | `200`, `Strict-Transport-Security: max-age=86400` (exactly one HSTS header, no `preload`) |
| 3 | `curl -sI -H "X-Masar-Gate: $T" https://masar-tech.io/health/ready` (API readiness: DB + Redis) | `200` |
| 4 | `curl -sI http://masar-tech.io/` | `308` → `https://masar-tech.io/` |
| 5 | `curl -sI https://www.masar-tech.io/` | `301/308` → `https://masar-tech.io/` (valid certificate for www too) |
| 6 | `curl -s https://masar-tech.io/robots.txt` | `200`, `User-agent: *` / `Disallow: /` |
| 7 | `openssl s_client -connect masar-tech.io:443 -servername masar-tech.io </dev/null 2>/dev/null \| openssl x509 -noout -issuer -dates -ext subjectAltName` | issuer Let's Encrypt, ~90 days valid, SAN `masar-tech.io` |
| 8 | TLS versions: `openssl s_client -tls1_1 …` fails, `-tls1_2` and `-tls1_3` work | as stated |
| 9 | Open ports from outside (`Test-NetConnection masar-tech.io -Port N`): 22, 80, 443 open; 5432, 6379, 8080, 8443 closed | as stated |
| 10 | Wrong gate password (basic auth with a wrong one) → 401; 10 wrong tries don't block SSH (fail2ban jails only sshd) | as stated |
| 11 | **T5-8 client IP**: the API keeps no IP in audit rows; proof = 65 × `POST /api/v1/auth/refresh` (no body, gate header) from a public address with a spoofed `X-Forwarded-For` → API log `Rate limit hit … from <real address>` (not the spoofed one, not `172.29.42.x`/`127.0.0.1`). Done 2026-12-31 | real IP logged |
| 12 | `status.sh`: 7/7 healthy, same dp-keys key id, `deploy-history` has the step-B deploy; `masar-healthcheck` OK | as stated |

### 5.5 B7 – Client and tester try the site

1. Open `https://masar-tech.io` in a normal browser (Chrome/Edge/Safari). A **browser login box** appears: enter the
   gate user and password. The padlock must show a valid certificate.
2. The Masar web app opens (Arabic by default). Switch to English and back. Open a few public pages (sign-in, sign-up).
3. Signing in to the app itself: the app is still in prelaunch, so **email codes are not sent**; they go to the
   server's outbox. For a real sign-in, ask the TL to read the code (or wait for step C). SMS sending is off on the VPS.
4. Report "site OK" or problems (§4). Searching Google for the site must show nothing (noindex + robots.txt).

### 5.6 Going back (if step B has to be undone)

TL as `deploy`: in `.env` set `DOMAIN=` (empty), `PUBLIC_BIND_IP=127.0.0.1`, `HTTP_PORT=8080`, `HTTPS_PORT=8443`,
`PUBLIC_URL=http://localhost:8080`, `ALLOWED_HOSTS=localhost;127.0.0.1` (gate may stay `basic`); `harden.sh` (without
`--open-web`, closes 80/443); `deploy.sh --no-build --skip-migrate`; check through the tunnel. Visitors who got the
1-day HSTS header just see a connection error for up to 1 day. DNS records can stay.

## 6. B0 – TL code changes before B5 (DONE in the repo 2026-12-31; the client pushes them)

No API change (the API keeps `UseHsts`; Caddy replaces its header). Not live yet: the next **full** `deploy.sh`
(B5 step 4) builds the new web image, and `harden.sh` (B5 step 3) installs the new health check.

| # | Change (files) | Result |
|---|---|---|
| B0-1 | **HSTS in Caddy only**: `header @https >Strict-Transport-Security "max-age={$HSTS_MAX_AGE:86400}"` (deferred set = replaces the API's header → exactly one); compose passes `HSTS_MAX_AGE` (default 86400); nginx map + `add_header` removed (`src/web/nginx.conf`, `security-headers.conf`); `lib/common.sh` refuses a non-number and warns about > 1 day while the gate is on. Launch: `HSTS_MAX_AGE=31536000` in `.env` + deploy (`includeSubDomains`/preload = launch decision) | https only; none in prelaunch HTTP |
| B0-2 | **www**: Caddy site `www.{$DOMAIN}` (own certificate, `X-Robots-Tag` noindex, HSTS) → `redir https://{$DOMAIN}{uri} permanent` (301), imported only when compose sets `WWW_MODE=on` (`${DOMAIN:+on}`); `lib/common.sh` refuses a `DOMAIN` starting with `www.` | no www site with an empty domain |
| B0-3 | **Health check** (`host/masar-healthcheck.sh`): reads only `DOMAIN` + `HTTPS_PORT` from `/opt/masar/.env`; with a domain it checks `https://<DOMAIN>/healthz` and `/health/ready` with `--resolve <DOMAIN>:443:127.0.0.1` (so it also tests the real certificate); without a domain the old `http://127.0.0.1:8080` URLs. `healthcheck.conf` can still override | – |
| B0-4 | **Comments**: `.env.example` (prelaunch allowed with a domain behind the gate; bare domain; new `HSTS_MAX_AGE`), `harden.sh --open-web` help, `infra/vps/README.md` (Caddyfile row, "Allowed when", HSTS row), Caddyfile header | – |
| B0-5 | **Certificates in backups: not added (listed)**. `caddy-data` (certificates + ACME account) is not in `backup.sh`; after a restore/move Caddy simply gets new certificates (free, automatic, needs DNS pointing at the new server). Adding it later = one more tar like `dp-keys.tar` + restore handling | accepted, low |

**Validation (on the VPS in a temp folder `/tmp/b0v`, deleted afterwards; live stack and `.env` untouched):**

| Check | Result |
|---|---|
| `caddy validate` (caddy:2.10-alpine) gate off/basic × domain empty/`masar-test.example` | 4/4 valid (first run found that compose passes `WWW_MODE` as an empty value, which Caddy's `:off` default does not cover → added the empty snippet `(www_)`; re-run 4/4) |
| `caddy adapt` JSON | empty domain: no host names, 1 HSTS rule (https matcher), no www; domain: hosts `masar-test.example` + `www.masar-test.example`, 2 HSTS rules, 1 redirect to `https://masar-test.example{uri}`; basic auth only with gate=basic |
| `docker compose config caddy` (live `.env`, only these keys shown) | live: `DOMAIN ""`, `WWW_MODE ""`, `SITE_ADDRESS http://:80`, `HSTS_MAX_AGE 86400`; with `DOMAIN=masar-test.example`: `WWW_MODE on`, `SITE_ADDRESS masar-test.example` |
| `nginx -t` (new web conf in the current web image) | syntax ok; no HSTS left in the web conf |
| `bash -n` + `shellcheck -x` (deploy, harden, lib/*, masar-healthcheck) | clean |
| Health-check URL logic (block run against test env files) | no domain → `http://127.0.0.1:8080/…`, no resolve; domain → `https://masar-test.example/healthz`, resolve `…:443:127.0.0.1`; `HTTPS_PORT=8443` → `:8443` in URL and resolve |

## 7. Later: when a mailbox provider is chosen for support@masar-tech.io

`support@masar-tech.io` is shown in the lock message (decision 2026-12-29) and needs a real mailbox before launch.
The step-B records do not block it, but they must change **before** anyone sends mail as `@masar-tech.io`:

1. **MX**: add the provider's MX records (receiving starts working).
2. **SPF**: edit the **same** TXT `@` record (never add a second one): `v=spf1 include:<provider's SPF domain> -all`.
   If the app later sends from `noreply@masar-tech.io` through a transactional email service, add its `include:` to
   the same record (max 10 DNS look-ups in total).
3. **DKIM**: add the provider's DKIM records (TXT or CNAME, **DNS only**) and switch DKIM signing on at the provider.
4. **DMARC**: for 1–2 weeks change to `v=DMARC1; p=none; rua=mailto:<a mailbox you read>` and read the reports; when
   all real mail passes, go to `p=quarantine`, then back to `p=reject`.
5. Optional then: CAA `iodef` → `mailto:support@masar-tech.io`.

Options for the client (PM advises, client decides): a full mailbox (Google Workspace, Microsoft 365, Zoho Mail) or,
for receive-only forwarding to an existing inbox, Cloudflare Email Routing (which writes its own MX + SPF; then step 2
merges our values into its SPF record).

## 7a. Move to design-app (client decision 2026-12-31)

The app must run on **`design-app.masar-tech.io`**; the apex `masar-tech.io` stays free (likely a future website).
Live until the switch: `https://masar-tech.io` + `www` (tag `9d8ac0e`, gate on).

**Code (t7b, done in the repo, validated on the VPS in `/tmp/t7b`, deleted):** the www redirect is now **opt-in**:
`WWW_REDIRECT=on` in `.env` (default off) → compose `WWW_MODE`; before, every DOMAIN got a `www.` site. `deploy.sh`
(`lib/common.sh`) no longer refuses every `www.` domain; it refuses `WWW_REDIRECT` other than empty/off/on, `on` without
a DOMAIN and `on` with a `www.` DOMAIN. Everything else already works with any host name: health check (reads DOMAIN),
gate cookie (host-only, no `Domain=`), web + API on one origin (no CORS list in the stack), `PUBLIC_URL` / `ALLOWED_HOSTS`
from `.env`. Validation: `caddy validate` 10/10 (no domain / subdomain / bare × www off/on × gate off/basic; subdomain
with www off = one host only), `docker compose config` (live `.env` → `WWW_MODE: off`; with `WWW_REDIRECT=on` → `on`),
`validate_env` 5 cases as expected, `bash -n` + shellcheck clean.
Files for the client to push: `infra/vps/compose.yml`, `infra/vps/lib/common.sh`, `infra/vps/Caddyfile` (comment),
`infra/vps/.env.example`, `infra/vps/README.md` (no chmod).
Note: once pushed, any deploy with `DOMAIN=masar-tech.io` would drop the www site (WWW_REDIRECT is not set) → push and
switch together (steps below).

### Client: Cloudflare (DNS → Records), in two rounds

**Round 1 (before the switch, nothing breaks):**

| Action | Type | Name | Content | Proxy | TTL |
|---|---|---|---|---|---|
| **Add** | A | `design-app` | `152.53.179.190` | **DNS only (grey)** | Auto |

No AAAA. Then push the 5 files and tell us **"DNS changed"**.

**Round 2 (after we say "switched", same day):**

| Action | Type | Name | Why |
|---|---|---|---|
| **Delete** | A | `@` (masar-tech.io) | after the switch the server has no site for the apex: visitors would get a certificate error |
| **Delete** | CNAME | `www` | same |

Keep unchanged: **CAA** `@` (applies to all subdomains; Let's Encrypt allowed), **TXT `@` `v=spf1 -all`** and **TXT
`_dmarc`** (`sp=reject` also protects `design-app.masar-tech.io` from being faked as a mail sender; nothing sends mail
from it). Nothing else changes in Cloudflare (§3 still applies). When a website comes on the apex later, its records are
added then; if that site sends HSTS with `includeSubDomains` it also covers design-app (fine, it is https only).
Outside Cloudflare (step C, not now): if Google/Apple web sign-in is configured for the VPS, the authorized JavaScript
origin / return URL must be `https://design-app.masar-tech.io` (never the apex).

**Status 2026-12-31:** round 1 done (A `design-app`, 5 files pushed, repo `b7805af`); switch done 12:10 UTC (results:
run log `2026-12-31-r1-m4a.md`, "Move to design-app: switch"). Round 2 found already done: on 1.1.1.1 the apex A and
`www` answer nothing. Left: client confirms in Cloudflare that only A `design-app`, CAA, TXT `@`, TXT `_dmarc` remain.

### TL: switch (after "DNS changed"), as `deploy`

1. `git pull --ff-only`; `dig +short design-app.masar-tech.io @1.1.1.1` and on the VPS = `152.53.179.190`, no AAAA.
2. `.env` (sudo sed, one key each, copy to `/opt/masar/.env.pre-t7b`): `DOMAIN=design-app.masar-tech.io`,
   `PUBLIC_URL=https://design-app.masar-tech.io`, `ALLOWED_HOSTS=design-app.masar-tech.io`; no `WWW_REDIRECT`; rest as is
   (gate basic, prelaunch, HSTS 86400, ports 80/443).
3. `sudo bash infra/vps/deploy.sh` (full; ~1 min) → 7/7, Caddy log "certificate obtained successfully" for
   `design-app.masar-tech.io` only. The preview is down only between the deploy and the certificate (seconds).
4. Re-run the 12 checks of §5.4 on `design-app.masar-tech.io`; row 5 becomes "`www.design-app` has no DNS/no site" and
   the apex answers nothing with a valid certificate for it; `masar-healthcheck` OK over https (it reads DOMAIN).
5. Tell the client **"switched"** → round 2. After the A `@` is gone: `dig masar-tech.io A` empty.
6. Old certificates for `masar-tech.io` / `www` stay in the `caddy-data` volume (not served, not renewed, expire
   2027-03-31): harmless, left alone. Then delete `/opt/masar/.env.pre-stepb` and `/opt/masar/.env.pre-t7b` after the
   client's "site OK".
7. Client + tester try `https://design-app.masar-tech.io` (§5.5, same gate login; the gate cookie for the old name does
   not carry over, they log in once more).

Going back: `.env` keys back from `/opt/masar/.env.pre-t7b` + `deploy.sh --no-build --skip-migrate` (only while the
apex DNS records still exist), else §5.6 (tunnel only).

## 8. After step B

Step C (t8): `APP_MODE=production` behind the gate (Gmail app password, Msegat production credentials, new Firebase
production key, all typed/copied by the client), smoke test, then m5. The launch itself (gate off, HSTS 1 year,
real email provider) is outside R1.
