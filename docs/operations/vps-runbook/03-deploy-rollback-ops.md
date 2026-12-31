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

### 3a. Auto-rollback drill (failed deploy, m4 A4)

When `deploy.sh` sees that the new tag doesn't become healthy, it writes `deploy-failed` + `auto-rollback` in
`history.log` and an alert line, and starts the previous tag again (images only). The drill below needs no commit, no
change in `.env` or compose and no migration. It takes about 3–4 minutes and the API is down for about 3 of them, so
don't run it after launch without a maintenance window.

```bash
cd /opt/masar/repo; CUR=$(cat /opt/masar/releases/current)
D=$(mktemp -d); printf 'FROM masar-api:%s\nENTRYPOINT ["dotnet","/nonexistent-drill.dll"]\n' "$CUR" > $D/Dockerfile
sudo docker build -q -t masar-api:drillbroken $D; rm -rf $D
for s in worker web migrate; do sudo docker tag masar-$s:$CUR masar-$s:drillbroken; done
sudo env HEALTH_TIMEOUT=120 bash infra/vps/deploy.sh --tag drillbroken --no-build --skip-migrate   # expect exit 1
tail -2 /opt/masar/releases/history.log; sudo tail -1 /var/log/masar/alerts.log; bash infra/vps/status.sh
for s in api worker web migrate; do sudo docker image rm masar-$s:drillbroken; done
```

Expected result: `releases/current` is unchanged, 7/7 healthy on `$CUR`, and the migration history is unchanged.

Crash loops (T4-1, fixed 2026-12-31 in `lib/common.sh` `wait_healthy`): a service whose container restarts
`WAIT_MAX_RESTARTS` times (default 3) during the wait counts as failed at once, so the rollback starts after a few
seconds instead of after `HEALTH_TIMEOUT` (600 s, kept for ClamAV's slow first start). Expected in the drill:
"service(s) failed after ~5–20s: api(crash loop: 3 restarts, …)", rollback done in about 1 minute in total. The
`HEALTH_TIMEOUT=120` in the command above is now only a safety net. A service that hangs without restarting still
waits the full timeout. Restarts are counted from 0 for containers created by this deploy's `compose up`, which
itself takes about 30 s on the real stack (T4-1b, fixed 2026-12-31). Measured on the VPS: "failed after 1s: api(crash
loop: 9 restarts …)", 65 s in total.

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
- Disk: `df -h /`, `docker system df`, `du -sh /opt/masar/backups`. Watch `uploads` and `pgdata` (in `status.sh`). Thresholds and automatic checks: section 6a.

### 6a. Free-space checks and uploads growth (m4, R3M3-7)

Nothing starts on a nearly full disk. Every refusal writes a crit line to the journal (`journalctl -t masar-alert`)
and to `/var/log/masar/alerts.log`.

| Where | Check | Setting (default) |
|---|---|---|
| `deploy.sh` step 0 | ≥ N GB free on `/var/lib/docker` before an image build, ≥ 1 GB in the backups folder before the pre-migrate dump; a failed deploy (not healthy → rollback) also alerts | `DEPLOY_MIN_FREE_GB` in `/opt/masar/.env` (5) |
| `masar-backup` pre-flight | free space in `/opt/masar/backups` ≥ 2 × (database size + uploads + DP keys) + margin, else no backup and an alert; every `fail()` now also writes `alerts.log` | `BACKUP_MIN_FREE_GB` in `/etc/masar/backup.conf` (1) |
| `masar-healthcheck` (5 min) | WARN < 10 GB free or ≥ 80 % used, CRIT < 5 GB or ≥ 90 %; alert only on a state change, then a reminder every 6 h | `MIN_FREE_GB`, `MIN_FREE_GB_CRIT`, `DISK_WARN/CRIT` in `/etc/masar/healthcheck.conf` |
| `masar-healthcheck` summary | `uploads <MB> | backups <MB>` on every journal line (`journalctl -t masar-health`) = growth trend; WARN above the uploads limit | `UPLOADS_WARN_GB` (40) |

**Uploads growth (estimate, assumption until real data exists):** design files/photos ≈ 50–150 MB per project
(limits in the upload API). At 50 new projects a month that is ≈ 2.5–7.5 GB/month, so the 125 GB disk (≈ 110 GB free
on 2026-12-31, uploads 4 KB) lasts more than a year, but every backup copies the whole uploads volume: local backups
(14 days, min 3) can grow to 3–14 × uploads. **Action thresholds:** uploads > 40 GB (WARN) or free < 10 GB → plan one of:
bigger netcup disk/plan, an attached storage volume for `masar_uploads`, or the S3 adapter (p9 M1, already built) with
a Saudi object storage; and shorten `LOCAL_KEEP_DAYS` meanwhile. Check the trend monthly:
`journalctl -t masar-health --since -30d | grep -o 'uploads [0-9]* MB' | sed -n '1p;$p'`.

Forced test (after install, safe, no data change): `sudo BACKUP_MIN_FREE_GB=100000 masar-backup --db-only --local-only --reason t3-test`
must refuse with "not enough free disk space" and add an alert line; `DEPLOY_MIN_FREE_GB=100000` (temporarily in `.env`)
makes `deploy.sh` stop at step 0 before any change.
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
