<!-- Part 3 of 3 of flows.md (design/flows.md). Contents: ../flows.md -->
## 4. Action buttons per status (from `allowedActions`)
For layout only: the server decides what is shown. ★ marks the primary button.

| Status | Client | Freelancer | Admin |
|---|---|---|---|
| WAITING_FOR_DESIGN | Cancel | — | Cancel, Unlink design |
| SUBMITTED | Cancel | — | ★ Assign, Cancel |
| PENDING_ACCEPTANCE | Cancel | ★ Accept, Decline | Reassign, Cancel |
| PENDING_CLIENT_APPROVAL | ★ Approve implementer, Decline, Cancel | — | Reassign, Cancel |
| IN_PROGRESS | — | ★ Deliver, Ask client | Hold, Reassign, Cancel |
| AWAITING_CLIENT | ★ Reply | — | Hold, Reassign, Cancel |
| DELIVERED | ★ Accept, Request changes | — | Hold, Reassign, Cancel, Grant rounds |
| REVISION | — | ★ Re-deliver, Ask client | Hold, Reassign, Cancel, Grant rounds |
| ON_HOLD | — | — | ★ Resume, Reassign, Cancel |
| COMPLETED | ★ Rate (if not rated) | — | — |
| CANCELLED | — | — | — |

---

## 5. Traceability: UC-01..UC-25 → flows and screens
| UC | Name | Flow(s) | Client web | Client mobile | Freelancer web | Admin web |
|---|---|---|---|---|---|---|
| UC-01 | Sign up | FL-01 | AU-02..AU-07, CW-01 | AU-02..AU-07, CM-01, CM-02 | — | — |
| UC-02 | Sign in | FL-02 | AU-01, AU-04, AU-05, AU-09, AU-10 | AU-01, AU-04, AU-05, AU-09 | AU-01, AU-09..AU-11 | AU-01, AU-08, AU-11 |
| UC-03 | Manage profile / delete account | FL-14 | CW-14, CW-15 | CM-14, CM-15 | FW-09 | AW-19 |
| UC-04 | Create and submit project | FL-03 | CW-03, CW-02, CW-04 | CM-04, CM-16 | — | — |
| UC-05 | Choose services and link to design | FL-03 (step 6), FL-04 | CW-03 services step, CW-08 | CM-04, CM-06 | — | — |
| UC-06 | Edit project / add or cancel service | FL-04 | CW-04..CW-06, CW-08, DLG-03 | CM-05, CM-06 | — | — |
| UC-07 | Assign / reassign freelancer | FL-05 | — | — | — | AW-02, AW-05, AW-07, DLG-10 |
| UC-08 | Respond to offer | FL-06 | — | — | FW-02, FW-03, DLG-07 | — |
| UC-09 | Ask client for information | FL-07 | — | — | FW-05, DLG-08 | — |
| UC-10 | Reply to information request | FL-07 | CW-01, CW-09, DLG-01 | CM-02, CM-07 | — | — |
| UC-11 | Deliver work | FL-08 | — | — | FW-05, DLG-09 | — |
| UC-12 | Review delivery | FL-08 | CW-09, CW-10, DLG-02 | CM-07, CM-08 | — | AW-07 (view) |
| UC-13 | Grant extra revision rounds | FL-08, FL-10 | CW-09 (counter) | CM-07 | FW-05 (counter) | AW-07, DLG-14 |
| UC-14 | Release implementation after design (System) | FL-09 | CW-04 (status changes) | CM-05 | FW-02, FW-03 (hand-over offer) | AW-02 (queue), AW-07 |
| UC-15 | Approve hand-over implementer | FL-09 | CW-11, DLG-04 | CM-09 | FW-05 (waiting banner) | AW-07 |
| UC-16 | Hold / resume / cancel service | FL-10 | CW-09 (status, notice) | CM-07 | FW-05 (status, notice) | AW-07, DLG-11..DLG-13 |
| UC-17 | Chat on project | FL-11 | CW-07, CW-13 | CM-11, CM-12 | FW-07, FW-08 | AW-08, AW-09, DLG-15 |
| UC-18 | Rate freelancer | FL-12 | CW-12, CW-01 | CM-10, CM-02 | — (no view, OQ-5) | AW-12, AW-13, DLG-15 |
| UC-19 | Manage freelancers | FL-15 | — | — | — | AW-10..AW-12, DLG-16 |
| UC-20 | Manage catalog and lookups | FL-16 | — | — | — | AW-16, AW-17 |
| UC-21 | Manage admins and clients | FL-17 | — | — | — | AW-14, AW-15 |
| UC-22 | Track projects and dashboards | FL-18 | CW-01, CW-02, CW-04, CW-09 | CM-02, CM-03, CM-05, CM-07 | FW-01, FW-02, FW-04, FW-06 | AW-01, AW-03, AW-04, AW-06, AW-07 |
| UC-23 | Receive notifications | FL-13 | SH-02, CW-14 | CM-13, CM-14, CM-16 | SH-02, FW-09 | SH-02 |
| UC-24 | Send reminders (System) | FL-13, FL-06, FL-07, FL-08, FL-09 | SH-02 | CM-13 | SH-02 | SH-02, AW-01 (offers > 48 h) |
| UC-25 | Record history | FL-18 (timeline) | CW-09 | CM-07 | FW-05 | AW-07, AW-12, AW-18 |

All 25 use cases map to at least one flow and to screens for every role that takes part in them.

---

## 6. Design decisions and open questions for tech-lead-architect

**Decisions (UX, easy to change)**
1. **Client status labels** are friendlier than the technical names (§2.6). Freelancers and admins see the technical names.
2. **Who the client sees during PENDING_ACCEPTANCE:** the client sees "Waiting for confirmation" **without** the freelancer's name until the freelancer accepts. The hand-over case is different, because the client must see the name at PENDING_CLIENT_APPROVAL. → The backend DTO should hide `currentFreelancer` from the client in PENDING_ACCEPTANCE.
3. **Questions and replies** (T-11/T-12) are shown on the service page and in its timeline, not in the project chat.
4. **Wizard:** 7 steps, a server-side draft from step 1, autosave on each step. The email-verification block sits at the submit step and does not stop the client from starting (FR-01).
5. **The client cannot unlink** a design (BR-19). The cancel dialog warns that linked implementation services are cancelled too, and links to the chat.
6. **Mobile has the Messages tab and web has `/client/messages`.** Both are an inbox across projects, while chat stays per project.
7. **Account deletion** asks the user to sign in again before the final confirmation.

**Open questions (assumed answer in brackets; I am not waiting on them)**
- Q-UX-1: Does SRS N-20 ("Rating received" → freelancer) get removed now that OQ-5 makes ratings admin-only? *(Assumed: yes, admins only.)*
- Q-UX-2: May the client see the offered freelancer's name before acceptance? *(Assumed: no, see decision 2.)*
- Q-UX-3: In the hand-over approval, should the client see anything beyond the name and the delivered design, for example a short bio? *(Assumed: name + bio + "Designed your project", with no rating.)*
- Q-UX-4: Do the deep-link route shapes for the Flutter app (`app://projects/{id}/services/{sid}`) suit the mobile developer? Push payloads carry only ids (architecture §7).
- Q-UX-5: Should admin global search cover project and service references plus client and freelancer names? *(Assumed: yes, for references and names.)*
