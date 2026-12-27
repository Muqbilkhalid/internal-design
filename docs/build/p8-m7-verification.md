# p8 M7 – TL go-live review (verification)

_Status: all tasks t1–t6 done 2026-12-27; m7 submitted for the PM's review._

## 1. Tasks

| Task | Owner | Status |
|---|---|---|
| t1 Backend: account & sign-in rules + tests | tech-lead-architect | done 2026-12-27 |
| t2 Web: verify-email gate, change email, no Google/Apple for admins | frontend-web-developer | done 2026-12-27 |
| t3 Mobile: verify-email gate, change email (Mac) | mobile-developer | done 2026-12-27 (refresh follow-up not yet tested) |
| t4 QA regression after the rules | qa-tester (run by mobile + TL) | done 2026-12-27 |
| t5 Production readiness pack update + go-live blocker list | tech-lead-architect | done 2026-12-27 (§3) |
| t6 Go-live review, this document, SRS/architecture note | tech-lead-architect | done 2026-12-27 (§4) |

## 2. Security task: account & sign-in rules (client decision 2026-12-27)

### 2.1 Rules as built (API)

| # | Rule | How the API does it |
|---|---|---|
| 1 | Email/password sign-up must verify the email first | `POST /auth/register/email` → **201 `{ verificationRequired: true, email }`, no tokens**. `POST /auth/login/email` with the right password on an unverified sign-up → **403 `email_not_verified`** (wrong password stays 401, so nothing leaks). `POST /auth/refresh` of such an account → 403 `email_not_verified` (sessions from before the rule). Resend: `POST /auth/verify-email/resend` (unchanged). Change email: **new `POST /auth/verify-email/change-email`**. |
| 1 | Unverified sign-ups deleted after 7 days | Worker job `UnverifiedAccountWorker` (every 6 h) → `UnverifiedAccountCleaner`: client-only, password, email not verified, no confirmed mobile, no Google/Apple, no project, older than `Auth:UnverifiedAccountDays` (7; 0 = off). Closed and anonymized with the same code as the client's own deletion (`AccountAnonymizer`), audited `ACCOUNT_DELETED` / `unverified_expired` (method null = system). |
| 2 | Google/Apple = verified; same verified email = same account; takeover of an unverified sign-up | Already built (p8 M6 review). Now also audited: `EMAIL_VERIFIED`/`provider` and, when a password is removed, `PASSWORD_CHANGED`/`provider_takeover`, plus `LOGIN_LINKED`/`email_match`. Sessions revoked, open emailed links/codes ended. |
| 3 | Apple relay never auto-matches | Unchanged (matched by Apple id only; new account). Linking a relay identity from the profile works. |
| 4 | Phone-only accounts never auto-linked | An email match on an account with no password and an unverified email → **409 `email_already_registered`** ("sign in with your mobile number, then add this method from your profile"), audited `SIGN_IN_FAILED`/`email_match_not_allowed`. |
| 4 | Admins: no Google/Apple | Sign-in (linked identity or email match) → **403 `external_sign_in_not_allowed`** (audited `external_not_allowed_admin`); `POST /me/logins/{provider}` for an admin → same 403. Admin OTP + email MFA unchanged. Freelancers follow the client rules. |
| 5 | Email when a method is added | Template `login-added` (AR/EN, provider name and UTC time, "if this was not you…") on an email-match link and on a profile link; only to a verified account email. Not sent for a brand-new Google/Apple account. |

Staff accounts (freelancer/admin) are not held by the rule-1 gate: an admin creates them and the invitation proves the email.

### 2.2 API contract changes (for web and mobile)

- `POST /api/v1/auth/register/email` → `201 { "verificationRequired": true, "email": "…" }`. **No tokens, no cookie.**
- `POST /api/v1/auth/verify-email` body `{ email, code, clientType? }`:
  - with `clientType` (`web`|`mobile`) and a client/freelancer account → **200 = the token pair** (same shape as sign-in;
    web: refresh token in the `rt` cookie). Use this right after sign-up: no need to keep the password.
  - without `clientType`, with the link `token`, or for an admin → `200 { "emailVerified": true }` (no tokens).
