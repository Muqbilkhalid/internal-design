#!/bin/bash
# temporary restore drill script (deleted after the run)
P="-h localhost -U claudelocal_admin"
cd "$LOCALAPPDATA/dsr/staging/backups" || exit 1
D=dsr_staging_drill_$(date +%Y%m%d-%H%M%S).dump
s=$(date +%s.%N); pg_dump $P -Fc -f $D dsr_staging; e=$(date +%s.%N); echo "dump_s $(echo "$e-$s"|bc)"; ls -l $D
psql $P -d postgres -Atc "create database dsr_restore_drill"
s=$(date +%s.%N); pg_restore $P -d dsr_restore_drill -j 4 $D 2>&1 | tail -5; e=$(date +%s.%N); echo "restore_s $(echo "$e-$s"|bc)"
q="select table_name, (xpath('/row/c/text()', query_to_xml('select count(*) c from public.'||quote_ident(table_name),false,true,'')))[1]::text from information_schema.tables where table_schema='public' and table_type='BASE TABLE' order by 1"
psql $P -d dsr_staging -Atc "$q" > /tmp/a.txt; psql $P -d dsr_restore_drill -Atc "$q" > /tmp/b.txt
wc -l /tmp/a.txt /tmp/b.txt; diff /tmp/a.txt /tmp/b.txt && echo COUNTS_MATCH
awk -F'|' '{s+=$2}END{print "rows",s}' /tmp/a.txt
m='select count(*), max("MigrationId") from "__EFMigrationsHistory"'
psql $P -d dsr_staging -Atc "$m"; psql $P -d dsr_restore_drill -Atc "$m"
psql $P -d dsr_staging -Atc 'select md5(string_agg("MigrationId",$$,$$ order by "MigrationId")) from "__EFMigrationsHistory"'
psql $P -d dsr_restore_drill -Atc 'select md5(string_agg("MigrationId",$$,$$ order by "MigrationId")) from "__EFMigrationsHistory"'
g="select md5(string_agg(c.relname||coalesce(c.relacl::text,'')||pg_get_userbyid(c.relowner),',' order by c.relname)), count(*) from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname='public' and c.relkind in ('r','S','v')"
psql $P -d dsr_staging -Atc "$g"; psql $P -d dsr_restore_drill -Atc "$g"
