# Infrastructure

Production = **one netcup VPS (Debian 13)** running the Docker Compose stack in `infra/vps/` (client decision
2026-12-28; phase p10 R1). This dev server has no Docker: dev and local staging run natively with the PowerShell
scripts in `scripts/` (PostgreSQL 17 as a Windows service). No CI/CD before go-live (client decision 2026-12-18).

| What | Where |
|---|---|
| **Production stack** (caddy, web/nginx, api, worker, postgres 17, redis, clamav, `migrate` tool), `.env.example`, Caddyfile, DB init script | `infra/vps/` (`README.md` there) |
| **VPS runbook** (first install, `.env`, modes and guard, deploy, rollback, health/logs, move to a new server) | `docs/operations/vps-runbook.md` (parts in `docs/operations/vps-runbook/`) |
| ~~Cloud compose (api, web, redis, minio)~~ **superseded by `infra/vps`**, kept only for reference, do not use | `infra/cloud/` |
| Database scripts (grants, audits, go-live cleanup) | `infra/db/` |
| Dev quick start, staging deploy, backups, secrets | `docs/operations/environments.md` |
| Local scripts (`dev`, `migrate`, `deploy-api`, `deploy-web`, `backup-db`, `restore-db`, build/test/check) | `scripts/` (`scripts/README.md`) |
| Images | `src/api/Dockerfile` (api), `Dockerfile.worker`, `Dockerfile.migrate` (DbTool), `src/web/Dockerfile` + `nginx.conf` |

`infra/vps/.env` and `infra/vps/secrets/` hold secrets: never committed (`.gitignore` already covers `.env` and
`**/secrets/`).
