<!-- Part 3 of 3 of architecture.md (architecture/architecture.md). Contents: ../architecture.md -->
## 11.5 Contract additions v1.1 (p2 M1, 2026-12-18)

Closes the design gaps G1–G14 (`docs/design/handoff/05-gaps-and-questions.md` §1; G11 and G13 were never used) and
settles the two SRS/ERD mismatches (§11.6). Same conventions as §11 (base `/api/v1`, camelCase, paging, RFC 9457).
Roles: **C** client · **F** freelancer · **A** admin · **P** public; "own" / "asg" = record-level rule (§3).
Everything here is **additive** to v1: no breaking change.

### 11.5.1 New endpoints
| Gap | Method & path | Role | Purpose |
|---|---|---|---|
| G1 | GET `/services` | C own · F asg · A all | Service list. Filters: `status` (multi), `projectId`, `catalogServiceType=Design\|Implementation`, `isHandoverOffer`, `offer=pending` (F), `cityId`, `freelancerId` (A), `q` (reference). Sort `-updatedAt` (default), `offerSentAt`, `submittedAt`. Returns paged `ServiceSummaryDto` |
| G3 | POST `/auth/verify-email/resend` | P/C | Resend the email code/link. Body `{ email }`; always 202 (no account enumeration); rate limit 60 s / 5 per day |
| G3 | POST `/auth/mfa/send` | P (mfa token) | Admin chooses the 2FA channel and gets a code. Body `{ channel: "sms"\|"email" }` → 202 `{ channel, maskedTarget, resendAfterSeconds }` |
| G4 | GET `/admin/clients/{id}` | A | `ClientDetailDto`: profile (contacts visible to admins), status, created/last sign-in, project counts by status, consent dates |
| G4 | GET `/admin/audit-log?projectId=&serviceId=&freelancerId=&clientId=&from=&to=&order=desc` | A | Unified event feed (status changes, assignments, admin actions) in the same `TimelineEventDto` shape as `/services/{sid}/history`. At least one filter or a date range is required |
| G5 | POST `/admin/freelancers/{id}/resend-invitation` · POST `/admin/admins/{id}/resend-invitation` | A | New invitation token, old one revoked; 422 `invitation_already_accepted` |
| G5 | POST `/admin/admins/{id}/reactivate` | A | Reactivate an admin (an admin cannot deactivate themselves: 409 `cannot_deactivate_self`, nothing changes, no audit row; checked before `last_active_admin`) |
| G7 | GET `/admin/search?q=` | A | Global search (min 2 chars, Arabic-normalised, ERD §3.8). Returns `{ projects[], services[], clients[], freelancers[] }`, max 5 each: `{ id, reference?, title, subtitle }` |
| G9 | POST `/me/reauth` | C | Re-authenticate before deletion. Body one of `{ password }`, `{ otpCode }` (after `/auth/otp/request` with `purpose: "reauth"`), `{ provider, idToken }` → `{ reauthToken, expiresInSeconds: 300 }` |
| G9 | DELETE `/me` (changed) | C | Requires header `X-Reauth-Token`; without it 403 `reauth_required`. 422 `account_has_active_work` stays |
| G10 | GET `/notifications/unread-count` | any | `{ unreadCount }` for the bell (cheap poll). `GET /notifications` also returns `unreadCount` next to the page |
| G12 | GET `/dashboard/client` · `/dashboard/freelancer` · `/admin/dashboard` | C · F · A | Shapes now defined in §11.5.3 |
| G14 | POST `/services/{sid}/actions/grant-extra-revisions` | A | Same as `POST /admin/services/{sid}/extra-revisions` (kept as an alias); body `{ version, rounds: 1..3, reason }` |
| G14 | POST `/services/{sid}/actions/rate` | C own | Same as `POST /services/{sid}/rating` (kept as an alias); body `{ stars: 1..5, comment? }` |

Smaller notes, all adopted:
- `Idempotency-Key` header (UUID) is **accepted on every POST** under `/services/{sid}/actions/*`, `/rating`,
  `/projects/{id}/submit`, `/projects/{id}/services`, `/handover-approvals`, `/messages`. The server stores the key
  and response for 24 h per user; a replay returns the stored response, a key reused with another body → 422
  `idempotency_key_reused`.
- History order: `GET /services/{sid}/history?order=desc|asc`, default **desc** (Q-DS-7). Chat stays oldest-first.
- `X-App-Version` is sent by web and mobile (`web/1.2.0`, `mobile/1.2.0+45`); 426 applies to mobile only.

