# 05 QA release sign-off for R1

Written as `docs/testing/release-<version>.md` (for example `release-1.0.md`) at the end of B5 and refreshed after the
production deploy. The decision is a recommendation to the Tech Lead and PM; the client gives the go-live approval.

## 1. Checklist (all must be "yes" for GO)

| # | Item | Evidence |
|---|---|---|
| 1 | Every FR-01..FR-71 has at least one executed case; coverage table in the report shows no gap | `test-cases.md`, part 04 |
| 2 | Every use case UC-01..UC-25 has a passing journey | part 04 |
| 3 | `check.ps1 -Integration` passes on the release commit (api, web, mobile) | script output |
| 4 | Full regression passed on staging (web: Chrome, Edge, Safari, Firefox; Android 8+; iOS 15+) | `regression/<date>.md`, manual checklist results from the client |
| 5 | Authorization matrix: every role × every endpoint, 401/403 verified (NFR-02) | API test report |
| 6 | Notification matrix N-01..N-22 verified (recipient, channel, language, no personal data in push) | B4 report |
| 7 | Arabic content approved by the client (OQ-11); AR/EN and RTL checked on every screen | client approval + checklist |
| 8 | Performance (NFR-06/07) and security (ASVS L2) tests passed; accessibility audit done | B5 reports |
| 9 | Backup and restore drill done, counts equal (NFR-08) | operations report |
| 10 | Client UAT sign-off on staging | client's signed note |
| 11 | No open S1 or S2 bugs; every open S3/S4 listed with the PM's decision | `bugs/index.md` |
| 12 | Production smoke plan ready (`smoke.ps1`, read-only) and hypercare plan agreed | b0-smoke-cases.md, release report |
| 13 | Known limitations listed and accepted by the client | report §6 |

## 2. Report template

```markdown
# Release test report and sign-off: <version>

Date · build/commit · environment · prepared by QA Tester

## 1. Summary
GO / NO-GO (one line with the main reason)

## 2. Scope tested
Phases and milestones B0..B5, platforms and versions actually run (list "not run" items).

## 3. Coverage against requirements
| Area | FRs | Cases | Passed | Failed | Not run |

## 4. Results by level
Unit / integration / API / web e2e / mobile / manual / non-functional: counts and links.

## 5. Open bugs by severity
| Severity | Open | IDs | Decision |
S1 / S2 / S3 / S4

## 6. Known limitations
(each with the requirement, impact, and who accepted it)

## 7. Risks and conditions
(e.g. real SMS provider not tested; hypercare checks)

## 8. Sign-off
| Role | Name | Decision | Date |
QA Tester | | GO / NO-GO | |
Tech Lead | | | |
PM | | | |
Client (go-live approval) | | | |
```

## 3. Decision rule
**GO** if checklist items 1–13 are "yes". **NO-GO** if any S1/S2 is open, any item is "no", or a platform in NFR-09
is "not run" without the client's written acceptance. **GO with conditions** is allowed only for S3/S4 bugs and
documented limitations, never for security or data-protection items (NFR-13).
