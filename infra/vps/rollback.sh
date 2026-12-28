#!/usr/bin/env bash
# Roll the stack back to an earlier image tag (default: the previous release).
#
#   rollback.sh [--to <tag>]
#
# Images only. Migrations are forward-only and are NOT reversed: if the old code cannot run on the current schema,
# restore the database from a backup (runbook: restore a backup). Safe to re-run.
SCRIPT_NAME=rollback
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() { sed -n '2,7p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

TO=""
while [[ $# -gt 0 ]]; do
  case $1 in
    --to) [[ $# -ge 2 ]] || die "--to needs a value"; TO=$2; shift 2 ;;
    -h | --help) usage; exit 0 ;;
    *) usage; die "unknown argument: $1" ;;
  esac
done

main() {
  local cur target
  require_docker
  acquire_lock
  load_env
  validate_env || exit 1

  cur="$(release_get current)"
  target="${TO:-$(release_get previous)}"
  [[ -n $target ]] || die "no previous release recorded in $RELEASES_DIR/previous: pass --to <tag>"
  [[ $target =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,100}$ ]] || die "invalid image tag: $target"
  [[ $target != "$cur" ]] || die "$target is already the current release"
  images_exist "$target" api worker web || die "images for $target are not on this server (pruned?): rebuild with 'deploy.sh --tag $target' from that commit"
  images_exist "$target" migrate >/dev/null 2>&1 || warn "masar-migrate:$target is missing (only needed for later deploys)"

  warn "rolling back ${cur:-?} -> $target. Migrations are NOT reversed (forward-only): if $target cannot use the current schema, restore a backup"
  if stack_up_tag "$target"; then
    release_set rollback "$target"
    info "DONE: $target is live (previous: $(release_get previous)). Run it again to switch back."
  else
    release_log rollback-failed "$target" "from:${cur:-none}"
    err "$target did not become healthy. current stays ${cur:-unset} in the records; look at status.sh and the logs"
    exit 1
  fi
}

main
