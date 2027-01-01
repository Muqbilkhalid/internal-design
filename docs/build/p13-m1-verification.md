# p13 M1 verification – test-sender override + Google web sign-in

## t1 backend – test-sender override (CR-5 item 1)

**Setting:** `Sms:AllowFreeTestSenderInProduction` (bool, default `false` in `appsettings.json`; env `Sms__AllowFreeTestSenderInProduction`). Server setting only: no API changes it. Parsed with `bool.TryParse` (trimmed); anything else = false. Helper: `ProductionStartupGuard.TestSenderOverride(IConfiguration)`.

**Behaviour when ON (Production only):**
- `ProductionStartupGuard.Check` accepts sender `auth-mseg`, `Sms:OtpCodeLength` 4–8 and the `Pin Code is: {code}` templates.
- `CheckEffectiveSms` (database values) accepts the same.
- `SmsSettingsAdminService.Validate(r, production, testSenderOverride)`: PUT allows sender `auth-mseg`, 4–5 digit codes and the test text. Provider `Dev`, empty sender, and codes outside 4–8 are still refused. OFF = unchanged (`not_allowed_in_production`).
- Everything else in the guard is unchanged (Msegat required, user name/API key/sender, non-dev providers, TestSupport, scanner, etc.).
- `Program.cs`: `LogWarning` at every API start in Production when ON (no secrets).
- Audit: at API start in Production, `TestSenderOverrideAudit.RecordIfChangedAsync` compares the value with the latest audit row of the two actions and, if different, inserts one row: entity `PLATFORM_SETTINGS`, actor `SYSTEM` (no user), action `SMS_TEST_SENDER_OVERRIDE_ON` / `SMS_TEST_SENDER_OVERRIDE_OFF`, old/new `{"testSenderOverride":bool}`. First start with it off and no row: nothing written. Two instances starting together may both write (accepted). A failure to write is logged and does not stop the API. **No migration** (raw parameterized INSERT/SELECT on `app.audit_log`, same way as `CodeLockService`; `dsr_app` already has the rights).
- `GET /api/v1/admin/settings/sms` now returns `testSenderOverride` (bool; the page can warn). `RuntimeMode` got a second optional field `TestSenderOverride`.

**Files changed**
- `src/api/src/Platform.Persistence/ProductionStartupGuard.cs`
- `src/api/src/Platform.Modules.Notifications/Settings/SmsSettingsAdminService.cs`
- `src/api/src/Platform.Modules.Notifications/Settings/TestSenderOverrideAudit.cs` (new)
- `src/api/src/Platform.Api/Program.cs`, `src/api/src/Platform.Api/appsettings.json`
- `src/api/tests/Platform.UnitTests/TestSenderOverrideTests.cs` (new, 16 tests incl. theory cases)
- `src/api/tests/Platform.IntegrationTests/PlatformSettingsAdminApiTests.cs` (+4 tests: GET flag off, GET flag on + PUT test values accepted in Production, other rules still apply, audit written once per change)
- `docs/architecture/architecture/03-11-5-contract-additions.md` (GET field)

**Tests (2027-01-01):** unit 369 passed / 0 failed (was 353); integration 428 passed / 0 failed (was 424). Build: 0 new warnings.

**Not done in t1:** web page warning for `testSenderOverride`, `.env` / compose passing of `Sms__AllowFreeTestSenderInProduction` (check `infra/vps/compose.yml` forwards it), openapi.json + web types re-export.

## t2 web – override warning on `/admin/settings/sms`

