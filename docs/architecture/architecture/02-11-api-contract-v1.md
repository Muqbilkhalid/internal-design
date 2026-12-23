<!-- Part 2 of 2 of architecture.md (architecture/architecture.md). Contents: ../architecture.md -->
## 11. API contract (v1)

> **v1.1 (2026-12-18):** additions G1–G14, request bodies, dashboard DTOs and the settled DRAFT / FR-27 rules are in
> [03-11-5-contract-additions.md](03-11-5-contract-additions.md) (§11.5, §11.6). Where they differ, §11.5/§11.6 win.

Base URL `/api/v1`. JSON, camelCase. Auth: `Authorization: Bearer <jwt>`. Paging: `?page=1&pageSize=20` (max 100),
response `{ items, page, pageSize, total }`. Sorting: `?sort=-submittedAt`. Ids are UUIDs; human references
(`PRJ-2026-000123`, `PRJ-2026-000123-S02`) are separate fields.

Roles column: **C** client · **F** freelancer · **A** admin (MFA) · **P** public. "own" / "asg" = record-level rule (§3).

### 11.1 Endpoints

**Auth and account**
| Method & path | Role | Purpose |
|---|---|---|
| POST `/auth/register/email` | P | Client sign-up (name, email, password, lang, consent) |
| POST `/auth/verify-email` | P/C | Verify with code or link token |
| POST `/auth/login/email` | P | Email + password → tokens (or `mfaRequired` for admins) |
| POST `/auth/otp/request` · `/auth/otp/verify` | P | Mobile OTP sign-in / sign-up |
| POST `/auth/external/google` · `/auth/external/apple` | P | ID token sign-in / sign-up |
| POST `/auth/mfa/verify` | P (mfa token) | Admin second factor |
| POST `/auth/refresh` · `/auth/logout` | any | Rotate / revoke refresh token |
| POST `/auth/password/forgot` · `/auth/password/reset` | P | Reset by email |
| POST `/auth/invitations/accept` | P | Freelancer/admin set password |
| GET/PATCH `/me` | any | Profile, language, notification preferences |
| POST `/me/logins/{provider}` · DELETE `/me/logins/{id}` | any | Link / unlink sign-in methods |
| POST/DELETE `/me/devices` | C | Register / remove push token |
| DELETE `/me` | C | Delete account (FR-10) |
| GET `/me/data-export` | any | PDPL access request |

**Catalog and lookups**
| GET `/catalog/services` | P | Active services (AR/EN) |
|---|---|---|
| GET `/lookups/{type}` | P | property-types, styles, space-types, cities |
| GET/POST/PUT `/admin/catalog/services[/{id}]` · POST `.../{id}/stop` · `.../{id}/reactivate` | A | Manage catalog (FR-19, FR-20) |
| GET/POST/PUT `/admin/lookups/{type}[/{id}]` | A | Manage lookups (FR-21) |

**Projects and services**
| Method & path | Role | Purpose |
|---|---|---|
| GET `/projects` | C own · F asg · A all | Role-filtered list + filters (FR-65) |
| POST `/projects` | C | Create draft |
| GET `/projects/{id}` | C own · F asg · A | Detail (shaped per audience) |
| PUT `/projects/{id}` | C own | Edit (draft, or until first service IN_PROGRESS, FR-26) |
| DELETE `/projects/{id}` | C own | Delete draft |
| POST `/projects/{id}/submit` | C own | Submit → T-01 / T-02 per service |
| POST `/projects/{id}/services` | C own | Add service (draft or ACTIVE project, FR-27) |
| DELETE `/projects/{id}/services/{sid}` | C own | Remove a service from a draft |
| POST `/projects/{id}/references` · DELETE `.../{refId}` | C own | Reference files / links |
| GET `/services/{sid}` | C own · F asg · A | Service detail + `allowedActions` + `version` |
| GET `/services/{sid}/history` | C own · F asg · A | Timeline, filtered per AUD-05 |
| POST `/services/{sid}/actions/{action}` | per action | Execute a transition (§11.2) |
| POST `/projects/{id}/handover-approvals` | C own | Approve / decline several hand-overs at once (FR-52) |

**Assignment (admin)**
| GET `/admin/queue` | A | SUBMITTED services, oldest first (FR-35) |
|---|---|---|
| GET `/admin/services/{sid}/candidates` | A | Eligible freelancers + workload, rating, city warning, past declines (FR-38) |
| POST `/services/{sid}/actions/assign` · `.../reassign` | A | T-03 / T-21 |
| POST `/admin/services/{sid}/extra-revisions` | A | Grant rounds + reason (FR-46) |

**Deliverables**
| GET `/services/{sid}/deliveries` | C own · F asg/past-own · A | Rounds with deliverables |
|---|---|---|
| POST `/services/{sid}/deliverables` | F asg | Add file (after upload) or link to the open draft round |
| DELETE `/services/{sid}/deliverables/{id}` | F asg | Remove an undelivered draft item only (FR-47) |

