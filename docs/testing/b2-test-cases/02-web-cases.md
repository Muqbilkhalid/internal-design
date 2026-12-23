# B2 test cases, part 2: web (B2-WEB-01..44, Arabic and English)

Back to [b2-test-cases.md](../b2-test-cases.md). Routes are those in `docs/build/p5-m3-verification.md` §1: client `/client/projects`,
`/client/projects/new`, `/client/projects/:id/wizard/1..7`, `/client/projects/:id`, `/client/projects/:id/services/:sid`; admin `/admin/queue`,
`/admin/services/:sid`; freelancer `/freelancer/offers`, `/freelancer/offers/:sid`, `/freelancer/work(/:sid)`, `/freelancer/projects(/:pid)`.
Env: **D** dev `:5180`, **S** staging `:5301`. Every case runs in **AR (RTL)** and **EN (LTR)**; the second language is not a separate case.
Test data prefix `qa-p5m5-` (see the contents page); never write a password into a spec or a file.

**Mode:** **B** = real browser (Chrome headless on this server; Edge, Firefox, Safari go to `manual-checklist.md` as "not run"); **H** = HTTP level
(API call or Vitest, no visual judgement). **Automated by** names the flow in `src/web/e2e/`:

| Flow | Spec and test title | Run with |
|---|---|---|
| **C1** | `b2-client.spec.ts` "wizard: draft with an upload, save, reopen, finish and submit" | `npm run e2e:b2:client` |
| **C2** | `b2-client.spec.ts` "list, project page, service page and timeline; the offered freelancer stays hidden" | same |
| **C3** | `b2-client.spec.ts` "add a service to the ACTIVE project" | same |
| **C4** | `b2-client.spec.ts` "cancel a SUBMITTED service, then a design with a waiting implementation (linkedAction cancel)" | same |
| **C5** | `b2-client.spec.ts` "409: acting on a stale page shows the conflict text and reloads" | same |
| **A1** | `b2-admin.spec.ts` "queue, candidates, assign, reassign, hold, resume" | `npm run e2e:b2:admin` |
| **A2** | `b2-admin.spec.ts` "cancel a design with a waiting implementation (unlink them) and unlink-design" | same |
| **F1** | `b2-freelancer.spec.ts` "offers list, offer detail, decline with a reason, accept another offer, My work and Projects" | `npm run e2e:b2:freelancer` |
| **F2** | `b2-freelancer.spec.ts` "409: accepting an offer that was reassigned meanwhile" | same |

"Manual" = no spec covers the case: the QA Tester adds a short Playwright test in `e2e/b2-qa.spec.ts` in M5 where marked **add**, or runs it by hand and records it.
Run one spec at a time (a command stops after 2 minutes by default). Result before execution: not run.

## 1. Client: list and wizard (FR-22..FR-26)

| ID | P | Ref | Mode | Case: steps | Expected | Automated by | Env |
|---|---|---|---|---|---|---|---|
| B2-WEB-01 | P1 | FR-22 | B | Client signs in, opens `/client/projects` with no projects | Empty state with a "New project" button; heading and button in the page language; RTL mirrored in AR | C2 (partly), add | D,S |
| B2-WEB-02 | P1 | FR-22 | B | Click New project: step 1 (property type, city, district, area, floors); Next with the title empty | Draft saved on Next (appears in the list); empty title refused with a message under the field; focus goes to the field | C1 | D,S |
| B2-WEB-03 | P1 | FR-22 | B | Steps 2-4: add 2 spaces (type, area), needs text, budget from > to | Spaces added and removable; budget from > to refused with a field message; numbers use Western digits in AR | C1 (partly), add for the budget error | D,S |
| B2-WEB-04 | P1 | FR-26 | B | Step 5: upload a PNG (via the file input); add an `https://` link; try `http://` | PNG listed with name and size; https link listed; http link refused | C1 (PNG), add (links) | D,S |
| B2-WEB-05 | P1 | FR-26 | B | Step 5: upload an `.exe`, then `qa-eicar.txt`, then a 51 MB file | Each refused with its own message (type, infected, too large); nothing listed; wizard keeps working | manual (EICAR, size); add for `.exe` | D |
| B2-WEB-06 | P1 | FR-22 | B | Step 6: pick a design and an implementation service | Both shown; an implementation that needs a design asks for a link to the design in the list or an own-design file; Next blocked with a message when neither | C1 (partly), add | D,S |
| B2-WEB-07 | P1 | FR-23 | B | Step 7 review then Submit | Project becomes ACTIVE; services SUBMITTED (WAITING_FOR_DESIGN for the linked implementation); the client lands on the list (decision: not the project page, open point M3) | C1 | D,S |
| B2-WEB-08 | P1 | FR-22 | B | "Save and exit" mid-wizard; list shows the draft "Draft, continue"; reopen | Saved values are shown again; wizard resumes | C1 | D,S |
| B2-WEB-09 | P1 | FR-23 | B | Submit with property type, city, area or requirements missing (draft saved by API) | Client returns to the step with the field marked; project stays DRAFT | manual, add | D |
| B2-WEB-10 | P2 | FR-22 | B | Delete a draft from the list: Cancel then Confirm in the dialog | Cancel keeps it; Confirm removes it; ACTIVE projects have no delete action | manual, add | D,S |
| B2-WEB-11 | P2 | FR-22 | B | List tabs / status filter (All, Draft, Active, Completed, Cancelled), search by reference, paging with 25+ projects | Tabs filter; search finds the reference; pager changes the page; counts correct | C2 (rows, badges), manual (paging) | D |
| B2-WEB-12 | P1 | NFR | B | Wizard with the network cut (Playwright `context.setOffline(true)`) on Next, then restore | Network error message with retry, input kept; Next works after restoring; no duplicate draft is created | add | D |
| B2-WEB-13 | P2 | NFR | B | Double-click Next and Submit quickly | One request effect (idempotency key); one project, one history set | add (check API counts) | D |
| B2-WEB-14 | P2 | NFR | B | Browser back/forward and page reload in the middle of a step | Draft reloads from the server; no blank page; URL step number matches content | manual | D |

