#!/usr/bin/env bash
# Harden a Debian 13 / Ubuntu 24.04 host for the Masar stack (p10 R1 m2). Run as root after bootstrap.sh.
# Safe to re-run: every file is compared first; a second run reports "0 changes".
#
#   sudo ./harden.sh [--admin-user <name>]... [--open-web] [--ignore-ip <ip|cidr>]... [--swap-gb N] [--skip-ssh]
#
#   --admin-user  users allowed to log in over SSH (default: khalid deploy). Each must have a valid key in
#                 ~/.ssh/authorized_keys and be in the sudo group, otherwise the SSH step is refused (no lock-out).
#   --open-web    open 80/tcp, 443/tcp and 443/udp (m4 step B: only when DOMAIN is set and the site is either behind the
#                 preview gate ACCESS_GATE=basic, prelaunch or production, or launched; see runbook part 07)
#   --ignore-ip   address fail2ban never bans (the team's own egress IP); repeatable. Saved to
#                 /etc/masar/fail2ban-ignore.list; a run without --ignore-ip reuses that list (T3-1)
#   --swap-gb     swap file size (default 4)
#   --skip-ssh    leave sshd untouched
#
# Does: sshd drop-in (keys only, no root, no X11, MaxAuthTries 3, AllowUsers), nftables host firewall (inbound
#       default drop, 22 open), fail2ban (sshd, systemd backend), unattended-upgrades (security only, never reboots),
#       swap file + vm.swappiness=10, a few network sysctls, time zone UTC + NTP, journald size cap, logrotate for
#       /var/log/masar, masar-healthcheck timer (journal + alerts.log + email hook), backups folder group (T5-2).
# Does NOT: touch users or their keys, reboot, change Docker or the stack.
SCRIPT_NAME=harden
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=lib/common.sh
source "$SCRIPT_DIR/lib/common.sh"

usage() { sed -n '2,20p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; }

ADMIN_USERS=()
OPEN_WEB=0
IGNORE_IPS=()
SWAP_GB=4
SKIP_SSH=0
while [[ $# -gt 0 ]]; do
  case $1 in
    --admin-user) [[ $# -ge 2 ]] || die "--admin-user needs a value"; ADMIN_USERS+=("$2"); shift 2 ;;
    --open-web) OPEN_WEB=1; shift ;;
    --ignore-ip) [[ $# -ge 2 ]] || die "--ignore-ip needs a value"; IGNORE_IPS+=("$2"); shift 2 ;;
    --swap-gb) [[ ${2:-} =~ ^[1-9][0-9]?$ ]] || die "--swap-gb needs 1-99"; SWAP_GB=$2; shift 2 ;;
    --skip-ssh) SKIP_SSH=1; shift ;;
    -h | --help) usage; exit 0 ;;
    *) usage; die "unknown argument: $1" ;;
  esac
