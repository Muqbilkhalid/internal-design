#!/usr/bin/env bash
# Prepare a fresh Debian 13 / Ubuntu 24.04 server for the Masar stack. Run as root. Safe to re-run: every step checks first.
#
#   sudo ./bootstrap.sh [--repo <git url> --ref <branch|tag>] [--force]
#
# Does: base packages, Docker Engine + compose plugin (Docker's apt repo), Docker log limits, the /opt/masar layout,
#       /opt/masar/.env from .env.example (random secrets only where EMPTY, never overwrites a value), optional clone.
# Does NOT: set APP_MODE or DOMAIN (you decide), harden the server (m2), schedule backups (m3), start the stack (deploy.sh).
# Never prints a secret value.
SCRIPT_NAME=bootstrap
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() { sed -n '2,10p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

REPO_URL=""
REPO_REF=""
FORCE=0
while [[ $# -gt 0 ]]; do
  case $1 in
    --repo) [[ $# -ge 2 ]] || die "--repo needs a value"; REPO_URL=$2; shift 2 ;;
    --ref) [[ $# -ge 2 ]] || die "--ref needs a value"; REPO_REF=$2; shift 2 ;;
    --force) FORCE=1; shift ;;
    -h | --help) usage; exit 0 ;;
    *) usage; die "unknown argument: $1" ;;
  esac
done
[[ -z $REPO_REF || -n $REPO_URL ]] || die "--ref needs --repo"

OS_ID=""
OS_CODENAME=""

# ------------------------------------------------------------------------------------------------ 1. operating system
check_os() {
  local id version codename like
  [[ -r /etc/os-release ]] || die "/etc/os-release not found: unsupported system"
  id="$(. /etc/os-release && printf '%s' "${ID:-}")"
  version="$(. /etc/os-release && printf '%s' "${VERSION_ID:-}")"
  codename="$(. /etc/os-release && printf '%s' "${VERSION_CODENAME:-}")"
  like="$(. /etc/os-release && printf '%s' "${ID_LIKE:-}")"
  if [[ ( $id == debian && $version == 13 ) || ( $id == ubuntu && $version == 24.04 ) ]]; then
    info "OS ok: $id $version ($codename)"
  elif [[ $FORCE -eq 1 ]]; then
    warn "unsupported OS ($id $version) accepted because of --force"
    if [[ $id != debian && $id != ubuntu ]]; then
      if [[ $like == *ubuntu* ]]; then id=ubuntu; elif [[ $like == *debian* ]]; then id=debian; fi
    fi
  else
    die "supported: Debian 13 and Ubuntu 24.04 (this is $id $version). Use --force to try anyway"
  fi
  [[ $id == debian || $id == ubuntu ]] || die "only Debian/Ubuntu derivatives are handled by this script"
  [[ -n $codename ]] || die "VERSION_CODENAME is empty: cannot pick Docker's apt suite"
  OS_ID=$id
  OS_CODENAME=$codename
}

# ------------------------------------------------------------------------------------------------ 2. packages
APT_UPDATED=0
apt_update_once() {
  [[ $APT_UPDATED -eq 1 ]] || { DEBIAN_FRONTEND=noninteractive apt-get update -qq; APT_UPDATED=1; }
}

install_base_packages() {
  local p
  local -a missing=()
  for p in git curl ca-certificates openssl jq util-linux; do
    dpkg -s "$p" >/dev/null 2>&1 || missing+=("$p")
  done
  if [[ ${#missing[@]} -eq 0 ]]; then
    info "base packages already installed"
    return 0
  fi
  info "installing base packages: ${missing[*]}"
  apt_update_once
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --no-install-recommends "${missing[@]}"
}

install_docker() {
  local arch
  if command -v docker >/dev/null 2>&1 && docker compose version >/dev/null 2>&1; then
    info "Docker + compose plugin already installed ($(docker --version | cut -d, -f1))"
  else
    if command -v docker >/dev/null 2>&1; then
      warn "a docker command exists without the compose plugin (distro package docker.io?): installing Docker's packages, apt may ask to replace it"
    fi
    info "installing Docker Engine from Docker's apt repository"
    install -m 0755 -d /etc/apt/keyrings
    curl -fsSL "https://download.docker.com/linux/$OS_ID/gpg" -o /etc/apt/keyrings/docker.asc
    chmod a+r /etc/apt/keyrings/docker.asc
    arch="$(dpkg --print-architecture)"
    cat >/etc/apt/sources.list.d/docker.sources <<EOF
Types: deb
URIs: https://download.docker.com/linux/$OS_ID
Suites: $OS_CODENAME
Components: stable
Architectures: $arch
Signed-By: /etc/apt/keyrings/docker.asc
EOF
    APT_UPDATED=0
    apt_update_once
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
  fi
  systemctl enable --now docker >/dev/null 2>&1 || true
  docker compose version >/dev/null 2>&1 || die "docker compose plugin is still missing after the install"
}

# Merge log limits into /etc/docker/daemon.json (other keys are kept). Restart Docker only when the file changed.
configure_docker_logging() {
  local file=/etc/docker/daemon.json old new tmp
  local wanted='{"log-driver":"json-file","log-opts":{"max-size":"10m","max-file":"5"}}'
  install -d -m 0755 /etc/docker
  if [[ -s $file ]]; then
    jq -e . "$file" >/dev/null 2>&1 || die "$file is not valid JSON: fix it by hand first (nothing changed)"
    old="$(jq -S . "$file")"
  else
    old="{}"
  fi
  new="$(jq -S --argjson w "$wanted" '. * $w' <<<"$old")"
  if [[ $old == "$new" ]]; then
    info "docker daemon log settings already in place"
    return 0
  fi
  tmp="$(mktemp /etc/docker/.daemon.json.XXXXXX)"
  printf '%s\n' "$new" >"$tmp"
  chmod 644 "$tmp"
  mv -f "$tmp" "$file"
  info "docker daemon log settings written to $file; restarting Docker (running containers restart too)"
  systemctl restart docker
}

# ------------------------------------------------------------------------------------------------ 3. layout
make_dir() { # path owner mode
  install -d -o "${2%%:*}" -g "${2##*:}" -m "$3" "$1"
}

create_layout() {
  make_dir "$MASAR_HOME" root:root 755
  # The checkout belongs to whoever cloned it (on the netcup VPS: `deploy`, which holds the GitHub deploy key).
  # Only create the folder when it is missing; never take an existing checkout back to root (found in t5).
  [[ -d $MASAR_HOME/repo ]] || make_dir "$MASAR_HOME/repo" root:root 755
  # 999 = postgres container user; the backup job (m3) writes here. Group root (0), not 999: on Debian gid 999 is
  # systemd-journal (T5-2); mode 700 means the group has no access anyway.
  make_dir "$MASAR_HOME/backups" 999:0 700
  make_dir "$MASAR_HOME/secrets" root:1654 750        # 1654 = app user of the .NET images (FCM key file lives here)
  make_dir "$MASAR_HOME/releases" root:root 755
  make_dir "$MASAR_HOME/hooks" root:root 750          # pre-migrate hook (m3) goes here
  if [[ -d $MASAR_HOME/secrets ]]; then
    find "$MASAR_HOME/secrets" -maxdepth 1 -type f -exec chown root:1654 {} + -exec chmod 640 {} +
  fi
  info "layout ok under $MASAR_HOME (repo, backups, secrets, releases, hooks)"
}

# ------------------------------------------------------------------------------------------------ 4. repository
clone_or_update_repo() {
  local dir="$MASAR_HOME/repo" shown
  [[ -n $REPO_URL ]] || { info "no --repo: using the checkout this script sits in: $REPO_DIR"; return 0; }
  shown="$(printf '%s' "$REPO_URL" | sed -E 's#(://)[^/@]*@#\1***@#')"   # never log credentials inside a URL
  if [[ -d $dir/.git ]]; then
    if ! git -C "$dir" diff --quiet || ! git -C "$dir" diff --cached --quiet; then
      die "$dir has local changes: not touching it"
    fi
    info "updating $dir from $shown"
    git -C "$dir" remote set-url origin "$REPO_URL"
    git -C "$dir" fetch --tags --prune origin
  else
    [[ -z "$(ls -A "$dir" 2>/dev/null)" ]] || die "$dir is not empty and not a git checkout"
    info "cloning $shown into $dir (use an SSH deploy key or a read-only token: a token inside the URL is stored in .git/config)"
    git clone "$REPO_URL" "$dir"
  fi
  if [[ -n $REPO_REF ]]; then
    if git -C "$dir" show-ref --verify --quiet "refs/remotes/origin/$REPO_REF"; then
      git -C "$dir" checkout -q -B "$REPO_REF" "origin/$REPO_REF"
    else
      git -C "$dir" checkout -q "$REPO_REF"
    fi
    info "repo at $REPO_REF ($(git -C "$dir" rev-parse --short HEAD))"
  else
    git -C "$dir" merge -q --ff-only "@{u}" 2>/dev/null || true
    info "repo at $(git -C "$dir" rev-parse --short HEAD)"
  fi
}

# ------------------------------------------------------------------------------------------------ 5. .env
# Value passed through the environment of awk, never on a command line. Only touches a key whose value is EMPTY or absent.
set_env_if_empty() { # key  (the value is read from the variable NEWVAL)
  local key=$1 tmp cur
  load_env "$MASAR_ENV"
  cur="$(env_get "$key")"
  [[ -z $cur ]] || return 1
  tmp="$(mktemp "$MASAR_ENV.XXXXXX")"                 # mktemp creates it with mode 600
  if grep -Eq "^[[:space:]]*${key}=" "$MASAR_ENV"; then
    K="$key" V="$NEWVAL" awk '
      BEGIN { k = ENVIRON["K"]; v = ENVIRON["V"]; done = 0 }
      {
        if (!done && match($0, "^[ \t]*" k "=")) {
          rest = substr($0, RLENGTH + 1); cmt = ""
          if (match(rest, /[ \t]+#.*$/)) cmt = substr(rest, RSTART)
          print k "=" v cmt; done = 1
        } else print
      }' "$MASAR_ENV" >"$tmp"
  else
    cat "$MASAR_ENV" >"$tmp"
    printf '%s=%s\n' "$key" "$NEWVAL" >>"$tmp"
  fi
  chmod 600 "$tmp"
  chown root:root "$tmp"
  mv -f "$tmp" "$MASAR_ENV"
  return 0
}

gen_jwt_key() { openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0; }

setup_env_file() {
  local example key generated=() defaulted=() new_keys=() k
  local vps_dir="$VPS_DIR"
  [[ -z $REPO_URL ]] || vps_dir="$MASAR_HOME/repo/infra/vps"
  example="$vps_dir/.env.example"
  [[ -f $example ]] || die ".env.example not found at $example"

  if [[ -f $MASAR_ENV ]]; then
    info "$MASAR_ENV exists: only EMPTY secrets are filled, nothing is overwritten"
  else
    (umask 077 && cp "$example" "$MASAR_ENV")
    info "created $MASAR_ENV from .env.example"
  fi
  chown root:root "$MASAR_ENV"
  chmod 600 "$MASAR_ENV"

  # Secrets: random, only where empty. JWT key is an EC key (not hex), as .env.example says.
  for key in POSTGRES_PASSWORD DSR_MIGRATOR_PASSWORD DSR_APP_PASSWORD DSR_RETENTION_PASSWORD REDIS_PASSWORD; do
    NEWVAL="$(openssl rand -hex 24)"
    set_env_if_empty "$key" && generated+=("$key")
  done
  for key in UPLOADS_SIGNING_KEY AUTH_CODE_PEPPER; do
    NEWVAL="$(openssl rand -hex 32)"
    set_env_if_empty "$key" && generated+=("$key")
  done
  load_env "$MASAR_ENV"
  if [[ -z "$(env_get JWT_PRIVATE_KEY)" ]]; then
    NEWVAL="$(gen_jwt_key)"
    set_env_if_empty JWT_PRIVATE_KEY && generated+=(JWT_PRIVATE_KEY)
  fi
  NEWVAL=""

  # Prelaunch defaults for plain (non-secret) settings, only where empty. APP_MODE and DOMAIN stay empty on purpose.
  local -A defaults=(
    [POSTGRES_APP_DB]=dsr [PUBLIC_BIND_IP]=127.0.0.1 [HTTP_PORT]=8080 [HTTPS_PORT]=8443
    [PUBLIC_URL]=http://localhost:8080 [ALLOWED_HOSTS]='localhost;127.0.0.1' [NET_SUBNET]=172.29.42.0/24
    [SECRETS_DIR]="$MASAR_HOME/secrets" [BACKUP_DIR]="$MASAR_HOME/backups"
  )
  for key in "${!defaults[@]}"; do
    NEWVAL="${defaults[$key]}"
    set_env_if_empty "$key" && defaulted+=("$key")
  done
  NEWVAL=""

  # Settings that exist in .env.example but not in .env (the example changed since the file was made).
  load_env "$MASAR_ENV"
  local -A have=()
  for k in "${!ENV_VALUES[@]}"; do have[$k]=1; done
  load_env "$example"
  for k in "${!ENV_VALUES[@]}"; do [[ -n ${have[$k]:-} ]] || new_keys+=("$k"); done
  load_env "$MASAR_ENV"

  [[ ${#generated[@]} -eq 0 ]] || info "generated random values for: ${generated[*]}"
  [[ ${#defaulted[@]} -eq 0 ]] || info "set prelaunch defaults for: ${defaulted[*]}"
  [[ ${#new_keys[@]} -eq 0 ]] || warn "settings in .env.example that .env does not have yet (add them by hand if needed): ${new_keys[*]}"
  [[ ${#generated[@]} -eq 0 ]] || warn "copy $MASAR_ENV into the client's password manager NOW (JWT key and DB passwords cannot be recovered)"
  [[ -z "$(env_get APP_MODE)" ]] && info "APP_MODE is empty on purpose: set it to prelaunch or production in $MASAR_ENV before the first deploy"
  return 0
}

# ------------------------------------------------------------------------------------------------ main
main() {
  require_root
  check_os
  install_base_packages
  install_docker
  configure_docker_logging
  create_layout
  clone_or_update_repo
  setup_env_file

  # ---- hooks for the next milestones: comments only, nothing is implemented here ----
  # m2: create the deploy user (non-root, in the docker group, SSH key only) and move deploys to it.
  # m2: sshd hardening (no root login, no passwords, allowed users), fail2ban for sshd.
  # m2: firewall (default deny; allow SSH, and 80/tcp, 443/tcp, 443/udp only when DOMAIN is set).
  # m2: unattended-upgrades (security updates) and the swap file.
  # m3: nightly backup systemd timer + the /opt/masar/hooks/pre-migrate backup hook (encrypted copy off the server).

  info "bootstrap finished. Next:"
  info "  1. edit $MASAR_ENV: set APP_MODE (prelaunch|production); DOMAIN stays empty until the domain exists"
  info "  2. $SCRIPT_DIR/deploy.sh"
}

main
