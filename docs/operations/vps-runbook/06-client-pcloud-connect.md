# VPS runbook 6: connect pCloud and save the backup key (for the client)

Contents: [../vps-runbook.md](../vps-runbook.md). Background: `docs/operations/backup-restore.md` §9.
About 15 minutes. **The pCloud token and the backup key never go to the team, the chat or a document.**

## What happens

- Every night at 00:30 UTC the server makes one encrypted backup (database + uploaded files).
- The server encrypts it **before** anything leaves it. pCloud only ever stores encrypted files.
- Until you connect pCloud, the backups exist **only on the VPS**. If the VPS is lost, they are lost too.

## Step 0: wait for the team's "files pulled" message

The helper script must be on the server first. Commit and push the m3 files (`infra/vps/backup.sh`, `restore.sh`,
`pcloud-connect.sh`, `host/masar-healthcheck.sh` and the docs). The team then pulls them on the VPS and tells you.

## Step 1: the pCloud account

1. Use the **dedicated Masar-only pCloud account** (US region), not a personal one.
2. In pCloud → Settings → Security, turn on **two-factor authentication**.
3. Keep **Rewind** on (it keeps deleted or overwritten files for a while; it is the last safety net).

## Step 2: get the token on YOUR computer (laptop, or this Windows server)

You need a computer with a browser. The token is printed once on your screen and is not stored there.

1. Install rclone:
   - Windows: `winget install Rclone.Rclone` (then open a new PowerShell)
   - Mac: `brew install rclone`
2. Run:
   ```
   rclone authorize "pcloud"
   ```
3. A browser opens. Log in to the **Masar pCloud account** and allow access.
4. The terminal prints:
   ```
   Paste the following into your remote machine --->
   {"access_token":"…","token_type":"bearer","expiry":"0001-01-01T00:00:00Z"}
   <---End paste
   ```
   Copy **only the line that starts with `{` and ends with `}`**. Keep the window open for now.

If you see something else (no `{…}` line), tell the team only your rclone version (`rclone version`). Never send
the token itself.

## Step 3: give the token to the server (as khalid, input hidden)

In a second window:

```bash
ssh khalid@152.53.179.190
sudo bash /opt/masar/repo/infra/vps/pcloud-connect.sh
#   (EU account instead of US: add --eu)
```

- It asks you to paste the token. **Nothing is shown while you paste.** Press Enter.
- It checks the token with pCloud, saves it in `/etc/masar/rclone.conf` (root only, mode 600), creates the folder
  `masar-backups` and shows the free space.
- If it says the token was rejected, nothing was saved: run step 2 again (or add `--eu`).

Then:
1. Close the window from step 2.
2. Clear your clipboard (copy any other text).

## Step 4: save the backup key in your password manager

Still logged in as khalid:

```bash
sudo cat /etc/masar/backup.key
clear
```

1. Copy the one long line into your password manager as **"Masar – VPS backup encryption key"**.
2. Without this key, **no backup can ever be restored**, also not by the team.
3. The key never changes by itself. If the team ever rotates it, you save the new one too, and you keep the old one
   as long as old backups exist (30 days).

If not done yet, also save `/opt/masar/.env` (`sudo cat /opt/masar/.env`) and the first admin password (part 1).

## Step 5: test and tell the team

```bash
sudo masar-backup --reason first-offsite
sudo masar-backup --status        # "last offsite" now shows a time
```

Send the PM: **"pCloud connected, backup key saved"**. Send no token, no key and no password.

The team then does the m3 restore drill **from pCloud** into a throw-away database and records the timings.

## Later

- **Disconnect:** run `sudo bash /opt/masar/repo/infra/vps/pcloud-connect.sh --remove`. Optionally also remove the
  rclone app access in pCloud's settings.
- **Replace the token** (e.g. after a pCloud password change): run steps 2–3 again. The helper asks before replacing.
- **Where the files are:** pCloud → `masar-backups/masar-<date>-nightly.tar.gpg`. They are useless without the key
  from step 4.