- Contract re-exported from staging (`npm run api:fetch -- http://localhost:5300`, `api:gen`). The diff adds only `testSenderOverride` (boolean, default false) to the SMS settings view in `src/web/openapi.json` and `src/web/src/api/generated/schema.d.ts`. Nothing else changed. `docs/api/openapi.json` already had it (+4 lines).
- `SmsSettingsPage.tsx`: when `testSenderOverride` is true, a warning alert (`data-testid="test-sender-override"`) shows title and body (AR + EN, `locales/*/smsSettings.json`: `testSenderOverrideTitle`, `testSenderOverrideBody`). The "Production mode: … at least 6 digits … not the free-test sender" notice is hidden while the override is on (it would contradict the warning). Hidden when false/missing.
- Client-side form check was already 4–8 digits, so 4-digit codes can be saved; the server decides production rules. No change there.
- Tests (`src/test/sms-settings.test.tsx`, +4): shown when true (and 4-digit field kept, production notice hidden), hidden for false and for missing, Arabic text with `dir=rtl`.
- Results: typecheck clean, lint clean, vitest 323 passed / 4 skipped / 0 failed (27 files; was 319).
- Not done by design: no staging web redeploy, no test SMS sent, no settings changed. Mobile does not show this banner (admin web only).

## t3 infra + runbook – override wiring and Google web client id (TL)

- `infra/vps/compose.yml`: API gets `Sms__AllowFreeTestSenderInProduction` from `SMS_ALLOW_TEST_SENDER` (default
  false) and `Sms__Templates__Otp__AR/EN` from `SMS_OTP_TEMPLATE_AR/EN` (empty = built-in texts); the web build gets
  `VITE_GOOGLE_CLIENT_ID` from `GOOGLE_CLIENT_ID_WEB` (the API already reads the same value as
  `ExternalAuth__GoogleClientIds__0`).
- `src/web/Dockerfile`: `ARG/ENV VITE_GOOGLE_CLIENT_ID` (empty = Google button hidden).
- `infra/vps/.env.example`: `SMS_OTP_TEMPLATE_AR/EN`, `SMS_ALLOW_TEST_SENDER` with the client-only note.
- `infra/vps/lib/common.sh` (`validate_env`, used by `deploy.sh`): `SMS_ALLOW_TEST_SENDER` must be empty/true/false;
  warning when true; in production `auth-mseg` refused unless the switch is on, and then length must be 4 and both
  templates `Pin Code is: {code}`; length 4–8 with the switch, 6–8 without.
- `infra/vps/provider-connect.sh`: `test-sender on` (typed confirmation `ALLOW TEST SENDER`) / `off` (warns if the
  sender is still `auth-mseg`); `msegat` accepts `auth-mseg` only with the switch on and then sets length 4 + the test
  text; `status` shows `MSEGAT_SENDER_IS_TEST` and the switch.
- `infra/vps/host/masar-healthcheck.sh`: summary adds `SMS FREE-TEST SENDER ALLOWED (<mode>)` while on.
- Runbook `docs/operations/vps-runbook/08-step-c-production-mode.md` §3.2a (switch, client steps, way back) and §3.4
  (Google web sign-in, Google Cloud origin clicks).

## t4 TL review (2027-01-01)

Checked: t1 backend, t2 web, t3 infra/runbook against CR-5, the contract and the coding standards.

| # | Severity | Finding | Action |
|---|---|---|---|
| R-1 | – | Switch is a server setting only (no API writes it), strict `true` parsing, default false in `appsettings.json` and compose. Off = rules exactly as before (existing integration test "free-test values refused in Production" still passes). | ok |
| R-2 | – | With the switch on only sender/length (≥4)/test text are relaxed; Msegat, credentials, dev-provider refusal, scanner, TestSupport rules stay. Same in `validate_env` (deploy refuses before the API would crash-loop). | ok |
| R-3 | – | Audit: parameterized SQL (interpolated → parameters), actor SYSTEM, no secrets in old/new values, failure logged by exception type only, no migration needed (`dsr_app` already inserts into `app.audit_log`). | ok |
| R-4 | – | GET `/admin/settings/sms` keeps admin-only authorization; new field `testSenderOverride` in `03-11-5-contract-additions.md`, `docs/api/openapi.json`, `src/web/openapi.json`, `schema.d.ts` (re-exported, only this field changed). | ok |
| R-5 | – | Web banner AR/EN, hidden when false/missing; contradicting "≥6 digits" notice hidden while on (accepted). | ok |
| R-6 | – | Google web: client id is public (not a secret); CSP already allows `accounts.google.com`, COOP `same-origin-allow-popups`; admins still refused by the API; gate cookie covers `/api`. | ok |
| R-7 | low | `provider-connect.sh test-sender off` compares `MSEGAT_SENDER == auth-mseg` case-sensitively (other checks lower-case it). `msegat` always writes it lower-case, so only a hand-edited `.env` could miss the warning; `deploy.sh` still refuses. | accepted, no change |
| R-8 | low | Two API instances starting at the same moment may both write the audit row (documented). Production = 1 API instance. | accepted |
| R-9 | info | Once the API has run in production the database (`app.platform_settings`) wins over `.env` for sender/length/texts; runbook 08 §5 step 2 + §3.2a cover it. | TL checks in step C |

