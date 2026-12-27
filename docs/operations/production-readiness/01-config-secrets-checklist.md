# 01 – Production configuration and secrets checklist

Names only. `:` in a setting name becomes `__` in an environment variable. **Secret** = goes in the provider's secret store
(never git, never `.env` in git, never a doc). **Config** = not secret, may sit in the compose/env file.
Names below were checked against the code on 2026-12-23 (`ProductionStartupGuard.cs`, `Program.cs`, `ForwardedHeadersSetup.cs`,
`FilesModule.cs`, `Storage.cs`, `Scanners.cs`, `AuthModels.cs`, `EmailAccountModels.cs`).

## 1. API (`Platform.Api`)

| Setting | Required | Source | Notes |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` = `Production` | yes | config | Turns the guard on and switches Scalar/OpenAPI off |
| `ConnectionStrings__Default` | **guard** | secret | Login `dsr_app`. Must contain `Maximum Pool Size` (positive) and should set `Timeout`/`Command Timeout`. SSL mode required to the managed DB |
| `Jwt__PrivateKey` | **guard** | secret | ES256 PKCS#8 base64, from `DbTool gen-jwt-key`. Rotating it signs everyone out |
| `Jwt__Issuer`, `Jwt__Audience` | no (defaults `https://api.platform.sa`, `platform-clients`) | config | Set to the real API host; the mobile app and web must agree |
| `Jwt__AccessTokenMinutes`, `Jwt__RefreshTokenDays`, `Jwt__MaxFailedAttempts`, `Jwt__LockoutMinutes` | no (15, 30, 5, 15) | config | Change only with a decision |
| `Uploads__SigningKey` | **guard**, 32+ chars | secret | Signs the 5-minute download links. A different key per environment. Empty is a random key per process: broken with 2+ instances |
| `Uploads__MaxBytes`, `Uploads__LinkMinutes` | no (50 MB, 5) | config | NFR-05 allows up to 100 MB; the Kestrel/proxy body limit must match |
| `Scanner__Provider` = `ClamAv` | **guard** | config | `DevStub`/empty refuse to start |
| `Scanner__ClamAvHost`, `Scanner__ClamAvPort` (3310), `Scanner__TimeoutSeconds` (30) | yes with ClamAv | config | Default host is `localhost`: set the ClamAV service name (see §7) |
| `Senders__Email__Provider`, `Senders__Sms__Provider`, `Senders__Push__Provider` | **guard** | config | Must name a real provider. Refused: empty, `Dev`, `DevStub`, `Fake`, `Logging`, `None`; Email must be `Smtp`, Push `Fcm` (their own settings are in §5 and checked by the guard, §6) |
| `Notifications__DispatcherHost` | no (`Api`) | config | `Api` (default) or `Worker`. Decide once; with `Worker` the guard also checks the Worker's Email and Push |
| `Auth__WebBaseUrl` | yes in practice | config | Default is `http://localhost:5180`; verification and reset links use it. Set to the public web URL |
| `Auth__CodePepper` | **yes** | secret | Required by `ProductionStartupGuard` since the M5 review; a different random value per environment |
| `Auth__RefreshCookieName` (`rt`) and the code/OTP limits | no | config | Defaults are the tested values |
| `ExternalAuth__GoogleClientIds__0…`, `ExternalAuth__AppleClientIds__0…` | when the buttons are on | config | Client ids are not secret. Empty lists = the sign-in buttons stay off. See `auth-providers-setup.md` |
| `ForwardedHeaders__KnownProxies__0` or `ForwardedHeaders__KnownNetworks__0` | **guard** | config | IP / CIDR of the load balancer or reverse proxy. No trust-all. Or `ForwardedHeaders__Enabled=false` on purpose (no proxy). `ForwardedHeaders__ForwardLimit` (1) = proxy hops |
| `AllowedHosts` | yes (SEC-09) | config | Real host names, `;`-separated (e.g. the API and web host). Default `*` is not acceptable in production |
| `Cors__AllowedOrigins__0…` | yes if web is on another origin | config | Empty = no CORS. With the nginx `/api` proxy on the same host it can stay empty |
| `RateLimiting__WritePerUserPerWindow` (60), `ChatPerUserPerWindow` (30), `UploadPerUserPerWindow` (20), `SearchPerUserPerWindow` (120), `WindowSeconds` (60) | no | config | Production uses the defaults. The auth limits keep their own limiter. Confirm with k6 on staging with the default numbers before go-live |
| `ApiDocs__Enabled` | no | config | Always off in Production whatever it says. Leave unset |
| `SignalR__Redis__ConnectionString` | with 2+ API instances | secret | Redis backplane for chat. **Not** `Redis__ConnectionString` (§7) |
| `Storage__Provider` (`Local` \| `S3`), `Storage__LocalRootPath`, `Storage__S3__*` | guard (`S3`) | config | `Local` is for one API instance; `S3` settings in §5. The local folder must be outside the app folder and web root and on a persistent, backed-up volume |
| `Serilog__MinimumLevel__Default` | no | config | `Information`; never `Debug` in production (may log more than wanted) |
| `Kestrel__Limits__MaxRequestBodySize` | recommended (SEC-07) | config | Open item. Not set in code: default 30 MB; upload endpoint has its own limit |

