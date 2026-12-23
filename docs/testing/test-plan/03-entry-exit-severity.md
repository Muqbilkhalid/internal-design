# 03 Entry and exit criteria, severity, priority

"Build and tests pass" means the script was run and exited 0 (no CI/CD until go-live, build-plan §2 note).

## 1. Entry and exit criteria per build milestone

| Build | Entry (QA starts when) | Exit (QA accepts when) |
|---|---|---|
| **B0** Foundation | API, web, DB and scripts exist; dev and local staging start from scripts | `check.ps1 -App api` and `-App web` pass; `test.ps1 -App api -Integration` passes; all automated SMK cases pass on dev and staging (`b0-smoke-cases.md`); mobile checklist sent to the client; no open S1/S2; GAP cases (freelancer sign-in) logged and re-planned for B1 |
| **B1** Accounts and catalog | B0 exit; SMS/email providers or fakes ready (Q-3); admin freelancer endpoints deployed | FR-01..FR-21 cases pass on web (+ mobile for client sign-in methods); 403 matrix for every role × admin endpoint; audit rows (AUD-06, AUD-08) verified; smoke + regression of B0 green; no open S1/S2 |
| **B2** Projects and workflow core | B1 exit; workflow table in one place (NFR-12) | FR-22..FR-40 and transitions T-01..T-05, T-19..T-22 pass, every illegal transition refused; history rows per transition (AUD-01..03); concurrency test NFR-18; file scan test; web wizard AR/EN; regression green; no open S1/S2 |
| **B3** Delivery and hand-over | B2 exit | FR-41..FR-52, FR-61..FR-64 pass: 3-round limit, extra rounds, double acceptance, batch approval, ratings visible to admins only; regression green; no open S1/S2 |
| **B4** Chat, notifications, dashboards | B2 + B3 exit | FR-53..FR-60, FR-65..FR-68; N-01..N-22 matrix verified (recipient, channel, language); chat under 3 s (NFR-06); reminders with controlled clock; before UAT: **all FRs implemented**, AR/EN complete (build-plan §4); no open S1/S2 |
| **B5** Hardening and UAT | B4 exit | k6 performance (NFR-06/07); security test OWASP ASVS L2; accessibility audit WCAG 2.1 AA on the main flows; backup/restore drill; full regression on web (Chrome, Edge, Safari, Firefox) + Android + iOS (client runs the manual checklist); UAT sign-off by the client; no open S1, no open S2, S3 accepted by the PM |
| **R1** Release | B5 exit; client go-live approval | QA release sign-off (part 05) = GO; production smoke run after deploy (`smoke.ps1` against production URL, read-only cases only); hypercare 2 weeks: bugs triaged daily |

A milestone can start with known S3/S4 bugs. S1 and S2 always block exit.

## 2. Defect severity (impact on the product)

| Severity | Meaning | Examples (this project) |
|---|---|---|
| **S1 Blocker** | system unusable, data loss or security breach, no workaround | any role can call another role's endpoints (missing 403); freelancer sees a rating or the client's contact details (DA-03, DA-06); migration fails; history rows editable; sign-in impossible for a role; personal data in push |
| **S2 Critical/Major** | a main flow fails or a business rule is broken, workaround is hard | an illegal status transition is accepted; revision limit not enforced; assignment to an ineligible freelancer; client told who was offered (DA-05); wrong recipient of a notification; deactivated user can sign in; whole screen unreadable in RTL |
| **S3 Minor** | a function works with a visible fault, easy workaround | wrong validation message; filter returns the wrong order; a label not translated; counter off by one after refresh; layout glitch on one browser |
| **S4 Trivial** | cosmetic, no effect on use | spacing, icon colour, typo in a log message |

Mapping to the QA agent's report scale: S1 = blocker, S2 = critical (or major when a workaround exists), S3 = major
or minor, S4 = minor.

## 3. Priority (order of fixing) and test priority

| Priority | Meaning | Typical |
|---|---|---|
| P1 | fix now, before anything else in the milestone | S1, or S2 on a smoke/regression case |
| P2 | fix in this milestone | other S2, S3 on a main flow |
| P3 | fix before B5 exit | S3 elsewhere |
| P4 | backlog, PM decides | S4 |

Test case priority uses the same P1..P4: P1 = smoke and regression "must pass every release", P2 = main flows and
authorization, P3 = validation and edge cases, P4 = cosmetic and rare.

## 4. Bug reports and process
- No Jira connected: reports go in `docs/testing/bugs/BUG-<n>.md` with `bugs/index.md` (id, title, severity,
  priority, status, platform, found in build).
- Each report: title, severity, priority, platform and version/build, environment, steps, expected vs actual,
  evidence (output, log lines, screenshot path), requirement (FR-n), status (New → In progress → Fixed → Verified →
  Closed / Reopened).
- Fixed bugs get a regression case. QA verifies the fix on dev, then staging.
- Reports contain no passwords, tokens or personal data.
- Results that QA could not verify (real devices, other browsers) are written "not run", never "pass".
