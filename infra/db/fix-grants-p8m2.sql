-- p8 M2 t2: grants hardening. Idempotent, no passwords. Run as claudelocal_admin (member of dsr_owner) on dsr_dev and dsr_staging:
--   psql -h localhost -U claudelocal_admin -d <db> -v ON_ERROR_STOP=1 -f fix-grants-p8m2.sql
-- Normal path since p10 m4: the EF migration 20261231010000_ProductionGrants applies the same statements on every
-- database built by migrations. This script is now only the manual repair for drift (check-grants.sql reports it).
SET ROLE dsr_owner;

-- G1 PUBLIC must not have schema privileges. pg_trgm lives in public, so name the roles that need USAGE first.
GRANT USAGE ON SCHEMA public TO dsr_app, dsr_retention, dsr_migrator;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
-- (the schema owner stays pg_database_owner; nobody but the owner gets CREATE)

-- G2 DELETE that dsr_app never uses (code review: no Remove/ExecuteDelete on these; only the Worker purges
-- notification tables with dsr_retention, and catalog rows are deactivated, not deleted).
REVOKE DELETE ON app.catalog_services, app.cities, app.design_styles, app.property_types, app.space_types,
  app.organizations, app.memberships, app.role_grants, app.freelancer_profiles, app.conversations,
  app.chat_read_markers, app.info_request_attachments, app.service_reminders, app.draft_purge_notices,
  app.notification_dispatches
  FROM dsr_app;
-- SEC-02 (p8 M3): user_claims and user_tokens are NOT revoked: account deletion (AuthService.Account.cs) deletes their rows.
GRANT DELETE ON app.user_claims, app.user_tokens TO dsr_app;

-- G3 Future tables: dsr_app gets SELECT only by default (was SELECT, INSERT, UPDATE, DELETE).
-- A migration that adds a table must now GRANT the exact rights it needs, in the same migration.
ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app REVOKE INSERT, UPDATE, DELETE ON TABLES FROM dsr_app;
ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app GRANT SELECT ON TABLES TO dsr_app;
-- dsr_retention: no default rights (grant per table). Sequences: dsr_app keeps SELECT, USAGE (needed for inserts).
ALTER DEFAULT PRIVILEGES FOR ROLE dsr_owner IN SCHEMA app REVOKE ALL ON TABLES FROM dsr_retention;

-- G4 Role attributes: only verified (changing them needs a superuser), fails loudly if wrong.
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname IN ('dsr_app','dsr_retention','dsr_migrator','dsr_owner')
             AND (rolsuper OR rolcreatedb OR rolcreaterole OR rolbypassrls OR rolreplication)) THEN
    RAISE EXCEPTION 'a dsr_* role has a forbidden attribute (superuser, createdb, createrole, bypassrls, replication)';
  END IF;
END $$;
RESET ROLE;
