<!-- Part 9 of 10 of erd.md (database/erd.md). Contents: ../erd.md -->
## 5. Coverage matrix (v1.1)

"Code: X" = enforced in application code at X (module/service), not by a table constraint.

### 5.1 Functional requirements
| ID | Tables / columns | Enforcement notes |
|---|---|---|
| FR-01 | `users.email/email_confirmed/password_hash`, `user_action_tokens(EMAIL_VERIFICATION)` | Code: Projects submit guard requires `email_confirmed` for email sign-ups |
| FR-02 | `users.mobile_e164/mobile_confirmed`, `otp_requests(SIGN_IN)` | Code: Identity OTP service (BR-23) |
| FR-03 | `external_logins` (GOOGLE/APPLE) | Code: ID-token validation |
| FR-04 | `uq_users__normalized_email`, `uq_users__mobile_e164`, `external_logins` PK, `provider_email_verified` | Code: link only on verified email/mobile |
| FR-05 | `role_grants(CLIENT)`, unique email/mobile, `trg_role_grants_client_exclusive` | Code: sign-up always grants CLIENT |
| FR-06 | `user_action_tokens(INVITATION)`, `users.invited_at`, `role_grants.granted_by` | |
| FR-07 | `user_action_tokens(PASSWORD_RESET)` | |
| FR-08 | `users.two_factor_enabled`, `otp_requests(MFA)`, `refresh_tokens.auth_methods` | Code: `AdminMfa` policy |
| FR-09 | `role_grants` (active) | Code: claims factory + per-request policy |
| FR-10 | `users.status/anonymized_at`, §3.4 | Code: deletion guard on service statuses |
| FR-11 | `users.preferred_language` | |
| FR-12 | `users`, `role_grants(FREELANCER)`, `freelancer_profiles.bio`, `freelancer_work_roles`, `freelancer_services`, `freelancer_cities` | |
| FR-13 | same + `users.status`; `audit_log` | Code: BR-22 check via `ix_service_assignments__freelancer_state` |
| FR-14 | `role_grants(ADMIN)`, `users.status` | |
| FR-15 | `users.status/status_reason` | |
| FR-16 | `users.status`, `refresh_tokens.revoked_at` | Code: sign-in refuses non-ACTIVE; revoke tokens |
| FR-17 | `v_freelancer_overview` | |
| FR-18 | Seed §4.1 | |
| FR-19 | `catalog_services` (all columns), `trg_catalog_services_guard` | |
| FR-20 | `catalog_services.is_active` | Code: only active services can be added |
| FR-21 | `property_types`, `design_styles`, `space_types`, `cities` | |
| FR-22 | `projects`, `project_spaces`, `project_styles`, `project_references`, `project_services` | |
| FR-23 | `ck_projects__submitted_required` | Code: ≥1 service at submit |
| FR-24 | `projects.status = DRAFT`; CASCADE to draft children | Code: delete only DRAFT |
| FR-25 | `projects.reference`, `project_services.reference/service_no`, `reference_counters` | §3.3 |
| FR-26 | `projects.work_started_at` | Code: edit guard |
| FR-27 | `project_services` inserted on ACTIVE project + T-01/T-02 history | Code: not on COMPLETED/CANCELLED projects |
| FR-28 | `project_services`, `delivery_rounds`, `service_status_history`, `conversations` | |
| FR-29 | `project_services.catalog_service_id` | |
| FR-30 | `linked_design_service_id` + composite FK; `project_references(CLIENT_DESIGN)` | Code: REQUIRED → link or client design at submit |
| FR-31 | nullable `linked_design_service_id` | |
| FR-32 | single FK column (≤1 design); many impl → same design allowed | |
| FR-33 | `project_services` status/freelancer/revisions; `delivery_rounds`; history; `ratings` | |
| FR-34 | `project_services.client_note` | |
| FR-35 | `ix_project_services__queue` | |
| FR-36 | `service_assignments(ADMIN_ASSIGNMENT)`, `assignment_history(OFFERED)` | Code: BR-04 eligibility |
| FR-37 | `service_assignments.decline_reason/responded_at`, T-05 history | |
| FR-38 | `v_freelancer_overview`, `ix_service_assignments__project_declines` | |
| FR-39 | `service_assignments(REASSIGNMENT).previous_freelancer_id`, T-21 history | BR-27: rounds and counters stay on the service |
| FR-40 | `service_assignments.last_reminder_at`, `ix_service_assignments__offer_reminder` | Code: Hangfire job |
| FR-41 | `service_info_requests`, `info_request_attachments`, `awaiting_return_status` | |
| FR-42 | `delivery_rounds`, `deliverables`, `files` | |
| FR-43 | `delivery_rounds.status/delivered_at`, T-13/T-15 | Code: BR-16 guard |
| FR-44 | `delivery_rounds.reviewed_*/revision_comment`, T-14/T-16 | |
| FR-45 | `revisions_used/revisions_allowed` + `ck_project_services__revisions` | Code: T-14 guard |
| FR-46 | `revisions_allowed`, `audit_log(EXTRA_REVISIONS_GRANTED)` | |
| FR-47 | `trg_deliverables_frozen` | |
| FR-48 | status `WAITING_FOR_DESIGN`, `ck_project_services__waiting_linked` | |
| FR-49 | `ix_project_services__linked_design`, `is_handover_offer`, `service_assignments(HANDOVER_OFFER)`, `triggered_by_service_id` | Code: eligibility (BR-10) |
| FR-50 | status `PENDING_CLIENT_APPROVAL`, assignment state `AWAITING_CLIENT_APPROVAL`, `client_responded_at` | |
| FR-51 | `CLIENT_DECLINED` / `DECLINED` states, T-05/T-10 | |
| FR-52 | one assignment per service | Code: batch endpoint, one transaction |
| FR-53 | `conversations` (unique project) | Code: participants from DA-02 |
| FR-54 | `chat_messages`, `chat_message_attachments`, hide columns, `trg_chat_messages_immutable`, `audit_log` | |
| FR-55 | `chat_read_markers.last_read_seq`, `chat_messages.seq` | |
| FR-56 | `uq_chat_messages__conv_seq` (fast fetch) | Code: SignalR |
| FR-57 | `outbox_messages`, `notification_dispatches`, `notifications`, `user_devices` | |
| FR-58 | `notifications.read_at`, links `project_id/project_service_id` | |
| FR-59 | `notification_preferences` (only CHAT_MESSAGES / REMINDERS) | |
| FR-60 | `users.preferred_language`, `notifications.template_key/params` | |
| FR-61 | `ratings.stars` CHECK 1..5, `comment` | |
| FR-62 | `uq_ratings__service`, `trg_ratings_immutable` | |
| FR-63 | `ratings` | Code: admin-only endpoints (OQ-5) |
| FR-64 | `ratings.comment_hidden*`, `audit_log(RATING_COMMENT_HIDDEN)` | |
| FR-65 | indexes on `projects` (client, status, city, trigram), `project_services` (status, catalog, freelancer), `service_assignments` | Code: `IAccessPolicy` filter |
| FR-66 | `service_status_history`, `assignment_history` | |
| FR-67 | partial indexes queue/pending/on-hold/revision-limit, `v_freelancer_overview` | |
| FR-68 | `ix_project_services__freelancer_status`, `ix_service_assignments__freelancer_state` | No rating (OQ-5) |
| FR-69 | `name_ar/name_en`, `preferred_language` | Code/templates: UI, email, push, SMS texts |
| FR-70 | `numeric` SAR columns, `timestamptz` UTC, E.164 CHECK | Code: Hijri/time zone display |
| FR-71 | `name_ar/name_en` on catalog and lookups; user text as typed | |

