# p8 M5 – Production readiness pack: verification (Tech Lead, 2026-12-23)

Cloud-agnostic (Saudi region; the client picks the provider later). No git commits, no secret values in files.
Every run stopped what it started; the staging API, web and (new) Worker stay up.

## 1. Tasks

| Task | Agent | Result | Report |
|---|---|---|---|
| t1 SEC-03 per-user rate limits, SEC-04 forwarded headers, PERF-02 pool cap + guard | backend-developer | done | `docs/build/p8-m5/t1-backend.md` |
| t2 Worker Dockerfile, compose, nginx security headers (SEC-10), `scripts/deploy-worker.ps1`, Worker started on staging | devops-engineer | done | `docs/build/p8-m5/t2-containers.md` |
| t3 Production readiness pack 01–04 | devops-engineer | done | `docs/operations/production-readiness.md` |
| t4 Go-live QA cleanup script, trial on a scratch copy of staging | dba | done | `production-readiness/05-go-live-cleanup.md` |
| t5 Store listing + privacy policy + terms (AR/EN, DRAFT for the lawyer) | mobile-developer | done | `production-readiness/06-store-legal-drafts.md` |
| t6 TL review fixes + this verification | tech-lead-architect | done | this file |

Note: the TL re-planned the milestone to add t6, which reset t1–t5 to "todo" in the tracker; they were re-marked done
with their original results (no work was redone).

## 2. Evidence

- Full API suite after all changes (TL, t6): unit **170/170**, architecture **6/6**, integration **303/303**.
- Staging smoke after t1 and t2 redeploys: **41/0/10**.
- Worker on staging: log shows "Application started", idempotency purge removed 488 rows, notification/outbox/device purge ran
  (0 rows), no errors (closes the M1 open item).
- Cleanup trial (t4) on `dsr_cleanup_trial` restored from a `dsr_staging` backup: 928 users, 354 projects, 481 services,
  20 QA catalog services, 11 QA cities, 2 QA styles, 99 file rows removed in 5.7 s; second dry run = 0 rows; scratch DB dropped;
  `dsr_staging` only read.

## 3. TL review fixes (t6)

| Gap (01 §7) | Fix |
|---|---|
| G-1 compose used `Redis__ConnectionString` | now `SignalR__Redis__ConnectionString` (`infra/cloud/docker-compose.yml`) |
| G-2 no S3 provider in code | interim: persistent `uploads` volume at `/var/lib/dsr/uploads`, `Storage__Provider=Local`, MinIO removed, **one API instance** until S3 storage is built |
| G-3 no ClamAV | `clamav` service + `Scanner__Provider=ClamAv`, host/port |
| G-5 `AllowedHosts` default `*` | `ALLOWED_HOSTS` required in compose |
| OI-1 `Auth:CodePepper` unchecked | `ProductionStartupGuard` now requires it (+ unit tests); `AUTH_CODE_PEPPER` in compose/.env.example |

Files: `src/api/src/Platform.Persistence/ProductionStartupGuard.cs`, `src/api/tests/Platform.UnitTests/ProductionStartupGuardTests.cs`,
`infra/cloud/docker-compose.yml`, `infra/cloud/.env.example`, `docs/operations/production-readiness/01-config-secrets-checklist.md`.

## 4. Review checklist

- Authorization unchanged; no new endpoints, no migrations; API contract unchanged.
- Rate limits: 429 `rate_limited` + `Retry-After`; prod defaults 60 write / 30 chat / 20 upload / 120 search per minute per user.
- No trust-all forwarded headers; production refuses to start without proxies (or an explicit `ForwardedHeaders:Enabled=false`),
  pool cap, code pepper, real senders, ClamAV.
- No secret values found in the new files (names only).

## 5. Open points (go-live blockers are marked ●)

1. ● **Email, SMS and push sender implementations** don't exist; production refuses to start without them. Needs the
   client's provider choice → change request / next phase.
2. ● **S3 storage provider** (G-2/OI-4) needed for more than one API instance; interim single instance + volume is acceptable.
3. Docker images and compose are **unbuilt** (no Docker here): build, `docker compose config`, `nginx -t` on a Docker machine.
4. SEC-10 headers: the TL and t2 could not read them back from `:5301` (HTTP tools denied); sign-in checks pass with the CSP on.
   Confirm with the browser checks in M6/UAT.
5. Re-run k6 on staging with the production rate-limit defaults; web search-as-you-type may need debouncing (120/min).
6. Cleanup script choices to confirm: all anonymized accounts treated as QA (valid only before real users), the reference
   counter resets, the generic `qa-` match (it also caught `qa-p6m3`/`qa-p7m6`).
7. Store/legal drafts: app name "Masar / مسار" assumed from the app id; all `[Lawyer]` and placeholder items are for the
   client and lawyer.
8. Delete by hand: `scripts/tmp-fk.sql` (t4 scratch file, no secrets).
9. SEC-07 (global body limit) and SEC-06/14 (no query strings in proxy logs) remain open mediums.
