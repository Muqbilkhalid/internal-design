#!/usr/bin/env bash
# Masar backup (p10 R1 m3). Standalone: installed as /usr/local/sbin/masar-backup, run as root.
#
#   sudo bash infra/vps/backup.sh --install        # once per server (idempotent): packages, key, timer, pre-migrate hook
#   sudo masar-backup                              # full backup now (what the nightly timer runs)
#   sudo masar-backup --db-only --local-only --reason pre-migrate   # what deploy.sh's pre-migrate hook runs
#   sudo masar-backup --status                     # newest local backups + last off-server copy
#
# One backup = one encrypted file /opt/masar/backups/masar-<UTC stamp>-<reason>.tar.gpg holding:
#   db.dump      pg_dump -Fc of the app database (taken FIRST)
#   globals.sql  roles without passwords (pg_dumpall --globals-only --no-role-passwords)
#   uploads.tar  the uploads volume (taken AFTER the dump, so every file the dump refers to is in it)
#   dp-keys.tar  the API's ASP.NET Data Protection key ring (volume dp-keys, p10 m4; full backups only)
#   manifest.txt tag, migrations, sizes, sha256 of each part
# Encryption: gpg symmetric AES-256 with the passphrase in /etc/masar/backup.key (root 600, generated here, never
# printed). Without that passphrase no backup can be read: the client keeps a copy in his password manager.
# Off-server: if /etc/masar/rclone.conf has the remote "pcloud" (made by pcloud-connect.sh), the file is copied to
# pcloud:masar-backups/ and remote files older than REMOTE_KEEP_DAYS are deleted (pCloud Rewind keeps deleted files
# a while longer). Without it the upload is skipped with a warning.
# Never prints a secret value.
set -Eeuo pipefail
umask 077

MASAR_HOME=${MASAR_HOME:-/opt/masar}
ENV_FILE=$MASAR_HOME/.env
BACKUP_DIR=$MASAR_HOME/backups
KEY_FILE=/etc/masar/backup.key
RCLONE_CONF=/etc/masar/rclone.conf
REMOTE=pcloud:masar-backups
STATE_DIR=/var/lib/masar-backup
LOG_FILE=/var/log/masar/backup.log
LOCAL_KEEP_DAYS=${LOCAL_KEEP_DAYS:-14}
LOCAL_KEEP_MIN=3
REMOTE_KEEP_DAYS=${REMOTE_KEEP_DAYS:-30}
# m4 R3M3-7: free space needed in BACKUP_DIR = 2 x estimated size (raw parts + encrypted file) + this margin.
BACKUP_MIN_FREE_GB=${BACKUP_MIN_FREE_GB:-1}
ALERT_LOG=/var/log/masar/alerts.log
# shellcheck source=/dev/null
[[ -r /etc/masar/backup.conf ]] && . /etc/masar/backup.conf

ts() { date -u +%Y-%m-%dT%H:%M:%SZ; }
log() { printf '%s [backup] %s\n' "$(ts)" "$*" | tee -a "$LOG_FILE" >&2; }
# Alert = crit line in the journal (tag masar-alert) and in alerts.log, the same places as masar-healthcheck.
alert() {
  local subject
  subject="[masar $(hostname -s)] backup FAILED: $*"
  logger -t masar-alert -p user.crit -- "$subject" 2>/dev/null || true
  printf '%s %s\n' "$(ts)" "$subject" >>"$ALERT_LOG" 2>/dev/null || true
}
fail() { log "ERROR: $*"; alert "$*"; exit 1; }
trap 'fail "unexpected error at line $LINENO"' ERR
[[ $EUID -eq 0 ]] || { echo "run as root" >&2; exit 1; }
mkdir -p "$(dirname "$LOG_FILE")" "$STATE_DIR"

env_val() { # name default  (parse, never source .env)
  local v
  v=$(grep -E "^$1=" "$ENV_FILE" 2>/dev/null | tail -1 | cut -d= -f2- |
    sed -e 's/[[:space:]]#.*$//' -e 's/[[:space:]]*$//' -e 's/^"//' -e 's/"$//' -e "s/^'//" -e "s/'$//") || true
  printf '%s' "${v:-$2}"
}
pg_container() {
  docker ps -q --filter label=com.docker.compose.project=masar --filter label=com.docker.compose.service=postgres | head -1
}
psql_c() { docker exec "$PG" psql -X -q -At -U postgres -d "$1" -v ON_ERROR_STOP=1 -c "$2"; }

