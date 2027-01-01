#!/usr/bin/env bash
# Masar host health check and alerts (installed by harden.sh as /usr/local/sbin/masar-healthcheck, run every 5 min by
# masar-healthcheck.timer). Read-only: it never restarts anything.
#
#   sudo masar-healthcheck            # one run, prints the summary
#   journalctl -t masar-health        # history (one line per run)
#   cat /var/log/masar/alerts.log     # state changes and reminders only
#
# Checks: disk use of / and the Docker and /opt/masar file systems, memory and swap, the 7 masar containers
# (running + healthy), the app health URL through the proxy, failed systemd units, fail2ban and the host firewall,
# a pending reboot (security updates) and a server restart.
#
# Alerts: on a state change (OK -> WARN/CRIT, back to OK, server restarted) and every REMIND_HOURS while not OK:
#   - a line in the journal (tag masar-alert, priority warning/crit) and in /var/log/masar/alerts.log
#   - ALERT_HOOK, if set in /etc/masar/healthcheck.conf and executable: called as `ALERT_HOOK "<subject>"` with the
#     details on stdin. That is the place for email later (e.g. a script that pipes stdin into msmtp/sendmail with
#     the client's test Gmail). Nothing is sent by email until then.
# Never prints a secret value.
set -uo pipefail

CONF=/etc/masar/healthcheck.conf
DISK_WARN=80
DISK_CRIT=90
MIN_FREE_GB=10           # WARN below this many GB free on a checked file system (m4 R3M3-7)
MIN_FREE_GB_CRIT=5       # CRIT below this (= deploy.sh DEPLOY_MIN_FREE_GB default)
UPLOADS_WARN_GB=40       # WARN when the uploads volume passes this size
MEM_WARN_PCT=10          # warn when MemAvailable is below this % of RAM
SWAP_WARN_PCT=50
EXPECTED_CONTAINERS=7
COMPOSE_PROJECT=masar
HEALTH_URL=http://127.0.0.1:8080/healthz
APP_URL=http://127.0.0.1:8080/health/ready   # API readiness (DB, Redis) through Caddy -> nginx -> API
# p10 m4 B0-3: with a DOMAIN in the stack's .env (only DOMAIN and HTTPS_PORT are read from it) the app is checked over
# https://<DOMAIN> with curl --resolve to 127.0.0.1 (so the real certificate and name are tested without leaving the
# server; the preview gate lets health paths from private addresses through). No DOMAIN = the tunnel URLs above.
# healthcheck.conf may still set HEALTH_URL/APP_URL (and HEALTH_RESOLVE=, empty, to drop --resolve).
MASAR_ENV=/opt/masar/.env
HEALTH_RESOLVE=""
env_plain() { # key -> value of KEY= in MASAR_ENV (last one wins), without quotes/CR; never printed
  [[ -r $MASAR_ENV ]] || return 0
  sed -n "s/^$1=//p" "$MASAR_ENV" | tail -n 1 | tr -d "\"'\r "
}
health_domain=$(env_plain DOMAIN)
if [[ -n $health_domain ]]; then
  health_port=$(env_plain HTTPS_PORT)
  [[ $health_port =~ ^[0-9]+$ ]] || health_port=443
  health_base="https://$health_domain"
  [[ $health_port == 443 ]] || health_base="$health_base:$health_port"
  HEALTH_URL="$health_base/healthz"
  APP_URL="$health_base/health/ready"
  HEALTH_RESOLVE="$health_domain:$health_port:127.0.0.1"
fi
REMIND_HOURS=6
ALERT_HOOK=""
STATE_DIR=/var/lib/masar-health
ALERT_LOG=/var/log/masar/alerts.log
# shellcheck source=/dev/null
[[ -r $CONF ]] && . "$CONF"

level=0                  # 0 OK, 1 WARN, 2 CRIT
problems=()
add() { # level message
  local tag=WARN
  [[ $1 == 2 ]] && tag=CRIT
  problems+=("$tag: $2")
  (($1 > level)) && level=$1
  return 0
}

