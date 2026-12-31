#!/usr/bin/env bash
# Set the preview-gate login (p10 m4 A5). Run by the CLIENT as khalid:
#
#   sudo bash /opt/masar/repo/infra/vps/gate-password.sh [--user NAME] [--apply]
#
# Asks for the gate password twice (hidden, never echoed or logged), hashes it with bcrypt inside the pinned Caddy image
# (`caddy hash-password`, the password goes in on stdin, never on a command line) and writes ONLY these to
# /opt/masar/.env (mode 600):  GATE_USER, GATE_PASSWORD_HASH (base64 of the bcrypt hash), GATE_TOKEN (new random value:
# old gate cookies stop working). The plain password is stored nowhere.
#   --user NAME  gate user name (default: the current GATE_USER, else "masar-preview"); letters, digits, . _ -
#   --apply      afterwards check the .env and recreate ONLY the caddy container (no app restart, no migration)
# It does NOT switch the gate on: ACCESS_GATE=basic in .env (then --apply or deploy.sh) does that. See runbook part 02 §6.
SCRIPT_NAME="gate-password"
# shellcheck source=lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
umask 077

user="" apply=0
while [[ $# -gt 0 ]]; do
  case $1 in
    --user) [[ $# -ge 2 ]] || die "--user needs a name"; user=$2; shift 2 ;;
    --apply) apply=1; shift ;;
    -h | --help) sed -n '2,13p' "$0"; exit 0 ;;
    *) die "unknown argument: $1" ;;
  esac
done

require_root
need_cmd docker
[[ -f $MASAR_ENV ]] || die "env file missing: $MASAR_ENV (run bootstrap.sh)"
load_env
[[ -n $user ]] || user="$(env_get GATE_USER masar-preview)"
[[ $user =~ ^[A-Za-z0-9._-]{1,64}$ ]] || die "user name must be 1-64 letters, digits, . _ -"
image="$(env_get CADDY_IMAGE caddy:2.10-alpine)"

# ---- password: hidden, twice, minimum 12 characters
[[ -t 0 ]] || die "run this in a terminal (the password is typed, not piped)"
IFS= read -r -s -p "Gate password for '$user' (min. 12 characters, not shown): " pw1; echo >&2
IFS= read -r -s -p "Same password again: " pw2; echo >&2
[[ $pw1 == "$pw2" ]] || { unset pw1 pw2; die "the two passwords differ; nothing was changed"; }
unset pw2
[[ ${#pw1} -ge 12 ]] || { unset pw1; die "too short (min. 12 characters); nothing was changed"; }

# ---- bcrypt hash inside the Caddy image (no network). printf is a shell builtin: the password is never in `ps`.
hash="$(printf '%s\n' "$pw1" | docker run --rm -i --network none "$image" caddy hash-password 2>/dev/null | tail -n 1 | tr -d '\r')" || true
unset pw1
[[ $hash == \$2[aby]\$* && ${#hash} -eq 60 ]] || die "caddy hash-password did not return a bcrypt hash; nothing was changed"
hash_b64="$(printf '%s' "$hash" | base64 -w0)"
unset hash
token="$(head -c 32 /dev/urandom | od -An -tx1 | tr -d ' \n')"
[[ $token =~ ^[a-f0-9]{64}$ ]] || die "could not create GATE_TOKEN; nothing was changed"

# ---- write the three keys (replace or append), atomically, keeping owner and mode 600. Values never printed.
tmp="$(mktemp "$(dirname "$MASAR_ENV")/.env.gate.XXXXXX")"
trap 'rm -f "$tmp"' EXIT
GP_USER=$user GP_HASH=$hash_b64 GP_TOKEN=$token awk '
  BEGIN { v["GATE_USER"] = ENVIRON["GP_USER"]; v["GATE_PASSWORD_HASH"] = ENVIRON["GP_HASH"]; v["GATE_TOKEN"] = ENVIRON["GP_TOKEN"] }
  {
    line = $0; sub(/\r$/, "", line)
    if (match(line, /^[[:space:]]*(export[[:space:]]+)?(GATE_USER|GATE_PASSWORD_HASH|GATE_TOKEN)=/)) {
      k = line; sub(/^[[:space:]]*(export[[:space:]]+)?/, "", k); sub(/=.*/, "", k)
      if (!(k in done)) { print k "=" v[k]; done[k] = 1 }
      next
    }
    print $0
  }
  END {
    n = split("GATE_USER GATE_PASSWORD_HASH GATE_TOKEN", order, " ")
    for (i = 1; i <= n; i++) if (!(order[i] in done)) print order[i] "=" v[order[i]]
  }' "$MASAR_ENV" >"$tmp"
unset hash_b64 token
chown --reference="$MASAR_ENV" "$tmp"
chmod 600 "$tmp"
mv -f "$tmp" "$MASAR_ENV"
trap - EXIT

load_env
info "gate login saved for user '$user' (hash and token in $MASAR_ENV; the password itself is not stored)"
info "ACCESS_GATE is '$(env_get ACCESS_GATE off)'"

if [[ $apply -eq 1 ]]; then
  require_docker
  validate_env || die "the .env has problems (listed above); caddy was not changed"
  compose up -d --no-deps --force-recreate caddy >/dev/null
  info "caddy recreated with the new gate settings"
else
  info "to use it: ACCESS_GATE=basic in $MASAR_ENV, then run this script with --apply (or deploy.sh)"
fi
echo "OK"
