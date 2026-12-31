# VPS runbook 2: configuration and modes

Contents: [../vps-runbook.md](../vps-runbook.md). Names only; no values anywhere. The full commented list is `infra/vps/.env.example`.

## 1. `.env` groups and how to generate each value

| Group | Names | How |
|---|---|---|
| 1 Mode | `APP_MODE` (`prelaunch` or `production`, nothing else), `IMAGE_TAG` | You set `APP_MODE`. `IMAGE_TAG` is set by `deploy.sh`, leave it |
| 2 Domain and proxy | `DOMAIN`, `PUBLIC_BIND_IP`, `HTTP_PORT`, `HTTPS_PORT`, `PUBLIC_URL`, `ALLOWED_HOSTS`, `NET_SUBNET` | Prelaunch and domain-mode values are in section 3. `NET_SUBNET` default is fine unless it clashes |
| 3 Database | `POSTGRES_PASSWORD`, `POSTGRES_APP_DB`, `DSR_MIGRATOR_PASSWORD`, `DSR_APP_PASSWORD`, `DSR_RETENTION_PASSWORD`, `PG_SHARED_BUFFERS`, `PG_EFFECTIVE_CACHE_SIZE` | Passwords: `openssl rand -hex 24` (letters and digits only, they go into connection strings). Bootstrap fills empty ones |
| 4 App secrets | `JWT_PRIVATE_KEY`, `UPLOADS_SIGNING_KEY`, `AUTH_CODE_PEPPER`, `REDIS_PASSWORD` | JWT: `openssl ecparam -name prime256v1 -genkey -noout \| openssl pkcs8 -topk8 -nocrypt -outform DER \| base64 -w0`. Signing key and pepper: `openssl rand -hex 32`. Redis: `openssl rand -hex 24` |
| 5 Providers | `SENDERS_EMAIL_PROVIDER`, `SMTP_*`, `SENDERS_SMS_PROVIDER`, `SENDERS_PUSH_PROVIDER`, `SECRETS_DIR`, `FCM_CREDENTIALS_PATH`, `GOOGLE_CLIENT_ID_*`, `APPLE_CLIENT_ID` | From the client's providers; empty in prelaunch |
| 6 Host paths, image pins | `BACKUP_DIR`, `POSTGRES_IMAGE`, `REDIS_IMAGE`, `CLAMAV_IMAGE`, `CADDY_IMAGE` | Leave empty (pinned defaults). Change a pin only on purpose and note it in `history.log` |

Rules: keep a copy of the JWT key, the signing key, the pepper and the DB passwords in the client's password manager (losing the JWT key signs everyone out; losing the DB passwords is recoverable with `ALTER ROLE`, section 5). Changing the pepper invalidates pending codes. Never commit `.env`; bootstrap sets mode 600.

## 2. Prelaunch vs production

`APP_MODE` is mapped by `deploy.sh` to `ASPNETCORE_ENVIRONMENT=Prelaunch` or `Production`. The startup guard checks `IsProduction` only, so **prelaunch switches the guard off**. That is why prelaunch is allowed only without a public port.

| | prelaunch | production |
|---|---|---|
| Startup guard | off | on: API and Worker refuse to start if a requirement below is missing |
| Reachable from | SSH tunnel only (`DOMAIN` empty, `PUBLIC_BIND_IP=127.0.0.1`); `deploy.sh` refuses it otherwise | public, over HTTPS |
| Email / push | development senders (files in `dev-outbox`, **sign-in codes inside**) unless Smtp/Fcm are configured | Smtp and Fcm required |
| SMS | development sender | development sender until p9 M2 (Msegat) is built, even if the guard passes |
| Smtp `Security=None` | allowed | refused |
| Malware scanner | ClamAv | ClamAv (DevStub refused) |
| Scalar / OpenAPI, TestSupport | off | off (guard refuses TestSupport) |
| Uploads signing key, JWT key, pepper | required | required |
| Pool caps, trusted proxy network | set by compose | required by the guard |
| HTTPS / HSTS | none (http) | Caddy automatic TLS, HSTS |

Use prelaunch for: build/start tests (m1), restore tests (m3), the admin's first look. Never put real users or real personal data on a prelaunch server that has a public port; it has none by design.

## 3. Mode values

| Setting | prelaunch | production (domain mode) |
|---|---|---|
| `APP_MODE` | `prelaunch` | `production` |
| `DOMAIN` | empty | the client's domain (e.g. `app.<domain>`) |
| `PUBLIC_BIND_IP` | `127.0.0.1` | `0.0.0.0` |
| `HTTP_PORT` / `HTTPS_PORT` | `8080` / `8443` | `80` / `443` |
| `PUBLIC_URL` | `http://localhost:8080` | `https://<DOMAIN>` |
| `ALLOWED_HOSTS` | `localhost;127.0.0.1` | `<DOMAIN>` |

## 4. Go-to-production checklist

Do all of it before switching `APP_MODE`. Production changes need the approved release phase (m4).