# ---- disk (unique file systems only)
declare -A seen=()
for path in / /var/lib/docker /opt/masar; do
  [[ -e $path ]] || continue
  read -r fs pct < <(df -P "$path" | awk 'NR==2 {gsub("%","",$5); print $1, $5}')
  [[ -n ${seen[$fs]:-} ]] && continue
  seen[$fs]=1
  free_gb=$(df -Pk "$path" | awk 'NR==2 {print int($4 / 1048576)}')
  if ((pct >= DISK_CRIT)); then add 2 "disk $path ${pct}% used (>= ${DISK_CRIT}%)"
  elif ((pct >= DISK_WARN)); then add 1 "disk $path ${pct}% used (>= ${DISK_WARN}%)"; fi
  # m4 R3M3-7: absolute floor too (deploy needs 5 GB, a backup ~2x data + 1 GB).
  if ((free_gb < MIN_FREE_GB_CRIT)); then add 2 "disk $path only ${free_gb} GB free (< ${MIN_FREE_GB_CRIT} GB: deploys and backups will refuse)"
  elif ((free_gb < MIN_FREE_GB)); then add 1 "disk $path only ${free_gb} GB free (< ${MIN_FREE_GB} GB)"; fi
  disk_summary="${disk_summary:-}${disk_summary:+, }$path ${pct}% (${free_gb} GB free)"
done
# ---- data growth (m4 R3M3-7): uploads volume and local backups, in MB, logged every run for the trend.
vol_mb() { local mp; mp=$(docker volume inspect "$1" -f '{{.Mountpoint}}' 2>/dev/null) && du -sm "$mp" 2>/dev/null | cut -f1; }
uploads_mb=$(vol_mb masar_uploads); uploads_mb=${uploads_mb:-?}
backups_mb=$(du -sm /opt/masar/backups 2>/dev/null | cut -f1); backups_mb=${backups_mb:-?}
if [[ $uploads_mb =~ ^[0-9]+$ ]] && ((uploads_mb > UPLOADS_WARN_GB * 1024)); then
  add 1 "uploads volume ${uploads_mb} MB (> ${UPLOADS_WARN_GB} GB: plan more disk or object storage, runbook 03 section 6a)"
fi

