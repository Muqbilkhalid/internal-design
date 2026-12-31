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
| t6 | Mac: `flutter analyze` + `flutter test` (C-1, m2 tests) | mobile-developer | yes | todo, waits for the Mac |
| t7 | Mac: device checks (C-2, C-3, lock + codeLength screens) | mobile-developer | yes | todo, waits for the Mac |
| t8 | Web phone sign-in + re-auth regression, 4 digits + lockout (C-4) | qa-tester | needs dev-SMS window with t7 | todo |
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