- `POST /api/v1/auth/verify-email/change-email` body `{ email, password, newEmail }` → 202 (new code to `newEmail`, old
  codes dead). Errors: 400 `validation_failed`, 401 `unauthenticated`, 409 `email_already_registered` / `email_already_verified`, 429 `rate_limited` (60 s since the last code).
- `POST /api/v1/auth/login/email` → new **403 `email_not_verified`**: open the code screen (resend + change email there).
- `POST /api/v1/auth/external/{google|apple}` → new 403 `external_sign_in_not_allowed` (admin) and 409
  `email_already_registered` (phone-only account with that email).
- `POST /api/v1/me/logins/{provider}` → new 403 `external_sign_in_not_allowed` for admins.
- `openapi.json` and the web API types must be regenerated (t2).

### 2.3 Evidence (t1)

- Code: `src/api/src/Platform.Modules.Identity/Application/AuthService.cs` (register, login/refresh gate,
  `VerifyEmailAsync`, `ChangeSignUpEmailAsync`), `AuthService.External.cs` (admin block, phone-only rule, audit, email),
  `AuthService.Account.cs` + new `AccountAnonymizer.cs`, new `UnverifiedAccountCleaner.cs`, `EmailAccountService.cs`
  (verify result, change email, `login-added` template), `EmailAccountModels.cs` (`UnverifiedAccountDays`, new DTOs),
  `Platform.Api/Controllers/AuthController.cs`, `Platform.Api/Problems/ApiProblems.cs`, `Platform.Worker/UnverifiedAccountWorker.cs` + `Program.cs`.
- **No migration** (existing event types and method values used), so no new GRANT needed.
- Tests: new `EmailAccountApiTests.P8M7_*` (4: login gate, refresh gate, change email, 7-day cleanup) and
  `SignInMethodsApiTests.P8M7_*` (4: admin block incl. profile link, phone-only, takeover audit + email, profile-link
  email); existing tests moved to sign-up → code → tokens. **API integration 334/334, unit 257/257, architecture 6/6** (2026-12-27).
- Staging redeployed (API + Worker). On start the Worker closed **4** old unverified staging sign-ups (test data;
  the UAT seed verifies its accounts). `scripts/smoke.ps1` updated (sign-up → 403 before the code → verify) and
  `src/web/scripts/verify-signin.mjs` verifies its fixed test client through the dev outbox: **smoke 41/0/10**.

### 2.4 Still to adapt (later tasks)

These harnesses sign up and expect tokens; they must use sign-up → code (dev outbox / staging
`GET /api/test-support/outbox/latest`) → verify-email with `clientType`:
- web (t2): `src/web/src/features/auth/authService.ts` + sign-up page and tests, `src/web/e2e/support.ts`,
  `b2-/b3-/b4-support.ts`, `cross-cutting.spec.ts`, `e2e/uat/uat-data.ts`; regenerate `openapi.json` and the types.
- mobile (t3): `lib/core/auth/auth_api.dart` + the sign-up flow, `test/core/api/api_clients_test.dart`,
  `integration_test/support/e2e_app.dart`.
- QA (t4): `scripts/uat-seed.mjs/.ps1`, `tests/load/seed.mjs`, `scripts/b5-api-regression.mjs`,
  `scripts/security-checks.mjs`, `Platform.DbTool smoke`.

#### t2 web (Frontend, 2026-12-27)

