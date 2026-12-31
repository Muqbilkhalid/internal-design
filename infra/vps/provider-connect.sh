#!/usr/bin/env bash
# Store the step-C provider settings in /opt/masar/.env (p10 m4 t8). Run by the CLIENT as khalid:
#
#   sudo bash /opt/masar/repo/infra/vps/provider-connect.sh smtp            # email (SMTP): host, port, user, PASSWORD (hidden), from address
#   sudo bash /opt/masar/repo/infra/vps/provider-connect.sh msegat          # SMS: Msegat user + API KEY (hidden) + sender name; checks the balance
#   sudo bash /opt/masar/repo/infra/vps/provider-connect.sh fcm <file.json> # push: installs the Firebase service-account key, then shreds <file>
#   sudo bash /opt/masar/repo/infra/vps/provider-connect.sh status          # which keys are set (names only, never values)
#
# Secrets are typed with hidden input (never on a command line, never printed or logged). Only the listed keys are
# replaced in .env (atomic, mode 600 kept). Nothing is restarted and APP_MODE is not changed: the TL does that in step C
# (runbook part 07-08, `08-step-c-production-mode.md`).
SCRIPT_NAME="provider-connect"
# shellcheck source=lib/common.sh
. "$(dirname "${BASH_SOURCE[0]}")/lib/common.sh"
umask 077

cmd="${1:-}"
[[ -n $cmd ]] || { sed -n '2,12p' "$0"; exit 1; }
[[ $cmd == -h || $cmd == --help ]] && { sed -n '2,12p' "$0"; exit 0; }
require_root
[[ -f $MASAR_ENV ]] || die "env file missing: $MASAR_ENV (run bootstrap.sh)"
load_env
# filled by ask() through printf -v
host="" port="" sec="" user="" pass="" from="" key="" sender="" len=""

# set_keys KEY=VALUE... : replace or append, atomically; values come in through the environment (never argv of awk)
set_keys() {
  local tmp pair names="" i=0
  tmp="$(mktemp "$(dirname "$MASAR_ENV")/.env.provider.XXXXXX")"
  trap 'rm -f "$tmp"' RETURN
  local -a envs=()
  for pair in "$@"; do
    i=$((i + 1))
    names+="${pair%%=*} "
    envs+=("PC_K$i=${pair%%=*}" "PC_V$i=${pair#*=}")
  done
  # shellcheck disable=SC2016  # awk program: $0 is awk's, not the shell's
  env "${envs[@]}" PC_N="$i" awk '
    BEGIN { n = ENVIRON["PC_N"]; for (i = 1; i <= n; i++) { k = ENVIRON["PC_K" i]; v[k] = ENVIRON["PC_V" i]; order[i] = k } }
    {
      line = $0; sub(/\r$/, "", line)
      k = line; sub(/^[[:space:]]*(export[[:space:]]+)?/, "", k)
      if (match(k, /^[A-Z0-9_]+=/)) { sub(/=.*/, "", k); if (k in v) { if (!(k in done)) { print k "=" v[k]; done[k] = 1 } ; next } }
      print $0
    }
    END { for (i = 1; i <= n; i++) if (!(order[i] in done)) print order[i] "=" v[order[i]] }' "$MASAR_ENV" >"$tmp"
  chown --reference="$MASAR_ENV" "$tmp"
  chmod 600 "$tmp"
  mv -f "$tmp" "$MASAR_ENV"
  load_env
  info "saved: $names(values not shown)"
}

