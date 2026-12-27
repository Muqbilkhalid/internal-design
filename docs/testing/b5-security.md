# B5 security: ASVS L2 self-assessment and dependency scan

Phase p8 (B5), milestone M3, task t1. Date: 2026-12-23. Author: Backend Developer.

## 1. Scope and method

- Standard: OWASP ASVS 4.0.3, level 2, selected chapters. The client chose **no third-party pen-test**, so this is a self-assessment.
- Method: code and configuration review of `src/api` (Program.cs, Identity module, Files module, rate limiting, ProductionStartupGuard, appsettings), plus `infra/db/fix-grants-p8m2.sql`. Dependency tools run on 2026-12-23. No live attack was run here; live authorization and upload checks on staging are §4 (QA, t2).
- Not covered: web (React) and mobile code review, cloud/infra (not chosen yet), privacy-policy text. Status: pass = met in code; partial = met with a gap; fail = not met; n.a. = does not apply.
- Paths are relative to `src/api/src`.

## 2. ASVS table

### Authentication (V2)

| ASVS | Requirement (short) | Status | Evidence | Finding |
|---|---|---|---|---|
| 2.1.1 | Password at least 12 chars (L2: min 8 allowed by 2.1.1 as 12 in 4.0.3) | partial | `Platform.Modules.Identity/Application/PasswordRules.cs:6` (min 8) | SEC-05 |
| 2.1.7 | Check against breached/common passwords | fail | no list in `PasswordRules.cs` | SEC-05 |
| 2.2.1 | Anti-automation on sign-in | pass | `AuthService.cs:168-181` (lockout after N tries, `LockoutMinutes` 15); `RateLimiting/AuthRateLimiting.cs:35-41` (per IP and per identifier) | |
| 2.2.x | Same answer for existing/unknown accounts | pass | `AuthService.cs:35` dummy hash for unknown users; same 409 on sign-up (P3M6-15) | |
| 2.4.1 | Passwords stored with an approved hash | pass | ASP.NET Identity `IPasswordHasher` (PBKDF2), `AuthService.cs:16` | |
| 2.5.x | Recovery/reset tokens single use, expire | pass | reset flow `AuthService.Account.cs`; sessions revoked on change `AuthService.External.cs:125` | |
| 2.7 | OTP (SMS/email) expiry, single use, limited tries | pass | OTP service + rate limit on `mobile` / `mfaToken` identifiers `AuthRateLimiting.cs:74` | |
| 2.8 / 2.9 | Admin second factor | pass | policy `Admin` needs `amr=mfa` `Program.cs:240` | |
| 2.10.x | No default credentials; secrets not in code | pass | `ProductionStartupGuard.cs:55` forces secrets and real providers in production | |

### Sessions and tokens (V3)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 3.2.1 / 3.3.x | New token on sign-in; sign-out ends the session; idle/absolute timeout | pass | access 15 min, refresh 30 days `AuthModels.cs:53-55`; logout revokes the family `AuthService.cs:297-310` | |
| 3.5.1 | Refresh tokens revocable; rotation | pass | rotation + reuse detection revoking the family `AuthService.cs:236-290`; stored hashed `JwtTokenService.HashRefreshToken` | |
| 3.5.x | Tokens signed with strong algorithm, algorithm pinned | pass | ES256 only `Program.cs:199`; issuer + audience validated; skew 30 s | |
| 3.4.x | Cookie flags | pass | HttpOnly, Secure, SameSite=Strict, path `/api/v1/auth` `AuthController.cs:239-241` | |
| 3.7.1 | Deactivated/deleted users lose access at once | pass | `ActiveUserGuard` in `OnTokenValidated` (30 s cache) `Program.cs:218-227`; refresh tokens revoked on deactivate/delete | |
| 3.5.x | Token in URL | partial | `?access_token=` accepted only on `/hubs/realtime` `Program.cs:208-214` (WebSocket limitation); can appear in proxy logs | SEC-06 |

