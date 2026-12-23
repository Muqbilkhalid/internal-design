# P3 M4 verification (web account and admin screens against the dev API), 2026-12-20

Task t4. Result: **37 of 37 live checks PASS** (after correcting four wrong expectations in my own script, see §5), API build
0 warnings, **208 API tests pass** (4 architecture + 69 unit + 135 integration).

## 1. Environment

- API: Release build, `ASPNETCORE_ENVIRONMENT=Development`, `http://localhost:5189`, database `dsr_dev`, dev senders (outbox
  `%LOCALAPPDATA%\Platform\dev-outbox`). Started with `workspace/p3m2-start-api.ps1`.
- Web dev server: Vite on `http://localhost:5180` (`workspace/p3m4-start-web.ps1`); it proxies `/api` to :5189, so every call below went
  through the web origin like the browser does. Stopped afterwards with `workspace/p3m4-stop.ps1` (both ports checked free).
- Script: `workspace/p3m4-verify.ps1` (masked transcript `workspace/p3m4-transcript.md`: no passwords, tokens or codes). Accounts
  `qa-p3m4-*@test.local` (random suffix per run). Passwords are random per run; the admin password was set with
  `Platform.DbTool set-password` (env var). Limit: it is HTTP-level, not a browser; the cookie is replayed by hand, as the browser does.

## 2. API fix made (small, with test)

The emailed verify and reset links lacked the `/auth` prefix; the web routes are `/auth/verify-email` and `/auth/reset-password`.
Now `{WebBaseUrl}/auth/verify-email?token=…` and `{WebBaseUrl}/auth/reset-password?token=…` (`EmailAccountService.cs`, doc comment in
`EmailAccountModels.cs`), same as the invitation link. Integration tests `EmailAccountApiTests` (sign-up email and password-reset email)
now assert the path. No other API bug blocked the web.

## 3. Results

| # | Check | Result |
|---|---|---|
| 1 | Web dev origin reaches the API through the Vite proxy (`GET /api/v1/catalog/services` on :5180 = 200) | PASS |
| 2 | CORS: the API sends no CORS headers (none configured); not needed because dev and the deployed web are same-origin (`vite.config.ts`, deploy script) | PASS (by design) |
| 3 | Client sign-up with `clientType=web`, EN and AR: 201, access token in body, refresh token **only** in cookie `rt` (HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth) | PASS x2 |
| 4 | Verification email link has `/auth/verify-email?token=`; verify by email + code; `/me` emailVerified false -> true | PASS x2 |
| 5 | Sign in (web): token + cookie, no refresh token in body | PASS x2 |
| 6 | Refresh with the cookie only and an empty body (= page reload): new access token, cookie rotated, `/me` works | PASS x2 |
| 7 | Old (rotated) cookie refused 401; refresh with no cookie 401 (signed-out reload) | PASS x2 |
| 8 | `PATCH /me` with fullName + preferredLanguage (EN->AR and AR->EN) applied; invalid body 400 `validation_failed` | PASS x2 |
| 9 | `GET /me/export`: 200, `Cache-Control: no-store`, keys `generatedAt, profile, signIn, consents, securityEvents, projects`, no secret-like fields | PASS x2 |
| 10 | Delete: without reauth 403 `reauth_required`; wrong password refused; right password -> reauth token; `DELETE /me` 204, cookie cleared, refresh and sign-in refused | PASS x2 |
| 11 | Mobile OTP sign-in (EN, AR): request 202, SMS language follows the request, verify 200 with cookie, wrong code 422 `invalid_or_expired_code` | PASS x2 |
| 12 | Admin sign-in: password -> `mfaRequired` (+ `mfaToken, channel, maskedTarget, expiresInSeconds, resendAfterSeconds`); emailed code -> token + cookie; wrong code 422 `invalid_or_expired_code` | PASS |
| 13 | Admin refresh by cookie keeps the MFA level (admin endpoint still 200) | PASS |
| 14 | Admin creates a freelancer (AR): 201, status `INVITED`, invitation email AR, link `/auth/invitation?token=` | PASS |
| 15 | Accept invitation (set password) 200 + cookie; the token cannot be used twice (422 `invalid_or_expired_token`); freelancer signs in | PASS |
| 16 | Resend invitation: pending account 204, new token, old link refused; accepted account 422 `invitation_already_accepted` | PASS |
| 17 | Deactivate freelancer: sign-in **403 `account_deactivated`**; refresh with the old cookie 403 `account_deactivated`; old access token `/me` 401; reactivate -> sign-in 200 | PASS |
| 18 | Catalog create + edit -> audit rows visible | PASS |

Totals: 37 PASS, 0 FAIL (the script counts the x2 rows separately).

### Strings for the web's audit filters (exact)

- Row fields: `id, seq, occurredAt, actorType, actorUserId, actorRole, action, entityType, entityId, projectId, reason, before, after`.
- `entityType` is validated by the API: `USER, FREELANCER_PROFILE, ROLE_GRANT, CATALOG_SERVICE, PROPERTY_TYPE, DESIGN_STYLE, SPACE_TYPE,
  CITY, PROJECT, PROJECT_SERVICE, CHAT_MESSAGE, RATING, RETENTION_POLICY`. Any other value (for example `Freelancer`) gives **400**.
- `action` values seen: `ADMIN_CREATED, FREELANCER_CREATED, INVITATION_RESENT, USER_DEACTIVATED, USER_REACTIVATED,
  CATALOG_SERVICE_{CREATED,UPDATED,STOPPED,REACTIVATED}`, and `{PROPERTY_TYPE|DESIGN_STYLE|SPACE_TYPE|CITY}_{CREATED,UPDATED,DEACTIVATED,REACTIVATED}`.
- The catalog edit produced `CATALOG_SERVICE/CATALOG_SERVICE_CREATED` and `CATALOG_SERVICE/CATALOG_SERVICE_UPDATED`.

## 4. Frontend results (reported by the Tech Lead)

`npm ci` ok, 0 vulnerabilities; lint and typecheck clean; build ok; vitest 85 passed, 4 skipped (live-only) across 7 files + 1 skipped
file; `account.test` 13, `admin.test` 19. One earlier test run was flaky once and passed on rerun.

## 5. Notes on my own script (not API defects)

Four first-run failures were wrong expectations: a wrong OTP or mfa code and a re-used invitation return **422**, not 400/401; refresh
of a deactivated account returns **403 `account_deactivated`**. The API behaviour is consistent; the script was corrected and rerun.

## 6. Open points

1. Terms/privacy version sent is `1.0` (assumption, no legal pages in the web yet); the API accepts any value.
2. Google and Apple sign-in are not testable until the client creates the Google/Apple projects.
3. The audit entity-type filter is a free-text input in the web; the API rejects unknown values with 400. Suggest a select with the list above.
4. ProblemDetails `title` is English also with `Accept-Language: ar` (checked on `account_deactivated`): the web must translate by `code`.
5. OpenAPI lacks the `mfaRequired` response variants of the sign-in calls and the ProblemDetails `code` / `errors` fields; the generated web client types need casts.
6. Production needs web and API on the same site (SameSite=Strict cookie, no CORS). With different sites the cookie is not sent.
7. Arabic texts are team drafts and need the client's approval.
8. The leftover temp files `src/web/scripts/admin-en.tmp.json`, `admin-ar.tmp.json`, `merge-admin-locales.tmp.mjs` could **not be deleted**: the delete command was denied in this run. Please remove them.
9. Go-live cleanup: `qa-p3m4-*` accounts (clients are anonymized by the delete flow; freelancers and the QA catalog rows remain).
