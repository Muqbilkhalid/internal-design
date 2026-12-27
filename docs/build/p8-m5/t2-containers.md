# p8 M5 t2 – Containers + Worker on staging (DevOps, 2026-12-23)

## 1. Result
- **Container files written; the images are UNBUILT and the compose file is untested.** There is no Docker on this server, so neither `docker build` nor `docker compose config` was run. They must be built once on a machine with Docker (the client, or the CI later) before go-live.
- **Worker deployed to staging and started once.** Smoke on staging: **41 PASS / 0 FAIL / 10 SKIP** (`docs/testing/smoke/2026-12-23-staging.md`).

## 2. Files
| File | Change |
|---|---|
| `src/api/Dockerfile.worker` | new: publishes `Platform.Worker`, aspnet 10 runtime image, non-root (`USER $APP_UID`), no port |
| `src/web/Dockerfile` | now `nginxinc/nginx-unprivileged:1.27-alpine` (non-root, port **8080**); copies `security-headers.conf` |
| `src/web/nginx.conf` | port 8080, `server_tokens off`, `/healthz`, security headers in the server block and in each location with its own `add_header` (nginx does not inherit them), HSTS only when `X-Forwarded-Proto` is https |
| `src/web/security-headers.conf` | new: CSP, HSTS, nosniff, X-Frame-Options DENY + `frame-ancestors 'none'`, Referrer-Policy, Permissions-Policy, COOP (**SEC-10**) |
| `infra/cloud/docker-compose.yml` | api + **worker** + web (+ redis, minio): read-only root fs + tmpfs, `cap_drop ALL`, `no-new-privileges`, restart policy, healthchecks, Production default, `RETENTION_DB_CONNECTION` and `UPLOADS_SIGNING_KEY` required, forwarded-header/host/CORS settings passed. No database service and no published DB port; only web publishes a port |
| `infra/cloud/.env.example` | setting names only (new: `UPLOADS_SIGNING_KEY`, `FORWARDED_KNOWN_PROXY/NETWORK`, `ALLOWED_HOSTS`, `CORS_ORIGIN`) |
| `scripts/static-host.mjs` | sends the same headers (no HSTS: plain http) so staging matches the cloud |
| `scripts/deploy-worker.ps1` | new, same style as `deploy-api.ps1` (publish, `worker-prev` rollback, `-Stop`, `-StartOnly`) |
| `scripts/README.md` | lines for `deploy-worker.ps1` and the web headers |

## 3. Decisions and notes
- **CSP:** `default-src 'self'`; scripts only `'self'` plus the Google/Apple sign-in SDK hosts (`externalProviders.ts`); `style-src 'unsafe-inline'` because React writes style attributes; `connect-src 'self' wss:` for SignalR `/hubs`; images `'self' data: blob:`. If files come from a separate storage host (presigned URLs), add that host to `img-src`/`connect-src` once the cloud is chosen.
- **Worker healthcheck:** it has no port, so compose has none for it: `restart: unless-stopped` restarts it when it exits, and `ProductionStartupGuard` makes it exit on missing/uncapped connection strings. Monitoring should alert on the absence of its log lines (M5 monitoring plan).
- **Api healthcheck** now requests `/health/ready` (was only a TCP check).
- The `/hubs` location sends no extra headers (WebSocket); `/api/` does.
- DB pool sizing rule from `t1-backend.md` is repeated in `.env.example`.

## 4. Worker on staging – evidence
Run: `pwsh scripts/deploy-worker.ps1 -Environment staging` (uses staging user-secrets `ConnectionStrings:Default` and `:Retention`, which already existed). Log `%LOCALAPPDATA%\dsr\staging\logs\worker.out.log`:
```
Application started. Press Ctrl+C to shut down.
Hosting environment: Staging
Idempotency purge removed 488 expired rows
Notification retention purge removed 0 rows (notifications 0, outbox processed 0, outbox dead 0, devices disabled 0, devices unseen 0)
```
`worker.err.log` was empty. This closes the open item in `p8-m1-verification.md` (Worker start in Staging; the purge of notifications, outbox and devices runs). **The Worker stays running as a staging service** (pid in `run\worker.pid`; stop with `-Stop`). The web host was redeployed to serve the new headers.

## 5. Not verified
- Images and compose (no Docker).
- The response headers on `http://localhost:5301` were **not read back** in this run (the command was refused); the smoke web checks (SMK-72, sign-in AR/EN) pass with the CSP active. QA should check the headers on :5301 to close SEC-10 (also run the browser sign-in with Google/Apple buttons absent).
- The nginx config was not run through `nginx -t`.

## 6. For the client / next steps
Before go-live: build the three images, run `docker compose config`, `nginx -t`, and check the headers on the real domain. Values for every name in `.env.example` come from the provider's secret store (checklist in M5 `production-readiness.md`).