### Access control (V4)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 4.1.1 / 4.1.3 | Enforced server side, deny by default | pass | fallback policy requires an authenticated user `Program.cs:230-231`; role policies `:232-240`; anonymous only on health, docs (off in prod), file signed links, auth | |
| 4.1.5 | Access control fails securely | pass | missing/other-owner resources answer 404 (BR-27 history hiding, `FilesController` 404) | |
| 4.2.1 | IDOR: objects checked against the caller | pass (code); live check in §4 | services check `User.ToCurrentUser()` per call, e.g. `FileService.cs:211` | |
| 4.3.1 | Admin functions need MFA | pass | `Policies.Admin` `Program.cs:240` | |
| 4.1.2 | Users cannot change own role | pass | role grants only through admin services (`AdminUserService`), audited | |

### Input validation and output (V5)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 5.1.3 | Validation of every field server side | pass | validation_failed 400 ProblemDetails in the services; `PATCH /me` language AR/EN only | |
| 5.3.4 / 5.3.5 | Parameterized queries | pass | EF Core; the few raw statements use `ExecuteSqlInterpolatedAsync` (parameterized) `AuthService.Account.cs:195-202` | |
| 5.3.x | Output encoding / no HTML from the API | pass | JSON only; React escapes; CSP added | SEC-01 |
| 5.5.x | Deserialization | pass | System.Text.Json only | |
| 5.1.x | Request size limits | partial | uploads limited by `[RequestSizeLimit]` `FilesController.cs:26`; auth body peek 4096 bytes; no global Kestrel `MaxRequestBodySize` set (default 30 MB) | SEC-07 |

### Uploads (V12)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 12.1.1 | File size limit | pass | `FilesController.cs:26-27`, `file_too_large` 422 | |
| 12.2.1 | Type check by content, not only extension | pass | allow-list + magic-byte check `UploadRules.SignatureMatches` `FileService.cs:99`; stored content type canonical `FileService.cs:124` | |
| 12.3.1 | Names do not reach the file system | pass | random storage key; `Resolve` blocks paths outside the root `Storage.cs:90-97` | |
| 12.4.1 | Stored outside the web root | pass | local disk root / S3 later, served only through the API | |
| 12.5.1 | Downloads cannot run in the browser | pass | always attachment, `nosniff`, `no-store` `FilesController.cs:94-96` | |
| 12.6.1 | Antivirus scan | pass | ClamAV (cloud) / DevStub locally; production refuses to start with the stub (p5 M1) | |
| 12.x | Signed links | pass | HMAC-SHA256, 5 min, `FixedTimeEquals` `Storage.cs:110-127`; key at least 32 chars in production `FilesModule.cs:35` | |
| 12.x | Path-prefix check strictness | partial | `StartsWith(_root)` without trailing separator `Storage.cs:94`; keys are generated by the server, so not exploitable today | SEC-08 |

### Rate limits / anti-automation

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 2.2.1, 11.1.4 | Limits on sign-in, OTP, reset | pass | 60/min per IP, 10/min per identifier, 429 + Retry-After `AuthRateLimiting.cs:15-18,42-54` | |
| 11.1.4 | Limits on the rest of the API | partial | limiter applies to `POST /api/v1/auth/*` only; other endpoints (uploads, chat messages, search) have none | SEC-03 |
| 14.x | Client IP behind a proxy | partial | `RemoteIpAddress` is used; there is no `UseForwardedHeaders`. Behind a cloud load balancer every request would share one IP, so the per-IP limit would hit all users | SEC-04 |

