# p9 M2 – Backend: Msegat SMS OTP sender – verification

## 1. Scope
A real `ISmsSender` for Msegat, retries, error and balance handling, config-driven registration, test double. Fixes R1M1-2
(`Program.cs` always registered the dev SMS sender). Also (t2–t10): SMS settings service, OTP code length, AR/EN templates, 3-attempt lockout,
ProductionStartupGuard Msegat checks, staging secrets script, web OTP field, live OTP from staging (passed), mobile OTP
field (t4, open).
Code: `src/api/src/Platform.Modules.Notifications/Senders/MsegatSmsSender.cs`; switch in `Platform.Api/Program.cs`.

## 2. Settings
| Name | Default | Secret |
|---|---|---|
| `Senders:Sms:Provider` | empty | no. `Msegat`, or `Dev`/empty only in Development, Staging or prelaunch (env name or `APP_MODE`/`AppMode` = `prelaunch`); anything else stops startup |
| `Senders:Sms:Msegat:UserName` | none, required | **yes** (user-secrets / env) |
| `Senders:Sms:Msegat:ApiKey` | none, required | **yes** |
| `Senders:Sms:Msegat:Sender` | none, required | no |
| `Senders:Sms:Msegat:BaseUrl` | `https://www.msegat.com/gw/` | no (https only) |
| `Senders:Sms:Msegat:TimeoutSeconds` | 15 | no |
| `Senders:Sms:Msegat:MaxAttempts` | 3 (1–10) | no |
| `Senders:Sms:Msegat:LowBalanceWarning` | 0 (off) | no |
| `Sms:OtpCodeLength` | 6 (allowed 4–8; Production needs 6–8) | no |
| `Sms:Templates:Otp:AR` | `رمز التحقق: {code}. صالح لمدة {minutes} دقائق. لا تشاركه مع أحد.` | no; must contain `{code}` |
| `Sms:Templates:Otp:EN` | `Your verification code is {code}. Valid for {minutes} minutes. Do not share it.` | no; must contain `{code}`; `{minutes}` optional |

| `Sms:OtpMaxAttempts` | 3 (allowed 1–10) | no. Wrong tries per SMS code (sign-in and re-auth). p11 makes it a field on the settings page. `Auth:OtpMaxAttempts` (5) stays for admin MFA and email codes |

`Senders:Sms:Msegat:Sender` is now the sender name source read through `ISmsSettings` on every send. Staging file (`appsettings.Staging.json`, no secrets): `Sms:OtpCodeLength=4`, both templates `Pin Code is: {code}`, `Senders:Sms:Msegat:Sender=auth-mseg`; `Senders:Sms:Provider` stays unset (Dev) until the client connects.

Env var form: `Senders__Sms__Msegat__ApiKey`. Also in `docs/operations/environments.md`.

## 3. Progress
**t1 done.**
- Send: POST `sendsms.php` JSON `userName, apiKey, numbers (9665…, no +), userSender, msg, msgEncoding=UTF8`; success `1` / `M0000`; `1061` (duplicate) counts as sent.
- Retried with 0.5 s, 1 s waits (1 s for M0042) through `TimeProvider`: M0003, M0010, M0011, M0042, HTTP 5xx, timeout, network error. After `MaxAttempts` → `SmsSendException(Unavailable)`.
- Permanent → `SmsSendException.Reason`: 1060 InsufficientBalance, 1064 TextNotAllowed, 1110 InvalidSender, 1120 InvalidNumber, 1140 MessageTooLong, M0001 MissingParameter, M0002 InvalidLogin, M0037 IpNotAllowed, M0034/M0040 Rejected, other Unknown.
- Balance: `ISmsBalanceProvider.GetBalanceAsync` (POST `Credits.php`, plain number or error code); warns below `LowBalanceWarning`.
- Logs: template, Msegat code, attempt, number masked (`***567`). Never the text/code, user name, key or sender.
- Tests: unit 257 → **297** (+40, `MsegatSmsSenderTests`), integration 334 → **335** (`MsegatSmsApiTests`: OTP request sends exactly one Msegat call with the right number), architecture 6/6. `dotnet build` 0 warnings, 0 errors.
- Worker: does not use `ISmsSender`, left alone.