No code changes were needed in t4. No secrets found in the diff.

## Test results (t4, 2027-01-01)

| Suite | Result |
|---|---|
| API unit (`dotnet test tests/Platform.UnitTests`) | 369 passed / 0 failed |
| API integration (`dotnet test tests/Platform.IntegrationTests`) | 428 passed / 0 failed |
| Web typecheck (`npm run typecheck`) | clean |
| Web lint (`npm run lint`) | clean |
| Web vitest (`npx vitest run`) | 323 passed / 4 skipped / 0 failed (27 files) |
| Staging web redeploy (`scripts/deploy-web.ps1 -Environment staging`) | deployed, http://localhost:5301 → 200 |
| Staging API (redeployed with t1) | `/health/ready` 200 |
| Smoke (`scripts/smoke.ps1 -Environment staging`) | **PASS 41 / FAIL 0 / SKIP 10** (`docs/testing/smoke/2027-01-01-staging.md`) |

Staging stays connected to Msegat; no SMS was sent and no settings were changed.

## t5 VPS redeploy in prelaunch (2027-01-01, TL)

Run log: `docs/testing/runs/2027-01-02-p13-t5-vps.md`.

- `git pull` b7805af → **921e4e0**; `GOOGLE_CLIENT_ID_WEB` set in `/opt/masar/.env` (public web id `265671805107-fljo9…`,
  same as staging); `harden.sh --open-web --ignore-ip <team IP>` 2 changes (nftables, new healthcheck), re-run 0.
- Full `deploy.sh`: grants check OK, **7/7 healthy, 921e4e0 live**, still prelaunch behind the gate.
- Client id in the web bundle (`externalProviders-*.js`) and in the API (`ExternalAuth__GoogleClientIds__0`).
- Test-sender switch **off**: `provider-connect.sh status` (`SMS_ALLOW_TEST_SENDER off`), API env false, no warning
  line in `masar-healthcheck`.
- 12 step-B checks all pass (gate 401/200, HSTS 1 day, http→https, robots, LE cert to 2027-03-31, TLS 1.2/1.3 only,
  ports 22/80/443 only, wrong password 401, real client IP in the rate-limit log, status + healthcheck).
- Finding T5-1 (low): kernel update waits for a reboot (healthcheck WARN) → client plans `sudo reboot` before step C.

### t6 – client's real Google sign-in (steps)

