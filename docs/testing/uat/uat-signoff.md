# UAT sign-off – Interior Design & Fit-out Platform, first release (p8 M6)

Filled in and signed by the client at the end of the UAT round. Fields in brackets are for you to complete.

> **UAT acceptance = the automated UAT report `40-automated-uat.md`** (client decision 2026-12-24: the team runs every
> test automatically), plus an optional short walk-through by the client. Sections 3–5 below are filled from that report.

## 1. Scope

Phase 1 (first release): client, freelancer (Designer and/or Implementer) and admin on the **web** (Arabic and English), and the
**client mobile app** (Android and iOS). Flow: sign-up/sign-in, project and services, assignment, acceptance, delivery and revisions
(max 3 + extra), hand-over to implementation (double acceptance), chat, notifications, dashboards, search, ratings (admins only), audit.
Not in this release: payments, quotations, organizations, marketplace.

## 2. Environment

| Item | Value |
|---|---|
| Staging web / API | http://localhost:5301 / http://localhost:5300 (local server, database `dsr_staging`) |
| Date of the round | 2026-12-23 (dry run) – 2026-12-27 (automated runs, final) |
| Web browsers | Chromium (Playwright, headless), AR + EN |
| Mobile | Android emulator `Pixel_Test`; iOS 27.3 simulators iPhone 17 Pro, iPhone SE, iPad Pro 11", large text 1.5× (client's Mac, debug builds of the current code) |
| Accounts | `uat-*@dsr.local` (see `01-setup.md`); passwords are not in this document |

## 3. Scripts run (automated, filled from `40-automated-uat.md`)

| Script | Steps | Result |
|---|---|---|
| Admin `13-admin.md` (UAT-AW) | 70 | all automated steps pass; manual-only steps (screen reader, AW-44/45/52) in `40` §4 |
| Freelancer `12-freelancer.md` (UAT-FW) | 60 | all automated steps pass; screen-reader steps manual-only |
| Client web `10-client-web*.md` (UAT-CW) | 125 | all automated steps pass; screen-reader steps and CW-39 (cloud scanner) manual-only |
| Client mobile `11-client-mobile.md` / `b5-mobile-checklist.md`, Android | 81 / 99 | device suites pass, real Google sign-in passes; each remaining check is covered, manual-only or moved (`b5-mobile-checklist.md` §5b) |
| Client mobile, iOS 27.3 | 81 / 99 | device suites pass on 4 setups, real Apple sign-in passes; iOS push moved to p9 M3 |
| Staging checks / smoke | 51 | 41 pass, 0 fail, 10 manual/mobile |
| Web regression B1–B4 | 118 | 118 pass |

Not-run and manual-only items are listed in `40-automated-uat.md` §4 and in §6 below.

## 4. Bugs (from `20-bug-log.md`; UAT-01..17)

| Severity | Found | Fixed and re-tested | Accepted by the client | Open |
|---|---|---|---|---|
| S1 | 1 (UAT-16) | 1 | n/a | 0 |
| S2 | 2 (UAT-07, UAT-15) | 2 | n/a | 0 |
| S3 | 5 (UAT-01, 08, 09, 11, 14) | 5 | – | 0 |
| S4 | 6 (UAT-02, 03, 05, 06, 10, 12) | 6 | – | 0 |

UAT-04, UAT-13 and UAT-17 were test/script issues, not app bugs (closed).

**Exit rule:** there is no open S1 or S2. Every S3/S4 is either fixed and re-tested, or accepted below in writing.

Accepted bugs (id, short text, reason):

| Bug | Text | Accepted by (initials) |
|---|---|---|
| | | |

## 5. Re-test of fixes

| Bug | Re-tested by | Date | Result |
|---|---|---|---|
| UAT-01..10 | automated web suites (QA/TL) | 2026-12-23 / 2026-12-25 | pass |
| UAT-11, UAT-12 | mobile suites, all setups | 2026-12-26 / 2026-12-27 | pass |
| UAT-14 | browser regression 118/118 | 2026-12-27 | pass |
| UAT-15 | real Google sign-in, Pixel_Test | 2026-12-27 | pass |
| UAT-16 | iOS 27.3 suites on 4 setups + real Apple sign-in | 2026-12-27 | pass |

## 6. Known limits (accepted for this release)

- Email, SMS and push are **dev senders** (files in the dev outbox) until real providers exist (change request CR-1).
  Production does not start without real providers.
- The mobile app is tested on the client's Mac (emulator and simulators). The real Google and Apple sign-ins pass.
  Android push passes (p9 M1). iOS push on a real iPhone is checked in p9 M3.
- Manual-only checks (screen readers, airplane mode, two-person live chat, link/unlink of a second provider) can be
  covered by the optional walk-through (`40-automated-uat.md` §4).
- IBM Plex fonts are not bundled in the app yet.
- Checked at the **first cloud deploy**: HSTS, `AllowedHosts`, trusted proxies (`02-staging-checks.md` §5), S3 storage, more than one API instance.
- Privacy policy and terms are drafts for the lawyer; store texts wait for the client's approval; the app name "Masar / مسار" is confirmed (2026-12-23).
- Test data (`uat-*` accounts and projects) is removed before go-live (`01-setup.md` §6).

## 7. Decision

| | |
|---|---|
| ☐ **GO** – the platform is accepted for go-live preparation | ☐ **NO-GO** – more work and another round needed |

Conditions or comments:

________________________________________________________________________

________________________________________________________________________

## 8. Signatures

| Role | Name | Signature | Date |
|---|---|---|---|
| Client | | | |
| Project manager | | | |