**Files**
| POST `/files/upload-sessions` | any | Presigned PUT (validated type/size/purpose) |
|---|---|---|
| POST `/files/{id}/complete` | uploader | Mark uploaded → scan |
| GET `/files/{id}/url` | record access | Presigned GET (5 min) |

**Chat**
| GET `/projects/{id}/messages?before=` | C own · F asg · A | Cursor-paged messages |
|---|---|---|
| POST `/projects/{id}/messages` | C own · F asg · A | Send (text + file ids) |
| POST `/projects/{id}/messages/read` | same | Mark read up to message id |
| POST `/admin/messages/{mid}/hide` | A | Hide + reason (AUD-07) |
| Hub `/hubs/realtime` | any | Events: `messageCreated`, `notificationCreated`, `serviceChanged` |

**Ratings**
| POST `/services/{sid}/rating` | C own, COMPLETED, once | 1–5 + comment (FR-61, FR-62) |
|---|---|---|
| GET `/admin/ratings` · `/admin/freelancers/{id}/ratings` | A only | OQ-5: admins only |
| POST `/admin/ratings/{id}/hide-comment` | A | FR-64 |

**Notifications**
| GET `/notifications` · POST `/notifications/{id}/read` · POST `/notifications/read-all` | any | In-app list (FR-58) |
|---|---|---|

**Users (admin)**
| GET/POST/PUT `/admin/freelancers[/{id}]` | A | Create (invite), roles, services, cities, bio (FR-12, FR-13) |
|---|---|---|
| POST `/admin/freelancers/{id}/deactivate` · `/reactivate` | A | BR-22 check |
| GET/POST `/admin/admins` · POST `.../{id}/deactivate` | A | FR-14 |
| GET `/admin/clients` · POST `.../{id}/deactivate` · `/reactivate` | A | FR-15 |
| GET `/admin/audit-log` | A | AUD-06..08 |

**Dashboards**
| GET `/dashboard/client` · `/dashboard/freelancer` · `/admin/dashboard` | C · F · A | FR-67, FR-68 (freelancer dashboard has **no** rating, OQ-5) |
|---|---|---|

### 11.2 Service actions → transitions
`POST /services/{sid}/actions/{action}` with body `{ "version": "<xmin>", "reason": "...", ... }`.

| action | Transition(s) | Actor | Extra body |
|---|---|---|---|
| `assign` | T-03 | A | `freelancerId` |
| `accept` | T-04 or T-08 (hand-over) | F asg | — |
| `decline` | T-05 | F asg | `reason` |
| `approve-implementer` | T-09 | C own | — |
| `decline-implementer` | T-10 | C own | `reason` |
| `ask-client` | T-11 | F asg | `reason` (question) |
| `reply` | T-12 | C own | `text`, optional `fileIds` |
| `deliver` | T-13 / T-15 | F asg | `note` |
| `request-revision` | T-14 | C own | `reason` |
| `accept-delivery` | T-16 (+T-06/T-07 on linked) | C own | — |
| `hold` / `resume` | T-17 / T-18 | A | `reason` (hold) |
| `cancel` | T-19 (C own) / T-20 (A) | C own / A | `reason`, `linkedAction: cancel|unlink` (BR-19; `unlink` admin only) |
| `reassign` | T-21 | A | `freelancerId`, `reason` |
| `unlink-design` | T-22 | A | `reason` |

T-01, T-02 run from `POST /projects/{id}/submit` and on adding a service to an ACTIVE project; T-06, T-07 are System only.

### 11.3 Main DTOs (shape)
```jsonc
// ServiceDetailDto
{ "id": "uuid", "reference": "PRJ-2026-000123-S02", "projectId": "uuid",
  "catalogService": { "id": "uuid", "code": "I-01", "nameAr": "…", "nameEn": "Full fit-out", "type": "Implementation" },
  "status": "PENDING_CLIENT_APPROVAL", "isHandoverOffer": true,
  "linkedDesignServiceId": "uuid|null",
  "currentFreelancer": { "id": "uuid", "displayName": "…" } /* no email/mobile (DA-03) */,
  "revisionsUsed": 1, "revisionsAllowed": 3,
  "clientNote": "…", "version": "1234", "allowedActions": ["approve-implementer","decline-implementer","cancel"],
  "updatedAt": "2026-12-17T08:00:00Z" }

// ProjectDetailDto (client/admin view; freelancer view hides address until accepted, never shows contacts)
{ "id": "uuid", "reference": "PRJ-2026-000123", "title": "…", "status": "ACTIVE",
  "propertyTypeId": "uuid", "cityId": "uuid", "district": "…", "addressText": "…", "location": { "lat": 0, "lng": 0 },
  "totalAreaM2": 320.5, "floors": 2, "spaces": [{ "spaceTypeId": "uuid", "count": 3, "areaM2": 20 }],
  "requirements": "…", "styleIds": ["uuid"], "styleNotes": "…", "productNotes": "…",
  "budgetFromSar": 50000, "budgetToSar": 80000, "expectedCompletionDate": "2027-06-30",
  "references": [{ "id": "uuid", "kind": "File|Link", "title": "…", "fileId": "uuid|null", "url": "…|null" }],
  "services": [ /* ServiceSummaryDto */ ], "unreadMessages": 2 }
```

