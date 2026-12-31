# p11 M2 – Web + mobile: settings page, lock screens, code fields (verification)

Phase p11 "B7 – SMS settings page + code lock rules (CR-2, CR-3)". Owner: Tech Lead. Started 2026-12-30.
Backend contract: `docs/build/p11-m1-verification.md` §3 (t2 "Contract (for web m2)", t4) and
`docs/architecture/architecture/03-11-5-contract-additions.md` "Additions of p11 M1".

## 1. Scope (m2)
- Web admin "SMS settings" page (AR/EN, RTL): provider, sender, AR/EN templates with `{code}` + live preview, code
  length, wrong tries per code, failed codes before lock, lock duration, support email; credentials set yes/no +
  balance; test SMS; version conflict, field errors, production refusals.
- Web admin users: locked badge + reason + until, locked filter, lock block on the user page, Unlock with confirm;
  audit label `PLATFORM_SETTINGS`.
- Web sign-in: `account_locked` message AR/EN with support email (mailto) + until; `otp_attempts_exceeded` on email
  verification and admin MFA.
- Mobile (client app): `account_locked` on every sign-in path, `otp_attempts_exceeded` on email verify, code fields follow
  `codeLength`, hand-written models, widget tests.

## 2. Accepted deviation from m2's done-when (client decision 2026-12-30)
m2's done-when says "flutter test pass and the mobile screens are checked on the Mac". The Flutter SDK is not on this
server and the Mac is offline, so **mobile is code only in m2**: the widget/unit tests are written but not run.
`flutter test`, `flutter analyze` and the Mac screen checks (iPhone + Android, AR/EN) **move to p11 M3**.

## 3. Tasks
| Id | Task | Agent | Status |
|---|---|---|---|
| t1 | Web: admin SMS settings page | frontend-web-developer | done 2026-12-30 |
| t2 | Web: locked users, Unlock, audit label | frontend-web-developer | done 2026-12-30 |
| t3 | Web: `account_locked` + `otp_attempts_exceeded` in sign-in flows | frontend-web-developer | done 2026-12-30 |
| t4 | Mobile (code only): `account_locked`, `otp_attempts_exceeded`, `codeLength` | mobile-developer | done 2026-12-30 (code only) |
| t5 | TL review, test run, staging web redeploy + smoke, this doc, submit | tech-lead-architect | done 2026-12-30 |

Frontend session: `aa0586e5-7cbc-4ca7-a7e6-c46066a474d7` (t1–t3). Mobile session: `d216187f-4ce0-494c-8017-d25adf8c16ea` (t4).
PM accepted (2026-12-30): lock duration in minutes, no audit labels, the deviation in §2.

## 4. Progress

### t1 – Admin SMS settings page (2026-12-30)
- Route `/admin/settings/sms` (admin guard), nav entry "SMS settings" / "إعدادات الرسائل النصية" before "Audit log",
  card on the admin home.
- Form with live AR/EN previews (`{code}` → sample of the chosen length, `{minutes}` → 5); read-only credentials,
  balance or translated `balanceError` (generic fallback), updated by/at, production notice.
- PUT with `version`; 400 `validation_failed` mapped per field, with specific texts for `not_allowed_in_production` on
  code length, provider, sender and templates; 409 `concurrency_conflict` banner + Reload; client-side checks
  (`{code}` present, ranges).
- Test SMS dialog: phone + AR/EN; shows `toMasked`; 400 `invalid_saudi_mobile` on the field, 429 (5/hour), 422
  `sms_test_failed` with translated reason. States that the test uses the **saved** settings.
- **Decision (accepted):** lock duration entered in minutes (contract 1–43200) with an "about N hours" hint.
- Texts in new `locales/{ar,en}/smsSettings.json`, merged in `shared/lib/i18n.ts`.
- **TL check:** web rule codes compared with `SmsSettingsAdminService.cs` (`required`, `too_long`,
  `must_contain_code`, `out_of_range`, `invalid_value`, `invalid_email`, `not_allowed_in_production`): all mapped.
- Files (`src/web/src/`): new `features/admin/SmsSettingsPage.tsx`, `features/admin/smsSettingsService.ts`,
  `locales/ar/smsSettings.json`, `locales/en/smsSettings.json`, `test/sms-settings.test.tsx`; changed `app/routes.tsx`,
  `features/admin/adminNav.ts`, `shared/lib/i18n.ts`.
- Results: typecheck + lint clean; vitest 300 passed / 4 skipped (+12).

### t2 – Locked users, Unlock, audit label (2026-12-30)
- Clients, freelancers and admins lists: "Locked until …" badge, reason as tooltip; filter All/Locked/Not locked
  (`locked=true|false`, nothing for All).
- Client page and freelancer edit page: "Account locked" block (reason, locked at, until). Admins have no detail page,
  so their list row carries the badge + Unlock.
