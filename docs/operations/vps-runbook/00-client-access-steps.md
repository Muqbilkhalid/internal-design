# 00 – Client steps: give the team access to the VPS

For the client. p10 R1, before m1 t5. About 20 minutes. Copy and paste the commands. Lines starting with `#` are
explanations; you don't need to type them.

**Server:** netcup VPS 1000 G12.5, Debian 13, IP `152.53.179.190`.

**Golden rules**
- **Never** send passwords, private keys or the Gmail app password in chat, email or a document.
- Only **public** keys (one line starting with `ssh-ed25519`) may be shared. They are safe to paste anywhere.
- Keep your root password in your password manager.
- Keep the **first terminal window logged in** until step 5 works in a second window.

What you get at the end:

| User on the VPS | Who | How they log in | Purpose |
|---|---|---|---|
| `root` | you | **netcup console only** (root SSH login is off since m2, 2026-12-28) | emergencies |
| your own user (e.g. `khalid`) | you | your own SSH key, then `sudo` | your permanent admin access |
| `deploy` | the team | the team's SSH key only, no password | all team work |

> **State since m2 (2026-12-28):** SSH accepts **keys only**, and only for `khalid` and `deploy`. Root login and
> password login over SSH are off; the firewall allows only port 22. Steps 2–4 below were done once, before m2. On
> a **new** server you do them in the netcup console (or with root SSH before `harden.sh` runs). Details: part 05.

The team never logs in as `root`. Root and password logins were turned off in m2 without locking anyone out, because
both you and the team already used keys.

---

## Step 0 – Create the team key (on the Windows server, once)

The team's runs are not allowed to create key files, so please do this one step yourself. It needs 1 minute. The key
is dedicated to the VPS (separate from the Mac key), so it can be removed alone later.

Open **PowerShell** on this Windows server as the same Windows user that runs ClaudeLocal, then run:

```powershell
# Creates the key pair in your .ssh folder. Press Enter when it asks for a passphrase (empty: the team's runs can't type one).
ssh-keygen -t ed25519 -C "masar-team-vps" -f "$env:USERPROFILE\.ssh\masar_vps_ed25519"
# Shows the PUBLIC key (one line starting with ssh-ed25519). Copy this whole line for step 4.
Get-Content "$env:USERPROFILE\.ssh\masar_vps_ed25519.pub"
# Shows its fingerprint (SHA256:...). Send this fingerprint to the team in step 7, so we can check it's the right key.
ssh-keygen -lf "$env:USERPROFILE\.ssh\masar_vps_ed25519.pub"
```

Never copy or open the file **without** `.pub` (`masar_vps_ed25519`): that is the private key and stays on this server.

## Step 1 – Your own SSH key (on your own computer, skip if you have one)

Windows (PowerShell) or Mac (Terminal):

```bash
ssh-keygen -t ed25519 -C "my-laptop"
# Press Enter for the default file; choose a passphrase you will remember.
# Windows: Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub      Mac: cat ~/.ssh/id_ed25519.pub
```

Keep that public line at hand for step 3.

## Step 2 – Log in as root (once)

```bash
ssh root@152.53.179.190
# First time: type "yes" to accept the server's fingerprint, then the root password from netcup.
```

Bring Debian up to date:

```bash
apt update && apt -y full-upgrade && apt -y install sudo
```

## Step 3 – Create your own admin user

Replace `khalid` with the user name you want (lower case, no spaces) everywhere below.

```bash
adduser khalid
# It asks for a password: choose a strong one (needed for sudo). Other questions: just press Enter.
usermod -aG sudo khalid
install -d -m 700 -o khalid -g khalid /home/khalid/.ssh
nano /home/khalid/.ssh/authorized_keys
# Paste YOUR public key line from step 1, then save: Ctrl+O, Enter, Ctrl+X.
chown khalid:khalid /home/khalid/.ssh/authorized_keys && chmod 600 /home/khalid/.ssh/authorized_keys
```

## Step 4 – Create the team's `deploy` user

```bash
adduser --disabled-password --gecos "Masar team" deploy
usermod -aG sudo deploy
# Team can use sudo without a password (it logs in with a key only). m2 narrows this down.
echo 'deploy ALL=(ALL) NOPASSWD:ALL' > /etc/sudoers.d/90-deploy && chmod 440 /etc/sudoers.d/90-deploy && visudo -cf /etc/sudoers.d/90-deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
nano /home/deploy/.ssh/authorized_keys
# Paste the TEAM public key line from step 0 (starts with ssh-ed25519 and ends with masar-team-vps). Save: Ctrl+O, Enter, Ctrl+X.
chown deploy:deploy /home/deploy/.ssh/authorized_keys && chmod 600 /home/deploy/.ssh/authorized_keys
```

`visudo` must print `parsed OK`. If not, run `rm /etc/sudoers.d/90-deploy` and tell the team.

## Step 5 – Check your own login (in a NEW window, keep the root window open)

```bash
ssh khalid@152.53.179.190
sudo whoami
# Must print: root   (asks your user's password the first time)
```

If this works, you can close both windows. If it doesn't, fix it from the root window (or ask the team) before closing it.

## Step 6 – GitHub deploy key (later, during t5; nothing to do now)

The repository `Muqbilkhalid/internal-design` is private, so the VPS needs read access:

1. In t5 the team creates a key **on the VPS** and posts its **public** line (starts with `ssh-ed25519`, ends with
   `masar-vps-deploy`) in the chat or report.
2. You open GitHub → the repository → **Settings → Deploy keys → Add deploy key**.
   - Title: `masar-vps (read-only)`
   - Key: paste that public line
   - **"Allow write access": leave it OFF**
   - Click **Add key**.
3. Tell the team "deploy key added". The VPS can then only read this one repository, and you can delete the key in
   GitHub at any time.

## Step 7 – Tell the team it's done

Send one message to the PM in ClaudeLocal, for example:

> VPS access done: user `deploy` created with the team key, fingerprint SHA256:…(from step 0), my own user `khalid`
> works with sudo.

Do **not** include any password. The team then checks the login with
`ssh -o BatchMode=yes -i %USERPROFILE%\.ssh\masar_vps_ed25519 deploy@152.53.179.190 "sudo -n true && echo ok"` and starts t5.

## After m2 (do once now)

1. In a new window: `ssh khalid@152.53.179.190`, then `sudo whoami` must print `root`. Only your key works now; a
   password is no longer accepted over SSH.
2. Open the **netcup console** (netcup SCP → your server → Console) once and check that the root password from your
   password manager logs in there. That is the emergency door if SSH fails.
3. A new laptop or key: add its public line to `/home/khalid/.ssh/authorized_keys` **before** you lose the old one
   (or use the console).
4. Too many failed logins ban your IP for 1 hour (fail2ban). Wait, use another network, or unban from the console:
   `fail2ban-client set sshd unbanip <your ip>`.

## Later (not now)

- **Gmail (test email until the domain exists):** you will create a Gmail **app password** (Google account →
  Security → 2-Step Verification → App passwords) and type it yourself on the server into `/opt/masar/.env`. The team
  tells you the exact line when it's needed. Never in chat.
- **Remove the team's access:** delete the line from `/home/deploy/.ssh/authorized_keys` or run `sudo deluser --remove-home deploy`.