## 2. Client: project page, service page, timeline, add service (FR-27, FR-32, FR-35, BR-28)

| ID | P | Ref | Mode | Case: steps | Expected | Automated by | Env |
|---|---|---|---|---|---|---|---|
| B2-WEB-15 | P1 | FR-32 | B | Open an ACTIVE project: details, services with status badges, references, history | Badges use the AR/EN labels (the 12 service and 4 project statuses); "Submitted" first in the history; no assignment rows | C2 | D,S |
| B2-WEB-16 | P1 | FR-27 | B | "Add a service" on an ACTIVE project: pick one, confirm | Dialog asks for confirmation (it is submitted at once); the service appears as Submitted after reload; already requested service disabled | C3 | D,S |
| B2-WEB-17 | P2 | FR-27 | B | Add a service whose catalog entry needs a design (implementation): link to the project's design | Accepted; status WAITING_FOR_DESIGN; no "own design" upload in the dialog (known gap, M3 open points) | add | D |
| B2-WEB-18 | P1 | BR-28 | B | Admin assigns a service (API); client reloads project page, service page, history | Status "Waiting for the freelancer to accept"; the freelancer's name appears **nowhere** (page text and API JSON) | C2 | D,S |
| B2-WEB-19 | P1 | BR-28 | B | Freelancer accepts; client reloads | Freelancer card shows the name and work role; status In progress | C2 (partly), add | D |
| B2-WEB-20 | P1 | BR-28 | B | Freelancer declines; client reloads | Status back to Submitted; no mention of the decline anywhere on the pages | add | D |
| B2-WEB-21 | P1 | FR-35 | B | Service page: revisions "0 of 3", linked design, history with who/when/from/to, reason on cancelled rows | Dates in the page language, Western digits; time order; reasons shown | C2, C4 | D,S |
| B2-WEB-22 | P1 | T-19 | B | Cancel a SUBMITTED service: reason of 9 chars, then 10 chars | 9 refused with a message under the field; 10 accepted; status Cancelled; project page updates | C4 | D,S |
| B2-WEB-23 | P1 | BR-19 | B | Cancel a design that has a waiting implementation | Dialog warns and offers "Cancel all"; the client has **no** "unlink" choice; both services Cancelled | C4 | D,S |
| B2-WEB-24 | P1 | OQ-10 | B | After the freelancer accepted (IN_PROGRESS), open the service page | No cancel button (server allows only before work starts); if the page was stale, cancelling shows the 409 text and reloads | C5 (stale), add (no button) | D,S |
| B2-WEB-25 | P1 | NFR | B | Two tabs open on the same service; cancel in tab 1; act in tab 2 | Tab 2 shows the conflict message, reloads, shows the new status; no raw error code | C5 | D,S |
| B2-WEB-26 | P1 | BR-17 | B | Client 2 opens a URL of client 1's project and service | Not-found page (404), no data leaked | add | D,S |
| B2-WEB-27 | P1 | BR-17 | B | Signed-out user opens `/client/projects`; freelancer opens `/client/projects`; client opens `/admin/queue` | Redirect to sign-in; role pages refuse (redirect or forbidden page), nothing rendered | add | D,S |

## 3. Admin: queue, assign, reassign, hold, resume, cancel, unlink (FR-30, FR-31, T-03, T-17..T-22)

