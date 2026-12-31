#!/usr/bin/env bash
# Masar restore drill (p10 R1 m3). Run as root. Restores one backup into a THROW-AWAY database and checks it.
#
#   sudo bash infra/vps/restore.sh <file.tar.gpg | pcloud:<name>.tar.gpg> [--db restore_drill] [--keep] [--compare-live]
#
#   source         a local file (/opt/masar/backups/...) or a file in the pCloud remote (downloaded first)
#   --db           scratch database name, must start with restore_ (default restore_drill). Never the live database.
#   --keep         keep the scratch database and the extracted files (default: drop/remove after the checks)
#   --compare-live compare table/row/migration/grant hashes with the live database (same values expected when the
#                  live data did not change since the backup)
#
# Steps, each timed: download (pCloud) -> decrypt + unpack -> sha256 check against manifest -> create scratch DB ->
# pg_restore -> checks (tables, rows, migrations, grants) -> uploads unpacked + file count vs manifest -> cleanup.
# A full recovery onto the live database (or a new server) is in docs/operations/backup-restore.md §9.
# Never prints a secret value.
set -Eeuo pipefail
umask 077
MASAR_HOME=${MASAR_HOME:-/opt/masar}
KEY_FILE=/etc/masar/backup.key
RCLONE_CONF=/etc/masar/rclone.conf
[[ $EUID -eq 0 ]] || { echo "run as root" >&2; exit 1; }
[[ $# -ge 1 ]] || { sed -n '2,16p' "$0"; exit 2; }
SRC=$1; shift
DBN=restore_drill KEEP=0 COMPARE=0
while [[ $# -gt 0 ]]; do
  case $1 in
    --db) DBN=$2; shift 2 ;;
    --keep) KEEP=1; shift ;;
    --compare-live) COMPARE=1; shift ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
[[ $DBN =~ ^restore_[a-z0-9_]{1,40}$ ]] || { echo "--db must match restore_[a-z0-9_]+" >&2; exit 2; }
LIVE=$(grep -E '^POSTGRES_APP_DB=' "$MASAR_HOME/.env" | tail -1 | cut -d= -f2- | sed -e 's/[[:space:]]#.*$//' -e 's/[[:space:]]*$//' | tr -d '"'"'") || true
LIVE=${LIVE:-dsr}
PG=$(docker ps -q --filter label=com.docker.compose.project=masar --filter label=com.docker.compose.service=postgres | head -1)
[[ -n $PG ]] || { echo "postgres container is not running" >&2; exit 1; }
q() { docker exec "$PG" psql -X -q -At -U postgres -d "$1" -v ON_ERROR_STOP=1 -c "$2"; }
say() { printf '%s [restore] %s\n' "$(date -u +%H:%M:%SZ)" "$*"; }
el() { awk -v a="$1" -v b="$(date +%s.%N)" 'BEGIN{printf "%.1f", b-a}'; }

WORK=$(mktemp -d /var/tmp/masar-restore-XXXXXX)
cleanup() { ((KEEP)) || { rm -rf "$WORK"; q postgres "drop database if exists \"$DBN\" with (force)" >/dev/null 2>&1 || true; }; }
trap cleanup EXIT
T0=$(date +%s.%N)

t_dl=0
if [[ $SRC == pcloud:* ]]; then
  [[ -s $RCLONE_CONF ]] || { echo "pCloud not connected" >&2; exit 1; }
  t=$(date +%s.%N)
  rclone --config "$RCLONE_CONF" copyto "pcloud:masar-backups/${SRC#pcloud:}" "$WORK/src.tar.gpg" -q
  SRC="$WORK/src.tar.gpg"; t_dl=$(el "$t")
  say "downloaded from pCloud ($(du -h "$SRC" | cut -f1)) in ${t_dl}s"
fi
[[ -s $SRC ]] || { echo "not found: $SRC" >&2; exit 1; }

t=$(date +%s.%N)
gpg --batch --quiet --pinentry-mode loopback --passphrase-file "$KEY_FILE" -d "$SRC" | tar -C "$WORK" -xf -
t_dec=$(el "$t")
(cd "$WORK" && grep '^sha256 ' manifest.txt | cut -d' ' -f2- | sha256sum -c --quiet -) || { echo "CHECKSUM MISMATCH" >&2; exit 1; }
say "decrypted + unpacked + sha256 ok in ${t_dec}s: $(grep -E '^(name|release|migrations|upload_files)=' "$WORK/manifest.txt" | paste -sd' ')"

[[ $(q postgres "select count(*) from pg_database where datname='$DBN'") == 0 ]] || q postgres "drop database \"$DBN\" with (force)"
t=$(date +%s.%N)
q postgres "create database \"$DBN\" with template template0 owner dsr_owner"
docker exec -i "$PG" pg_restore -U postgres -d "$DBN" --exit-on-error <"$WORK/db.dump"
t_rest=$(el "$t")
say "pg_restore into $DBN in ${t_rest}s"

CHECK_SQL="select (select count(*) from pg_tables where schemaname='app')
 ||' rows_md5='||(select md5(string_agg(tablename||'='||(xpath('/row/c/text()', query_to_xml(format('select count(*) c from %I.%I', schemaname, tablename), false, true, '')))[1]::text, ',' order by tablename)) from pg_tables where schemaname='app')
 ||' rows='||(select sum((xpath('/row/c/text()', query_to_xml(format('select count(*) c from %I.%I', schemaname, tablename), false, true, '')))[1]::text::bigint) from pg_tables where schemaname='app')
 ||' migrations='||(select count(*)||'/'||max(migration_id) from app.__ef_migrations_history)
 ||' grants_md5='||(select md5(string_agg(c.relname||coalesce(c.relacl::text,'')||pg_get_userbyid(c.relowner), ',' order by c.relname)) from pg_class c join pg_namespace n on n.oid=c.relnamespace where n.nspname='app' and c.relkind in ('r','S','v','m'))
 ||' acl_md5='||(select md5(coalesce((select string_agg(nspname||coalesce(nspacl::text,''), ',' order by nspname) from pg_namespace where nspname in ('app','hangfire','public')),'')
                          ||coalesce((select string_agg(x, ',' order by x) from (select pg_get_userbyid(defaclrole)::text||' '||defaclnamespace::regnamespace::text||' '||defaclobjtype::text||' '||coalesce(defaclacl::text,'') x from pg_default_acl) d),'')))"
t=$(date +%s.%N)
R=$(q "$DBN" "$CHECK_SQL")
say "restored: tables=$R"
if ((COMPARE)); then
  L=$(q "$LIVE" "$CHECK_SQL")
  if [[ $R == "$L" ]]; then say "compare with live $LIVE: IDENTICAL"; else say "compare with live $LIVE: DIFFERENT (live=$L)"; fi
fi
ext=$(q "$DBN" "select string_agg(extname,',' order by extname) from pg_extension")
say "extensions: $ext"
t_chk=$(el "$t")

t_upl=0
if [[ -f $WORK/uploads.tar ]]; then
  t=$(date +%s.%N)
  mkdir -p "$WORK/uploads" && tar -C "$WORK/uploads" -xf "$WORK/uploads.tar"
  n=$(find "$WORK/uploads" -type f | wc -l); t_upl=$(el "$t")
  want=$(grep '^upload_files=' "$WORK/manifest.txt" | cut -d= -f2)
  if [[ $n == "$want" ]]; then say "uploads: $n files unpacked (manifest $want) in ${t_upl}s: OK"
  else say "uploads: $n files, manifest says $want: MISMATCH"; exit 1; fi
fi
# p10 m4 (T5-6): Data Protection key ring (backups made before m4 have none).
if [[ -f $WORK/dp-keys.tar ]]; then
  mkdir -p "$WORK/dp-keys" && tar -C "$WORK/dp-keys" -xf "$WORK/dp-keys.tar"
  n=$(find "$WORK/dp-keys" -type f -name 'key-*.xml' | wc -l)
  want=$(grep '^dp_key_files=' "$WORK/manifest.txt" | cut -d= -f2)
  if [[ $n -ge 1 && $(find "$WORK/dp-keys" -type f | wc -l) == "$want" ]]; then say "dp-keys: $n key file(s) (manifest $want): OK"
  else say "dp-keys: $n key file(s), manifest says $want: MISMATCH"; exit 1; fi
else
  say "dp-keys: not in this backup (made before p10 m4)"
fi

if ((KEEP)); then say "kept: database $DBN, files $WORK"; else q postgres "drop database \"$DBN\" with (force)"; say "scratch database dropped, files removed"; fi
say "TIMINGS download=${t_dl}s decrypt=${t_dec}s restore=${t_rest}s checks=${t_chk}s uploads=${t_upl}s total=$(el "$T0")s"