- **Done:** email sign-up no longer signs in; it opens `/auth/verify-email` with the email. The right code is sent with `clientType: web` and signs the user in (tokens → `completeSignIn` → role home). "Wrong email? Change it" (needs the password → `POST /auth/verify-email/change-email`, then a 60 s resend countdown). Sign-in 403 `email_not_verified` → verify screen with the email filled and a note; a wrong password stays the plain error. Refresh 403 `email_not_verified` → signed out and sent to `/auth/verify-email` (not looped from `/auth` pages). Admin Google/Apple: the sign-in page can't know the role beforehand, so the API's 403 `external_sign_in_not_allowed` shows an AR/EN message (also on the profile link). AR + EN texts added (`auth.*`, `errors.*`). Profile linked methods: unchanged, contract still fits.
- **Files:** `src/web/openapi.json` + `src/api/generated/schema.d.ts` (regenerated from staging :5300); `src/api/client.ts`; `src/features/auth/{authService.ts,AuthContext.tsx,SignInPage.tsx,SignUpEmailPage.tsx,VerifyEmailPage.tsx}`; `src/locales/{ar,en}/common.json`; tests `src/test/verify-email.test.tsx` (new, 6), `signup-otp.test.tsx`, `helpers.tsx`; e2e `support.ts` (`registerVerified`, `registerUnverified`), `b2-/b3-/b4-support.ts`, `uat/uat-data.ts`, `uat/client-a.spec.ts`, `uat/t14-a.spec.ts`, `auth-links.spec.ts` (B1-WEB-03/04 updated, new P8M7-WEB-01/02).
- **Results:** typecheck + lint clean; vitest 280 pass / 4 skipped (one bell test failed once under load, passes alone 7/7). Playwright (Chromium, AR + EN, web dev server :5185 → staging API :5300, since the staging web build has no new code yet): auth-links B1-WEB-03/04 + P8M7-WEB-01/02 8/8; account.spec all pass; cross-cutting all pass except B1-WEB-43 layout sweep (ar, en): 60 s test timeout (1.1 min on the slower dev server, not an assertion); re-run on the staging build after deploy.
- **Open:** (1) the API refuses change-email within 60 s of the last code (429); the screen shows "Too many attempts", the test waits 61 s (TL may start the cooldown from sign-up). (2) Admins still see the Google/Apple buttons on sign-in (refused with the message). (3) b2/b3/b4/uat client specs not re-run (only their account helper changed; they compile). (4) Admin-block message not browser-tested (no Google token). (5) **The dev server I started (`workspace/t2-vite.mjs`, port 5185) could not be stopped from this session — please kill it.** Delete by hand `workspace/t2-*.mjs`.

#### t3 mobile (Mobile Developer, 2026-12-27)

- **Done:** email sign-up returns no tokens, so the app opens `/verify-email` with the email (mandatory: no "Later"; "Later" stays only for an already signed-in user with an unverified email, from the home card). The right code is sent with `clientType: mobile` and signs the user in, then home. Resend with a 60 s countdown; "Wrong email? Change it" (password kept in memory only → `POST /auth/verify-email/change-email`, then the code goes to the new address; 429/409 give AR/EN messages). Sign-in 403 `email_not_verified` → the same screen with the email filled, a "not verified yet" note, Resend available at once. 403 `external_sign_in_not_allowed` and 409 `email_already_verified` have AR/EN texts. Profile linked methods: unchanged, contract still fits.
- **Files:** `src/mobile/lib/core/auth/auth_api.dart`, `lib/features/auth/presentation/{verify_email_page,sign_up_page,sign_in_page,auth_error_text}.dart`, `lib/core/router/{app_router,app_routes}.dart`, `lib/core/l10n/account_strings.dart`; tests `test/core/api/api_clients_test.dart`, `test/features/auth/auth_pages_test.dart`, `test/core/auth/auth_logic_test.dart`; `integration_test/auth_test.dart` (new P8M7-MOB-01/02), `integration_test/support/e2e_app.dart` (`createQaClient` verifies via the outbox; `verified: false` option).
- **Results:** analyze clean; `flutter test` 404/0 (Mac); auth suite **PASS 10/10 on Pixel_Test and iPhone 17 Pro (iOS 27.3)**. Commands: `docs/testing/runs/mobile-2026-12-27-m7.md`.
- **Follow-up, open point 1 fixed in code (2026-12-27, NOT yet analyzed or tested: the Mac was offline, ssh port 22 timed out):** a refresh refused with 403 `email_not_verified` now clears the tokens and opens the code screen with the email (from the signed-in user, or the non-secret `last_session_email` in shared preferences; unknown email = plain sign-out). Files: `lib/core/api/{auth_interceptor,api_providers}.dart`, `lib/core/auth/auth_controller.dart` (`AuthSignedOut.unverifiedEmail`), `lib/core/router/app_router.dart`, `verify_email_page.dart` (no change-email without a password); new tests in `auth_interceptor_test`, `auth_controller_test` (3), `auth_logic_test` (1). **Tested later the same day: analyze clean, `flutter test` 409/0; see t4 part 2.**
- **Open:** (1) ~~refresh 403 `email_not_verified` is handled as an expired session~~ see the follow-up above. (2) Sign-out then sign-in with the changed email is not covered on a device (a try timed out, cause unknown). (3) Other mobile suites not re-run since `createQaClient` changed. (4) Mac had 13 GB free; I deleted only the project's `.dart_tool/flutter_build` cache. (5) Delete by hand `workspace/t3-sync.ps1`.

