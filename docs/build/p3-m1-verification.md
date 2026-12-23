# P3 M1 verification (backend auth and account self-service), 2026-12-19

Task t5. Environment: dev API `http://localhost:5189` (`dotnet run`, Development), database `dsr_dev`, dev senders
(mailbox `%LOCALAPPDATA%\Platform\dev-outbox\email`, SMS `...\sms`). Test accounts `qa-p3m1-*@example.com`. Real HTTP
calls (`Invoke-WebRequest`) from a script; passwords, tokens and codes are masked below (`<PASSWORD>`, `<redacted>`).
Result: **39 of 39 checks PASS**, build green, 133 tests pass.

## 1. DBA findings (review `docs/database/reviews/2026-12-19-p3-m1-migrations.md`: no Blocker/Major)

| Finding | Done |
|---|---|
| P3M1-2 | CHECKs `ck_users__normalized_email_upper`, `ck_users__email_pair`; 409 tests for `A@x.com` / `a@X.com` |
| P3M1-3 a, b | `DeleteAccountAsync` clears `notification_dispatches.last_error`, `refresh_tokens.created_ip`, `consents.ip`. (c, d) noted only |
| P3M1-4 | Several logins per provider allowed (assumption); the `uq_external_logins__user_provider` index from the first draft was removed from the migration |
| P3M1-5 a, b | `ix_otp_requests__user` dropped; `REVOKE DELETE ON app.users FROM dsr_app` |
| P3M1-1 | Open (Minor, see open points) |

The migration had already been applied to `dsr_dev` in its first form (with the index), and `claudelocal_admin` can't
drop objects in schema `app`. So I ran `Platform.DbTool reset-dev`, then `migrate` / `verify` / `gen-jwt-key` /
`bootstrap-admin`. This also proves all 5 migrations apply to an empty database:

```
Applied migrations: 20261218000000_InitialSchema, 20261219000000_AuthFoundation, 20261219010000_OtpFirstFactor,
                    20261219020000_AccountSelfService, 20261219030000_P3M1Fixes
objects not owned by dsr_owner: 0   ...   VERIFY OK
```

Database check afterwards (psql as the migrator role, password from user-secrets):

```
ck_users__normalized_email_upper + ck_users__email_pair present : 2
ix_otp_requests__user : 0 rows        uq_external_logins__user_provider : 0 rows
dsr_app can DELETE app.users : f
```

The integration tests use the same `dsr_dev` database (no separate test database), so there was nothing else to migrate.

## 2. Build and tests

```
dotnet build -c Release   -> Build succeeded. 0 Warning(s) 0 Error(s)
dotnet test  -c Release   -> Platform.UnitTests         Passed 60 / 60
                             Platform.ArchitectureTests Passed  4 / 4
                             Platform.IntegrationTests  Passed 69 / 69   (32 s)
                             Total 133, failed 0, skipped 0
```

## 3. Flows against the running dev API

Script: `workspace/verify-m1.ps1` (not part of the repository). Output excerpts follow.

### 3.1 Email sign-up and verification: PASS
```
POST /api/v1/auth/register/email {"email":"qa-p3m1-signup-<run>@example.com","password":"<PASSWORD>","clientType":"mobile",...consent}
< 201 {"accessToken":"eyJhbGciOiJF...<redacted>","expiresIn":900,"refreshToken":"nPxo9Kcme2sj...<redacted>","tokenType":"Bearer"}
GET /api/v1/me -> 200 ..."emailVerified":false,"status":"ACTIVE","roles":["Client"]
mailbox: template=email-verification, data keys=code,token,link
POST /api/v1/auth/verify-email {"email":"<email>","code":"<6-digit code from mailbox>"} -> 200 {"emailVerified":true}
GET /api/v1/me -> 200 ..."emailVerified":true
```

### 3.2 Duplicate email 409, case-insensitive: PASS
```
register same email                                   -> 409
register QA-P3M1-Signup-<run>@EXAMPLE.com             -> 409
register qa-p3m1-Case-<run>@x.com, then ...@x.com in another case: first 201, second 409
```

### 3.3 Password reset through the dev mailbox: PASS
```
POST /auth/password/forgot {"email":...}  -> 202   mailbox: template=password-reset
POST /auth/password/reset {"token":"<token from mailbox>","newPassword":"<NEW_PASSWORD>"} -> 204
login with old password -> 401      login with new password -> 200 tokens
refresh with the token issued before the reset -> 401 (sessions ended)
```

### 3.4 Mobile OTP sign-in through the dev SMS outbox: PASS
```
POST /auth/otp/request {"mobile":"+9665xxxxxxxx","language":"en"} -> 202
sms text: Your verification code is <code>. Valid for 5 minutes. Do not share it.
POST /auth/otp/verify code 000000 -> 4xx
POST /auth/otp/verify {code from SMS, fullName, consent fields} -> 200 tokens (new client created)
GET /me -> roles ["Client"], preferredLanguage ar
```

### 3.5 Refresh: mobile body and web cookie rotation: PASS
```
mobile: POST /auth/refresh {"refreshToken":"<token>"} -> 200, new refreshToken in the body
        reuse of the rotated token -> 401 (family revoked)
web:    POST /auth/login/email {... "clientType":"web"} -> 200 body has no refreshToken
        Set-Cookie: rt=SkFxfa...; expires=...; path=/api/v1/auth; secure; samesite=strict; httponly
        POST /auth/refresh {} + Cookie: rt=<cookie> -> 200 (no refreshToken in body), Set-Cookie: rt=rfMKQw... (rotated)
        POST /auth/refresh {} + the old cookie -> 401
```
Flags checked: HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth.

