<!-- Part 5 of 9 of erd.md (database/erd.md). Contents: ../erd.md -->
### 2.2 Users (freelancers)

#### `freelancer_profiles` [A] · xmin
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| user_id | uuid | NN | | PK, FK users RESTRICT |
| bio | text | null | | ≤ 1000 (FR-12) |

The admin-created freelancer = `users` row + `role_grants(FREELANCER)` + this row + ≥1 work role (FR-12, BR-02).

#### `freelancer_work_roles`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles(user_id) CASCADE |
| work_role | text | NN | | `CHECK IN ('DESIGNER','IMPLEMENTER')` |
| granted_at | timestamptz | NN | now() | |
| granted_by | uuid | null | | FK users |

- PK `(freelancer_id, work_role)`; `ix_freelancer_work_roles__role (work_role)`: candidate lists (FR-38). Kept
  (DBA-9 marked it optional; harmless at ≤ 400 rows).
- BR-03 "at least one": deferred constraint trigger `trg_freelancer_work_roles_min_one` (on DELETE, checks a row remains
  unless the profile is being deleted) + code. Kept by ER-11. **Write skew (DBA-11):** the function first runs
  `PERFORM 1 FROM app.freelancer_profiles WHERE user_id = OLD.freelancer_id FOR UPDATE;`. Changes logged in
  `audit_log` (AUD-06).

#### `freelancer_services`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles CASCADE |
| catalog_service_id | uuid | NN | | FK catalog_services RESTRICT |
| enabled_at | timestamptz | NN | now() | |
| enabled_by | uuid | null | | FK users |

- PK `(freelancer_id, catalog_service_id)`; `ix_freelancer_services__catalog (catalog_service_id)`: eligible candidates for a service (BR-04, FR-38).
- Consistency with work role (enabling I-xx needs IMPLEMENTER) is checked in code (cross-table).

#### `freelancer_cities`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| freelancer_id | uuid | NN | | FK freelancer_profiles CASCADE |
| city_id | uuid | NN | | FK cities RESTRICT |

- PK `(freelancer_id, city_id)`; `ix_freelancer_cities__city (city_id)`: city match warning and filter (BR-04, FR-17).

#### View `v_freelancer_overview` (FR-17, FR-38, FR-67)
Read-only view, not a table: per freelancer → status, work roles (array), enabled service ids, city ids,
`open_workload` = count of `service_assignments` in `AWAITING_CLIENT_APPROVAL`/`ACTIVE`, `pending_offers` = count in
`OFFERED`, `avg_rating`, `ratings_count`. Served by the indexes on `service_assignments` and `ratings`. At 200
freelancers a plain view is enough; a materialized view is not needed. **Admin-only** (OQ-5).

### 2.3 Catalog and lookups

#### `catalog_services` [A] · xmin (FR-18..FR-20, SRS §6.2)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app (seed: fixed) | PK |
| code | varchar(10) | NN | | `CHECK (code ~ '^[DI]-[0-9]{2,3}$')`. Immutable |
| name_ar | varchar(150) | NN | | |
| name_en | varchar(150) | NN | | |
| description_ar | text | null | | ≤ 2000 |
| description_en | text | null | | ≤ 2000 |
| service_type | text | NN | | `CHECK IN ('DESIGN','IMPLEMENTATION')` |
| design_requirement | text | NN | 'NONE' | `CHECK IN ('NONE','REQUIRED','OPTIONAL')` |
| is_active | boolean | NN | true | Stop/reactivate (FR-20) |
| display_order | integer | NN | 0 | `CHECK (display_order >= 0)` (DBA-15) |

- `uq_catalog_services__code (code)`.
- `ck_catalog_services__design_requirement`: `(service_type = 'DESIGN' AND design_requirement = 'NONE') OR
  (service_type = 'IMPLEMENTATION' AND design_requirement IN ('REQUIRED','OPTIONAL'))`.
- `ck_catalog_services__code_prefix`: `left(code,1) = CASE service_type WHEN 'DESIGN' THEN 'D' ELSE 'I' END`.
- `ix_catalog_services__active_order (display_order) WHERE is_active`: public catalog list.
- Trigger `trg_catalog_services_guard` (BEFORE UPDATE): raises if `code` changes, or if `service_type` changes while a
  `project_services` row uses the service (FR-19). Also checked in code.
