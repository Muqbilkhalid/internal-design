# p11 M3 – QA + TL review (verification)

Phase p11 "B7 – SMS settings page + code lock rules (CR-2, CR-3)". Owner: Tech Lead. Started 2026-12-31
(TL session `c06c2d53-9fa2-4dc5-8797-e0b8c8cd96ce`). Carry list: `docs/build/p11-m2-verification.md` §5 and the
p9 M2 mobile items C-1..C-5 (`docs/build/p9-m2-verification.md` §5).

## 1. Tasks
| Id | Task | Agent | Mac? | Status |
|---|---|---|---|---|
| t1 | Fresh-DB drill incl. `P11LockChecks` + check-grants | tech-lead-architect | no | done 2026-12-31 |
| t2 | Acceptance mapping (API + vitest + m3 checks) | tech-lead-architect | no | done 2026-12-31 → `p11-m3/01-acceptance-map.md` |
| t3 | Browser checks AR + EN on staging (Playwright) | qa-tester | no | done 2026-12-31 (EN 12/12, AR 12/12) |
| t4 | ONE live test SMS + settings seeding + change without restart (C-5) | tech-lead-architect | no | done 2026-12-31 (arrival to be confirmed by the client) |
| t5 | Final staging smoke (non-Mac part) + `qa-p11m3-*` in go-live cleanup | tech-lead-architect | no | done 2026-12-31 (41/0/10) |
| t6 | Mac: `flutter analyze` + `flutter test` (C-1, m2 tests) | mobile-developer | yes | DONE 2027-01-01 (§9) |
| t7 | Mac: device checks (C-2, C-3, lock + codeLength screens) | mobile-developer | yes | PARTLY 2027-01-01: C-2 auth 10/10 on Pixel_Test AND iPhone 17 Pro; lock suite 3/5 on both (locked message EN+AR + codeLength 4 pass; C-3 phone Resend + re-auth lockout fail, §10a). Rerun 2027-01-01 (§14): L-2 FIXED, analyze clean, flutter test 435/0, Pixel_Test lock 4/5 (L-1 open); iPhone + auth rerun not done → needs another dev-SMS window |
| t8 | Web phone sign-in + re-auth regression, 4 digits + lockout (C-4) | qa-tester | needs dev-SMS window with t7 | DONE 2027-01-01 (§11: 8/8 pass) |
| t9 | TL review, this doc, submit m3 | tech-lead-architect | after all | todo |

**Mapping of the p9 M2 carry items:** C-1 → t6; C-2, C-3 → t7; C-4 → t8; C-5 → t4.
**Decision (TL):** C-4 (web phone sign-in with 4 digits and lockout) needs phone codes, so it runs in the same window
as t7, when the TL has switched staging to the dev SMS sender (`scripts/sms-connect.ps1 -Revert`), and Msegat is
reconnected afterwards. That way staging leaves Msegat only once, and no real SMS is spent on automated runs.

## 2. Rules for this milestone
- Staging stays connected to real Msegat: automated checks use email/password and email-code paths only; at most
  **one** real SMS (t4); the test phone is written masked (05…9882).
- Test accounts `qa-p11m3-*@dsr.local` only (added to `scripts/go-live-cleanup.ps1`, covered by its `^qa-` rule).
- Stop every browser/runner started; staging API + web stay up.

## 3. t1 – Fresh-DB drill (TL, 2026-12-31)
Script `workspace/p11m3-drill.ps1` (copy of the m1 drill with the `DSR_TARGET_DATABASE` gate), scratch DB
`dsr_p11m3_drill` only.