- Unlock (in shared `UserActions`, only when locked): confirm → `POST /api/v1/admin/users/{id}/unlock` → toast +
  reload; 403/404 shown in the dialog.
- Audit labels: **none added.** The audit page has no label mapping at all: entity type and action are free-text
  filters and the table shows raw codes, so `PLATFORM_SETTINGS`, `SMS_SETTINGS_UPDATED`, `SMS_TEST_SENT`,
  `SMS_TEST_FAILED`, `USER_LOCKED`, `USER_UNLOCKED`, `USER_LOCK_SKIPPED` appear like every other code.
  **TL decision:** the carry-over is met (the new entity type shows and filters like the others); a translated audit
  label mapping would be a new feature, not in p11.
- Unknown lock reasons show the raw code (backend writes only `too_many_wrong_codes`).
- Files (`src/web/src/`): new `features/admin/LockInfo.tsx`, `test/user-lock.test.tsx`; changed
  `features/admin/adminService.ts`, `UserActions.tsx`, `ClientsPages.tsx`, `FreelancersPage.tsx`, `AdminsPage.tsx`,
  `FreelancerFormPage.tsx`, `locales/{ar,en}/smsSettings.json`, `shared/lib/i18n.ts`.
- Results: typecheck + lint clean; vitest 308 passed / 4 skipped (+8).

### t3 – Web sign-in: `account_locked` + `otp_attempts_exceeded` (2026-12-30)
- Shared `AccountLockedMessage` (`features/auth/AccountLocked.tsx`): "Your account is locked, please contact support." /
  "حسابك مقفل، يرجى التواصل مع الدعم." + "Locked until <local date time>" (Western digits) + support email as `mailto:`;
  plain fallback when the body has no date/email.
- `lockedUntil` / `supportEmail` read from the top level of the 403 body. **TL check:** correct, the backend puts them in
  `ProblemDetails.Extensions` (`Platform.Api/Problems/ApiProblems.cs:49`), which serialize at the top level.
- Shared `authError(e, t)` used on: password sign-in, phone code verify, admin MFA (verify + send), email verification
  (4 spots), Google/Apple, invitation accept, profile completion. `errors.account_locked` also in `common.json`.