### 11.4 Error format (RFC 9457)
```json
{ "type": "https://errors.platform.sa/status_changed", "title": "The service status changed. Refresh and try again.",
  "status": 409, "code": "status_changed", "traceId": "00-…",
  "errors": { "reason": ["required"] } }
```
| HTTP | When | `code` examples |
|---|---|---|
| 400 | Validation | `validation_failed` (+ `errors` by field) |
| 401 | No/expired token | `unauthenticated`, `token_expired` |
| 403 | Role or action not allowed on a visible record | `forbidden`, `mfa_required` |
| 404 | Not found or not visible | `not_found` |
| 409 | Concurrency / invalid transition | `status_changed`, `transition_not_allowed` |
| 422 | Business rule | `revision_limit_reached`, `no_new_deliverable`, `freelancer_not_eligible`, `identity_in_use` (only when linking a Google/Apple login already linked to another user; never on sign-up, P3M6-15), `account_has_active_work`, `design_not_completed` |
| 426 | App too old | `update_required` |
| 429 | Rate limit | `rate_limited` (+ `Retry-After`) |

---

## 12. NFR traceability

| NFR | Design decision (section) |
|---|---|
| NFR-01 Shared API | One API for web + mobile; `allowedActions` from the server (§1, §4.1) |
| NFR-02 RBAC + record level | Role policies + `IAccessPolicy` + DTO shaping + auth tests per endpoint (§3) |
| NFR-03 Security | HTTPS/HSTS, 15-min JWT + rotating refresh, PBKDF2, lockout, rate limiting (§2, §10) |
| NFR-04 OTP | 6 digits, 5 min, 5 attempts, 60 s, daily caps, Redis counters (§2) |
| NFR-05 Files | Allow-list, 100 MB, ClamAV scan, presigned URLs, links for bigger files (§5) |
| NFR-06 Performance | Indexed queries, paging, Redis cache for lookups/eligibility, SignalR for chat < 3 s; k6 load test in build phase (§6, build plan) |
| NFR-07 Capacity | 2+ API instances, managed PG; DBA sizing in `docs/database/dba-review.md` |
| NFR-08 Availability/backup | Multi-zone, HA PG, daily backup 30 d + PITR, restore drill (§8) |
| NFR-09 Platforms | React responsive web; Flutter Android 8+ / iOS 15+ (§1, tech-stack) |
| NFR-10 Localization | UTC storage, Asia/Riyadh display, AR/EN, RTL logical CSS / Directional widgets (§9) |
| NFR-11 Accessibility | WCAG 2.1 AA on web (design system + axe tests in CI); Flutter semantics + text scaling (coding standards) |
| NFR-12 Configurability | Catalog/lookups as data; one transition table (§4.1) |
| NFR-13 Privacy (PDPL) | Consent record, data export, deletion/anonymization, contact hiding, minimal cross-border data (§3, §10) |
| NFR-14 Residency | Saudi region for DB, files, backups, logs (§8) |
| NFR-15 Extensibility | users ↔ role_grants (M:N), organizations + memberships tables reserved; modular monolith (§1.2, ERD) |
| NFR-16 App stores | Apple sign-in, in-app deletion, contextual push permission (§2, §7) |
| NFR-17 Reliability | Transactional outbox + retries + dead letter (§7) |
| NFR-18 Concurrency | `xmin` optimistic concurrency, 409 `status_changed` (§4.1) |
| NFR-19 Observability | Serilog + OpenTelemetry + error tracking + health checks + security log (§10) |
| NFR-20 API versioning | `/api/v1`, `X-App-Version` + 426 forced update (§10) |
| NFR-21 Append-only | DB grants + triggers on history tables (§10.1) |

---

## 13. Decisions that need the client

| # | Question | Recommendation |
|---|---|---|
| Q-1 | Which Saudi cloud provider/region? (affects cost, managed services, contract) | Google Cloud `me-central2` (Dammam) or another KSA region with managed PostgreSQL + S3-compatible storage + Kubernetes. Ask for 2 quotes |
| Q-2 | Is it acceptable under PDPL that sign-in (Google/Apple), push (FCM/APNs) and possibly email pass through providers outside KSA, given we send no personal data in push and minimal data in email? | Accept, with the data minimisation in §7–§8; choose an email provider with a KSA/ME presence if one is available |
| Q-3 | Which Saudi SMS provider and email provider (OQ-9 says the client chooses)? We need accounts for staging by the start of the build | Shortlist two SMS providers with registered sender names; transactional email provider with good deliverability for AR content |
| Q-4 | Should the chat block or mask phone numbers/emails typed in messages (contact privacy, OQ-4)? | Not in Phase 1; admins can hide messages. Revisit if abuse is seen |