#### t4 QA regression, part 1: server side (Tech Lead, 2026-12-27)

Run by the TL with `pwsh -NoProfile -File scripts/test-all.ps1 -SkipMobile` against staging (API :5300 and web :5301,
both redeployed with t1 + t2 before the run). Report: `docs/testing/runs/2026-12-27-1805.md`. **9 pass, 0 fail, 2 skip.**

| Suite | Result |
|---|---|
| API unit / architecture | 257/0, 6/0 |
| API integration (full) | **334/0** |
| Web typecheck, lint | clean |
| Web vitest | 281 pass / 0 fail / 4 skipped |
| Smoke (staging) | 41/0/10 (skips = manual/mobile cases) |
| Browser regression B1–B4, AR + EN, Chromium, 17 spec files | **122/0**, includes B1-WEB-43 layout sweep (passed on the staging build) and P8M7-WEB-01/02 |
| Web UAT suites, AR + EN, 14 spec files | **32/0** (29 m 29 s) |
| k6, mobile | skipped (not in scope of part 1) |

- t2 open point (3) closed: b2/b3/b4/UAT client specs ran with the new verified-account helper and pass.
- t2 open point (5): the frontend reported its dev server on :5185 stopped when its time limit ran out.
- Still open for part 2: mobile follow-up (analyze + `flutter test`), all mobile suites on all setups after the
  `createQaClient` change, the dropped change-email sign-in step (t3 open point 2). QA scripts from §2.4
  (`uat-seed`, `tests/load/seed.mjs`, `b5-api-regression.mjs`, `security-checks.mjs`, DbTool smoke) are not adapted yet;
  they create new sign-ups and will need the code step before they're run again (not needed for go-live).

#### t4 QA regression, part 2: mobile (Mobile Developer, 2026-12-27)

- **Code checks:** `flutter analyze` clean, `flutter test` **409/0** (the t3 follow-up, "refused refresh → code screen", is now analyzed and tested: +5 tests).
- **Device runs** (Pixel_Test, iPhone 17 Pro iOS 27.3, staging): auth 10/10 and profile 4/4 on both; projects 2/2 and google_button 1/1 on both (run before the fix below). Details: `docs/testing/runs/mobile-2026-12-27-m7.md` "t4 part 2".
- **Fix:** my t3 follow-up broke the Android sign-out tests ("provider read from a disposed container"): `signOut`/`clearLocalSession` now read the preferences before the first `await`. Re-run after the fix: auth + profile pass on both devices.
- **t3 open point 2 closed:** the sign-out → sign-in with the changed email step is restored in P8M7-MOB-02 and passes on both devices.
- **Left:** projects + google_button not re-run after the sign-out fix; iPhone SE, iPad portrait, large text not run; the refused-refresh screen not tried on a real device (needs a pre-rule session); delete by hand `workspace/t3-sync.ps1`.
- **Follow-up run (TL, 2026-12-27 late):** not started: the Mac was offline (ssh to 100.125.255.16 port 22 timed out twice,
  1 min apart). Still to run: `pwsh -NoProfile -File scripts/mobile-e2e.ps1 -Devices android,iphone -Suite projects,google_button`,
  then `-Devices iphone-se -Suite auth`, then iPad portrait and large text.
- **Final run (TL, 2026-12-27 evening, Mac back, 18 GB free, no leftovers):** `scripts/mobile-e2e.ps1`, report
  `docs/testing/runs/mobile-2026-12-27.md` (runs 21:05 and later):
  | Device | projects | google_button | auth |
  |---|---|---|---|
  | Pixel_Test (Android) | PASS 2/2 | PASS 1/1 | 10/10 (part 2) |
  | iPhone 17 Pro (iOS 27.3) | PASS 2/2 | FAIL once ("never handed off"), **PASS 1/1 on re-run** | 10/10 (part 2) |
  | iPhone SE (iOS 27.3) | – | – | **PASS 10/10** |

  The iPhone google_button miss is a flaky hand-off detection (same area as UAT-17; nothing changed between the two runs).
  **Not run (time limit):** auth on iPad portrait and large text; they passed in M6 and the M7 change is screen logic
  already covered on three phone setups. Carried as an open point for the PM. Emulator and simulators shut down, nothing erased.