| ID | P | Ref | Mode | Case: steps | Expected | Automated by | Env |
|---|---|---|---|---|---|---|---|
| B2-WEB-28 | P1 | FR-30 | B | Admin signs in (password then the MFA code from the dev outbox), opens `/admin/queue`; search by the service reference | Row found; status badge; the 48 h flag shown for an offer older than 48 h (backdate in `dsr_dev`); paging works | A1 (search), add (flag) | D,S |
| B2-WEB-29 | P1 | FR-31 | B | Open the service: candidates list | Eligible freelancers listed (both seeded candidates); an ineligible freelancer not listed; a city warning shown where coverage differs | A1 | D,S |
| B2-WEB-30 | P1 | T-03 | B | Assign a candidate | Status Pending acceptance; the page shows the freelancer (admins see names); history row | A1 | D,S |
| B2-WEB-31 | P1 | T-21 | B | Reassign with a reason of 9, then 10 chars | 9 refused; 10 accepted; offer goes to the new freelancer; same freelancer not offered in the list | A1 | D,S |
| B2-WEB-32 | P1 | T-17/18 | B | Hold (reason required), then Resume | ON_HOLD then back to the previous status; buttons change with the status | A1 | D,S |
| B2-WEB-33 | P1 | T-20, T-22 | B | Cancel a design with a waiting implementation, choose "unlink them"; also use "Unlink design" on another | Design Cancelled; implementation Submitted and back in the queue; reasons required | A2 | D,S |
| B2-WEB-34 | P2 | T-20 | B | Admin cancels an IN_PROGRESS service | Cancelled with reason (the client's own cancel is not allowed here); history row | add | D |
| B2-WEB-35 | P1 | NFR | B | Admin acts on a stale page (service changed elsewhere) | Conflict text, page reloads | add (same pattern as C5) | D |
| B2-WEB-36 | P2 | UX | B | Admin queue on a 360 px wide viewport and on tablet width | Table readable or turns into cards; actions reachable; no horizontal page scroll | manual | D |

## 4. Freelancer: offers, decline, accept, my work, projects (FR-33, FR-34, T-04, T-05)

| ID | P | Ref | Mode | Case: steps | Expected | Automated by | Env |
|---|---|---|---|---|---|---|---|
| B2-WEB-37 | P1 | FR-33 | B | Freelancer opens `/freelancer/offers` and an offer | List with the brief; detail shows the brief (project, spaces, budget, city) **without** the client's e-mail or mobile; the 48 h reminder badge only when due | F1 | D,S |
| B2-WEB-38 | P1 | T-05 | B | Decline with a reason of 9 chars, then 10 chars | 9 refused; 10 accepted; offer disappears; service back in the admin queue | F1 | D,S |
| B2-WEB-39 | P1 | T-04 | B | Accept another offer | Redirect to My work; status In progress; read-only service page (no deliveries or chat in B2) | F1 | D,S |
| B2-WEB-40 | P1 | FR-34 | B | `/freelancer/work` tabs and `/freelancer/projects` list, open a project | My work lists the accepted service; Projects shows the brief, own services and the history; no other freelancer's data | F1 | D,S |
| B2-WEB-41 | P1 | NFR | B | Admin reassigns while the freelancer's accept dialog is open; click Accept | Dialog closes, page reloads, a not-found or conflict message; no crash (fix F-1) | F2 | D,S |
| B2-WEB-42 | P1 | BR-17 | B | A second freelancer opens the first freelancer's offer URL; the first freelancer opens it after a reassign | Not-found page for both | add | D,S |
| B2-WEB-43 | P2 | BR-28 | B | The hand-over dialog: no way to see it in B2 (no hand-over offer exists) | Hand-over accept shows a warning inside the dialog, 409 `transition_not_allowed`; **not testable over the UI until B3**: mark "not run, B3" | manual (B3) | - |

## 5. Cross-cutting (RTL/LTR, errors, session)

| ID | P | Ref | Mode | Case: steps | Expected | Automated by | Env |
|---|---|---|---|---|---|---|---|
| B2-WEB-44 | P1 | NFR, FR-71 | B | One pass over every B2 screen in AR then EN: switch language on the screen, reload, take a screenshot per screen (list, wizard step 1, step 5, step 7, project page, service page, queue, service admin, offers, offer detail) | `dir=rtl` and `lang=ar` set in AR; icons and arrows mirrored; no clipped or overlapping text; no untranslated key (`b2.`, `queue.`) visible; Western digits; SAR amounts formatted; language kept after reload | manual with screenshots (the nine flows check the labels) | D,S |

**Not planned in B2** (known gaps in M3 open points, not failures): map pin, cards view, list filters by date/service/city, inline OTP on Review,
drag-and-drop upload, client home dashboard, freelancer home tiles, queue filters by service/city, admin client column, "my own design" in the add-service dialog.
If the client expects one of these, report it as a requirement gap, not as a bug.

**Browsers:** the nine flows run in Chromium only. Safari, Edge, Firefox and tablet widths are in `docs/testing/manual-checklist.md` ("not run" until the client reports).
