# 02 – Deploy and rollback runbook (production)

Cloud-agnostic. **Production actions are run by the client (or the ops person they name); DevOps has no server or cloud access.**
Production changes need an approved release phase. Commands that use `docker compose` assume the compose file in
`infra/cloud/` after the gaps in `01-config-secrets-checklist.md` §7 are closed. No passwords appear here: every
`<…>` comes from the secret store. Run migrations and grants as the owner role from a trusted machine inside the private network.

## 0. Before the first deploy (once)

1. Provider chosen (Saudi region), private network, managed PostgreSQL 17 (UTF8, ICU), object/disk storage, DNS and TLS ready.
2. Settings filled from `01-…` §1–§3; secrets generated and stored (`Platform.DbTool gen-jwt-key`, a random 32+ character `UPLOADS_SIGNING_KEY`).
3. Images built from a tagged commit on a machine with Docker, **and tested once**: `docker build` ×3, `docker compose config`, `nginx -t`.
   Tag each image with the git commit hash (never `latest`) and push to a private registry in the Saudi region.
4. Roles created on the database (owner, migrator, app, retention; no superuser/createdb/createrole/bypassrls/replication).
   The DbTool creates them from the secret store passwords; see `04-database-go-live.md`.
5. A throw-away database + the real settings: start the API and the Worker once to see a clean start (the guard lists any missing name).
6. Go/no-go (§6) signed by the client.

## 1. First deploy

| # | Step | Check |
|---|---|---|
| 1 | Back up: nothing to back up on an empty DB; take a snapshot of the empty instance anyway | snapshot exists |
| 2 | **Migrate** as the owner/migrator role: `dotnet ef`-free: run the migrator image or `scripts/migrate.ps1`-equivalent (`Platform.DbTool migrate`) against the production DB | `app.__ef_migrations_history` lists every migration; last one = `B5ReferencePrefixIndex` or newer |
| 3 | Run `infra/db/fix-grants-p8m2.sql` as `dsr_owner`, then `audit-grants.sql` and `audit-grants-matrix.sql` (`04-…`) | audit matches the expected matrix |
| 4 | Seed reference data (catalog, cities, styles…: part of the migrations/DbTool seed) and create the **first admin** with the DbTool admin command (password from the secret store, email code from the real email sender) | admin signs in |
| 5 | Start `redis` and `clamav`, wait healthy | `redis-cli ping`, clamd answers `PING` |
| 6 | Start `api` (1 instance), then `worker`, then `web` | `/health/live` 200, `/health/ready` 200, worker log shows `Application started` and the two purge lines |
| 7 | Point the load balancer/TLS at `web` (port 8080). The LB must set `X-Forwarded-For`/`-Proto` and its IP must equal `ForwardedHeaders__KnownProxies__0` | HTTPS page loads, HSTS header present |
| 8 | Smoke on production (read-only): sign-in page AR/EN, `/health/ready`, headers (CSP, HSTS, nosniff, frame-ancestors), `/scalar/v1` and `/openapi/v1.json` answer **404**, `GET /api/v1/...` without a token answers 401 | all as listed |
| 9 | Provider checks: one real email, one SMS OTP, one push to a test device, one upload with the EICAR test string rejected and a clean file accepted | each works |
| 10 | Start monitoring and alerts (`03-…`) **before** opening to users; run the cleanup script review (`05-…`) | alerts fire in a test |

Do not run `scripts/smoke.ps1` against production: it creates `qa-smoke-*` accounts. Use the read-only list above.

## 2. Later deploys (every release)

1. **Announce** and agree the window; check the release has an approved phase and the go/no-go (§6).
2. **Backup first**: trigger a manual snapshot/`pg_dump -Fc` of the database and a point-in-time marker for the uploads (`04-…` §3). Note the time and the image tags now running (`previous`).
3. **Migrations** as the migrator/owner role, from the new image or DbTool. Rules:
   - They run **before** the new API starts and must be backward compatible with the running version (expand, then contract in a later release), so a rollback of the app does not need a database rollback.
   - **Every migration that adds a table or sequence must `GRANT` its exact rights to `dsr_app` (and `dsr_retention` where the Worker purges it) in the same migration.** `dsr_app` default privileges are SELECT only. Review each migration for GRANT lines; after migrating run `audit-grants-matrix.sql` and diff against the last approved matrix.
   - A failed migration: stop, do not deploy the app, decide restore (§4) or fix forward.
