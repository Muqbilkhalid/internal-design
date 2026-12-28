# R1 (p10) m2 – VPS hardening and base install: run log and checklist

Tech Lead, 2026-12-28 (times UTC). VPS 152.53.179.190 (netcup, Debian 13). Done over ssh as `deploy`.
Script: `infra/vps/harden.sh` with `infra/vps/host/masar-healthcheck.sh`. How to use it: runbook part 05. No secret
values are in this file.

## 0. SSH state

- **sshd WAS changed** (17:49:43Z): drop-in `/etc/ssh/sshd_config.d/00-masar-hardening.conf`, then `sshd -t` and a reload.
- **A new `deploy` login works** over a fresh connection with `sudo -n` (checked right after the change, see §3).
- **Lock-out safety:**
  - Before the change, the script checked that khalid has 2 valid ED25519 keys and sudo, and that deploy has 1 key and sudo.
  - A dead-man timer (`masar-m2-revert`, 15 min) would have removed the drop-in and the firewall table. I cancelled it
    only after the new login worked.
- **Root still available to the client:**
  - via `khalid` + sudo
  - via the netcup console (root password is set, status `P`)

## 1. Start (t1)

| Step | Result |
|---|---|
| `git checkout -- . && git pull --ff-only` as deploy | Pass. HEAD `e454c0c` "fixed deploy file", clean tree |
| Clean deploy (`sudo bash infra/vps/deploy.sh`) | Pass. `e454c0c` is live (previous `7f94b8e`), all 7 services healthy |
| khalid | uid 1000, groups `khalid sudo users`; `authorized_keys` has 2 keys: `SHA256:4o6JL554luucSR7f4o50MNTGLFhyO+ovUw7uGsdO2co`, `SHA256:fP6vL1JmNMLClPrQVlo5Fy92om1WQZHOFak6XUnjbQI` (ED25519). File `root:root 644` (accepted by sshd StrictModes; not touched) |
| sshd before | permitrootlogin yes, passwordauthentication yes, kbdinteractive no, x11forwarding yes, maxauthtries 6, `sshd_config.d/` empty, `Include sshd_config.d/*.conf` at line 12 (before the main settings, so a `00-` file wins) |
| Other facts | ufw installed but inactive. iptables 1.8.11 (nf_tables backend, Docker tables only). IPv6 global address on eth0. NTP synchronized, Europe/Berlin. `/health/ready` 200, `/healthz` 200 through Caddy (`/api/health/*` = 401 by design) |

## 2. harden.sh runs

| Run | Result |
|---|---|
| shellcheck 0.10.0 (`harden.sh`, `host/masar-healthcheck.sh`, `bootstrap.sh`) | First run: SC1102 + SC2155 in the healthcheck, fixed. Re-run: **0 findings** |
| Run 1 (`--ignore-ip <team egress IP>`) | exit 0, **20 changes**. Installed fail2ban + python3-systemd; wrote sshd drop-in, nftables, fail2ban jail, apt auto-upgrades, swap, sysctl, UTC, journald, tmpfiles, logrotate, healthcheck + timer; backups group fix |
| Run 2 | **0 changes** (idempotent) |
| Run 3 (adds `systemctl start nftables`) | 0 changes; nftables.service active |

Logs: `/var/log/masar/harden-1.log` … `harden-3.log`.

## 3. Checklist with evidence

