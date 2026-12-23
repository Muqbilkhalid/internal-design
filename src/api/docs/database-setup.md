# Database setup (local PostgreSQL 17, no Docker)

Schema source: ERD v1.1 (`docs/database/erd.md` and its parts). Database `dsr_dev`, schema `app` (plus `hangfire`, reserved).

## Roles (ERD `platform_*` -> local `dsr_*`)

| ERD role | Local role | Login | Used by | Rights |
|---|---|---|---|---|
| `platform_owner` | `dsr_owner` | no | owns schemas `app`, `hangfire` and every object in them | all |
| `platform_migrator` | `dsr_migrator` | yes | `DbTool migrate`, `bootstrap-admin` | member of `dsr_owner`, `SET role = dsr_owner` (objects it creates are owned by `dsr_owner`) |
| `platform_app` | `dsr_app` | yes | API and Worker (`ConnectionStrings:Default`) | DML on normal tables; **SELECT + INSERT only** on `service_status_history`, `assignment_history`, `audit_log`, `security_events`; SELECT only on `retention_policies` |
| `platform_retention` | `dsr_retention` | yes | retention / purge jobs (`ConnectionStrings:Retention`) | SELECT everywhere; DELETE on purgeable tables; column UPDATEs for anonymization; INSERT on `audit_log`, `security_events` |
| `platform_readonly` | not created yet | | support / reporting | deferred (see "Deferred") |

Passwords are never in the repo: they live in the user-secrets of `src/api/src/Platform.Api` (`ConnectionStrings:Default|Migrator|Retention`).

## Order of steps

1. **Roles + database** (once, needs the admin role `claudelocal_admin`, password from `PG_ADMIN_PASSWORD` or `pgpass.conf`):
   `dotnet run --project src/api/tools/Platform.DbTool -- setup`
   Creates the roles, the UTF-8 / ICU `und` database `dsr_dev`, `pg_trgm`, schemas `app` and `hangfire`, and the user-secrets.
2. **Schema + seed**: `dotnet run --project src/api/tools/Platform.DbTool -- migrate`
   Applies migration `20261218000000_InitialSchema` as `dsr_migrator`. It runs the embedded scripts in
   `src/api/src/Platform.Persistence/Sql/` in file order:
   - `01_identity_catalog_projects.sql`: default privileges, `app.normalize_search`, identity, freelancers, catalog + lookups, projects
   - `02_services_workflow_chat_audit.sql`: files, services, assignments, history, deliverables, chat, ratings, outbox, notifications, audit, retention config
   - `03_triggers_purge_grants.sql`: append-only / immutability / BR-01 / BR-03 triggers, `app.purge_project`, grants
   - `04_seed.sql`: 16 catalog services, lookups (10 property types, 12 styles, 13 space types, 25 cities), 15 retention policies (confirmed), and acceptance tests (the migration fails if `normalize_search` or `pg_trgm` on Arabic is wrong)
3. **Check**: `dotnet run --project src/api/tools/Platform.DbTool -- verify` (49 tables, 16 services, Arabic trigrams, ownership, and an UPDATE on `service_status_history` as `dsr_app` that must be rejected).
4. **First admin**: `dotnet run --project src/api/tools/Platform.DbTool -- bootstrap-admin --email admin@dsr.local`
   Password: env `DSR_BOOTSTRAP_ADMIN_PASSWORD`, otherwise a random one is printed **once**. Idempotent (an existing user keeps its password; a missing ADMIN grant is added). Uses ASP.NET Identity's `PasswordHasher`.

Reset a dev database: drop it as the admin role and run steps 1-4 again (or `dotnet ef`-style `Down` drops all tables and functions in `app`).

## What the migration guarantees

- Append-only history: no UPDATE/DELETE/TRUNCATE privilege for `dsr_app`, and `app.tg_append_only` rejects them for everyone (even the owner) except the retention purge (DELETE by a member of `dsr_retention`, with `app.retention_purge = 'on'`, on rows older than the `retention_policies` period).
- `chat_messages`, `ratings`, `deliverables` guarded by triggers; `catalog_services` code/type guard; lookup codes immutable.
- BR-01 (client exclusive) and BR-03 (at least one work role) as deferred constraint triggers.
- Composite FKs for denormalized copies, including the generated-column FK for `linked_design_service_id` (works on PG 17 / Npgsql: P-10 fallback not needed).
- `app.purge_project(uuid)` is SECURITY INVOKER: only `dsr_retention` can succeed.

## Tests

`tests/Platform.IntegrationTests/SchemaProtectionTests.cs` runs against `dsr_dev` in rolled-back transactions: history tables reject UPDATE/DELETE/TRUNCATE as `dsr_app`; the trigger rejects UPDATE/DELETE even as the owner; BR-01; catalog count and Arabic normalization.

## Deferred / notes

- **EF entities and configurations are not written yet.** The schema is owned by the SQL scripts. Each module task adds its entities and must map them with `ToTable("...", t => t.ExcludeFromMigrations())`, otherwise `dotnet ef migrations add` would try to create the tables again. `xmin` concurrency (`IsRowVersion`) goes into those configurations.
- `dsr_readonly` role and the masked views `v_support_users` / `v_support_projects`: not created (the role does not exist locally).
- Hangfire schema install (`hangfire` is created empty, default privileges for `dsr_app` are set).
- `GRANT SELECT ON ALL TABLES ... TO dsr_retention` must be repeated in every migration that adds a table.
- The bootstrap admin has `two_factor_enabled = false` (admin MFA, FR-08, comes with the auth task).