ask() { # prompt var [hidden]
  local _v
  if [[ ${3:-} == hidden ]]; then IFS= read -r -s -p "$1 (not shown): " _v; echo >&2; else IFS= read -r -p "$1: " _v; fi
  _v="${_v#"${_v%%[![:space:]]*}"}"; _v="${_v%"${_v##*[![:space:]]}"}"
  printf -v "$2" '%s' "$_v"
}
no_ws() { [[ $1 != *[[:space:]\"\'\\\#]* ]] || die "$2 must not contain spaces, quotes, backslashes or #; nothing was changed"; }

case $cmd in
  smtp)
    [[ -t 0 ]] || die "run this in a terminal"
    ask "SMTP host (e.g. smtp.gmail.com)" host
    ask "SMTP port [587]" port; port="${port:-587}"
    ask "Security StartTls or SslOnConnect [StartTls]" sec; sec="${sec:-StartTls}"
    ask "SMTP user name (e.g. the Gmail address)" user
    ask "SMTP password / app password" pass hidden
    ask "From address (what users see, e.g. the same Gmail address)" from
    [[ $host =~ ^[A-Za-z0-9.-]+$ ]] || die "host looks wrong; nothing was changed"
    [[ $port =~ ^[0-9]{2,5}$ ]] || die "port must be a number; nothing was changed"
    [[ $sec == StartTls || $sec == SslOnConnect ]] || die "security must be StartTls or SslOnConnect; nothing was changed"
    [[ $from =~ ^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$ ]] || die "from address looks wrong; nothing was changed"
    pass="${pass// /}"   # Gmail shows app passwords in groups of 4 with spaces
    [[ -n $user && -n $pass ]] || die "user name and password are both required; nothing was changed"
    no_ws "$pass" "the password"; no_ws "$user" "the user name"
    # check the login without sending mail (AUTH over STARTTLS/TLS with curl; nothing is printed)
    if [[ $sec == StartTls ]]; then url="smtp://$host:$port"; tls=(--ssl-reqd); else url="smtps://$host:$port"; tls=(); fi
    if ! printf 'user = "%s:%s"\n' "$user" "$pass" | curl -s --max-time 20 "${tls[@]}" -K - "$url" -X NOOP -o /dev/null; then
      unset pass; die "the SMTP server refused the login (or is unreachable); nothing was changed"
    fi
    set_keys SENDERS_EMAIL_PROVIDER=Smtp "SMTP_HOST=$host" "SMTP_PORT=$port" "SMTP_SECURITY=$sec" \
      "SMTP_USERNAME=$user" "SMTP_PASSWORD=$pass" "SMTP_FROM_ADDRESS=$from"
    unset pass
    ;;
  msegat)
    [[ -t 0 ]] || die "run this in a terminal"
    ask "Msegat user name" user hidden
    ask "Msegat API key" key hidden
    ask "Registered sender name (exactly as approved in Msegat)" sender
    ask "Code length 6-8 [6]" len; len="${len:-6}"
    [[ -n $user && -n $key ]] || die "user name and API key are both required; nothing was changed"
    no_ws "$user" "the user name"; no_ws "$key" "the API key"
    [[ $sender =~ ^[A-Za-z0-9._-]{2,11}$ ]] || die "sender name: 2-11 letters/digits/. _ - (as registered); nothing was changed"
    [[ ${sender,,} != auth-mseg ]] || die "auth-mseg is the free TEST sender, refused in production; nothing was changed"
    [[ $len =~ ^[6-8]$ ]] || die "code length must be 6, 7 or 8; nothing was changed"
    # balance check (sends no SMS, costs nothing). JSON built by jq-free printf; values contain no quotes (checked above).
    answer="$(printf '{"userName":"%s","apiKey":"%s","msgEncoding":"UTF8"}' "$user" "$key" \
      | curl -s --max-time 20 -H 'Content-Type: application/json; charset=utf-8' --data-binary @- https://www.msegat.com/gw/Credits.php | tr -d '\r\n ')" || answer=""
    if [[ ! $answer =~ ^[0-9]+(\.[0-9]+)?$ ]]; then
      case $answer in
        M0002) hint="wrong user name or API key" ;;
        M0037) hint="Msegat only accepts registered IPs: add 152.53.179.190 in Msegat (or turn the IP limit off)" ;;
        "") hint="Msegat not reachable" ;;
        *) hint="code ${answer:0:8}, see the Msegat panel" ;;
      esac
      unset key; die "Msegat refused the credentials ($hint); nothing was changed"
    fi
    set_keys SENDERS_SMS_PROVIDER=Msegat "MSEGAT_USERNAME=$user" "MSEGAT_API_KEY=$key" "MSEGAT_SENDER=$sender" "SMS_OTP_CODE_LENGTH=$len"
    unset key user
    info "Msegat balance: $answer points"
    ;;
  fcm)
    src="${2:-}"
    [[ -n $src && -f $src ]] || die "usage: provider-connect.sh fcm <path to the downloaded service-account .json>"
    need_cmd python3
    # must be a service-account key; print only the project id (not secret)
    project="$(python3 -I -c 'import json,sys
d=json.load(open(sys.argv[1]))
assert d.get("type")=="service_account" and d.get("private_key") and d.get("client_email") and d.get("project_id")
print(d["project_id"])' "$src" 2>/dev/null)" || die "not a Firebase service-account key (.json with type service_account); nothing was changed"
    dir="$(env_get SECRETS_DIR "$MASAR_HOME/secrets")"
    install -d -o root -g 1654 -m 750 "$dir"
    install -o root -g 1654 -m 640 "$src" "$dir/fcm.json"
    shred -u "$src" 2>/dev/null || rm -f "$src"
    set_keys SENDERS_PUSH_PROVIDER=Fcm FCM_CREDENTIALS_PATH=/run/masar-secrets/fcm.json
    info "Firebase key installed for project '$project' ($dir/fcm.json, root:1654 640); the uploaded copy was shredded"
    ;;
  status)
    for k in APP_MODE SENDERS_EMAIL_PROVIDER SMTP_HOST SMTP_USERNAME SMTP_PASSWORD SMTP_FROM_ADDRESS SENDERS_SMS_PROVIDER \
      MSEGAT_USERNAME MSEGAT_API_KEY MSEGAT_SENDER SMS_OTP_CODE_LENGTH SENDERS_PUSH_PROVIDER FCM_CREDENTIALS_PATH GOOGLE_CLIENT_ID_WEB; do
      if [[ -n "$(env_get "$k")" ]]; then printf '%-24s set\n' "$k"; else printf '%-24s -\n' "$k"; fi
    done
    exit 0
    ;;
  *) die "unknown command: $cmd (smtp | msegat | fcm <file> | status)" ;;
esac
echo "OK (nothing restarted; tell the team \"$cmd set\")"
