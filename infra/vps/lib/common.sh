#!/usr/bin/env bash
# shellcheck shell=bash
# Shared helpers for bootstrap.sh, deploy.sh, rollback.sh and status.sh (sourced, never executed).
# Rules: strict mode, the .env file is PARSED (never `source`d), secret values are never printed.

set -Eeuo pipefail

LIB_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
VPS_DIR="$(dirname "$LIB_DIR")"                       # <repo>/infra/vps
# REPO_DIR, HOOKS_DIR and IMAGES are used by the scripts that source this file.
# shellcheck disable=SC2034
REPO_DIR="$(cd "$VPS_DIR/../.." && pwd -P)"           # <repo>

MASAR_HOME="${MASAR_HOME:-/opt/masar}"
MASAR_ENV="${MASAR_ENV:-$MASAR_HOME/.env}"
COMPOSE_FILE="${MASAR_COMPOSE_FILE:-$VPS_DIR/compose.yml}"
RELEASES_DIR="${MASAR_RELEASES:-$MASAR_HOME/releases}"
# shellcheck disable=SC2034
HOOKS_DIR="${MASAR_HOOKS:-$MASAR_HOME/hooks}"
PROJECT_NAME="masar"
# shellcheck disable=SC2034
IMAGES=(masar-api masar-worker masar-web masar-migrate)   # built by compose.yml as <name>:<IMAGE_TAG>
HEALTH_TIMEOUT="${HEALTH_TIMEOUT:-600}"               # seconds; clamav's first start can take ~5 minutes

# ---------------------------------------------------------------------------------------------------- logging
_ts() { date -u +%Y-%m-%dT%H:%M:%SZ; }
info() { printf '%s [%s] %s\n' "$(_ts)" "${SCRIPT_NAME:-masar}" "$*" >&2; }
warn() { printf '%s [%s] WARN: %s\n' "$(_ts)" "${SCRIPT_NAME:-masar}" "$*" >&2; }
err()  { printf '%s [%s] ERROR: %s\n' "$(_ts)" "${SCRIPT_NAME:-masar}" "$*" >&2; }
die()  { err "$*"; exit 1; }

# Only the line number is printed (never the command text: it could carry a value).
_on_err() { err "unexpected failure (exit $1) at line $2 in ${3:-main}"; }
trap '_on_err "$?" "$LINENO" "${FUNCNAME[0]:-main}"' ERR

# ---------------------------------------------------------------------------------------------------- checks
require_root() { [[ ${EUID:-$(id -u)} -eq 0 ]] || die "run as root (sudo $0 ...)"; }

need_cmd() { command -v "$1" >/dev/null 2>&1 || die "missing command: $1 (run bootstrap.sh first)"; }

require_docker() {
  need_cmd docker
  need_cmd jq
  docker compose version >/dev/null 2>&1 || die "the docker compose plugin is missing (run bootstrap.sh)"
  docker info >/dev/null 2>&1 || die "cannot talk to the Docker daemon (is it running? are you root or in the docker group?)"
  [[ -f $COMPOSE_FILE ]] || die "compose file not found: $COMPOSE_FILE"
}

acquire_lock() {
  need_cmd flock
  mkdir -p "$MASAR_HOME"
  exec 9>"$MASAR_HOME/.deploy.lock"
  flock -n 9 || die "another deploy/rollback is running (lock: $MASAR_HOME/.deploy.lock)"
}

current_user() { printf '%s' "${SUDO_USER:-$(id -un)}"; }

# ---------------------------------------------------------------------------------------------------- .env parsing
declare -gA ENV_VALUES=()

