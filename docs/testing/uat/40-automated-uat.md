# Automated UAT report – Masar / مسار, first release (p8 M6)

**Final, 2026-12-27.** By the client's decision (2026-12-24) the team runs every UAT test automatically. **UAT acceptance =
this report**, plus an optional short walk-through by the client. The sign-off form is `uat-signoff.md`.

## Ready for client acceptance

- **Every automated check passes on staging:** web (all 3 roles, AR + EN), API, smoke, load, security, accessibility,
  backup, and the mobile app on Android and iOS 27.3 on all device setups. The real Google and Apple sign-ins pass too.
- **17 issues were found (UAT-01..17). None is open.** One S1 (UAT-16, a launch crash on iOS 27) was found and fixed.
- The few checks that need a person, or a provider not set up yet, are listed in §4, each with how it is covered.
- **The team recommends that the client signs `uat-signoff.md`.** Go-live still depends on phase B6 (real email/SMS
  providers, iOS push on a real iPhone), which is tracked separately (CR-1, p9).

## 1. How it was tested

- **Environment:** staging on the project server (API `:5300`, web `:5301`) with its own database. Test accounts are
  `uat-*@dsr.local` and throw-away `qa-*` accounts. Email and SMS codes go to a test outbox (no real email/SMS
  provider yet).
- **One command:** `scripts/test-all.ps1` runs every suite in order and writes a dated report in `docs/testing/runs/`.
- **Web:** Playwright in Chromium (headless). Every check runs in **Arabic (RTL) and English**.
- **Mobile:** Flutter `integration_test` suites (`scripts/mobile-e2e.ps1`) on the client's Mac, against the same
  staging:
  - Android emulator `Pixel_Test`.
  - iOS 27.3 simulators: iPhone 17 Pro, iPhone SE, iPad Pro 11", and large text 1.5×.
- **Load tests:** k6, staging only (never production).

## 2. Summary

| Area | What | Result | Source |
|---|---|---|---|
| Client – web | UAT script 10a–10d (CW-01..125) | **Pass** (all automated steps) | `runs/2026-12-25-1857.md` |
| Freelancer – web | UAT script 12 (FW-01..60) | **Pass** | same run |
| Admin – web | UAT script 13 (AW-01..70) | **Pass** | same run |
| Web UAT suites total | 14 spec files × AR + EN | **32 / 32 pass** | same run, `41-automation-map.md` |
| Web regression B1–B4 | 17 spec files × AR + EN | **118 / 118 pass** (after the UAT-14 fix) | `runs/2026-12-27-1405.md` |
| Web unit tests, typecheck, lint | vitest 275 (4 skipped), tsc, eslint | **Pass** | `runs/2026-12-25-t24-part1.md` |
| API unit + architecture | 172 + 6 | **Pass** | same |
| API integration | 326 tests | **326 / 326 pass** (full run 2026-12-27, t26); +1 audit assertion for email linking (class 31/31) | `build/p8-m6-verification.md` |
| Smoke on staging | 51 checks | **41 pass, 0 fail, 10 manual/mobile** | `smoke/2026-12-27-staging.md` |
| Load (k6, staging) | main API flows, 100 users | **18 / 18 thresholds met**; p95 < 1.6 s (NFR-06) | `runs/2026-12-25-t24-part1.md`, `b5-performance.md` |
| Security (B5 M3) | OWASP ASVS L2 self-assessment, dependency scan, auth/upload/rate-limit checks | **0 critical, 0 high open**; SEC-03/04/10 fixed; SEC-05 (password minimum 8) accepted by the client | `b5-security.md` |
| Accessibility (B5 M4) | WCAG 2.1 AA audit, axe, keyboard, zoom, AR + EN | **axe 0 violations** | `b5-a11y.md` |
| Backup / restore (B5 M2) | staging restore drill | **Pass**, restore 7.7 s | `operations/backup-restore.md` |
| Mobile – all setups | auth (9), profile (4), projects (2), Google button (1) | **Pass on all 5 setups + iPad landscape** (§5) | `runs/mobile-2026-12-26.md`, `runs/mobile-2026-12-27.md` |
| Mobile – real social sign-in | Google (real account) on Android, Apple (real Apple ID) on iOS 27.3 | **Pass**: staging accepted both tokens, Home shown | `runs/mobile-2026-12-27.md` |
| Mobile – unit/widget | `flutter analyze`, `flutter test` | **Clean, 395 / 395** | same |
| Mobile checklist (99 checks) | mapped to automation (t21) | every check is covered, manual-only with a reason, or moved (§4) | `b5-mobile-checklist.md` §5a–5b |

### 2a. API integration after the UAT-14 change

Full run after the session-renewal change (2026-12-25): 325 / 326. The 1 failure was test-only: a dashboard count test
expected exactly +1 while other tests ran at the same time on the shared test database. It now expects "at least
+1". **Final full run 2026-12-27: 326 / 326 pass.** No app code was involved.

## 3. Bugs found and their status

All bugs found by the automated UAT and the dry run. Severity: S1 blocker … S4 cosmetic. Details: `20-bug-log.md`.