- `otp_attempts_exceeded` on email verification and MFA: message (existing wording "Too many wrong attempts – request a
  new code."), field cleared, resend enabled at once (cooldown reset). The sign-up email correction has no code field.
- **Accepted as is:** a refused refresh sends the user to sign-in without text (they see the lock on the next try);
  the re-auth dialog shows the plain locked text without date/email (a locked user's token is refused anyway).
- Google/Apple: no browser-level test (provider scripts); they share the unit-tested `authError`.
- Files (`src/web/src/`): new `features/auth/AccountLocked.tsx`, `test/account-locked.test.tsx`; changed
  `api/client.ts` (ProblemDetails type), `shared/lib/i18n.ts`, `locales/{ar,en}/smsSettings.json`,
  `locales/{ar,en}/common.json`, `features/auth/SignInPage.tsx`, `MfaPage.tsx`, `VerifyEmailPage.tsx`,
  `OtpVerifyPage.tsx`, `InvitationPage.tsx`, `CompleteProfilePage.tsx`, `components/ExternalSignIn.tsx`.
- Results: typecheck + lint clean; vitest 319 passed / 4 skipped (+11); the two suspect tests passed this time.

### t4 – Mobile, code only (2026-12-30)
- `lib/core/api/api_exception.dart`: `lockedUntil` (local `DateTime?`), `supportEmail` (`String?`, null if blank),
  `isAccountLocked`; reads top-level members, bad values → null.
- `lib/features/auth/presentation/auth_error_text.dart`: `apiErrorText` handles `account_locked` before the 401 text, so
  every sign-in path (email/password, Google, Apple, phone verify, email verify, re-auth sheet) shows it without page
  changes. "until" and "Support: <email>" parts only when sent.
- `lib/features/auth/presentation/auth_widgets.dart`: `ErrorMessage` (now stateful) turns an email address in the
  message into a `mailto:` link via `url_launcher` (already a dependency; no new package).
- `lib/core/l10n/account_strings.dart`: 3 new AR/EN keys (hand-written maps, no generated file).
- `verify_email_page.dart`: `otp_attempts_exceeded` → message, field cleared, Resend available at once (like phone).
- Code lengths: phone sign-in + re-auth already follow `codeLength` (p9 M2). **Email codes stay 6 digits** (SRS: email
  codes are 6; `codeLength` is the SMS length only). No other hard-coded 6 found.
- Tests written, **not run**: new `test/features/auth/account_locked_test.dart` (parsing incl. nulls/blanks, AR/EN text +
  date, mailto span, each path, phone code request stays silent, `otp_attempts_exceeded` on verify email).
- **For p11 M3 on the Mac:** `flutter analyze`; `flutter test` (first `account_locked_test.dart`, `auth_pages_test.dart`,
  `error_text_test.dart`, l10n parity test); screens AR (RTL) + EN: sign-in (email, Google, Apple), phone code, verify
  email, re-auth sheet: wrapping, mailto opens a mail app, Arabic text with an English email reads correctly; large text
  + iPad; one live check needs a locked staging user.
- Known limits (accepted): a refresh refused with `account_locked` just signs out (message on next sign-in);
  `ErrorMessage` links any email address in an error text (only the locked message has one today).

### t5 – TL review, test run, staging (2026-12-30)
**Review (no blocking findings):**
- Contract: field names, rule codes (checked against `SmsSettingsAdminService.cs`), `version` round trip, test-send
  errors, `locked` filter, unlock endpoint and `account_locked` top-level members (`ApiProblems.cs:49`) all match.
- Security: `/admin/settings/sms` sits under the admin `RoleGuard`; the server enforces Admin + MFA (m1). The page never
  shows or sends credentials (only `credentialsSet` + balance). The test send uses a mocked API in vitest; no real SMS.
- i18n: all new texts in AR + EN resource files; dates with Western digits; email in a `dir="ltr"` link.
- Mobile: one shared error path (`apiErrorText`) covers every sign-in path; no new package; email code stays 6 (PM
  accepted). Not compiled (see §2).

**Results:**
- Web: `npm run typecheck` clean, `npm run lint` clean, vitest run 1 **319 passed / 4 skipped**, run 2 **319 passed /
  4 skipped**. The suspect pair (`otp-length`, `admin-delivery`) passed in both runs and in t3's run (3 green full runs
  after the single failure in t2) → recorded as an unconfirmed flake, watched in m3, no change.
- Staging: web redeployed (`deploy-web.ps1 -Environment staging`, bundle `index-CNP5kjB5.js` with
  `SmsSettingsPage`). The staging API was **not running** at the start; restarted with
  `deploy-api.ps1 -Environment staging -StartOnly` (same build, SMS = Msegat, push = Fcm; no rebuild, no migration).
  Smoke `smoke.ps1 -Environment staging`: **41 PASS / 0 FAIL / 10 SKIP** (`docs/testing/smoke/2026-12-30-staging.md`).
  The smoke uses only the email dev outbox: no SMS sent. Staging API and web left running.

## 5. Carried to p11 M3
1. **Mac (mobile, deviation §2):** `flutter analyze`; `flutter test` (first `test/features/auth/account_locked_test.dart`,
   `auth_pages_test.dart`, `error_text_test.dart`, l10n parity); screens AR (RTL) + EN on iPhone + Android: locked message
   on sign-in (email, Google, Apple), phone code, verify email, re-auth sheet (wrapping, mailto opens a mail app, Arabic
   text with an English email); `otp_attempts_exceeded` on verify email; phone code field follows `codeLength` (staging = 4);
   large text + iPad. A live locked check needs a locked staging user. Also the p9 M2 mobile carry (C-1..C-5).
2. **Browser checks AR + EN (Chromium):** SMS settings page (load, preview, save, field errors, 409 with two tabs,
   production notice), test-send dialog **without sending** unless step 3; locked badge + filter + Unlock in the clients,
   freelancers and admins lists and on the user pages; locked message on password, phone code, MFA, verify email;
   `otp_attempts_exceeded` on verify email and MFA; non-admin gets no settings page (route + API 403).
3. **Live test SMS via Msegat** from the settings page to the client's test phone (once, counted against the
   Msegat quota), plus the first admin GET seeding the staging row (length 4, `auth-mseg`) and a change applied
   without restart.
4. **Fresh-DB drill** re-run including `P11LockChecks` (scratch DB, `DSR_TARGET_DATABASE`), then `check-grants.sql`.
5. API: the acceptance criteria with the fake clock (24 h auto-unlock), last-admin rule, 3 tries per code type (already in
   integration tests; QA re-maps them to the acceptance list).
6. Staging smoke again at the end of m3.

## 6. Open points
- Possible flake `otp-length.test.tsx` / `admin-delivery.test.tsx` (1 failure in 4 full runs, under load).
- Staging API had stopped before t5 (cause not known: likely a server restart; it is not a Windows service). Restarted.
- Accepted limits: refused refresh with `account_locked` just signs out (web + mobile); the web re-auth dialog shows the
  plain locked text; mobile links any email address found in an error text.
- `support@masar-tech.io` needs a real mailbox before launch (from m1).
- `userLock` texts live in `smsSettings.json` (fine for now; t5 may move them if the review prefers).
- No browser check yet: browser checks AR/EN are p11 M3 (QA).
- Staging web not redeployed yet (t5). Staging API stays on real Msegat: no test SMS from automated runs.
- `support@masar-tech.io` needs a real mailbox before launch (from m1).

## 7. Next
m2 submitted 2026-12-30. Next: p11 M3 (QA + TL), §5 above; the Mac items wait for the Mac.