# ---- memory and swap
read -r mem_total mem_avail swap_total swap_free < <(awk '/^MemTotal:/{t=$2} /^MemAvailable:/{a=$2}
  /^SwapTotal:/{st=$2} /^SwapFree:/{sf=$2} END {print t, a, st, sf}' /proc/meminfo)
mem_pct=$((mem_avail * 100 / mem_total))
((mem_pct < MEM_WARN_PCT)) && add 1 "memory low: ${mem_pct}% available"
if ((swap_total > 0)); then
  swap_used_pct=$(((swap_total - swap_free) * 100 / swap_total))
  ((swap_used_pct >= SWAP_WARN_PCT)) && add 1 "swap ${swap_used_pct}% used"
else
  swap_used_pct=-1
  add 1 "no swap configured"
fi

# ---- containers
if command -v docker >/dev/null 2>&1 && docker info >/dev/null 2>&1; then
  mapfile -t rows < <(docker ps -a --filter "label=com.docker.compose.project=$COMPOSE_PROJECT" \
    --format '{{.Label "com.docker.compose.service"}}|{{.State}}|{{.Status}}')
  healthy=0
  for row in "${rows[@]}"; do
    IFS='|' read -r svc state status <<<"$row"
    if [[ $state != running ]]; then add 2 "container $svc is $state"
    elif [[ $status == *"(unhealthy)"* ]]; then add 2 "container $svc is unhealthy"
    elif [[ $status == *"(healthy)"* ]]; then healthy=$((healthy + 1))
    else add 1 "container $svc: $status"; fi
  done
  ((${#rows[@]} < EXPECTED_CONTAINERS)) && add 2 "only ${#rows[@]} of $EXPECTED_CONTAINERS masar containers exist"
  containers_summary="$healthy/${#rows[@]} healthy"
else
  add 2 "docker is not running"
  containers_summary="docker down"
fi

# ---- app through the proxy (Caddy -> nginx -> API)
for url in "$HEALTH_URL" "$APP_URL"; do
  [[ -n $url ]] || continue
  resolve=()
  [[ -n $HEALTH_RESOLVE ]] && resolve=(--resolve "$HEALTH_RESOLVE")
  code=$(curl -s -o /dev/null -m 10 -w '%{http_code}' "${resolve[@]}" "$url" 2>/dev/null) || code=000
  [[ $code == 200 ]] || add 2 "$url answered $code"
done

# ---- host services
failed_units=$(systemctl list-units --state=failed --plain --no-legend 2>/dev/null | awk '{print $1}' | paste -sd, -)
[[ -n $failed_units ]] && add 1 "failed systemd units: $failed_units"
systemctl is-active --quiet fail2ban || add 1 "fail2ban is not running"
nft list table inet masar_host >/dev/null 2>&1 || add 2 "host firewall table inet masar_host is missing"
# ---- backups (m3: masar-backup writes these stamps)
if [[ -x /usr/local/sbin/masar-backup ]]; then
  for kind in last-ok last-offsite; do
    f=/var/lib/masar-backup/$kind
    if [[ ! -f $f ]]; then
      add 1 "backup: no $kind yet$([[ $kind == last-offsite ]] && echo ' (pCloud not connected?)')"
    elif (( $(date +%s) - $(stat -c %Y "$f") > ${BACKUP_MAX_AGE_HOURS:-26} * 3600 )); then
      add 1 "backup: $kind older than ${BACKUP_MAX_AGE_HOURS:-26} h ($(cat "$f"))"
    fi
  done
fi
# ---- database grants (m3 R3M3-2/-4: same read-only check as deploy.sh)
GRANTS_SQL=${GRANTS_SQL:-/opt/masar/repo/infra/db/check-grants.sql}
pg_cid=$(docker ps -q --filter "label=com.docker.compose.project=$COMPOSE_PROJECT" \
  --filter label=com.docker.compose.service=postgres 2>/dev/null | head -1)
if [[ -f $GRANTS_SQL && -n $pg_cid ]]; then
  if bad=$(docker exec -i "$pg_cid" sh -c 'psql -X -q -At -U postgres -d "$POSTGRES_APP_DB" -v ON_ERROR_STOP=1' <"$GRANTS_SQL" 2>/dev/null); then
    [[ -z $bad ]] || add 1 "database grants drift: $bad (drift after the ProductionGrants migration: repair with infra/db/fix-grants-p8m2.sql)"
  else
    add 1 "database grants check could not run"
  fi
fi
if [[ -f /run/reboot-required ]]; then
  pkgs=$(paste -sd, - </run/reboot-required.pkgs 2>/dev/null || true)
  add 1 "reboot required by updates${pkgs:+ ($pkgs)}: plan a reboot (sudo reboot), it is never automatic"
fi

# ---- summary line (journal, every run)
names=(OK WARN CRIT)
status=${names[$level]}
summary="$status | disk ${disk_summary:-?} | mem ${mem_pct}% free | swap ${swap_used_pct}% used | containers $containers_summary | uploads ${uploads_mb} MB | backups ${backups_mb} MB"
# p13 (CR-5): shown on every run while the client's free-test-sender switch is on (a notice, not a WARN: it is a decision).
[[ $(env_plain SMS_ALLOW_TEST_SENDER) == true ]] && summary="$summary | SMS FREE-TEST SENDER ALLOWED ($(env_plain APP_MODE))"
prio=(info warning crit)
logger -t masar-health -p "user.${prio[$level]}" -- "$summary${problems[*]:+ | ${problems[*]}}"
echo "$summary"
for p in "${problems[@]}"; do echo "  $p"; done

# ---- alerts on change / reboot / reminder
mkdir -p "$STATE_DIR" "$(dirname "$ALERT_LOG")"
now=$(date +%s)
last_status=$(cat "$STATE_DIR/status" 2>/dev/null || echo OK)
last_alert=$(cat "$STATE_DIR/last_alert" 2>/dev/null || echo 0)
boot_id=$(cat /proc/sys/kernel/random/boot_id)
last_boot=$(cat "$STATE_DIR/boot_id" 2>/dev/null || echo "")

send_alert() { # subject body
  local subject host
  host="$(hostname -s)"
  subject="[masar $host] $1"
  logger -t masar-alert -p "user.${prio[$level]}" -- "$subject"
  printf '%s %s\n%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$subject" "$2" >>"$ALERT_LOG"
  if [[ -n $ALERT_HOOK && -x $ALERT_HOOK ]]; then
    printf '%s\n' "$2" | timeout 60 "$ALERT_HOOK" "$subject" || logger -t masar-alert -p user.err "alert hook failed"
  fi
  echo "$now" >"$STATE_DIR/last_alert"
}

details=$(printf '%s\n' "$summary" "${problems[@]}")
if [[ -n $last_boot && $boot_id != "$last_boot" ]]; then
  send_alert "server restarted (up since $(uptime -s))" "$details"
fi
echo "$boot_id" >"$STATE_DIR/boot_id"
if [[ $status != "$last_status" ]]; then
  send_alert "$last_status -> $status" "$details"
elif [[ $status != OK ]] && ((now - last_alert >= REMIND_HOURS * 3600)); then
  send_alert "still $status" "$details"
fi
echo "$status" >"$STATE_DIR/status"
exit 0
