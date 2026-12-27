# p8 M3 verification: security and performance tests (B5)

Date: 2026-12-23. Owner: Tech Lead. Staging only: API :5300, web :5301. No production was touched and no git
commits were made.

## 1. What was done

| Task | Agent | Result | Details |
|---|---|---|---|
| t1 ASVS L2 self-assessment + dependency scan | backend-developer | done | `docs/testing/b5-security.md` §1–3, §5 |
| t2 IDOR, authorization, upload and header checks on staging | qa-tester | done: 121 checks, 119 pass, 1 fail (low), 1 not run | `scripts/security-checks.mjs`, b5-security §4 |
| t3 k6 install + load scripts | devops-engineer | scripts written; the k6 install was blocked (needs admin) | `tests/load/seed.mjs`, `tests/load/main-flows.js`, `docs/testing/b5-performance.md` |
| t5 PERF-01 chat send latency + sign-in 500s | backend-developer | fixed, tests green, staging redeployed | `docs/build/p8-m3/t5-notes.md` |
| t4 review, measurement, this doc | Tech Lead | done | npm audit run, staging redeployed, load measured |

## 2. Findings by severity

| Severity | Findings | Status |
|---|---|---|
| Critical | none | – |
| High | SEC-02: the M2 grants script revoked DELETE on `user_claims`/`user_tokens`, so `DELETE /me` returned 500 | **fixed** (script corrected, applied to dev and staging) |
| High (performance) | PERF-01: chat send p95 4.7 s at 100 users (NFR-06 needs < 3 s) | **fixed**: p95 1.0 s |
| Medium | SEC-01 security headers (HSTS, CSP, frame, referrer, no-store on auth) | **fixed** |
| Medium | SEC-11 npm audit missing | **fixed**: 0 vulnerabilities |
| Medium | sign-in HTTP 500 on parallel sign-ins of one account (`xmin` conflict) | **fixed**, with a new integration test |
| Medium, open | SEC-03 rate limits beyond `/auth/*`; SEC-04 forwarded headers behind a load balancer; SEC-05 password length 8 and no common-password list; SEC-10 web host headers | plan in b5-security §5. SEC-04 and SEC-10 → M5 (cloud config). SEC-03 → backend task before go-live. SEC-05 → client decision |
| Low, open | SEC-06, 07, 08, 09, 12, 13, 14 (accepted), 15; PERF-02 (one list 500 in an outlier run) | plan in b5-security §5 and b5-performance §6 |

Dependencies: NuGet 0 vulnerable (18 projects), npm 0 (`npm audit` and `--omit=dev`). pub: there is no
`pubspec.lock` yet (SEC-12).

Authorization: no IDOR, role, token, upload or signed-URL bypass was found in 121 checks.

## 3. Load results against NFR-06/07 (staging, after the fixes)

The tool was an interim Node runner with the same mix as the k6 script, because k6 is not installed. Each user waits
1 s between iterations. Full table: `docs/testing/b5-performance.md` §5.

| Flow | p95 at 50 users | p95 at 100 users | Target | Result |
|---|---|---|---|---|
| Sign-in | 815 ms | 1595 ms | < 2 s | pass |
| Projects list / detail | 420 / 469 ms | 732 / 948 ms | < 2 s | pass |
| Chat send / list | 566 / 415 ms | 1008 / 817 ms | < 3 s / < 2 s | pass |
| Dashboards | 495 ms | 914 ms | < 2 s | pass |
| Error rate | 0.00% (73 req/s) | 0.00% (104 req/s) | < 1% | pass |

100 users with 1 s think time is more than the estimated NFR-07 peak (about 250 active users with normal think
times).

## 4. Changed files

- `src/api/src/Platform.Api/Program.cs`: security headers.
- `src/api/src/Platform.Api/Hubs/RealtimeHub.cs`: `BackgroundChatEvents`.
- `src/api/src/Platform.Modules.Identity/Application/AuthService.cs`: the sign-in conflict fix.
- `src/api/tests/Platform.IntegrationTests/AuthApiTests.cs`: the new parallel sign-in test.
- `infra/db/fix-grants-p8m2.sql`.
- New: `scripts/security-checks.mjs`, `tests/load/*`.
- Docs: `docs/testing/b5-security.md`, `docs/testing/b5-performance.md`, `docs/build/p8-m3/t5-notes.md`.

Tests: unit 167, architecture 6, integration 298, all passing. Staging API was redeployed and `/health/ready`
returns 200.

## 5. How to check

1. `node scripts/security-checks.mjs` (staging).
2. `node tests/load/seed.mjs`, then the load runner or k6 (b5-performance §3).
3. `dotnet test` in `src/api`.

## 6. Needs the client

- Install k6: `choco install k6 -y` in an admin PowerShell. Then re-run `tests/load/main-flows.js` with k6.
- SEC-05: decide whether the minimum password length goes from 8 to 12, with a common-password list. ASVS L2
  expects it, and it changes the AR/EN messages.
- Production must use the corrected `infra/db/fix-grants-p8m2.sql` (M5).

## 7. Carry to M4/M5

- **M4:**
  - PERF-02: read the staging log for the list 500.
  - Measure SignalR push latency.
  - Check the headers on the web host (SEC-10).
  - Regression of account deletion and sign-out after the grant fix.
- **M5:** SEC-04 forwarded headers, SEC-09 AllowedHosts, SEC-10 web host CSP/HSTS, SEC-06/14 (no query-string
  logging on `/hubs` and `/files/*/content`).
- **Before go-live (backend):** SEC-03 per-user rate limits, SEC-13 `no-store` on `/api/*`, SEC-15 upload purpose
  per role, SEC-07, SEC-08.
- **Cleanup:**
  - Remove the `qa-p8m3-*` accounts and data on staging (the cleanup script, M5).
  - Delete `%TEMP%\qa-p8m3-load.json`.
