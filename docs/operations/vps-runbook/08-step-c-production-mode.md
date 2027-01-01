# 08 – Step C: production mode behind the gate (p10 m4 t8)

Written 2026-12-31 by the Tech Lead. **Status: prepared, not executed.** Live: `https://design-app.masar-tech.io`,
`APP_MODE=prelaunch`, preview gate on, tag `b7805af`, 7/7 healthy (step B accepted by the client 2026-12-31).

What step C gives: the same site, still **behind the preview gate**, but with `APP_MODE=production`: the API's
ProductionStartupGuard is on, real email (SMTP), real SMS (Msegat, registered sender, 6-digit codes) and real push (FCM).
The launch itself (gate off, HSTS 1 year, real mailbox for support@) is outside R1.

Rules: secrets are typed or copied **by the client** on the VPS (hidden input); never in chat, docs, git or tickets.
The team never logs in as root. SMS costs money: the smoke sends exactly one SMS, to the client's own test phone.

## 1. What production mode requires (guard list) and what exists

| # | Guard rule (API unless noted) | On the VPS now | Who |
|---|---|---|---|
| 1 | `ConnectionStrings:Default` with `Maximum Pool Size` (API 40, Worker 10, Retention 5) | yes (compose) | – |
| 2 | Worker: `ConnectionStrings:Retention` with pool cap | yes | – |
| 3 | `ForwardedHeaders:KnownNetworks` (Caddy → nginx → API, T5-8 proven) | yes | – |
| 4 | `Jwt:PrivateKey`, `Auth:CodePepper`, `Uploads:SigningKey` ≥ 32 chars (B-12: generated on the server by bootstrap.sh) | yes | – |
| 5 | `DataProtection:KeysPath` (volume `dp-keys`, in backups) | yes | – |
| 6 | `Scanner:Provider=ClamAv` (container `clamav`) | yes | – |
| 7 | `TestSupport:Enabled` not true; API docs off | yes (`false`) | – |
| 8 | Storage `Local` (uploads volume; S3 not used on the VPS) | yes | – |
| 9 | **Email**: `Senders:Email:Provider=Smtp`, host, from address, security not None, password if a user name is set | **no** (dev outbox) | **client** |
| 10 | **SMS**: provider `Msegat`, user name, API key, sender **not** `auth-mseg`, code length 6–8, texts not `Pin Code is: {code}` | **no** | **client** |
| 11 | **SMS in the database** (`app.platform_settings`, checked at API start): provider Msegat, registered sender, length 6–8, real texts | row **empty** on the VPS → seeded from #10 at the first production start | TL checks |
| 12 | **Push**: `Senders:Push:Provider=Fcm`, service-account key file exists, `ValidateOnly` not true | **no** | **client** |
| 13 | Worker sends no email/push (dispatcher stays in the API) | yes | – |

`deploy.sh` now checks #9, #10 and #12 **before** deploying in production (it stops with the missing key names instead
of a crash loop + rollback).

## 2. Code prepared for step C (repo; the client pushes; validated on the VPS in `/tmp/t8v`, deleted)

| File | Change |
|---|---|
| `infra/vps/compose.yml` | API gets `Senders__Sms__Msegat__UserName/ApiKey/Sender` from `MSEGAT_USERNAME/MSEGAT_API_KEY/MSEGAT_SENDER` and `Sms__OtpCodeLength` from `SMS_OTP_CODE_LENGTH` (default 6). **Before: no Msegat values reached the API at all** (production could not have started) |
| `infra/vps/lib/common.sh` | production checks = the guard's rules (email, Msegat, test sender, 6–8 digits, FCM file) as errors; stale "no real SMS until p9 M2" warning removed |
| `infra/vps/.env.example` | SMS section rewritten (MSEGAT_*, SMS_OTP_CODE_LENGTH) |
| **new** `infra/vps/provider-connect.sh` (needs `chmod +x`) | client script, run as `khalid` with sudo: `smtp`, `msegat`, `fcm <file>`, `status`. Hidden input, checks before saving (SMTP login; Msegat balance call = no SMS, no cost; FCM file must be a service-account key), writes only its keys to `.env` (atomic, 600), shreds the uploaded FCM file, restarts nothing |

