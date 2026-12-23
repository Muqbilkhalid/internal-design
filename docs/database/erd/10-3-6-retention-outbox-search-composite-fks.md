<!-- Part 10 of 10 of erd.md (database/erd.md). Contents: ../erd.md. Continues §3 from part 8 -->
## 3. Cross-cutting design, continued (v1.1)

### 3.6 Retention and purge (DBA-1, DBA-10, DBA-12, DBA-14)

**Principle.** Periods are rows in `app.retention_policies` (§2.13), never constants. The jobs read them; the protection
triggers read them as the minimum row age (§3.1). A purge needs **all** of: connection as a member of
`platform_retention`, `SET LOCAL app.retention_purge = 'on'` set by the purge procedure, a row older than the period.
Hangfire jobs for the purge run on the Worker with the separate `platform_retention` connection string.

**Per-rule jobs** (nightly, Asia/Riyadh off-peak, batches of ≤ 5,000 rows, short pause between batches,
`statement_timeout` 5 min on the role):

| policy_key | Job | Notes |
|---|---|---|
| `NOTIFICATIONS`, `OTP_REQUESTS`, `REFRESH_TOKENS`, `USER_ACTION_TOKENS`, `USER_DEVICES_*`, `OUTBOX_PROCESSED`, `OUTBOX_DEAD`, `SECURITY_EVENTS` | `DELETE ... WHERE id IN (SELECT id ... WHERE <time column> < now() - retain_for LIMIT 5000)` | Time indexes from DBA-10 (BRIN on `notifications.created_at`, `security_events.occurred_at`; btree on `otp_requests.created_at`, `user_action_tokens.expires_at`). `security_events` goes through the trigger exception |
| `ORPHAN_UPLOADS` | storage object deleted first, then `files` row (or `storage_deleted_at`) | Also picks up files of deleted drafts through `files.delete_requested_at` (DBA-14) |
| `DRAFT_INACTIVE` + `DRAFT_PURGE_NOTICE` | Day 0: insert `draft_purge_notices` + in-app notification; after the notice period, delete the draft (children CASCADE, files marked for deletion) | Never-submitted drafts only; no protected rows |
| `ACCOUNT_CLOSED` | Runs the §3.4 anonymization routine | Not a delete of `users` |
| `PROJECT_CLOSED`, `AUDIT_LOG` | **Project purge procedure** below; non-project `audit_log` rows by plain batched delete | Trigger exception |

**Project purge procedure** `app.purge_project(p_project_id uuid)`; `SECURITY INVOKER` (runs with the caller's
rights, so only `platform_retention` can succeed). The Worker selects up to 200 projects per night
(`closed_at < now() - (SELECT retain_for FROM app.retention_policies WHERE policy_key='PROJECT_CLOSED')`) and calls it
once per project, **one transaction per project**:

1. Guard: project is COMPLETED/CANCELLED and old enough, else raise (fail closed). `SET LOCAL app.retention_purge = 'on'`.
2. Storage objects of the project's files are deleted **before** the call (idempotent; a failure leaves the rows for
   the next run). Infected-file rows are removed in step 3 with the rest.
3. Delete in this fixed order (children first, so every `RESTRICT` FK stays valid and no `CASCADE` is needed):
   `notifications` (by project / service) → `ratings` → `chat_message_attachments` → `chat_read_markers` →
   `chat_messages` → `conversations` → `deliverables` → `delivery_rounds` → `info_request_attachments` →
   `service_info_requests` → `service_reminders` → `assignment_history` → `UPDATE project_services SET
   current_assignment_id = NULL, current_freelancer_id = NULL, linked_design_service_id = NULL` →
   `service_status_history` → `service_assignments` → `project_references` → `project_spaces` → `project_styles` →
   `audit_log` (rows with this `project_id`) → `project_services` → `files` → `projects`.
4. After the commit, insert one `audit_log` row `PROJECT_PURGED` as System (`project_id = NULL`; `entity_id` = project
   id, reference in `new_values`). It follows the `AUDIT_LOG` period.