### 3.6 Language change: PASS
`PATCH /me {"preferredLanguage":"ar"}` -> 200 (`ar`); `"fr"` -> 400.

### 3.7 PDPL export: PASS
`GET /me/export` -> 200, with `profile`, `signIn`, `consents` (>= 1), `securityEvents` (>= 1), `projects`; no hash or token fields.

### 3.8 Roles and admin MFA: PASS
```
client token -> GET /api/v1/admin/clients      -> 403
no token     -> GET /api/v1/admin/clients      -> 401
admin POST /auth/login/email (password)        -> 200 {"mfaRequired":true,"mfaToken":"...","channel":"email",...}, no accessToken
mailbox: template=admin-mfa
POST /auth/mfa/verify code 000000              -> 401/422
POST /auth/mfa/verify {"mfaToken":"<token>","code":"<code from mailbox>"} -> 200 tokens
JWT claims: amr = pwd,mfa
admin token (amr=mfa) -> GET /api/v1/admin/clients -> 200
```
"Admin endpoint without `mfa` -> 403" can't be produced over HTTP: the API never issues an admin token without MFA.
It is covered by the integration tests (the Admin policy needs `amr=mfa`; `An_admin_signing_in_with_otp_or_google_still_needs_the_second_factor`).

### 3.9 Account deletion: PASS (success case); blocked case by test only
```
DELETE /api/v1/me without re-auth                         -> 403
POST /me/reauth {"password":"<PASSWORD>"} -> reauthToken; DELETE /me + X-Reauth-Token -> 204
old access token -> 401; sign-in with the deleted account -> 401; the same email can register again -> 201
```
Row in the database (psql):
```
 status  | full_name    | email | normalized_email | mobile_e164 | no_pw | anonymized | user_name
 DELETED | Deleted user |       |                  |             | t     | t          | 01a28ef2...
external_logins left for deleted users: 0
```
The 409 `account_has_active_services` case needs a project in progress. There are no project endpoints yet (B2), so
it was not run over HTTP. It is covered by `AccountSelfServiceApiTests.Delete_is_refused_with_409_while_a_service_is_active`
(passes). Also tested: `An_account_without_a_password_deletes_itself_with_a_mobile_code`.

### 3.10 Auth rate limiting: PASS
After a 62 s pause, 14 wrong sign-ins for one email:
```
401 401 401 401 401 401 401 401 401 401 429 429 429 429       (limit 10 per identifier per 60 s)
429: Retry-After: 60, Problem Details body (type .../rate_limited, "Too many requests...")
```

### 3.11 Google and Apple: unit and integration tests with test keys (no real accounts)
- `Platform.UnitTests.ExternalTokenVerifierTests`: valid Google token, every configured client id (web, iOS), wrong audience,
  wrong issuer, Apple issuer rejected as Google, expired, other signing key, garbage token, unverified email.
- `Platform.IntegrationTests.SignInMethodsApiTests`: Google first sign-in creates a client and needs consent; wrong
  audience, bad signature and expired token; iOS client id; link to a verified account; unverified email never links;
  freelancer email signs in the freelancer; Apple needs a matching nonce and audience; Apple "hide my email" is its own
  identity; Apple with a real email links; admin through OTP or Google still needs MFA.
All pass in the 133 above. Not run: real Google/Apple tokens (no accounts yet; the client setup guide is a separate M1 task).

## 4. OpenAPI contract versus the web copy

Live `/openapi/v1.json`: 25 operations, 33 schemas. `src/web/openapi.json`: 6 operations, 8 schemas. **It has changed and
must be refreshed in m4** (`npm run api:fetch` then `npm run api:gen`). New operations: `/auth/otp/request`, `/auth/otp/verify`,
`/auth/external/google|apple`, `/auth/mfa/verify|send`, `/auth/invitations/accept`, `/auth/verify-email` (+ `/resend`),
`/auth/password/forgot|reset`, `PATCH|DELETE /me`, `/me/export`, `/me/logins` (+ `{provider}`), `/me/reauth` (+ `/otp`).
Nothing was removed. `docs/api/openapi.json` already has the same 25 operations (by path and method); I did not
diff its schemas or overwrite it.

## 5. Open points

1. **P3M1-1** (consents append-only): not done, because P3M1-3b updates `consents.ip`. Decision needed: keep the IP as consent evidence (then drop the `ip = NULL` update and add the trigger) or allow only that column.
2. **P3M1-4** is an assumption (several logins per provider allowed); the service still refuses a second account of the same provider until the first is unlinked. Confirm or remove that rule.
3. `GET /me` returns `preferredLanguage` as `EN`/`AR` (upper case) while `PATCH /me` and the docs use `ar`/`en`. My script checks were case-insensitive. The contract should state one form; the web client must normalize.
4. 409 for active services is proven by test only (no project endpoints before B2).
5. Admin-without-MFA 403 is proven by test only (no way to obtain such a token over HTTP).
6. `refresh` and `logout` over cookie have no CSRF token: protection is SameSite=Strict plus path `/api/v1/auth` (web and API are same-site in dev through the Vite proxy; confirm for production domains).
7. The dev API log files stay empty (`api.out.log`); dev senders write to the outbox folder, which is how the codes were read.
8. QA accounts `qa-p3m1-*` remain in `dsr_dev` (add to the go-live cleanup list). The dev admin `admin@dsr.local` was recreated with a random password that is not stored anywhere (set one with `DbTool set-password`).
9. P3M1-3 (c, d) go into the privacy notice (security log IP and user agent, files and chat kept by retention).
