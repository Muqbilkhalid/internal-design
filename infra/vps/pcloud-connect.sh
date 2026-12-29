#!/usr/bin/env bash
# Connect the Masar backups to the client's dedicated pCloud account (p10 R1 m3). Run by the CLIENT as khalid:
#
#   sudo bash /opt/masar/repo/infra/vps/pcloud-connect.sh [--eu] [--remove]
#
# It asks for the token that `rclone authorize "pcloud"` printed on the client's own computer. The input is hidden,
# never echoed, never logged, and only written to /etc/masar/rclone.conf (root, mode 600). The team never sees it.
#   --eu      the pCloud account is in the EU region (default: US, api.pcloud.com)
#   --remove  disconnect: delete /etc/masar/rclone.conf (backups stay local only)
# Then it tests the connection, creates the folder masar-backups and prints the free space (no secrets).
set -euo pipefail
umask 077
CONF=/etc/masar/rclone.conf
HOST=api.pcloud.com
[[ $EUID -eq 0 ]] || { echo "Run with sudo." >&2; exit 1; }
case ${1:-} in
  --eu) HOST=eapi.pcloud.com ;;
  --remove) rm -f "$CONF"; echo "Disconnected: $CONF removed. Backups are kept on the server only."; exit 0 ;;
  "") ;;
  *) echo "unknown argument: $1" >&2; exit 2 ;;
esac
command -v rclone >/dev/null || { echo "rclone is missing: the team runs backup.sh --install first." >&2; exit 1; }
if [[ -s $CONF ]]; then
  read -r -p "pCloud is already connected. Replace the token? [y/N] " a
  [[ $a == [yY] ]] || exit 0
fi

echo "Paste the token line from 'rclone authorize \"pcloud\"' (it starts with { and ends with }),"
echo "then press Enter. Nothing is shown while you paste."
IFS= read -r -s TOKEN
echo
TOKEN=$(printf '%s' "$TOKEN" | tr -d '\r' | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')
if [[ $TOKEN != \{*\"access_token\"*\} ]]; then
  echo "That does not look like the token (expected {\"access_token\":...}). Nothing was saved." >&2
  exit 1
fi

install -d -m 755 /etc/masar
tmp=$(mktemp /etc/masar/.rclone.XXXXXX)
printf '[pcloud]\ntype = pcloud\nhostname = %s\ntoken = %s\n' "$HOST" "$TOKEN" >"$tmp"
unset TOKEN
chmod 600 "$tmp"
if ! rclone --config "$tmp" lsd pcloud: >/dev/null 2>&1; then
  rm -f "$tmp"
  echo "The token was rejected by pCloud (wrong region? try --eu). Nothing was saved." >&2
  exit 1
fi
mv -f "$tmp" "$CONF"
chown root:root "$CONF"; chmod 600 "$CONF"
rclone --config "$CONF" mkdir pcloud:masar-backups
echo "Connected. pCloud space:"
rclone --config "$CONF" about pcloud: 2>/dev/null | grep -Ei '^(total|used|free):' || true
echo "Folder: pcloud:masar-backups. Tell the team 'pCloud connected' (no token, no password)."
echo "Optional now: sudo masar-backup --reason first-offsite"
