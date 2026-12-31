-- Read-only production grants check (p10 R1 m3, DBA review 2026-12-29 R3M3-2/R3M3-4).
-- Run as postgres in the app database. Prints ONE line: empty = OK, otherwise a comma-separated list of problems.
-- Used by infra/vps/deploy.sh (fails the deploy) and masar-healthcheck (WARN). Changes nothing.
-- Normally clean after `migrate` (EF migration ProductionGrants). Drift repair: infra/db/fix-grants-p8m2.sql
-- (as postgres) and, for the connection limit (not in the migration, set by the VPS init script),
--   ALTER ROLE dsr_app CONNECTION LIMIT 60;
SELECT concat_ws(',',
  CASE WHEN has_schema_privilege('public', 'public', 'USAGE') THEN 'public_has_usage_on_schema_public' END,
  CASE WHEN has_schema_privilege('public', 'public', 'CREATE') THEN 'public_has_create_on_schema_public' END,
  CASE WHEN coalesce(has_table_privilege('dsr_app', to_regclass('app.cities')::oid, 'DELETE'), false)
       THEN 'dsr_app_can_delete_app_cities' END,
  CASE WHEN coalesce(has_table_privilege('dsr_app', to_regclass('app.platform_settings')::oid, 'DELETE'), false)
       THEN 'dsr_app_can_delete_app_platform_settings' END,
  CASE WHEN to_regclass('app.platform_settings') IS NOT NULL
        AND NOT (has_table_privilege('dsr_app', 'app.platform_settings', 'INSERT') AND has_table_privilege('dsr_app', 'app.platform_settings', 'UPDATE'))
       THEN 'dsr_app_cannot_write_app_platform_settings' END,
  CASE WHEN EXISTS (
         SELECT 1 FROM pg_default_acl d
         JOIN pg_namespace n ON n.oid = d.defaclnamespace
         CROSS JOIN LATERAL aclexplode(d.defaclacl) a
         WHERE n.nspname = 'app' AND d.defaclobjtype = 'r'
           AND pg_get_userbyid(d.defaclrole) = 'dsr_owner'
           AND a.grantee = (SELECT oid FROM pg_roles WHERE rolname = 'dsr_app')
           AND a.privilege_type <> 'SELECT')
       THEN 'default_acl_gives_dsr_app_more_than_select' END,
  CASE WHEN (SELECT rolconnlimit FROM pg_roles WHERE rolname = 'dsr_app') NOT BETWEEN 1 AND 60
       THEN 'dsr_app_connection_limit_not_1_to_60' END,
  CASE WHEN has_database_privilege('public', current_database(), 'CONNECT')
       THEN 'public_can_connect_to_database' END
);
