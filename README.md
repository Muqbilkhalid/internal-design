# Interior Design & Fit-out Platform (monorepo)

[![CI](https://github.com/Muqbilkhalid/internal-design/actions/workflows/ci.yml/badge.svg)](https://github.com/Muqbilkhalid/internal-design/actions/workflows/ci.yml)
Build + tests run on every push: see [docs/operations/ci.md](docs/operations/ci.md). The repository is private, so the
badge only shows to signed-in members.

| Folder | Content | Owner (milestone) |
|---|---|---|
| `src/api/` | ASP.NET Core API (.NET 10 modular monolith), worker, EF Core migrations, tests | backend-developer (p2 M2) |
| `src/web/` | React 19 + TypeScript + Vite web app, all roles | frontend-web-developer (p2 M3) |
| `src/mobile/` | Flutter client app (Android + iOS) | mobile-developer (p2 M4) |
| `infra/` | Docker Compose for local dev, manual deploy scripts, environment docs (no CI/CD before go-live) | devops-engineer (p2 M5) |
| `scripts/` | Build, test and pre-merge check scripts that replace CI: see `scripts/README.md` | Tech Lead |
| `docs/` | Requirements, architecture, database, design. Start at `docs/README.md` | all |

Rules: `docs/architecture/git.md` (branches, commits, reviews, `.gitignore` ownership) and
`docs/architecture/coding-standards.md`. The `.gitignore`, `.gitattributes` and `.editorconfig` files are owned by
the Tech Lead: ask for changes, don't edit them.

Quick start (after the apps are scaffolded): `pwsh scripts/check.ps1` runs build + tests for every app.
