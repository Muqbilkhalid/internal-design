# p7 M2 – Backend: dashboards, lists, search and filters, follow-ups

Status: **step 1 (t1) done**; step 2 (t2) not started. Backend developer, 2026-12-22.

## 1. Dashboards, role-filtered lists and the G2 chat fields (t1)

### 1.1 Endpoints

| Endpoint | Role | What it returns |
|---|---|---|
| `GET /api/v1/dashboard/client` | Client | Contract G12 shape plus `projectsByStatus` and `servicesAwaitingClient` |
| `GET /api/v1/dashboard/freelancer` | Freelancer | G12 shape (FR-68), **no rating anywhere** (DA-06) |
| `GET /api/v1/admin/dashboard` | Admin (MFA) | G12 tiles plus `servicesByStatus`, `offersOlderThan48h`, `revisionLimitCases` lists, per-freelancer workload with ratings |
| `GET /api/v1/projects` (extended) | any | FR-65 filters and G2 fields, see §1.3 |
| `GET /api/v1/services` (extended) | any | new filters `past`, `updatedFrom`, `updatedTo`, `unrated` (client), `revisionLimit` (admin) |

Each dashboard route has its own role policy: another role gets 403, no token 401. The admin routes need the admin policy (amr=mfa) as every `/admin/*`.

### 1.2 Dashboard DTOs (camelCase JSON)

- **Client**: `needsMyAction[]` (services AWAITING_CLIENT, DELIVERED, PENDING_CLIENT_APPROVAL), `drafts[] {projectId,title,updatedAt,completedSteps}`,
  `toRate[]` (COMPLETED, not rated), `counts {activeProjects, servicesInProgress, completedServices}`, `projectsByStatus {DRAFT,ACTIVE,COMPLETED,CANCELLED}`,
  `servicesAwaitingClient` (count of the three statuses above), `unreadMessages`.
- **Freelancer**: `pendingOffers[]` (oldest first), `needsMyAction[]` (IN_PROGRESS, REVISION), `waitingOnClient[]` (AWAITING_CLIENT, DELIVERED, PENDING_CLIENT_APPROVAL),
  `counts {pendingOffers, active, awaitingClient, completed, completedThisMonth}`, `unreadMessages`.
- **Admin**: `tiles {submittedWaiting, offersOlderThan48h, revisionLimitCases, clientsInactiveOver3Days, onHold, pendingHandoverApprovals}`,
  `servicesByStatus` (every status but DRAFT), `oldestSubmitted[]` (5), `offersOlderThan48h[]` (10, oldest first), `revisionLimitCases[]` (10, oldest first),
  `workload[] {freelancerId, displayName, workRoles, active, pendingOffers, averageRating, ratingsCount}`, `unreadMessages`.
- Lists are `ServiceSummaryDto` produced by the same code as `GET /services` (10 items, 5 for `oldestSubmitted`), so the hidden-name rules (BR-28) and `allowedActions` are the same as on the lists.

### 1.3 `GET /projects` (FR-65, G2)

Scope by role is unchanged: client = own projects (drafts included), freelancer = projects holding a service offered or assigned to them, admin = every submitted project (never drafts).

| Query | Meaning |
|---|---|
| `status` | project status DRAFT / ACTIVE / COMPLETED / CANCELLED |
| `past` | `true` = COMPLETED or CANCELLED, `false` = DRAFT or ACTIVE |
| `serviceStatus` | one or more service statuses (repeat or comma separated); the project must hold such a service. DRAFT only for clients |
| `type` | DESIGN / IMPLEMENTATION (case-insensitive) |
| `catalogServiceId`, `cityId` | the project holds that catalog service / is in that city |
| `freelancerId` | **admin only**: the project holds a service currently assigned to that freelancer. Client or freelancer: 400 `validation_failed` (`freelancerId: admin_only`) |
| `createdFrom/createdTo`, `updatedFrom/updatedTo` | ISO 8601 range on the project; from after to is 400 |
| `hasUnread` | `true` = only chats with unread messages for the caller, `false` = the others |
| `q` | reference or title, **unchanged** (leading-% fix is step 2) |
| `sort` | `-updatedAt` (default), `-createdAt`, `-lastMessageAt` (projects without messages last) |
| `page`, `pageSize` | as before (max 100) |

