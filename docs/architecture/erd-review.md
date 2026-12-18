# ERD review (Tech Lead)

| Item | Value |
|---|---|
| Reviewed | `docs/database/erd.md` (first version, backend developer, 2026-12-17) |
| Against | `docs/architecture/architecture.md` v1.0, `docs/analysis/srs-v0.2.md` + client answers OQ-1..OQ-11 (OQ-5: ratings admin-only) |
| Reviewer | Tech Lead / Architect |
| Date | 2026-12-17 |
| Verdict | **Approved with minor changes.** No blocking finding. The changes below are applied together with the DBA findings (M4 task t2) |

## What I checked
- Every SRS entity in §10 has a table; identity separated from roles (`users` ↔ `role_grants`), `organizations` and
  `memberships` reserved (NFR-15). ✔
- State machine support: all 11 SRS statuses in the CHECK, `resume_status`, `xmin` concurrency, history with
  transition code, actor type/role, reason, trigger event (AUD-01, AUD-03). ✔
- Append-only: DB grants + `tg_append_only` trigger on `service_status_history`, `assignment_history`, `audit_log`,
  `security_events`; separate migrator and retention roles (AUD-04, NFR-21). ✔
- Assignment model and BR-06 (partial unique "one open assignment per service"). ✔
- Hand-over: `is_handover_offer`, PENDING_CLIENT_APPROVAL only for hand-over (CHECK), `linked_design_service_id`
  restricted to a DESIGN service of the same project by composite FK. ✔
- Files (scan status, 100 MB CHECK), deliverables frozen after delivery (FR-47), ratings unique per service and
  admin-only reads (OQ-5), chat immutability with hide columns. ✔
- Anonymization without touching history; audit values masked. ✔
- Coverage matrix for FR, BR, AUD present. ✔
- Database access only through EF Core; raw SQL only inside migrations. ✔

## Findings

| # | Severity | Finding | Required change |
|---|---|---|---|
| ER-1 | Minor | P-1: nested return states. Correct; architecture said one column | **Accepted** `awaiting_return_status`. Architecture §4.1 updated |
| ER-2 | Minor | P-2: `DRAFT` value for services of unsubmitted projects | **Accepted.** No history row for DRAFT; T-01/T-02 write `from_status = NULL` |
| ER-3 | Minor | P-3: reference at draft creation leaves gaps | **Accepted** (references are not financial numbers) |
| ER-4 | Minor | P-4: `uq_project_services__project_catalog` is fully unique, so a cancelled service can never be requested again in the same project. BR-05 is still an SRS assumption | **Change** to a partial unique index `WHERE status <> 'CANCELLED'`. Code enforces BR-05 as written in the SRS. The client question is in the PM report (Q-5) |
| ER-5 | Minor | P-5: Identity mapping without Identity roles | **Accepted.** Keep `user_claims`/`user_tokens` (supported store, no custom code) |
| ER-6 | Minor | P-6: mutable `service_assignments` + append-only `assignment_history` | **Accepted.** Rule: every change to `service_assignments` writes one history row in the same transaction (architecture test) |
| ER-7 | Minor | P-7: access after COMPLETED | **Accepted:** read-only like a past freelancer (own deliverables + history), no new chat |
| ER-8 | Info | P-8: retention periods | DBA to confirm in `dba-review.md` |
| ER-9 | Minor | P-9: free text in history may hold personal data | **Accepted.** PM to add a line to the privacy policy |
| ER-10 | Minor | P-10: generated column inside a composite FK | **Accepted** with the trigger fallback; prove it in the first migration (build phase) |
| ER-11 | Minor | P-11: BR-01 / BR-03 DB triggers | **Keep both** as safety nets; code is the primary check |
| ER-12 | Info | P-12: `pg_trgm` and `EFCore.NamingConventions` | DevOps/DBA check after the cloud choice (Q-1) |
| ER-13 | Minor | P-13: workload definition | **Accepted** |
| ER-14 | Minor | P-14: single `app` schema | **Accepted** for Phase 1 |
| ER-15 | Info | P-15: indexes under load | DBA with `EXPLAIN` on generated data in the build phase |
| ER-16 | Minor | P-16: name `is_handover_offer` | **Accepted.** Architecture aligned |
| ER-17 | Minor | Client must not see the offered freelancer's name while the service is PENDING_ACCEPTANCE (design decision Q-UX-2) and ratings are admin-only (no N-20 to the freelancer) | No schema change. API shaping rule added to architecture §3. Notification N-20 goes to admins only |

## Approval
Approved for the DBA review. ER-4 is the only schema change I require; the backend developer applies it together with the
DBA findings in M4 t2 and records it in the ERD change log.
