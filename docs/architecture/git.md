# Git branching and review rules

Version 1.0 · 2026-12-17 · Tech Lead / Architect

## 1. Repositories
| Repo | Content |
|---|---|
| `platform-api` | ASP.NET Core API + worker + migrations + tests |
| `platform-web` | React web app |
| `platform-mobile` | Flutter client app |
| `platform-infra` | Terraform, Kubernetes manifests/Helm, CI templates |

(A monorepo is acceptable if the client prefers one repository; the rules below stay the same.)

## 2. Branches (Git Flow, light)
| Branch | Purpose | Created from | Merges into |
|---|---|---|---|
| `main` | Production code only. Every commit is a released, tagged version | — | — |
| `develop` | Integration branch; deployed automatically to **dev** | `main` (once) | `release/*` |
| `feature/<ticket>-<short-name>` | One task (e.g. `feature/P2-M3-T4-assign-freelancer`) | `develop` | `develop` via PR |
| `release/<version>` | Stabilisation; deployed to **staging**; only fixes | `develop` | `main` (tag) and back into `develop` |
| `hotfix/<version>-<short-name>` | Urgent production fix | `main` | `main` (tag) and `develop` |

- `main` and `develop` are protected: no direct pushes, no force pushes, linear history (squash merge for features,
  merge commit for release/hotfix).
- Delete feature branches after merge.

## 3. Commit messages (Conventional Commits)
```
<type>(<scope>): <summary in imperative, ≤ 72 chars>

<body: what and why>
Refs: P2-M3-T4
```
Types: `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `build`, `ci`, `perf`, `security`.
Scopes: module or feature (`workflow`, `identity`, `chat`, `web-admin`, `mobile-auth`, …).
Breaking API change: `!` after the scope and a `BREAKING CHANGE:` footer (needs a new API version per NFR-20).

## 4. Pull requests
- Template: what/why, linked task id, screenshots (AR + EN) for UI, test evidence, migration notes, checklist of the
  "Must" rules in `coding-standards.md`.
- **Checks required to merge:** build, lint/format, unit + integration tests, migration apply test (API), dependency and
  secret scanning, container scan.
- **Reviews:** 1 approval from a peer; **Tech Lead approval required** for: Workflow/Assignments/Identity modules,
  authorization code, migrations, API contract changes, infrastructure, security-related changes. DBA approval for
  migrations that touch indexes, triggers, grants or large tables.
- Reviewer checks: contract compliance, authorization on every endpoint, input validation, no secrets, EF-only DB
  access, tests, AR/EN/RTL.
- PRs open longer than 2 working days are flagged in the stand-up.

## 5. Versioning and tags
- Semantic Versioning per app: `MAJOR.MINOR.PATCH`. Tag `vX.Y.Z` on `main` at release.
- API: URL major version (`/api/v1`); a breaking change creates `/api/v2` and the old version stays until the mobile
  forced-update date (NFR-20).
- Mobile: `version: X.Y.Z+build` in `pubspec.yaml`; build number increases on every store build.
- Release notes generated from Conventional Commits.

## 6. Environments
| Branch | Environment | Deploy |
|---|---|---|
| `develop` | dev | Automatic on merge |
| `release/*` | staging | Automatic on push; QA sign-off required |
| `main` tag | production | Manual approval in CI; **only inside an approved release phase, done/approved by the client** |
