# VPS runbook 3: deploy, rollback and daily operations

Contents: [../vps-runbook.md](../vps-runbook.md). Run everything on the VPS, in `/opt/masar/repo`, as root (m2 moves this to the `deploy` user with sudo/docker group).

## 1. Deploy a new version

1. `cd /opt/masar/repo && git fetch --tags && git checkout <ref>` (a reviewed tag or commit; production deploys only from a ref the Tech Lead approved).
2. `bash infra/vps/deploy.sh`

What it does: validates `.env` (names of missing secrets are listed, values never) → builds `masar-api`, `-worker`, `-web`, `-migrate` with the tag → starts postgres → runs `/opt/masar/hooks/pre-migrate` if it exists (m3: a backup first) → runs migrations → `up -d` → waits for every service to be healthy → records the release → prunes old images.

Options: `--tag <tag>` (own tag), `--no-build` (use images already on the server), `--skip-migrate` (no migration and no pre-migrate hook; only when you know there is no schema change).

If the new release is not healthy, the script **puts the previous images back** automatically and exits with an error. The database is not touched by that step (section 3).

## 2. Tag scheme

- Default tag = git short sha (`a1b2c3d`). With uncommitted changes the tag is `<sha>-dirty-<UTC timestamp>`: not reproducible from git, so avoid it in production.
- Your own tag: letters, digits, `_`, `.`, `-`, up to 100 characters (`--tag r1-2027-01-10`).
- `releases/current` and `releases/previous` hold the two tags; `releases/history.log` lists every deploy, rollback and failure with a time.
- The newest `KEEP_RELEASES` tags (default 5, minimum 2) plus current and previous stay on the disk; older images are removed after a successful deploy.

## 3. Roll back

`bash infra/vps/rollback.sh` goes to the previous tag; `--to <tag>` goes to an older one still on the disk. Run it again to switch back.

**Images only. Migrations are forward-only and are not reversed.** Safe case: the new release added only tables or nullable columns and the old code ignores them. Unsafe case: a migration renamed, dropped or tightened something the old code needs. Then the old images will not become healthy; you must restore a database backup taken before the migration (the m3 pre-migrate dump; restore commands are added in m3, see part 4) and accept the loss of data written since. Rule for authors: every migration must be backward compatible with the previous release (expand first, contract in a later release) and must GRANT its rights to `dsr_app`.

If the tag was pruned, rebuild it: check out that commit and `deploy.sh --tag <tag>`.

## 4. Health and status

- `bash infra/vps/status.sh`: containers, health, current/previous tags, volume sizes, last log lines.
- Each service has a health check: api `GET /health/ready` (inside the container), web `/healthz`, caddy port 80, postgres `pg_isready`, redis `ping`, clamav `clamdcheck.sh`, worker process check.
- From outside (tunnel or domain): `/api/health/ready` should return 200. Expect `ready` to include the database.
- After a deploy also open the web app, sign in and open one project. The staging smoke script is Windows-PowerShell based; the production smoke is defined in m4.

## 5. Logs

- `docker compose logs --tail 200 api` (also `worker`, `web`, `caddy`, `postgres`, `redis`, `clamav`); add `-f` to follow, `--since 30m` to narrow.
- Rotation: json-file driver, 10 MB × 5 files per container (about 50 MB each), set in `compose.yml` and as the Docker default by bootstrap. Logs are lost when a container is **recreated**; copy what you need first (`docker compose logs --no-color api > /tmp/api.log`, then delete the copy).
- Logs must not contain secrets; if you see one, tell the Tech Lead. Central logs and alerts: m5.
- Prelaunch codes: the development email/SMS senders write files to the `dev-outbox` volume: `docker compose exec api ls /var/lib/masar/dev-outbox` (the exact path is shown in `status.sh` output and the api log at start). They contain sign-in codes; delete them after tests.

## 6. Restart, disk, pruning

- Restart one service: `docker compose restart api` (config unchanged) or `docker compose up -d --force-recreate api` (after a `.env` change). Postgres: avoid restarting during work; it needs a clean stop (`docker compose stop postgres`, the default 10 s grace is raised in compose).
- Order after a full reboot: Docker starts the stack itself (`restart: unless-stopped`); check `status.sh` after 3 minutes (ClamAV is slow).
- Disk: `df -h /`, `docker system df`, `du -sh /opt/masar/backups`. Watch `uploads` and `pgdata` (in `status.sh`). Alert threshold proposal: 80 % used (m5).
- Images: pruned automatically by deploy. Manual: `docker image prune -f` (dangling only) and `docker builder prune -f --filter until=168h`. **Never** run `docker system prune --volumes` or `docker volume prune`: it can delete `pgdata` and `uploads`.
- Never run `docker compose down -v`.

## 7. Common failures

| Symptom | Cause and fix |
|---|---|
| `deploy.sh` says `.env` invalid / lists secret names | Those settings are empty. Fill them (part 2) and run again |
| `deploy.sh` refuses prelaunch | `DOMAIN` is set or `PUBLIC_BIND_IP` is not `127.0.0.1`. Either empty the domain or use `APP_MODE=production` |
| api/worker exit at start in production, log says a requirement is missing | The startup guard. The message names the setting (email provider, SMS name, FCM credentials file, signing key, pepper, scanner, pool cap, trusted proxy). Fix `.env` or the secrets file (file readable by group 1654?) and `up -d --force-recreate api worker` |
| Guard passes but SMS never arrives | Expected until p9 M2: the SMS sender is the development one |
| api unhealthy for the first 2–5 minutes | It waits for clamav and postgres. ClamAV downloads/loads its signatures on first start (several minutes, 1–2 GB RAM). Wait; `docker compose logs clamav`. `wait_healthy` has a timeout; re-run `deploy.sh --no-build` if only the timeout hit |
| Upload fails with a scanner error | clamav not healthy or out of memory. `docker compose ps clamav`, check RAM with `free -m` |
| nginx / browser shows 502 | api is down or restarting. `docker compose ps`, `logs --tail 100 api`. During a deploy a short 502 is normal |
| 421/400 "host not allowed" from the API | `ALLOWED_HOSTS` does not contain the host name you use (tunnel must use `localhost`) |
| Caddy cannot get a certificate | DNS does not point to the VPS yet, or 80/443 are blocked by the firewall. `docker compose logs caddy`. Fix DNS/firewall; avoid repeated restarts (rate limits) |
| Migration failed | The running stack was not changed. Read the error; EF applies each migration in a transaction. If unsure, restore the pre-migrate backup (m3) |
| Postgres will not start after a password edit in `.env` | Passwords in `.env` do not rename existing roles. Put the old value back (part 2, section 5) |
| WebSocket (chat) disconnects | `/hubs` must pass nginx with upgrade headers (in `nginx.conf`); if a different proxy is added in front, enable WebSockets there |
