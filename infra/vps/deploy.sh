#!/usr/bin/env bash
# Deploy the stack on this server by image tag. Images are built here from the repo this script sits in.
#
#   deploy.sh [--tag <tag>] [--no-build] [--skip-migrate]
#
# Flow: validate .env -> build 4 images -> start postgres -> pre-migrate hook (m3: backup) -> migrate ->
#       up -d -> wait healthy -> record release -> prune old images.
# On a failure AFTER the migration/start the images are rolled back to the previous tag automatically.
# The DATABASE IS NOT rolled back (migrations are forward-only): restore from a backup if the old code cannot use the new schema.
# Safe to re-run. Env file: $MASAR_ENV (default /opt/masar/.env).
SCRIPT_NAME=deploy
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() { sed -n '2,12p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

TAG=""
DO_BUILD=1
DO_MIGRATE=1
while [[ $# -gt 0 ]]; do
  case $1 in
    --tag) [[ $# -ge 2 ]] || die "--tag needs a value"; TAG=$2; shift 2 ;;
    --no-build) DO_BUILD=0; shift ;;
    --skip-migrate) DO_MIGRATE=0; shift ;;
    -h | --help) usage; exit 0 ;;
    *) usage; die "unknown argument: $1" ;;
  esac
done

default_tag() {
  local sha
  command -v git >/dev/null 2>&1 || die "git not found; pass --tag"
  # The checkout belongs to the `deploy` user (it holds the GitHub deploy key) while this script runs as root:
  # trust that one directory explicitly, otherwise git refuses it ("dubious ownership").
  sha="$(git -c safe.directory="$REPO_DIR" -C "$REPO_DIR" rev-parse --short HEAD 2>/dev/null)" || die "$REPO_DIR is not a git checkout; pass --tag"
  if [[ -n "$(git -c safe.directory="$REPO_DIR" -C "$REPO_DIR" status --porcelain 2>/dev/null)" ]]; then
    warn "the working tree has uncommitted changes: tag gets -dirty and a timestamp (build is not reproducible from git)"
    sha="$sha-dirty-$(date -u +%Y%m%d%H%M%S)"
  fi
  printf '%s' "$sha"
}

prune_images() { # keep the newest N tags (+ current and previous), remove the rest
  local keep=$1 cur prev t i=0 img
  local -a tags
  local -A keepset=()
  cur="$(release_get current)"
  prev="$(release_get previous)"
  [[ -z $cur ]] || keepset[$cur]=1
  [[ -z $prev ]] || keepset[$prev]=1
  mapfile -t tags < <(docker image ls masar-api --format '{{.Tag}}' | grep -v '^<none>$' || true)   # newest first
  for t in "${tags[@]}"; do
    i=$((i + 1))
    [[ $i -gt $keep ]] || keepset[$t]=1
  done
  for t in "${tags[@]}"; do
    [[ -z ${keepset[$t]:-} ]] || continue
    for img in "${IMAGES[@]}"; do
      docker image rm "$img:$t" >/dev/null 2>&1 || true
    done
    info "pruned old images with tag $t"
  done
  docker image prune -f >/dev/null 2>&1 || true
  docker builder prune -f --filter until=168h >/dev/null 2>&1 || true
}