# ------------------------------------------------------------------------------------------------ install
install_all() {
  local self changed=0
  self="$(readlink -f "${BASH_SOURCE[0]}")"
  for p in gnupg rclone; do
    dpkg-query -W -f='${Status}' "$p" 2>/dev/null | grep -q 'install ok installed' || {
      DEBIAN_FRONTEND=noninteractive apt-get update -qq
      DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --no-install-recommends "$p" >/dev/null
      changed=$((changed + 1)); log "installed $p"; }
  done
  install -d -m 755 /etc/masar
  if [[ ! -s $KEY_FILE ]]; then
    (umask 077; openssl rand -base64 48 | tr -d '\n' >"$KEY_FILE")
    chmod 600 "$KEY_FILE"; changed=$((changed + 1))
    log "generated $KEY_FILE (root 600). The client must copy it into his password manager: sudo cat $KEY_FILE"
  fi
  install -d -m 700 -o 999 -g 0 "$BACKUP_DIR"
  if ! cmp -s "$self" /usr/local/sbin/masar-backup; then
    install -m 755 "$self" /usr/local/sbin/masar-backup; changed=$((changed + 1)); log "installed /usr/local/sbin/masar-backup"
  fi
  local tmp; tmp=$(mktemp)
  cat >"$tmp" <<'EOF'
# Managed by infra/vps/backup.sh --install (p10 R1 m3).
[Unit]
Description=Masar nightly backup (database + uploads, encrypted, off-server copy)
After=docker.service
Wants=docker.service

[Service]
Type=oneshot
ExecStart=/usr/local/sbin/masar-backup --reason nightly
Nice=10
IOSchedulingClass=idle
TimeoutStartSec=3h
EOF
  cmp -s "$tmp" /etc/systemd/system/masar-backup.service || { install -m 644 "$tmp" /etc/systemd/system/masar-backup.service; changed=$((changed + 1)); }
  cat >"$tmp" <<'EOF'
# Managed by infra/vps/backup.sh --install (p10 R1 m3). Times are UTC (00:30 UTC = 03:30 Riyadh).
[Unit]
Description=Masar nightly backup at 00:30 UTC

[Timer]
OnCalendar=*-*-* 00:30:00 UTC
RandomizedDelaySec=10min
Persistent=true

[Install]
WantedBy=timers.target
EOF
  cmp -s "$tmp" /etc/systemd/system/masar-backup.timer || { install -m 644 "$tmp" /etc/systemd/system/masar-backup.timer; changed=$((changed + 1)); }
  cat >"$tmp" <<'EOF'
#!/bin/sh
# Managed by infra/vps/backup.sh --install. Called by deploy.sh before migrations: database dump, local only.
exec /usr/local/sbin/masar-backup --db-only --local-only --reason "pre-migrate-${MASAR_TAG:-unknown}"
EOF
  install -d -m 755 "$MASAR_HOME/hooks"
  cmp -s "$tmp" "$MASAR_HOME/hooks/pre-migrate" || { install -m 755 "$tmp" "$MASAR_HOME/hooks/pre-migrate"; changed=$((changed + 1)); }
  rm -f "$tmp"
  systemctl daemon-reload
  systemctl is-enabled --quiet masar-backup.timer || { systemctl enable --now --quiet masar-backup.timer; changed=$((changed + 1)); }
  log "install done: $changed change(s). Next run: $(systemctl show masar-backup.timer -p NextElapseUSecRealtime --value)"
}

status() {
  echo "local backups ($BACKUP_DIR):"
  find "$BACKUP_DIR" -maxdepth 1 -name 'masar-*.tar.gpg' -printf '  %TY-%Tm-%TdT%TH:%TMZ %s %f\n' | sort | tail -10 || true
  echo "last ok:       $(cat "$STATE_DIR/last-ok" 2>/dev/null || echo never)"
  echo "last offsite:  $(cat "$STATE_DIR/last-offsite" 2>/dev/null || echo never)"
  echo "pcloud:        $([[ -s $RCLONE_CONF ]] && echo connected || echo 'not connected (run pcloud-connect.sh)')"
}