Ratings are purged with their project (Tech Lead decision; a freelancer's average therefore covers 5 years). If the PO
wants ratings to survive, the change is: `ratings.project_id` / `project_service_id` nullable, `ON DELETE SET NULL`,
and step 3 skips `ratings`. It is a client/PO question (§6 P-17).

**Grants** are in §3.1(c). The `platform_retention` role cannot UPDATE `retention_policies` or disable triggers.
**Alerts:** a job fails loudly (alert, no retry loop) if a policy row is missing, if a batch exceeds 30 min (DBA-20
threshold), or if the trigger refuses a delete.

### 3.7 Outbox and dispatch lease (DBA-4)

`outbox_messages` and `notification_dispatches` use the row's own `next_attempt_at` as the claim expiry. No separate
lock column, no extra index.

```sql
-- dispatcher poll + claim: one short transaction (the send happens after the commit)
WITH due AS (
    SELECT id FROM app.outbox_messages
    WHERE status IN ('PENDING','FAILED','PROCESSING') AND next_attempt_at <= now()
    ORDER BY next_attempt_at
    LIMIT 50
    FOR UPDATE SKIP LOCKED)
UPDATE app.outbox_messages m
SET status = 'PROCESSING', attempts = m.attempts + 1, next_attempt_at = now() + interval '5 minutes'
FROM due WHERE m.id = due.id
RETURNING m.*;
```

- Success: `status = 'PROCESSED'`, `processed_at = now()`. Failure: `status = 'FAILED'`,
  `next_attempt_at = now() + back-off(attempts)`; at `attempts >= 8` (configuration) the row becomes `DEAD` and an alert fires.
- A worker that crashes after the claim leaves the row `PROCESSING`; it is due again after 5 minutes and is picked up
  by the same poll (the due index includes `PROCESSING`). Delivery is **at least once**: handlers are idempotent.
- `notification_dispatches` follows the same pattern with the status `SENDING`; the provider receives
  `idempotency_key` (`uq_notification_dispatches__key`), so a second send is safe.
- Both tables have `fillfactor = 80` and aggressive autovacuum (§3.1(d)): every claim is an UPDATE.

### 3.8 Arabic search (DBA-5)

1. **Database creation** (§3.1(a)): `ENCODING 'UTF8'` and a UTF-8 `LC_CTYPE` (`en_US.UTF-8` or the PG 17 builtin
   `C.UTF-8`), never `C`/`POSIX`: `pg_trgm` ignores characters that `LC_CTYPE` does not classify as letters, and
   `LC_CTYPE` cannot be changed after creation. Acceptance test in the environment checklist:
   `SELECT show_trgm('مجلس رجال')` is not `{}`. (ICU is not required for `pg_trgm`; it may be added for sorting.)
2. **Normalization function** (first migration, `platform_owner`):

```sql
CREATE FUNCTION app.normalize_search(t text) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE
RETURN lower(regexp_replace(
    translate(t,
        U&'\0623\0625\0622\0671\0649\0629' || U&'\0660\0661\0662\0663\0664\0665\0666\0667\0668\0669'
                                           || U&'\06F0\06F1\06F2\06F3\06F4\06F5\06F6\06F7\06F8\06F9' || U&'\0640',
        U&'\0627\0627\0627\0627\064A\0647' || '0123456789' || '0123456789'),
    '[ً-ٰٟ]', '', 'g'));
-- alef forms (أ إ آ ٱ) → ا; ى → ي; ة → ه; Arabic-Indic (U+0660–0669) and Persian (U+06F0–06F9) digits → 0–9;
-- tatweel (ـ) removed; tashkeel only (U+064B–U+065F and U+0670) removed by the regexp; lower-case for Latin text.
-- (v1.1 fix, review M2-1: the old range U+064B–U+0670 also deleted the Arabic-Indic digits.)
```

   The translate target string has 26 characters for 27 source characters on purpose: tatweel is the **last** source
   character and has no target, so it is deleted. The C# twin is `Platform.SharedKernel.SearchText.Normalize`
   (unit-tested against the same samples). (The DBA's proposal in dba-review DBA-5 mapped `ة` to itself in the target string;
   fixed here so it behaves as its own comment says.) Acceptance tests in the migration:
   `normalize_search('إسلامـي') = normalize_search('اسلامي')` and `normalize_search('مدرسة') = normalize_search('مدرسه')`, plus (M2-1) `normalize_search('٢٠٢٥') = '2025'` and `normalize_search('محمّد') = normalize_search('محمد')`.
   Hamza on waw/yeh (`ؤ`, `ئ`) is deliberately kept (not in Phase 1 scope); add it to the function only on a client request.
3. **Generated columns carry the trigram indexes:** `projects.title_search`, `users.full_name_search` (`text`,
   `GENERATED ALWAYS AS (app.normalize_search(...)) STORED`) with
   `USING gin (<col> gin_trgm_ops)` (`ix_projects__title_search_trgm`, `ix_users__full_name_search_trgm`).
   Lookup tables: `uq_<table>__name_ar` is a unique index on `app.normalize_search(name_ar)`, so near-duplicate
   Arabic names are rejected.
4. **Queries:** the API normalizes the search term with the same rules (a C# `SearchText.Normalize` covered by a unit
   test against the SQL function with the same sample list) and queries `title_search ILIKE '%' || @term || '%'`
   (or `%` / `<->` similarity). Search terms under 3 characters use prefix match only.
5. EF Core: `HasComputedColumnSql("app.normalize_search(title)", stored: true)`; the property is read-only and never
   mapped in DTOs. Changing the function later = a new migration that rebuilds the generated columns (note it in the
   migration review checklist).

### 3.9 Composite foreign keys for denormalized copies (DBA-6, P-10)

Denormalized `project_id` / `project_service_id` copies (useful for timelines, DA-02 access checks) are guaranteed by
composite FKs to a supporting unique on the parent. `CanViewProject` reads `service_assignments.(freelancer_id,
project_id)`: a wrong copy would expose another client's project, so this is enforced in the database.

| Supporting unique (parent) | Child → composite FK (all `ON DELETE RESTRICT`) |
|---|---|
| `uq_project_services__id_project (id, project_id)` | `service_assignments (project_service_id, project_id)`, `service_status_history (project_service_id, project_id)`, `assignment_history (project_service_id, project_id)`, `ratings (project_service_id, project_id)` |
| `uq_service_assignments__id_service (id, project_service_id)` | `assignment_history (assignment_id, project_service_id)` |
| `uq_service_assignments__id_service_freelancer (id, project_service_id, freelancer_id)` | `project_services (current_assignment_id, id, current_freelancer_id)`: DEFERRABLE INITIALLY DEFERRED; MATCH SIMPLE, so skipped while `current_assignment_id IS NULL`; also guarantees `current_freelancer_id` = the assignment's freelancer |
| `uq_delivery_rounds__id_service (id, project_service_id)` | `deliverables (delivery_round_id, project_service_id)` |
| `uq_project_services__id_design_type` (P-10, generated `linked_design_type`) | `project_services (linked_design_service_id, 'DESIGN')`: the linked service must be a DESIGN service of the same project (BR-08) |

- Existing indexes leading with `project_service_id` / `delivery_round_id` serve these FKs; no extra index.
- EF Core: `HasOne(...).WithMany().HasForeignKey(x => new { x.ProjectServiceId, x.ProjectId })
  .HasPrincipalKey(p => new { p.Id, p.ProjectId })`.
- **P-10 fallback:** a generated column inside a composite FK is supported by PostgreSQL 12+ with `RESTRICT`/`NO ACTION`
  (the design uses no `SET NULL` on it). The **first migration proves it** (ER-10). If the provider or EF Core
  refuses, the fallback is the constraint trigger `trg_project_services_link_check`.
- The purge sets `current_assignment_id` and the link to NULL before deleting (§3.6 step 3), because of these FKs.

---