### 11.5.2 Changed DTOs and lists
- **G1 `ServiceSummaryDto`** (also used inside `ProjectDetailDto.services`):
  ```jsonc
  { "id": "uuid", "reference": "PRJ-2026-000123-S02", "projectId": "uuid", "projectReference": "PRJ-2026-000123",
    "projectTitle": "…", "cityId": "uuid", "cityName": "…",
    "catalogService": { "id": "uuid", "code": "D-01", "nameAr": "…", "nameEn": "…", "type": "Design" },
    "status": "PENDING_ACCEPTANCE", "isHandoverOffer": false, "linkedDesignServiceId": null,
    "currentFreelancer": { "id": "uuid", "displayName": "…" } /* null for C while PENDING_ACCEPTANCE (BR-28) */,
    "offerSentAt": "…|null" /* F and A only */, "submittedAt": "…", "updatedAt": "…",
    "needsMyAction": true, "allowedActions": ["accept","decline"] }
  ```
- **G2 chat inbox:** `ProjectSummaryDto` (list item of `GET /projects`) adds `unreadMessages`, `lastMessageAt`,
  `lastMessagePreview` (first 80 chars, plain text; "📎" when only files; empty if the message is hidden).
  `GET /projects` adds `?hasUnread=true` and `sort=-lastMessageAt`. Same rules per role (C own · F asg · A all).
- **G6 `ServiceDetailDto.myRating`** `{ stars, comment, createdAt } | null`: **client view only**; never in the
  freelancer view (OQ-5). Admins read ratings through `/admin/ratings`.
- **G8 request bodies:**
  ```jsonc
  // POST /projects/{id}/services  (add service; FR-27, §11.6)
  { "catalogServiceId": "uuid", "note": "…", // optional, ≤ 2000
    "linkedDesignServiceId": "uuid|null",     // implementation linked to a design service in this project
    "attachedDesignFileIds": ["uuid"] }       // OR the client's own design (files already uploaded); not both
  // → 201 ServiceDetailDto (status DRAFT on a DRAFT project; SUBMITTED / WAITING_FOR_DESIGN on an ACTIVE one)

  // POST /projects/{id}/handover-approvals  (FR-52)
  { "items": [ { "serviceId": "uuid", "version": "1234", "decision": "approve|decline", "reason": "… (decline, 10–1000)" } ] }
  // → 200 { "results": [ { "serviceId": "uuid", "outcome": "applied|failed", "status": "IN_PROGRESS",
  //                         "error": { /* RFC 9457 object, e.g. status_changed */ } | null } ] }
  // Each item is its own transaction: partial success returns 200 with per-item results (no 409 for the batch).

  // Consent on POST /auth/register/email, POST /auth/otp/verify (sign-up), POST /auth/external/* (first sign-in),
  // and PATCH /me/complete-profile when a provider account lacks it:
  { "acceptTerms": true, "acceptPrivacy": true, "termsVersion": "2026-12", "privacyVersion": "2026-12",
    "marketingOptIn": false }
  // missing/false acceptTerms or acceptPrivacy → 400 validation_failed; stored in the consent record (NFR-13).
  ```
  `PATCH /me/complete-profile` (C) is added for provider sign-ups: `{ fullName, email?, mobile?, preferredLanguage, …consent }`.
- **G14 `allowedActions`** may now contain the non-transition actions `rate` (client, COMPLETED, not yet rated) and
  `grant-extra-revisions` (admin, design/implementation in DELIVERED or REVISION with the limit reached or near).
  The UI never computes them.