- Every change is written to `audit_log` (AUD-06).

#### Lookups: `property_types`, `design_styles`, `space_types`, `cities` [A] (FR-21, FR-71)
Four tables with the same shape (separate tables so each FK points to the right list):

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app (seed: fixed) | PK |
| code | varchar(40) | NN | | `CHECK (code ~ '^[A-Z0-9_]+$')`, immutable (trigger as above) |
| name_ar | varchar(100) | NN | | |
| name_en | varchar(100) | NN | | |
| is_active | boolean | NN | true | Inactive = not offered for new projects; existing rows keep it |
| display_order | integer | NN | 0 | `CHECK (display_order >= 0)` (DBA-15) |

- `uq_<table>__code (code)`; `uq_<table>__name_en (lower(name_en))`; `uq_<table>__name_ar (app.normalize_search(name_ar))`
  (v1.1, DBA-5): no duplicate names, also not near-duplicate Arabic spellings (أ/ا, ة/ه, ى/ي, tashkeel). Expression
  index, created with `migrationBuilder.Sql`.
- `ix_<table>__active_order (display_order) WHERE is_active`: dropdowns.
- Changes logged in `audit_log` (AUD-06).

### 2.4 Projects

#### `reference_counters`
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| counter_key | varchar(20) | NN | | PK, e.g. `PRJ-2026` |
| last_value | bigint | NN | 0 | `CHECK (last_value >= 0)` |

See §3.3 for the generation statement.

#### `projects` [A] · xmin (FR-22..FR-28)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| reference | varchar(20) | NN | | `PRJ-YYYY-NNNNNN` (§3.3) |
| client_id | uuid | NN | | FK users RESTRICT |
| title | varchar(150) | NN | | Required even for a draft (list label) |
| status | text | NN | 'DRAFT' | `CHECK IN ('DRAFT','ACTIVE','COMPLETED','CANCELLED')`. Derived, written only by the Workflow module (BR-24) |
| property_type_id | uuid | null | | FK property_types RESTRICT |
| city_id | uuid | null | | FK cities RESTRICT |
| district | varchar(100) | null | | Personal (anonymized) |
| address_text | varchar(500) | null | | Personal (anonymized). Shown to the implementer only after acceptance (OQ-4) |
| location_lat | numeric(9,6) | null | | Optional map pin. `CHECK BETWEEN -90 AND 90`. Personal |
| location_lng | numeric(9,6) | null | | `CHECK BETWEEN -180 AND 180`. Personal |
| total_area_m2 | numeric(10,2) | null | | `CHECK > 0` |
| floors | smallint | null | | `CHECK BETWEEN 1 AND 200` |
| requirements | text | null | | ≤ 5000 |
| style_notes | text | null | | Free text styles (FR-22d), ≤ 1000 |
| product_notes | text | null | | "Required products" free text (FR-22h), ≤ 2000 |
| budget_from_sar | numeric(14,2) | null | | `CHECK >= 0` |
| budget_to_sar | numeric(14,2) | null | | `CHECK >= 0` |
| expected_completion_date | date | null | | Future date checked in code at save/submit (CHECK cannot use `now()`) |
| last_service_no | smallint | NN | 0 | Per-project service counter (§3.3) |
| submitted_at | timestamptz | null | | |
| work_started_at | timestamptz | null | | First service IN_PROGRESS → project fields locked for the client (FR-26) |
| closed_at | timestamptz | null | | Reached COMPLETED or CANCELLED. **Retention anchor**: purge after `PROJECT_CLOSED` (5 years, §3.6) |
| title_search | text | NN | generated | `GENERATED ALWAYS AS (app.normalize_search(title)) STORED` (DBA-5, §3.8) |

- `uq_projects__reference (reference)`.
- `ck_projects__budget_range`: `budget_from_sar IS NULL OR budget_to_sar IS NULL OR budget_from_sar <= budget_to_sar`.
- `ck_projects__submitted_required` (FR-23): `status = 'DRAFT' OR (submitted_at IS NOT NULL AND property_type_id IS NOT NULL
  AND city_id IS NOT NULL AND total_area_m2 IS NOT NULL AND requirements IS NOT NULL)`. "At least one service" is checked
  in code at submit (cross-table, BR-05).