| # | Item | Evidence | Status |
|---|---|---|---|
| H-1 | Keys only, no root, no X11, MaxAuthTries 3, AllowUsers | `sshd -T`: permitrootlogin no, passwordauthentication no, kbdinteractiveauthentication no, authenticationmethods publickey, x11forwarding no, allowagentforwarding no, maxauthtries 3, logingracetime 30, allowusers khalid deploy | Pass |
| H-2 | New deploy login after the change | fresh connection: `login-ok deploy`, `sudo-ok` | Pass |
| H-3 | Root refused from outside | `root@…: Permission denied (publickey)` | Pass |
| H-4 | Password not offered | `ssh -v` with password/keyboard-interactive: "Authentications that can continue: publickey" only | Pass |
| H-5 | Client keeps root | khalid in sudo with 2 keys (his own login is for the client to test, §5); netcup console as root | Pass (client test pending) |
| F-1 | Host firewall | nftables table `inet masar_host`, input policy **drop**; accepts established, lo, Docker bridges, ICMP/ICMPv6, DHCP client, **22/tcp** (limit 30/min new). 80/443 **not open** (prelaunch; `--open-web` in m4). Docker's own tables kept (no `flush ruleset`), DNAT rules still present | Pass |
| F-2 | External scan from the Windows server (IPv4) | 22 answers (sshd, publickey). 80, 443, 8080, 8443, 5432, 6379, 3310, 2375: **timed out** (dropped) | Pass |
| F-3 | IPv6 | Not reachable from here ("network unreachable"); the `inet` table covers IPv6 with the same rules | Pass by config (not scanned) |
| F-4 | Published container ports | only `127.0.0.1:8080` and `127.0.0.1:8443` (tcp + udp); postgres, redis, clamav not published | Pass |
| U-1 | fail2ban for sshd | jail sshd active, backend systemd, journal match `_SYSTEMD_UNIT=ssh.service + _COMM=sshd` (fail2ban-regex: 4118 matches on the journal), banaction nftables, bantime 1 h rising to 1 week, maxretry 5 / 10 min; banned 3 attacking IPs at once; ignoreip 127.0.0.0/8, ::1, the team's egress IP | Pass |
| U-2 | unattended-upgrades, security only | `unattended-upgrade --dry-run`: allowed origins = `Debian-Security` (trixie-security) only; Automatic-Reboot false; daily lists + upgrade; Docker repo excluded (manual) | Pass |
| U-3 | Reboot policy | never automatic; `masar-healthcheck` WARNs when `/run/reboot-required` exists (none pending now) | Pass |
| S-1 | Swap | `/swapfile` 4 GiB, in `/etc/fstab`, `vm.swappiness = 10` | Pass |
| S-2 | sysctl | tcp_syncookies 1, redirects 0, source route 0, log_martians 1, kptr_restrict 2, dmesg_restrict 1; `ip_forward = 1` kept (Docker) | Pass |
| T-1 | Time | time zone **UTC**, systemd-timesyncd active, synchronized (2.debian.pool.ntp.org, offset < 1 ms) | Pass |
| L-1 | Host logs | journald persistent, max 1 GB, keep 5 GB free, 3 months; `alerts.log` weekly × 12 compressed; `deploy-*/rollback-*/harden-*.log` removed after 180 days (tmpfiles); Docker json-file limits from m1 | Pass |
| A-1 | Disk/uptime alerts | `masar-healthcheck.timer` every 5 min: disk (80/90 %), memory, swap, 7 containers healthy, `/healthz` + `/health/ready` through Caddy, failed units, fail2ban, firewall table, pending reboot, server restart. Summary each run in the journal (`masar-health`); alerts on change and every 6 h in journal (`masar-alert`) + `/var/log/masar/alerts.log` | Pass |
| A-2 | Alert test | set DISK_WARN=1 → "OK -> WARN" written to the journal and alerts.log; restored → "WARN -> OK" | Pass |
| A-3 | Email hook | `ALERT_HOOK=` in `/etc/masar/healthcheck.conf` (empty, no email provider yet), runbook 05 §6 | Ready, not active |
| B-1 | T5-2 backups folder | `/opt/masar/backups` now `999:0` mode 700 (was gid 999 = systemd-journal); `bootstrap.sh` creates it as `999:0` | Fixed |
| K-1 | khalid untouched | keys file mtime 17:33Z (the client's own edit, before this run), owner/mode unchanged | Pass |
| R-1 | Stack | 7/7 healthy after hardening | Pass |
| R-2 | Reboot test | see §4 | see §4 |

## 4. Reboot test (17:52Z)

Reboot started after run 3 to prove that the firewall, swap, sysctl, fail2ban, timer and stack come back at boot.

| Check after boot (up since 17:52:46Z) | Result |
|---|---|
| ssh, nftables, fail2ban, docker, masar-healthcheck.timer, timesyncd, unattended-upgrades | all active, no failed units |
| Firewall | `inet masar_host` loaded at boot, next to Docker's and fail2ban's tables |
| sshd | still keys only, no root, MaxAuthTries 3, no X11 |
| Swap / swappiness / time | 4 GiB on, 10, UTC + synchronized |
| Stack | **7/7 healthy** ~1 min after boot (restart policies), ClamAV included |
| Healthcheck | OK; alert "server restarted (up since 17:52:46)" written (uptime alert works) |
| deploy login after the reboot | Pass (this check ran over it) |

**Pass.**

## 5. For the client

See runbook `docs/operations/vps-runbook/05-host-hardening.md` §7 and `00-client-access-steps.md` "After m2".

## 6. Findings

| # | Severity | Finding | Status |
|---|---|---|---|
| M2-1 | Info | `deploy` keeps `NOPASSWD: ALL`. Narrowing it is pointless: deploy runs Docker, which is root-equivalent. The control is the key: the client removes it after go-live or when the team leaves | Accepted |
| M2-2 | Low | IPv6 not scanned from outside (this server has no IPv6) | Open: m5 or the client from an IPv6 network |
| M2-3 | Info | The fail2ban ignore list has the team's egress IP (Windows server). If it changes, re-run `harden.sh --ignore-ip <new>` | Note |
| M2-4 | Low | External uptime monitoring (from outside the VPS) needs the domain → m5 | Open |