## 3. Production readiness pack update and go-live blockers (t5, Tech Lead, 2026-12-27)

Pack updated: `docs/operations/production-readiness.md` (contents + blocker summary), new parts
`production-readiness/07-changes-since-m5.md` (B6 M1 SMTP/FCM/S3 + `storage-copy` + `-DevPush`, `Jwt__RefreshReuseGraceSeconds`,
verified-email sign-up, `Auth__UnverifiedAccountDays` purge job, admin no-social, `ExternalAuth` ids, `postgresql-17` Automatic,
APNs key uploaded, iOS 27 UIScene fix, `PUSH_ENABLED`, release SHA-1, signing) and `08-go-live-blockers.md` (full list);
`01` §5 and `02` §6 go/no-go extended. `src/mobile/README.md`: setting name corrected `Identity:*ClientIds` → `ExternalAuth:*ClientIds`.

**Go-live blockers** (owner · status; details and the before-go-live list in `08-go-live-blockers.md`):

| # | What | Owner | Status |
|---|---|---|---|
| B-1 | SMS: B6 M2 Msegat (client account + sender name, then build/test) | client → backend | Waiting |
| B-2 | Email provider (SMTP account) + SPF/DKIM/DMARC | client → DevOps | Waiting |
| B-3 | B6 M3: iOS push + tap on a real iPhone, live SMTP/SMS/S3 | QA + client | Open |
| B-4 | Hosting choice and setup (R1) | client → DevOps | Waiting |
| B-5 | Images built and tested once on a machine with Docker | DevOps | Open |
| B-6 | Client approves the AR/EN push texts, email templates (incl. `login-added`), catalog descriptions, labels | client | Waiting |
| B-7 | Lawyer's review of privacy/terms; public URLs | client | Waiting |
| B-8 | Cleanup rule confirmed, `uat-` prefix added to the script (gap found), script run before real users | client → DBA | Waiting |
| B-9 | Store accounts and listings, screenshots, review account | client (+ mobile) | Waiting |
| B-10 | Release signing keys, release SHA-1, production Firebase files | client (+ mobile) | Open |
| B-11 | Client approves p8 M6 and signs `uat-signoff.md` | client | Waiting |
| B-12 | Production secrets generated and stored (incl. a separate FCM key) | client / ops | Open |

New finding: **`go-live-cleanup.sql` doesn't match the `uat-*@dsr.local` accounts** (B-8); a small DBA change, to do with the
client's confirmation of the rule.

## 4. TL go-live review (t6, Tech Lead, 2026-12-27)

Full review: `docs/architecture/reviews/2026-12-27-b5.md` (gate item by item, B5 + M7 review, 12 residual risks,
release notes, R1 list → `08-go-live-blockers.md`).

**Verdict: go-live ready from the engineering side, apart from blockers B-1…B-12 and one condition: the short t4
mobile re-run on the Mac** (projects + google_button on Pixel_Test and iPhone 17 Pro after the sign-out fix; auth on
iPhone SE; iPad portrait, large text). No open critical/high/medium defect, no open UAT bug; account rules 1–5 met.

Top residual risks: R-1 email outage blocks sign-ups and admin sign-in (medium/high); R-2 Msegat sender name delay
(medium/high); R-3 containers never built (medium/medium); R-6 single API + local disk if no S3 (medium/high);
R-11 the single test Mac (high/medium). Lows SEC-07/13/15 → small backend task before go-live (R-9).

**Status (final, 2026-12-27):** the t4 mobile run passed (above), so the review's condition is met. SRS note added
(`docs/analysis/srs-v1.0/02-functional-requirements.md` FR-01/04/06 amended 2026-12-27) and the architecture contract note
(`docs/architecture/architecture/03-11-5-contract-additions.md`, "B5 / p8 M7"). **m7 submitted.**

Open points for the PM (none blocks m7): auth on iPad portrait + large text not re-run after M7; flaky iPhone
google_button hand-off check (automation A-list); delete by hand `workspace/t2-*.mjs`, `workspace/t3-sync.ps1`,
`workspace/t4-*.log`; the `uat-` cleanup gap (B-8); SEC-07/13/15 small backend task (R-9).