### 11.5.3 Dashboard DTOs (G12)
```jsonc
// GET /dashboard/client
{ "needsMyAction": [ ServiceSummaryDto ],          // AWAITING_CLIENT, DELIVERED, PENDING_CLIENT_APPROVAL
  "drafts": [ { "projectId": "uuid", "title": "…", "updatedAt": "…", "completedSteps": 4 } ],
  "toRate": [ ServiceSummaryDto ],                 // COMPLETED, not rated
  "counts": { "activeProjects": 2, "servicesInProgress": 3, "completedServices": 5 }, "unreadMessages": 4 }

// GET /dashboard/freelancer   (no rating, OQ-5)
{ "pendingOffers": [ ServiceSummaryDto ], "needsMyAction": [ ServiceSummaryDto ],  // IN_PROGRESS, REVISION
  "waitingOnClient": [ ServiceSummaryDto ],        // AWAITING_CLIENT, DELIVERED
  "counts": { "active": 3, "completedThisMonth": 1 }, "unreadMessages": 2 }

// GET /admin/dashboard
{ "tiles": { "submittedWaiting": 7, "offersOlderThan48h": 2, "revisionLimitCases": 1,
             "clientsInactiveOver3Days": 4, "onHold": 1, "pendingHandoverApprovals": 2 },
  "oldestSubmitted": [ ServiceSummaryDto ],        // top 5
  "workload": [ { "freelancerId": "uuid", "displayName": "…", "workRoles": ["Designer"], "active": 3,
                  "pendingOffers": 1, "averageRating": 4.6 } ] }   // ratings visible to admins only
```
"Inactive > 3 days" = a service in AWAITING_CLIENT / DELIVERED / PENDING_CLIENT_APPROVAL whose last status change is
older than 72 h. "Revision-limit case" = `revisionsUsed >= revisionsAllowed` and status DELIVERED or REVISION.

### 11.5.4 New error codes
`reauth_required` (403), `invitation_already_accepted`, `idempotency_key_reused`,
`project_closed`, `design_link_invalid`, `service_already_requested` (422).

### 11.5.5 Contract deviations of B1 M1 (t2, t3)
Implemented differently from §11.5.1; `docs/api/openapi.json` is the truth (regenerated 2026-12-19, B1 M1 t3).
- **Unlink a provider:** `DELETE /me/logins/{provider}` (not a body). Needs `X-Reauth-Token`. Last method: 422 `last_sign_in_method`.
- **Admin second factor:** `mfaToken` is in the **body** of `POST /auth/mfa/send` and `/auth/mfa/verify`.
- **Re-authentication:** `POST /me/reauth` takes `password`, `otpCode` or `provider`+`idToken`; for accounts without a
  password `POST /me/reauth/otp` sends the code by SMS to the confirmed mobile (new, 422 `no_confirmed_mobile`).
- **`DELETE /me`** (FR-10): header `X-Reauth-Token` (403 `reauth_required`); 204; 409 `account_has_active_services`
  while a service of the client's projects is IN_PROGRESS, AWAITING_CLIENT, DELIVERED or REVISION; clients only
  (403 `forbidden` for freelancers/admins, who are removed by an admin). The web refresh cookie is cleared.
- **`PATCH /me`** (FR-11): `{preferredLanguage: "ar"|"en", fullName?}` (the value is stored upper-case `AR`/`EN`).
- **`GET /me/export`** (PDPL): `{generatedAt, profile, signIn, consents, securityEvents (last 500), projects (summary)}`,
  `Cache-Control: no-store`, writes security event `DATA_EXPORTED`.
- New error code `account_has_active_services` (409), `no_confirmed_mobile` (422). Migration `20261219020000_AccountSelfService`.

### 11.5.6 Additions of B1 M2 (admin users, catalog, lookups, audit; accepted by the Tech Lead 2026-12-20)
`docs/api/openapi.json` is the truth. Proof: `docs/build/p3-m2-verification.md`. Every `/admin/*` endpoint: Admin policy (amr=mfa).
- **Public reads (anonymous):** `GET /catalog/services` (active), `GET /lookups/{type}` with `property-types|styles|space-types|cities`.
- **Catalog:** `GET /admin/catalog/services[/{id}]` (paged, `type`, `active`), `POST`, `PUT {id}`, `POST {id}/stop|reactivate`.
  DTO: `type` `Design|Implementation`, `designRequirement` `None|Required|Optional`, admin-only `inUse`. The code is
  immutable from creation (DB trigger), and its D/I prefix fixes the type.
- **Lookups:** `/admin/lookups/{type}`: list, `GET {id}`, `POST`, `PUT {id}`, `POST {id}/deactivate|reactivate`.
- **Audit:** `GET /admin/audit-log` with generic filters `entityType, entityId, actorId, action, from, to` (newest first,
  max 100 per page). The project/service timeline filters of G4 come with B2.
- **Freelancers:** `GET /admin/freelancers` (`role, serviceId, cityId, status ACTIVE|INVITED|DEACTIVATED, q,
  workloadMin/Max, ratingMin, sort`, paged), `GET {id}`, `POST`, `PUT {id}` (full replace: send every field),
  `POST {id}/deactivate` (optional `{reason}`), `/reactivate`, `/resend-invitation` (204).