- `ck_projects__closed`: `(status IN ('COMPLETED','CANCELLED')) = (closed_at IS NOT NULL)`.
- `ix_projects__client_created (client_id, created_at DESC)`: client's project list (FR-65, DA-01).
- `ix_projects__status_submitted (status, submitted_at DESC) WHERE status <> 'DRAFT'`: admin list with status filter (FR-65).
- `ix_projects__city (city_id)`, `ix_projects__property_type (property_type_id)`: filters + FK.
- `ix_projects__title_search_trgm` GIN (`title_search gin_trgm_ops`): search box (FR-65), Arabic-normalized (DBA-5).
- Reference search uses `=` or a prefix `LIKE 'PRJ-2026-0001%'` on `uq_projects__reference`, created with
  `varchar_pattern_ops` (v1.1; `ix_projects__reference_trgm` dropped, DBA-9).
- `ix_projects__closed (closed_at) WHERE closed_at IS NOT NULL`: retention purge selection (§3.6).
- `ix_projects__draft_inactive (updated_at) WHERE status = 'DRAFT'`: draft purge and 30-day notice (DBA-14, §3.6).

#### `draft_purge_notices` (v1.1, DBA-14)
Marks drafts that were told "this draft will be deleted in 30 days". Kept outside `projects` so the notice job does not
change `projects.updated_at` (the inactivity clock) or `xmin`.

| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| project_id | uuid | NN | | PK, FK projects CASCADE |
| notified_at | timestamptz | NN | now() | In-app notice (and email) sent |
| purge_after | timestamptz | NN | | `notified_at` + `DRAFT_PURGE_NOTICE` (30 days) |

- A notice is void when `projects.updated_at > notified_at` (the client edited the draft); the job deletes it and the
  clock restarts. No extra index (PK only; ≤ a few thousand rows).

#### `project_spaces` [A] (FR-22b)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE |
| space_type_id | uuid | NN | | FK space_types RESTRICT |
| count | smallint | NN | 1 | `CHECK BETWEEN 1 AND 100` |
| area_m2 | numeric(8,2) | null | | `CHECK > 0` |
| notes | varchar(500) | null | | |
| sort_order | smallint | NN | 0 | |

- `ix_project_spaces__project (project_id)`; `ix_project_spaces__space_type (space_type_id)`.

#### `project_styles` (FR-22d)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| project_id | uuid | NN | | FK projects CASCADE |
| design_style_id | uuid | NN | | FK design_styles RESTRICT |

- PK `(project_id, design_style_id)`; `ix_project_styles__style (design_style_id)`.

