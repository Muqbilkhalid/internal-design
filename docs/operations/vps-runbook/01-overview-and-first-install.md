# VPS runbook 1: overview and first install

Contents: [../vps-runbook.md](../vps-runbook.md). Not yet verified on a real server (see part 4).

## 1. Architecture

```mermaid
flowchart LR
  U[Browser / Flutter app] -->|80/443 or 127.0.0.1:8080| C[caddy<br/>TLS, HSTS]
  C --> W[web / nginx :8080<br/>SPA, /api, /hubs WebSocket]
  W --> A[api :8080]
  A --> P[(postgres 17)]
  A --> R[(redis)]
  A --> V[clamav]
  K[worker<br/>jobs, purge, outbox] --> P
  K --> R
  A -. volume .- UP[(uploads)]
  K -. volume .- UP
  A -. volume .- OB[(dev-outbox)]
  P -. volume .- PG[(pgdata)]
  P -. bind .- BK[/opt/masar/backups/]
  R -. volume .- RD[(redis-data)]
  V -. volume .- CD[(clamav-db)]
  C -. volumes .- CT[(caddy-data, caddy-config)]
  A -. read-only bind .- SE[/opt/masar/secrets/]
```

- Only **caddy** publishes a port. Everything else sits on the internal compose network (fixed subnet `NET_SUBNET`, which the API trusts for `X-Forwarded-For`).
- One API instance only: uploads live on the local volume `uploads` (no S3 for launch).
- `migrate` is a one-shot tool container (profile `tools`): migrations, `verify`, `bootstrap-admin`.
- Images are built on the server from the repo (`masar-api`, `masar-worker`, `masar-web`, `masar-migrate`, tag = git short sha).
- Volumes: `pgdata` (database), `uploads` (files, must be backed up with the database), `redis-data`, `clamav-db` (signatures), `caddy-data` (certificates, keep), `caddy-config`, `dev-outbox` (prelaunch only: contains sign-in codes).

## 2. Server layout

```
/opt/masar/
  .env            mode 600, root only; the only place with secrets (override the path with MASAR_ENV)
  repo/           git checkout of this repo (infra/vps/ holds compose.yml and the scripts)
  secrets/        FCM key file (root:1654, dir 750, file 640); mounted read-only into the api
  backups/        dumps written by the m3 job (owner 999:999, mode 700)
  releases/       current, previous, history.log (written by deploy.sh / rollback.sh)
  hooks/          pre-migrate (installed by m3: a backup before each migration)
```

## 3. First install

You need: the VPS with root SSH (key login), Debian 13, the repo URL and a deploy ref (branch or tag), and, for production later, the provider details (part 2, section 4).

1. **Connect** as root: `ssh root@<vps-ip>`. Update first: `apt-get update && apt-get -y upgrade`, reboot if the kernel changed.
2. **Get the repo** as the `deploy` user, which holds the read-only GitHub deploy key `~/.ssh/github_deploy_ed25519` (`~/.ssh/config` points github.com at it; GitHub's host key is pinned in `known_hosts`). Never paste a token into a command that is logged:
   `sudo install -d -o deploy -g deploy /opt/masar/repo && git clone git@github.com:Muqbilkhalid/internal-design.git /opt/masar/repo && cd /opt/masar/repo && git checkout <ref>`
   Updates later: `git -C /opt/masar/repo pull --ff-only` as `deploy`. Don't use `bootstrap.sh --repo` on this server, because root has no deploy key. `deploy.sh` runs as root and trusts this one checkout (`safe.directory`).
3. **Bootstrap** (as root; re-runnable): `bash infra/vps/bootstrap.sh`. It installs Docker and the compose plugin, sets container log limits, creates the layout above and writes `/opt/masar/.env` with random secrets **only where a value is empty**. It leaves `APP_MODE` and `DOMAIN` empty on purpose.
4. **Fill `.env`**: `nano /opt/masar/.env` (part 2 explains each group). For the first install set:
   - `APP_MODE=prelaunch`, `DOMAIN` empty, `PUBLIC_BIND_IP=127.0.0.1`, `HTTP_PORT=8080`, `HTTPS_PORT=8443`
   - `PUBLIC_URL=http://localhost:8080`, `ALLOWED_HOSTS=localhost;127.0.0.1`
   - providers left empty (development senders). Google/Apple client ids if you want to test those sign-ins.
   Check the file is private: `ls -l /opt/masar/.env` shows `-rw-------`. Never print it with `cat` in a shared screen.
5. **FCM key** (only when push is configured; skip in a pure prelaunch test): copy the service-account JSON of the **production** Firebase key to the server over `scp` into `/opt/masar/secrets/`, then
   `chown root:1654 /opt/masar/secrets/<file> && chmod 640 /opt/masar/secrets/<file>`. Set `SENDERS_PUSH_PROVIDER=Fcm` and `FCM_CREDENTIALS_PATH=/run/masar-secrets/<file>` in `.env`. Delete the local copy when finished.
6. **First deploy**: `bash infra/vps/deploy.sh`. It validates `.env`, builds the images (the first build takes several minutes), starts postgres (creates roles and the database on the empty volume), runs migrations, starts the stack and waits until every service is healthy. A first deploy has no previous release to fall back to.
7. **Verify**: `bash infra/vps/status.sh` (all services `healthy`), then open the tunnel (section 4) and check `http://localhost:8080/` and `http://localhost:8080/api/health/ready`.
8. **First admin**: run once, with the password in an environment variable you type yourself (it never goes in a file or in history):
   `cd /opt/masar/repo/infra/vps && read -rs P && docker compose --profile tools run --rm -T -e DSR_BOOTSTRAP_ADMIN_PASSWORD="$P" migrate bootstrap-admin --email <admin-email>; unset P`
   (Command shape from the setup notes in `infra/vps/README.md`; t5 confirms it. Admin sign-in needs an email code: in prelaunch it is in the dev outbox volume, see part 3, section 7.)
9. **Database grants**: set automatically by the `ProductionGrants` EF migration during the first deploy; `deploy.sh` then runs
   `infra/db/check-grants.sql` and stops if anything is wrong (repair for drift: `infra/db/fix-grants-p8m2.sql` as postgres).

## 4. Access over an SSH tunnel (prelaunch)

In prelaunch nothing listens on the public interface. From your own computer:

```
ssh -L 8080:127.0.0.1:8080 deploy@<vps-ip>
```

Leave it open and browse `http://localhost:8080`. (Until m2 creates the `deploy` user, use `root@<vps-ip>`.) The host name must stay `localhost` because the API only accepts `ALLOWED_HOSTS`. The mobile app cannot use a tunnel; it needs the domain (production mode).

Stop the tunnel with `exit` when done.