- **Admins:** `GET /admin/admins`, `POST` (invite), `POST {id}/deactivate|reactivate|resend-invitation`.
- **Clients:** `GET /admin/clients` (`q, status`, paged), `GET {id}`, `POST {id}/deactivate|reactivate`.
- **Invitation:** 7-day token; the email links to the web route `/auth/invitation?token=` (AU-11). INVITED is derived
  (no password yet + `invited_at`), not a stored status.
- **Validation** stays 400 `validation_failed` (as §11.4), not 422.
- **New error codes:** 403 `account_deactivated` (every sign-in path and refresh, FR-16); 409 `email_already_registered`,
  `mobile_already_registered`, `freelancer_has_active_assignments` (BR-22: OFFERED, AWAITING_CLIENT_APPROVAL, ACTIVE),
  `last_active_admin`, `cannot_deactivate_self`, `catalog_service_locked`, `lookup_code_locked`, `code_already_exists`, `name_already_exists`;
  422 `service_role_mismatch`, `invitation_already_accepted`.
- **Migrations:** `20261220010000_ExternalLoginOnePerProvider` (unique `(user_id, login_provider)`, P3M1-4),
  `20261220020000_FreelancerOverviewView`.

### 11.5.7 Client decisions of 2026-12-21 (B1 M7 t1)
- **Sign-up 409 (P3M6-15, supersedes BR-01's 422 on sign-up):** `POST /auth/register/email` answers an existing email,
  whoever owns it (client, freelancer or admin), with the same `409 email_already_registered` (same status, code and body).
  `422 identity_in_use` is gone from this endpoint; it remains only for linking a provider login already linked to another user.
- **Freelancer create/update (P3M6-7):** `POST/PUT /admin/freelancers` require at least one city and one enabled catalog
  service: `400 validation_failed` with `errors.cityIds = ["at_least_one"]` and/or `errors.serviceIds = ["at_least_one"]`
  (alongside the existing `unknown_or_inactive`, and `422 service_role_mismatch` for a service that does not match the roles).
- **Catalog descriptions (API-86 / P3M6-9):** the 16 services carry DRAFT AR + EN descriptions (migration
  `20261221010000_CatalogDescriptionsDraft`; text and status in `docs/content/catalog-descriptions-draft.md`, awaiting the
  client's approval). No DTO change: `descriptionAr/descriptionEn` were already in the catalog DTOs.
- **Consents (B1-11):** no deletion date; see ERD `consents` and the same migration (DELETE refused unconditionally).

---

### 11.5.8 B2 M1 endpoints and error codes (p5 M1; numbered 11.5.8 because 11.5.7 was taken)

All under `/api/v1`, bearer JWT. "Other people's records" answer 404 (not 403) so ids do not leak. `Idempotency-Key` header
(24 h, per user) is accepted on submit, add-service and every action; the same key with a different body gives 422 `idempotency_key_reused`.
Action bodies share `{ version?, reason?, freelancerId?, linkedAction? }`; a stale `version` gives 409 `status_changed`.

| Route | Role | Notes |
|---|---|---|
| `GET/POST /projects`, `PUT/DELETE /projects/{id}` | Client (GET: any role, role-shaped) | draft CRUD; freelancer sees assigned, admin all non-draft |
| `POST /projects/{id}/submit` | Client | T-01/T-02 for every DRAFT service |
| `POST /projects/{id}/services`, `PUT/DELETE .../services/{sid}` | Client | FR-27: on an ACTIVE project the service is submitted at once |
| `POST /projects/{id}/references`, `DELETE .../references/{rid}` | Client | file or https link, CLIENT_DESIGN purpose |
| `POST /files` (multipart), `GET /files/{id}`, `/url`, `/content` | any signed-in; access by owner, uploader, admin, assigned freelancer | scan inline; always `attachment` |
| `GET /services`, `GET /services/{id}` | any role (record-checked, role-shaped) | offered freelancer hidden from the client until T-04 |
| `GET /services/{id}/history`, `GET /projects/{id}/history` | any role (record-checked) | client view hides assignment rows and T-05 |
| `GET /admin/queue`, `GET /admin/services/{id}/candidates` | Admin | |
| `POST /services/{id}/actions/assign` (T-03), `reassign` (T-21), `hold` (T-17), `resume` (T-18), `unlink-design` (T-22) | Admin | reason required for reassign/hold/unlink |
| `POST /services/{id}/actions/cancel` (T-19 client before work, T-20 admin) | Client, Admin | reason required; `linkedAction` `cancel` or `unlink` (admin only) when a design has waiting implementations |
| `GET /freelancer/offers`, `POST /services/{id}/actions/accept` (T-04), `decline` (T-05) | Freelancer | decline reason 10-1000 chars (mandatory) |
| `PATCH /me` `{preferredLanguage}` | any | onboarding language (B1, mobile uses it from M4) |

Error codes. 409: `project_not_draft`, `project_edit_locked`, `service_not_draft`, `service_not_editable`, `service_final`, `service_not_submitted`,
`offer_not_pending`, `service_not_holdable`, `service_not_on_hold`, `cancel_not_allowed_after_work_started`, `service_not_cancellable`,
`service_not_reassignable`, `service_not_waiting_for_design`, `status_changed`, `transition_not_allowed` (hand-over, B3).
422: `project_closed`, `design_link_invalid`, `service_already_requested`, `catalog_service_invalid`, `idempotency_key_reused`, `file_type_not_allowed`,
`file_too_large`, `file_infected`, `file_not_ready`, `freelancer_not_eligible`, `same_freelancer`. 503: `scanner_unavailable`. 400 `validation_failed` (missing reason, `linkedAction`).

## 11.6 Settled SRS / ERD mismatches

**M-1 DRAFT and the history row.** SRS v1.0 part 3 and the ERD now agree, and the ERD `[TL?]` is closed:
- `DRAFT` is a real service status (SRS §4.1), stored in `project_services.status`; only the owning client sees it.
- Entering DRAFT (creating a service in a draft project, or the transient step in FR-27) writes **no**
  `service_status_history` row. Creation is recorded by `project_services.created_at/created_by` and the project audit.
- The first history row is T-01 (→ SUBMITTED) or T-02 (→ WAITING_FOR_DESIGN) with **`from_status = NULL`**, meaning
  "from DRAFT". `to_status` can never be DRAFT, and no transition returns a service to DRAFT.
- Timelines (`/history`, audit log) show the T-01/T-02 row as "Submitted"; the UI never shows a DRAFT event.
- Removing a service from a draft project (`DELETE /projects/{id}/services/{sid}`) hard-deletes the DRAFT row; no history.

**M-2 FR-27 add-service flow.** One call, server-side, atomic:
- `POST /projects/{id}/services` (body §11.5.2).
  - On a **DRAFT** project the service is inserted as DRAFT and waits for `POST /projects/{id}/submit`.
  - On an **ACTIVE** project the client's confirmation happens in the UI dialog **before** the call. The server
    inserts the row and applies T-01, or T-02 when it is an implementation linked to a design that is not
    COMPLETED, in the same transaction. The DRAFT value is never committed for a service of an ACTIVE project.
  - The response is 201 with the resulting status. Notifications to admins (N-xx for SUBMITTED) go through the outbox.
- Not allowed on COMPLETED / CANCELLED projects: 422 `project_closed`.
- BR-05 (same catalog service once per project, unless cancelled) is enforced by the partial unique index (ER-4):
  422 `service_already_requested`.
- `linkedDesignServiceId` must point to a non-cancelled **design** service of the same project (composite FK,
  ERD §3.9): otherwise 422 `design_link_invalid`. Linked to a design that is already COMPLETED: T-01 directly and
  the admin assigns it. The automatic hand-over (SRS §4.3) is triggered only by T-16, so it does not apply here
  (the admin may assign the same designer).
- Idempotent with `Idempotency-Key` (a double tap does not create two services).

### 11.5.x Additions of B4 M2 t1 (dashboards, project list filters, G2; 2026-12-22)
Proof and details: `docs/build/p7-m2-verification.md` §1.
- **Dashboards (G12, as §11.5.3, with additive fields):** `GET /dashboard/client` (C), `GET /dashboard/freelancer` (F, no rating), `GET /admin/dashboard` (A).
  Added: client `projectsByStatus`, `servicesAwaitingClient`; freelancer `counts {pendingOffers, active, awaitingClient, completed, completedThisMonth}`;
  admin `servicesByStatus`, `offersOlderThan48h[]`, `revisionLimitCases[]`, `workload[].ratingsCount`.
- **`GET /projects` filters (FR-65):** `status`, `past`, `serviceStatus` (repeat/comma), `type` (DESIGN|IMPLEMENTATION), `catalogServiceId`, `cityId`,
  `freelancerId` (admin only, else 400 `validation_failed`), `createdFrom/To`, `updatedFrom/To`, `hasUnread`, `q`, `sort` (`-updatedAt`, `-createdAt`, `-lastMessageAt`).
- **G2 done:** `ProjectSummaryDto` has `unreadMessages`, `lastMessageAt`, `lastMessagePreview`.
- **`GET /services`:** new filters `past`, `updatedFrom`, `updatedTo`, `unrated` (client), `revisionLimit` (admin).
- **B4 M2 t3:** `GET /admin/search?q=&limit=` (A; groups `projects`, `services`, `clients`, `freelancers`). `POST /services/{sid}/actions/reply` accepts `fileIds`
  (max 5, file purpose `info_reply`); `GET /services/{sid}/info-requests` items carry `attachments[]`. Migration `20261223010000_B4SearchAndGuards`
  (frozen answers, `freelancer_rating_summary`). Details: `docs/build/p7-m2-verification.md` §2.
- **B5 / p8 M7 (account rules, client decision 2026-12-27):** `POST /auth/register/email` → 201 `{ verificationRequired, email }`, no tokens;
  `POST /auth/verify-email` with `clientType` returns the token pair; new `POST /auth/verify-email/change-email` (`{ email, password, newEmail }` → 202);
  sign-in/refresh of an unverified sign-up → 403 `email_not_verified`; `POST /auth/external/{provider}` and `POST /me/logins/{provider}` → 403
  `external_sign_in_not_allowed` for admins, 409 `email_already_registered` for a mobile-only account's email. Worker job purges unverified sign-ups
  after `Auth:UnverifiedAccountDays` (7). No migration. Details: `docs/build/p8-m7-verification.md` §2.

### 11.5.x Additions of p11 M1 (SMS settings + code lock rules, CR-2/CR-3; 2026-12-29)
Proof and details: `docs/build/p11-m1-verification.md` §3 (t2–t4). `openapi.json` + `src/web/src/api/generated/schema.d.ts`
re-exported from staging on 2026-12-29.
- **SMS settings (A + MFA):** `GET /admin/settings/sms` → `{ provider, senderName, otpTemplateAr, otpTemplateEn, otpCodeLength 4–8,
  wrongTriesPerCode 1–10, failedCodesBeforeLock 1–10, lockMinutes 1–43200, supportEmail, updatedAt, updatedBy, updatedByName, version,
  credentialsSet, balance, balanceError, productionMode, testSenderOverride }` (`testSenderOverride`: p13/CR-5, true only when the server setting `Sms:AllowFreeTestSenderInProduction` is on; read-only, not part of PUT). Credentials are never returned, only `credentialsSet`.
  `PUT /admin/settings/sms` is a full replace with `version`:
  - 400 `validation_failed` with field rule codes `required`, `too_long`, `must_contain_code`, `out_of_range`, `invalid_value`,
    `invalid_email`, `not_allowed_in_production`;
  - 409 `concurrency_conflict`.

  `POST /admin/settings/sms/test` `{ phone, language }` → 200 `{ toMasked, language, codeLength }`; 429 `rate_limited` (5/h per admin);
  422 `sms_test_failed` (`errors.reason`). Audit entity `PLATFORM_SETTINGS`: `SMS_SETTINGS_UPDATED`, `SMS_TEST_SENT`, `SMS_TEST_FAILED`.
- **Code tries (all codes):** SMS sign-in/re-auth, `POST /auth/verify-email` (code) and `POST /auth/mfa/verify` answer
  400 `otp_attempts_exceeded` on the try that uses the last attempt (default 3) and after it. A new code is needed.
- **Account lock:** `account_locked` **403** `{ code, lockedUntil, supportEmail }` (via ProblemDetails extensions) on password, SMS verify,
  email-code verify, MFA verify/send, Google/Apple, invitation accept, refresh. A locked user's access token is refused (401).
  The SMS code request for a locked number stays silent (202).
- **Admin users:** list items and details carry `isLocked`, `lockReason`, `lockedUntil`, `lockedAt`; the three lists accept `locked=true|false`;
  `POST /admin/users/{id}/unlock` (A + MFA, any role, idempotent 200, 404 if unknown, audit `USER_UNLOCKED`).
- **Migrations:** `P11PlatformSettingsAndLocks`, `P11AuditPlatformSettings`, `P11TokenMaxAttempts`, `P11LockRevokedReason`, `P11LockChecks`.