### 5.2 Business rules
| ID | Tables / columns | Enforcement notes |
|---|---|---|
| BR-01 | unique email/mobile on `users`; `trg_role_grants_client_exclusive` | Code: sign-up check, neutral error |
| BR-02 | `role_grants.granted_by` (admin) | Code: no freelancer sign-up endpoint |
| BR-03 | `freelancer_work_roles` PK + `trg_freelancer_work_roles_min_one` | Code |
| BR-04 | `freelancer_work_roles`, `freelancer_services`, `freelancer_cities`, `users.status` | Code: Assignments eligibility (city = warning) |
| BR-05 | `uq_project_services__project_catalog` (partial, `WHERE status <> 'CANCELLED'`, ER-4) | Code: ≥1 service at submit |
| BR-06 | `uq_service_assignments__one_open`, `current_freelancer_id` | |
| BR-07 | `catalog_services.is_active` | Code: Projects add-service |
| BR-08 | composite link FK (same project, DESIGN), `project_references(CLIENT_DESIGN)` | Code: submit validation |
| BR-09 | `WAITING_FOR_DESIGN` + `ck_project_services__waiting_linked` | Code: Workflow guard on T-03 |
| BR-10 | `service_assignments(HANDOVER_OFFER)`, `is_handover_offer` | Code: T-16 effects |
| BR-11 | `PENDING_CLIENT_APPROVAL`, `ck_project_services__pca_is_handover`, assignment states | Code: T-08/T-09/T-10 |
| BR-12 | `revisions_used/allowed` + CHECK | Code: T-14 guard; counter over service life |
| BR-13 | `transition_code` CHECK, status CHECKs | Code: `ServiceTransitions` table |
| BR-14 | `service_status_history.reason`, `assignment_history.reason` | Code: required-reason flag per transition |
| BR-15 | `completed_at/cancelled_at` | Code: no transition from final states |
| BR-16 | `deliverables` per `delivery_round` | Code: T-13/T-15 guard |
| BR-17 | `projects.client_id`, `service_assignments` open state | Code: `IAccessPolicy` |
| BR-18 | `service_assignments.state = WITHDRAWN`, T-21 reason | Code: write access only for open assignment |
| BR-19 | `ix_project_services__linked_design`, T-20/T-22 | Code: cancel options `cancel|unlink` |
| BR-20 | `uq_ratings__service`, `ratings.client_id` | Code: COMPLETED + owner |
| BR-21 | budget/date columns informational only | No financial tables |
| BR-22 | `ix_service_assignments__freelancer_state` | Code: deactivate guard |
| BR-23 | `users.mobile_e164` | Code: `+9665` check on OTP |
| BR-24 | `projects.status` | Code: Workflow recalculation in same transaction |
| BR-25 | T-16 actor CLIENT only in history | Code: transition table actor |
| BR-26 | single `ADMIN` role, no sub-levels | |
| BR-27 | rounds/deliverables/history keyed by `project_service_id`, `delivery_rounds.freelancer_id` | |