**t2 done.**
- `ISmsSettings` / `SmsSettingsSnapshot` (SharedKernel; provider, sender name, AR/EN OTP templates, code length) with `ConfigSmsSettings` (Notifications) reading configuration on every call. CR-2 / p11 replaces the registration with a database-backed class; callers already read it per request and per send (`GetAsync(ct)`), so nothing caches it. The Msegat sender takes `userSender` from the snapshot.
- `AuthService` (sign-in OTP and re-auth OTP) builds the code with the snapshot length (zero-padded, `RandomNumberGenerator`) and renders the template (`SmsTemplates.Render`, `{code}`, `{minutes}`). Email and MFA codes still use 6 digits.
- Verify (sign-in and re-auth) accepts any 4–8 digit code; the stored hash decides, so a length change between send and verify cannot lock anyone out. No migration.
- Startup: invalid `Sms:OtpCodeLength` or a template without `{code}` stops the API and names the setting.
- `ProductionStartupGuard` (Production, API): provider must be `Msegat`; `UserName`, `ApiKey`, `Sender` required; sender `auth-mseg` refused; `Sms:OtpCodeLength` 6–8 (unset = default 6); the free-test text `Pin Code is: {code}` in AR or EN is **refused** (not just a warning: it would reach real users). Worker is unchanged.
- Tests: unit 297 → **323**, integration 335 → **336** (length-4 sign-in and re-auth, default stays 6), architecture 6/6; build 0 warnings. Staging redeploy and smoke 41/0/10 are for the TL.

**t4 (mobile, code only) — status: code done, NOT run** (no Flutter SDK here, Mac offline; nothing compiled or tested).
- Model: `OtpRequested.codeLength` (nullable int; string or number accepted) in `lib/core/auth/auth_models.dart`. `AccountApi.requestReauthOtp()` now returns `OtpRequested` (was `void`) so the re-auth sheet gets the length.
- Validation: `Validators.otpCode(value, length)` + `otpMaxLength(length)` + new `FieldError.otpCodeInvalid` ("Enter the code from the text message." / AR). Length known (4–8) = exactly that many digits; unknown = 4–8 digits. `Validators.code` (6 digits) is untouched: `verify_email_page.dart` and MFA still use it. No auto-submit at 6 digits existed; no "6" hint on the SMS screens.
- Screens: `otp_sign_in_page.dart` and `reauth_sheet.dart` keep the last `codeLength` (updated on every send/resend), `maxLength` and validator follow it.
- Lockout (`otp_attempts_exceeded`): `apiErrorText` maps it to `errorOtpAttemptsExceeded` (EN "Too many wrong attempts – request a new code.", AR "محاولات خاطئة كثيرة – اطلب رمزًا جديدًا."; strings live in `account_strings.dart` maps, no ARB/codegen in this app). The screen clears the field, disables it and Verify/Confirm, and moves focus to Resend ("Send code" in the sheet) after the rebuild. Resend is enabled during the cooldown while locked; a successful resend unlocks and clears; a 429 shows the normal rate-limit text and stays locked.
- Tests added (not run): `test/features/auth/auth_pages_test.dart` (length 4, length 6, missing length, lockout + focus + unlock after resend, lockout then 429), `test/core/validation/validators_test.dart`, `test/features/auth/error_text_test.dart` (new code), `test/core/api/api_clients_test.dart` (`codeLength` parse), `test/features/account/account_pages_test.dart` (re-auth stub returns `OtpRequested`, 4-digit field). `integration_test/auth_test.dart` needed no change: it types the code read from the outbox.
- Files: `lib/core/auth/auth_models.dart`, `lib/core/account/account_api.dart`, `lib/core/validation/validators.dart`, `lib/core/l10n/account_strings.dart`, `lib/features/auth/presentation/{otp_sign_in_page,auth_error_text}.dart`, `lib/features/account/presentation/reauth_sheet.dart` + the tests above (all under `src/mobile/`).
- **To run on the Mac:** `flutter analyze`; `flutter test`; `mobile-e2e.ps1` auth suite on Pixel_Test and iPhone with the 4-digit staging code (staging must be on the dev outbox for the automated run: `sms-connect.ps1 -Revert`; SMS only for the live check); manual lockout check (3 wrong codes → message, field disabled, focus on Resend, resend unlocks). Re-auth lockout: same steps in Account → delete account on a passwordless account.
- Compile risk (nothing ran): `account_pages_test` and `auth_pages_test` assume `OtpRequested`/`ApiException` imports (both already imported there); `focusNode`/`TextFormField.enabled` reads in tests are standard API; the `FilledButton` finder assumes `SubmitButton` renders a `FilledButton` (as the existing tests do).