## 2. Worker (`Platform.Worker`)

| Setting | Required | Source | Notes |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` = `Production` | yes | config | Same guard |
| `ConnectionStrings__Default` | **guard** | secret | `dsr_app`, with `Maximum Pool Size` |
| `ConnectionStrings__Retention` | **guard** | secret | `dsr_retention` (the purge login), with `Maximum Pool Size` |
| `Senders__Email__Provider`, `Senders__Push__Provider` | guard only if `Notifications__DispatcherHost` = `Worker` | config | With `Worker`, it also needs the same sender secrets as the API |
| `Auth__WebBaseUrl` | if it hosts the dispatcher | config | Links in digests and reminders |

One Worker instance only (the purges are idempotent, but two add load and logs). No listening port.

## 3. Web (nginx image)

No secrets. The container serves the built files on port 8080, `/healthz`, proxies `/api/` and `/hubs` (WebSocket) to the API
service. Settings are build-time or in `nginx.conf`: the API upstream name, the security headers (`security-headers.conf`).
Checklist: the CSP `img-src`/`connect-src` lists the storage host if files come from a separate host (presigned URLs);
HSTS is sent only when `X-Forwarded-Proto` is `https`, so the proxy must set it; the Google/Apple hosts stay in `script-src`
only if the buttons are on. Mobile app: the production API base URL and the app id (`sa.masar.client`, confirmed 2026-12-23)
are build settings (`src/mobile/README.md`).

## 4. Database connection rules

- Strings carry `Maximum Pool Size`, `Timeout`, `Command Timeout`, SSL required. No password in any doc: the secret store holds them.
- **Pool rule:** (API instances × pool) + (Worker instances × (Default pool + Retention pool)) + migrator/DBA sessions + about 10 reserve **<** PostgreSQL `max_connections`.
  Example: 2 API × 30 + 1 Worker × (10 + 5) + 10 reserve = 85, so `max_connections` ≥ 100 on a small managed instance. Check the real
  `max_connections` of the chosen plan, and use a pooler (PgBouncer, transaction mode) only after testing: Npgsql prepared statements need care.
- The default pool when none is given is 100 per instance, which exhausted the slots (PERF-02): the guard prevents it.

## 5. Providers (the client chooses; all Saudi-region or PDPL-compliant)

| Need | Setting that selects it | Status |
|---|---|---|
| Email | `Senders__Email__Provider` = `Smtp` | **Implemented (p9 M1 t1, MailKit, any SMTP relay).** Settings `Senders__Email__Smtp__Host`, `__Port`, `__Security` (`StartTls` default, `SslOnConnect`; `None` refused), `__Username`, `__Password` (secret), `__FromAddress`, `__FromName`, `__TimeoutSeconds`. Still needs DNS SPF/DKIM/DMARC (`domain-ssl-email.md`, DevOps) |
| SMS (OTP) | `Senders__Sms__Provider` | Pending p9 M2 (Msegat chosen); the guard accepts any non-dev name until then |
| Push | `Senders__Push__Provider` = `Fcm` | **Implemented (p9 M1 t2, FCM HTTP v1).** Settings `Senders__Push__Fcm__CredentialsJson` (secret, wins) or `__CredentialsPath` (file outside the repo), `__ProjectId`, `__TimeoutSeconds`; `__ValidateOnly` must stay unset. The APNs key is uploaded in the Firebase console (iOS) |
| Malware scan | `Scanner__Provider` = `ClamAv` | Implemented (clamd over TCP); the service must run (§7) |
| File storage | `Storage__Provider` = `Local` \| `S3` | **S3 implemented (p9 M1 t3).** Settings `Storage__S3__Bucket` (required), `__ServiceUrl` (empty = AWS), `__Region`, `__AccessKey` + `__SecretKey` (secrets; both empty = instance role), `__ForcePathStyle`, `__KeyPrefix`, `__ServerSideEncryption`. Copy of existing files: `storage-copy` (p9 M1 t4, `docs/build/p9-m1-notes.md`) |
| Google/Apple sign-in | `ExternalAuth__*ClientIds` | Implemented; the client's Firebase/Apple projects exist and real sign-in passed on staging (2026-12-27). Production: web/Android/iOS Google ids + `sa.masar.client` for Apple; release SHA-1 (`07` §3) |

Auth settings added after M5 (`07-changes-since-m5.md` §1): `Jwt__RefreshReuseGraceSeconds` (30), `Auth__UnverifiedAccountDays` (7, Worker).

## 6. ProductionStartupGuard: what makes the process exit

The API and the Worker stop at start with one error that lists every problem (names only). It refuses:
`ConnectionStrings:Default` missing or without pool cap; API: `ForwardedHeaders` proxies/networks missing (unless `Enabled=false`),
`Jwt:PrivateKey` missing, `Uploads:SigningKey` under 32 characters, `Scanner:Provider` not `ClamAv`, Email/Sms/Push provider empty
or a development one (p9 M1 t5: Email must be `Smtp`, Push must be `Fcm`, SMS any real name until m2). With `Smtp`: `Senders:Email:Smtp:Host` and
`FromAddress` required, `Security` not `None`, `Password` required when `Username` is set. With `Fcm`: `CredentialsJson`, or a `CredentialsPath` that exists;
`ValidateOnly=true` refused. Storage: `Local` (default) allowed, `S3` needs `Storage:S3:Bucket`, `AccessKey` and `SecretKey` set together (or neither),
`ServiceUrl` an absolute URL when set; any other provider name refused. Worker: `ConnectionStrings:Retention` missing or without pool cap, and the same Email/Push
rules when the dispatcher runs in the Worker. **A start-up exit loop in the container logs = read the error: it is the checklist.** `FilesModule` also throws
if the scanner is `DevStub` in Production.
Before the first deploy run the API image once with the real settings and a throw-away database to see a clean start.

## 7. Gaps between the compose file and the code (fix before the build)

| # | Gap | Effect | Fix (owner) |
|---|---|---|---|
| G-1 | ~~compose sets `Redis__ConnectionString`~~ | — | **Fixed in the M5 TL review**: compose sets `SignalR__Redis__ConnectionString` |
| G-2 | ~~code has only `Storage__Provider=Local`~~ | — | **Code done (p9 M1 t3/t4/t5):** `Storage__Provider=S3` exists, the guard checks it and `storage-copy` moves existing files; open until the cloud/bucket is chosen and used. Until then (**interim fix (M5 TL review)**: compose mounts the persistent `uploads` volume at `/var/lib/dsr/uploads`, MinIO removed; run **one API instance** with the local volume). Check the volume is writable by the non-root API user on first deploy |
| G-3 | ~~no `clamav` service~~ | — | **Fixed (M5 TL review)**: `clamav/clamav:stable` service + `Scanner__*` set; pin a tag before use |
| G-4 | Worker environment has no `Notifications__DispatcherHost`, `Senders__*`, `Auth__WebBaseUrl` | fine while the dispatcher runs in the API; breaks if moved to the Worker | Decide the host (default `Api`); pass the same names if `Worker` |
| G-5 | compose `AllowedHosts` default `*`, `CORS_ORIGIN`/proxy values are empty by default | SEC-09 stays open; empty `KnownProxies__0` counts as not set, so the API will not start (correct) | Make `ALLOWED_HOSTS` and a proxy value `:?` required |
| G-6 | `minio/minio:latest` | unpinned | Pin a release (or remove with a managed bucket) |
| G-7 | `Uploads__SigningKey`, `Jwt__PrivateKey` shared by api and worker via the anchor | Worker does not need `Jwt` | Optional cleanup |

G-5 partly fixed: `ALLOWED_HOSTS` is now required (`:?`) in compose. G-6 gone (MinIO removed).

Open items for others: **OI-1** closed in the M5 TL review: `Auth:CodePepper` is now required by `ProductionStartupGuard` (`AUTH_CODE_PEPPER` in compose);
**OI-2** SEC-07 body limit; **OI-3** email (Smtp) and push (Fcm) implemented in p9 M1, SMS (Msegat) pending p9 M2, live checks with the client's accounts pending; **OI-4** S3 storage implemented (p9 M1), open until a bucket exists and the files are copied (G-2); **OI-5** SEC-06/SEC-14: the proxy and the log pipeline must
not log query strings of `/hubs` and `/files/*/content`.

## 8. Secrets inventory (for the secret store; values never in docs)

`API_DB_CONNECTION`, `RETENTION_DB_CONNECTION`, `JWT_PRIVATE_KEY`, `UPLOADS_SIGNING_KEY`, `Auth__CodePepper`, `REDIS_PASSWORD`/`REDIS_CONNECTION`,
`S3_ACCESS_KEY`/`S3_SECRET_KEY` (if S3 is built), `MINIO_ROOT_USER`/`MINIO_ROOT_PASSWORD` (if MinIO), the email/SMS/push provider keys (names later),
database role passwords (`dsr_owner`, `dsr_migrator`, `dsr_app`, `dsr_retention`), the backup bucket credentials.
Rules: one set per environment; rotation owner and date recorded outside the repo; only the ops role reads them; after a leak rotate the key
and, for `JWT_PRIVATE_KEY`, expect all users to sign in again.
