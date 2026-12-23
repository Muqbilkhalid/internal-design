# p7 M6 verification – QA: B4 test cases, browser checks and B1–B3 regression

Date 2026-12-23. Details and per-case results: `docs/testing/b4-results.md`. Test data `qa-p7m6-*`. No commits.

## 1. Staging (t1, Tech Lead)

| Step | Result |
|---|---|
| Backup | `%LOCALAPPDATA%\dsr\staging\backups\dsr_staging-20261222-233811.dump` (930,703 B) |
| Deploy API | `deploy-api.ps1 -Environment staging`: :5300 `/health/ready` 200 |
| Deploy web | `deploy-web.ps1 -Environment staging`: :5301 |
| Smoke | **31 pass / 0 fail / 10 skip** (`docs/testing/smoke/2026-12-22-staging.md`) |

Fix: `scripts/smoke.ps1` SMK-06 expected 50 tables. B4 has 54 tables (p7 M3), so the check now expects 54.

## 2. Results (t2, t5, t6, qa-tester)

| Area | Result |
|---|---|
| B4 API cases (dev) | 75 results: 72 pass, 1 fail (B4-BUG-01, minor), 2 script errors |
| N-01..N-22 | N-01..N-19 and N-22 have evidence (in-app, dev outbox, push ids only, AR recipients). N-21 `OFFER_48H` and `CLIENT_3D` pass. N-20 was removed from the SRS |
| Email opt-out, HUB-09 | PASS: chat and reminder emails are skipped; WORKFLOW can't be turned off |
| Staging key API cases | 10 PASS, S-05 NOT RUN (script error; covered on dev) |
| Browser B4, staging | **26/26 PASS** AR + EN. The strict `b4-live` spec proves the WebSocket upgrade and that chat and bell update live with no reload |
| Browser B4, dev | 14 PASS, 2 FAIL (bell, B4-BUG-03), 10 NOT RUN (`b4-freelancer`, `b4-admin`). WebSocket upgrade through the Vite `/hubs` proxy passes |
| B1–B3 regression, staging | **94/96 PASS**, 2 FAIL (B1-WEB-43 `/admin` at 360 px, B4-BUG-04). This is the re-run p7 M4 asked for |
| Mobile | still code only; `03-mobile-checklist.md` unchanged |

## 3. Bugs

There are no critical or high bugs, so nothing had to be fixed in M6. These go to M7:

| ID | Severity | Note |
|---|---|---|
| B4-BUG-03 | major | Dev web only: the bell doesn't rise live after a chat message. The hub event reaches real WebSocket clients, and staging passes, so the release build is fine. Check the dev badge handler and the Vite proxy |
| B4-BUG-04 | major | `/admin` dashboard has a 41 px horizontal overflow at 360 px (AR + EN) |
| B4-BUG-01 | minor | Empty chat message returns 400 `validation_failed`; the docs say `body_or_attachment_required`. Align the code or the doc |
| B4-BUG-02 | low | Admin search doesn't match email (FR-67 doesn't ask for it). PM to confirm |

## 4. Not run (carry to M7)

- The 30-min chat email digest, and N21-04 (no repeat reminder in the window).
- Dev `b4-freelancer` and `b4-admin` (`npm run e2e:dev -- b4-freelancer.spec.ts b4-admin.spec.ts`). Both pass on staging.
- Staging S-05 re-run (use `fileIds`).
- The earlier "128/128" B1 figure also counted checks that aren't Playwright specs; only the 96 Playwright results were re-run.
- Dev has 121 leftover QA admin accounts, so each reminder fans out to all of them. Add them to the go-live cleanup with `qa-p7m6-*`.

## 5. State

Dev API and staging (API + web) are stopped. The Vite server on :5180 was already running before M6 and was left alone.

**How to check:**
1. `pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly` and `pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`.
2. `pwsh scripts/smoke.ps1 -Environment staging` (expect 31/0/10).
3. In `src/web`, `npm run e2e:staging -- b4-live.spec.ts` (expect 8/8).
