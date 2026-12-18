<!-- Part 2 of 5 of handoff.md (design/handoff.md). Contents: ../handoff.md -->
## 2. Empty, loading and error states

Components: `EmptyState`, `Skeleton`, `ErrorState`, `Banner`, `Toast` (design-system §7.14). Copy EN / AR is in the
wireframes; the AR is a draft for client approval (Q-DS-4).

### 2.1 Global error handling (one HTTP interceptor on web, one Dio/http interceptor in Flutter)
| Status / `code` | Behaviour in every screen |
|---|---|
| 400 `validation_failed` | Map `errors{field: [codes]}` to inline field messages; focus the first invalid field; keep the entered data. A wizard jumps to the first step with errors |
| 401 `unauthenticated` / `token_expired` | Try `POST /auth/refresh` once, replay the request. If it fails: clear the session, go to AU-01 with the deep link kept as `returnTo`; show "Your session ended / انتهت جلسة الدخول" |
| 403 `forbidden` | Full-page SH-01 "No access" (route guards already redirect another role's routes to the user's home). For an action: toast with the server title and reload **svc** |
| 403 `mfa_required` | Admin: redirect to AU-08, then return |
| 404 `not_found` | SH-01 "Not found". Also for a record the user may not see (reassigned offer, hidden project). From a notification: "This item is no longer available" |
| 409 `status_changed` | `Banner` "This service changed while you were viewing it" + **Refresh**. Reload **svc**, discard the open dialog, keep typed text in the dialog's draft so it can be reused. A batch (CW-11) marks only the failing cards |
| 409 `transition_not_allowed` | Same banner; log, since it means the UI offered an action the server did not allow |
| 422 business | Show the server `title` in the dialog (not a toast): `revision_limit_reached` (disable "Request changes", point to chat), `no_new_deliverable` (disable Deliver + hint), `freelancer_not_eligible` (back to AW-05 and reload candidates), `identity_in_use` (neutral message on sign-up, BR-01), `account_has_active_work` (list blocking services on CW-15/CM-15), `design_not_completed` (hint on the linked service) |
| 426 `update_required` | Flutter: blocking `ForceUpdatePage` with the store button. Web: reload prompt |
| 429 `rate_limited` | Disable the control and show a countdown from `Retry-After` (OTP, login, reset) |
| 5xx / timeout | `ErrorState` (page) or `Toast` (action) with Retry and the copyable `traceId` (support code, LTR) |
| Offline (Flutter, and web `navigator.onLine`) | Persistent `Banner` "You're offline. Showing saved data."; cached lists stay visible; every write control disabled; queued sends only for chat ("Not sent – retry") |

Never retry a non-idempotent POST automatically. Send an `Idempotency-Key` header on submit, actions and rating if the
backend supports it **[ASSUMPTION; not in §11]**.

### 2.2 Per screen group
| Group (screens) | Loading | Empty | Error (load) | Notes |
|---|---|---|---|---|
| Auth (AU-01..12) | Button spinner only | — | Inline form error; AU-10 / AU-11 have an **expired or used token** state; AU-05 shows **locked with countdown** after 5 wrong codes; AU-01 has deactivated, locked (15 min) and wrong-password states | AU-09 always shows the same "if the email exists…" message |
| Client Home (CW-01, CM-02) | Skeleton: needs-action card, project cards | "No projects yet" + Create project; needs-action block hidden when empty | `ErrorState` + Retry; offline banner (app) | Dashboard shows zeros, not blanks |
| Projects list (CW-02, CM-03) | 5 skeleton rows | First use: illustration + Create project. Filtered: "No projects match" + Clear filters. Drafts tab: "No drafts" | Retry | |
| Wizard (CW-03, CM-04) | Step skeleton on resume | — | Autosave failure: inline "Not saved" + Retry (data kept locally); upload states per file: uploading / checking / ready / rejected (INFECTED) / failed (retry). Submit blocked while a file uploads or an email is unverified | DLG-06 on leaving with unsaved edits |
| Project + service pages (CW-04..10, CM-05..08) | Skeleton cards, timeline skeleton | Services tab empty (draft with no service): "Add a service". Deliveries: "Nothing delivered yet". Timeline never empty (has creation event) | Retry; 404 → SH-01; 409 banner | "Nothing to do now" + who is next when `allowedActions` is empty |
| Hand-over (CW-11, CM-09) | Card skeletons | "Nothing to approve" (opened after all handled) | Per-card failure list after partial 409 | |
| Rate (CW-12, CM-10) | — | — | 422 / 409 "already rated" → show read-only rating | Needs G6 |
| Chat (CW-07/13, CM-11/12, FW-07/08, AW-08/09) | Message skeletons | "No messages yet. Ask your question here; the admin team can see this chat." Inbox: "No conversations yet" | Retry; send failure: bubble "Not sent – retry"; **read-only notice** when access ended (403 on POST, DA-02) | Realtime fallback: poll every 30 s if the hub is down |
| Notifications (SH-02, CM-13) | Row skeletons | "You're all caught up / لا توجد إشعارات" | Retry | Target no longer visible → 404 page with a back link |
| Account (CW-14/15, CM-14/15, FW-09, AW-19) | Form skeleton | — | Save error inline; 422 `account_has_active_work` list | Language switch flips direction without reload |
| Freelancer Home / Offers / My work (FW-01..04) | Skeleton rows | Offers: "No offers right now". My work: "No active work yet" (per tab text) | Retry; offer taken away → 404 + "This offer is no longer available" | Offer list shows age; > 48 h badge |
| Workspace (FW-05) | Skeleton | Draft round empty: Deliver disabled + hint | Upload errors per file; 409 / 422 as above | After reassignment: read-only + notice (BR-18) |
| Admin lists (AW-02, 03, 06, 10, 13, 14, 15, 18) | Table skeleton rows | Queue: "No services waiting. All assigned." Filtered: Clear filters | Retry; **AW-05**: "No eligible freelancer" + link to Freelancers | Tables become card lists < 768 px |
| Admin forms (AW-11, 16, 17) | Skeleton | — | Field errors from `errors`; `identity_in_use` on email/mobile | Catalog `code` and used `type` locked |
| Dashboards (AW-01, FW-01) | Tile skeletons | Zero tiles | Per-tile retry | |
