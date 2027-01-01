# CI: build and tests on every push (p12, CR-4)

CI = GitHub Actions runs the build and the automated tests on every push and pull request.
**CI only. No deploys, no secrets, no real providers.** Deploys stay manual (`infra/vps/deploy.sh`).
Workflow file: `.github/workflows/ci.yml` (workflow name `CI`). Repo: `Muqbilkhalid/internal-design` (private).
Dry-run evidence: `docs/build/p12-m1/01-api-validation.md`, `02-web-mobile-validation.md`.

## 1. What runs

**Triggers:** every push (all branches), every pull request, and a manual run (Actions → CI → *Run workflow*).
**Shared settings:**
- `concurrency`: a new push to the same branch cancels the older run of that branch (saves minutes).
- `permissions: contents read` only. Runs on `ubuntu-latest` (Linux only).
- **No path filters, on purpose.** A job that is skipped by a filter stays "pending" and can never satisfy a
  required check (§6). The suite is small, so everything runs every time.
- Caches: NuGet packages, npm (`package-lock.json`), Flutter SDK + pub.
- Senders are the dev/capturing ones (no SMS, email or push leaves the runner).

| Job (exact name) | Timeout | Steps |
|---|---|---|
| **API (build, unit, architecture, integration)** | 40 min | restore → build Release → unit tests → architecture tests → create DB + roles + migrations + grants check (`infra/ci/db-setup.sh`, PostgreSQL 17 service container) → throw-away JWT key → integration tests → upload `api-test-results` |
| **Web (typecheck, lint, vitest, build)** | 20 min | `npm ci` → typecheck → lint → vitest → `npm run build` → upload `web-test-results` |
| **Mobile (analyze, unit/widget tests)** | 25 min | Flutter 3.38.4 → `pub get` → `flutter analyze` → `flutter test` (`test/` only, never `integration_test/`) → upload `mobile-test-results` |

The three jobs run in parallel. After a good install/build, later steps still run when an earlier one failed, so one
run shows all the problems (test steps are skipped only when the build itself failed).

## 2. Throw-away values (not secrets)

- The workflow contains CI-only passwords (`ci-only-not-secret`, `ci-only-app`, `ci-only-migrator`,
  `ci-only-retention`). They protect a PostgreSQL container that exists only for the job and is destroyed with it, on
  a runner nobody can reach. They open nothing real, so they are not secrets and may sit in git.
- The **JWT signing key** is generated fresh on every run (`infra/ci/jwt-key.sh`), masked in the log, never stored.
  Tokens from one run mean nothing in another.
- The CI database is named `dsr_dev` inside that container, because the integration tests only clean up on
  `localhost` databases ending in `_dev`.
- **Real secrets never go into CI** (no repository secrets are used). Staging/production passwords, provider keys and
  the VPS key stay out of GitHub.

## 3. Local equivalents

| CI step | Run locally (repo root) |
|---|---|
| API build + unit | `cd src/api; dotnet build Platform.slnx -c Release; dotnet test tests/Platform.UnitTests -c Release` or `pwsh scripts/test-all.ps1 -Only api-unit` |
| Architecture | `pwsh scripts/test-all.ps1 -Only api-arch` |
| DB setup + integration | `pwsh scripts/test-all.ps1 -Only api-integration` (uses the local PostgreSQL and the user-secrets from `scripts/db-setup.ps1`) |
| Web typecheck / lint / vitest | `pwsh scripts/test-all.ps1 -Only web-typecheck,web-lint,web-vitest` or in `src/web`: `npm run typecheck`, `npm run lint`, `npm run test` |
| Web build | `cd src/web; npm run build` |
| Mobile | `cd src/mobile; flutter pub get; flutter analyze; flutter test` |
| Everything quick | `pwsh scripts/check.ps1` (build + tests for every app) |

## 4. How to read a failure

1. GitHub → **Actions** tab → click the red run (the commit or PR shows ❌ too).
2. Click the red **job** (API, Web or Mobile). Steps are listed; the **red step** is the problem. Open it and read
   the last lines (the failing test name and message).
3. Download the **artifacts** at the bottom of the run page: `api-test-results` (`.trx`), `web-test-results`
   (`junit.xml`), `mobile-test-results` (`flutter-test-results.json`). Kept 14 days.

