-- =============================================================================
-- 00-roles-and-database.sql: one-time (idempotent) bootstrap of roles and the database.
-- Source: docs/database/erd/08-3-cross-cutting-design.md, "Database roles" (a). Local names: dsr_* (the ERD's platform_*).
--
-- Run as the admin role (CREATEDB + CREATEROLE, NOT superuser), connected to the `postgres` database:
--   psql -h localhost -U claudelocal_admin -d postgres -v dbname=dsr_dev -f 00-roles-and-database.sql
-- Normally run through scripts/db-setup.ps1, which supplies the passwords.
--
-- Passwords are NEVER in this file: they are read from the environment of the psql process
--   DSR_MIGRATOR_PASSWORD, DSR_APP_PASSWORD, DSR_RETENTION_PASSWORD
-- Needs no superuser: pg_trgm is a trusted extension, created by the database owner.
-- Tables, schemas' grants and default privileges belong to the first EF Core migration (ERD part 08, (b)).
-- =============================================================================
\set ON_ERROR_STOP on
\if :{?dbname}
\else
  \set dbname dsr_dev
\endif

\getenv migrator_pw DSR_MIGRATOR_PASSWORD
\getenv app_pw DSR_APP_PASSWORD
\getenv retention_pw DSR_RETENTION_PASSWORD
\if :{?migrator_pw}
\else
  \echo 'DSR_MIGRATOR_PASSWORD is not set'
  \quit 1
\endif
\if :{?app_pw}
\else
  \echo 'DSR_APP_PASSWORD is not set'
  \quit 1
\endif
\if :{?retention_pw}
\else
  \echo 'DSR_RETENTION_PASSWORD is not set'
  \quit 1
\endif

-- ---- roles (created once; passwords and limits are re-applied on every run) --------------------------------------
SELECT 'CREATE ROLE dsr_owner NOLOGIN'
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dsr_owner') \gexec
SELECT 'CREATE ROLE dsr_migrator LOGIN IN ROLE dsr_owner'
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dsr_migrator') \gexec
SELECT 'CREATE ROLE dsr_app LOGIN'
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dsr_app') \gexec
SELECT 'CREATE ROLE dsr_retention LOGIN'
 WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'dsr_retention') \gexec

ALTER ROLE dsr_migrator  PASSWORD :'migrator_pw';
ALTER ROLE dsr_app       PASSWORD :'app_pw';
ALTER ROLE dsr_retention PASSWORD :'retention_pw';

-- Objects created by the migrator are owned by dsr_owner (DBA-2).
ALTER ROLE dsr_migrator SET role = 'dsr_owner';

-- Per-role limits (DBA-16). dsr_readonly is not created locally (not needed before reporting exists).
ALTER ROLE dsr_app       SET statement_timeout = '15s';
ALTER ROLE dsr_app       SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE dsr_app       SET lock_timeout = '5s';
ALTER ROLE dsr_migrator  SET lock_timeout = '5s';
ALTER ROLE dsr_retention SET statement_timeout = '5min';
ALTER ROLE dsr_retention SET lock_timeout = '10s';
ALTER ROLE dsr_retention SET idle_in_transaction_session_timeout = '2min';
ALTER ROLE dsr_app       CONNECTION LIMIT 120;

-- The admin must be allowed to SET ROLE dsr_owner to create a database owned by it. PG16+ gives the creator
-- of a role ADMIN OPTION on it, which is enough to grant membership to itself. No-op when already a member.
GRANT dsr_owner TO CURRENT_USER WITH SET TRUE, INHERIT FALSE;

-- ---- database -----------------------------------------------------------------------------------------------------
SELECT format('CREATE DATABASE %I OWNER dsr_owner ENCODING ''UTF8'' LOCALE_PROVIDER icu ICU_LOCALE ''und'' TEMPLATE template0', :'dbname')
 WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = :'dbname') \gexec

-- ---- inside the database (as its owner, no superuser needed) ---------------------------------------------------------
\connect :dbname
SET ROLE dsr_owner;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE SCHEMA IF NOT EXISTS app AUTHORIZATION dsr_owner;
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION dsr_owner;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON DATABASE :"dbname" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"dbname" TO dsr_app, dsr_retention, dsr_migrator, :"USER";
RESET ROLE;

\echo 'Roles and database ready.'
