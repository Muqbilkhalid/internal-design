# p11 M1 – Backend + DB: SMS settings and code lock rules – verification

Phase p11 "B7 – SMS settings page + code lock rules" (CR-2 `docs/plan/change-requests/CR-2.md`, CR-3 `CR-3.md`),
approved by the client 2026-12-29. Owner: Tech Lead. Reuse notes: `docs/build/p9-m2-verification.md` §5.

## 1. Scope (m1)
- Settings in the DB (single row), admin-only API, validation, audit, applied without restart, email to admins on change:
  provider (Msegat only), sender name, AR/EN templates with `{code}`, code length 4–8, wrong tries per code (3),
  failed codes before lock (3), lock duration (24 h), support email (`support@masar-tech.io`).
- 3 wrong tries for every code: SMS sign-in + re-auth, email verification, email change, admin email MFA (atomic counters).
- Lock: N fully-failed codes in a row → account locked for the set duration with reason + time; success resets;
  unused/expired/resent codes don't count; no account = no lock; admin early unlock (clients too), audited;
  admins temp-lock only, last active admin never locked; error code with support email.
- Guard: production requires credentials and code length ≥ 6. Credentials never in the DB or the API (only set yes/no + balance).
- Migration GRANTs to `dsr_app` and passes `infra/db/check-grants.sql`.

## 2. Tasks
| Task | Owner | What | Status |
|---|---|---|---|
| t1 | backend-developer | schema + migration (settings row, user lock columns, GRANTs) + DB-backed `ISmsSettings` with cache/invalidation | **done** 2026-12-29 (unit 348, arch 6, integration 360) |
| t2 | backend-developer | admin settings API get/update/test-send, audit, email to admins, guard | **done** 2026-12-29 (unit 353, arch 6, integration 395) |
| t3 | backend-developer | 3 wrong tries for every code type (atomic) | **done** 2026-12-29 (unit 353, arch 6, integration 408) |
| t4 | backend-developer | account lock + admin unlock + last-admin rule (fake clock tests) | todo |
| t5 | dba | review of the migration(s) → `docs/database/reviews/2026-12-29-p11-m1.md` | todo |
| t6 | tech-lead-architect | review, full test run, openapi + contract + environments doc, submit | todo |

## 3. Progress
_(Each task appends a short section here: files, tests, results.)_

### t1 – Schema, migration, DB-backed settings (backend, 2026-12-29)
**Migration** `20261229010000_P11PlatformSettingsAndLocks` (`Platform.Persistence/Migrations`, raw SQL like the others, Down() written):
- Table `app.platform_settings`: single row (`id smallint` PK, `CHECK (id = 1)`), `sms_provider` (Msegat|Dev), `sms_sender_name` (≤30), `otp_template_ar/en` (contain `{code}`, ≤500), `otp_code_length` 4–8, `wrong_tries_per_code` 1–10 (3), `failed_codes_before_lock` 1–10 (3), `lock_minutes` 1–43200 (1440), `support_email` (default support@masar-tech.io), `updated_at`, `updated_by` (FK users), xmin as concurrency token. No credential columns.
- `app.users` + `consecutive_failed_codes` (int, 0), `locked_until`, `lock_reason` (≤100), `locked_at` (all-or-none CHECK locked_until/locked_at) + partial index `ix_users__locked_until`. `AppUser` has the 4 properties (not used yet: t4).
- Grants: `dsr_app` SELECT/INSERT/UPDATE on `platform_settings` (no DELETE), `dsr_retention` SELECT. `users` already had UPDATE. `infra/db/check-grants.sql` got 2 checks (dsr_app cannot delete / can write the table). On dev (`dsr_dev`): migration applied, check-grants prints only `dsr_app_connection_limit_not_1_to_60` (dev role has no limit; unchanged and unrelated). Not run on a brand-new empty database (only on dev after the 15 earlier migrations).
- `DbTool verify` and `scripts/smoke.ps1` expect 55 tables now (was 54).

**Code**
- `Platform.SharedKernel/SecuritySettings.cs`: `SecuritySettingsSnapshot` (wrong tries, failed codes before lock, lock minutes, support email), `ISecuritySettings`, `ISettingsCache.Invalidate()`.
- `Platform.Modules.Notifications/Settings/`: `PlatformSettings` entity + configuration; `DbPlatformSettings` implements `ISmsSettings`, `ISecuritySettings`, `ISettingsCache`; `SettingsRules` (same rules as the CHECKs; used on read, and by the admin update in t2).
- `Program.cs`: one singleton `DbPlatformSettings` registered for the three interfaces (replaces `ConfigSmsSettings`, which stays as the config reader/seed). In Production, after build, `ProductionStartupGuard.CheckEffectiveSms` checks the effective values (provider Msegat, sender not empty / not `auth-mseg`, length 6–8, no free-test text); the existing config checks are unchanged.

