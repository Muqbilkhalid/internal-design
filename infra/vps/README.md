# infra/vps: the production stack (one Linux VPS)

Status (2026-12-31): running on the VPS in prelaunch mode since p10 R1 m1; m2 `harden.sh`, m3 backups/restore and
m4 step A (DP keys, `ProductionGrants`, free-space checks, preview gate, auto-rollback drill) are verified there.
Runbook: `docs/operations/vps-runbook.md`; step A run log: `docs/testing/runs/2026-12-31-r1-m4a.md`.

| File | What |
|---|---|
| `compose.yml` | caddy, web (nginx), api, worker, postgres 17, redis, clamav, `migrate` (profile `tools`) |
| `Caddyfile` | one file, mode by `DOMAIN`: empty = HTTP on 127.0.0.1 only; set = automatic TLS, HSTS from `HSTS_MAX_AGE` (Caddy only, one header); `www.<DOMAIN>` → 301 to `https://<DOMAIN>` only with `WWW_REDIRECT=on` (default off; Masar runs on `design-app.masar-tech.io`); preview gate by `ACCESS_GATE` |
| `.env.example` | every setting name, grouped, with how to generate each value (names only) |
| `postgres/init/10-roles-and-database.sh` | first start only: roles `dsr_owner/migrator/app/retention`, database, schemas, `pg_trgm` |

Traffic: client -> caddy (80/443, or 127.0.0.1:8080 in prelaunch) -> web/nginx:8080 (SPA, `/api`, `/hubs` WebSocket)
-> api:8080 -> postgres, redis, clamav. Only caddy publishes a port.

## Prelaunch vs production (`APP_MODE`)

| | `prelaunch` (`ASPNETCORE_ENVIRONMENT=Prelaunch`) | `production` |
|---|---|---|
| Startup guard | **off** (it checks `IsProduction` only) | on: refuses to start without Smtp email, non-dev SMS name, Fcm + key file, keys, ClamAv, pool caps, trusted proxy |
| Allowed when | `DOMAIN` empty (SSH tunnel), or `DOMAIN` set behind the preview gate `ACCESS_GATE=basic` (m4 step B); never with `PUBLIC_LAUNCH=yes` | any (a public site still needs the gate until `PUBLIC_LAUNCH=yes`) |
| Email / push senders | development senders (files in volume `dev-outbox`, **contains sign-in codes**), unless Smtp/Fcm are configured | real ones required |
| SMS | `DevSmsSender` always (Program.cs registers it for any name) until p9 M2 | same: the guard accepts a non-dev name but SMS stays dev |
| Scalar / OpenAPI | off (`ApiDocs__Enabled=false`) | off (also forced by code) |
| TestSupport endpoint | off (also needs Development/Staging by code) | off (guard refuses it) |
| Malware scanner | ClamAv (set in compose) | ClamAv (DevStub refused by code and guard) |
| HSTS | Caddy only, https only, `max-age=HSTS_MAX_AGE` (default 86400); it replaces the API's `UseHsts` header, nginx sends none | same (31536000 at the launch) |
| Uploads signing key | compose requires it | required |
| Smtp `Security=None` | allowed by code | refused |
| Error details / dev outbox default path | no developer exception details (Development only); outbox path set to the volume | same |
| CORS | none (same origin) | none |

## Scripts (t2): bootstrap, deploy, rollback, status

Layout on the server: `/opt/masar/{repo,backups,secrets,releases,hooks}` and `/opt/masar/.env` (mode 600, never in git;
override the path with `MASAR_ENV`). Releases: `/opt/masar/releases/{current,previous,history.log}`.

| Script | Use |
|---|---|
| `lib/common.sh` | shared helpers (sourced): logging, safe `.env` parser (never `source`), validation, compose wrapper, health wait, release records |
| `bootstrap.sh [--repo <url> --ref <ref>] [--force]` | as root, once per server (re-runnable): Docker + compose plugin, log limits, layout, `.env` with random secrets only where empty. Leaves `APP_MODE` and `DOMAIN` empty |
| `deploy.sh [--tag <tag>] [--no-build] [--skip-migrate]` | validate `.env`, build 4 images, postgres up, `hooks/pre-migrate` (m3 backup), migrate, `up -d`, wait healthy, auto-rollback of the images on failure, prune old images (`KEEP_RELEASES`, default 5) |
| (health wait) | `HEALTH_TIMEOUT` (default 600 s, for ClamAV's first start); a service restarting `WAIT_MAX_RESTARTS` times (default 3) during the wait = failed at once → auto-rollback within seconds (T4-1) |
| `harden.sh` | host hardening (m2); `--ignore-ip` is saved to `/etc/masar/fail2ban-ignore.list` and reused by later plain runs (T3-1) |
| `gate-password.sh [--apply]` | preview gate login (client, sudo): hidden password → `GATE_USER`, `GATE_PASSWORD_HASH`, `GATE_TOKEN` in `.env` |
| `rollback.sh [--to <tag>]` | back to the previous tag (images only; migrations are NOT reversed) |
| `status.sh` | containers, health, tags, volume sizes, last log lines |

First time: `git clone <repo> && sudo infra/vps/bootstrap.sh`, edit `/opt/masar/.env` (set `APP_MODE`), then `sudo infra/vps/deploy.sh`.
Run the scripts with `bash` if the executable bit was lost (`git update-index --chmod=+x infra/vps/*.sh`).

`deploy.sh` refuses: `APP_MODE` other than `prelaunch`/`production`; `prelaunch` while `DOMAIN` is set or `PUBLIC_BIND_IP` is not
`127.0.0.1`; empty required secrets (names are listed, values never). It maps `APP_MODE` to `ASPNETCORE_ENVIRONMENT=Prelaunch|Production`
(compose.yml reads `ASPNETCORE_ENVIRONMENT` first, then `APP_MODE`). A dirty git tree gets the tag `<sha>-dirty-<timestamp>`.
Hooks for later milestones are comment lines only (`# m2:` in `bootstrap.sh`, `# m3:` in `bootstrap.sh` and `deploy.sh`).

## Setup in short (manual, what the scripts wrap)

1. `cp .env.example .env && chmod 600 .env`, fill the values (generate with the commands in the file).
2. `docker compose config -q` then `docker compose build`.
3. `docker compose up -d postgres redis clamav`, then `docker compose run --rm migrate migrate` and `verify`.
4. `docker compose up -d`, then M3: backups (grants come from the `ProductionGrants` migration and are checked by `deploy.sh`).
5. `docker compose run --rm -e DSR_BOOTSTRAP_ADMIN_PASSWORD=... migrate bootstrap-admin --email ...` (first admin).