main() {
  local keep cur hook migrated=0
  require_docker
  acquire_lock
  load_env
  validate_env || exit 1

  keep="${KEEP_RELEASES:-$(env_get KEEP_RELEASES 5)}"
  [[ $keep =~ ^[0-9]+$ && $keep -ge 2 ]] || die "KEEP_RELEASES must be a number >= 2"

  [[ -n $TAG ]] || TAG="$(default_tag)"
  [[ $TAG =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,100}$ ]] || die "invalid image tag: $TAG"

  cur="$(release_get current)"
  [[ -n $cur ]] || cur="$(running_tag)"
  info "deploying tag $TAG (running now: ${cur:-nothing}), APP_MODE=$(env_get APP_MODE)"

  IMAGE_TAG=$TAG
  export IMAGE_TAG
  compose config -q || die "compose file or .env is invalid (see the message above)"

  # ---- 0. disk space (m4 R3M3-7): images are built in /var/lib/docker, the pre-migrate dump goes to the backups folder.
  local min_gb
  min_gb="$(env_get DEPLOY_MIN_FREE_GB 5)"
  [[ $min_gb =~ ^[0-9]+$ ]] || die "DEPLOY_MIN_FREE_GB must be a whole number of GB"
  [[ $DO_BUILD -eq 0 ]] || check_free_space /var/lib/docker "$min_gb" "deploy (image build)" || die "deploy stopped before any change"
  [[ $DO_MIGRATE -eq 0 ]] || check_free_space "$(env_get BACKUP_DIR "$MASAR_HOME/backups")" 1 "deploy (pre-migrate dump)" || die "deploy stopped before any change"

  # ---- 1. images
  if [[ $DO_BUILD -eq 1 ]]; then
    info "building images (api, worker, web, migrate) ..."
    compose --profile tools build || die "build failed; nothing was changed on the running stack"
  else
    images_exist "$TAG" api worker web migrate || die "--no-build: the images for tag $TAG do not exist; build first"
  fi

  # ---- 2. database up (first deploy: creates the volume and the roles), hook, migrations
  if [[ $DO_MIGRATE -eq 1 ]]; then
    info "starting postgres ..."
    compose up -d --wait --wait-timeout 240 postgres || die "postgres did not become healthy; nothing else was changed"

    # m3: the nightly-backup work installs $HOOKS_DIR/pre-migrate (a dump taken before every migration).
    hook="$HOOKS_DIR/pre-migrate"
    if [[ -x $hook ]]; then
      info "running the pre-migrate hook ($hook) ..."
      MASAR_TAG="$TAG" MASAR_ENV="$MASAR_ENV" "$hook" || die "pre-migrate hook failed; migrations NOT run, running stack untouched"
    elif [[ -e $hook ]]; then
      warn "$hook exists but is not executable: skipped"
    else
      [[ "$(env_get APP_MODE)" != production ]] || warn "no pre-migrate hook: no backup is taken before the migration (m3 not installed yet)"
      info "no pre-migrate hook installed"
    fi

    info "running migrations ..."
    migrated=1
    compose --profile tools run --rm -T migrate migrate \
      || die "migration failed. The running stack was NOT changed. EF applies each migration in a transaction; check the output above, restore from backup if unsure"

    # m3 (R3M3-2/-4): read-only grants check; a failure stops the deploy before the new images start.
    local grants_sql="$REPO_DIR/infra/db/check-grants.sql" bad
    if [[ -f $grants_sql ]]; then
      # shellcheck disable=SC2016 # $POSTGRES_APP_DB is expanded inside the container on purpose
      bad="$(compose exec -T postgres sh -c 'psql -X -q -At -U postgres -d "$POSTGRES_APP_DB" -v ON_ERROR_STOP=1' <"$grants_sql")" \
        || die "grants check could not run; the running stack was NOT changed"
      [[ -z $bad ]] || die "grants check FAILED ($bad). The ProductionGrants migration should have set them, so this is drift: repair with infra/db/fix-grants-p8m2.sql as postgres (connection limit: ALTER ROLE dsr_app CONNECTION LIMIT 60) (runbook 06 / backup-restore §9.3), then deploy again. Running stack NOT changed"
      info "grants check: OK"
    else
      warn "no $grants_sql: grants check skipped"
    fi
  else
    info "--skip-migrate: migrations and the pre-migrate hook are skipped"
  fi

  # ---- 3. start the new release
  info "starting the stack on tag $TAG ..."
  if ! stack_up_tag "$TAG"; then
    err "the new release did not become healthy"
    release_log deploy-failed "$TAG" "from:${cur:-none}"
    alert "deploy of $TAG failed (not healthy); automatic image rollback to ${cur:-nothing} follows"
    if [[ -n $cur && $cur != "$TAG" ]] && images_exist "$cur" api worker web >/dev/null 2>&1; then
      warn "rolling the IMAGES back to $cur automatically"
      if [[ $migrated -eq 1 ]]; then
        warn "THE DATABASE IS NOT ROLLED BACK: migrations already applied stay applied (forward-only). If $cur cannot run on this schema, restore a backup (runbook: restore)"
      fi
      if stack_up_tag "$cur"; then
        release_log auto-rollback "$cur" "after-failed:$TAG"
        warn "rolled back to $cur and it is healthy. The failed tag $TAG stays recorded only in history.log"
      else
        err "the rollback to $cur did not become healthy either: look at 'status.sh' and the logs, restore if needed"
      fi
    else
      warn "no previous release to roll back to (first deploy or its images were pruned): the stack was left as it is"
    fi
    exit 1
  fi

  # ---- 4. record and clean up
  release_set deploy "$TAG"
  prune_images "$keep"
  info "DONE: $TAG is live (previous: $(release_get previous))."
  [[ -z "$(env_get DOMAIN)" ]] || info "check https://$(env_get DOMAIN)/"
  info "rollback (images only): $SCRIPT_DIR/rollback.sh   |   state: $SCRIPT_DIR/status.sh"
}

main
