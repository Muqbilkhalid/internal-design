# p8 M4 verification – QA: accessibility audit and full regression (B5)

Date: 2026-12-23. Owner: QA Tester; review and t5 by the Tech Lead. Staging: API :5300, web :5301. Chromium only, no commits.

## 1. Tasks

| Task | Agent | Result |
|---|---|---|
| t1 WCAG 2.1 AA audit (axe + keyboard, AR/EN) | qa-tester | 27 pages × 2 locales; 0 critical, 3 serious (A11Y-01..03), 2 moderate (A11Y-04..05) |
| t2 Fix a11y issues | frontend-web-developer | A11Y-01..05 fixed (language switch name, unread dot, dialog focus trap/return via `useDialogFocus`, skip link, page titles); typecheck, build, vitest 270/4 skipped green. Staging web redeployed by the TL |
| t3 Browser regression + a11y re-run | qa-tester | 59 checks B1–B4 × AR/EN = 118 runs, **all pass**, no retries; axe **0 violations**, KB-01..12 pass |
| t4 API regression + M2 condition + PERF-02 | qa-tester | 106/106 API checks pass (`scripts/b5-api-regression.mjs`), incl. 30 M2 grant checks, no 500 |
| t5 k6, log, smoke, tests, mobile checklist, this doc | tech-lead-architect | see §2–§5 |

## 2. Regression results (`docs/testing/b5-results.md`)

- Browser: 59/59 in AR and EN. API: 106/106 on staging. `dotnet test`: unit 167, architecture 6, integration 298, all pass.
- Smoke on staging: **41 pass / 0 fail / 10 skip** (skips = manual/mobile cases). Run file `docs/testing/smoke/2026-12-23-staging.md`.
- Bugs: **none** (0 critical, 0 high, 0 medium).

## 3. The PM's M2 grant condition – met

Sign-out (refresh token revoked, mobile + web cookie), refresh rotation (old token 401, reuse revokes the family), unlink Google/Apple
(not-linked → 404, bad token → 401; a real linked login needs the providers), client `DELETE /me` (204; 409 with active service; 403
without re-auth; anonymized; sign-in fails after), freelancer and client deactivate/reactivate (blocked + tokens revoked, then allowed).
Staging log: **0** `42501`/`permission denied`. **No re-grant needed**; `infra/db/fix-grants-p8m2.sql` unchanged.

## 4. PERF-02 and k6 (`docs/testing/b5-performance.md` §7)

- PERF-02 cause from the staging log: the single 500 was `53300` (PostgreSQL connection slots exhausted) under 100 VUs with the other
  local apps; not a code or grant fault. Closed as low; **M5 action:** `Maximum Pool Size` per production connection string, sum below
  `max_connections`, alert at 80 % connection use.
- k6 on staging: 50 VUs 12,457 requests, 100 VUs 4,725 requests, **0.00 % errors**, every threshold met (p95 all flows ≤ 547 ms at
  100 VUs, sign-in 869 ms). NFR-06 confirmed with k6. k6 process ended with the run.

## 5. Other documents

- `docs/testing/b5-a11y.md`: audit, findings, re-run (all fixed).
- `docs/testing/b5-mobile-checklist.md`: B1–B4 mobile checklists combined (99 checks, run order, result grid) for the client's Mac.
- `docs/testing/b5-security.md`: SEC-05 marked **accepted by the client** (password minimum stays 8).
- `tests/load/seed.mjs`: test-data prefix now `QA_PREFIX` (default `qa-p8m4`). `.gitignore`: `a11y-out/` added.
- New: `src/web/e2e/b5-a11y.spec.ts`, `scripts/b5-api-regression.mjs`, `@axe-core/playwright` (web devDependency).

## 6. Open points

- Manual: mobile checklist on the Mac (client); a11y items not automatable (screen reader, 200 % zoom, wizard steps 2–6 axe, open-dialog
  scans) → UAT/M6 checklist.
- Delete by hand (runs couldn't): `src/web/a11y-out/sum.cjs` (also makes `npm run lint` fail until deleted), `src/web/e2e/tmp-probe.spec.ts`.
- Go-live cleanup: `qa-p8m4-*` accounts/data (API regression + `qa-p8m4-load-*`), plus the `qa-*` accounts the specs create.
- M5: connection pool sizing (PERF-02), SEC-04/10 headers; backend: SEC-03 per-user rate limits.
- No dev server, browser, test runner or k6 left running; staging API and web stay up.