# "  value   # comment" -> "value"; "quoted value" -> quoted value.
_clean_value() {
  local v=$1
  v="${v#"${v%%[![:space:]]*}"}"                      # trim leading blanks
  case $v in
    \"*) v=${v#\"}; v=${v%%\"*} ;;
    \'*) v=${v#\'}; v=${v%%\'*} ;;
    \#*) v="" ;;
    *)
      v=${v%%[[:space:]]#*}                           # drop an inline comment (needs a blank before '#')
      v="${v%"${v##*[![:space:]]}"}"                  # trim trailing blanks
      ;;
  esac
  printf '%s' "$v"
}

# Fills ENV_VALUES from an env file. Pure text parsing: nothing in the file is ever executed.
# Optional argument: the env file (default $MASAR_ENV).
# shellcheck disable=SC2120
load_env() {
  local file=${1:-$MASAR_ENV} line key re_skip re_kv
  re_skip='^[[:space:]]*(#|$)'
  re_kv='^[[:space:]]*(export[[:space:]]+)?([A-Za-z_][A-Za-z0-9_]*)=(.*)$'
  [[ -r $file ]] || die "env file not found or not readable: $file"
  ENV_VALUES=()
  while IFS= read -r line || [[ -n $line ]]; do
    line=${line%$'\r'}
    [[ $line =~ $re_skip ]] && continue
    if [[ $line =~ $re_kv ]]; then
      key=${BASH_REMATCH[2]}
      ENV_VALUES[$key]="$(_clean_value "${BASH_REMATCH[3]}")"
    fi
  done <"$file"
}

env_get() { printf '%s' "${ENV_VALUES[$1]:-${2:-}}"; }

# APP_MODE -> the ASP.NET environment name (case matters for appsettings.<Env>.json on Linux).
app_env_name() {
  case "$(env_get APP_MODE)" in
    prelaunch) printf 'Prelaunch' ;;
    production) printf 'Production' ;;
    *) printf '' ;;
  esac
}

# ---------------------------------------------------------------------------------------------------- validation
VALIDATION_ERRORS=0
_fail() { err "$*"; VALIDATION_ERRORS=$((VALIDATION_ERRORS + 1)); }