Validation: `bash -n` + shellcheck clean; `status` on a copy of the live `.env`; `fcm` with a dummy key → installed
`root:1654 640`, upload shredded, wrong file refused; `smtp` refuses a non-terminal; `msegat` with wrong credentials →
"wrong user name or API key", nothing saved; `auth-mseg` refused; `validate_env`: prelaunch ok, production without
providers → 3 errors, `auth-mseg` + 4 digits → both refused; compose config shows the 5 SMS keys (API key hidden).

## 3. Client inputs (where to get them, how to enter them)

All commands: log in as `khalid` (`ssh khalid@152.53.179.190`), `cd /opt/masar/repo`, then the line shown. After each:
tell us "**smtp set**" / "**msegat set**" / "**fcm set**" (never the values). `sudo bash infra/vps/provider-connect.sh status`
shows which keys are set (names only).

### 3.1 Email (SMTP) — recommendation: **Gmail app password now**, real provider before the launch

- Now (step C, behind the gate, few users): the test Gmail account (decision 2026-12-28).
  1. Google account of that Gmail → **Security** → turn on **2-Step Verification** (required for app passwords).
  2. **Security → App passwords** (or <https://myaccount.google.com/apppasswords>) → name it `masar-vps` → copy the
     16-character password (spaces don't matter).
  3. On the VPS: `sudo bash infra/vps/provider-connect.sh smtp` → host `smtp.gmail.com`, port `587`, security
     `StartTls`, user = the Gmail address, password = the app password (hidden), from = the same Gmail address.
     The script logs in once to check it (no email sent).
- Limits: Gmail ≈ 500 mails/day, mails come "from Gmail" (not @masar-tech.io), may land in spam. Fine for the preview.
- Before the launch (outside R1): a real provider for `@masar-tech.io` (also gives the `support@masar-tech.io`
  mailbox): DNS MX/SPF/DKIM/DMARC as in part 07 §7, then run `provider-connect.sh smtp` again with its SMTP values.

### 3.2 SMS (Msegat) — **blocker until the client has a registered sender**

The free test account (sender `auth-mseg`, text `Pin Code is: xxxx`, 4 digits, 10/day) is **refused** in production.
The client needs, in the Msegat panel (<https://www.msegat.com>, sign in):
1. **Paid balance** (points) on the account.
2. A **registered sender name** (e.g. `Masar`), requested under *Senders* and **approved** by Msegat (needs the
   commercial registration / CITC paperwork; can take days). Write it exactly as approved (2–11 characters).
3. The **API key** (*Settings / API*) and the account **user name**.
4. If the account limits API calls by IP: add **152.53.179.190** (the VPS) to the allowed IPs.
5. On the VPS: `sudo bash infra/vps/provider-connect.sh msegat` → user name (hidden), API key (hidden), sender name,
   code length (Enter = 6). It checks the balance (no SMS, no cost) and prints "Msegat balance: N points".

Staging keeps the free test account and `sms-connect.ps1`; the VPS uses its own production keys.

#### 3.2a Production with the free-test sender (p13, CR-5 — client's decision 2026-12-31)

The client decided to go to production with the free test (`auth-mseg`) at their own risk. A **client-only switch** in
`/opt/masar/.env` allows it; it is **off by default** and nothing else turns it on.

| | Switch off (default) | Switch on (`SMS_ALLOW_TEST_SENDER=true`) |
|---|---|---|
| Sender | registered name only; `auth-mseg` refused (API guard + `deploy.sh`) | `auth-mseg` accepted |
| Code length | 6–8 | 4–8 (`auth-mseg` needs exactly 4) |
| Text | real AR/EN texts; `Pin Code is: {code}` refused | `Pin Code is: {code}` accepted (required with `auth-mseg`) |
| Warnings | – | API log warning at every start; red banner on the admin **SMS settings** page (AR/EN); `deploy.sh` warning; `masar-healthcheck` summary shows `SMS FREE-TEST SENDER ALLOWED`; `provider-connect.sh status` shows `ON` |
| Audit | – | audit row `PLATFORM_SETTINGS` / `SMS_TEST_SENDER_OVERRIDE_ON` (actor SYSTEM) at the first production start after the change; `…_OFF` when it is turned off again |

Client steps (on the VPS as `khalid`, in a terminal):
1. `sudo bash /opt/masar/repo/infra/vps/provider-connect.sh test-sender on` → read the risks, type `ALLOW TEST SENDER`.
2. `sudo bash /opt/masar/repo/infra/vps/provider-connect.sh msegat` → user name (hidden), API key (hidden), sender
   `auth-mseg`. Length 4 and the text `Pin Code is: {code}` are set automatically; the balance check sends no SMS.
3. `sudo bash /opt/masar/repo/infra/vps/provider-connect.sh status` → `SMS_ALLOW_TEST_SENDER ON`, `MSEGAT_SENDER_IS_TEST yes`.
4. Tell the team "test sender on". The TL applies it with the step C order (§5); in prelaunch the switch has no effect.

Switching to a real sender later (no code change): `provider-connect.sh msegat` with the registered sender and 6–8
digits → `provider-connect.sh test-sender off` → on the admin SMS settings page set the same sender, length and real
AR/EN texts (the database wins once the API has run) → the TL redeploys (`deploy.sh --no-build --skip-migrate`). The
order matters: with the switch off and `auth-mseg` still set, `deploy.sh` refuses to deploy (nothing is changed).

### 3.3 Push (Firebase Cloud Messaging) — recommendation: **reuse the existing Firebase project for now**

- The app (`sa.masar.client`, Android + iOS) is registered in the existing Firebase project, and its APNs key is
  uploaded there. A new "prod" project would need new app registrations, new `google-services.json` /
  `GoogleService-Info.plist`, new SHA-1s and a new app build: not worth it before the store release. A separate
  project can come with the store release (decision for the client; PM advice).
- What the client does: Firebase console → the project → ⚙ **Project settings → Service accounts → Generate new private
  key** → a `.json` file downloads. This is a **new key** only for the VPS (staging keeps its own; each can be revoked
  alone).
- Copy it to the VPS (from the client's PC, in a terminal): `scp <file>.json khalid@152.53.179.190:/home/khalid/fcm-key.json`
  then on the VPS: `sudo bash infra/vps/provider-connect.sh fcm /home/khalid/fcm-key.json` → installs it as
  `/opt/masar/secrets/fcm.json` (root:1654, 640) and **shreds the copy**. Delete the downloaded file on the PC too.
- Mobile app and preview: the mobile app can't pass the gate (decision 2026-12-31), so no phone registers a push token
  on the VPS before the launch; step C proves only that the API starts with a valid key (the guard) and FCM accepts it
  (one dry check by the TL, see §5 step 6).

### 3.4 Google sign-in on the web (p13, CR-5 — on now); Apple on the web later

- Since p13 the web image is built with `VITE_GOOGLE_CLIENT_ID` = `GOOGLE_CLIENT_ID_WEB` from `/opt/masar/.env`
  (compose build arg → web Dockerfile `ARG`), and the API accepts the same id (`ExternalAuth__GoogleClientIds__0`).
  It is the **same Web client id as staging** (public value, not a secret; `appsettings.Staging.json`). Changing it
  needs a **full** `deploy.sh` (rebuild of the web image), not `--no-build`. A rollback to images built before p13
  hides the button again.
- CSP (`src/web/security-headers.conf`) already allows `https://accounts.google.com` for script, style, frame and
  connect; `Cross-Origin-Opener-Policy: same-origin-allow-popups` lets the Google popup work. Caddy adds no CSP.
- Behind the preview gate: the visitor has passed the gate login, so the `masar_gate` cookie lets the sign-in call to
  `/api` through; Google's script and popup are on google.com (not gated).
- Rules unchanged: same verified email = same account; admins can't sign in with Google.
- **Client clicks in Google Cloud** (once; takes up to a few minutes, sometimes hours, to apply):
  1. Open <https://console.cloud.google.com/> and sign in with the account that owns the Firebase project.
  2. Top bar → project picker → choose the **Firebase project** used for Masar.
  3. Menu ☰ → **APIs & Services → Credentials**.
  4. Under **OAuth 2.0 Client IDs** open the client of type **Web application** (often named "Web client (auto
     created by Google Service)"); its Client ID ends in `.apps.googleusercontent.com` and is the one in staging.
  5. **Authorised JavaScript origins → + ADD URI** → `https://design-app.masar-tech.io` (exactly: https, no path, no
     trailing `/`, never the apex or `www`). Keep the existing entries (localhost ones are for staging/dev).
  6. *Authorised redirect URIs*: nothing to add (the website uses the Google popup, no redirect).
  7. **SAVE**. Tell the team "Google origin added".
  8. If **OAuth consent screen** is in *Testing*, only listed test users can sign in: add your Google account under
     **Audience/Test users**, or **Publish app** before the launch (no review needed for email/profile scopes).
- Check (client): https://design-app.masar-tech.io → gate login → **Continue with Google** → choose the account →
  signed in as a client. An `origin_mismatch` / "invalid origin" error = step 5 not applied yet.
- Apple on the web (Services ID, domain, return URL) stays outside p13.

## 4. Blockers and decisions

| # | Item | Blocks | Owner |
|---|---|---|---|
| C-1 | **Msegat**: registered sender + paid balance, **or** (CR-5, client's choice) `test-sender on` + `auth-mseg` (§3.2a) | the switch | client |
| C-2 | Gmail app password (or another SMTP provider) | the switch | client |
| C-3 | New FCM service-account key for the VPS | the switch | client |
| C-4 | Client pushes the 4 changed files + the new script (+x) | the switch | client |
| C-5 | **First admin `admin@masar.local` is a fake address**: in production the admin sign-in code goes by email, so nobody could sign in as admin. Before the switch (still prelaunch): the client signs in as that admin and changes the email to a real mailbox they read (the verify code is read from the server outbox by the TL), or invites a second admin with a real email | the switch | client + TL |
| D-1 | Reuse the existing Firebase project (rec.) or a new prod project | – | client |
| D-2 | Gmail now (rec.) or wait for a real email provider | – | client |
| D-3 | **Decided 2026-12-31 (CR-5): web Google sign-in now** (built in p13, §3.4); web Apple later | – | done |
| D-4 | SMS code length in production: 6 (rec.) / 7 / 8 | – | client |

## 5. Order of step C (TL as `deploy`, after C-1..C-4 and "smtp/msegat/fcm set")

1. `git pull --ff-only`; `provider-connect.sh status` (via sudo) → all keys set; `sha256sum /opt/masar/.env` noted.
2. Copy `.env` to `/opt/masar/.env.pre-stepc` (600). Check `app.platform_settings` (no secrets): empty row or values that
   pass §1 #11. If a row exists with prelaunch values, set them on the admin SMS settings page **before** the switch
   (provider Msegat, the registered sender, 6 digits, AR/EN texts), else the API refuses to start. With the CR-5 switch
   on (§3.2a) the row must instead hold `auth-mseg`, 4 digits and `Pin Code is: {code}` in both texts (Msegat's free
   test rejects anything else).
3. `sudo sed -i 's/^APP_MODE=.*/APP_MODE=production/' /opt/masar/.env`; `ACCESS_GATE=basic` stays; HSTS stays 86400.
4. `sudo bash infra/vps/deploy.sh --no-build --skip-migrate` (same images, new environment) → `validate_env` passes,
   7/7 healthy, API log has no "Production configuration is not valid". If it fails: auto-rollback brings back the
   previous images **with the new `.env`** → restore `.env.pre-stepc` and deploy again (§6).
5. 12 checks of part 07 §5.4 again (gate, TLS, HSTS once, noindex, ports, healthcheck, T5-8, no secrets in logs) +
   `ASPNETCORE_ENVIRONMENT=Production` in the API container, `/scalar` 404, dev outbox no longer written.
6. **Smoke that leaves no test data** (no new accounts, no projects):
   - Email: the client signs in as their admin on design-app; the **admin sign-in email code** arrives in their real
     mailbox (C-5) → "email arrived". Leaves only the normal sign-in audit rows.
   - SMS: admin SMS settings page → **Send test SMS** to the client's test phone (05…9882; ≤5/h, audited, no account
     created). Client says "SMS arrived".
   - Push: FCM `validate_only` request with the installed key (TL, from inside the API container's network; no device
     needed) → 200 = key accepted. No message is delivered.
   - Health: `masar-healthcheck` OK; `status.sh` 7/7; backup next night OK.
7. Run log `docs/testing/runs/<date>-r1-m4c.md`; delete `/opt/masar/.env.pre-stepc` after the client's OK.

## 6. Going back to prelaunch

`sudo cp -p /opt/masar/.env.pre-stepc /opt/masar/.env` (or set `APP_MODE=prelaunch` and empty `SENDERS_*`), then
`sudo bash infra/vps/deploy.sh --no-build --skip-migrate` → 7/7, gate checks. The provider keys may stay in `.env`
(prelaunch with real providers would send real mail/SMS: empty `SENDERS_EMAIL_PROVIDER`, `SENDERS_SMS_PROVIDER`,
`SENDERS_PUSH_PROVIDER` to be safe). A wrong key: run `provider-connect.sh` again; a leaked key: revoke it at the
provider (Google app password, Msegat API key, Firebase key) and enter a new one.