## Contract change (for web t3 / mobile t4)
- `POST /api/v1/auth/otp/request` and `POST /api/v1/me/reauth/otp` answer `{ expiresInSeconds, resendAfterSeconds, codeLength }` (`codeLength` int, 4–8; 6 by default, 4 on staging while the free Msegat test sender is used).
- `POST /api/v1/auth/otp/verify` and `otpCode` in `POST /api/v1/me/reauth` accept 4–8 ASCII digits (no longer exactly 6). Clients must build the code input from `codeLength`, not a fixed 6, and keep the last value across screens. Regenerate the web API types / mobile models.
- Email verification and MFA codes stay 6 digits.
- **New error `otp_attempts_exceeded`** (HTTP **400**, "Too many wrong attempts – request a new code"). Returned by `POST /auth/otp/verify` and by `POST /me/reauth` with `otpCode` for (a) the wrong try that uses the last attempt (3rd by default) and (b) every later try on that code, even the right one. Earlier wrong tries keep their old answers: `invalid_or_expired_code` (422) on verify, `unauthenticated` (401) on re-auth. The user must request a new code (`otp/request`, `me/reauth/otp`; resend gap applies). Web t3 / mobile t4: show a "request a new code" message and clear the input on this error. Admin MFA keeps 5 tries and the old answers.

**t8 done (client rule 2026-12-29: 3 wrong tries).**
- `Sms:OtpMaxAttempts` is in the `ISmsSettings` snapshot (`OtpMaxAttempts`, default 3); sign-in and re-auth OTP rows store it as `MaxAttempts`. Invalid value stops startup and names the setting.
- A wrong try is counted with `UPDATE … WHERE attempts < max_attempts`, so parallel wrong tries cannot buy extra attempts (test: 8 parallel tries leave exactly 3 attempts). Audit reasons `bad_code_locked` / `reauth_bad_code_locked` mark the locking try.
- Tests: unit 323 → **331**, integration 336 → **339** (sign-in 3-wrong lock + new code works, parallel tries, re-auth lock + new code works, MFA still allows 4 wrong then the right code; the old "5 wrong" sign-in test was replaced). Architecture 6/6, build 0 warnings.

**TL check (2026-12-29).** Re-ran `MsegatSmsSenderTests` 40/40. Staging runs as `ASPNETCORE_ENVIRONMENT=Staging`
(`scripts/_env.ps1`), so `Provider` Dev or empty is still allowed there. Staging secrets go in user-secrets id
`dsr-platform-api-staging` (used by t5). TL accepts the hard refusal of the free-test text and `auth-mseg` in Production.

**t3 done (web, frontend-web-developer).** `OtpVerifyPage.tsx` and `ReauthDialog.tsx` take the length from
`codeLength`, kept in route state; if it is missing, 4–8 digits are accepted. On `otp_attempts_exceeded` the page
shows an AR/EN alert ("Too many wrong attempts – request a new code" / "محاولات خاطئة كثيرة – اطلب رمزًا جديدًا"),
clears and disables the field and Verify, and moves focus to resend. Resend stays enabled while locked. The shared
label `auth.code` is now "Code" / "الرمز". The types were edited by hand (`openapi.json`, `schema.d.ts`; there is no
generator script). typecheck + lint clean, vitest 280 → **287** (+4 skipped). No Playwright spec needed a change.
Not covered: `CompleteProfilePage` shows the generic error if a lockout arrives there (low).

**Staging redeployed (2026-12-29, TL).** API + web, push Fcm, SMS still Dev. `/health/ready` 200, **smoke 41/0/10**
(`docs/testing/smoke/2026-12-29-staging.md`). `POST /api/v1/auth/otp/request` answers
`{"expiresInSeconds":300,"resendAfterSeconds":60,"codeLength":4}`.

**t5 done (TL).** `scripts/sms-connect.ps1`:
- asks for the Msegat user name and API key with hidden input (`Read-Host -AsSecureString`)
- checks them on Msegat's `Credits.php` (no SMS, no cost); on a refusal it shows only the Msegat code + a hint
  (M0002 wrong login, M0037 IP not allowed) and saves nothing
- stores `Senders:Sms:Provider=Msegat`, `Senders:Sms:Msegat:UserName` and `ApiKey` in the staging user-secrets
  (`dsr-platform-api-staging`), passed as JSON on stdin so the values never appear on a command line