### 5.3 Audit requirements
| ID | Tables / columns | Notes |
|---|---|---|
| AUD-01 | `service_status_history` (from/to, actor user + role or SYSTEM, occurred_at, reason, transition_code) | |
| AUD-02 | `service_assignments` + `assignment_history` (from/to freelancer, actor, type, response + reason + time) | |
| AUD-03 | `actor_type = SYSTEM`, `trigger_event`, `triggered_by_service_id`, `ck_..._system_trigger` | |
| AUD-04 | Grants + `tg_append_only` triggers (§3.1); the only delete path is the guarded retention purge (role + flag + age from `retention_policies`, §3.6) | Retention: 5 years after project closure |
| AUD-05 | `service_status_history.freelancer_id`, `assignment_history.to_freelancer_id` | Code: timeline filter per audience |
| AUD-06 | `audit_log` (catalog, lookups, work roles, services, cities, account status) with masked old/new values | |
| AUD-07 | `audit_log` (EXTRA_REVISIONS_GRANTED, CHAT_MESSAGE_HIDDEN, RATING_COMMENT_HIDDEN) + `ck_audit_log__reason`; hide columns on `chat_messages`/`ratings` | |
| AUD-08 | `security_events` (sign-in, OTP, reset, deletion …) | |

---

## 6. Open points for the Tech Lead / DBA (v1.1)

### 6.0 Status

Decided by the Tech Lead (erd-review ER-1..ER-17) or closed by the DBA review in v1.1: **P-1, P-2, P-3, P-4, P-5, P-6,
P-7, P-8 (design), P-9, P-10 (design; proof in the first migration), P-11, P-13, P-14, P-16**. Still open:

| # | Open item | Owner | Needed before |
|---|---|---|---|
| P-8 | Confirm the retention **values** (`confirmed = false` in the seed): 5 years after closure, security events 24 months, OTP 30 days, drafts 12 months + 30-day notice | Client / PDPL counsel | Go-live (changing a value is a data update, no code) |
| P-9 | Free text in history may hold personal data; accepted, to be stated in the privacy policy (with the 30/90-day backup remark) | PM / client | Privacy policy |
| P-12 | `pg_trgm` + UTF-8 `LC_CTYPE` on the chosen KSA provider; `EFCore.NamingConventions` build for EF Core 10 | DevOps / backend | Provider choice (Q-1); first migration |
| P-15 | Index validation with `EXPLAIN` on the 5-year dataset (DBA-21) | DBA + backend | Build phase, before go-live |
| P-17 | **New:** must ratings survive the 5-year project purge (§3.6)? Default: purged with the project | PO | Before the purge job is built |
| P-18 | **New:** is a self-transition ever legal for `service_status_history.from_status = to_status` (DBA-15)? Default: no CHECK added | Tech Lead | First migration |

