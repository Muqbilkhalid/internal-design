#!/bin/bash
# First start of the PostgreSQL container only (the official image runs /docker-entrypoint-initdb.d/* when the data
# directory is empty). Mirrors `Platform.DbTool setup` so that production gets the same role model as staging (DBA-2):
#
#   dsr_owner      NOLOGIN, owns the database and every object
#   dsr_migrator   LOGIN, member of dsr_owner, runs migrations (service "migrate" only; its role is set to dsr_owner)
#   dsr_app        LOGIN, least privilege: the API and the Worker's main connection
#   dsr_retention  LOGIN, the Worker's purge jobs
#
# Passwords come from the container environment (set from /opt/masar/.env by compose.yml) and are passed to psql as
# variables, so they never appear in a file or in the shell's command line. Nothing here contains a secret value.
#
# NOT done here: the final table grants (they need the tables). The EF migration 20261231010000_ProductionGrants
# (p10 m4) applies them during the normal `migrate`; deploy.sh then runs the read-only infra/db/check-grants.sql
# and fails the deploy if the grants are wrong. infra/db/fix-grants-p8m2.sql stays as the manual drift repair.
# dsr_app CONNECTION LIMIT 60 (DBA R3M3-4: below max_connections=100; real use api 40 + worker 10 + migrate 5).
set -euo pipefail

: "${POSTGRES_APP_DB:?POSTGRES_APP_DB is not set}"
: "${DSR_MIGRATOR_PASSWORD:?DSR_MIGRATOR_PASSWORD is not set}"
: "${DSR_APP_PASSWORD:?DSR_APP_PASSWORD is not set}"
: "${DSR_RETENTION_PASSWORD:?DSR_RETENTION_PASSWORD is not set}"

# The database name is used as a quoted identifier by psql; still keep it simple.
if [[ ! "$POSTGRES_APP_DB" =~ ^[a-z][a-z0-9_]{0,30}$ ]]; then
  echo "POSTGRES_APP_DB must match ^[a-z][a-z0-9_]{0,30}\$" >&2
  exit 1
fi

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
  -v dbname="$POSTGRES_APP_DB" \
  -v migrator_pw="$DSR_MIGRATOR_PASSWORD" \
  -v app_pw="$DSR_APP_PASSWORD" \
  -v retention_pw="$DSR_RETENTION_PASSWORD" <<'SQL'
CREATE ROLE dsr_owner NOLOGIN;
CREATE ROLE dsr_migrator LOGIN IN ROLE dsr_owner PASSWORD :'migrator_pw';
CREATE ROLE dsr_app LOGIN PASSWORD :'app_pw';
CREATE ROLE dsr_retention LOGIN PASSWORD :'retention_pw';

ALTER ROLE dsr_migrator SET role = 'dsr_owner';
ALTER ROLE dsr_app SET statement_timeout = '15s';
ALTER ROLE dsr_app SET idle_in_transaction_session_timeout = '30s';
ALTER ROLE dsr_app SET lock_timeout = '5s';
ALTER ROLE dsr_migrator SET lock_timeout = '5s';
ALTER ROLE dsr_retention SET statement_timeout = '5min';
ALTER ROLE dsr_retention SET lock_timeout = '10s';
ALTER ROLE dsr_retention SET idle_in_transaction_session_timeout = '2min';
ALTER ROLE dsr_app CONNECTION LIMIT 60;

CREATE DATABASE :"dbname" OWNER dsr_owner ENCODING 'UTF8' LOCALE_PROVIDER icu ICU_LOCALE 'und' TEMPLATE template0;

\connect :"dbname"
SET ROLE dsr_owner;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE SCHEMA IF NOT EXISTS app AUTHORIZATION dsr_owner;
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION dsr_owner;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
REVOKE ALL ON DATABASE :"dbname" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"dbname" TO dsr_app, dsr_retention, dsr_migrator;
SQL

echo "init: database '$POSTGRES_APP_DB' and roles dsr_owner, dsr_migrator, dsr_app, dsr_retention created."
