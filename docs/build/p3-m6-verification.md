# P3 M6 verification (B1 QA)

Phase 3 (B1 Accounts & catalog), milestone M6. This file grows as the QA tasks finish; so far only section 1.

## 1. B0 smoke regression (t2)

Run on 2026-12-20 with the B1 code. Run files: `docs/testing/smoke/2026-12-20-dev.md` (dev, API :5189, web :5180) and
`docs/testing/smoke/2026-12-20-staging.md` (local staging, API :5300, web :5301).

**Result: dev PASS 24, FAIL 0, SKIP 11. Staging PASS 25, FAIL 0, SKIP 10** (the one difference is SMK-03, the web-host
health proxy, which exists only on staging). No S1/S2 bug. Per SMK id, both environments gave the same result:

| SMK | Dev | Staging | Note |
|---|---|---|---|
| 01, 02 health live/ready | PASS | PASS | |
| 03 health via web host | SKIP | PASS | N/A on dev (Vite proxies `/api` only) |
| 04, 06, 07 seed, `DbTool verify` | PASS | PASS | 16 catalog services, 49 tables, 15 retention policies, append-only 42501 |
| 05 catalog details | SKIP | SKIP | manual (unchanged) |
| 08 anonymous 401 | PASS | PASS | |
| 09 admin sign-in | PASS | PASS | now password step + email MFA (`amr=mfa`), `expiresIn` 900 |
| 10 client sign-up / sign-in | PASS | PASS | |
| **11 freelancer sign-in** | **PASS** | **PASS** | was GAP-1: admin invites, invitation accepted, roles exactly `Freelancer` |
| 12 wrong password | PASS | PASS | |
| 13 client 403 on admin | PASS | PASS | |
| 14 admin lists clients | PASS | PASS | |
| **15 freelancer 403 on admin** | **PASS** | **PASS** | was GAP-1 |
| 16 refresh + logout | PASS | PASS | see script change 4 |
| 17, 18, 19 | PASS | PASS | |
| 20 cleanup | SKIP | SKIP | unchanged (see the cleanup list below) |
| 30, 37 web index RTL, guard | PASS | PASS | |
| 31, 32, 33 web sign-in client/admin | PASS | PASS | admin now through the MFA page |
| **34 web freelancer sign-in** | **PASS** | **PASS** | was GAP-1: lands on `/freelancer` in AR and EN |
| 35, 36, 38..42, 50..62 | SKIP | SKIP | manual / client / mobile, as in B0 |

### Script changes
1. `scripts/smoke.ps1`: `Invoke-SignIn` completes the admin email MFA step with the `admin-mfa` code read from the
   outbox (`Get-OutboxMail`). New parameter `-OutboxDir` (default `%LOCALAPPDATA%\Platform\dev-outbox`).
2. SMK-11/15/34: the admin creates `qa-p3m6-freelancer@dsr.local` (`POST /admin/freelancers`, Designer, first design
   service, first city, random mobile), the script reads the `invitation` token from the outbox and calls
   `POST /auth/invitations/accept`. On a later run the account exists (409): its password is reset with DbTool.
3. `src/web/src/test/live-signin.test.tsx` (used by `npm run verify:signin`): the admin case now goes through `/auth/mfa`
   (code read from the outbox, `VERIFY_OUTBOX`), and a freelancer case (`VERIFY_FREELANCER_EMAIL/PASSWORD`, only when
   set) lands on `/freelancer`. The log line now prints the language under test and, in brackets, the UI language after
   sign-in (see P3M6-1). `npm run lint` and `typecheck` pass (via `scripts/build.ps1 -App web`).
4. SMK-10 client sign-in uses `clientType: mobile`: since B1 a `web` sign-in puts the refresh token in an HttpOnly cookie
   (not in the body), so SMK-16 (refresh in the body) would otherwise find no token. Intended behaviour, not a bug.
5. No secrets in the script: passwords are random per run and travel in environment variables only, as before.

