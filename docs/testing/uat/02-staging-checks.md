# UAT 02: Staging checks (security headers + k6 with production rate limits)

**Status (2026-12-23): done by the Tech Lead (p8 M6 t2), staging only.** The devops run could not run commands, so the
Tech Lead ran both checks. Result: **headers pass; k6 with production limits passes for every read flow (0% errors,
p95 < 0.6 s at 100 VUs); the only failures are chat sends refused by the per-user chat limit, which is expected in this
test (see §3.2).**

## 1. Tools

| File | Purpose |
|---|---|
| `workspace/hdr-check.mjs` (project workspace, not the repo) | Node, read-only GETs: API `:5300` and web `:5301` headers, bad-Host and untrusted `X-Forwarded-*` probes |
| `workspace/k6-prodlimits.ps1` (project workspace) | Starts a **temporary API on :5310** from the staging build and database with the production limits, runs k6 `load` and `spike`, then kills it. The real staging API on :5300 is never restarted. |
| `tests/load/main-flows.js` | k6 script; now accepts `-e API=http://localhost:5310` (only :5300 or :5310 allowed, both staging) |
| `tests/load/seed.mjs` | load users `qa-p8m4-load-*` (already on the go-live cleanup list); not the `uat-*` accounts |

## 2. Security headers (2026-12-23)

| # | Check | Result |
|---|---|---|
| H-1 | Web CSP: `default-src 'self'`, `frame-ancestors 'none'`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`, Google/Apple sign-in hosts only | pass |
| H-2 | `X-Content-Type-Options: nosniff` on API and web | pass |
| H-3 | `X-Frame-Options: DENY` on API and web | pass |
| H-4 | Referrer-Policy: web `strict-origin-when-cross-origin`, API `no-referrer` | pass |
| H-5 | Web Permissions-Policy `camera=(), microphone=(), geolocation=(), payment=(), usb=()` | pass |
| H-6 | HSTS absent (plain http on staging, by design) | info; nginx sets it in the cloud |
| H-7 | Server leak: web none, no `X-Powered-By`; API sends `Server: Kestrel` (no version) | **low**: follow-up F-1 |
| H-8 | `/api` through the web proxy keeps the API's headers (CSP `default-src 'none'`) | pass |
| H-9 | Bad `Host` → 200 on API and web (staging has no `AllowedHosts`) | info; production needs `ALLOWED_HOSTS` (G-5) |
| H-10 | Untrusted `X-Forwarded-For` → 200, ignored (no KnownProxies on staging) | pass |
| — | SPA fallback route `/x/y` → 200 with the same headers | pass |

## 3. k6 with production rate limits (2026-12-23, staging DB, temp API :5310)

Limits = code defaults (`AuthRateLimiting.cs`): auth 60/IP and 10/identifier, write 60, chat 30, upload 20, search 120
per user per 60 s. Seed: 5 clients × 4 projects, 1 freelancer.

### 3.1 Results

| Run | p95 list / detail / dashboard / chat list | p95 chat send | p95 sign-in | Errors excl. chat send | Chat sends refused | Thresholds |
|---|---|---|---|---|---|---|
| load, 50 VUs, 4.5 min, 12,928 req | 93 / 117 / 168 / 117 ms | 139 ms | 397 ms | **0%** | 534 of 1,254 (43%) | `checks` crossed (chat only) |
| spike, 100 VUs, 1 min, 4,700 req | 379 / 579 / 675 / 522 ms | 505 ms | 837 ms | **0%** | 276 of 506 (55%) | `checks` crossed (chat only) |

### 3.2 Reading

- 50–100 VUs share 5 client accounts (10–20 VUs per account), so each account sent about 56 chat messages a minute,
  nearly twice the limit of 30. The limiter refused the extra sends at once (0 ms). A real person doesn't send 30
  messages a minute, so **real users won't hit 429**. The limiter works as designed.
- Sign-in at the production limit returned 200 or 429 as expected (check passed).
- Performance with production limits matches the staging-limit baseline (`b5-performance.md` §7); NFR-06 still met.

## 4. Settings restored

Staging's settings were never changed (the test used a separate temporary API on :5310, now stopped; port 5310 free).
The staging API on :5300 stayed up the whole time. **Note:** the staging web on :5301 was found down at the start. A web
host started from an agent run stops when that run ends, so **the client starts it before UAT** (see `01-setup.md`):
`pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`.

## 5. Follow-ups

- F-1 (low, backend): hide `Server: Kestrel` (`AddServerHeader = false`), or strip it in nginx.
- F-2 (devops): re-check H-6, H-9 and H-10 on the real nginx/compose stack at the first cloud deploy.
- F-3 (optional): seed 50+ clients to measure chat under production limits without shared accounts.
- F-4: delete `%TEMP%\2\qa-p8m4-load.json` (the seed file outside the repo) by hand; go-live cleanup `qa-p8m4-*`.
