# p12 M1 – CI workflows on GitHub Actions: verification

Phase p12 "CI1 – Continuous integration" (CR-4), milestone M1. Written by the Tech Lead (t5), 2027-01-01.
**Status: ready to push. NOT submitted.** M1 can only be submitted once the first run on `main` is green on GitHub.

Details: API dry run `p12-m1/01-api-validation.md`, web dry run + Flutter review `p12-m1/02-web-mobile-validation.md`,
how CI works `docs/operations/ci.md`.

## 1. What was built (t1–t4)

| Item | File |
|---|---|
| One workflow, 3 jobs: **API** (Release build, unit, architecture, integration against a `postgres:17` service), **Web** (typecheck, lint, vitest, build), **Mobile** (Flutter 3.38.4: pub get, analyze, unit/widget tests in `test/` only) | `.github/workflows/ci.yml` |
| CI database setup: roles + `dsr_dev` in the throw-away container, `dsr_app` limit 60, EF migrations through DbTool, `check-grants.sql` must be empty | `infra/ci/db-setup.sh` |
| Fresh throw-away ES256 JWT key per run (masked, never stored) | `infra/ci/jwt-key.sh` |
| CI guide for the team and the client | `docs/operations/ci.md` |
| CI badge + link | `README.md` |
| Test-result outputs ignored | `src/web/.gitignore` (`vitest-results/`), `src/mobile/.gitignore` (`flutter-test-results.json`) |