The service filters are combined on **one** service: `type=DESIGN&serviceStatus=COMPLETED` means a design service that is completed. For a freelancer the service must also be theirs, so they cannot probe other freelancers' services.

New item fields (G2): `unreadMessages` (int, 0 when none), `lastMessageAt` (null without messages), `lastMessagePreview` (first 80 characters, "📎" for files only, empty when hidden; null when no chat access).
`ChatRules.Preview` is reused. Access rules are those of `GET /chats/unread`: a freelancer who was reassigned gets 0 / null.

### 1.4 How it is built (no N+1)

- Chat depends on Projects, so `ProjectsService` calls the interface `IProjectChatInfoProvider` (Projects) implemented by `ProjectChatInfoProvider` (Chat, `Application/ProjectChatInfoProvider.cs`).
  One batch call per page: conversations + unread counts (2 queries: page rows, last messages). `hasUnread` uses one more query for the project ids.
- `sort=-lastMessageAt` reads the table through a read-only keyless entity `ProjectChatActivity` mapped to `conversations` (a view mapping, no migration).
- Dashboards: `Application/DashboardService.cs` in Assignments, grouped counts on `project_services`, workload from `v_freelancer_overview`. Controller `DashboardController.cs`.
- No migration: the existing indexes on status serve the counters; timing in §1.7.

### 1.5 Decisions and assumptions (the client may change them)

1. Routes follow the contract (G12: `/dashboard/client`, `/dashboard/freelancer`, `/admin/dashboard`); the extra fields are additive.
2. "Inactive client" (FR-67) = a client with a service in AWAITING_CLIENT, DELIVERED or PENDING_CLIENT_APPROVAL for more than 72 h, counted once per client (contract §11.5.3).
3. "Assignment queue" = `tiles.submittedWaiting` (SUBMITTED); ON_HOLD is its own tile. Pending offers > 48 h counts PENDING_ACCEPTANCE with the last status change 48 h or more ago.
4. Freelancer `active` = IN_PROGRESS, REVISION, AWAITING_CLIENT, DELIVERED, PENDING_CLIENT_APPROVAL, ON_HOLD; `waitingOnClient` also lists PENDING_CLIENT_APPROVAL (hand-over awaiting the client).
5. Client `drafts[].completedSteps` (the contract does not define it): 1 for the title plus one each for property type + city, spaces, services, budget or requirements (max 5).
6. The admin workload lists active freelancers only, capped at 200, sorted by active work, pending offers, then name.
7. A freelancer's project list includes projects where they only hold a past (completed or cancelled) service; `past` filters by project status, not by their service.
8. `freelancerId` is rejected for non-admins on `GET /projects` only; `GET /services` keeps ignoring it for non-admins (existing behaviour and tests).
9. A `unrated` filter exists on `GET /services` for the client's "to rate" list; other roles ignore it.

### 1.6 Tests

Total after this step: **144 unit + 6 architecture + 278 integration = 428** (before: 416), all green (`dotnet test Platform.slnx`).
New file `tests/Platform.IntegrationTests/P7M2ListsApiTests.cs`, 12 cases on dsr_dev, users `qa-p7m2-*` removed by the fixture:
G2 fields and `hasUnread` per role · sort by last message · project filters (status, past, type, catalog service, service status, city, dates, invalid dates) ·
400 for invalid values · freelancer filter admin only · scope per role (other client, other freelancer, drafts, DRAFT service status for freelancer) ·
`past` and `unrated` on services · admin dashboard (tiles, by status, workload) · old offers, inactive clients and revision-limit counters (+1 each) ·
freelancer dashboard (no "rating" in the JSON, other freelancer sees nothing) · client dashboard (counts, drafts, unread) · role protection of all three routes.
No new unit tests: the rules need the database, so they are covered by the integration cases. Not covered: `lastMessagePreview` of a hidden message and of an attachment-only message (the rule is `ChatRules.Preview`, unit-tested in M1).