### Secrets and configuration (V6, V14.1-14.3)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 6.4.1 | Secrets outside code | pass | user-secrets / environment; `ProductionStartupGuard.cs:22,55-57`; no secrets found in `appsettings*.json` | |
| 14.1.x | Production hardening | pass | guard refuses fake senders, DevStub scanner, missing keys; docs/OpenAPI off in production `Program.cs:255-265` | |
| 14.3.x | No debug detail in errors | pass | exception detail only in Development `Program.cs:181-184` | |
| 14.2.x | Host header filter | partial | `AllowedHosts: "*"` `appsettings.json:12`; set the real hosts in the cloud settings | SEC-09 |
| 6.2.x | Database least privilege | partial | M2 grants hardening; account deletion needed DELETE on two tables that M2 had revoked (broke `DELETE /me` with 500) | SEC-02 (fixed) |

### Logging (V7)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 7.1.x | No passwords/tokens in logs | pass | Serilog request logging logs method, path, status only; rate limit logs path + IP | |
| 7.2.1 | Security events logged | pass | rate-limit hits, infected uploads (`FileService.cs:142`), lockouts, audit trail of status changes and role grants (`audit` module) | |
| 7.4.1 | Errors do not leak details | pass | see 14.3 | |
| 7.3.x | Log integrity | n.a. | cloud log store not chosen yet | |

### Security headers and CORS (V14.4, V14.5)