done
[[ ${#ADMIN_USERS[@]} -gt 0 ]] || ADMIN_USERS=(khalid deploy)

require_root
CHANGES=0

# put_file <path> <mode>  (content on stdin). Returns 0 when the file changed, 1 when it was already identical.
put_file() {
  local path=$1 mode=$2 tmp
  tmp="$(mktemp)"
  cat >"$tmp"
  if [[ -f $path ]] && cmp -s "$tmp" "$path" && [[ $(stat -c %a "$path") == "${mode#0}" ]]; then
    rm -f "$tmp"
    return 1
  fi
  install -D -m "$mode" -o root -g root "$tmp" "$path"
  rm -f "$tmp"
  CHANGES=$((CHANGES + 1))
  info "written: $path"
  return 0
}

apt_install() {
  local missing=() p
  for p in "$@"; do dpkg-query -W -f='${Status}' "$p" 2>/dev/null | grep -q 'install ok installed' || missing+=("$p"); done
  [[ ${#missing[@]} -eq 0 ]] && return 0
  info "installing: ${missing[*]}"
  DEBIAN_FRONTEND=noninteractive apt-get update -qq
  DEBIAN_FRONTEND=noninteractive apt-get install -y -qq --no-install-recommends "${missing[@]}" >/dev/null
  CHANGES=$((CHANGES + 1))
}

# ------------------------------------------------------------------------------------------------ 1. packages
apt_install nftables fail2ban python3-systemd unattended-upgrades logrotate curl systemd-timesyncd

# ------------------------------------------------------------------------------------------------ 2. ssh
ssh_preflight() { # refuse anything that could lock a user out
  local u home keys ok=1
  for u in "${ADMIN_USERS[@]}"; do
    if ! id "$u" >/dev/null 2>&1; then err "ssh: user $u does not exist"; ok=0; continue; fi
    home="$(getent passwd "$u" | cut -d: -f6)"
    keys=0
    [[ -s $home/.ssh/authorized_keys ]] && keys="$(ssh-keygen -lf "$home/.ssh/authorized_keys" 2>/dev/null | wc -l)"
    if ((keys < 1)); then err "ssh: $u has no valid key in $home/.ssh/authorized_keys"; ok=0; fi
    if ! id -nG "$u" | tr ' ' '\n' | grep -qx sudo; then err "ssh: $u is not in the sudo group"; ok=0; fi
    ((ok)) && info "ssh: $u has $keys key(s) and sudo"
  done
  ((ok)) || die "ssh step refused: fix the users above first (nothing was changed in sshd)"
}

harden_ssh() {
  ((SKIP_SSH)) && { info "ssh: skipped (--skip-ssh)"; return 0; }
  ssh_preflight
  grep -qE '^\s*Include\s+/etc/ssh/sshd_config.d/\*\.conf' /etc/ssh/sshd_config ||
    die "ssh: /etc/ssh/sshd_config does not include sshd_config.d/*.conf; the drop-in would be ignored"
  local f=/etc/ssh/sshd_config.d/00-masar-hardening.conf backup=""
  [[ -f $f ]] && { backup="$(mktemp)"; cp -p "$f" "$backup"; }
  # sshd uses the FIRST value it reads; the Include sits at the top of sshd_config and 00- sorts first.
  if put_file "$f" 644 <<EOF; then
# Managed by infra/vps/harden.sh (p10 R1 m2). Do not edit here: change the script and re-run it.
PermitRootLogin no
PasswordAuthentication no
KbdInteractiveAuthentication no
PubkeyAuthentication yes
PermitEmptyPasswords no
AuthenticationMethods publickey
X11Forwarding no
AllowAgentForwarding no
MaxAuthTries 3
LoginGraceTime 30
ClientAliveInterval 300
ClientAliveCountMax 2
AllowUsers ${ADMIN_USERS[*]}
EOF
    if ! sshd -t; then
      if [[ -n $backup ]]; then cp -p "$backup" "$f"; else rm -f "$f"; fi
      die "ssh: sshd -t failed, drop-in reverted, sshd not reloaded"
    fi
    systemctl reload ssh
    info "ssh: reloaded. Existing sessions stay open; TEST A NEW LOGIN before closing this one."
  fi
  [[ -n $backup ]] && rm -f "$backup"
  local eff
  eff="$(sshd -T | grep -E '^(permitrootlogin|passwordauthentication|kbdinteractiveauthentication|x11forwarding|maxauthtries|allowusers) ' | paste -sd';' -)"
  info "ssh effective: $eff"
}
harden_ssh

# ------------------------------------------------------------------------------------------------ 3. firewall
# Own table only: never `flush ruleset`, which would delete Docker's rules. Docker-published ports are DNAT'ed in
# prerouting and pass the FORWARD chain, not this input chain, so they are kept private by binding them to 127.0.0.1
# in compose.yml (PUBLIC_BIND_IP) – verified with an external scan.
harden_firewall() {
  local web=""
  ((OPEN_WEB)) && web='    tcp dport { 80, 443 } accept
    udp dport 443 accept'
  if put_file /etc/nftables.conf 755 <<EOF; then
#!/usr/sbin/nft -f
# Managed by infra/vps/harden.sh (p10 R1 m2). Host firewall for inbound traffic only; Docker keeps its own tables.
table inet masar_host
delete table inet masar_host

table inet masar_host {
  chain input {
    type filter hook input priority filter; policy drop;
    ct state established,related accept
    ct state invalid drop
    iif lo accept
    iifname "docker0" accept comment "containers to host"
    iifname "br-*" accept comment "containers to host"
    meta l4proto icmp accept
    meta l4proto ipv6-icmp accept
    udp dport 68 accept comment "dhcpv4 client"
    udp sport 547 udp dport 546 accept comment "dhcpv6 client"
    tcp dport 22 ct state new limit rate 30/minute burst 20 packets accept
${web}
  }
}
EOF
    nft -c -f /etc/nftables.conf || die "firewall: nft -c failed"
    nft -f /etc/nftables.conf
    info "firewall: rules loaded (22 open$( ((OPEN_WEB)) && echo ', 80/443 open'))"
  fi
  systemctl is-enabled --quiet nftables || { systemctl enable --quiet nftables; CHANGES=$((CHANGES + 1)); }
  # The unit only runs `nft -f /etc/nftables.conf` (our file, no flush), so starting it is safe with Docker running.
  systemctl is-active --quiet nftables || systemctl start nftables
  nft list table inet masar_host >/dev/null 2>&1 || nft -f /etc/nftables.conf
  if command -v ufw >/dev/null 2>&1 && ufw status 2>/dev/null | grep -q 'Status: active'; then
    warn "firewall: ufw is active as well; use only one (this script manages nftables)"
  fi
}
harden_firewall

# ------------------------------------------------------------------------------------------------ 4. fail2ban
IGNORE_FILE=/etc/masar/fail2ban-ignore.list   # T3-1: the team IPs survive a plain re-run without --ignore-ip
harden_fail2ban() {
  local ip ignore
  if [[ ${#IGNORE_IPS[@]} -gt 0 ]]; then
    for ip in "${IGNORE_IPS[@]}"; do
      [[ $ip =~ ^[0-9A-Fa-f.:/]+$ ]] || die "--ignore-ip: not an IP or CIDR: $ip"
    done
    printf '%s\n' "${IGNORE_IPS[@]}" | put_file "$IGNORE_FILE" 644 || true
  elif [[ -s $IGNORE_FILE ]]; then
    mapfile -t IGNORE_IPS < <(grep -Ev '^[[:space:]]*(#|$)' "$IGNORE_FILE" | tr -d '[:space:]')
    info "fail2ban: ignore list from $IGNORE_FILE (${#IGNORE_IPS[@]} entries)"
  else
    warn "fail2ban: no --ignore-ip and no $IGNORE_FILE: the team IP is not protected from bans"
  fi
  ignore="127.0.0.1/8 ::1 ${IGNORE_IPS[*]}"
  if put_file /etc/fail2ban/jail.d/00-masar.local 644 <<EOF; then
# Managed by infra/vps/harden.sh (p10 R1 m2).
[DEFAULT]
backend = systemd
banaction = nftables-multiport
banaction_allports = nftables-allports
ignoreip = ${ignore% }
bantime = 1h
bantime.increment = true
bantime.maxtime = 1w
findtime = 10m
maxretry = 5

[sshd]
enabled = true
mode = aggressive
EOF
    fail2ban-client -t >/dev/null || die "fail2ban: configuration test failed"
    systemctl restart fail2ban
  fi
  systemctl is-enabled --quiet fail2ban || { systemctl enable --quiet fail2ban; CHANGES=$((CHANGES + 1)); }
  systemctl is-active --quiet fail2ban || systemctl start fail2ban
}
harden_fail2ban

# ------------------------------------------------------------------------------------------------ 5. updates
harden_updates() {
  put_file /etc/apt/apt.conf.d/20auto-upgrades 644 <<'EOF' || true
// Managed by infra/vps/harden.sh (p10 R1 m2).
APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
APT::Periodic::AutocleanInterval "7";
EOF
  # Security updates only (the Debian default also takes point-release updates). Docker's repo is not included:
  # Docker is upgraded by hand in a maintenance window. Never reboots; masar-healthcheck reports a pending reboot.
  put_file /etc/apt/apt.conf.d/52masar-unattended 644 <<'EOF' || true
// Managed by infra/vps/harden.sh (p10 R1 m2).
#clear Unattended-Upgrade::Origins-Pattern;
Unattended-Upgrade::Origins-Pattern {
  "origin=Debian,codename=${distro_codename}-security,label=Debian-Security";
  "origin=Ubuntu,archive=${distro_codename}-security,label=Ubuntu";
};
Unattended-Upgrade::Automatic-Reboot "false";
Unattended-Upgrade::Remove-Unused-Kernel-Packages "true";
Unattended-Upgrade::Remove-Unused-Dependencies "false";
Unattended-Upgrade::SyslogEnable "true";
EOF
  systemctl is-enabled --quiet unattended-upgrades 2>/dev/null || { systemctl enable --quiet unattended-upgrades; CHANGES=$((CHANGES + 1)); }
}
harden_updates

# ------------------------------------------------------------------------------------------------ 6. swap + sysctl
harden_swap() {
  local sw=/swapfile want=$((SWAP_GB * 1024 * 1024 * 1024))
  if ! swapon --show=NAME --noheadings | grep -qx "$sw"; then
    if [[ ! -f $sw || $(stat -c %s "$sw") -ne $want ]]; then
      rm -f "$sw"
      fallocate -l "${SWAP_GB}G" "$sw" || dd if=/dev/zero of="$sw" bs=1M count=$((SWAP_GB * 1024)) status=none
      chmod 600 "$sw"
      mkswap -q "$sw" >/dev/null
    fi
    swapon "$sw"
    CHANGES=$((CHANGES + 1))
    info "swap: $sw (${SWAP_GB} GB) on"
  fi
  grep -qE "^$sw\s" /etc/fstab || { printf '%s none swap sw 0 0\n' "$sw" >>/etc/fstab; CHANGES=$((CHANGES + 1)); }
  # ip_forward is left alone (Docker needs it).
  if put_file /etc/sysctl.d/90-masar.conf 644 <<'EOF'; then
# Managed by infra/vps/harden.sh (p10 R1 m2).
vm.swappiness = 10
net.ipv4.tcp_syncookies = 1
net.ipv4.conf.all.accept_redirects = 0
net.ipv4.conf.default.accept_redirects = 0
net.ipv6.conf.all.accept_redirects = 0
net.ipv6.conf.default.accept_redirects = 0
net.ipv4.conf.all.send_redirects = 0
net.ipv4.conf.default.send_redirects = 0
net.ipv4.conf.all.accept_source_route = 0
net.ipv6.conf.all.accept_source_route = 0
net.ipv4.conf.all.log_martians = 1
net.ipv4.icmp_echo_ignore_broadcasts = 1
kernel.kptr_restrict = 2
kernel.dmesg_restrict = 1
EOF
    sysctl -q -p /etc/sysctl.d/90-masar.conf
  fi
}
harden_swap

# ------------------------------------------------------------------------------------------------ 7. time
harden_time() {
  # UTC: the containers, the deploy logs and the database already use UTC; the app shows Riyadh time itself.
  if [[ $(timedatectl show -p Timezone --value) != UTC ]]; then
    timedatectl set-timezone UTC
    CHANGES=$((CHANGES + 1))
    info "time: zone set to UTC"
  fi
  if ! systemctl is-active --quiet chrony 2>/dev/null; then
    systemctl is-enabled --quiet systemd-timesyncd || { systemctl enable --quiet systemd-timesyncd; CHANGES=$((CHANGES + 1)); }
    systemctl is-active --quiet systemd-timesyncd || systemctl start systemd-timesyncd
  fi
  [[ $(timedatectl show -p NTP --value) == yes ]] || { timedatectl set-ntp true; CHANGES=$((CHANGES + 1)); }
  info "time: $(timedatectl show -p Timezone --value), NTP synchronized=$(timedatectl show -p NTPSynchronized --value)"
}
harden_time

# ------------------------------------------------------------------------------------------------ 8. logs
harden_logs() {
  install -d -m 750 -o root -g adm /var/log/masar
  if put_file /etc/systemd/journald.conf.d/00-masar.conf 644 <<'EOF'; then
# Managed by infra/vps/harden.sh (p10 R1 m2). Persistent journal, capped.
[Journal]
Storage=persistent
SystemMaxUse=1G
SystemKeepFree=5G
MaxRetentionSec=3month
EOF
    systemctl restart systemd-journald
  fi
  # deploy-N.log / rollback-N.log are one file per run: removed after 180 days by systemd-tmpfiles.
  put_file /etc/tmpfiles.d/masar.conf 644 <<'EOF' || true
# Managed by infra/vps/harden.sh (p10 R1 m2).
d /var/log/masar 0750 root adm 180d
EOF
  # alerts.log grows: rotated weekly, 12 weeks kept.
  put_file /etc/logrotate.d/masar 644 <<'EOF' || true
# Managed by infra/vps/harden.sh (p10 R1 m2).
/var/log/masar/alerts.log {
  weekly
  rotate 12
  compress
  delaycompress
  missingok
  notifempty
  create 0640 root adm
}
EOF
  logrotate -d /etc/logrotate.d/masar >/dev/null 2>&1 || die "logs: logrotate -d failed for /etc/logrotate.d/masar"
}
harden_logs

# ------------------------------------------------------------------------------------------------ 9. health + alerts
harden_alerts() {
  local reload=0
  put_file /usr/local/sbin/masar-healthcheck 755 <"$SCRIPT_DIR/host/masar-healthcheck.sh" && reload=1
  if [[ ! -f /etc/masar/healthcheck.conf ]]; then
    # Created once, then the server's own: thresholds and ALERT_HOOK are edited there and never overwritten.
    put_file /etc/masar/healthcheck.conf 644 <<'EOF' || true
# Masar health check settings (created by harden.sh once; edit here, harden.sh never overwrites this file).
DISK_WARN=80
DISK_CRIT=90
MIN_FREE_GB=10
MIN_FREE_GB_CRIT=5
UPLOADS_WARN_GB=40
MEM_WARN_PCT=10
SWAP_WARN_PCT=50
EXPECTED_CONTAINERS=7
# HEALTH_URL / APP_URL: leave unset. The script uses http://127.0.0.1:8080/... without a DOMAIN and
# https://<DOMAIN>/... (curl --resolve to 127.0.0.1) with one. Setting them here overrides that.
REMIND_HOURS=6
# Email later: point this at an executable script that sends stdin as the body and $1 as the subject,
# e.g. /etc/masar/alert-email.sh (see docs/operations/vps-runbook/05-host-hardening.md section 6).
ALERT_HOOK=""
EOF
  fi
  # p10 m4 t7: files created before B0-3 pinned the tunnel URLs, which hid the https://DOMAIN check. Comment out
  # exactly those default lines (custom URLs are kept).
  local pinned='^(HEALTH_URL=http://127\.0\.0\.1:8080/healthz|APP_URL=http://127\.0\.0\.1:8080/health/ready)$'
  if [[ -f /etc/masar/healthcheck.conf ]] && grep -qE "$pinned" /etc/masar/healthcheck.conf; then
    sed -i -E "s#$pinned#\# \1   (old default, unset since p10 m4 t7)#" /etc/masar/healthcheck.conf
    info "healthcheck.conf: old fixed health URLs commented out (the script picks the URL from DOMAIN)"
    CHANGES=$((CHANGES + 1))
  fi
  put_file /etc/systemd/system/masar-healthcheck.service 644 <<'EOF' && reload=1
# Managed by infra/vps/harden.sh (p10 R1 m2).
[Unit]
Description=Masar host health check and alerts
After=docker.service

[Service]
Type=oneshot
ExecStart=/usr/local/sbin/masar-healthcheck
Nice=10
EOF
  put_file /etc/systemd/system/masar-healthcheck.timer 644 <<'EOF' && reload=1
# Managed by infra/vps/harden.sh (p10 R1 m2).
[Unit]
Description=Run the Masar health check every 5 minutes

[Timer]
OnBootSec=3min
OnUnitActiveSec=5min
AccuracySec=30s

[Install]
WantedBy=timers.target
EOF
  ((reload)) && systemctl daemon-reload
  systemctl is-enabled --quiet masar-healthcheck.timer || { systemctl enable --quiet --now masar-healthcheck.timer; CHANGES=$((CHANGES + 1)); }
  systemctl is-active --quiet masar-healthcheck.timer || systemctl start masar-healthcheck.timer
}
harden_alerts

# ------------------------------------------------------------------------------------------------ 10. T5-2
if [[ -d $MASAR_HOME/backups && $(stat -c %g "$MASAR_HOME/backups") != 0 ]]; then
  chown 999:0 "$MASAR_HOME/backups"
  CHANGES=$((CHANGES + 1))
  info "backups: group set to root (was gid 999 = systemd-journal on Debian)"
fi

info "DONE: $CHANGES change(s)."
[[ -f /run/reboot-required ]] && warn "a reboot is pending for updates (never automatic): plan sudo reboot"
exit 0
