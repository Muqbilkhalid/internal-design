# p8 M6 – UAT on staging: TL verification (t26)

Date 2026-12-27. Reviewer: Tech Lead. Scope: p8 (B5 "Hardening & UAT") milestone M6.

The client changed M6 on 2026-12-24: the team runs every test automatically, and **UAT acceptance = the automated UAT
report** (`docs/testing/uat/40-automated-uat.md`) plus an optional walk-through. Task t6 (the client's own UAT round) was
dropped.

## 1. Delivered against the M6 criteria

| Criterion | Delivered | Evidence |
|---|---|---|
| UAT scripts per role, AR/EN | client web 10a–10d, client mobile 11, freelancer 12, admin 13 (336 steps), all automated where possible | `docs/testing/uat/README.md`, `41-automation-map.md` |
| Staging prepared with demo data | `uat-*@dsr.local` accounts and data, staging test phone, staging-only test-support endpoint for codes | `uat/01-setup.md`, `operations/environments.md` §9a |
| Bugs found, logged and fixed | UAT-01..17: 1 S1, 2 S2, 5 S3 and 6 S4 fixed and re-tested; 3 test-only issues closed; **0 open** | `uat/20-bug-log.md`, `40-automated-uat.md` §3 |
| UAT sign-off document | filled in from the automated report (sections 2–6), ready to sign | `uat/uat-signoff.md` |
| UAT round done, fixes re-tested | the automated round replaces the client round (client decision); every fix re-tested | `40-automated-uat.md` §2, §5 |
| (added 2026-12-24) automate all testing | `scripts/test-all.ps1` (one command, dated reports), `scripts/mobile-e2e.ps1` (Android + iOS on the client's Mac), web UAT Playwright suites, Flutter `integration_test` suites | `docs/testing/runs/` |

## 2. Final evidence (all on staging)

| Suite | Result | Report |
|---|---|---|
| API unit + architecture | 172 + 6 pass | `runs/2026-12-25-t24-part1.md` |
| **API integration** | **326 / 326 pass** (full run 2026-12-27), and `SignInMethodsApiTests` 31/31 after the new audit assertion | this review |
| Web typecheck, lint, vitest | pass (vitest 275, 4 skipped) | `runs/2026-12-25-t24-part1.md` |
| Web UAT suites | 32 / 32 (AR + EN) | `runs/2026-12-25-1857.md` |
| Browser regression B1–B4 | **118 / 118** (AR + EN, Chromium) | `runs/2026-12-27-1405.md` |
| Smoke | 41 / 0 / 10 | `smoke/2026-12-27-staging.md` |
| k6 (staging only) | 18 / 18 thresholds | `runs/2026-12-25-t24-part1.md` |
| Mobile device suites (auth, profile, projects, google_button) | pass on Android `Pixel_Test` and iOS 27.3 iPhone 17 Pro, iPhone SE, iPad portrait, large text; iPad landscape projects pass | `runs/mobile-2026-12-26.md`, `runs/mobile-2026-12-27.md` |
| Real social sign-in | Google (Android, real account) and Apple (iOS 27.3, real Apple ID) accepted by staging | `runs/mobile-2026-12-27.md` |
| Flutter analyze / test | clean / 395 pass | same |
| Mobile checklist (99 checks) | each check covered, manual-only with a reason, or moved | `testing/b5-mobile-checklist.md` §5b |

## 3. Review: email auto-linking of Google/Apple logins (point raised by the Apple run)

During the real Apple run, staging linked the Apple login to the existing Google test client because the emails
matched. Code: `AuthService.External.cs` `ExternalSignInAsync`; `ExternalTokenVerifier.cs` `ToIdentity`.

| Check | Result |
|---|---|
| Links only when the provider says the email is verified | **Yes.** `matchByEmail = EmailVerified && !IsPrivateRelay && Email != null`. `email_verified` is read from the signed token, as a boolean or as the string "true" (Apple sends a string). |
| Never for Apple private relay ("Hide my email") | **Yes.** A relay is flagged by the `is_private_email` claim OR the `@privaterelay.appleid.com` domain, and is matched by Apple id only. The relay address is not stored as the account email. |
| An unverified provider email never links | **Yes.** It creates a separate client without that email (`Google_with_an_unverified_email_never_links…`). |
| Pre-hijack defence | **Yes.** If the matched local account had NOT verified its email, its password is removed, and its sessions and emailed links are ended (`Google_linking_to_an_unverified_password_account_removes_that_password`). |
| Deactivated accounts | refused (`SIGN_IN_FAILED`, `deactivated`) |
| Admins | still need the email MFA code after an email-match link (`CompleteFirstFactorAsync`) |
| Audited | **Yes.** `security_events`: `LOGIN_LINKED` / `SUCCESS` / `email_match` (and `sign_up` for new accounts). **New assertion** added to `Google_with_a_verified_email_links_to_the_existing_verified_account` (`tests/Platform.IntegrationTests/SignInMethodsApiTests.cs`); the class passes 31/31. |
| Spec | FR-03/FR-04 (SRS v1.0) and the 2026-12-20 decision "one linked login per provider". |

**Verdict: safe and as specified. No code change and no client decision needed.**

## 4. Code changed in M6 (for the reviewer of the commit)

- **Mobile app:**
  - `lib/features/auth/presentation/verify_email_page.dart` (UAT-11)
  - `lib/core/realtime/realtime_client.dart` (UAT-12)
  - `lib/core/auth/external_providers.dart` (UAT-15)
  - `ios/Runner/AppDelegate.swift`, `Info.plist`, `Info-Debug.plist` (UAT-16 UIScene)
  - `ios/Runner/Runner.entitlements` + `project.pbxproj` (Sign in with Apple)
- **API:**
  - `Platform.Modules.Identity/Application/AuthService.cs` and `AuthModels.cs` (UAT-14 refresh grace window,
    `Jwt:RefreshReuseGraceSeconds`)
  - `TestSupportEndpoints` (staging-only; production refuses to start with it)
  - `appsettings.Staging/Development.json` (`ExternalAuth` client ids; public values)
- **Web:** the UAT-01..10 fixes (dry run).
- **Tests:**
  - `src/mobile/integration_test/*` (smoke, auth, profile, projects, google_button, apple_button, google_signin,
    apple_signin)
  - web `e2e/uat/*`
  - API integration additions
- **Scripts:**
  - `scripts/test-all.ps1`
  - `scripts/mobile-e2e.ps1` (with the protected-device guard: never erases, resets or recreates devices)
  - `scripts/mobile-analyze-mac.ps1`
  - `scripts/mac/google-picker-tapper.py`
  - `scripts/go-live-cleanup.ps1` notes

Security checks: every new endpoint is authorized or staging-only; no secrets in code or docs (keys and passwords stay in
`%LOCALAPPDATA%\dsr\…`); the Firebase/Apple files are copied to the Mac at build time only, never into the repo.

## 5. Open items (none blocks M6)

1. **The client signs `uat-signoff.md`.**
2. **p9 (B6):** live email/SMS providers; iOS push on a real iPhone (device row, tap in 3 states, no push after
   sign-out) in p9 M3; re-check iOS push after the UIScene change.
3. **Later automation (A-1..A-3):** a staging seed helper and device suites for delivery, hand-over and chat (logic is
   already covered by widget, API and web tests).
4. **Maintenance:** move to google_sign_in 7.x / google_sign_in_ios ≥ 6.3, which has real UIScene support (5.9.0 works
   today through the deprecated `keyWindow`).
5. **Mac:** Xcode 27 replaced Simulator.app with **DeviceHub.app**. Open it before an `apple_signin` run. The Mac needs
   ≥ 15 GB free for runs.
6. **Before commit:** copy `pubspec.lock` back from the Mac (the script does this). Delete the 2 machine-specific
   Android files by hand (`b5-mobile-mac.md`).
7. **Go-live cleanup** (`scripts/go-live-cleanup.ps1`):
   - `qa-p8m6-*`, `qa-p8m6-mob-*`
   - the one staging client created by the real Google/Apple sign-in
   - `uat-*` accounts (cleanup rule still to be confirmed by the client)

## 6. Delete by hand (temporary files, not part of the deliverable)

- `workspace/t27-phone.ps1`, `workspace/t27-otp.ps1`
- `workspace/tail-staging.ps1`
- `workspace/a3.png`, `workspace/g1.png` (simulator screenshots, no personal data)
- `workspace/t8-*.ps1`, `workspace/s2.png`, `workspace/s3.png`, `workspace/s4.png` (p9 M1 session)
- `docs/testing/runs/2026-12-25-1856.md` (empty report)
- `src/web/e2e/uat/t14-probe*.spec.ts`
- `scripts/tmp-dbg.ps1`, `scripts/uat-seed.mjs`, `scripts/test-s3-minio.ps1`, `workspace/gen-push.cjs` (if still
  there)
- `workspace/*.log` files from the mobile runs (`m26-*.log`, `m27-*.log`, `browser-run.log`)

(`workspace/` = `C:\Users\khaled\Desktop\Claude Agents SDK\ClaudeLocalApi\projects\designer-service-requests\workspace`.)

## 7. Verdict

M6 meets its criteria under the client's 2026-12-24 decision. Every automated suite passes, there are no open bugs,
email auto-linking is reviewed and safe, and the sign-off form is ready. **Submitted for the PM's review.**
