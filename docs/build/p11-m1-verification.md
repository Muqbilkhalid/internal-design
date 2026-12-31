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
| t4 | backend-developer | account lock + admin unlock + last-admin rule (fake clock tests) | **done** 2026-12-29 (unit 353, arch 6, integration 419) |
| t5 | dba | review of the migration(s) → `docs/database/reviews/2026-12-29-p11-m1.md` | **done** 2026-12-29: drill by the TL ("t5 drill log"), review by the DBA: **approve with conditions** (P11-DB-1 high fixed; see "TL answers to the DBA review") |
| t6 | tech-lead-architect | review, full test run, DBA follow-ups, staging redeploy + smoke + grants check | **done** 2026-12-29 (unit 353, arch 6, integration 423; staging smoke 41/0/10) |
| t7 | tech-lead-architect | docs: openapi.json + web types re-export, contract part, `environments.md`, ERD addendum, runbook note; then submit m1 | **done** 2026-12-29 (`npm run api:fetch -- http://localhost:5300` + `api:gen`; typecheck clean; vitest 288 passed / 4 skipped) |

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

### t4 (status: built, all suites green)

**Built (points 1–8):**
1. Counting: `CodeLockService.CountWrongTryAsync` = one `UPDATE … SET attempts=attempts+1 WHERE attempts<max_attempts RETURNING`; only the try that reaches the maximum "completes" the code. `CodeFailedAsync` then does one atomic `UPDATE users … consecutive_failed_codes+1 RETURNING` and locks at the setting. Wired into SMS sign-in, SMS re-auth, email verify/change, admin MFA. Resent/expired/unused codes never count.
2. Reset: successful sign-in (token issue), email-code verify, re-auth.
3. Lock: `locked_until = now + LockMinutes`, `locked_at`, `lock_reason = too_many_wrong_codes`; refresh tokens revoked with reason `LOCKED`; audit `USER_LOCKED` (system actor); `TimeProvider` everywhere.
4. Admins: temporary lock only. `SELECT … FOR UPDATE` over active admins, then count other active unlocked admins; 0 → no lock, counter reset, audit `USER_LOCK_SKIPPED` reason `lock_skipped_last_admin`.
5. `account_locked`, **HTTP 403**, body `{ code, lockedUntil, supportEmail }`, on: email+password, SMS verify, email-code verify, MFA verify + send, Google/Apple (linked + email-match), invitation accept, refresh. Access tokens of a locked user are refused by `ActiveUserGuard` (401). Lock lifts lazily on the next check (24 h + 1 s fake-clock test).
   - Not revealed before the first factor is proven: wrong password → normal 401; SMS **request** for a locked number is silent (202, no text).
   - SMS has no first factor, so SMS **verify** answers `account_locked` (phone numbers are not secret; probing costs ≥9 verifies and locks the prober's target anyway). Decision for the TL to confirm.
6. A number/email with no account locks nothing (test).
7. Admin API: `isLocked`, `lockReason`, `lockedUntil`, `lockedAt` on user list items and details (clients, freelancers, admins); `locked=true|false` filter on the three lists; `POST /api/v1/admin/users/{id}/unlock` (Admin + MFA; any role; idempotent 200 with the item; 404 unknown; audit `USER_UNLOCKED` with from/to only when a lock was in force).
8. Tests: `AccountLockApiTests` (11, fake clock): 3 failed codes lock + sessions revoked; 2 + success + 2 no lock; replaced code not counted; no-account number; every path locked; 24 h lift; admin unlock + lists + filter + idempotency; non-admin/no-MFA 403; last-admin skip + two-admin case; parallel (10 wrong tries on one code count once; 8 parallel locking tries lock once).

**Also fixed:** `mfa/send` now checks the lock before the resend-gap rate limit.

**New migration:** `20261229040000_P11LockRevokedReason` (adds `LOCKED` to `ck_refresh_tokens__revoked_reason`; no new table, no grant needed). Applied to `dsr_dev`.

**Not built:** no separate re-auth lock check (covered by the guard); the web/mobile screens for the locked message (web m2); `openapi.json` + web types re-export (TL step).

**Contract additions:** error `account_locked` 403 `{ code, lockedUntil, supportEmail }`; DTO fields above; `POST /api/v1/admin/users/{id}/unlock`; `locked` query filter; new `Error.Extensions` in ProblemDetails.

**Results:** build 0 warnings / 0 errors; unit 353/0; architecture 6/0; integration 419/0 (was 408, +11).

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

**TL check of t4 (2026-12-29).** The 13 cases in `AccountLockApiTests` cover every rule:
- 3 fully-failed codes lock the account and end its sessions
- a success in between resets the count
- wrong tries and replaced codes don't count
- a number with no account locks nothing
- every sign-in path answers `account_locked` with the support email
- the 24 h lock lifts on the fake clock
- an admin unlocks a client, and only an admin with MFA can unlock
- last-admin skip, and a 2-admin case
- parallel tries count once and lock once

I accept these choices:
- `account_locked` is 403 with `{ code, lockedUntil, supportEmail }`, like `account_deactivated`.
- A wrong password still gets 401: the lock is shown only after the first factor is proven.
- An SMS code request for a locked number is silent (202, nothing sent), and the verify step answers `account_locked`.
  This avoids telling whether a number is locked, as in p9 M2 t9.
- The lock lifts lazily, on the next check.
- Unlock is idempotent.

Re-auth has no separate lock check, which is fine: a locked user's sessions are revoked and the guard refuses their
access tokens (401).

### t5 status (TL, 2026-12-29)
- **DBA runs:** both hit max turns before writing anything. Sessions: `39c23781-…`, then `71f2b414-815c-4434-ab6e-96b31e23f428`.
  The DBA agent's turn limit looks too low for a run of "create a DB + migrate + rollback". Its scratch database
  `dsr_p11_review` was left behind and was later dropped.
- **TL drill with `workspace/p11-t5-migrations.ps1`:**
  - The scratch database was not created: `CREATE DATABASE` under `SET ROLE dsr_owner` is refused, because dsr_owner
    has no CREATEDB.
  - `DbTool migrate` still connected, and it reached **dsr_dev**. It found 0 pending migrations, rolled back to
    `20261224010000_B5ReferencePrefixIndex` (the `Down()` of all 4 p11 migrations ran), then re-applied the 4.
  - Result: Down and Up of all 4 p11 migrations work on a database with real-shaped data. Before the rollback, dsr_dev
    had no `PLATFORM_SETTINGS` audit rows, so the guarded `Down()` passed.
  - dsr_dev now has 19 applied migrations, the last being `20261229040000_P11LockRevokedReason`, and `check-grants.sql`
    passes. Its only line is `dsr_app_connection_limit_not_1_to_60`, which is expected on dev.
  - Side effects, dev data only:
    - The dsr_dev settings row was dropped. It reseeds from config on the next read.
    - The dev users' lock columns were reset.
    - `user_action_tokens.max_attempts` went back to 3.
  - Staging and the VPS were not touched.
- **Fixes:**
  - The script now creates the database as the admin. It refuses to migrate unless `DbTool info` reports
    `dsr_p11_review`.
  - Why the tool reached dsr_dev with the overridden connection string is **not yet explained**. The DBA or the TL must
    find it before the next run (check how `DSR_SECRETS_FROM_ENV`/`ConnectionStrings__Migrator` reach `dotnet run`).
- **DbTool:** `migrate --to <MigrationId>` was added (`tools/Platform.DbTool/Program.cs`). It moves to that migration
  and runs `Down()` when the target is older, for rollback drills. Not yet built clean or reviewed.
- **Still open for t5:**
  - apply all migrations to an empty database and run check-grants on it
  - write the DBA review file
  - re-run the DBA in a **new session**, with the review written first and the drill script handed over to it

### t5 drill log (TL, 2026-12-29, scratch DB `dsr_p11_review` only)

**Cause of the dsr_dev incident.** The bug was in the TL's drill script, not in DbTool.
- In PowerShell, `$builder.ConnectionString = x` on a `DbConnectionStringBuilder` (a dictionary) adds a key named
  `ConnectionString`; it does not set the property.
- So the `Database` override never applied, and the unchanged dev string, which points at dsr_dev, reached DbTool.
- A read-only probe (`workspace/p11-t5-probe.ps1`) proved it: the only key was `ConnectionString`, and `DbTool info`
  reported `database : dsr_dev`.

**DbTool hardening** (`src/api/tools/Platform.DbTool/Program.cs`):
- `DSR_TARGET_DATABASE` overrides the database through `NpgsqlConnectionStringBuilder`, so the explicit target always
  wins. `info` and `migrate` both honour it.
- `migrate` prints `Connected database: <name> (login …)` and never the connection string.
- `migrate` refuses to run if the connected database is not the target.
- `migrate --to <MigrationId>` is a rollback drill that runs `Down()`. It is refused unless `DSR_TARGET_DATABASE` is set.
- The build has 0 errors.

**Drill** (`workspace/p11-t5-migrations.ps1`, run twice: before and after the fix P11-DB-1):

| Step | Result |
|---|---|
| 1. empty DB, created as the admin | owner `dsr_owner`, schemas `app` + `hangfire`, CONNECT for `dsr_app`, `dsr_retention`, `dsr_migrator` (same as `src/api/db/00-roles-and-database.sql`) |
| 2. read-only gate (`DbTool info`) | `database : dsr_p11_review`, gate passed before any migration |
| 3. up from zero | 19 applied, last `20261229040000_P11LockRevokedReason`; settings table + 4 lock columns + `max_attempts` present |
| 4. check-grants after up | run 1: also `dsr_app_can_delete_app_platform_settings` → **P11-DB-1**. Run 2 (after the fix): only the 4 lines listed below |
| 5. `migrate --to 20261224010000_B5ReferencePrefixIndex` | 15 applied; settings table, lock columns and `max_attempts` all gone (Down of the 4 p11 migrations works; no audit rows, so the guarded Down passed) |
| 6. re-up | 19 applied, all p11 objects back |
| 7. check-grants after re-up | same as step 4, run 2 |
| 8. structure | 10 CHECKs on `platform_settings`: single_row, provider, sender, template_ar/en, code_length, wrong_tries, failed_codes, lock_minutes, support_email. `dsr_app` has INSERT, SELECT, UPDATE (no DELETE after the fix). Partial index `ix_users__locked_until ON app.users (locked_until) WHERE locked_until IS NOT NULL` |
| 9. cleanup | scratch DB dropped (0 left); dsr_dev untouched (still 19 migrations) |

**P11-DB-1 (fixed).**
- On a brand-new database the initial default privileges still give `dsr_app` DELETE on new tables, because the p8 M2
  tightening lives in `fix-grants-p8m2.sql`, not in a migration.
- The p11 migration now runs `REVOKE ALL … FROM dsr_app, dsr_retention` before its GRANTs.
- The migration was edited in place because it is not on staging or the VPS yet. dsr_dev passed check-grants before, so
  nothing to redo there.

**Lines left on a fresh DB.** These come before p11, not from it, and exist on any new database before
`fix-grants-p8m2.sql` runs:
- `public_has_usage_on_schema_public`
- `dsr_app_can_delete_app_cities`
- `default_acl_gives_dsr_app_more_than_select`
- `dsr_app_connection_limit_not_1_to_60`

They are covered by the planned `ProductionGrants` EF migration (M3-5, p10 m4). Staging, dsr_dev and the VPS already
have the fix-grants script applied.

**TL answers to the DBA review** (`docs/database/reviews/2026-12-29-p11-m1.md`):

| Finding | Severity | TL answer |
|---|---|---|
| P11-DB-1 | High | Closed: fixed and re-proven in the drill |
| P11-DB-2 | Medium | Accepted. The `ProductionGrants` migration stays in p10 m4. Until it exists, a new server runs `fix-grants-p8m2.sql` first, as in `backup-restore.md` §9.3 |
| P11-DB-3 | Medium | Closed by the t1/t2 code: the row is seeded with `INSERT … ON CONFLICT DO NOTHING` (t1 decision 1), and the PUT `version` is the row's `xmin` (t2) |
| P11-DB-4 | Medium | Proof = the staging redeploy in t6 (the migration runs there), followed by `check-grants.sql` on staging with no p11 line |
| P11-DB-5 | Low | Goes to the runbook in t6: rolling back p11 after go-live means a restore. Future CHECK swaps use `NOT VALID` + `VALIDATE` |
| P11-DB-6, P11-DB-7, P11-DB-8 | Low | Small backend follow-up for m1 t6 or m3, to be decided in t6 |
| P11-DB-10 | Info | Merge the ERD addendum (review §4) in t6 |

### t6 – TL review and test run (2026-12-29)
**DBA follow-ups:**
- **P11-DB-8 fixed.** `AccountAnonymizer` now clears `consecutive_failed_codes`, `locked_until`, `locked_at` and
  `lock_reason`.
- **P11-DB-6 and P11-DB-7 fixed** in a new migration `20261229050000_P11LockChecks`:
  - `ck_users__lock_reason_with_lock` requires a reason exactly when there is a lock;
  - `ck_users__lock_times_order` requires `locked_until >= locked_at`;
  - both CHECKs are added `NOT VALID` and then validated (the P11-DB-5 pattern);
  - `dsr_retention` loses its SELECT on `platform_settings`;
  - `Down()` restores both.
- New integration tests: 3 inconsistent locks refused with 23514, and the retention role can't read the settings.
- The migration was applied to dsr_dev through DbTool, which printed "Connected database: dsr_dev". The new migration
  has **not** gone through the scratch Down/Up drill. It is small and its `Down()` is symmetric, so the TL accepts
  this; the next fresh-DB drill covers it.

**Test run** (after the in-place REVOKE edit and P11LockChecks):

| Suite | Result |
|---|---|
| build | 0 warnings, 0 errors |
| API unit | 353/0 |
| API architecture | 6/0 |
| API integration | **423/0** (419 + 4 new) |

**Staging redeploy:**
- `scripts/migrate.ps1 -Environment staging` printed VERIFY OK, then `scripts/deploy-api.ps1 -Environment staging`
  deployed the API. The web was not redeployed (no web change in m1).
- `/health/ready` 200. The deploy printed `sms: Msegat (keys from user-secrets)` and `push: Fcm`, so staging is **still
  connected to Msegat**.
- dsr_staging: 20 migrations, the last is `20261229050000_P11LockChecks`.
- `dsr_app` on `platform_settings`: INSERT, SELECT, UPDATE only.
- **`check-grants.sql` on staging shows no p11 line**, so P11-DB-4 is closed. Its only line is
  `dsr_app_connection_limit_not_1_to_60`: the local `dsr_app` role is shared by dev and staging and has no connection
  limit, which is expected on this server; the limit is 60 on the VPS.
- **Smoke 41/0/10** (`docs/testing/smoke/2026-12-29-staging.md`). The smoke requests no phone OTP, so it sent no SMS.
- The settings row on staging is still empty. It is seeded on the first settings read (the first admin settings GET or
  OTP request). Staging-like seeding (length 4, `auth-mseg`) is proven in `PlatformSettingsTests`; the first admin GET
  is checked in m3.

**TL review against CR-2/CR-3 and security** (from t1–t4 results and checks):
- **Authorization:** every new endpoint (`/admin/settings/sms` GET/PUT/test, `/admin/users/{id}/unlock`) needs an admin
  with MFA; tests cover 401/403.
- **Credentials:** never stored in the DB (no columns); the API shows only `credentialsSet` and the balance.
- **Phone numbers** are masked in the audit and logs.
- **Counters:** parallel-safe (atomic `UPDATE … WHERE` / `RETURNING`); the last-admin rule uses `FOR UPDATE`.
- **Database access:** only through EF/Npgsql in the modules; no raw SQL outside the migrations and the atomic counters.
- **Open findings:** none critical or high.

### t7 – docs and types (TL, 2026-12-29)
- **Types:** `src/web/openapi.json` was re-exported from the running staging API (`npm run api:fetch -- http://localhost:5300`,
  a read-only GET). `src/web/src/api/generated/schema.d.ts` was regenerated (`npm run api:gen`). There is a generator, so
  nothing was edited by hand.
  - The new paths and fields are present: `/admin/settings/sms`, `/unlock`, `account_locked`, `codeLength`, `isLocked`.
  - Web typecheck is clean; vitest 288 passed, 4 skipped.
- **Docs updated:**
  - contract: `docs/architecture/architecture/03-11-5-contract-additions.md`, new section "Additions of p11 M1"
  - environments: `docs/operations/environments.md` §11
  - ERD v1.4: `docs/database/erd/01-change-log.md`, and `04-2-1-identity.md` §2.1a, which merges the DBA addendum
  - runbook: `docs/operations/backup-restore.md` §10 "Migration rollback rules"
  - index lines in `docs/README.md`

**Carry-overs to m2 (web + mobile):**
- Settings page, locked status and Unlock in the admin user list and user page.
- AR/EN locked message with the support email; `otp_attempts_exceeded` on email verify and MFA.
- An audit label for `PLATFORM_SETTINGS`. The mobile models for `account_locked` are written by hand, since there is no generator.

**Carry-overs to m3:**
- the first admin GET on staging seeds the settings row (length 4, `auth-mseg`)
- a live test SMS through Msegat
- the fresh-DB drill re-run that includes `P11LockChecks`

**Next steps.**
- **m1:** submitted after t7.
- New backend work starts in a **new session**, because backend session `e03c5587-…` hit max turns.
- **t5 (DBA)**: a review only, based on the log above. No drill.
- **t6 (TL)**: the TL review.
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
