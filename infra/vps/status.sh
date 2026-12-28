#!/usr/bin/env bash
# Shows the state of the stack: containers, health, release tags, volume sizes and the last log lines. Changes nothing.
#
#   status.sh
SCRIPT_NAME=status
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

main() {
  local json vol mp size
  require_docker
  load_env

  printf '== Release ==\n'
  printf 'current : %s\n' "$(release_get current)"
  printf 'previous: %s\n' "$(release_get previous)"
  printf 'running : %s\n' "$(running_tag)"
  printf 'mode    : %s   domain: %s\n' "$(env_get APP_MODE)" "${ENV_VALUES[DOMAIN]:-<none>}"
  if [[ -f $RELEASES_DIR/history.log ]]; then
    printf 'history (last 5):\n'
    tail -n 5 "$RELEASES_DIR/history.log" | sed 's/^/  /'
  fi

  printf '\n== Containers ==\n'
  compose ps -a || true

  printf '\n== Health per service ==\n'
  json="$(compose ps -a --format json 2>/dev/null || true)"
  jq -rs '[.[] | if type == "array" then .[] else . end] | .[] | "\(.Service)\t\(.State)\t\(.Health // "")\t\(.Status)"' <<<"$json" 2>/dev/null \
    | awk -F'\t' '{ printf "%-10s %-10s %-10s %s\n", $1, $2, ($3 == "" ? "-" : $3), $4 }' || true

  printf '\n== Disk ==\n'
  df -h / "$MASAR_HOME" 2>/dev/null | awk '!seen[$0]++' || true
  while IFS= read -r vol; do
    [[ -n $vol ]] || continue
    mp="$(docker volume inspect -f '{{.Mountpoint}}' "$vol" 2>/dev/null || true)"
    size="$(du -sh "$mp" 2>/dev/null | cut -f1 || true)"
    printf '%-22s %s\n' "$vol" "${size:-n/a (run as root)}"
  done < <(docker volume ls -q --filter "label=com.docker.compose.project=$PROJECT_NAME")

  printf '\n== Last 20 log lines: api, worker ==\n'
  compose logs --tail 20 --no-color api worker 2>&1 || true
}

main