1. **Email (B-2)**: client picks an SMTP provider. Set `SENDERS_EMAIL_PROVIDER=Smtp`, `SMTP_HOST`, `SMTP_PORT`, `SMTP_SECURITY` (`StartTls` or `SslOnConnect`), `SMTP_USERNAME`, `SMTP_PASSWORD`, `SMTP_FROM_ADDRESS`, `SMTP_FROM_NAME`. SPF, DKIM and DMARC DNS records for the sending domain (m2 documents them in `domain-ssl-email.md`). Test: one real sign-up code arrives.
2. **SMS (B-1)**: Msegat is built (p9 M2) and the startup guard requires it in production: `SENDERS_SMS_PROVIDER=Msegat` + the client's production Msegat user/key typed on the server (step C), code length ≥ 6, not the free-test sender `auth-mseg`. Sender/texts/length then come from the admin SMS settings page (p11).
2a. **Data Protection keys (m4 A1)**: kept in the volume `masar_dp-keys` (`DataProtection__KeysPath`, set by compose) and included in every backup (`dp-keys.tar`); the guard refuses production without the path. Never delete the volume: signed-in users and pending tokens would be invalidated.
3. **Push (B-12)**: the **production** FCM service-account key in `/opt/masar/secrets/` (not staging's), `SENDERS_PUSH_PROVIDER=Fcm`, `FCM_CREDENTIALS_PATH=/run/masar-secrets/<file>`. iOS push also needs the APNs key in Firebase (done) and a real iPhone check.
4. **Domain**: the client buys it, then adds an `A` record (and `AAAA` if the VPS has IPv6) for `<DOMAIN>` to the VPS IP. Wait until `dig +short <DOMAIN>` shows the IP **before** starting Caddy in domain mode, otherwise the certificate request fails and Let's Encrypt rate limits apply.
5. **Settings**: `DOMAIN`, `PUBLIC_URL`, `ALLOWED_HOSTS`, `PUBLIC_BIND_IP=0.0.0.0`, `HTTP_PORT=80`, `HTTPS_PORT=443`, `APP_MODE=production`.
6. **Firewall (m2)**: allow 22/tcp (SSH), 80/tcp, 443/tcp, 443/udp only. Nothing else, in particular not 5432 or 6379.
7. **Google/Apple ids**: `GOOGLE_CLIENT_ID_*`, `APPLE_CLIENT_ID` for the production app ids; the release SHA-1 is added in Firebase.
8. **Backups (m3)** working and one restore tested; **monitoring (m5)** alert recipient chosen.
9. **Clean data**: the go-live cleanup of `qa-*` and `uat-` accounts applies to staging data only; a fresh VPS database has none. Do not restore staging data into production.
10. Run `deploy.sh`. If the guard refuses, it names the missing setting (part 3, section 8). Fix and run again.

## 5. Changing a database password later

The init script runs only on the **first** start of an empty `pgdata` volume, so editing `.env` alone does nothing to the existing roles (and would make the apps fail to connect).

1. Generate a new value: `openssl rand -hex 24`.
2. Change the role: `cd /opt/masar/repo/infra/vps && docker compose exec postgres psql -U postgres -d postgres -c "ALTER ROLE dsr_app PASSWORD '<new value>';"` (roles: `dsr_app`, `dsr_migrator`, `dsr_retention`, `dsr_owner`). Type it directly; do not leave it in shell history (prefix the command with a space, or use `\password dsr_app` inside `psql`).
3. Put the same value into `/opt/masar/.env` (`DSR_APP_PASSWORD` etc.).
4. Restart the apps so they reconnect: `docker compose up -d --force-recreate api worker`. For `dsr_migrator` nothing needs a restart (used per deploy).
5. For `POSTGRES_PASSWORD` (superuser): same steps with `ALTER ROLE postgres`, then recreate `postgres` last. Update the m3 backup job's setting too.
6. Check: `bash infra/vps/status.sh` and `/api/health/ready`.

## 6. Preview gate (until launch)

A domain or public address is allowed only behind the gate until `PUBLIC_LAUNCH=yes` (`deploy.sh` refuses otherwise).
`ACCESS_GATE=basic` = login on every page and API call, `X-Robots-Tag: noindex, nofollow`, `/robots.txt` disallows all.
Open without login: `/robots.txt`, and the health paths (`/healthz`, `/health/*`, `/api/health/*`) from private
addresses only (the server's own healthcheck). Let's Encrypt still works (Caddy answers the challenge itself).

**Set or change the password (client, as khalid):**
1. `sudo bash /opt/masar/repo/infra/vps/gate-password.sh [--user NAME]`: type the password twice (min. 12 characters,
   nothing is shown). Only the bcrypt hash and a new random `GATE_TOKEN` go into `/opt/masar/.env`; old gate cookies stop
   working. Keep the password in the password manager and share it only with the testers.
2. Switch on: `ACCESS_GATE=basic` in `/opt/masar/.env`, then run the script again with `--apply` (re-asks the password,
   recreates only caddy), or the team runs `deploy.sh`.
3. Check: the site asks for the login; after it the web app works (the login sets the `masar_gate` cookie, which lets
   the app's `/api` and `/hubs` calls through, because those carry their own `Authorization: Bearer`).

**What testers need to know:** browsers ask once per session; the cookie lasts 7 days. The **mobile app cannot use the
gated domain** (it does not send the gate cookie/header), so mobile tests stay on staging until launch, or a later test
build sends `X-Masar-Gate: <GATE_TOKEN>` (app change, not built). Scripts may send that header too; treat the token like
a password.

**Switch off:** `ACCESS_GATE=off` is allowed only without `DOMAIN` and with `PUBLIC_BIND_IP=127.0.0.1` (tunnel), or at
the launch.

**At the launch (outside R1):** `PUBLIC_LAUNCH=yes`, `ACCESS_GATE=off`, empty `GATE_*`, `deploy.sh` (recreates caddy):
no login, no noindex, `/robots.txt` comes from the web app again. Not allowed together with `APP_MODE=prelaunch`.