| Id | Where | What | Sev | Status |
|---|---|---|---|---|
| UAT-01 | Admin web | Unknown status in the queue filter link showed a raw text key | S3 | Fixed, verified |
| UAT-02 | Admin web | Client/freelancer status shown as a code instead of words | S4 | Fixed, verified |
| UAT-03 | Admin web | No clear message that a client can't become a freelancer | S4 | Fixed, verified |
| UAT-04 | – | Script problem, not an app bug | – | Closed |
| UAT-05 | Client web | Empty "Deliveries" card shown next to a delivery | S4 | Fixed, verified |
| UAT-06 | Web | Used invitation link: now says "already used – please sign in" | S4 | Fixed, verified |
| UAT-07 | Freelancer web | Reassigned freelancer got "not found" instead of read-only rounds | **S2** | Fixed, verified |
| UAT-08 | Client web | New project wizard: picking a service could un-select another | S3 | Fixed, verified |
| UAT-09 | Client web | Uploading two reference files listed only one | S3 | Fixed, verified |
| UAT-10 | Freelancer web | Admin's reassign reason visible to the replaced freelancer | S4 | Fixed, verified |
| UAT-11 | Mobile | Verify email: after a wrong code the next code was not taken | S3 | Fixed, verified on all setups |
| UAT-12 | Mobile | Late live-connection error after sign-out (no user impact) | S4 | Fixed, verified |
| UAT-13 | Mobile tests | A test could not tap a dropdown item on small phones (test only, app fine) | – | Closed |
| UAT-14 | Web (all roles) | Reload or a second tab could sign the user out (session renewal race) | S3 | Fixed (30 s grace window); browser 118/118 |
| UAT-15 | Mobile | Every real Google sign-in failed ("nonce mismatch") | **S2** | Fixed (app sends no nonce for Google); real sign-in passes |
| UAT-16 | Mobile iOS | App crashed at launch on iOS 27 (new UIScene requirement) | **S1** | Fixed (UIScene setup); all iOS 27.3 suites + real Apple sign-in pass |
| UAT-17 | Mobile tests | Google-button test didn't see Google's sheet on iOS 27 (test only, sheet opens) | – | Closed (test fixed) |

**Open bugs: none.**

## 4. Not automated (manual-only or moved) and why

| What | Why it is not automated | How it is covered |
|---|---|---|
| Screen readers (NVDA on web: CW-120, CW-122..125, FW-55..59, AW-69/70; VoiceOver/TalkBack on mobile) | needs a person listening | axe + keyboard checks automated; optional check in the walk-through |
| Visual judgement (look, Arabic wording, layout taste) | a matter of taste, not pass/fail | client walk-through; Arabic labels approved by the client earlier |
| Real email and SMS delivery | no email provider or Msegat account yet | codes and links checked in the test outbox; live check in **p9 (B6)** |
| Push on iOS (device row, tap in 3 states, no push after sign-out) | a simulator gets no APNs token | Android real push passed (p9 M1); iOS **→ p9 M3** on a real iPhone |
| Mobile: airplane mode / API stopped (B1-MOB-11, -21, B2-MOB-06, -11, -31, B3-MOB-04/-08, B4-MOB-04) | network loss can't be set from a test | error-message mapping in widget tests; optional walk-through |
| Mobile: link/unlink a second provider (B1-MOB-19), open a link/file outside the app (B3-MOB-06/07), live chat between two people | needs a second real account / leaves the app / two people | server rules in API integration; chat in the web suite; optional walk-through |
| Mobile: B3/B4 screens driven on a device (delivery, hand-over, chat) | needs a seed helper to set service states (A-1..A-3, about half a day) | widget tests (`flutter test`) + API integration + web suite cover the same rules |
| AW-44 (two admins edit at once), AW-45 (offer older than 48 h), AW-52 | need two people / a fake clock / no screen action | API tests (version check, reminder rule) |
| CW-39 / B2-MOB-14 (infected file upload) | the local scanner is a test stub; ClamAV runs in the cloud | API test with the stub; re-check on the cloud server at go-live |
| Fonts (IBM Plex) | not bundled yet | recorded only |

## 5. Mobile app: final results

| Setup | Auth (9) | Profile (4) | Projects (2) | Google button | Other |
|---|---|---|---|---|---|
| Android `Pixel_Test` | pass | pass | pass | pass | **real Google sign-in: pass** |
| iPhone 17 Pro, iOS 27.3 | pass | pass | pass | pass | Apple button: pass; **real Apple sign-in: pass** |
| iPhone SE, iOS 27.3 | pass | pass | pass | pass | |
| iPad Pro 11" portrait, iOS 27.3 | pass | pass | pass | pass | |
| Large text 1.5×, iOS 27.3 | pass | pass | pass | pass | |
| iPad landscape (iOS 26.2, 2026-12-26) | – | – | pass | – | |

Notes:
- The Mac moved to Xcode 27 / iOS 27.3 on 2026-12-27. All iOS results above are on iOS 27.3, after UAT-16 was fixed.
- Staging matched the Apple login to an existing account (the Google test client, same email). TL review (t26):
  this is intended (FR-03/04) and safe. It links only when the provider marks the email verified, never for an Apple
  private-relay address, and it is audited (`LOGIN_LINKED`, `email_match`). See `build/p8-m6-verification.md` §3.
- Go-live cleanup: the one staging client created by the real Google sign-in is listed in
  `scripts/go-live-cleanup.ps1`.

## 6. What the client is asked to do

1. Read this report. Optionally do a short walk-through (about 15 min): web on staging, and one phone for the
   manual-only items in §4.
2. **Sign `uat-signoff.md`.**
3. For go-live (phase B6): provide the email provider and Msegat account, and use a real iPhone for the iOS push check
   (p9 M3).
