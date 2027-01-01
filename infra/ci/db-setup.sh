#!/usr/bin/env bash
# CI database setup (p12 CR-4). Linux/bash equivalent of scripts/db-setup.ps1 (DbTool "setup"):
# runs the SAME SQL the DBAs keep (src/api/db/00-roles-and-database.sql) against a throwaway PostgreSQL,
# then the EF migrations run as dsr_migrator (DbTool "migrate") and infra/db/check-grants.sql proves the grants.
# Call it as `bash infra/ci/db-setup.sh` (no chmod needed). Needs psql >= 15 (\getenv) on the PATH.
# Only for a throwaway database: the passwords are CI-only values, not secrets.
#   Env: PGHOST=localhost PGPORT=5432 PGUSER=claudelocal_admin (defaults), PGPASSWORD (admin, required),
#        DSR_MIGRATOR_PASSWORD, DSR_APP_PASSWORD, DSR_RETENTION_PASSWORD (required), DSR_DB (default dsr_dev).
#   Needs the solution built in Release first (dotnet build Platform.slnx -c Release).
set -euo pipefail
cd "$(dirname "$0")/../.."

: "${PGPASSWORD:?PGPASSWORD (admin) is required}"
: "${DSR_MIGRATOR_PASSWORD:?}" "${DSR_APP_PASSWORD:?}" "${DSR_RETENTION_PASSWORD:?}"
export PGHOST="${PGHOST:-localhost}" PGPORT="${PGPORT:-5432}" PGUSER="${PGUSER:-claudelocal_admin}"
# The integration tests clean up only on localhost databases named *_dev (some classes also accept *_test), so CI
# uses dsr_dev inside its throw-away container (no clash with anything: the container dies with the job).
DB="${DSR_DB:-dsr_dev}"

echo "== roles + database '$DB' (src/api/db/00-roles-and-database.sql)"
psql -X -v ON_ERROR_STOP=1 -v "dbname=$DB" -d postgres -f src/api/db/00-roles-and-database.sql
# The dev SQL sets CONNECTION LIMIT 120 (local dev); production (infra/vps) uses 60 and check-grants.sql requires
# 1..60 (DBA R3M3-4). CI follows production, which also proves the suite runs within the production limit.
psql -X -v ON_ERROR_STOP=1 -d postgres -c "ALTER ROLE dsr_app CONNECTION LIMIT 60"

echo "== EF migrations as dsr_migrator (DbTool migrate)"
export DSR_SECRETS_FROM_ENV=1
export ConnectionStrings__Migrator="Host=$PGHOST;Port=$PGPORT;Database=$DB;Username=dsr_migrator;Password=$DSR_MIGRATOR_PASSWORD"
dotnet run --no-build -c Release --project src/api/tools/Platform.DbTool -- migrate

echo "== grants check (infra/db/check-grants.sql; empty = OK)"
problems="$(psql -X -At -v ON_ERROR_STOP=1 -d "$DB" -f infra/db/check-grants.sql | tr -d '[:space:]')"
if [ -n "$problems" ]; then
  echo "Grants check FAILED: $problems" >&2
  exit 1
fi
echo "Database '$DB' ready, grants clean."
