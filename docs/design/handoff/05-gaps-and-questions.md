<!-- Part 5 of 5 of handoff.md (design/handoff.md). Contents: ../handoff.md -->
## 1. Contract gaps

Needs from architecture §11 that are missing or undefined. I did not invent endpoints: each line is a request to
`tech-lead-architect` (proposal in the last column; the backend decides).

| # | Screens | Gap | Proposal |
|---|---|---|---|
| G1 | FW-02, FW-04, AW-06 (and CW-01 lists) | No service **list** endpoint. §11 has `GET /services/{sid}` only; `GET /projects` lists projects, and the admin has only `/admin/queue` | `GET /services?status=&role-filters&page` (C own · F asg · A all) returning `ServiceSummaryDto` with project ref, city, offer age, `isHandoverOffer` |
| G2 | CW-13, CM-11, FW-08, AW-09 | No chat inbox (project rows with unread counter and last message) | Add `unreadMessages`, `lastMessageAt`, `lastMessagePreview` to the project list DTO and `?hasUnread=true&sort=-lastMessageAt` |
| G3 | AU-07, AU-08, AW-19 | No endpoint to **resend** the email verification code, or to **choose the 2FA channel and send the code** (SMS / email) | `POST /auth/verify-email/resend`, `POST /auth/mfa/send {channel}` |
| G4 | AW-04, AW-12, AW-14 | No project-level history, no freelancer history, no client detail. §11 has `GET /services/{sid}/history` only | `GET /admin/clients/{id}`; `GET /admin/audit-log?projectId=|freelancerId=` with the same event shape as the timeline |
| G5 | AW-10, AW-12, AW-15 | No **resend invitation** (FL-15) and no **reactivate admin** | `POST /admin/freelancers/{id}/resend-invitation`, `POST /admin/admins/{id}/reactivate` (and resend for admins) |
| G6 | CW-12, CM-10, CW-09 | The client sees "You rated 4★" read-only, but no endpoint returns their own rating | Add `myRating {stars, comment}` to `ServiceDetailDto` (client view only; never to F) |
| G7 | Admin top bar (Q-UX-5) | Global search over references and client / freelancer names | `GET /admin/search?q=` returning projects, services, clients, freelancers (max 5 each) |
| G8 | CW-03, CW-08, CW-11, AU-06 | Request **bodies** not defined: add service (`catalogServiceId`, `note`, `linkedDesignServiceId` or `attachedDesignFileIds`), handover-approvals (`[{serviceId, decision, reason}]` and a per-item result), consent fields on sign-up / complete-profile | Define in §11.3; handover returns a per-service result list for partial 409 |
| G9 | CW-15, CM-15 | `DELETE /me` re-authentication (FL-14: password / OTP / provider) | `POST /me/reauth` returning a short-lived token, sent to `DELETE /me` |
| G10 | SH-02 | Bell counter: unread count not specified | `GET /notifications` returns `unreadCount` |
| G12 | CW-01, CM-02, FW-01, AW-01 | Dashboard DTOs undefined (needs-your-action list, drafts, ratings to give; admin tiles: offers > 48 h, revision-limit cases, clients inactive > 3 days, per-freelancer workload) | Define the three DTOs; freelancer DTO without rating (OQ-5) |
| G14 | CW-09, AW-07 | `rate` and "grant extra rounds" are not transitions, so they will not come in `allowedActions` | Put `rate` and `grant-extra-revisions` in `allowedActions` too (or add `canRate`), so the UI never computes them |

Smaller notes (not blocking): `Idempotency-Key` on submit/actions/rating (2.1); `GET /services/{sid}/history` needs `?order=desc` (Q-DS-7); the `X-App-Version` header is sent by web too.

## 2. Open client questions with a recommended answer

| # | Question | Recommendation |
|---|---|---|
| Q-UX-1 | Remove SRS N-20 "Rating received → freelancer" now that ratings are admin-only (OQ-5)? | **Yes**: N-20 goes to admins only; update SRS §7 |
| Q-UX-2 | May the client see the offered freelancer's name before acceptance? | **No**; show "Waiting for confirmation". Name appears at hand-over approval and from IN_PROGRESS |
| Q-UX-3 | What does the client see on the hand-over approval card? | Name, short bio, "Designed your project", **no rating** |
| Q-UX-4 | Are the deep-link shapes `app://projects/{id}/services/{sid}` (plus universal links mirroring web routes) OK for the mobile developer? | **Yes**, ids only in push payloads; the mobile developer confirms in the first sprint |
| Q-UX-5 | Admin global search over references and client/freelancer names? | **Yes** (needs G7) |
| Q-DS-1 | Digits: Western (0–9) in Arabic too? | **Yes**, Western digits in both languages (matches bank/government usage and SAR amounts) |
| Q-DS-2 | Default language: Arabic? | **Yes**, Arabic default, with the first-launch language choice on mobile; user setting afterwards (FR-11) |
| Q-DS-3 | Hijri calendar? | **Off**; Gregorian only in Phase 1 (an option can be added later) |
| Q-DS-4 | Arabic labels in the wireframes and mockups (status names, buttons) are the team's draft | **Client reviews one table** (flows §2.6 + this file §3.1) before build; strings live in i18n files so changes cost nothing |
| Q-DS-5 | Light theme only in release 1 (dark tokens exist in `tokens.json`)? | **Yes**, light only; dark in a later release |
| Q-DS-6 | Reasons (decline, cancel, hold, hide…) are 10–1,000 characters? | **Yes**; one shared rule and message, enforced on the server too |
| Q-DS-7 | History order: newest first? | **Yes** on all timelines; chat stays oldest at top |
| Q-DS-8 | Radix UI vs React Aria for web primitives | **Radix UI** (matches the tech-stack decision, RTL support, smaller migration risk); the shared component names stay the same |

## 3. Notes for the tech lead
- N-1: High-fidelity AR/EN mockups exist for the 11 key screens (◆). The per-screen final SVGs and the prototype folder are not in `docs/design/` yet; the other screens are wireframe-level in both languages. The M5 "done when" (every UC has its screens in both languages) is met at wireframe level; high fidelity for the rest is a remaining design task if the client wants it before build.
- N-2: SRS §7 N-20 contradicts OQ-5; SRS v1.0 should be fixed (Q-UX-1).
- N-3: `theme.css` and `app_theme.dart` are not in `docs/design/` yet (design-system §10, step 1).