### Staging outbox finding
Staging writes to **the same folder as dev**: `%LOCALAPPDATA%\Platform\dev-outbox` (`email\`, `sms\`). Nothing sets
`Senders:OutboxPath` for staging, so `SendersOptions.ResolveOutbox()` uses the default. Files are named
`<UTC time>-<id>-<recipient>.json`, so dev and staging runs cannot mix up recipients as long as each test account is
used by one environment at a time; `smoke.ps1` only accepts files newer than the step it started. If staging gets its own
folder later, pass `-OutboxDir`.

### Deploy to staging
`migrate.ps1 -Environment staging` applied the 7 pending B1 migrations (AuthFoundation .. ConsentsAppendOnly) and
`verify` ended `VERIFY OK`; then `deploy-api.ps1` and `deploy-web.ps1` (API pid on :5300, web on :5301, left running).
**Note:** `deploy-api.ps1` does not migrate; its first start (before `migrate.ps1`) answered `/health/ready` 200 on the
old schema, so run `migrate.ps1` first (the script's `.NOTES` already says so). Dev was started with `dev.ps1 -Detach`
and stopped again with `dev.ps1 -Stop`.

### Bugs and observations
| ID | Severity | Finding | Status |
|---|---|---|---|
| P3M6-1 | S4 | After a successful sign-in the web UI switches to the account's preferred language (admin `en`, client `ar`) even when the user signed in under the other language. Probably intended (preference stored in the profile), but the screen/requirement is not quoted anywhere I checked; confirm in the B1 web cases | open, to confirm |
| P3M6-2 | S4 | `deploy-api.ps1` starts and reports ready against an un-migrated database (health is 200 on the old schema) | open, doc note only |
| P3M6-3 | S4 (script) | The old B0 smoke assumed an admin password-only sign-in and `web` refresh token in the body; both changed in B1 | fixed in the script |

No open S1, S2 or S3 bug from this regression.

### Test accounts to remove before go-live
`qa-smoke-client@dsr.local`, `qa-smoke-web@dsr.local`, `m3-verify-client@dsr.local`, `qa-p3m6-freelancer@dsr.local`
(dev and staging). The smoke run does not delete accounts (SMK-20).

## 2. B1 API results (t3: dev and staging)

Script `workspace/p3m6-api.ps1` (`-Environment dev`), cases in `docs/testing/b1-test-cases/01-api-cases.md` §1–§12.
Full dev run: 95 case rows (`workspace/p3m6-api-dev-full.csv`). The IT-only cases API-20, 21, 36 and 47 have no HTTP
row: they run in the integration-test step. Seven first-run non-passes were **script errors or run noise**; they were
fixed or re-run alone on dev (API-17, 31, 41, 45, 56, 79, 96, see the notes). A partial run now writes
`p3m6-api-<env>-rerun.csv`, so it can no longer overwrite the full results.

**Dev count (95 rows): 83 pass, 1 fail, 6 partial, 5 blocked.** Fail: API-86 (P3M6-9). Partial: API-18, 23, 52 (need
provider keys / signing key; IT covers the branch), API-59, 71, 89 (IT part pending; HTTP part is B2). Blocked: API-22
(client's Firebase/Apple projects), API-25 (contract gap), API-72, API-91 (B2), API-75 (no safe way to run on dev).
None of the non-passes is an S1/S2 product bug.

**Staging count (API :5300, 62 cases run + 31 not run): 55 pass, 1 fail, 3 partial, 3 blocked.** Fail: API-86
(P3M6-9, same empty descriptions as dev). Partial and blocked are the same cases and reasons as dev (API-18, 23, 52 /
API-22, 25, 72). **Not run (31):** the cases whose Env column is `D` only (they need dev-only helpers: DB access,
OTP/rate-limit probes, B2 parts), so no staging result is expected. **Differences from dev:** (1) API-86 and API-96 failed
on the first staging run only because the earlier catalog cases (API-87..90) had left extra services; with the script fixed
(clears them first) API-96 is `VERIFY OK` and API-86 fails only for the descriptions. (2) Lookup list counts differ (cities
26, property types 11, space types 14 on staging) because of leftover QA rows; the checks only need AR+EN names, so they pass.
(3) Staging has no other differences; no case passed only on a re-run except API-96. The end-of-run lookup cleanup used a
wrong table name (`styles`, now `design_styles`): script only. **No new product bug from staging.**

| Case | Dev | Staging | Note |
|---|---|---|---|
| B1-API-01 | pass | pass | web register: 201, refresh cookie flags ok, no token in body |
| B1-API-02 | pass | pass | mobile: token in body, no cookie |
| B1-API-03 | pass | pass | verify by code; mail in AR |
| B1-API-04 | pass | not run (dev only) | link token works once; error code is `invalid_or_expired_code`, case says `_token` (P3M6-5) |
| B1-API-05 | pass | pass | wrong code 422, right code 200 |
| B1-API-06 | pass | not run (dev only) | resend inside 60 s is dropped silently with 202 (P3M6-4); new code after 62 s |
| B1-API-07 | pass | pass | all invalid bodies 400 `validation_failed` |
| B1-API-08 | pass | pass | 409, also upper case |
| B1-API-09 | pass | pass | wrong/unknown give identical 401 |
| B1-API-10 | pass | not run (dev only) | 429 from attempt 11, Retry-After 60 |
| B1-API-11 | pass | not run (dev only) | email normalized |
| B1-API-12 | pass | pass | OTP request, AR/EN SMS text |
| B1-API-13 | pass | pass | verify creates a client |
| B1-API-14 | pass | not run (dev only) | no name/consent: 400, no user created |
| B1-API-15 | pass | pass | wrong, right, reuse; 15b: code older than 5 min 422 |
| B1-API-16 | pass | not run (dev only) | 6 wrong tries invalidate the code; request limit 429 |
| B1-API-17 | pass | pass | first run **fail = run noise** (429/400 after earlier OTP load). Re-run alone: 429 inside the gap, 200 and same user after 62 s |
| B1-API-18 | partial | partial | garbage / forged tokens 401; expired and wrong-audience branches need Google keys: IT (API-20) |
| B1-API-19 | pass | pass | wrong nonce 401, no user created |
| B1-API-22 | blocked | blocked | needs the client's Firebase/Apple projects |
| B1-API-23 | partial | partial | HTTP part ok; `last_sign_in_method` 422 branch needs a linked Google login: IT |
| B1-API-24 | pass | not run (dev only) | unique index on (user, provider) present |
| B1-API-25 | blocked | blocked | contract gap: no `PATCH /me/complete-profile` in openapi (P3M6-12) |
| B1-API-26 | pass | pass | admin email: 422 `identity_in_use`, case text says 409 (by design, P3M6-6) |
| B1-API-27 | pass | pass | same for freelancer email |
| B1-API-28 | pass | not run (dev only) | OTP with a freelancer's mobile signs the same user in |
| B1-API-29 | pass | pass | extra fields ignored, role Client |
| B1-API-30 | pass | pass | 409 on email and on mobile |
| B1-API-31 | pass | not run (dev only) | first run fail was script noise (invite step). Re-run: invite 201, register 422 `identity_in_use`, admin invite with a client's email 409 |
| B1-API-32 | pass | pass | invite 201 INVITED, no password in the response |
| B1-API-33 | pass | pass | weak 400, valid 200, reuse 422 |
| B1-API-34 | pass | pass | closes SMK-11 |
| B1-API-35 | pass | not run (dev only) | freelancer OTP sign-in |
| B1-API-37 | pass | pass | admin accept then sign-in needs MFA |
| B1-API-38 | pass | pass | forgot gives the same 202 for known and unknown |
| B1-API-39 | pass | pass | reset kills old password and refresh tokens |
| B1-API-40 | pass | not run (dev only) | reuse/garbage 422, weak 400 |
| B1-API-41 | pass | not run (dev only) | first run fail = run noise (OTP verify 400 after load). Re-run: unknown email 202, OTP-only sign-in 200 |
| B1-API-42 | pass | pass | MFA challenge: channel, masked target, expiry |
| B1-API-43 | pass | pass | `amr=pwd,mfa`, admin endpoint 200 |
| B1-API-44 | pass | pass | wrong, right, reuse, garbage |
| B1-API-45 | pass | not run (dev only) | first run fail = **script error**: `/auth/mfa/send` returns a **new `mfaToken`** and the script verified with the old one. Re-run with the returned token: early send 429, send after 62 s 202, old code 422, new code 200 (P3M6-10) |
| B1-API-46 | pass | not run (dev only) | OTP path still returns `mfaRequired` |
| B1-API-48 | pass | pass | closes the cookie-refresh case |
| B1-API-49 | pass | pass | role claims |
| B1-API-50 | pass | pass | closes SMK-15 |
| B1-API-51 | pass | pass | 11 admin endpoints |
| B1-API-52 | partial | partial | edited-role and garbage tokens 401; expired token needs the signing key: IT |
| B1-API-53 | pass | not run (dev only) | |
| B1-API-54 | pass | pass | |
| B1-API-55 | pass | pass | |
| B1-API-56 | pass | not run (dev only) | first run fail = **script error** (Arabic placeholder name garbled by the console code page). Re-run: re-register 201, old row DELETED, name replaced, email/mobile/hash null, no external logins, consents kept with ip cleared |
| B1-API-57 | pass | not run (dev only) | |
| B1-API-58 | pass | pass | |
| B1-API-59 | partial | not run (dev only) | IT part in the IT step; HTTP part with active services is B2 |
| B1-API-60 | pass | pass | |
| B1-API-61 | pass | pass | |
| B1-API-62 | pass | pass | |
| B1-API-63 | pass | not run (dev only) | |
| B1-API-64 | pass | pass | HTTP result ok; the script's view check used a wrong column name (script only, openWorkload is read through the API) |
| B1-API-65 | pass | pass | cityIds/serviceIds may be omitted (P3M6-7) |
| B1-API-66 | pass | not run (dev only) | |
| B1-API-67 | pass | not run (dev only) | |
| B1-API-68 | pass | not run (dev only) | |
| B1-API-69 | pass | pass | PUT without bio clears it (full replace, known since P3 M2, P3M6-11) |
| B1-API-70 | pass | pass | |
| B1-API-71 | partial | not run (dev only) | IT part pending; openWorkload through API-64 |
| B1-API-72 | blocked | blocked | B2: no assignment endpoints yet |
| B1-API-73 | pass | pass | |
| B1-API-74 | pass | pass | |
| B1-API-75 | blocked | not run (dev only) | no automated test for 409 `last_active_admin`, and dev has several admins (P3M6-13) |
| B1-API-76 | pass | not run (dev only) | |
| B1-API-77 | pass | pass | |
| B1-API-78 | pass | pass | |
| B1-API-79 | pass | pass | first run fail = **script/noise** (OTP 429 and an admin 401 during the long run; not reproduced alone, cause not isolated, likely rate-limit load). Re-run: client, freelancer and admin all 403 `account_deactivated`, wrong password 401; OTP request for a deactivated client answers 202 but sends no SMS, and verifying an earlier code is 403 |
| B1-API-80 | pass | not run (dev only) | |
| B1-API-81 | pass | pass | |
| B1-API-82 | pass | pass | |
| B1-API-83 | pass | not run (dev only) | |
| B1-API-84 | pass | pass | |
| B1-API-85 | pass | not run (dev only) | |
| B1-API-86 | **fail** | **fail** | 16 services, extra rows 0, design rules ok, **but descriptionAr/En are empty for all 16** (P3M6-9); same on staging (P3M6-9). In the first staging run 3 leftover `qa-p3m` catalog services also showed up as extra rows; the case now clears them first |
| B1-API-87 | pass | pass | |
| B1-API-88 | pass | pass | |
| B1-API-89 | partial | not run (dev only) | IT part pending; HTTP part is B2 |
| B1-API-90 | pass | pass | |
| B1-API-91 | blocked | not run (dev only) | B2: no project endpoint |
| B1-API-92 | pass | pass | counts 10/13/13/25, AR+EN; full equality with SRS §6.3 not compared |
| B1-API-93 | pass | pass | |
| B1-API-94 | pass | pass | |
| B1-API-95 | pass | not run (dev only) | |
| B1-API-96 | pass | pass | first run fail = **script error** (not the exit code: API-87..90 had left extra active services in the full run, so verify's "16 active services" check failed; the case now clears them first). Re-run: `VERIFY OK`, 15 retention policies, 49/50 app tables, nothing owned by a wrong role; staging: first run fail = script order (API-87..90 had left 6 extra active services, so `active catalog services` was 22); re-run after clearing them: `VERIFY OK`. The same cause explains the first dev fail |

## 3. B1 web results

How: `workspace/p3m6-web.ps1` (HTTP checks through the web origin: dev Vite proxy :5180, staging :5301; plus a live sign-in Vitest that renders the real pages against the API, AR + EN, admin/client/freelancer). No real browser on this server, so screen-level cases are **manual/not run**. Both environments gave the same result: 10 pass, 1 fail (W-H5-neutral409). Script checks: H1 index/routes, H2 bundle/locale files, H3 locale parity, H4 session cookie, H5 validation/neutral message/digits/language/proxy, H6 live sign-in.

| Case | dev | staging | AR/EN | Note |
|---|---|---|---|---|
| B1-WEB-01 | partial | partial | | Server validation 400 with field errors (email, password) passes; form messages and consent tick need a browser |
| B1-WEB-02 | pass | pass | AR + EN | Freelancer invited, accepted, signs in, lands on `/freelancer` (Vitest live sign-in) |
| B1-WEB-03, 04 | manual/not run | manual/not run | | Need the screen (email link, countdown) |
| B1-WEB-05 | partial | partial | AR + EN | Wrong password gives 401 `unauthenticated`; texts come from the locale files (both have the code). Field messages manual |
| B1-WEB-06 | partial | partial | | Cookie `rt` HttpOnly, Secure, SameSite=Strict, rotates; logged-out cookie refused 401. Reload, tabs, Back, "no token in storage": manual |
| B1-WEB-07, 08 | manual/not run | manual/not run | | OTP screens; no SMS provider (dev outbox only) |
| B1-WEB-09 | pass | pass | | Arabic-Indic digits in the mobile: 202 (accepted). Recorded |
| B1-WEB-10 | **fail** | **fail** | | Admin email 422 vs client email 409 (same body `identity_in_use`): the status reveals a staff email. P3M6-15 |
| B1-WEB-11 | manual/not run | manual/not run | | Buttons need the page |
| B1-WEB-12 | blocked | blocked | | Needs the client's Firebase/Apple projects |
| B1-WEB-13 | partial | partial | | Code read: with no provider state `CompleteProfilePage` navigates to `/auth/otp`. Browser check manual |
| B1-WEB-14 | pass | pass | AR | `<html lang="ar" dir="rtl">` on `/` and 14 SPA routes; dev Vite and staging built bundle |
| B1-WEB-15 | partial | partial | AR + EN | Locale files 307/307 keys, no empty values; the switch itself manual |
| B1-WEB-16 to 22 | manual/not run | manual/not run | | Account screens; the API side is in §2 |
| B1-WEB-23 to 25 | manual/not run | manual/not run | | Link screens; invitation accept covered by §2 and H6 |
| B1-WEB-26 | manual/not run | manual/not run | | MFA screen. Resend was broken (P3M6-10, S2): fixed in t5, unit-tested, staging redeployed in t6; check resend in the manual browser pass |
| B1-WEB-27 | manual/not run | manual/not run | | |
| B1-WEB-28 | partial | partial | AR + EN | Each role lands on its own area after sign-in; wrong-area guards are covered by the existing Vitest suite, not rerun in a browser |
| B1-WEB-29 to 35 | manual/not run | manual/not run | | Admin screens; API in §2 |
| B1-WEB-36 | pass | pass | AR + EN | 23 error codes mapped in both locale files (incl. `account_deactivated`) |
| B1-WEB-37 to 42 | manual/not run | manual/not run | | Admin screens |
| B1-WEB-43, 44 | manual/not run | manual/not run | | RTL sweep at 360/768/1366 px and network failure need a browser |

Also: `W-H5-proxy` pass (public catalog, 16 services, through the web origin); 2 Arabic strings are Latin-only (P3M6-16).

Counts (44 cases, same in dev and staging): **4 pass, 1 fail, 6 partial, 1 blocked, 32 manual/not run**.

## 4. B1 mobile checklist

Filled by the mobile task (M5 setup).

## 5. Bugs

P3M6-1 to P3M6-3 are in §1. Severity: S1 blocker, S2 major, S3 minor, S4 cosmetic/observation.
**No S1 or S2 bug open from the dev API run.**

| ID | Sev | Case | Env | Description | Owner | Kind |
|---|---|---|---|---|---|---|
| P3M6-4 | S4 | API-06, 17, 45 | dev | A resend of the verification email inside 60 s returns 202 and silently sends nothing, while `/auth/otp/request` and `/auth/mfa/send` answer 429 `rate_limited`; none of the 429s carries `Retry-After`. Clients cannot show a countdown | backend | bug |
| P3M6-5 | S4 | API-04 | dev | Typed code and email link both fail with `invalid_or_expired_code`; invitation and reset use `invalid_or_expired_token`. Case text expects `_token` | backend / test case | contract inconsistency |
| P3M6-6 | S4 | API-26, 27, 31 | dev | Registering with an admin/freelancer email gives 422 `identity_in_use`, not 409 (by design). Update the case text | QA | **not a product bug** |
| P3M6-7 | S3 | API-65 | dev | `POST /admin/freelancers` accepts a freelancer with no cities and no services. FR-12 does not say they are mandatory; confirm with the PM | PM / backend | open question |
| P3M6-8 | S4 | API-44, 45 | dev | The shared dev admin hits the daily MFA-mail allowance after repeated QA runs; the script uses fresh admins | QA | observation |
| P3M6-9 | S3 | API-86 | dev | The 16 seeded catalog services have empty `descriptionAr` and `descriptionEn` (SRS FR-19 lists them; case expects non-empty). Needs the descriptions (content to approve by the client) and a seed/migration | backend (seed) | bug, content |
| P3M6-10 | **S2** | API-45, WEB-26 | dev, staging | `/auth/mfa/send` returns a new `mfaToken` and the old one stops working. Web (code read, not run in a browser): `mfaSend()` in `authService.ts` returns void and `MfaPage.tsx` keeps using `challenge.mfaToken`, so after "Resend" the typed code is checked with the dead token and fails. Fix: keep the new token from the response; document it in the contract; mobile must do the same | web (+ backend docs) | **fixed in code (t5)**: `src\web\src\features\auth\authService.ts` (`mfaSend()` returns the new challenge), `MfaPage.tsx` (keeps it in state: token, expiry, resend delay; the challenge lives in router state only, nothing else is persisted), test in `src\web\src\test\signin.test.tsx`. typecheck, lint, test (86 passed, 4 skipped), build pass. Browser recheck, backend contract docs and mobile still open |
| P3M6-11 | S4 | API-69 | dev | PUT is a full replace: a freelancer PUT without `bio` clears it (already noted in P3 M2) | backend | known behaviour |
| P3M6-12 | S4 | API-25 | dev | Resolved by code read: there is no separate endpoint. `CompleteProfilePage.tsx` repeats `verifyOtp(mobile, code, profile)` (`/auth/otp/verify`) or `signInExternal(kind, {idToken, nonce}, profile)` with the profile. Rewrite case API-25 to call those | QA | **not a bug**, case text |
| P3M6-15 | S3 | WEB-10, API-26/27/31 | dev, staging | Sign-up with an existing email: 409 for a client, 422 for admin/freelancer, same `identity_in_use` body. The status reveals that the email is a staff account (P3M6-6 called it by design, but WEB-10 expects no role revealed). Suggest 409 for all | Tech Lead / backend | bug (privacy) |
| P3M6-16 | S4 | WEB-14 | dev, staging | 2 Arabic strings in `ar/common.json` hold only Latin words; check they are intended (brand/abbreviations) | web | observation |
| P3M6-13 | S3 | API-75 | dev | No automated test for `last_active_admin` (409) | backend (IT) | test gap |
| — | — | API-22, 72, 91 | dev | Blocked: provider projects (client) and B2 endpoints | — | **B2 / external, not bugs** |

Go-live cleanup: also remove the `qa-p3m6-*` accounts (clients, freelancers, admins) from dev and staging.

## 6. Summary

| Area | Env | Pass | Fail | Partial | Blocked | Manual/not run |
|---|---|---|---|---|---|---|
| API (§2) | dev (95 rows) | 83 | 1 (API-86) | 6 | 5 | |
| API (§2) | staging (62 run) | 55 | 1 (API-86) | 3 | 3 | 31 dev-only |
| Web (44 cases) | dev | 4 | 1 | 6 | 1 | 32 |
| Web (44 cases) | staging | 4 | 1 | 6 | 1 | 32 |
| Web script checks | dev / staging | 10 / 10 | 1 / 1 | | | |

Open S1: 0. **Open S2: 0.** P3M6-10 (S2, MFA resend used the dead token) was **fixed in t5** (`authService.ts`, `MfaPage.tsx`, new Vitest in `signin.test.tsx`; web tests 86 passed / 4 skipped, typecheck, lint, build pass) and **re-checked in t6** (2026-12-20, Tech Lead): web redeployed to staging (`deploy-web.ps1 -Environment staging`, :5301), `p3m6-web.ps1 -Environment staging` again 10 pass / 1 fail (W-H5-neutral409 = P3M6-15), live sign-in Vitest 6/6 AR+EN; the API side of resend (new token, old 422, new 200) is API-45. Not re-checked in a real browser (none on this server): include WEB-26 resend in the manual browser pass. Dev runs the same source through Vite, covered by the unit test. Still open for P3M6-10: document the new token in the contract; mobile must do the same.
Open S3: P3M6-7, 9, 13, 15. Mobile (§4) not run here. 32 web cases need a manual browser pass.

### Go-live cleanup
Remove the `qa-p3m6-*` accounts (clients, freelancers, admins from the API and web runs) from dev and staging, with `qa-smoke-*` and `m3/m5-verify-client` (§1).
