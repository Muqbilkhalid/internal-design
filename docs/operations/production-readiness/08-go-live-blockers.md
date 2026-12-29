# 08 – Go-live blocker list

Tech Lead, p8 M7 t5, 2026-12-27. **Go-live is not possible until every "Blocker" row is Done** (or the client
accepts it in writing). "Before go-live" rows must be done before real users, but don't stop the build work.
Status values: Open, In progress, Waiting (for the client), Done. Copied in `docs/build/p8-m7-verification.md` §3.

## 1. Blockers

| # | What | Owner | Status | Notes |
|---|---|---|---|---|
| B-1 | **SMS provider (B6 M2, Msegat):** the client opens the Msegat account and registers the **sender name**; then the team builds and tests the sender | client → backend | Waiting | Mobile OTP sign-in can't work in production without it. The guard accepts any non-dev SMS name until M2, so it must be set to the real one |
| B-2 | **Email provider:** the client picks an SMTP provider (Saudi/PDPL-compliant) and gives the account; SPF/DKIM/DMARC on the sending domain | client → DevOps | Waiting | The SMTP sender is built (C-1). Without email no new email client can sign in (verification is required, C-6) and admins get no sign-in code |
| B-3 | **B6 M3 QA:** iOS push and banner tap on a **real iPhone**, one live SMTP email, live SMS OTP, S3 round trip (if S3 is used) | QA + client | Open (needs B-1, B-2, a real iPhone) | p9 M1 §4 P-3/P-4/P-5 |
| B-4 | **Hosting choice and setup (R1):** cloud provider or Saudi VPS; managed PostgreSQL 17, storage (S3 or one API with a disk), Redis, ClamAV, private registry, DNS, TLS | client → DevOps | **Chosen 2026-12-28: netcup VPS 1000 G12.5** (one VPS, bought; not handed over yet). Domain **masar-tech.io** bought 2026-12-29 (Cloudflare). Data-centre location/PDPL = client's call. Off-server backup = pCloud (R1 M3) | One VPS: local disk (no S3), PostgreSQL on the VPS, nightly backup off the server. Needs an approved release phase |
| B-5 | **Images built and tested once** (`docker build` ×3, `docker compose config`, `nginx -t`), clean start with the real settings on a throw-away DB | DevOps (on a machine with Docker) | Open | Never built here (no Docker); `02` §0 |
| B-6 | **Client approves the texts:** 22 AR/EN push texts (`docs/build/p9-m1-notes.md` t2b), the email templates incl. the new `login-added`, the 16 catalog descriptions, the Arabic labels | client | Waiting | Drafts by the team |
| B-7 | **Lawyer's review** of the privacy policy and terms; client fills the placeholders and publishes privacy/terms/support/account-deletion pages at public URLs | client (+ lawyer) | Waiting | `06-store-legal-drafts.md`; the stores and the Google/Apple consent screens need the privacy URL |
| B-8 | **Go-live cleanup:** client confirms the cleanup rule (`05` §3 choices: audit/security events/consents of QA users deleted, every anonymized account treated as QA), then the script is run on production before real users | client → DBA | Waiting | **Gap found:** the script does not match the `uat-*@dsr.local` UAT accounts; add `uat-` to the rule (DBA) before the run. Prefixes since M5 (`qa-p8m6-*`, `qa-p8m6-mob-*`, `qa-p9m1-*`) are covered by `qa-` |
| B-9 | **Store accounts and listings:** Google Play developer account, App Store Connect app record, listings AR/EN, screenshots, review/demo account, privacy labels / data-safety answers | client (+ mobile for screenshots) | Waiting | `docs/operations/store-listing.md` |
| B-10 | **Release signing keys:** Android upload keystore (+ Play App Signing), iOS distribution certificate and profile with Sign in with Apple + Push; release SHA-1/SHA-256 in Firebase; production Firebase config files | client (+ mobile) | Open | `07` §3 M-4…M-6 |
| B-11 | **UAT acceptance:** the client approves p8 M6 in 🚦 Phases and signs `docs/testing/uat/uat-signoff.md` | client | Waiting | Report `docs/testing/uat/40-automated-uat.md` |
| B-12 | **Secrets for production** generated and stored: JWT key, uploads signing key, `Auth__CodePepper`, DB role passwords, a separate FCM service-account key | client / ops | Open | `01` §8 |

## 2. Before go-live (not build blockers)

| # | What | Owner | Status |
|---|---|---|---|
| G-1 | Run `infra/db/fix-grants-p8m2.sql` + grant audits in production; pool rule checked | DBA / ops | Open (at R1) |
| G-2 | Restore test on a scratch instance within 30 days before go-live | DBA / ops | Open (at R1) |
| G-3 | Monitoring and alerts live, test alert received; on-call and escalation names | client + DevOps | Open |
| G-4 | Domain, TLS, HSTS on the real domain | DevOps | Open (needs B-4) |
| G-5 | k6 on staging with production rate limits (p95 < NFR-06, 0 % errors) re-run on the release build | QA | Open |
| G-6 | Mobile: finish the t4 runs (projects + google_button after the sign-out fix, iPhone SE, iPad portrait, large text); `b5-mobile-checklist.md` on a real device | mobile / QA | In progress (Mac offline) |
| G-7 | Compose gaps G-4/G-5 (`01` §7); pin the ClamAV image tag | DevOps | Open |
| G-8 | Bundle the IBM Plex TTF fonts in the app (else the platform font is used) | mobile | Open (cosmetic) |
| G-9 | Repository hygiene before the release commit: the "delete by hand" files (`p8-m6-verification.md` §6 and later notes), `git rm -r --cached .claudelocal-backup` | client | Open |
| G-10 | p9 M1 approval by the client in 🚦 Phases | client | Waiting |

## 3. Done since M5 (no longer blockers)

- Email (SMTP) and push (FCM) senders built; S3 adapter + `storage-copy` built (p9 M1). Android real push AR+EN passed.
- APNs key uploaded in Firebase (client, 2026-12-26). Apple Developer Program paid (individual).
- Real Google and Apple sign-in pass on the Mac (UAT-15, UAT-16 fixed). iOS 27 launch crash fixed.
- Account and sign-in rules (client decision 2026-12-27) built in API, web and mobile with tests (p8 M7 t1–t3).
- `postgresql-17` on this server set to Automatic.
