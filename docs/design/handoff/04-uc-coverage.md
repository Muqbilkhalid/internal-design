<!-- Part 4 of 5 of handoff.md (design/handoff.md). Contents: ../handoff.md -->
## 4. UC-01..UC-25 coverage matrix per role

Source: `docs/analysis/models/use-cases.md` and `flows/03-4-…` §5, re-checked against the screen headings in the four
wireframe files. **n/a** = the role does not take part in that use case (so nothing is missing).
**AR+EN column:** ✔ = every listed screen has Arabic (RTL) and English (LTR) labels in its wireframe; ◆ = at least one
listed screen also has a high-fidelity AR/EN mockup in `screens/*.html`. Verified level: wireframe + 11 mockups. The
per-screen final SVGs (`screens/web|mobile/*.svg`) are not produced yet, so "final screens in both languages" is open (see §5, note N-1).

| UC | Client web | Client mobile | Freelancer web | Admin web | AR+EN |
|---|---|---|---|---|---|
| UC-01 Sign up | AU-02..AU-07, CW-01 | AU-02..AU-07, CM-01, CM-02, CM-16 | n/a (invited, FR-05) | n/a | ✔ |
| UC-02 Sign in | AU-01, AU-04, AU-05, AU-09, AU-10 | AU-01, AU-04, AU-05, AU-09, AU-10, CM-00 | AU-01, AU-09, AU-10, AU-11 | AU-01, AU-08, AU-09, AU-10, AU-11 | ✔ |
| UC-03 Profile / delete account | CW-14, CW-15 | CM-14, CM-15 | FW-09 (no delete) | AW-19 (no delete) | ✔ |
| UC-04 Create and submit project | CW-03, CW-02, CW-04, DLG-05, DLG-06 ◆ | CM-04, CM-03, CM-05, CM-16 | n/a | n/a | ✔ ◆ |
| UC-05 Choose services, link to design | CW-03 (services step), CW-08 ◆ | CM-04, CM-06 | n/a | n/a | ✔ ◆ |
| UC-06 Edit project / add or cancel service | CW-04, CW-05, CW-06, CW-08, CW-09, DLG-03 | CM-05, CM-06, CM-07 | n/a | AW-07 (cancel, DLG-12) | ✔ ◆ |
| UC-07 Assign / reassign | n/a | n/a | FW-03 (offer arrives) | AW-02, AW-05, AW-07, DLG-10 ◆ | ✔ ◆ |
| UC-08 Respond to offer | n/a (sees "waiting", CW-04/09) | n/a (CM-05/07) | FW-02, FW-03, DLG-07 ◆ | AW-07 (view result) | ✔ ◆ |
| UC-09 Ask client for information | n/a | n/a | FW-05, DLG-08 ◆ | AW-07 (view) | ✔ ◆ |
| UC-10 Reply to information request | CW-01, CW-09, DLG-01 | CM-02, CM-07 | FW-05 (sees reply) | AW-07 (view) | ✔ |
| UC-11 Deliver work | n/a (sees result, CW-09) | n/a (CM-07) | FW-05, DLG-09 ◆ | AW-07 (view) | ✔ ◆ |
| UC-12 Review delivery | CW-09, CW-10, DLG-02 ◆ | CM-07, CM-08, DLG-02 sheet ◆ | FW-05 (revision comments) | AW-07 (view) | ✔ ◆ |
| UC-13 Grant extra rounds | CW-09 (counter, message) | CM-07 | FW-05 (counter) | AW-07, DLG-14 | ✔ |
| UC-14 Release after design (System) | CW-04, CW-09 (status change) | CM-05, CM-07 | FW-02, FW-03 (hand-over badge) | AW-02, AW-07 | ✔ ◆ |
| UC-15 Approve hand-over implementer | CW-11, DLG-04 ◆ | CM-09 | FW-05 (waiting banner) | AW-07 | ✔ ◆ |
| UC-16 Hold / resume / cancel | CW-09 (status, notice; client cancel DLG-03) | CM-07 | FW-05 (status, notice) | AW-07, DLG-11, DLG-12, DLG-13 | ✔ |
| UC-17 Chat | CW-07, CW-13 | CM-11, CM-12 | FW-07, FW-08 | AW-08, AW-09, DLG-15 | ✔ |
| UC-18 Rate freelancer | CW-12, CW-01 (card) | CM-10, CM-02 | n/a (OQ-5: no view) | AW-12 (Ratings tab), AW-13, DLG-15 | ✔ |
| UC-19 Manage freelancers | n/a | n/a | FW-09 (read-only roles) | AW-10, AW-11, AW-12, DLG-16 | ✔ |
| UC-20 Catalog and lookups | n/a | n/a | n/a | AW-16, AW-17 | ✔ |
| UC-21 Admins and clients | n/a | n/a | n/a | AW-14, AW-15, DLG-16 | ✔ |
| UC-22 Track, dashboards | CW-01, CW-02, CW-04, CW-09 ◆ | CM-02, CM-03, CM-05, CM-07 ◆ | FW-01, FW-02, FW-04, FW-06 | AW-01, AW-03, AW-04, AW-06, AW-07 ◆ | ✔ ◆ |
| UC-23 Notifications | SH-02, CW-14 | CM-13, CM-14, CM-16 | SH-02, FW-09 | SH-02, AW-19 | ✔ |
| UC-24 Reminders (System) | SH-02 | CM-13 (push) | SH-02 | SH-02, AW-01 (offers > 48 h) | ✔ |
| UC-25 History | CW-09 (timeline, client view) | CM-07 | FW-05 (own view) | AW-07, AW-04*, AW-12*, AW-18 | ✔ |

**Result:** all 25 UCs have screens for every role that takes part. **No UC is uncovered.** Two screens depend on a
missing endpoint (UC-25 `*` project / freelancer history, G4) and the inboxes for UC-17 (G2): the screens exist, the
contract does not yet feed them: see [05](05-gaps-and-questions.md).
