# Git branching and review rules

Version 1.1 · 2026-12-18 · Tech Lead / Architect
(1.1: monorepo layout chosen, `.gitignore` ownership §7, scripts replace CI until go-live.)

## 1. Repository layout: one monorepo
Decision (p2 M1): **one Git repository** at `C:\Users\khaled\Desktop\internal design\` (already initialised), not
four. Reasons: one small team; the API contract, generated clients, web and mobile change together in one PR; docs
live next to the code; no CI yet, so one set of scripts covers everything. The rules below are the same as for
several repos; split later only if teams grow (each folder is self-contained).

| Folder | Content | Was planned as repo |
|---|---|---|
| `src/api/` | ASP.NET Core API + worker + migrations + tests | `platform-api` |
| `src/web/` | React web app | `platform-web` |
| `src/mobile/` | Flutter client app | `platform-mobile` |
| `infra/` | Docker Compose (dev), manual deploy scripts; Terraform/Helm later | `platform-infra` |
| `scripts/` | Build, test, check scripts (replace CI until go-live) | — |
| `docs/` | Requirements, architecture, database, design (`docs/README.md`) | — |

Tags are per app: `api/vX.Y.Z`, `web/vX.Y.Z`, `mobile/vX.Y.Z`.

## 2. Branches (Git Flow, light)
| Branch | Purpose | Created from | Merges into |
|---|---|---|---|
| `main` | Production code only. Every commit is a released, tagged version | — | — |
| `develop` | Integration branch; deployed **manually by script** to **dev** | `main` (once) | `release/*` |
| `feature/<ticket>-<short-name>` | One task (e.g. `feature/P2-M3-T4-assign-freelancer`) | `develop` | `develop` via PR |
| `release/<version>` | Stabilisation; deployed to **staging** by script; only fixes | `develop` | `main` (tag) and back into `develop` |
| `hotfix/<version>-<short-name>` | Urgent production fix | `main` | `main` (tag) and `develop` |

- `main` and `develop` are protected (once a remote exists): no direct pushes, no force pushes, linear history
  (squash merge for features, merge commit for release/hotfix).
- Delete feature branches after merge.

## 3. Commit messages (Conventional Commits)
```
<type>(<scope>): <summary in imperative, ≤ 72 chars>

<body: what and why>
Refs: P2-M3-T4
```
Types: `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `build`, `ci`, `perf`, `security`.
Scopes: app or module (`api`, `web`, `mobile`, `infra`, `workflow`, `identity`, `chat`, `web-admin`, `mobile-auth`, …).
Breaking API change: `!` after the scope and a `BREAKING CHANGE:` footer (needs a new API version per NFR-20).

## 4. Pull requests
- Template: what/why, linked task id, screenshots (AR + EN) for UI, test evidence, migration notes, checklist of the
  "Must" rules in `coding-standards.md`.
- **Checks required to merge (no CI until go-live):** the author runs `pwsh scripts/check.ps1` on the merged-with-
  `develop` branch and pastes the summary in the PR (build, lint/format, unit tests, migration apply test, dependency
  audit, secret check). The reviewer re-runs it for Workflow/Identity/migration PRs. See `scripts/README.md`.
  Container and image scanning start with CI after go-live.
- **Reviews:** 1 approval from a peer; **Tech Lead approval required** for: Workflow/Assignments/Identity modules,
  authorization code, migrations, API contract changes, infrastructure, security-related changes, and any
  `.gitignore` / `.gitattributes` / `.editorconfig` change (§7). DBA approval for migrations that touch indexes,
  triggers, grants or large tables.
- Reviewer checks: contract compliance, authorization on every endpoint, input validation, no secrets, EF-only DB
  access, tests, AR/EN/RTL.
- PRs open longer than 2 working days are flagged in the stand-up.

## 5. Versioning and tags
- Semantic Versioning per app: `MAJOR.MINOR.PATCH`, tags `api/vX.Y.Z`, `web/vX.Y.Z`, `mobile/vX.Y.Z` on `main`.
- API: URL major version (`/api/v1`); a breaking change creates `/api/v2` and the old version stays until the mobile
  forced-update date (NFR-20).
- Mobile: `version: X.Y.Z+build` in `pubspec.yaml`; build number increases on every store build.
- Release notes generated from Conventional Commits.

## 6. Environments (manual until go-live)
| Branch | Environment | Deploy |
|---|---|---|
| `develop` | dev (local Docker Compose) | `infra/` scripts, by the developer |
| `release/*` | staging (Saudi region) | Documented script by DevOps; QA sign-off required |
| `main` tag | production | Script, **only inside an approved release phase, done/approved by the client** |

CI/CD becomes its own phase after go-live (client decision 2026-12-18); it will run the same `scripts/`.

## 7. `.gitignore` and repo config ownership
- The **Tech Lead owns** every `.gitignore` (root, `src/api/`, `src/web/`, `src/mobile/`), `.gitattributes` and
  `.editorconfig` (client request 2026-12-18).
- Other agents and developers **do not edit them**. They ask the Tech Lead (hand-off or PR comment) with the path
  pattern and the reason; the Tech Lead changes the file in a `chore(repo): …` commit.
- Root file: secrets, `.env*` (only `.env.example` is committed), keys/certificates, local config, OS and IDE
  folders, logs, coverage. App files: build output and tool caches of that stack.
- Never commit: secrets, `.env` files, signing keys, `google-services.json` / `GoogleService-Info.plist`,
  `appsettings.*.Local.json`, build output, IDE folders. Secrets go in `dotnet user-secrets` (dev) or the
  environment's secret store. `scripts/check.ps1` fails if a tracked file matches the root ignore rules.
- Lock files **are** committed: `package-lock.json`, `pubspec.lock`, `packages.lock.json` (if enabled).