Use a normal browser window (Chrome/Edge/Safari) and a **Google account that is not the platform admin** (admins
can't sign in with Google; the Google account becomes, or links to, a **client** account).

1. Open https://design-app.masar-tech.io → the browser login box appears: enter the preview-gate user
   `masar-preview` and its password.
2. The Masar sign-in page opens. Click **Continue with Google / المتابعة باستخدام Google**.
3. In the Google window choose the Google account (if Google shows "app not verified" or refuses the account: the
   OAuth consent screen is still in testing → add that Google account as a test user, see "Client: Google Cloud steps").
4. First time only: the **Complete your profile** page asks for name, language and the terms + privacy tick boxes
   (no SMS or email code: Google counts as a verified email). Save.
5. Expected: you land on the client home (My projects). Open the profile → "Linked sign-in methods" shows Google.
6. Sign out, then sign in again with Google → straight to the home page (no profile page).
7. Tell the PM "Google sign-in OK" — or send a screenshot of any error (with the time, so the TL can read the API log).

Notes: the email "sign-in method added" is not sent in prelaunch (it goes to the server outbox). If the Google
email already belongs to a verified email/password client account, Google links to that account (by design).

## Acceptance against CR-5 (final, after t6)

| CR-5 criterion | Status |
|---|---|
| Override off → production refuses the test sender (tests) | **met** (unit + integration) |
| Override on → production starts, warnings + audit entry appear (tests) | **met** in tests (guard, PUT validation, audit once per change, GET flag); log warning + audit at a real production start: seen in step C |
| `deploy.sh` / `provider-connect.sh` accept it | **met** (VPS t5: deploy.sh accepted the env, `provider-connect.sh status` shows the switch off) |
| Admin page warning AR/EN | **met** (vitest; staging web redeployed) — Arabic text to be reviewed by the client |
| Google sign-in on https://design-app.masar-tech.io behind the gate | **met** (t6, 2027-01-01): client confirmed "Google sign-in OK" on the live site behind the gate |
| All API and web suites pass | **met** (above) |
| VPS stack healthy | **met** (t5: 921e4e0, 7/7, grants OK, 12/12 step-B checks) |

## Client: push list (no commit by the team)

Changed:
- `docs/README.md`
- `docs/api/openapi.json`
- `docs/architecture/architecture/03-11-5-contract-additions.md`
- `docs/operations/vps-runbook/08-step-c-production-mode.md`
- `infra/vps/.env.example`
- `infra/vps/compose.yml`
- `infra/vps/host/masar-healthcheck.sh`
- `infra/vps/lib/common.sh`
- `infra/vps/provider-connect.sh`
- `src/api/src/Platform.Api/Program.cs`
- `src/api/src/Platform.Api/appsettings.json`
- `src/api/src/Platform.Modules.Notifications/Settings/SmsSettingsAdminService.cs`
- `src/api/src/Platform.Persistence/ProductionStartupGuard.cs`
- `src/api/tests/Platform.IntegrationTests/PlatformSettingsAdminApiTests.cs`
- `src/web/Dockerfile`
- `src/web/openapi.json`
- `src/web/src/api/generated/schema.d.ts`
- `src/web/src/features/admin/SmsSettingsPage.tsx`
- `src/web/src/locales/ar/smsSettings.json`
- `src/web/src/locales/en/smsSettings.json`
- `src/web/src/test/sms-settings.test.tsx`

New:
- `docs/build/p13-m1-verification.md`
- `docs/plan/change-requests/CR-5.md`
- `src/api/src/Platform.Modules.Notifications/Settings/TestSenderOverrideAudit.cs`
- `src/api/tests/Platform.UnitTests/TestSenderOverrideTests.cs`

chmod: none new (the 3 changed `.sh` files already have mode 100755 in git; check with
`git ls-files -s infra/vps/provider-connect.sh infra/vps/lib/common.sh infra/vps/host/masar-healthcheck.sh`).

Delete by hand (not in the repo push): `workspace/openapi.before.json`, `workspace/schema.before.ts` (t2 backups).

## Client: Google Cloud steps

Runbook `docs/operations/vps-runbook/08-step-c-production-mode.md` §3.4 "Client clicks in Google Cloud": add
`https://design-app.masar-tech.io` as an **Authorised JavaScript origin** of the existing Web client id (no redirect
URI), save, and check that the OAuth consent screen is published or lists the client's Google account as a test user.
Then say "Google origin added".

## Open items (at submit, 2027-01-01)

All tasks t1–t6 done; every CR-5 acceptance row above is met.

- **Google remembers the user after sign-out** (client doesn't want it): outside p13 → CR-6 / p14 (proposed, not
  approved). No code change in p13.
- T5-1: client reboots the VPS (pending kernel update, `sudo reboot` as khalid) before step C.
- Client reviews the Arabic banner text (`src/web/src/locales/ar/smsSettings.json`, `testSenderOverride*`).
- Real production start with the switch on (log warning + audit row) is first seen in step C (p10 m4 t8).

## Delete by hand

- `workspace/openapi.before.json`, `workspace/schema.before.ts` (t2 backups)
- `workspace/p13t5-outside.sh` (unused t5 helper)