### 1.7 How to check

1. `dotnet test src/api/Platform.slnx` (native PostgreSQL, `dsr_dev`).
2. Open `/scalar/v1` on the dev API (:5189), sign in as an admin and call `GET /api/v1/admin/dashboard`; as a client `GET /api/v1/projects?hasUnread=true&sort=-lastMessageAt`.
3. Timing: the admin dashboard and the freelancer dashboard assert under 1 s inside the integration tests (they ran in well under that on dsr_dev). The 1 s check on the DBA load data (p5 M2 data set) is done in step 2 with the search work; it is **not yet measured on the load data**.

### 1.8 Open points

- `openapi.json` and the web API types are not regenerated yet (done once at the end of M2).
- The ratings sort/filter speed (P6M2-6), answered questions read-only (P6M2-5), the leading-% search fix, the admin global search and reply attachments are step 2.

## 2. Search, follow-ups (step 2, t3)

Backend developer, 2026-12-22. Build green; **144 unit + 6 architecture + 286 integration = 436 tests, all green** (step 1 had 428; +8 in `P7M2SearchApiTests`).

### 2.1 What was built

| Item | Result |
|---|---|
| Admin global search (FR-67, Q-UX-5) | `GET /api/v1/admin/search?q=&limit=` (admin only, amr=mfa). `q` 2-100 characters, `limit` 1-10 (default 5), else 400 `validation_failed`. Groups `projects`, `services`, `clients`, `freelancers` (id, reference or name, status). Each table is searched on its own (one trigram index each) and the small groups are returned together. Arabic is normalized in the app (`SearchText`) and compared with `title_search` / `full_name_search`. Drafts are never found. Code: `AdminSearchService`, `DashboardController.Search`. |
| Q6 leading-% fix (P5M2-4) | A service reference starts with its project reference, so `GET /services?q=` and the admin queue now use **one** `ILIKE` on `project_services.reference` (`ix_project_services__reference_trgm`), no `OR` across two tables, and the count runs on the services table alone (no joins). No schema change. |
| P6M2-5 answered questions read-only | Trigger `trg_service_info_requests_guard` (migration `20261223010000_B4SearchAndGuards`): `id, project_service_id, asked_by, asked_at, question` never change; once ANSWERED or CLOSED, `status, answer, answered_by, answered_at` are frozen. It also binds the owner role (tested). DELETE stays revoked for `dsr_app` (B3Guards). The app never rewrote answers, so no code change. |
| P6M2-6 rating sort / filter | Maintained summary table `freelancer_rating_summary (freelancer_id PK, ratings_count, stars_sum, avg_rating generated)` kept by `trg_ratings_summary` (AFTER INSERT/DELETE on `ratings`, `SECURITY DEFINER`; ratings are append-only, so count and sum are enough; DELETE = retention purge). Backfilled in the migration. `v_freelancer_overview` now reads it. The admin freelancer list (`sort=-rating`, `ratingMin`) and the admin dashboard workload read the summary directly. Unrated freelancers now sort **last** (before, Postgres put them first). `ix_freelancer_rating_summary__avg` serves `ratingMin`. |
| Reply attachments (P6M1-3) | `POST /services/{id}/actions/reply` accepts `fileIds` (max 5, purpose `info_reply`, the client's own, scanned CLEAN, not used before; else 400 `validation_failed` on `fileIds`, and the question stays open). `GET /services/{id}/info-requests` lists `attachments[] {id, fileName, contentType, sizeBytes}`. Files are read through `GET /files/{id}/content`: the client (owner), the currently assigned freelancer and admins; anyone else gets 404. The existing project file rules already give exactly that access (the file gets the project id), so no new rule was needed. Table `info_request_attachments` already existed. |

### 2.2 Migration

`20261223010000_B4SearchAndGuards`: guard trigger, `freelancer_rating_summary` (+ index, backfill, trigger), `CREATE OR REPLACE VIEW v_freelancer_overview`, `GRANT SELECT` to `dsr_app`, `dsr_retention`. Down script included.
Applied with `scripts/migrate.ps1` to **dsr_dev** and **dsr_staging** (staging backup first: `dsr_staging-20261222-194418.dump`); `verify` OK on both. `DbTool verify` now expects 51 tables (was 50).

### 2.3 Timings on the DBA load data

Method: the p6 M2 load (`workspace/p6m2/load.sql`: 20,000 projects, 40,881 services, 9,3k ratings, 16k questions) inside one transaction on dsr_dev, `ANALYZE`, hand-written SQL equal to the EF queries, `EXPLAIN (ANALYZE)`, **rolled back** (no scratch rows kept). Script and raw output: `workspace/p7m2/measure.sql`, `measure.out` (run 1), `measure2.out` (run 2, the values below). This server is slow and the rows are fresh and unvacuumed: one seq scan of 40k services costs about 1.3 s here, so a "fast" machine will be much quicker.

| Query | Before | After | Plan after |
|---|---|---|---|
| Q6 admin queue `q`, page (20 rows) | 58-77 ms | 8-14 ms | bitmap scan on `ix_project_services__reference_trgm` |
| Q6 admin queue `q`, count | **3,358-4,540 ms** (scan of services and projects) | **194 ms** | services only, trigram index |
| Q6 rare term, count | n/a | 14 ms | trigram index |
| Global search: projects / services / clients / freelancers | n/a | 75 / 68 / 64 / 37 ms | trigram indexes, `LIMIT 5` |
| Freelancer list `sort=-rating`, page of 20 | 644-854 ms | **212 ms** | PK lookup in the summary |
| Freelancer list `ratingMin=4`, count | 430-611 ms | **31 ms** | PK lookup in the summary |
| Admin dashboard: oldest submitted / offers over 48 h / revision-limit list | n/a | 1 / 2 / 39 ms | partial indexes |
| Admin dashboard: offers over 48 h count / revision-limit count | n/a | 70 / 0.6 ms | indexes |
| **Admin dashboard: services by status (count of all 40k)** | n/a | **2,078 ms** | seq scan of services (slow server) |
| **Admin dashboard: clients inactive over 72 h** | n/a | **1,845 ms** | hash join with all projects |
| **Admin dashboard: workload (grouped assignments)** | 1,229-1,368 ms (the view, per freelancer) | **1,031 ms** | seq scan of assignments |
| Freelancer dashboard (counts / list) | n/a | 32 / 1 ms | `ix_project_services__freelancer_status` |
| Client dashboard (4 queries) | n/a | 8 / 47 / 24 / 16 ms | `ix_projects__client_created` |
| **FR-65 project list, admin, `type` + `serviceStatus`: page / count** | n/a | **1,484 / 1,364 ms** | semi-join on the status index (12,866 services) |
| FR-65 project list, freelancer `past=true` / client `status=ACTIVE` | n/a | 22 / 5.5 ms | indexes |

**Target < 1 s: met** for the searches (Q6, global search), the rating sort and filter, the freelancer and client dashboards and the admin lists. **Not met on this machine** for four admin queries that read every service or every project of the 40k load: the status counts (2.1 s), clients inactive (1.8 s), the workload aggregate (1.0 s) and the FR-65 admin list with a service filter (1.5 s). Cause: full scans of 40k fresh rows on a slow server, not a missing index. The usual launch volume (a few thousand services) is 10 to 20 times smaller. Options, for the Tech Lead / DBA: (a) cache the admin dashboard counters for 15-30 s (I did not add it: it would make the exact-count tests flaky and hides the cost); (b) a maintained `service_status_counts` table; (c) re-measure on committed, vacuumed data first (index-only scans would then apply).

### 2.4 Tests added (`P7M2SearchApiTests`, 8 cases)

Admin search by project reference, service reference, title, client name, freelancer name (case-insensitive) · Arabic diacritics ignored and drafts never found · validation (400), limit per group, 403 for client and freelancer, 401 anonymous · `q` on `/services` matches project or service reference, any case, any position, for client, admin and freelancer · answered question frozen even for the owner role (question while OPEN too) · rating summary follows a rating, `sort=-rating` and `ratingMin` · reply attachments readable by client, assigned freelancer and admin, 404 for other freelancer and client · attachment rules (wrong purpose, another user's file, unknown id, six files, reuse) and a failed reply keeps the question open. Clean-up removes the `qa-p7m2s-*` users, projects, ratings and files.

### 2.5 Decisions and assumptions

1. Reply attachments: maximum 5, purpose `info_reply`, text still required.
2. A reassigned freelancer cannot read reply files (they keep reading the question text and the answer, BR-27), as for every other project file.
3. Global search returns at most 10 hits per group and has no paging (the PM said paging only if easy: it is not needed for a top-bar box).
4. Unrated freelancers sort last in the admin rating sort (changed behaviour, bug fix).
5. The admin workload still reads open assignments with one grouped query; the list is capped at 200 freelancers (PM-accepted).

### 2.6 Open points

- The four admin queries over 1 s on the slow server (§2.3): decision needed (cache, counter table, or accept).
- The `workload` sort of the admin freelancer list still uses the view (about 1.4 s at 592 freelancers on this server); only the rating sort and filter were in scope.
- Web API types (`src/web/openapi.json`, `npm run api:gen`) not regenerated; `docs/api/openapi.json` was regenerated by `OpenApiDocumentTests` and contains the new endpoints. Postman collection not updated.
- Mobile/web: the reply form can now send `fileIds`; the UI is a later milestone.
- Go-live cleanup unchanged; no leftover `qa-p7m2s-*` rows were counted directly (the admin DB role cannot read schema `app`), the fixture deletes them.

## 3. Tech Lead review (2026-12-22)

**Checked:**
- §1 and §2 against FR-65..FR-68 and the contract additions (G2, G12, admin search).
- Authorization in `DashboardController`: each route has a role policy (`admin/search` and `admin/dashboard` Admin, `dashboard/client` Client, `dashboard/freelancer` Freelancer).
- The freelancer dashboard has no ratings (DA-06).
- `freelancerId` gives 400 for non-admins on `GET /projects`.
- Database access goes through EF, plus the migration `B4SearchAndGuards` with its Down script, applied to dev and staging (staging was backed up first).
- The test counts: 144/6/286, 0 failed.

**Findings:**
- **P7M2R-1 (Medium):** four admin queries are over 1 s on the unvacuumed load of 40k services: services by status, inactive clients, workload and the filtered admin project list. There is no missing index; these are full scans on a slow server, at 10–20× the launch volume.
  - Decision: the DBA re-measures in M3 on committed data after `VACUUM ANALYZE`.
  - If a query is still over 1 s, add a maintained status-counts table or a partial index, not a cache.
  - Tracked as an M3 task; this acceptance criterion is carried to M3.
- **P7M2R-2 (Low):** the `workload` sort of the admin freelancer list still reads the view (1.4 s at 592 freelancers). Use the same approach in M3.
- **P7M2R-3 (Low):** `GET /services` ignores `freelancerId` for non-admins, while `/projects` rejects it with 400. This is inconsistent but harmless; align it in B5.
- **P7M2R-4 (Info):** M4 web runs `npm run api:gen` first. The Postman collection is updated in M6.

**PM decisions applied:**
- "Inactive client" means a service waiting on the client for more than 72 h.
- The workload list is capped at 200 freelancers, with no paging.

**Result:** approved for the PM's review, with P7M2R-1 carried to M3.
