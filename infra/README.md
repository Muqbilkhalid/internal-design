# Infrastructure

Docker is **only for the future cloud deployment**. This server has no Docker; dev and local staging run natively
with the PowerShell scripts in `scripts/` (PostgreSQL 17 installed as a Windows service). No CI/CD before go-live
(client decision 2026-12-18).

| What | Where |
|---|---|
| Dev quick start, staging deploy, backups, secrets, Redis/S3, cloud backup policy | `docs/operations/environments.md` |
| Local scripts (`dev`, `migrate`, `deploy-api`, `deploy-web`, `backup-db`, `restore-db`, build/test/check) | `scripts/` (`scripts/README.md`) |
| Cloud compose (api, web, redis, minio) and its `.env.example` | `infra/cloud/` (never run yet) |
| API image | `src/api/Dockerfile` |
| Web image + nginx config | `src/web/Dockerfile`, `src/web/nginx.conf` |

Cloud use (when the provider is chosen), from the repository root:
`docker compose --env-file infra/cloud/.env -f infra/cloud/docker-compose.yml up -d --build`.
`infra/cloud/.env` holds secrets and is never committed (ask the Tech Lead to keep it in `.gitignore`).