#### `project_references` [A] (FR-22g, FR-26, FR-30b)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE |
| purpose | text | NN | 'GENERAL' | `CHECK IN ('GENERAL','CLIENT_DESIGN')` |
| project_service_id | uuid | null | | FK project_services CASCADE. Set for CLIENT_DESIGN (client's existing design attached to an implementation service, FR-30b / BR-08) |
| kind | text | NN | | `CHECK IN ('FILE','LINK')` |
| file_id | uuid | null | | FK files RESTRICT |
| url | varchar(2048) | null | | `CHECK (url ~ '^https://')` |
| title | varchar(200) | null | | |
| note | varchar(1000) | null | | |
| sort_order | smallint | NN | 0 | |

- `ck_project_references__kind`: `(kind = 'FILE' AND file_id IS NOT NULL AND url IS NULL) OR (kind = 'LINK' AND url IS NOT NULL AND file_id IS NULL)`.
- `ck_project_references__purpose`: `(purpose = 'CLIENT_DESIGN') = (project_service_id IS NOT NULL)`.
- `ix_project_references__project (project_id, sort_order)`; `ix_project_references__service (project_service_id) WHERE project_service_id IS NOT NULL`; `ix_project_references__file (file_id)`.
- Deletion allowed only until `projects.work_started_at` (FR-26), checked in code.

#### `project_services` [A] · **xmin** (FR-29..FR-34, §4)
| Column | Type | Null | Default | Notes |
|---|---|---|---|---|
| id | uuid | NN | app | PK |
| project_id | uuid | NN | | FK projects CASCADE (only drafts can be deleted; history FKs block the rest) |
| service_no | smallint | NN | | 1, 2, 3… within the project. `CHECK (service_no BETWEEN 1 AND 99)` |
| reference | varchar(24) | NN | | `PRJ-2026-000123-S02` |
| catalog_service_id | uuid | NN | | FK catalog_services RESTRICT |
| service_type | text | NN | | Snapshot of `catalog_services.service_type` (immutable once used, FR-19). `CHECK IN ('DESIGN','IMPLEMENTATION')` |
| status | text | NN | 'DRAFT' | `CHECK IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED','PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED','CANCELLED')`. `DRAFT` = SRS v1.0 status for a service of a draft project; no history row; first history row is T-01/T-02 with `from_status` NULL; never committed for a service of an ACTIVE project (settled: architecture §11.6, 2026-12-18) |
| resume_status | text | null | | State to return to after ON_HOLD (T-18). `CHECK IN ('IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION')` |
| awaiting_return_status | text | null | | State to return to after AWAITING_CLIENT (T-12). `CHECK IN ('IN_PROGRESS','REVISION')`. Needed because a service can go AWAITING_CLIENT → ON_HOLD → AWAITING_CLIENT → back (see §6 P-1) |
| status_changed_at | timestamptz | NN | now() | Queue order, reminders, dashboards |
| revisions_used | smallint | NN | 0 | BR-12, per service over its life |
| revisions_allowed | smallint | NN | 3 | Raised by admin grants (FR-46) |
| current_freelancer_id | uuid | null | | FK users RESTRICT (BR-06: one at a time) |
| current_assignment_id | uuid | null | | Composite FK `(current_assignment_id, id, current_freelancer_id)` → `service_assignments (id, project_service_id, freelancer_id)` RESTRICT, DEFERRABLE INITIALLY DEFERRED (DBA-6) |
| is_handover_offer | boolean | NN | false | True while the current assignment is a hand-over (T-06..T-10) |
| linked_design_service_id | uuid | null | | Self-FK (FR-30..FR-32) |
| linked_design_type | text | null | | `GENERATED ALWAYS AS (CASE WHEN linked_design_service_id IS NOT NULL THEN 'DESIGN' END) STORED`; part of the composite FK below |
| client_note | text | null | | ≤ 2000 (FR-34) |
| submitted_at | timestamptz | null | | T-01/T-02 time |
| started_at | timestamptz | null | | First IN_PROGRESS |
| completed_at | timestamptz | null | | |
| cancelled_at | timestamptz | null | | |

`last_client_reminder_at` was **removed** in v1.1 (DBA-7): the N-21 client-reminder marker is in `service_reminders`
(§2.5), so the reminder job no longer changes `xmin` and no longer causes spurious `409 status_changed`.

Keys and constraints:
- `uq_project_services__reference (reference)`; `uq_project_services__project_no (project_id, service_no)`.
- `uq_project_services__project_catalog (project_id, catalog_service_id) WHERE status <> 'CANCELLED'` (**v1.1, ER-4,
  DBA-18**): partial unique index. BR-05 holds for live services; a cancelled service leaves the index, so the same
  catalog service can be requested again in the project. Code enforces BR-05 as written in the SRS (client question Q-5).
- `uq_project_services__id_project_type (id, project_id, service_type)`: target of the link FK.
- `uq_project_services__id_project (id, project_id)` (DBA-6): target of the composite FKs from `service_assignments`,
  `service_status_history`, `assignment_history`, `ratings` (§3.9).
- `ck_project_services__current_pair` (DBA-6): `(current_assignment_id IS NULL) = (current_freelancer_id IS NULL)`.
  The workflow sets and clears both together; with MATCH SIMPLE this guarantees the composite FK is always checked
  when a current assignment exists, so `current_freelancer_id` always equals the assignment's freelancer.
- `fk_project_services__linked_design`: `(linked_design_service_id, project_id, linked_design_type) REFERENCES
  project_services (id, project_id, service_type) ON DELETE RESTRICT`: the linked service must be a **DESIGN** service
  of the **same project** (FR-30, FR-32, BR-08), enforced by the database. (MATCH SIMPLE: no check when not linked.)
  **[TL?: verify the generated-column FK in an Npgsql migration; fallback = constraint trigger]**
- `ck_project_services__link_only_impl`: `linked_design_service_id IS NULL OR service_type = 'IMPLEMENTATION'`.
- `ck_project_services__handover_only_impl`: `NOT is_handover_offer OR service_type = 'IMPLEMENTATION'`.
- `ck_project_services__pca_is_handover`: `status <> 'PENDING_CLIENT_APPROVAL' OR is_handover_offer`.
- `ck_project_services__revisions`: `revisions_used >= 0 AND revisions_allowed >= 0 AND revisions_used <= revisions_allowed` (BR-12).
- `ck_project_services__resume`: `(status = 'ON_HOLD') = (resume_status IS NOT NULL)`.
- `ck_project_services__awaiting_return`: `awaiting_return_status IS NULL OR status IN ('AWAITING_CLIENT','ON_HOLD')`
  and `status <> 'AWAITING_CLIENT' OR awaiting_return_status IS NOT NULL`.
- `ck_project_services__no_freelancer`: `status NOT IN ('DRAFT','WAITING_FOR_DESIGN','SUBMITTED') OR (current_freelancer_id IS NULL AND current_assignment_id IS NULL)`.
- `ck_project_services__has_freelancer`: `status NOT IN ('PENDING_ACCEPTANCE','PENDING_CLIENT_APPROVAL','IN_PROGRESS','AWAITING_CLIENT','DELIVERED','REVISION','ON_HOLD','COMPLETED') OR current_freelancer_id IS NOT NULL`.
- `ck_project_services__final_dates`: `(status = 'COMPLETED') = (completed_at IS NOT NULL)` and `(status = 'CANCELLED') = (cancelled_at IS NOT NULL)`.
- `ck_project_services__waiting_linked`: `status <> 'WAITING_FOR_DESIGN' OR linked_design_service_id IS NOT NULL` (FR-48).

Indexes (query served):
- Project page (FR-28) uses `uq_project_services__project_no (project_id, service_no)`; the duplicate
  `ix_project_services__project` was dropped in v1.1 (DBA-9).
- `ix_project_services__current_assignment (current_assignment_id) WHERE current_assignment_id IS NOT NULL` (DBA-3):
  FK check when assignments are purged.
- `ix_project_services__queue (status_changed_at) WHERE status = 'SUBMITTED'`: admin queue, oldest first (FR-35).
- `ix_project_services__pending_offers (status_changed_at) WHERE status = 'PENDING_ACCEPTANCE'`: offers > 48 h (FR-40, FR-67, N-21).
- `ix_project_services__client_wait (status_changed_at) WHERE status IN ('DELIVERED','AWAITING_CLIENT','PENDING_CLIENT_APPROVAL')`: client 3-day reminder (N-21).
- `ix_project_services__on_hold (status_changed_at) WHERE status = 'ON_HOLD'`: dashboard (FR-67).
- `ix_project_services__revision_limit (project_id) WHERE revisions_used >= revisions_allowed AND status NOT IN ('COMPLETED','CANCELLED')`: revision-limit cases (FR-67).
- `ix_project_services__freelancer_status (current_freelancer_id, status) WHERE current_freelancer_id IS NOT NULL`: freelancer list and dashboard, BR-22 check (FR-65, FR-68).
- `ix_project_services__status (status, catalog_service_id)`: admin dashboard counts by status, filters by service (FR-65, FR-67).
- `ix_project_services__catalog (catalog_service_id)`: FK + "type cannot change once used" (FR-19); used by
  `trg_catalog_services_guard`, must stay (DBA-11.3, DBA-18).
- Storage: `fillfactor = 90` (DBA-17; frequent status updates stay HOT).
- About 15 indexes (including uniques) after v1.1: acceptable at this volume; each new index needs a named query (DBA-9).
- `ix_project_services__linked_design (linked_design_service_id) WHERE linked_design_service_id IS NOT NULL`: T-16 → T-06/T-07 fan-out (FR-49), BR-19.

Status, `resume_status`, `awaiting_return_status`, `revisions_*`, `current_*`, `is_handover_offer` are written **only**
by `IWorkflowService` (architecture §4.1).