- prints only `OK - Msegat connected. Balance: N points.` and restarts the staging API (`deploy-api.ps1 -StartOnly`)
- `-Revert` removes the three keys and restarts the API on the dev sender; `-NoRestart` stores only

`scripts/deploy-api.ps1` passes the Msegat keys to the API only when all three are in user-secrets (`-DevSms` forces
the dev sender), and it prints `sms: Msegat` or `sms: Dev`. Test: `scripts/test-sms-connect.ps1` runs a local
Credits.php stub with fake keys and a throwaway secrets id. **6/6 pass**: wrong key refused and nothing saved, the
right key gives OK + balance, keys never printed, keys stored, revert removes them. No leftover secrets. Staging and
Msegat were not touched.

**Test phone for t6:** the client's number `05…9882`, used only for the live test. It is not in
`TestSupport__AllowedPhones` (not needed: the client reads the real SMS). Never write it in full in docs or logs.

**t6 PASSED (client, 2026-12-29).** The client ran `sms-connect.ps1` ("Msegat connected") and tested on the staging web:
- the real Msegat SMS `Pin Code is: xxxx` arrived on `05…9882`
- sign-in with the 4 digits worked
- 3 wrong codes showed "Too many wrong attempts – request a new code"
- a new code signed in

Staging API log evidence (checked by the TL with a masking script; only counts and masked lines were printed):

| Check | Result |
|---|---|
| sends to `sendsms.php` | 4 (12:43–12:52), all `accepted by Msegat (code 1, attempt 1)` |
| numbers in the log | masked only: `***882` ×3 and `***565` ×1. The `***565` send is another number, typed by the client or a typo. 4 of the 10 free SMS used |
| API key, user name, full test number, `Pin Code is: <digits>` | 0 hits each |

**t9 done (backend, review fix).** A deactivated user now gets a no-send OTP row: a hash of a random 256-bit value,
the snapshot `MaxAttempts`, and audit reason `inactive_no_send`. Wrong tries lock the same way as for any other
number, and the daily cap and resend gap count the same, so a deactivated account can no longer be told apart. Sign-in
stays impossible. Timing is close but not identical, because active numbers also wait for the provider call. New
integration test `A_deactivated_number_locks_after_three_wrong_tries_like_any_other_and_nothing_is_sent`.

**t10 done (web, review fix).** On `otp_attempts_exceeded`, `CompleteProfilePage` goes back to `/auth/otp/verify` in
the locked state, with the message shown, the field and Verify disabled, and focus on "Resend code". `codeLength` is
kept through the profile step. New vitest case.

**Final test run (TL, 2026-12-29, after t9/t10):**

| Suite | Result |
|---|---|
| API unit | 331/0 |
| API architecture | 6/0 |
| API integration | 340/0 |
| web vitest | 288 passed, 4 skipped |
| staging redeploy | API + web. SMS = Msegat (keys from user-secrets), push = Fcm |
| staging smoke | **41/0/10**. The smoke requests no phone OTP, so it uses no SMS |

The developers also ran typecheck and lint clean, and the build has 0 warnings.

### Status
| Task | Owner | Status |
|---|---|---|
| t1, t2, t8, t9 backend · t3, t10 web · t5 script · t6 live test | — | done |
| t4 mobile OTP field follows `codeLength` + lockout message | mobile-developer | **code done, not run** (Mac checks later, see "t4 (mobile, code only)" in §3) |
| t7 TL review + this doc | TL | done except the t4 check; closes when t4 is done |

Staging now sends **real SMS** through Msegat's free test (10 a day, only `Pin Code is: xxxx`). Phone OTP tests on
staging use that quota. Use `pwsh scripts/sms-connect.ps1 -Revert` to go back to the dev outbox, e.g. for the
automated mobile and UAT runs that read the code from the outbox (`TestSupport` phone `+966500000099`).

## 5. TL review (t7)
Checked against the milestone, the contract, security and CR-2 readiness:
- **Secrets:** none in code, config or logs. The keys live only in the staging user-secrets and reach the API as
  environment variables. `sms-connect.ps1` passes them on stdin, not on the command line. The log check above shows 0
  hits.
- **Phone numbers:** masked in the logs (`***NNN`) and in the docs (`05…9882`).
- **Production startup guard:** production requires Msegat with user name, API key and sender. It refuses the free
  sender `auth-mseg` and the free-test text, and requires a code length of 6–8. R1M1-2 is fixed: the dev sender is
  only allowed in Development, Staging or prelaunch.
