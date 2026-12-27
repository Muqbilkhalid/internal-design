-- Read-only grants audit (p8 M2 t2). Run as an admin role: psql -h localhost -U claudelocal_admin -d <db> -f audit-grants.sql
\pset format unaligned
\pset tuples_only on
select 'ROLES', rolname,rolsuper,rolcreatedb,rolcreaterole,rolcanlogin,rolbypassrls,rolreplication from pg_roles where rolname like 'dsr%';
select 'NSP', nspname, nspowner::regrole, nspacl from pg_namespace where nspname in ('public','app');
select 'DB-ACL', pg_get_userbyid(datdba), datacl from pg_database where datname=current_database();
select 'DEFACL', defaclrole::regrole, defaclnamespace::regnamespace, defaclobjtype, defaclacl from pg_default_acl;
select 'OBJ-OWNER', n.nspname, c.relkind, pg_get_userbyid(c.relowner), count(*) from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname not in ('pg_catalog','information_schema','pg_toast') and c.relkind in ('r','p','S','v','m') group by 2,3,4;
select 'PUBLIC-OBJ', n.nspname, c.relname, c.relacl from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname not in ('pg_catalog','information_schema','pg_toast') and c.relkind in ('r','p','S','v') and (c.relacl::text like '%,=%' or c.relacl::text like '{=%');
select 'FUNC', n.nspname, p.proname, pg_get_userbyid(p.proowner), p.prosecdef, p.proacl from pg_proc p join pg_namespace n on n.oid=p.pronamespace where n.nspname in ('app','public') order by 2,3;
select 'TBL', r.rolname, c.relname, string_agg(pr, ',' order by pr) from pg_roles r cross join pg_class c join pg_namespace n on n.oid=c.relnamespace cross join unnest(array['SELECT','INSERT','UPDATE','DELETE','TRUNCATE','REFERENCES','TRIGGER']) pr where r.rolname in ('dsr_app','dsr_retention') and n.nspname='app' and c.relkind in ('r','p') and has_table_privilege(r.rolname,c.oid,pr) group by 2,3 order by 2,3;
select 'SEQ', r.rolname, c.relname, string_agg(pr, ',') from pg_roles r cross join pg_class c join pg_namespace n on n.oid=c.relnamespace cross join unnest(array['USAGE','SELECT','UPDATE']) pr where r.rolname in ('dsr_app','dsr_retention') and n.nspname='app' and c.relkind='S' and has_sequence_privilege(r.rolname,c.oid,pr) group by 2,3;
select 'SCHEMA', r.rolname, n.nspname, has_schema_privilege(r.rolname,n.oid,'USAGE'), has_schema_privilege(r.rolname,n.oid,'CREATE') from pg_roles r, pg_namespace n where r.rolname in ('dsr_app','dsr_retention','dsr_owner') and n.nspname in ('app','public');
