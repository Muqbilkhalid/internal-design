# VPS runbook 4: moving to a new server, and what comes next

Contents: [../vps-runbook.md](../vps-runbook.md).

## 1. Move to a new server

The stack is portable: a new server + the config + a backup + DNS. Plan a maintenance window; users cannot write while you copy the data.

**Before (old server still live)**
1. Lower the DNS TTL of `<DOMAIN>` to 300 s a day before.
2. Check the latest backup is recent and decryptable (m3 restore test), or take a fresh one after step 7.

**On the new server**
3. Install and bootstrap as in part 1, section 3, steps 1–3 (same repo ref as the old server: `cat /opt/masar/releases/current` there). Then harden the host: `sudo bash infra/vps/harden.sh --ignore-ip <team IP>` (part 5; create `khalid` and `deploy` with keys first, part 0, or the SSH step refuses).
4. **Copy `.env` and `secrets/` securely**: `scp` from the old server through your own computer (or directly with an SSH agent forward), into `/opt/masar/`. Then `chmod 600 /opt/masar/.env`, `chown root:1654` and `chmod 640` on the key file, `chmod 750` on the folder. Never e-mail them, never paste them in chat or a ticket, and delete temporary copies on your computer. The JWT key must be the same (otherwise everyone is signed out), and so must `UPLOADS_SIGNING_KEY`. DB passwords may stay the same too (the restore brings the roles' passwords only if the role dump is restored; the init script uses `.env` on the empty volume).
5. Keep `APP_MODE=prelaunch`, `DOMAIN` empty for the test: the new server is not public yet.

**Cut-over**
6. Announce the window. On the old server stop writes: `docker compose stop api worker web` (data stays).
7. Take the final backup on the old server (m3 command) and bring the encrypted file to the new server (rclone from pCloud, or `scp`).
8. Restore on the new server (order proven in the m3 move drill, 2026-12-29, `docs/testing/runs/2026-12-29-r1-m3-backups.md` §7). Also copy `/etc/masar/backup.key` (root 600) from the client's password manager and run `sudo bash infra/vps/backup.sh --install` (and `pcloud-connect.sh` if this server will upload).
   1. `docker compose up -d --wait postgres` only. On the empty volume the init script creates the 4 roles (passwords from `.env`), the database, the schemas and the database CONNECT grants. **Do not apply `globals.sql`**: the roles already exist ("role already exists") and a role it would create has no password. `globals.sql` is only the reference: compare it with `\du` and the role settings.
   2. Decrypt and check: `gpg --batch --pinentry-mode loopback --passphrase-file /etc/masar/backup.key -d <file>.tar.gpg | tar -C /var/tmp/r -xf -`, then `cd /var/tmp/r && grep '^sha256 ' manifest.txt | cut -d' ' -f2- | sha256sum -c -`.
   3. Database: `docker exec -i <postgres> pg_restore -U postgres -d dsr --clean --if-exists --exit-on-error < db.dump`. The dump carries the tables, the rows, the owners, the table grants, the schema ACLs and the default privileges, so `fix-grants-p8m2.sql` is **not** needed after a restore.
   4. Grants: `docker exec -i <postgres> sh -c 'psql -X -At -U postgres -d "$POSTGRES_APP_DB"' < infra/db/check-grants.sql` must print an empty line. If it prints anything, run `fix-grants-p8m2.sql` as postgres and check again.
   5. Uploads: `tar -C $(docker volume inspect -f '{{.Mountpoint}}' masar_uploads) --numeric-owner -xf uploads.tar`. The file count must equal `upload_files` in the manifest, and the owner stays 1654.
   5a. Data Protection keys (p10 m4, T5-6; backups since m4 hold `dp-keys.tar`), **before step 9 starts the API**: if the volume does not exist yet, `docker volume create --label com.docker.compose.project=masar --label com.docker.compose.volume=dp-keys masar_dp-keys`; then `tar -C $(docker volume inspect -f '{{.Mountpoint}}' masar_dp-keys) --numeric-owner -xf dp-keys.tar`. The count must equal `dp_key_files`, owner 1654. Without it the API makes a new key ring: nothing in the current release breaks (sign-in is JWT, see `docs/testing/runs/2026-12-31-r1-m4a.md` §A1), but anything later protected with Data Protection would become unreadable.
   6. Remove `/var/tmp/r`.
   7. Drill timings (tiny prelaunch data): fresh postgres + init 2.7 s, download + decrypt 3.4 s, restore 0.7 s, checks 1.2 s, total 8.1 s.
   8. **Restores bring back erased personal data (DBA R3M3-3).** A backup holds accounts deleted or anonymized up to 30 days before it (longer with pCloud Rewind). After any real restore, take the erasure requests made after the backup time from the support log (`audit_log` rows after that time are lost with the restore) and run the account deletion again for each one. Then check that the Worker's retention jobs ran.
   9. A file the retention job purged between the dump and the uploads archive may be listed in the database but missing from the archive (R3M3-13). Those rows are past retention anyway.
9. `bash infra/vps/deploy.sh --tag <the same tag as the old server>` (checks out the same ref, builds the same code; migrations find nothing to do or run forward).
10. Check through the tunnel: sign in, open a project, download a file, send a chat message.
11. Switch to production settings (part 2, section 3): set `DOMAIN`, open firewall 80/443, `APP_MODE=production`. First change the DNS `A` record to the new IP and wait until it resolves, then run `deploy.sh --no-build --skip-migrate`. Caddy then gets its certificate; stop the old server's caddy first.
12. Watch `status.sh` and the logs for an hour; keep the old server (stopped) for 7 days, then delete it and its disk. The old `caddy-data` is not copied: certificates are issued again.

**Rollback of the move**: point DNS back to the old server and `docker compose start api worker web` there (its data is unchanged as long as you did not delete it). Anything written on the new server meanwhile is lost unless exported.

## 2. What the next milestones add

| Milestone | Adds | Runbook parts changed |
|---|---|---|
| **m2 Hardening (DONE 2026-12-28)** | `harden.sh`: SSH keys only (no root/password login), nftables (22 now; 80/443 with `--open-web` in m4), fail2ban, security updates, UTC + time sync, swap, sysctl, journald/logrotate, health check + alerts (email hook later). DNS/SPF/DKIM/DMARC moved to m4 (needs the domain) | New part 5; part 0 "After m2" |
| **m3 Database and backups** | Production database setup with the DBA (roles, grants, `fix-grants-p8m2.sql`, tuning), nightly dump + `uploads` archive, encryption before upload, off-server copy to pCloud with rclone, retention, the `pre-migrate` hook, restore script, restore test, restore runbook | Part 3 (rollback with database), part 4 (move: exact restore commands) |
| **m3 status** | DONE 2026-12-29 (nightly encrypted backup, pCloud copy, restore + move drills) | Part 6, `backup-restore.md` §9 |
| **m4 Production deploy + smoke** | Step A DONE 2026-12-31 (run log `testing/runs/2026-12-31-r1-m4a.md`): Data Protection keys on a volume + in backups, `ProductionGrants` migration, free-space checks, auto-rollback drill + crash-loop fast fail (T4-1), Caddy preview gate (off until step B), fail2ban ignore list kept (T3-1). Step B: DNS, `--open-web`, TLS, HSTS 1 day, gate on, healthcheck over https. Step C: `APP_MODE=production` behind the gate with real providers, production smoke | Part 2 §6 (gate), part 3 §3a/§6a, part 5 §4 |
| m5 (Tech Lead review) | Review of the package; monitoring and alerts (`backups-monitoring.md`): uptime check, disk alert, error alerts, recipients | Part 3 (health, logs) |

## 3. What is not verified yet

- Built and running on the VPS since m1 (prelaunch, SSH tunnel); m2 hardening, m3 backups/restores and m4 step A are verified there (run logs in `testing/runs/`).
- Not verified yet: the T4-1 crash-loop fast fail on the real stack (re-run the §3a drill after the push), the preview gate on the real stack with the domain, TLS issuance, real SMTP/FCM/Msegat from the VPS, production mode with the startup guard on, external uptime monitoring, iOS push on a real iPhone.
- Open client inputs: DNS records at Cloudflare (step B), gate password (`gate-password.sh`), Gmail app password, Msegat production credentials, new Firebase production key (step C), a real mailbox for support@masar-tech.io before launch.

## 4. Risks

- A single VPS is a single point of failure: recovery time depends on the restore (tested only in m3).
- Prelaunch has the guard off: never open it to the internet.
- Forward-only migrations: a bad migration can need a database restore, with data loss since the last backup.
- Uploads are on local disk: they must be backed up together with the database or files and records drift apart.
