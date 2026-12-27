# Production readiness pack (p8 M5, updated p8 M7)

Cloud-agnostic (Saudi region; the client picks the provider after B5). Setting **names only**: no values, no secrets.
Written by DevOps (p8 M5 t3, 2026-12-23); updated by the Tech Lead (p8 M7 t5, 2026-12-27). The images, the compose file
and the nginx config have **not been built or run** (no Docker here, `t2-containers.md` §5). The client or the DevOps
agent must do that on a machine with Docker before go-live.

| Part | What it holds |
|---|---|
| [01-config-secrets-checklist](production-readiness/01-config-secrets-checklist.md) | Every production setting by app, secret store vs config, pool cap, forwarded headers, the start-up guard, providers, **code-vs-compose gaps (read §7 first)** |
| [02-deploy-rollback-runbook](production-readiness/02-deploy-rollback-runbook.md) | First deploy, later deploys, migrations with GRANTs, rollback, go/no-go |
| [03-monitoring-alerts](production-readiness/03-monitoring-alerts.md) | Health endpoints, logs, metrics, alert thresholds, who gets alerts |
| [04-database-go-live](production-readiness/04-database-go-live.md) | Grants fix, roles copy, uploads backup at the same point in time as the DB, restore test |
| [05-go-live-cleanup](production-readiness/05-go-live-cleanup.md) | The `qa-*` data cleanup script: what is removed, how to run, trial |
| [06-store-legal-drafts](production-readiness/06-store-legal-drafts.md) | Store listings, privacy policy, terms drafts and the client's open points |
| [07-changes-since-m5](production-readiness/07-changes-since-m5.md) | **New (M7):** SMTP/FCM/S3 senders and settings, refresh grace window, verified-email sign-up, 7-day purge, admin no-social, `ExternalAuth` ids, `postgresql-17` Automatic, mobile release flags (iOS 27 UIScene, `PUSH_ENABLED`, release SHA-1, signing) |
| [08-go-live-blockers](production-readiness/08-go-live-blockers.md) | **New (M7):** the go-live blocker list (owner, what, status), the before-go-live list, what is done since M5 |

Related: `environments.md` §10, `backup-restore.md`, `infra/cloud/docker-compose.yml`, `infra/cloud/.env.example`,
`docs/build/p8-m5/t1-backend.md`, `t2-containers.md`, `docs/testing/b5-security.md`, `b5-performance.md`,
`docs/build/p9-m1-verification.md`, `docs/build/p8-m7-verification.md`.

## Blockers (summary; the current list is part 08)

The M5 blockers 1–5 are resolved in code: email (SMTP) and push (FCM) senders and the S3 adapter exist (p9 M1); the
compose file uses `SignalR__Redis__ConnectionString` and has a ClamAV service (M5 review). What still stops go-live
is outside the code or waits for the client: SMS (Msegat, B6 M2), an email provider, B6 M3 live checks, hosting (R1)
and building the images, the client's text approvals, the lawyer's review, the cleanup rule, store accounts and the
release signing keys. See [08-go-live-blockers](production-readiness/08-go-live-blockers.md).