Typical causes:

| Red step | Usual cause |
|---|---|
| Create database… grants check | A new migration forgot its `GRANT` (`dsr_app` has SELECT only by default; see `docs/operations/backup-restore.md` §10), or a migration is broken on an empty DB |
| Build (Release) | Compile error or a warning treated as an error; also seen only on Linux: file-name case, path separators |
| Integration tests | Real behaviour change, or a test that depends on Windows/local data |
| Typecheck / Lint | Type error; the web lint is strict |
| `npm ci` | `package.json` and `package-lock.json` out of sync: run `npm install` locally and commit the lockfile |
| Analyze | `flutter analyze` also fails on *info* messages, not only errors |
| `pub get` | `pubspec.yaml` and `pubspec.lock` out of sync |

## 5. How to re-run

- A failure that looks like a hiccup (network, runner): run page → **Re-run failed jobs**.
- Without a new commit: Actions → CI → **Run workflow** → pick the branch.
- Need a fresh run on a branch: `git commit --allow-empty -m "ci: re-run"` and push.

## 6. Minutes budget (private repository)

Private repos use the GitHub plan's free minutes. **Assumption to check** in GitHub → Settings → Billing and plans:
Free plan = 2,000 min/month, Pro = 3,000 min/month. Linux minutes count 1:1 (Windows ×2 and macOS ×10 are not used).

| Job | Estimate per run |
|---|---|
| API | about 6–9 min |
| Web | about 4–5 min (vitest alone ~2.5 min) |
| Mobile | about 4–6 min |
| **One push, all jobs** | **about 15–20 billed minutes** |

So the Free plan covers about 100+ pushes a month. Cancelled older runs (concurrency) save minutes, and
cached runs are faster than the first. If the budget runs short: push less often to feature branches, or ask the TL to
add path filters back together with a different required-check setup. Public repos are free, but this one stays private.

## 7. Branch protection (the client sets it in GitHub)

Settings → Branches (or Rules → Rulesets) → add a rule for `main`, and the same for `develop` if it is used
(`docs/architecture/git.md` §2):

- **Require a pull request before merging.**
- **Require status checks to pass**, and select these three exactly:
  - `API (build, unit, architecture, integration)`
  - `Web (typecheck, lint, vitest, build)`
  - `Mobile (analyze, unit/widget tests)`
- **Require branches to be up to date before merging.**
- **Block force pushes** and **block deletion.**

A check can only be selected **after it has run once** on the repo, so push the workflow first and set the rule after
the first run. Note for a one-person team: "require a pull request" also stops the owner pushing straight to `main`;
that is intended (git.md). Do not add an "approvals required" count unless a second reviewer exists.

## 8. Acceptance check: a failing test must turn the run red

Do this once, on a throw-away branch (PowerShell or Git Bash, repo root):

```
git switch -c ci-red-check
```
Open `src/web/src/test/realtime.test.ts` and add this line inside `describe('realtime subscribe', () => {`
(line 24), e.g. as its first line:
```
it('ci red check', () => { expect(1).toBe(2); });
```
(`it` and `expect` are already imported in that file.)
```
git commit -am "ci: deliberate failing test"
git push -u origin ci-red-check
```
Look at GitHub → Actions: the **Web** job must be ❌ at *Unit tests (vitest)*, with `ci red check` in the log, and
the API and Mobile jobs green. Then undo everything:
```
git switch main
git branch -D ci-red-check
git push origin --delete ci-red-check
```
Tell the Tech Lead the result (a screenshot or the run link is enough).

## 9. What CI does not cover

- Browser tests (Playwright AR/EN) against staging, the UAT suites, `scripts/smoke.ps1`.
- Load tests (k6) and the security/accessibility checks.
- Real devices: Flutter integration tests on Mac, iOS simulators, Android emulator, push on phones.
- Deploys: `infra/vps/deploy.sh`, rollback, migrations on the VPS stay manual and approved (no CD until after go-live).
- Real providers: Msegat SMS, email, Firebase push, Google/Apple sign-in, backups to pCloud.
- Docker image builds for the VPS (images are built on the VPS).

Run these with `pwsh scripts/test-all.ps1` before a release; CI is the quick safety net on every push.