Full original list (design proposals as written in v0.9, changed rows marked):

| # | Point | Proposal in this design |
|---|---|---|
| P-1 | **Nested return states.** A service can go IN_PROGRESS → AWAITING_CLIENT → ON_HOLD (T-17) → resume to AWAITING_CLIENT (T-18) → reply (T-12). A single `resume_status` loses the AWAITING_CLIENT return target. | Two columns: `resume_status` (ON_HOLD) and `awaiting_return_status` (AWAITING_CLIENT). Confirm, and update architecture §4.1. |
| P-2 | **Service status before submission.** SRS has no state for services of a draft project. | Extra value `DRAFT` (no history row, no transition id). Alternative: nullable `status`. |
| P-3 | **When the project reference is assigned.** | At draft creation (gaps from deleted drafts accepted). Alternative: at submit, with `reference` nullable while DRAFT. |
| P-4 | **BR-05 vs cancelled services.** Strict unique `(project_id, catalog_service_id)` means a cancelled D-01 cannot be requested again in the same project (BR-15 says "new service"). | **Changed in v1.1 (ER-4):** partial unique `WHERE status <> 'CANCELLED'`; a cancelled service can be requested again. |
| P-5 | **ASP.NET Identity mapping.** `IdentityUserContext` without Identity roles; `user_claims`/`user_tokens` kept but unused; `user_name = id`. | Confirm, or implement custom `IUserStore` to drop the two tables. |
| P-6 | **Assignments model.** Tech Lead named only `assignment_history`. This design adds mutable `service_assignments` (current offer state) + append-only `assignment_history` (events), because AUD-02's "response + time" arrives later than the offer and append-only rows cannot be updated. | Confirm. |
| P-7 | **DA-02 after COMPLETED.** Does the freelancer of a completed service keep project/chat access? | Read-only access like a past freelancer (own deliverables + history), no new chat. Assignment state `COMPLETED` makes either rule possible. |
| P-8 | **Retention periods.** | **Changed in v1.1:** all periods are rows in `retention_policies` (§2.13, §3.6): `otp_requests` 30 days, `security_events` 24 months, tokens, outbox, notifications, drafts and the 5-year project purge as in dba-review §3.1. Values are proposals (`confirmed = false`) until the client / PDPL counsel confirm. |
| P-9 | **Free text in history** (reasons, info-request questions, chat bodies, rating comments) may contain personal data typed by users; anonymization does not touch them. | Accept (history integrity, AUD-04). State it in the privacy policy. |
| P-10 | **Generated column in a composite FK** (`linked_design_type`). | Verify in the first migration; fallback = constraint trigger `trg_project_services_link_check`. |
| P-11 | **BR-01 / BR-03 triggers** (`trg_role_grants_client_exclusive`, `trg_freelancer_work_roles_min_one`). | Keep as DB safety nets in addition to code, or drop for simplicity. |
| P-12 | **Extensions and naming package.** `pg_trgm` on the chosen KSA managed PostgreSQL (Q-1); `EFCore.NamingConventions` for EF Core 10. | Check both once the provider is chosen. |
| P-13 | **Workload definition** (FR-17, FR-38). | `open_workload` = assignments in AWAITING_CLIENT_APPROVAL or ACTIVE; pending offers shown separately. |
| P-14 | **Schema per module?** | Single schema `app` + `hangfire` for Phase 1; module ownership is documented (§0.1) and checked by architecture tests. Splitting into schemas later is a rename migration. |
| P-15 | **Indexes to validate under load** (NFR-06/07): trigram search, unread counters, `v_freelancer_overview`. | DBA to review with `EXPLAIN` on generated volume (5,000 clients, 1,000 projects/month) during the build. |
| P-16 | **Architecture doc alignment.** Field names here: `linked_design_service_id`, `is_handover_offer` (DTO `isHandoverOffer`), architecture §4.3 says `is_handover`. | Use `is_handover_offer`; Tech Lead to align §4.3. |