# ------------------------------------------------------------------------------------------------ backup
REASON=manual DB_ONLY=0 LOCAL_ONLY=0
while [[ $# -gt 0 ]]; do
  case $1 in
    --install) install_all; exit 0 ;;
    --status) status; exit 0 ;;
    --reason) REASON=$(printf '%s' "${2:-manual}" | tr -c 'A-Za-z0-9._-' '-'); shift 2 ;;
    --db-only) DB_ONLY=1; shift ;;
    --local-only) LOCAL_ONLY=1; shift ;;
    -h | --help) sed -n '2,22p' "$0"; exit 0 ;;
    *) echo "unknown argument: $1" >&2; exit 2 ;;
  esac
done
[[ -s $KEY_FILE ]] || fail "$KEY_FILE missing: run backup.sh --install"
exec 8>/run/masar-backup.lock
flock -n 8 || fail "another backup is running"

PG=$(pg_container); [[ -n $PG ]] || fail "postgres container is not running"
DB=$(env_val POSTGRES_APP_DB dsr)

# ---- pre-flight disk space (m4 R3M3-7): never start a backup that would fill the disk.
[[ $BACKUP_MIN_FREE_GB =~ ^[0-9]+$ ]] || fail "BACKUP_MIN_FREE_GB must be a whole number of GB"
est_kb=$(( $(psql_c "$DB" "select pg_database_size(current_database())") / 1024 ))
if ((DB_ONLY == 0)); then
  for vol in masar_uploads masar_dp-keys; do
    mp=$(docker volume inspect "$vol" -f '{{.Mountpoint}}' 2>/dev/null) || continue
    est_kb=$((est_kb + $(du -sk "$mp" | cut -f1)))
  done
fi
need_kb=$((est_kb * 2 + BACKUP_MIN_FREE_GB * 1024 * 1024))
free_kb=$(df -Pk "$BACKUP_DIR" | awk 'NR==2 {print $4}')
if [[ -z $free_kb ]] || ((free_kb < need_kb)); then
  fail "not enough free disk space in $BACKUP_DIR: $((${free_kb:-0} / 1024)) MB free, need $((need_kb / 1024)) MB (estimate $((est_kb / 1024)) MB x2 + ${BACKUP_MIN_FREE_GB} GB); no backup taken"
fi
log "free space ok: $((free_kb / 1024)) MB free, need $((need_kb / 1024)) MB (estimate $((est_kb / 1024)) MB)"

STAMP=$(date -u +%Y%m%dT%H%M%SZ)
NAME="masar-$STAMP-$REASON"
WORK=$(mktemp -d "$BACKUP_DIR/.work-XXXXXX")
trap 'rm -rf "$WORK"' EXIT
t0=$(date +%s.%N)
el() { awk -v a="$1" -v b="$(date +%s.%N)" 'BEGIN{printf "%.1f", b-a}'; }

log "start $NAME (db $DB, db-only=$DB_ONLY, local-only=$LOCAL_ONLY)"
t=$(date +%s.%N)
docker exec "$PG" pg_dump -U postgres -d "$DB" -Fc -Z 6 >"$WORK/db.dump"
docker exec -i "$PG" pg_restore -l <"$WORK/db.dump" >/dev/null || fail "dump is not readable by pg_restore"
t_dump=$(el "$t")
docker exec "$PG" pg_dumpall -U postgres --globals-only --no-role-passwords >"$WORK/globals.sql"
t=$(date +%s.%N)
if ((DB_ONLY == 0)); then
  up=$(docker volume inspect masar_uploads -f '{{.Mountpoint}}' 2>/dev/null) || fail "volume masar_uploads not found"
  tar -C "$up" --numeric-owner -cf "$WORK/uploads.tar" .
  files=$(find "$up" -type f | wc -l)
  # p10 m4 (T5-6): the API's Data Protection key ring. Missing volume (stack older than m4) = warning, not a failure.
  if dp=$(docker volume inspect masar_dp-keys -f '{{.Mountpoint}}' 2>/dev/null); then
    tar -C "$dp" --numeric-owner -cf "$WORK/dp-keys.tar" .
    dp_files=$(find "$dp" -type f | wc -l)
  else
    log "WARN: volume masar_dp-keys not found: Data Protection keys not in this backup"
    dp_files="-"
  fi