- **Contract:** `codeLength` added to the OTP request answers. Verify accepts 4–8 digits. New error
  `otp_attempts_exceeded` (400). Earlier answers are unchanged. The web is done; mobile is t4.
- **CR-2 readiness:** `ISmsSettings` is read on every send, so p11 swaps in database storage. It must be callable from
  the singleton typed-client Msegat sender: use a factory, or cache with invalidation.
- **Findings:** both low findings from t8 are fixed (t9, t10). No open critical, high or medium findings.

### For p11 (CR-3: 3 tries for all codes, 24 h account lock, admin unlock, last-admin protection, support email)
Reuse from p9 M2 (paths under `src/api/src/`):

| Piece | Where |
|---|---|
| atomic wrong-try counter (`UPDATE … WHERE attempts < max`, read back) | `Platform.Modules.Identity/Application/AuthService.Otp.cs:182-191` (`RegisterWrongOtpTryAsync`) |
| error `otp_attempts_exceeded` | `AuthService.Otp.cs:176` |
| error mapped to HTTP 400 | `Platform.Api/Problems/ApiProblems.cs:14` |
| sign-in verify lock branch | `AuthService.Otp.cs:113-125` |
| re-auth verify lock branch | `AuthService.Account.cs:125-155`; mapped at `AuthService.External.cs:234-241` |
| audit reasons `bad_code_locked`, `reauth_bad_code_locked`, `inactive_no_send` | the lock branches above |
| setting `OtpMaxAttempts` | `Platform.SharedKernel/SmsSettings.cs:7-13`, `ConfigSmsSettings.cs:14` |
| no-send row for users who must not get a code | `RequestOtpAsync` |

To change in p11:
- **Admin MFA** (`AuthService.Mfa.cs:46,121,128`): uses `Auth:OtpMaxAttempts`=5, increments without the atomic guard,
  and treats the lock as a plain invalid code.
- **Email codes** (`EmailAccountService.cs:69-76`, `UserActionToken`): `CodeMaxAttempts`=5, a non-atomic
  `Attempts++`.
- **Lock counter:** CR-3's "3 failed codes in a row → 24 h lock" needs a per-user counter, which is a migration →
  plan it with the DBA. Count it in the four `*_locked` branches and reset it on success.

## 4. Open points
- **t4 mobile = code only** (client decision 2026-12-29): written and self-reviewed, never compiled. The TL checked
  that the only `requestReauthOtp` mock and the only exhaustive `FieldError` switch were updated. Compile risk is low
  but not zero.

## 6. Carry-overs to p9 M3 (QA)
| # | Item | Where / how |
|---|---|---|
| C-1 | `flutter analyze` + `flutter test` on the Mac for the t4 code. Fix any compile or test failure | `src/mobile`, Mac `ci-agent` |
| C-2 | `integration_test/auth_test.dart` on Pixel_Test + iPhone with the **4-digit** staging code | first `pwsh scripts/sms-connect.ps1 -Revert` (dev outbox), afterwards connect Msegat again |
| C-3 | Mobile lockout: 3 wrong codes → AR/EN message, field + Verify disabled, focus on Resend, resend unlocks. Same in the re-auth sheet (passwordless account) | manual or a new integration case |
| C-4 | Web regression of phone sign-in + re-auth with 4 digits and the lockout, in AR + EN (Playwright) | dev outbox as in C-2 |
| C-5 | One live Msegat SMS during the QA run (max 2 of the 10 free a day), number masked in the results | staging with Msegat connected |
- The lockout is per code, not per number: a new code (60 s gap, 5 a day) resets the tries, so at most 15 guesses per
  number per day. CR-3 (p11) adds the account lock.
- A timeout may hide an SMS Msegat already accepted, and the retry can then send a second one. That costs credit;
  Msegat's 1061 duplicate answer counts as sent. Accepted by design.
- Production needs the client's **paid** Msegat account, an **approved sender name** and its own API key. The free test
  sender and text are refused by the startup guard. This is done in p10 m4 C, with the client typing the values.
- Msegat's "allowed IPs" option: not needed on staging. If it is turned on for production, add the VPS IP
  152.53.179.190.
- Delete by hand: `docs/build/p9-m2-head.tmp`, `docs/build/p9-m2-tail.tmp`, and
  `workspace/t6-logcheck.ps1` (in the ClaudeLocal project folder).