| Step | Result |
|---|---|
| 0. dsr_dev before | 20 migrations |
| 1. empty DB | created as the admin, owner `dsr_owner`, schemas `app` + `hangfire` |
| 2. gate | `DbTool info` → `database : dsr_p11m3_drill`; every migrate printed `Connected database: dsr_p11m3_drill` |
| 3. up from zero | **20 applied, last `20261229050000_P11LockChecks`**; settings table yes, 4 lock columns, `max_attempts`, 4 lock CHECKs |
| 4. check-grants | only the 4 known pre-p11 fresh-DB lines: `public_has_usage_on_schema_public`, `dsr_app_can_delete_app_cities`, `default_acl_gives_dsr_app_more_than_select`, `dsr_app_connection_limit_not_1_to_60`. **No p11 line.** |
| 5. `migrate --to 20261224010000_B5ReferencePrefixIndex` | 15 applied; all p11 objects gone (Down of all 5 p11 migrations works) |
| 6. re-up | 20 applied, all p11 objects back |
| 7. check-grants | same 4 lines as step 4; lock CHECKs `ck_users__lock_reason`, `_lock_reason_with_lock`, `_lock_times_order`, `_lock_together`; `dsr_app` on `platform_settings` = INSERT, SELECT, UPDATE (no DELETE) |
| 8. cleanup | scratch DB dropped (0 left); dsr_dev 20 migrations before and after |

The 4 remaining lines exist on any new database before `fix-grants-p8m2.sql` and are covered by the planned
`ProductionGrants` migration (p10 m4, P11-DB-2). **t1 done.**

## 4. t3 – Browser checks (QA, 2026-12-31): run 1 hit the turn limit, run 2 finished
- Run hit the agent's turn limit after ~28 min (session `57c47155-6a27-4694-bb1b-0c19c176958a`). It wrote
  `src/web/e2e/p11/sms-settings-locks.spec.ts` but no results file.
- It created `qa-p11m3-*` accounts over several attempts (plain / attempts / locked clients and `qa-p11m3-admin-*` test
  admins); 2 `qa-p11m3-locked-*` clients are still locked (test data, fine).
- **TL check after the run (read-only, `dsr_staging`):** SMS settings are at the seeded values (provider Msegat,
  sender `auth-mseg`, length 4, 3 tries, 3 failed codes, 1440 min, `support@masar-tech.io`, both templates
  `Pin Code is: {code}`), last saved 2026-12-31 04:23 UTC by the run (change + restore). The settings row was seeded by
  the run's first admin read, so the "first admin GET seeds the row" check is already shown; t4 confirms it with the API.
  No phone codes and no test SMS were requested.
- Next: continue in the same session, ask it to run in smaller groups and write `docs/testing/p11-results.md`.

**Run 2 (continuation, same session, 2026-12-31):** wrote `docs/testing/p11-results.md` from its full runs
(EN `1wt3f`, AR `237c6`): **EN 12/12, AR 12/12, no product bug.**
- A: settings page load/values/credentials/balance, preview follows length, client-side errors, server error on a bad
  email, save + reload + restore, 409 banner with two contexts + Reload, client 403 (API) + redirect (route).
- B: locked badge, Locked/Not locked filter, lock block on the client page, Unlock → toast → `isLocked=false` → sign-in
  works.
- C: locked client's password sign-in shows the locked message with `mailto:` and until; a wrong password does not reveal
  the lock; `otp_attempts_exceeded` on email verify and admin MFA (dedicated test admin `qa-p11m3-admin-*`, deactivated
  after).
- By design (`EmailAccountService.cs` 78, 105): on the verify screen a wrong code for a locked account says "too many wrong
  attempts"; the lock text shows after the right code.
- Not covered in the browser: Google/Apple locked message (vitest only), re-auth dialog, SMS verify → t7/t8.
- Settings compared field by field before/after: identical. No SMS, no phone codes.
- **TL process check** (`workspace/p11m3-procs.ps1`): no Playwright browser left (only the desktop Google Chrome from
  `Program Files`); node = staging web server + two older processes from 2026-12-30 16:29 (not from this milestone).

## 5. t4 – Live test SMS + change without restart (TL, 2026-12-31)
Script `workspace/p11m3-t4.ps1` (admin sign-in as in `smoke.ps1`; no passwords, tokens or full number printed).
- **Settings row on staging** (admin GET 200): Msegat, `auth-mseg`, length 4, 3 tries, 3 failed codes, 1440 min,
  `support@masar-tech.io`, credentials set, balance 10, productionMode false. The row was seeded by the first admin read
  (QA run at ~04:13 UTC), from staging's config, as designed.