# Returns 1 when something blocks the deploy. Prints names and reasons only, never values.
validate_env() {
  local mode domain bind perm k v hosts creds secrets_dir
  local -a required_secrets=(POSTGRES_PASSWORD DSR_MIGRATOR_PASSWORD DSR_APP_PASSWORD DSR_RETENTION_PASSWORD
    JWT_PRIVATE_KEY UPLOADS_SIGNING_KEY AUTH_CODE_PEPPER REDIS_PASSWORD)
  local -a required_plain=(PUBLIC_URL ALLOWED_HOSTS)
  local -a alnum_only=(POSTGRES_PASSWORD DSR_MIGRATOR_PASSWORD DSR_APP_PASSWORD DSR_RETENTION_PASSWORD REDIS_PASSWORD)
  VALIDATION_ERRORS=0

  [[ -f $MASAR_ENV ]] || { err "env file missing: $MASAR_ENV (run bootstrap.sh)"; return 1; }
  perm="$(stat -c '%a' "$MASAR_ENV")"
  [[ $perm == 600 ]] || warn "$MASAR_ENV has mode $perm, expected 600 (chmod 600 $MASAR_ENV)"

  mode="$(env_get APP_MODE)"
  case $mode in
    prelaunch | production) ;;
    *) _fail "APP_MODE must be exactly 'prelaunch' or 'production' (it is '$mode')"; return 1 ;;
  esac

  domain="$(env_get DOMAIN)"
  bind="$(env_get PUBLIC_BIND_IP 127.0.0.1)"          # compose defaults an empty value to 127.0.0.1

  if [[ $mode == prelaunch ]]; then
    # The startup guard is OFF in this mode: it must never be reachable from the internet.
    [[ -z $domain ]] || _fail "APP_MODE=prelaunch is refused while DOMAIN is set (the production guard would be off on a public site)"
    [[ $bind == 127.0.0.1 ]] || _fail "APP_MODE=prelaunch is refused unless PUBLIC_BIND_IP=127.0.0.1 (it is '$bind')"
  fi

  for k in "${required_secrets[@]}" "${required_plain[@]}"; do
    [[ -n "$(env_get "$k")" ]] || _fail "required setting is empty: $k"
  done
  for k in "${alnum_only[@]}"; do
    v="$(env_get "$k")"
    [[ -z $v || $v =~ ^[A-Za-z0-9]+$ ]] || _fail "$k must contain only letters and digits (it goes into a connection string)"
  done
  v="$(env_get UPLOADS_SIGNING_KEY)"
  [[ -z $v || ${#v} -ge 32 ]] || _fail "UPLOADS_SIGNING_KEY is shorter than 32 characters"
  v="$(env_get JWT_PRIVATE_KEY)"
  [[ -z $v || $v =~ ^[A-Za-z0-9+/=]+$ ]] || _fail "JWT_PRIVATE_KEY must be one line of base64 (PKCS#8 DER)"
  v="$(env_get POSTGRES_APP_DB dsr)"
  [[ $v =~ ^[a-z0-9_]+$ ]] || _fail "POSTGRES_APP_DB must be lower-case letters, digits and _"

  if [[ -n $domain ]]; then
    hosts="$(env_get ALLOWED_HOSTS)"
    [[ ";$hosts;" == *";$domain;"* ]] || _fail "ALLOWED_HOSTS must contain DOMAIN (otherwise every request is rejected)"
    [[ $bind != 127.0.0.1 ]] || warn "DOMAIN is set but PUBLIC_BIND_IP=127.0.0.1: the site is not reachable from outside (domain mode wants 0.0.0.0, ports 80/443)"
    [[ "$(env_get PUBLIC_URL)" == "https://$domain"* ]] || warn "PUBLIC_URL does not start with https://$domain (links in emails would be wrong)"
  fi

  if [[ $mode == production ]]; then
    [[ -n $domain ]] || warn "production without DOMAIN: HTTP only on 127.0.0.1, no public access"
    if [[ -n "$(env_get SENDERS_SMS_PROVIDER)" ]]; then
      warn "SENDERS_SMS_PROVIDER is set, but the code still registers the DEVELOPMENT SMS sender until p9 M2 (Msegat): no real SMS is sent"
    fi
    [[ "$(env_get SENDERS_EMAIL_PROVIDER)" == Smtp && -n "$(env_get SMTP_HOST)" && -n "$(env_get SMTP_FROM_ADDRESS)" ]] \
      || warn "production needs SENDERS_EMAIL_PROVIDER=Smtp with SMTP_HOST and SMTP_FROM_ADDRESS (the startup guard will refuse to start otherwise)"
    creds="$(env_get FCM_CREDENTIALS_PATH)"
    if [[ "$(env_get SENDERS_PUSH_PROVIDER)" != Fcm || -z $creds ]]; then
      warn "production needs SENDERS_PUSH_PROVIDER=Fcm and FCM_CREDENTIALS_PATH (the startup guard will refuse to start otherwise)"
    else
      secrets_dir="$(env_get SECRETS_DIR "$MASAR_HOME/secrets")"
      [[ -f "$secrets_dir/$(basename "$creds")" ]] || warn "the FCM key file is not in $secrets_dir (name: $(basename "$creds"))"
    fi
  fi

  [[ $VALIDATION_ERRORS -eq 0 ]] || { err "$VALIDATION_ERRORS problem(s) in $MASAR_ENV (names only are shown; values are never printed)"; return 1; }
  info "env check ok (APP_MODE=$mode)"
}

# ---------------------------------------------------------------------------------------------------- compose
# Every compose call goes through here: same env file, same file, same project name.
# IMAGE_TAG: the exported one, else the current release, else "none" (enough for ps/logs/config).
compose() {
  local tag="${IMAGE_TAG:-}"
  [[ -n $tag ]] || tag="$(release_get current)"
  [[ -n $tag ]] || tag="none"
  env "IMAGE_TAG=$tag" "ASPNETCORE_ENVIRONMENT=$(app_env_name)" \
    docker compose --env-file "$MASAR_ENV" -f "$COMPOSE_FILE" -p "$PROJECT_NAME" "$@"
}

# Tag of the api container that is running now (empty when none).
running_tag() {
  local id img
  id="$(compose ps -q api 2>/dev/null | head -n1 || true)"
  [[ -n $id ]] || return 0
  img="$(docker inspect -f '{{.Config.Image}}' "$id" 2>/dev/null || true)"
  [[ $img == *:* ]] && printf '%s' "${img##*:}"
  return 0
}

# images_exist <tag> <short names...>   e.g. images_exist abc123 api worker web migrate
images_exist() {
  local tag=$1 s ok=0
  shift
  for s in "$@"; do
    if ! docker image inspect "masar-$s:$tag" >/dev/null 2>&1; then
      err "image not found locally: masar-$s:$tag"
      ok=1
    fi
  done
  return "$ok"
}

# Waits until EVERY service of the stack is running and healthy. Returns 1 on timeout or when one has exited.
# Optional argument: timeout in seconds (default $HEALTH_TIMEOUT).
# shellcheck disable=SC2120
wait_healthy() {
  local timeout=${1:-$HEALTH_TIMEOUT} start=$SECONDS last=-100 svc line state health json
  local -a expected pending failed
  mapfile -t expected < <(compose config --services)
  [[ ${#expected[@]} -gt 0 ]] || { err "compose reports no services"; return 1; }
  info "waiting up to ${timeout}s for healthy: ${expected[*]}"
  while :; do
    json="$(compose ps -a --format json 2>/dev/null || true)"
    pending=()
    failed=()
    for svc in "${expected[@]}"; do
      line="$(jq -rs --arg s "$svc" \
        '[.[] | if type == "array" then .[] else . end] | map(select(.Service == $s)) | .[0] // empty | "\(.State)|\(.Health // "")"' \
        <<<"$json" 2>/dev/null || true)"
      state=${line%%|*}
      health=${line#*|}
      if [[ -z $line ]]; then
        pending+=("$svc(not created)")
      elif [[ $state == exited || $state == dead ]]; then
        failed+=("$svc($state)")
      elif [[ $state == running && $health == healthy ]]; then
        :
      else
        pending+=("$svc(${state}${health:+/$health})")
      fi
    done
    if [[ ${#failed[@]} -gt 0 ]]; then
      err "service(s) stopped: ${failed[*]}"
      compose logs --tail 30 --no-color "${failed[@]%%\(*}" >&2 || true
      return 1
    fi
    if [[ ${#pending[@]} -eq 0 ]]; then
      info "all ${#expected[@]} services are healthy"
      return 0
    fi
    if (( SECONDS - start >= timeout )); then
      err "timeout after ${timeout}s, not healthy: ${pending[*]}"
      compose logs --tail 30 --no-color "${pending[@]%%\(*}" >&2 || true
      return 1
    fi
    if (( SECONDS - last >= 15 )); then
      info "waiting ($((SECONDS - start))s): ${pending[*]}"
      last=$SECONDS
    fi
    sleep 3
  done
}

# Starts the whole stack on <tag> and waits for health. Images only; the database is never touched.
stack_up_tag() {
  local tag=$1
  IMAGE_TAG=$tag
  export IMAGE_TAG
  compose up -d --remove-orphans || return 1
  wait_healthy
}

# ---------------------------------------------------------------------------------------------------- releases
# $RELEASES_DIR/current, /previous (one tag each) and /history.log (tab separated: time action tag from user).
release_get() {
  local f="$RELEASES_DIR/$1"
  if [[ -s $f ]]; then tr -d '[:space:]' <"$f"; fi
  return 0
}

_release_write() { # file value (atomic)
  local tmp
  tmp="$(mktemp "$RELEASES_DIR/.tmp.XXXXXX")"
  printf '%s\n' "$2" >"$tmp"
  chmod 644 "$tmp"
  mv -f "$tmp" "$RELEASES_DIR/$1"
}

# release_set <action> <tag>: the new tag becomes current, the old current becomes previous.
release_set() {
  local action=$1 new=$2 cur
  mkdir -p "$RELEASES_DIR"
  cur="$(release_get current)"
  if [[ $cur != "$new" ]]; then
    [[ -z $cur ]] || _release_write previous "$cur"
    _release_write current "$new"
  fi
  printf '%s\t%s\t%s\tfrom:%s\t%s\n' "$(_ts)" "$action" "$new" "${cur:-none}" "$(current_user)" >>"$RELEASES_DIR/history.log"
}

release_log() { # action tag note (history line without changing current/previous)
  mkdir -p "$RELEASES_DIR"
  printf '%s\t%s\t%s\t%s\t%s\n' "$(_ts)" "$1" "$2" "$3" "$(current_user)" >>"$RELEASES_DIR/history.log"
}
