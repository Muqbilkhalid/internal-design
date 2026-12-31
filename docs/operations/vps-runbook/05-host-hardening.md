# VPS runbook 5: host hardening (m2)

Contents: [../vps-runbook.md](../vps-runbook.md). Evidence: `docs/testing/runs/2026-12-28-r1-m2-hardening.md`.

## 1. What `harden.sh` does

Run it as root after `bootstrap.sh`, from the checkout. It is idempotent: a second run reports `0 change(s)`.

```bash
sudo bash /opt/masar/repo/infra/vps/harden.sh --ignore-ip <team egress IP>
#   --admin-user <name>  (repeatable; default: khalid deploy) users allowed over SSH
#   --open-web           open 80/tcp, 443/tcp, 443/udp (m4: only with DOMAIN set and APP_MODE=production)
#   --swap-gb N          default 4
#   --skip-ssh           leave sshd alone
```

| Area | Files on the server | Setting |
|---|---|---|
| SSH | `/etc/ssh/sshd_config.d/00-masar-hardening.conf` | keys only (`AuthenticationMethods publickey`), no root, no password/keyboard-interactive, no X11/agent forwarding, MaxAuthTries 3, LoginGraceTime 30, `AllowUsers khalid deploy`. Port forwarding stays on (SSH tunnel). Refused unless every allowed user has ≥1 valid key and is in `sudo`; `sshd -t` before reload; reverted if the test fails |
| Firewall | `/etc/nftables.conf` (table `inet masar_host`) | inbound policy drop; 22 open (rate-limited); ICMP, DHCP, Docker bridges, loopback allowed. Never `flush ruleset` (it would delete Docker's rules). ufw stays off |
| fail2ban | `/etc/fail2ban/jail.d/00-masar.local` | sshd jail, systemd journal, nftables ban, 5 failures / 10 min → 1 h, rising to 1 week |
| Updates | `/etc/apt/apt.conf.d/20auto-upgrades`, `52masar-unattended` | daily, **Debian security only**, never reboots. Docker packages are upgraded by hand |
| Swap, kernel | `/swapfile` + `/etc/fstab`, `/etc/sysctl.d/90-masar.conf` | 4 GiB, swappiness 10, syncookies, no redirects/source routing, kptr/dmesg restrict (ip_forward untouched) |
| Time | timedatectl | **UTC**, systemd-timesyncd |
| Logs | `/etc/systemd/journald.conf.d/00-masar.conf`, `/etc/logrotate.d/masar`, `/etc/tmpfiles.d/masar.conf` | journal persistent ≤ 1 GB, 3 months; `alerts.log` weekly × 12; per-run deploy/rollback/harden logs deleted after 180 days |
| Alerts | `/usr/local/sbin/masar-healthcheck`, `masar-healthcheck.{service,timer}`, `/etc/masar/healthcheck.conf` | every 5 min, see §5 |
| Backups folder | `/opt/masar/backups` | `999:0`, 700 (T5-2) |

**Why UTC:** containers, deploy logs and PostgreSQL already use UTC. The app shows Riyadh time itself. m3's backup
timer times are in UTC (03:00 Riyadh = 00:00 UTC).

## 2. Safe SSH changes (lock-out rules)

1. Keep one session open.
2. Before running anything that touches sshd or the firewall, start a dead-man revert:
   `sudo systemd-run --unit=masar-revert --on-active=15min /bin/sh -c 'rm -f /etc/ssh/sshd_config.d/00-masar-hardening.conf; systemctl reload ssh; nft delete table inet masar_host'`
3. Run the change, then test a **new** login in a second window.
4. Only then cancel the revert: `sudo systemctl stop masar-revert.timer`.
5. Last resort: the **netcup console** (SCP → server → console) logs in as root with the root password, without SSH.

## 3. Firewall operations

- Show: `sudo nft list table inet masar_host`. Reload: `sudo systemctl restart nftables` (safe with Docker).
- Open the web ports for go-live (m4): `sudo bash infra/vps/harden.sh --open-web --ignore-ip <ip>`.
- Docker-published ports do not pass this input chain. They stay private because compose binds them to
  `127.0.0.1` (`PUBLIC_BIND_IP`). Never publish a port on `0.0.0.0` without a firewall rule review.
- Re-check from outside after every change: only 22 (and after m4 80/443) may answer.

## 4. fail2ban

- Status: `sudo fail2ban-client status sshd`.
- Unban: `sudo fail2ban-client set sshd unbanip <ip>`.
- The team's egress IP is in `ignoreip`. `--ignore-ip` values are saved to `/etc/masar/fail2ban-ignore.list` (one per
  line); a later run without `--ignore-ip` reuses that list (T3-1), a run with `--ignore-ip` replaces it. To change the
  list, edit the file and re-run `harden.sh`. If the client gets banned, they wait 1 h, or use another network, or unban
  from the netcup console.

## 5. Health check and alerts

- Runs: `sudo masar-healthcheck` (manual).
- History: `journalctl -t masar-health`.
- Alerts: `journalctl -t masar-alert`, `/var/log/masar/alerts.log`.
- **What it checks:**
  - disk of `/` (WARN 80 %, CRIT 90 %)
  - memory < 10 % available
  - swap > 50 %
  - the 7 containers running and healthy
  - `/healthz` and `/health/ready` through Caddy
  - failed systemd units
  - fail2ban and the firewall table present
  - a pending reboot
  - a server restart
- **When it alerts:** on a change (OK → WARN/CRIT, back to OK), after a restart, and every 6 h while not OK.
- Thresholds are in `/etc/masar/healthcheck.conf`. `harden.sh` creates that file once and never overwrites it.

## 6. Email alerts later (hook)

When the client's test Gmail exists:

1. `sudo apt install msmtp-mta`, then create `/etc/msmtprc` (root 600) with the Gmail SMTP host, user and the app
   password. **The client types the password; never in chat.**
2. Create `/etc/masar/alert-email.sh` (root 700):
   ```bash
   #!/bin/sh
   # $1 = subject, stdin = details
   { printf 'To: <recipient>\nSubject: %s\n\n' "$1"; cat; } | /usr/sbin/sendmail -t
   ```
3. Set `ALERT_HOOK=/etc/masar/alert-email.sh` in `/etc/masar/healthcheck.conf`.
4. Test: set `DISK_WARN=1`, run `sudo masar-healthcheck`, then restore the value.

External uptime monitoring (from outside the VPS) needs the domain: m5.

## 7. After m2: what the client does

1. Test your own login in a new window: `ssh khalid@152.53.179.190`, then `sudo whoami` → `root`. Passwords no longer
   work over SSH; only your key does.
2. Make sure you can open the **netcup console** (SCP) and that the root password in your password manager works there.
   It is the emergency door if SSH ever fails.
3. Pending reboots: the health check reports "reboot required" after kernel updates. Reboot in a quiet hour with
   `sudo reboot`; the stack comes back by itself (tested, about 1 min).