Design points: triggers `push` + `pull_request` (all branches) + manual `workflow_dispatch`; no path filters on purpose
(a skipped job can't satisfy a required check); `permissions: contents: read`; concurrency per ref with
cancel-in-progress; timeouts 40/20/25 min; after a good restore/install each check runs even if an earlier one failed
(one run shows all problems); test results uploaded as artifacts (14 days); NuGet, npm and Flutter caches.

## 2. Local validation

| Check | Result |
|---|---|
| API job steps on a clean PostgreSQL 17 (t2) | build OK; unit **369/0**, architecture **6/0**, integration **428/428**; grants check empty |
| Web job steps (t3) | typecheck, lint, build OK; vitest **323 passed + 4 skipped** |
| Mobile job | static review only (no Flutter on this server); last Mac run flutter test 409/0 (2026-12-27). Risks F-1..F-4 in `02-web-mobile-validation.md` §3 |
| Workflow lint (t5) | **actionlint 1.7.12 could not be run**: the official Windows binary was downloaded and its SHA-256 matches the release checksum, but unpacking/running executables is blocked in this environment. Equivalent check instead (`workspace/p12-t5-lint.cjs`: js-yaml parse + structure): valid YAML, no tabs, triggers, read-only permissions, concurrency, every job on `ubuntu-latest` with a timeout, every step has exactly one of `uses`/`run`, step ids unique and defined before `steps.<id>` is used, actions pinned to a major version, unique job names, Flutter 3.38.4, scripts called with `bash`. All pass (`secrets` appears only in comments; no `${{ secrets.* }}`). GitHub itself rejects an invalid workflow on push, so the first run is the final syntax proof. |
| TL review (t5) | see §3 |

## 3. TL review of `ci.yml` (t5)

| Point | Result |
|---|---|
| Triggers | push + pull_request, no branch filter, plus manual run. OK |
| Secrets / deploys | none. Only throw-away values for a container that dies with the job (`ci.md` §2). JWT key generated per run and masked. OK |
| `infra/ci/*.sh` | called as `bash infra/ci/…sh` → **no exec bit needed**, no `git update-index --chmod=+x` required. Both use `set -euo pipefail`; db-setup forces `PGHOST=localhost` (service container, not the socket). OK |
| Flutter version | `subosito/flutter-action@v2`, `flutter-version: 3.38.4`, stable, cached. OK |
| Timeouts | API 40, Web 20, Mobile 25 min. OK |
| Concurrency | `ci-<workflow>-<ref>`, cancel-in-progress. OK (on `main` a newer push also cancels the older run; accepted, the newest commit is the one that matters) |
| Fix in t5 | `ci.md` §8 failing-test example now points at a real file, `src/web/src/test/realtime.test.ts` (inside `describe('realtime subscribe'`). |

Findings: no critical/high. Low: action major versions (checkout@v7 etc.) are taken from t2 (CI-5) and could not be
checked against GitHub from here; if one doesn't exist the first run fails at "Set up job" with a clear message → we
change the tag.

## 4. Fixes found while preparing CI (t2)

| # | Problem | Fix |
|---|---|---|
| CI-1 | grants check failed: dev SQL sets `dsr_app` limit 120, prod rule is 60 | `db-setup.sh` sets 60; suite passes within it |
| CI-2 | 355 integration tests failed: `Jwt:PrivateKey` only in user-secrets | `jwt-key.sh` makes a throw-away key per run |
| CI-3 | test clean-up only accepts `*_dev`/`*_test` databases | CI database named `dsr_dev` in the container |
| CI-4 | Git Bash openssl wrote SEC1, .NET wants PKCS#8 | explicit `openssl pkcs8 -topk8` |
| CI-5 | Node-20 v4 actions; setup-dotnet cache needs lock files | newer action majors; explicit `actions/cache` for NuGet |

## 5. Acceptance vs CR-4 / milestone "done when"

| Criterion | Status |
|---|---|
| Workflows for API (incl. integration with PG 17), web, Flutter | done |
| Caching + path filters | caching done; path filters deliberately not used (§1, `ci.md` §1) |
| Linux-only test fixes | CI-1..CI-5 done; Flutter on Linux unproven (F-1..F-4) |
| `docs/operations/ci.md` (runs, failures, local equivalents, minutes, branch protection) | done |
| No deploys, no secrets | done |
| Validated locally (actionlint or equivalent) | equivalent check done (§2) |
| Client has pushed the workflows | **pending** |
| **First run on `main` green** (TL checks the run page or the client's screenshot/link) | **pending** |
| Failing-test check described | done (`ci.md` §8); running it = client step 5 |

## 6. Exact push list (p12 only)

New files:
```
.github/workflows/ci.yml
infra/ci/db-setup.sh
infra/ci/jwt-key.sh
docs/operations/ci.md
docs/build/p12-m1-verification.md
docs/build/p12-m1/01-api-validation.md
docs/build/p12-m1/02-web-mobile-validation.md
```
Changed files:
```
README.md                 (CI badge)
docs/README.md            (index lines; also has p13 lines)
src/web/.gitignore        (vitest-results/)
src/mobile/.gitignore     (flutter-test-results.json)
```
**No `chmod` needed** (scripts are run with `bash`). Line endings: both `.sh` files are LF and `.gitattributes`
gives them `eol=lf`, so they reach Linux unchanged (checked in t5).

Note: the working tree also holds p13 (CR-5) changes (`src/api/…`, `src/web/…`, `docs/api/openapi.json`, …). CI
tests whatever is pushed. Pushing them together is fine if p13 is meant to go now (its tests passed locally in p13
t4); if not, push only the files above first.

## 7. Client steps

1. **Push** the files in §6 to `main`.
2. Open GitHub → **Actions** → the "CI" run, and send us the **run link** (or a screenshot, or just say "CI ran").
   The first run takes longer (empty caches, ~10–15 min).
3. **Red job? We fix it.** We read the log/artifacts, fix the cause and give you a new push list; repeat until all
   3 jobs are green. Then we submit M1.
4. **Branch protection** (after the first run, because a check can only be selected once it has run):
   Settings → Branches/Rulesets → rule for `main`: require a pull request; require status checks, selecting exactly
   `API (build, unit, architecture, integration)`, `Web (typecheck, lint, vitest, build)`,
   `Mobile (analyze, unit/widget tests)`; require branches up to date; block force pushes and deletion
   (`ci.md` §7). Note: this also stops direct pushes to `main` – from then on push to a branch and open a PR.
5. **Failing-test check** on a throw-away branch `ci-red-check` (`ci.md` §8): Web must be ❌ at "Unit tests
   (vitest)" with `ci red check` in the log; then delete the branch and send us the link/screenshot.

## 8. Open items

- O-1 First green run on GitHub (blocks submit). Flutter on Linux (F-1..F-4) and action tags are proven only then.
- O-2 actionlint not run here (blocked); optional: the client can run it, or we add an actionlint step to CI later.
- O-3 Linux optional native npm packages (rolldown/esbuild/tailwind oxide) proven only by the first run (low).
- O-4 Free minutes on a private repo: watch usage after a week (`ci.md` §6).

## 8a. First GitHub run (2027-01-01) and fixes

The client pushed and ran CI (run 53109252754, screenshots `docs/build/ci.png`, `ci-mobile-error.png`,
`ci-web-error.png`). API was green; Web and Mobile were red.

- **Mobile, Analyze:** 2 `unintended_html_in_doc_comment` infos in
  `src/mobile/lib/features/auth/presentation/auth_error_text.dart:67-68` (comment from p11 m2). Fixed in p11 m3 t6
  with backticks; a clean copy on the Mac exits 0 on all 3 CI commands. `ci.yml` is unchanged.
- **Web, vitest 1/327 failed:** `signup-otp.test.tsx` › "mobile OTP › continues to the profile step…" took the
  second-to-last API call as the verify call. On the slower runner, `/client` calls
  (`notifications/unread-count`, `dashboard/client`) came first. This was a test bug, not an app bug.
  - Fix: the test now finds the verify calls by path.
  - `src/test/setup.ts` now waits up to 5 s (`asyncUtilTimeout` 5000) instead of 1 s.
  - Also fixed the unpushed p11 t10 tests:
    - the missing `tick` import in `account.test.tsx`
    - the countdown stepping in `otp-length.test.tsx`
    - one lint line in `e2e/p11/phone-4digit-lock.spec.ts`
- **Local result** (`CI=true`, `TZ=UTC`): vitest 325/0/4 skipped ×3 (1 CI order, 2 shuffled); typecheck and lint clean.
- **Push together** (the tests depend on the p11 m3 code):
  - p12: `src/web/src/test/signup-otp.test.tsx`, `src/web/src/test/setup.ts`
  - p11 m3 web:
    - `src/web/src/api/client.ts`
    - `src/web/src/features/auth/OtpVerifyPage.tsx`
    - `src/web/src/features/account/ReauthDialog.tsx`
    - `src/web/src/test/{account,helpers,otp-length,session}.test.tsx` (`helpers.tsx`)
    - `src/web/e2e/p11/phone-4digit-lock.spec.ts`
  - p11 m3 mobile: `auth_error_text.dart`, `auth_interceptor.dart`, `otp_sign_in_page.dart`, `reauth_sheet.dart`,
    `integration_test/lock_test.dart`
  - Best pushed once p11 m3 t7 passes on the devices.
- **Next:** the client pushes → green run on all 3 jobs → branch protection + `ci-red-check` → submit M1.

## 9. Delete by hand

- `src/web/vitest-results/` (local junit output; gitignored)
- `workspace/tools-actionlint/` (downloaded actionlint zip, not used)
- `workspace/p12-t5-lint.cjs` (keep until M1 is submitted, then delete)
