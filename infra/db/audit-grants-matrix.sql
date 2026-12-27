-- Matrix: tables grouped by privilege set per role (read-only). Also functions' EXECUTE for PUBLIC.
\pset format unaligned
\pset tuples_only on
with t as (
 select r.rolname, c.relname, coalesce(string_agg(left(pr,1) || case when pr='TRUNCATE' then 'T' when pr='TRIGGER' then 'g' when pr='REFERENCES' then 'f' else '' end, '' order by pr) filter (where has_table_privilege(r.rolname,c.oid,pr)),'-') as p
 from pg_roles r cross join pg_class c join pg_namespace n on n.oid=c.relnamespace cross join unnest(array['SELECT','INSERT','UPDATE','DELETE','TRUNCATE','REFERENCES','TRIGGER']) pr
 where r.rolname in ('dsr_app','dsr_retention') and n.nspname='app' and c.relkind in ('r','p','v') group by 1,2)
select 'M', rolname, p, count(*), string_agg(relname, ' ' order by relname) from t group by 2,3 order by 2,3;
select 'PUBLIC-EXEC', p.proname from pg_proc p join pg_namespace n on n.oid=p.pronamespace where n.nspname='app' and has_function_privilege('public',p.oid,'EXECUTE');
select 'SECDEF', p.proname, p.proconfig from pg_proc p join pg_namespace n on n.oid=p.pronamespace where n.nspname='app' and p.prosecdef and not coalesce(p.proconfig::text like '%search_path%',false);
