set role dsr_owner;
select 'cities '||count(*) from app.cities;
select 'cities cols '||string_agg(column_name,',') from information_schema.columns where table_schema='app' and table_name='cities';
select 'lookup qa: '||code from app.cities where code ~* 'qa|perf|test' or name_en ~* 'qa|perf|test';
select 'ds qa: '||code from app.design_styles where code ~* 'qa|perf|test' or name_en ~* 'qa|perf|test';
select 'pt qa: '||code from app.property_types where code ~* 'qa|perf|test' or name_en ~* 'qa|perf|test';
select 'st qa: '||code from app.space_types where code ~* 'qa|perf|test' or name_en ~* 'qa|perf|test';
select 'audit city actions '||action||' '||count(*) from app.audit_log where entity_type in ('CITY','DESIGN_STYLE','PROPERTY_TYPE','SPACE_TYPE') group by action;
select 'catalog qa name_ar sample '||name_ar from app.catalog_services where name_en ~* '^qa' limit 2;