else
  files="-"; dp_files="-"
fi
t_up=$(el "$t")
data=(db.dump globals.sql)
((DB_ONLY)) || data+=(uploads.tar)
if [[ -f $WORK/dp-keys.tar ]]; then data+=(dp-keys.tar); fi
{
  echo "name=$NAME"; echo "created_utc=$STAMP"; echo "host=$(hostname -s)"; echo "db=$DB"
  echo "release=$(cat "$MASAR_HOME/releases/current" 2>/dev/null || echo unknown)"
  echo "migrations=$(psql_c "$DB" "select count(*)||' last='||max(migration_id) from app.__ef_migrations_history")"
  echo "upload_files=$files"
  echo "dp_key_files=$dp_files"
  (cd "$WORK" && sha256sum "${data[@]}" | sed 's/^/sha256 /')
  (cd "$WORK" && du -b "${data[@]}" | awk '{print "bytes "$2"="$1}')
} >"$WORK/manifest.txt"
t=$(date +%s.%N)
OUT="$BACKUP_DIR/$NAME.tar.gpg"
tar -C "$WORK" -cf - manifest.txt "${data[@]}" |
  gpg --batch --quiet --yes --pinentry-mode loopback --passphrase-file "$KEY_FILE" \
      --symmetric --cipher-algo AES256 --s2k-digest-algo SHA512 --compress-algo none -o "$OUT.part"
mv "$OUT.part" "$OUT"
chown 999:0 "$OUT"; chmod 600 "$OUT"
t_enc=$(el "$t")
size=$(du -h "$OUT" | cut -f1)
log "local ok: $OUT ($size; dump ${t_dump}s, uploads ${t_up}s [$files files], encrypt ${t_enc}s)"
ts >"$STATE_DIR/last-ok"

# local retention: older than LOCAL_KEEP_DAYS, but never the newest LOCAL_KEEP_MIN
mapfile -t old < <(find "$BACKUP_DIR" -maxdepth 1 -name 'masar-*.tar.gpg' -printf '%T@ %p\n' | sort -rn | cut -d' ' -f2- | tail -n +$((LOCAL_KEEP_MIN + 1)))
for f in "${old[@]}"; do
  if [[ -n $(find "$f" -mtime +"$LOCAL_KEEP_DAYS") ]]; then rm -f "$f"; log "local retention: removed $(basename "$f")"; fi
done

# off-server
if ((LOCAL_ONLY)); then
  log "off-server copy skipped (--local-only)"
elif [[ ! -s $RCLONE_CONF ]]; then
  log "WARN: off-server copy skipped: pCloud not connected ($RCLONE_CONF missing; see runbook part 06)"
  logger -t masar-alert -p user.warning -- "[masar $(hostname -s)] backup kept LOCAL only: pCloud not connected"
else
  t=$(date +%s.%N)
  rclone --config "$RCLONE_CONF" copyto "$OUT" "$REMOTE/$NAME.tar.gpg" --retries 5 --low-level-retries 10 -q ||
    fail "upload to pCloud failed (local copy is kept)"
  rsize=$(rclone --config "$RCLONE_CONF" size "$REMOTE/$NAME.tar.gpg" --json | grep -o '"bytes":[0-9]*' | cut -d: -f2)
  [[ $rsize == "$(stat -c %s "$OUT")" ]] || fail "pCloud copy size differs (remote $rsize)"
  rclone --config "$RCLONE_CONF" delete "$REMOTE" --min-age "${REMOTE_KEEP_DAYS}d" --include 'masar-*.tar.gpg' -q || log "WARN: remote retention failed"
  log "off-server ok: $REMOTE/$NAME.tar.gpg (${rsize} bytes, $(el "$t")s)"
  ts >"$STATE_DIR/last-offsite"
fi
log "done $NAME in $(el "$t0")s"