**Decisions**
1. Seed = first read, not the migration (a migration cannot see staging's configuration): `INSERT … ON CONFLICT DO NOTHING` from the normalized configuration, so staging gets length 4 / `Pin Code is: {code}` / `auth-mseg`, dev and tests get 6 and the default texts. After that the database wins; the configuration is only the fallback.
2. One class + one snapshot read for SMS and security (a sibling interface `ISecuritySettings`, same cached row). `OtpMaxAttempts` in the SMS snapshot and `WrongTriesPerCode` in the security snapshot are the same column (t3 uses it for email and MFA codes).
3. Singleton safe for the Msegat typed client: every load opens its own scope (`IServiceScopeFactory`), a semaphore stops parallel loads, cache = explicit `Invalidate()` (generation counter) plus a 60 s expiry for a second instance; a failed load is retried after 10 s.
4. A missing/bad row or a database error logs (names only) and serves the configuration / safe defaults; it never fails a send.
5. The config sender/length/template checks stay in `Check()`, so the config must still carry a valid sender in Production; to revisit when the settings page is the only place (t5/t6).

**Tests**: unit 348/0 (was 331; +`PlatformSettingsUnitTests`: rules, DB-failure fallback, bad-config fallback, effective guard), architecture 6/0, integration 360/0 (was 340; +`PlatformSettingsTests`: staging-like seed length 4, dev seed 6, database wins over later config, Invalidate + expiry with a manual clock, 14 CHECK refusals, second row refused, `dsr_app` cannot DELETE but can UPDATE, user lock columns). Two existing tests now set the row first (`PlatformSettingsDb.SetAsync`): `Sms_codes_follow_the_configured_length…` and the Msegat sender test. `dotnet build` 0 warnings, 0 errors. No process left running.

**TL check of t1 (2026-12-29).** Migration read: single-row CHECK, value CHECKs match the client's rules, GRANT
SELECT/INSERT/UPDATE to `dsr_app` (no DELETE), SELECT to `dsr_retention`, no credential columns. TL accepts
seed-on-first-read and the 60 s cache expiry: on the same instance `Invalidate()` makes an update apply at once; a
second instance (not used: prod = 1 API instance) picks it up within 60 s.

### t2 – Admin settings API (backend, 2026-12-29)
**Files**: `Platform.Api/Controllers/AdminSettingsController.cs` (`AdminSmsSettingsController`), `Platform.Modules.Notifications/Settings/SmsSettingsAdminService.cs` (service, DTOs, `SmsTestLimiter`, `RuntimeMode`), migration `20261229020000_P11AuditPlatformSettings` (audit CHECK accepts entity type `PLATFORM_SETTINGS`; Down fails by design if such audit rows exist, the log is append-only), `AuditEntityTypes.PlatformSettings`, `ApiProblems` (`concurrency_conflict` → 409), `Program.cs` registrations. Tests: `PlatformSettingsAdminApiTests` (35 cases incl. theories), `SmsSettingsAdminServiceTests` (unit).

**Behaviour**
- All three endpoints use the Admin policy (role Admin + `amr` mfa): anonymous 401, client or admin without MFA 403.
- GET returns every field + `credentialsSet` (true only when Msegat user name and key are both in config/secrets; values never read out) + `balance`/`balanceError` (provider call capped at 4 s; no balance provider = `not_configured`).
- PUT is a full replace guarded by `version` (the row's xmin). `SmsSettingsAdminService.Validate` returns per-field rule codes. A PUT that changes nothing writes nothing (no audit, no version bump, no email). On a change: one transaction with the row and the audit row (`SMS_SETTINGS_UPDATED`, before/after of the **changed fields only**, entity id fixed `00000000-0000-0000-0000-000000000011`), then `ISettingsCache.Invalidate()` (next OTP request already returns the new `codeLength`; proven in a test), then an email (`sms-settings-changed`, AR/EN by each admin's language, field names only) to every active admin; email failures are logged and never undo the save.
- Production (`RuntimeMode(true)`, set from the environment in `Program.cs`): refuses provider Dev, sender empty or `auth-mseg`, the free-test text in either template, code length < 6 (`not_allowed_in_production`). Development/Staging accept them.
- Test send: phone normalized with `SaudiMobile` (05… or +9665…), dummy code of the current length, current AR/EN template, template name `sms-settings-test`; max 5 per admin per hour (`Sms:TestSendPerHour`, in memory, one API instance; other admins unaffected); audit `SMS_TEST_SENT` / `SMS_TEST_FAILED` with `numberMasked` (`+9665****5678`) only; the log line is masked too. A provider refusal maps to 422 `sms_test_failed` with `errors.reason` = the `SmsFailureReason` in snake case.
- Tests use the capturing sender or fakes; nothing real was sent; staging untouched.

**Guard decision (t1 point 5)**: `ProductionStartupGuard.Check()` keeps requiring Msegat user name, API key, a sender, length 6–8 and non-free-test texts **in configuration**, plus the effective (database) check from t1. Reason: on the very first Production start the row is seeded from configuration, so the config must be valid then, and nobody could reach the settings page to repair a bad seed because the API would not be running. After the first start the page owns the values; the config copies only need to stay valid (not equal). Credentials stay secrets-only. To drop the config sender/length/text rules later, add a startup path that reads the row first (needs the DB) — not done.

**Contract (for web m2)**
`GET /api/v1/admin/settings/sms` → 200
```
{ provider: "Msegat"|"Dev", senderName, otpTemplateAr, otpTemplateEn, otpCodeLength (4-8), wrongTriesPerCode (1-10),
  failedCodesBeforeLock (1-10), lockMinutes (1-43200), supportEmail, updatedAt, updatedBy (guid|null), updatedByName (string|null),
  version (uint), credentialsSet (bool), balance (number|null), balanceError (null | "not_configured" | "timeout" | "unavailable" | "invalid_login" | "insufficient_balance" | "ip_not_allowed" | other SmsFailureReason in snake_case),
  productionMode (bool) }
```
`PUT /api/v1/admin/settings/sms` body = same editable fields (`provider … supportEmail`) + `version` from the GET → 200 with the new view (new `version`); 400 `validation_failed` with `errors: { field: [ruleCode] }`; 409 `concurrency_conflict` (reload the form).
Field rule codes: `required`, `too_long` (sender > 30, template > 500, email > 254), `must_contain_code` (templates need `{code}`), `out_of_range`, `invalid_value` (provider), `invalid_email`, `not_allowed_in_production` (only when `productionMode`). Fields: `provider, senderName, otpTemplateAr, otpTemplateEn, otpCodeLength, wrongTriesPerCode, failedCodesBeforeLock, lockMinutes, supportEmail, version`. Strings are trimmed for provider/sender/email; templates are saved as typed. `{minutes}` is optional in a template.
`POST /api/v1/admin/settings/sms/test` body `{ phone, language: "AR"|"EN" }` → 200 `{ toMasked, language, codeLength }`; 400 `validation_failed` `errors.phone = ["invalid_saudi_mobile"]`; 429 `rate_limited` (5/hour per admin); 422 `sms_test_failed` `errors.reason = [snake_case reason]`.
Audit log: entity type `PLATFORM_SETTINGS`, actions `SMS_SETTINGS_UPDATED`, `SMS_TEST_SENT`, `SMS_TEST_FAILED` (the admin audit page may need a label for the new entity type). openapi.json / web types are not re-exported yet (TL step).

**Results**: `dotnet build` 0 warnings, 0 errors; unit 353/0 (t1: 348), architecture 6/0, integration 395/0 (t1: 360). Migration applied on `dsr_dev` (DbTool verify OK, 55 tables). No process left running.

### t3 – 3 wrong tries for every code type (backend, 2026-12-29)
**Files**: migration `20261229030000_P11TokenMaxAttempts` (`user_action_tokens.max_attempts smallint NOT NULL DEFAULT 3`, CHECK 1–10; no new grant needed, `dsr_app` already has INSERT/UPDATE on the table), `UserActionToken.MaxAttempts`, `ActionTokenService.Add(…, maxAttempts)`, `EmailAccountService` (`AddVerificationAsync`, atomic `RegisterWrongTryAsync`, `AttemptsExceeded`), `AuthService.Mfa.cs` (`AddMfaRowAsync`, atomic counter), `AuthService.cs` (+`ISecuritySettings`), `OtpRequest.MaxAttempts` default 3. Tests: `CodeTriesApiTests` (13 cases), 3 old tests updated.

**Behaviour (all four code types)**
- Max tries are read from `ISecuritySettings.WrongTriesPerCode` (database, default 3) **when the code is created** and stored on the row (`otp_requests.max_attempts` / `user_action_tokens.max_attempts`), so a settings change affects new codes only (tested with 2).
- Counting is the same atomic pattern everywhere: `UPDATE … SET attempts = attempts + 1 WHERE id = @id AND attempts < max_attempts`, then a read-back; 0 rows updated = already used up. Eight parallel wrong tries leave exactly 3 attempts for SMS sign-in, SMS re-auth, email verification and admin MFA.
- Answers: wrong try 1 and 2 keep their old answer (SMS sign-in and email/MFA 422 `invalid_or_expired_code`, re-auth 401 `unauthenticated`); the try that uses the last attempt, and every later try even with the right code, answer 400 `otp_attempts_exceeded` and are not counted further. Under a parallel burst a racing try may already see the used-up counter and answer "exceeded" instead of "wrong" (at most 2 plain wrong answers, the rest exceeded).
- Audit (`security_events.failure_reason`) when a code fails completely: `bad_code_locked` (SMS sign-in), `reauth_bad_code_locked`, `email_verify_bad_code_locked` (event `EMAIL_VERIFICATION_FAILED`), `mfa_bad_code_locked` (event `MFA_FAILED`). The four places carry a `p11 t4` comment: this is where the user's failed-codes-in-a-row counter goes up. No account lock yet.
- "Email change": the only email-code path is the unverified-sign-up correction (`ChangeUnverifiedEmailAsync`), which issues a normal verification code, so it is covered by the email-verification rule. There is no separate profile email-change code in the code base.
- Retired: `AuthOptions.CodeMaxAttempts` (email codes, was 5) and `AuthOptions.OtpMaxAttempts` (was 5, MFA/SMS): nothing reads them any more, the database setting is the only source (`Sms:OtpMaxAttempts` stays as the seed/fallback of the first row). Codes already issued before the migration get `max_attempts = 3` (default); a verification code with 3 or more earlier wrong tries is dead, which is the intended rule.

**Contract change (for web/mobile)**: `POST /api/v1/auth/verify-email` (code form) and `POST /api/v1/auth/mfa/verify` can now answer **400 `otp_attempts_exceeded`** (like the phone code: show "too many wrong tries, request a new code" and offer resend). `/me/reauth` already did. Max tries are 3 by default instead of 5; no field changed.

**Results**: build 0 warnings/0 errors; unit 353/0, architecture 6/0, integration 408/0 (t2: 395). Migration applied on `dsr_dev` (verify OK). Updated tests: `Admin_second_factor_code_dies_after_five_wrong_tries…` (now 3), `…still_allows_two_wrong_tries…`, `The_six_digit_code_verifies_and_five_wrong_codes_burn_the_token` (now 3 tries; method name left unchanged). No process left running.

## 4. Left / open points
**TL check of t2–t3 (2026-12-29).**
- I accept the guard choice (t2 decision 2). The config must stay valid because the first production start seeds the
  row from it. After that the page owns the values, and the effective DB check still runs at startup.
- I accept the in-memory test-send limit (5 per admin per hour), because prod runs one API instance. It must be revisited
  if a second instance is added.
- Email change: I confirmed that no separate profile email-change code exists. The controllers only have
  `verify-email/change-email`, which issues a normal verification code. That code is covered by the email-verification
  rule, so CR-3's "email change" is met.
- Password reset is a link token, not a typed code, so it is outside CR-3.

**Next step: t4** (account lock + admin unlock + last-admin rule), run in the same backend session
`e03c5587-aa37-45fd-bc8c-34fbe9bf7d58`. It counts failed codes at the four `p11 t4` markers that t3 left. After t4 come
t5 (DBA) and t6.

- **t5 (DBA)** reviews **3 migrations**:
  - `20261229010000_P11PlatformSettingsAndLocks`
  - `20261229020000_P11AuditPlatformSettings`: its `Down()` fails by design once audit rows exist
  - `20261229030000_P11TokenMaxAttempts`

  The DBA must also apply all migrations on a **brand-new empty DB** and run `Down()` once. So far they have only run
  on top of `dsr_dev`. On dev, `check-grants.sql` reports `dsr_app_connection_limit_not_1_to_60`. That is expected,
  because the dev role has no connection limit; it is not a p11 issue.
- **t6:**
  - re-export `openapi.json` and the web types
  - write audit label `PLATFORM_SETTINGS` for the web (m2)
  - put the new error codes `concurrency_conflict` (409), `sms_test_failed` (422), and `otp_attempts_exceeded` on
    `verify-email` and `mfa/verify` into the contract part
- **For m2:** web and mobile must handle `otp_attempts_exceeded` on email verification and admin MFA (show the message,
  offer resend).
- Staging not redeployed (migration not yet there). Redeploy + smoke in t6; the first read seeds from staging's
  config (length 4, `auth-mseg`). Staging stays on real Msegat; automated phone-OTP runs need `sms-connect.ps1 -Revert` first.
- `scripts/smoke.ps1` / `DbTool verify` now expect 55 tables; smoke not re-run yet (t6).