| ASVS | Requirement | Status | Evidence | Finding |
|---|---|---|---|---|
| 14.4.3 / 14.4.4 | CSP, nosniff on all responses | fail → fixed | before: nosniff on file downloads only; now a middleware on every answer `Program.cs` (after `UseExceptionHandler`) | SEC-01 |
| 14.4.5 | HSTS | fail → fixed | `UseHsts()` outside Development | SEC-01 |
| 14.4.x | Frame, referrer policy | fail → fixed | `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, CSP `frame-ancestors 'none'` | SEC-01 |
| 8.2.x | Tokens not cached | fail → fixed | `Cache-Control: no-store` on `/api/v1/auth/*` | SEC-01 |
| 14.5.3 | CORS allow-list, no wildcard with credentials | pass | origins only from `Cors:AllowedOrigins`, none configured means none allowed `Program.cs:158-165` | |
| 14.5.x | Web app headers (static host) | n.a. here | the web host (Vite build, proxy) must send CSP/HSTS too; check at go-live with the cloud choice | SEC-10 |

## 3. Dependency scan

- **NuGet** (`dotnet list package --vulnerable --include-transitive`, `src/api`, 18 projects): **0 vulnerable packages** (critical 0, high 0, moderate 0, low 0), source nuget.org.
- **npm** (`npm audit`, `npm audit --omit=dev`, `src/web`): run by the Tech Lead on 2026-12-23: **0 vulnerabilities** in both (`npm audit` and `npm audit --omit=dev`, 222 packages). SEC-11 closed.
- **pub**: **no `pubspec.lock` exists** (never resolved: no Flutter SDK on the server; `pubspec.yaml` says the client commits it after the first `flutter pub get`). So no tool scan is possible. Direct dependencies from `pubspec.yaml` (caret ranges): intl 0.20, flutter_riverpod 2.6, go_router 14.8, dio 5.8, flutter_secure_storage 9.2, shared_preferences 2.5, google_sign_in 6.3, sign_in_with_apple 6.1, crypto 3.0, flutter_svg 2.0, file_picker 8.3, url_launcher 6.3, signalr_netcore 1.4, firebase_core 3.13, firebase_messaging 15.2. I know of no open advisory for these ranges, but this is from memory, not a scan. SEC-12: after the lock file exists run `dart pub outdated` and check advisories on pub.dev.

## 4. Authorization & upload checks (staging)

Phase p8 (B5), M3, task t2. Date: 2026-12-23. Author: QA Tester. Target: **staging API `http://localhost:5300` only** (redeployed with SEC-01 headers). Script: `scripts/security-checks.mjs` (Node 22, built-in `fetch`/`http`, no browser, no passwords in the file; re-run with `node scripts/security-checks.mjs`; it creates fresh `qa-p8m3-<run>-*` accounts and projects each run, sets a random staging admin password in memory through DbTool like `smoke.ps1`, and prints PASS/FAIL per id). Final run `mxztnlv6`: **119 pass, 1 fail, 1 not run (121 checks)**. Earlier runs the same day (3) found only test-script mistakes (scan status case, TRACE/oversize through `fetch`), fixed in the script; no app code was changed.

Test data: client A (project + design service, assigned to freelancer F1, who accepted; A has a file, a reference, a chat message, a delivery link), client B (own project), freelancers F1 (assigned) and F2 (not assigned; later the service is reassigned to F2), the staging admin. Accounts: `qa-p8m3-*` (go-live cleanup). "404" for another user's object is the design (no leak that it exists); 403 or 404 both pass.

### 4.1 IDOR: client B against client A's data (AZ-01 to AZ-34)

| Check | Request (as B unless noted) | Expected | Actual | Result |
|---|---|---|---|---|
| AZ-01 to AZ-05 | GET, PUT, DELETE project A; POST `/submit`; POST `/services` on project A | 403/404, nothing changed | 404 `not_found` each | pass |
| AZ-06 to AZ-09 | GET service A, its history, project A history, deliveries | 403/404 | 404 each | pass |
| AZ-10 to AZ-13 | POST accept-delivery, request-revision, rating, cancel on service A | 403/404 | 404 each | pass |
| AZ-14 to AZ-16 | GET and POST chat messages of project A; POST `/messages/read` | 403/404 | 404 each | pass |
| AZ-17 to AZ-19, AZ-21, AZ-22 | POST reference on project A; GET info-requests; POST reply; PUT and DELETE service A | 403/404 | 404 each | pass |
| AZ-20 | POST `/client/handovers/approve` with A's service id | no approval, no data | 200 with `approved:false`, `errorCode:not_found` for the id (per-service result) | pass |
| AZ-23 | A: GET own project after all of the above | 200, title unchanged | 200, unchanged | pass |
| AZ-24 to AZ-26 | GET file A: metadata, `/url`, `/content` | 403/404 | 404 each | pass |
| AZ-27 to AZ-31 | B's lists: `/projects`, `/services`, `/notifications`, `/chats/unread`, `/dashboard/client` | none of A's ids | 200, no id of A | pass |
| AZ-32, AZ-33 | B attaches A's file id as a reference of B's project / to a message in B's project | 4xx | 400 each | pass |
| AZ-34 | A (control): GET own service | 200 | 200 | pass |

### 4.2 Freelancers and roles (AZ-40 to AZ-64)

| Check | Request | Expected | Actual | Result |
|---|---|---|---|---|
| AZ-40 to AZ-53 | F2 (not assigned): GET service, history, deliveries, project, project history, chat; POST chat message; POST accept, decline, deliverable, deliver, ask; GET file metadata and content | 403/404, no data | 404 each | pass |
| AZ-54 to AZ-56 | F2: `/freelancer/offers`, `/services`, `/dashboard/freelancer` | no service or project of A | 200, none of A's ids | pass |
| AZ-57 | F1 (assigned, control): GET service | 200 | 200 | pass |
| AZ-58 | F1: POST `/projects` (client only) | 403 | 403 | pass |
| AZ-59, AZ-60 | A (client): POST accept offer; POST deliverable (freelancer-only actions) | 403 | 403 each | pass |
| AZ-61 | Admin reassigns the service from F1 to F2; F1 POST chat message | 403 | reassign 200; send 403 | pass |
| AZ-62 | F1 (reassigned away): GET chat | 200, read-only (decision p7 M1) | 200 | pass |
| AZ-63, AZ-64 | F1 (reassigned away): POST deliverable, POST deliver | 403/404/409 | 404 each | pass |

### 4.3 Admin endpoints and unauthenticated calls (AZ-71 to AZ-89)

| Check | Request | Expected | Actual | Result |
|---|---|---|---|---|
| AZ-71 | client: 12 admin GET endpoints (clients, freelancers, admins, queue, audit-log, dashboard, search, ratings, catalog, candidates, service rating, lookups) | all 403 | 12 x 403 | pass |
| AZ-72 | client: 8 admin POSTs (create freelancer/admin/catalog, assign, hold, grant revisions, hide message, deactivate client) | 403 (404 for hidden objects) | 8 x 403/404 | pass |
| AZ-73, AZ-74 | the same 12 GETs and 8 POSTs as a freelancer | same | 12 x 403, 8 x 403/404 | pass |
| AZ-75 | admin (control): GET `/admin/clients` | 200 | 200 | pass |
| AZ-80 | no token: 20 protected endpoints (me, projects, services, deliveries, chat, files incl. `/content`, `/files` POST, admin, notifications, dashboard, offers, export, DELETE `/me`, assign) | all 401 | 20 x 401 | pass |
| AZ-81 | no token: catalog, lookups, health | 200 | 3 x 200 | pass |
| AZ-82 | no token: POST `/hubs/realtime/negotiate` | 401 | 401 | pass |
| AZ-83 to AZ-88 | JWT: tampered signature; payload edited to role Admin with the old signature; `alg=none`; expired `exp` (forged signature); HS256 with a guessed key; random string. Each on `/me` and `/admin/clients` | 401 both | 401 / 401 each | pass |
| AZ-89 | refresh token reused after logout | 401 | logout 204; refresh 401 | pass |

Not run: a real 15-minute access-token expiry (needs a wait; AZ-86 covers an expired `exp` only with a forged signature, so the "valid signature but expired" case is covered by the JWT library's default validation, not proven here). Listed in `manual-checklist.md` terms: low priority.

### 4.4 Uploads (UP-01 to UP-24)

| Check | Request | Expected | Actual | Result |
|---|---|---|---|---|
| UP-01, UP-02 | valid PDF and PNG, purpose `project_reference` (control) | 201, scan clean | 201, clean | pass |
| UP-03, UP-10 | `.exe` (MZ header) honest name; `.bat` script | 422 | 422 `file_type_not_allowed` | pass |
| UP-04, UP-05 | **extension spoof**: exe bytes named `.pdf` (type `application/pdf`) and `.png` (type `image/png`) | 422 | 422 each (magic-byte check) | pass |
| UP-06 to UP-09 | HTML inside `.pdf`; honest `.html`; SVG with script; PDF bytes named `x.pdf.exe` | 422 | 422 each | pass |
| UP-11 to UP-13 | empty file; unknown purpose; missing purpose | 4xx | 400 `validation_failed` each | pass |
| UP-15 | file name `../../../windows/evil.pdf` | safe name or 4xx | 201, stored name `evil.pdf` (path removed) | pass |
| UP-16 | upload without token | 401 | 401 | pass |
| UP-17 | real 101 MB PDF (valid header, zeros) | rejected, 413/422 | 400 (rejected, nothing stored; status is 400, not 413) | pass |
| UP-18 | declared `Content-Length` 2 GB with a tiny body | rejected at once | 400 within seconds, no wait for the body | pass |
| UP-19, UP-20 | chat message with 11 attachments / with 10 (control) | 4xx / 201 | 400 `validation_failed` / 201 | pass |
| UP-21 to UP-23 | reuse an attachment already sent; attachment uploaded with another purpose; unknown file id | 4xx | 400 each | pass |
| UP-24 | a client uploads with purpose `deliverable` | informational | 201 (purpose is not role-checked at upload; the file cannot be used: AZ-60 blocks the client from adding deliverables) | info |

Not tested: a real malware sample (the staging scanner is the DevStub; ClamAV comes in the cloud, M5).

### 4.5 Signed links (UP-30 to UP-40)

| Check | Request | Expected | Actual | Result |
|---|---|---|---|---|
| UP-30 | valid link, no token (control) | 200, attachment, nosniff, no-store | 200, `attachment` | pass |
| UP-31 | tampered signature | no bytes | 404 | pass |
| UP-32 | `expires` pushed +1 day, old signature | no bytes | 404 | pass |
| UP-33 | `expires` in the past | no bytes | 404 | pass |
| UP-34 | B's file id with A's signature | no bytes | 404 | pass |
| UP-35, UP-36 | empty signature; signature without `expires` | no bytes | 401 each | pass |
| UP-37 | link used again, and by signed-in B | informational | 200 / 200: the link is a **bearer capability valid for 5 minutes**, usable by anyone who holds it (by design, SRS "image widgets that cannot send a token"). Risk: a link pasted into a chat or logs works for 5 min | info |
| UP-38 | B asks for a link to A's file | 403/404, no link | 404 | pass |
| UP-39 | file metadata fields | no storage path or key | `id,name,contentType,sizeBytes,purpose,scanStatus,createdAt` | pass |
| UP-40 | link after 5 minutes (real wait) | 404/401 | **not run** (script flag `QA_WAIT_EXPIRY=1` waits 5 min; UP-33 proves a past `expires` is refused) | not run |

### 4.6 Headers and CORS (HD-01 to HD-13)

| Check | Request | Expected | Actual | Result |
|---|---|---|---|---|
| HD-01 to HD-04 | API GET (public catalog): nosniff, X-Frame-Options, Referrer-Policy, CSP | `nosniff`, `DENY`, `no-referrer`, `frame-ancestors 'none'` | all present (CSP `default-src 'none'; frame-ancestors 'none'`): SEC-01 fix confirmed on staging | pass |
| HD-05 | HSTS | informational | absent on `http://localhost` (ASP.NET sends HSTS only on HTTPS and not for localhost). Cannot be proven on staging; check on the production HTTPS host at go-live (M5) | info |
| HD-06 | `/auth/*` response Cache-Control | `no-store` | `no-store` | pass |
| HD-07 | 404 error body | problem+json, no stack trace | no `Exception`/`at Platform.` text, nosniff present | pass |
| HD-08 | `Server`, `X-Powered-By` | no version | `Server: Kestrel`, no `X-Powered-By` | pass |
| HD-09, HD-11 | CORS preflight from `https://evil.example` and `Origin: null` | no `Access-Control-Allow-Origin` | 204, header absent | pass |
| HD-10 | simple GET with `Origin: https://evil.example` | no ACAO / credentials header | none | pass |
| HD-12 | TRACE (anonymous) | not 2xx | 401 | pass |
| HD-13 | `Cache-Control` on an authenticated `GET /me` (personal data) | `no-store` or `private` (ASVS 8.2.1) | **header missing** | **FAIL** (SEC-13, low) |

Web host headers (`:5301`) are not part of this task (SEC-10 stays open for the Frontend/DevOps check).

### 4.7 Result

119 pass, 1 fail (HD-13, low), 1 not run (UP-40), 3 informational notes (UP-24, UP-37, HD-05). **No IDOR, role, unauthenticated, token, upload or signed-link bypass was found. No critical or high finding.**

## 5. Findings

| ID | Severity | Area | Description | Fix / plan | Status |
|---|---|---|---|---|---|
| SEC-01 | medium | headers | API sent no HSTS, CSP, frame, referrer or no-store headers (only nosniff on downloads) | Middleware + `UseHsts()` in `Program.cs`. Scalar paths get no CSP. Needs an API redeploy of staging | fixed (code) |
| SEC-02 | high | database / functional | `fix-grants-p8m2.sql` revoked DELETE on `user_claims` and `user_tokens`, but account deletion deletes from them: `DELETE /api/v1/me` returned 500 (3 integration tests failed) | Removed both tables from the revoke list, added `GRANT DELETE`. Applied to `dsr_dev` and `dsr_staging` (no redeploy). **Production: use the updated script.** DBA to confirm | fixed |
| SEC-03 | medium | rate limits | Limiter covers `POST /auth/*` only | Add a per-user limiter for uploads, chat messages, search (e.g. 120/min per user); decide numbers with the k6 results (t3). Task for B5 | open |
| SEC-04 | medium | rate limits | No forwarded-headers handling; behind a load balancer all users share one IP | Add `UseForwardedHeaders` with `KnownProxies/KnownNetworks` from config once the cloud is chosen (M5) | open |
| SEC-05 | medium | authentication | Password minimum 8, no common-password check (ASVS 2.1.1: 12; 2.1.7) | Raise to 10-12 and reject a small list of common passwords; changes UI messages (AR/EN) and tests, so needs the client/PM decision | **accepted by the client (2026-12-23)**: minimum stays 8 characters, accepted risk; no change |
| SEC-06 | low | sessions | JWT in `?access_token=` for the SignalR hub | Accepted (WebSocket limit). Make sure the proxy does not log query strings for `/hubs` | open |
| SEC-07 | low | validation | No global request body limit | Set `Kestrel:Limits:MaxRequestBodySize` (e.g. 1 MB) with the upload endpoint as the only exception | open |
| SEC-08 | low | uploads | `StartsWith(_root)` lacks a trailing separator | Compare with `_root + separator`; not exploitable, keys are server-made | open |
| SEC-09 | low | config | `AllowedHosts: "*"` | Set real hosts in production settings (M5) | open |
| SEC-10 | medium | headers | Web static host headers (CSP, HSTS) not reviewed | Frontend/DevOps: set CSP, HSTS, nosniff, frame-ancestors on the web host; QA check headers on `:5301` | open |
| SEC-11 | medium | dependencies | `npm audit` not run in t1 | TL ran both audits: 0 vulnerabilities | fixed |
| SEC-12 | low | dependencies | No `pubspec.lock`, no pub scan | Client commits the lock after the first `pub get`; then check advisories | open |

| SEC-13 | low | headers / privacy | Authenticated API answers carry no `Cache-Control` (checked on `GET /me`, HD-13); only `/auth/*` and file downloads send `no-store`. Browsers and proxies may keep personal data (heuristic caching is unlikely without validators, but the header is the rule, ASVS 8.2.1) | Extend the headers middleware: `Cache-Control: no-store` (or `private, no-store`) on every `/api/*` answer except public catalog/lookups. Backend, small change + redeploy | open |
| SEC-14 | low | uploads | Signed download links are bearer links (5 min); anyone holding a link can fetch the file, signed in or not (UP-37). By design for image widgets | Accept; keep it at 5 minutes, never log the query string of `/files/*/content` (same rule as SEC-06) | open (accepted) |
| SEC-15 | low | uploads | The upload `purpose` is not checked against the role (a client can upload as `deliverable`, UP-24). The file cannot be used (deliverable/chat rules check owner and role) | Reject purposes that the caller's role cannot use (client: no `deliverable`; freelancer: no `project_reference`/`client_design`) | open |

No critical findings. The one high finding (SEC-02) is fixed. SEC-11 may add findings once `npm audit` runs.

## 6. Notes

- **Redeploy**: staging API needs a redeploy to get SEC-01 (code). SEC-02 is already live in the staging database.
- **Web**: no web code changed. Frontend check requested for SEC-10 (headers on the web host; confirm nothing relies on being framed).
- **Tests**: `dotnet build` ok; unit 167/167, architecture 6/6, integration 297 (4 failed in the first run: 3 account-deletion tests from SEC-02, 1 chat-digest fake-clock test that is timing-sensitive). After the grant fix, the account tests and the digest test pass (7/7). A full integration run was not repeated after the fix.
