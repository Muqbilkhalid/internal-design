# VPS runbook (production on one netcup VPS)

Phase p10 R1, milestone m1, task t3. Written for the client and the team. **Status: nothing here has been built or started yet** (no Docker on the dev server; t5 verifies it on the VPS or another Docker host). Commands are as designed from the scripts in `infra/vps/`; fix this runbook when t5 finds a difference.

Rules: no secret values in this runbook, in git or in chat. Production actions are run by the client (or by the team through the client's SSH access) only in an approved release phase.

| Part | What |
|---|---|
| [00-client-access-steps](vps-runbook/00-client-access-steps.md) | For the client: team key, root login once, own sudo user, `deploy` user with the team key, GitHub read-only deploy key, how to report done |
| [01-overview-and-first-install](vps-runbook/01-overview-and-first-install.md) | Architecture diagram, server layout under `/opt/masar`, first install step by step, SSH tunnel access |
| [02-config-and-modes](vps-runbook/02-config-and-modes.md) | `.env` groups and how to generate values, prelaunch vs production and the startup guard, go-to-production checklist, changing a DB password, preview gate (§6) |
| [03-deploy-rollback-ops](vps-runbook/03-deploy-rollback-ops.md) | Deploy, tags, rollback, migrations, health and status, logs, restarts, disk and image pruning, common failures |
| [04-move-server-and-next](vps-runbook/04-move-server-and-next.md) | Moving to a new server, what m2/m3/m4 add, what is not verified yet |
| [06-client-pcloud-connect](vps-runbook/06-client-pcloud-connect.md) | For the client: connect the dedicated pCloud account (token via `rclone authorize` + hidden-input helper), save the backup encryption key, test the first off-server backup. Backup design and commands: `../backup-restore.md` §9 |
| [07-step-b-dns-tls](vps-runbook/07-step-b-dns-tls.md) | m4 step B (t7): client's Cloudflare DNS records (click by click) and settings to leave alone, order of step B (DNS → gate password → domain/TLS/HSTS 1 day → checks → client tries), B0 code changes, later mailbox SPF/DMARC changes, going back; §7a move to design-app.masar-tech.io |
| [08-step-c-production-mode](vps-runbook/08-step-c-production-mode.md) | m4 step C (t8, prepared): what `APP_MODE=production` needs, client inputs with `provider-connect.sh` (smtp / msegat / fcm / status), blockers and decisions, order, smoke without test data, going back |
| [05-host-hardening](vps-runbook/05-host-hardening.md) | m2: `harden.sh` (SSH keys only, nftables, fail2ban, security updates, swap, UTC, logs), safe SSH changes, health check + alerts, email hook, client steps after m2 |

Related: `infra/vps/README.md` (files and script table), `docs/operations/production-readiness/08-go-live-blockers.md` (B-1..B-12), `docs/operations/backup-restore.md` (backup targets).