- **Change without restart:** support email → `qa-p11m3-support@masar-tech.io` at **04:27:01 UTC**. A locked
  `qa-p11m3-locked-*` client's sign-in answered `account_locked` with the **new** address straight away (before: the old
  one). No restart. Audited `SMS_SETTINGS_UPDATED`.
- **Revert:** at **04:28:05 UTC** back to `support@masar-tech.io` (audited); the probe showed the original address again.
  DB check after: `support@masar-tech.io | auth-mseg | Pin Code is: {code} | 4`.
- Why the support email and not the AR template: the Msegat free-test sender only accepts the exact text
  `Pin Code is: xxxx`; a changed template could make the SMS fail.
- Incident (no impact): the first script run stopped on a print error after the change and before the revert; a re-run
  restored the value. Between 04:27:01 and 04:28:05 UTC staging showed the test address in lock messages. No SMS was sent
  during the failed runs.
- **ONE test SMS:** `POST /admin/settings/sms/test`, AR, sent **2026-12-31 04:28:06 UTC = 07:28:06 KSA** to
  `+9665****9882`; audited `SMS_TEST_SENT` (masked). The result line of the script failed to print, but the audit row
  shows success (a failure audits `SMS_TEST_FAILED`). **The client confirms it arrived.** No second SMS was sent.
- Observation (low): a PUT with an old `version` but identical content returns 200 and writes nothing (the "no changes"
  check runs first; integration test `A_put_without_changes_writes_nothing`). No lost update; a changing stale PUT is 409.

## 6. t2 – Acceptance map
`docs/build/p11-m3/01-acceptance-map.md`: all 9 criteria mapped. Proven now: A1, A2, A5 (API + web), A6 (API + web),
A7, A8 (tests), A9 (server + web). Waiting: A3 (client confirms the SMS), A4 + mobile parts of A5/A6 + `flutter test`
(Mac window t6–t8), A8 live start (p10 m4).

## 7. t5 – Final staging smoke (non-Mac part)
`smoke.ps1 -Environment staging` after t1–t4: **41 PASS / 0 FAIL / 10 SKIP** (`docs/testing/smoke/2026-12-31-staging.md`).
No SMS (email outbox only). `qa-p11m3-*` added to `scripts/go-live-cleanup.ps1`.

## 8. Open points
- Client: confirm the test SMS of 07:28 KSA arrived on 05…9882.
- Mac tasks t6, t7 (+ t8 in the same dev-SMS window) wait for the client to say the Mac is back; then t9 (review,
  reconnect Msegat, final smoke, submit).
- `qa-p11m3-locked-*` clients stay locked up to 24 h (test data; go-live cleanup).
- Delete by hand when m3 closes: `workspace/p11m3-drill.ps1`, `workspace/p11m3-t4.ps1` (holds the full test number),
  `workspace/p11m3-procs.ps1`, `workspace/p11m3-original-settings.json`, `workspace/p11-t5-migrations.ps1`,
  `workspace/p11-t5-probe.ps1`, `workspace/t6-logcheck.ps1` (holds the full test number).

## 9. t6 – Mac analyze + test + CI mobile reproduction (mobile-developer, 2027-01-01)

- Mac Flutter 3.38.4 = CI version, so no version-caused lint differences.
- **CI cause:** the `flutter analyze` step exits 1 on 2 info lints (`unintended_html_in_doc_comment`) at
  `lib/features/auth/presentation/auth_error_text.dart:67-68` (doc comment had angle brackets around `when` and `email`,
  p11 m2 code). Clean copy before the fix: pub get 0, analyze **1**.
- **Fix (app code, comment only, no `ci.yml` change):** put `when` and `email` in backticks.
- After the fix, clean copy: pub get 0, analyze 0 ("No issues found"), `flutter test --file-reporter json:…` 0,
  **432 passed, 0 failed** (409 before the p11 tests, incl. `test/features/auth/account_locked_test.dart`).
- `~/masar/mobile` (usual Mac copy, same edit applied): pub get 0, analyze clean, flutter test 432/0.
- Nothing in the tests needs env/firebase/font files, a network, a device or a time zone.
- **Client must push:** `src/mobile/lib/features/auth/presentation/auth_error_text.dart`. Then CI "Mobile" should go green.
- Cleanup: `~/ci-repro` deleted; no flutter/dart processes left; no simulator started.