4. **Deploy**, one at a time, waiting for healthy: `api` (rolling if 2+ instances), then `worker` (stop old, start new: never two at once), then `web`.
5. **Smoke** (§1 step 8 list, plus the main flows with a test client created for the occasion: sign-in, create a project, a chat message). Remove test data the same day (`05-…`).
6. **Watch** 30 minutes: error rate, p95, DB connections, Worker log lines (`03-…`).
7. Record the deploy: date, image tags, migrations applied, who, result.

## 3. Rollback of the application

When: 5xx or health failures after the deploy, a broken main flow, or the guard exits in a loop.
1. Redeploy the **previous image tags** for `api`, `worker`, `web` (reverse order of deploy is fine). No rebuild.
2. If the new release added migrations, the old app must still run on the new schema (expand-only rule). Check the release notes; if a migration was a contract/destructive step, go to §4.
3. Re-run the smoke list. Record the reason and open a bug.

## 4. Rollback of the database (decision)

Restoring loses data written since the backup. Decide with the client:

| Situation | Action |
|---|---|
| Migration failed half-way, nobody has used the new version | Restore the pre-deploy backup into a **new** instance, verify (`backup-restore.md` §6), switch the connection strings |
| Data was corrupted by the release, hours old | PITR to just before the deploy into a **new** instance; compare; the client decides what to re-enter |
| Only the app is broken | Roll the app back (§3); leave the database |
| A migration only added columns/tables | Leave them; they are harmless to the old app |

Never restore over the live database. After a restore: set role passwords from the secret store, run `fix-grants-p8m2.sql` if roles were recreated,
restore the uploads to the same point in time (`04-…` §3), run the smoke list, then switch traffic. Files and database must match.

## 5. Certificate, secret and key rotation (short)

- Certificates: see `domain-ssl-email.md` (to be written by DevOps once the provider is known); managed certificates renew automatically; alert 21 days before expiry.
- `JWT_PRIVATE_KEY`: generate a new key, deploy, everyone signs in again. `UPLOADS_SIGNING_KEY`: in-flight download links (5 min) stop working. DB role passwords: change in the secret store and on the server, then restart `api` and `worker` one at a time.

## 6. Go / no-go checklist (client signs)

- [ ] `01-…` checklist complete, no open item OI-1…OI-5 / gap G-1…G-5 left, or each one accepted in writing
- [ ] Images built and tested from the release commit; `docker compose config`, `nginx -t` done
- [ ] Email, SMS and push providers working; Google/Apple projects connected (or buttons off by decision)
- [ ] Backup done, **restore tested** on a scratch instance in the last 30 days (`04-…` §5)
- [ ] `fix-grants-p8m2.sql` run and audit clean; pool rule checked
- [ ] Monitoring and alerts live, a test alert received by the named people
- [ ] k6 on staging with Production default rate limits: p95 under NFR-06, error rate 0 %
- [ ] Browser/mobile checklists done (`b5-mobile-checklist.md` on the Mac), UAT approved
- [ ] Privacy policy and terms reviewed by the client's lawyer (`06-…`); store listings ready
- [ ] `qa-*` cleanup rehearsed on a copy of staging (`05-…`)
- [ ] Domain, TLS, SPF/DKIM/DMARC done; HSTS header seen on the real domain
- [ ] People on call and escalation list known (`03-…` §6)
- [ ] Every row of `08-go-live-blockers.md` §1 Done (or accepted in writing); `07-changes-since-m5.md` settings set
      (incl. `Jwt__RefreshReuseGraceSeconds`, `Auth__UnverifiedAccountDays`, `ExternalAuth__*`) and the Worker running (7-day purge)
- [ ] Release mobile builds: `PUSH_ENABLED=true`, https API URL, release SHA-1 registered, tested once on a real iOS 27 device