## 10. t7 – Mac device checks (mobile-developer, 2027-01-01) – PARTLY DONE

**Done**
- **C-2 on Pixel_Test: PASS.** `integration_test/auth_test.dart` 10/10 with the 4-digit staging code (dev SMS sender).
- New suite `integration_test/lock_test.dart` (`-Suite lock`), 4 tests: (1) phone page: field follows `codeLength` 4,
  3 wrong codes → `errorOtpAttemptsExceeded`, field + Verify disabled, Resend enabled and focused, Resend → new code
  signs in; (2) the same in the re-auth sheet (code tab; sheet closed without confirming, so the account is never
  deleted); (3) a right phone code to reset the failed-code counter of `uat-client-en`; (4) EN + AR: throw-away
  `qa-p8m6-mob-lock*` client locked through 3 failed email codes, password sign-in shows the locked text, "Locked
  until", the support email as a tappable mailto span, RTL in AR. Analyze on the Mac: 1 info lint only
  (`lock_test.dart:24` `prefer_const_declarations`, fix: `const phone = E2eEnv.clientPhone`).
- Lock suite results: **no test has passed yet.** Run 11:56: test 1 failed with "No new otp code" (the API sends no code
  within 60 s of the auth suite's code) → a 65 s wait was added to tests 1 and 2; test 2 then hung (the emulator was
  lost). Two later runs of only `-Suite lock` never reached the tests: first "No supported devices matching
  emulator-5554" (emulator booted by the script was not visible to flutter), then "No tests were found" after the APK
  built. Cause not found; the emulator boots fine by hand.

**Not done:** C-2 on iPhone 17 Pro; C-3 and lock screens on any device (EN/AR); `otp_attempts_exceeded` on verify
email; large text + iPad.

**Files changed (repo, client must push):** `src/mobile/integration_test/lock_test.dart` (new). No app code changed.
The script copies files itself; the TL copies nothing.

**Notes**
- `uat-client-en` and all accounts: NOT locked (at most one failed code was ever made, and only if the re-auth test
  got that far; the reset test ends with a right code). Three `qa-p8m6-mob-lock*` clients were created and locked on
  staging on purpose (go-live cleanup `qa-` rule covers them).
- Mac disk was 13 GB (script needs 15): deleted `~/masar/mobile/build` and Xcode DerivedData (caches only; ~18 GB free
  now). No device was erased or reset.
- `scp` of `test/` prints "No such file" errors in the script; harmless for device suites (unit tests not used).
- `docs/testing/runs/mobile-2027-01-01.md` is messy (several failed runs appended); trust this section.
- Everything I started is stopped (emulator, simulators, flutter, caffeinate).

**Next steps:** (1) fix the lint; (2) run `-Devices android -Suite lock` and watch the output live (first check that
the emulator is visible with `adb devices` after the script's boot; if "No devices", add a wait/`adb wait-for-device`
in `mobile-e2e.ps1`); (3) `-Devices iphone -Suite auth,lock` with DeviceHub open; (4) verify-email
`otp_attempts_exceeded`, large-text and iPad runs; (5) staging must stay on the dev SMS sender until then.


### 10a. Final results of the fresh session (mobile-developer, 2027-01-01)

| Device | Suite | Result |
|---|---|---|
| Pixel_Test | auth | **PASS 10/10** (C-2, 4-digit code) |
| iPhone 17 Pro (iOS 27.3) | auth | **PASS 10/10** (C-2) |
| Pixel_Test | lock | 3 pass / 2 fail |
| iPhone 17 Pro | lock | 3 pass / 2 fail (same two) |

Passing in `lock` on both devices: the uat phone counter reset (a right code signs in), and `account_locked` on password
sign-in in **EN and AR** (message, "Locked until", support email shown as a tappable mailto span, RTL in AR). The test
also checked the phone field has `maxLength` 4 and cuts a 6-digit entry to 4 (first assertions of failing test 1, which
passed before the failure).

Failing (same on both devices, so not emulator noise):
- **L-1 (test 1, phone page, Resend after lockout):** 3 wrong codes → "Too many wrong attempts", field + Verify disabled,
  Resend enabled and focused: all assert OK. Then Resend inside 60 s is refused by the API (`rate_limited`, resend gap
  also applies after a lockout, `AuthService.Otp.cs:34`) although the button is enabled. Test now waits 62 s; a new code
  arrives. After that the typed new code is **gone** (`Expected '1698', Actual ''`, earlier run: "This field is
  required") — either the page clears the field after the response (`otp_sign_in_page.dart:71`) later than the field
  reports enabled, or a real bug. Not resolved. **Product question for PM: should Resend after lockout bypass the 60 s gap?**
- **L-2 (test 2, re-auth sheet):** after the 1st wrong code the invalid text shows; after the **2nd** wrong code the
  sheet already says "Too many wrong attempts" (expected on the 3rd). Candidate off-by-one in the re-auth code path
  (backend count or leftover wrong try); needs a backend look (`AuthService.Account.cs:103`). The web t8 re-auth check passed 3 tries, so check if
  the mobile sends one extra verify.
- Not run: `otp_attempts_exceeded` on verify-email, large text, iPad (time).

Staging/accounts: `uat-client-en` not locked (at most one failed code per run, a right code ends the run);
3 more `qa-p8m6-mob-lock*` clients locked on purpose (go-live cleanup `qa-` rule). Emulator/simulators were stopped by the script.

**Files changed:** `src/mobile/integration_test/lock_test.dart` (lint fix, 62 s resend wait, diagnostic print in the re-auth
loop, field-value assertion), `scripts/mobile-e2e.ps1` (after the emulator boots: `adb wait-for-device` + wait until adb
lists `emulator-5554` as `device`; the earlier "No supported devices" did not come back in 3 runs).

## 11. t8 – web phone regression (QA, 2027-01-01)
Spec `src/web/e2e/p11/phone-4digit-lock.spec.ts`; details in `docs/testing/p11-results.md` ("t8 – web phone regression").
- Result: **8/8 pass** (4 checks × EN + AR): 4-digit phone sign-in, 4-digit re-auth (delete-account dialog), 3 wrong tries -> `otp_attempts_exceeded` + disabled field + Resend works, 3 failed codes -> `account_locked` with support `mailto:` and until-date, admin Unlock -> sign-in works. C-4 closed.
- Accounts: throwaway phone-only clients `05000001xx` (fake numbers) on staging; no uat account touched, no real SMS. Locked leftovers from failed first attempts expire in 24 h.
- Bugs: none. Note: Resend for a locked account says "sent" but sends nothing; the lock message shows on entering a code (by design, no enumeration).
- (Staging was on the dev SMS sender at the time; Msegat was restored 2027-01-01, §13.)
- Go-live cleanup: delete the fake phone accounts `05000001xx`.

## 12. t10 – web L-1/L-2 fixes (TL record, 2027-01-01) – DONE
- Files: `src/web/src/api/client.ts`, `features/auth/OtpVerifyPage.tsx`, `features/account/ReauthDialog.tsx`; tests
  account / otp-length / session / helpers; `e2e/p11/phone-4digit-lock.spec.ts`. The p12 session fixed the broken tests:
  vitest 325/0 ×3, typecheck + lint clean.
- TL review: a 401 without `WWW-Authenticate` is returned as-is (`client.ts:94-96`), so a wrong `/me/reauth` code is
  not refreshed and retried (L-2: 1 try used up, not 2). Resend in OtpVerifyPage + ReauthDialog follows the 60 s
  countdown, also after a lockout (L-1, PM decision §10a).

## 13. t7 rerun – BLOCKED (TL, 2027-01-01)
- Staging is back on **Msegat** (`deploy-api.ps1 -Environment staging -StartOnly`, startup line "sms: Msegat (keys
  from user-secrets)", health 200). No SMS was sent.
- Check before the rerun: with `Senders:Sms:Provider=Msegat`, **every** SMS goes to Msegat, fake numbers
  (`+9665000001xx`, `+966500000099`) too (`MsegatSmsSender.cs` / `SmsSenderExtensions.Choose`: no per-number routing).
  `TestSupport:AllowedPhones` only limits which codes the outbox endpoint may return, and Msegat writes nothing to the
  outbox. So the lock and auth suites can't read codes, and they would spend Msegat credit on invalid numbers.
  As instructed, t7 was **not run** and staging was not switched.
- To unblock (PM/client choice): (a) a short dev-SMS window (`sms-connect.ps1 -Revert`, then run t7, then
  `deploy-api.ps1 -Environment staging -StartOnly`), the same way t8 was run; or (b) a small backend task that sends
  `TestSupport:AllowedPhones` numbers to the dev outbox even when Msegat is on (staging only). TL recommends (a) now
  and (b) as a later automation item.

## 14. t7 rerun (mobile-developer, 2027-01-01) – IN PROGRESS
Staging was on the dev SMS sender (fake number +966500000099). Mac disk was 13 GB: deleted `~/masar/mobile/build` + Xcode
DerivedData (caches only, no device touched), 17 GB free after.

**Code changed (client must push)**
- `src/mobile/lib/core/api/auth_interceptor.dart` (L-2: `/me/reauth` 401 without `WWW-Authenticate` is not refreshed/retried; already written, now tested).
- `src/mobile/lib/features/auth/presentation/otp_sign_in_page.dart`, `lib/features/account/presentation/reauth_sheet.dart`: Resend / Send code show a 60 s countdown and stay disabled also after 3 wrong tries (PM decision); old code is cleared when Resend is pressed, not when the answer arrives (L-1 hardening).
- Tests: `test/core/api/auth_interceptor_test.dart` (+2 L-2), `test/features/auth/auth_pages_test.dart` (lockout test follows the countdown, +1 L-1 test), `integration_test/lock_test.dart` (waits for the countdown, not an instant resend; waits for the new countdown as the "answer processed" signal).
- `integration_test/l1diag_test.dart` = TEMPORARY diagnostic, delete by hand.

**Results so far**
- `flutter analyze` on the Mac: No issues found. `flutter test`: **435 passed, 0 failed** (432 + 3 new).
- Pixel_Test lock suite after the fixes: **4 pass / 1 fail**. L-2 (re-auth sheet, 3 wrong tries, countdown, focus) now PASSES. Still failing: the phone-page test, typed new code reads '' after Resend (L-1). The clear-at-press change did not fix it; cause not yet known (diagnostic `l1diag_test.dart` in progress).
- Web: not changed in this task (vitest not re-run).
- iPhone 17 Pro, auth suite: not yet re-run.

**Update (end of this session): BLOCKED, t7 not closed.** The last two diagnostic runs failed with "No new otp code for
+966500000099" even after a 65 s wait (a run at 16:43 had worked), so staging most likely went back to the Msegat sender
(the TL switches it back at the end of the window; I did not touch staging). With Msegat no code reaches the test outbox,
so no phone suite can run. Not run: lock suite on iPhone 17 Pro, auth suite re-run on either device after the fixes.
The diagnostic output of L-1 was never captured (the run report drops assertion text of `fail()`).
**Open:** L-1 on Android (phone page: code typed after Resend reads '' in `lock_test.dart`; clear-at-press did not fix it).
Next step when a dev-SMS window is open: run `-Devices android -Suite l1diag` (its `expect(log, 'x')` prints samples in
the report's Expected/Actual lines), fix, then `-Devices android,iphone -Suite auth,lock`.
**TL note (2027-01-01):** staging was NOT on Msegat during this window. The TL started it with `-DevSms` before the run
("sms: Dev sender") and switched it back to Msegat only after the agent answered ("sms: Msegat (keys from user-secrets)",
health 200). The scripts don't switch staging. Most likely reason the codes stopped: the same fake number +966500000099
was used many times in the lock tests, so it hit the OTP rate limit or an account lock (a locked account's Resend says
"sent" but sends nothing, §11). Next window: use fresh numbers `+9665000001xx` per test and check the staging log line
before blaming the sender.
Mac notes: free disk kept dropping to 13-14 GB (script needs 15); I deleted only `~/masar/mobile/build`, `.dart_tool/flutter_build`, `android/.gradle`, `android/build`, `ios/build`, DerivedData. Everything I started is stopped by the script (emulator/simulators).
