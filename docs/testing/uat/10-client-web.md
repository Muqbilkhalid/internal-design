# UAT 10 – Client on the web: contents and how to use (p8 M6 t3)

For the client, running alone on local staging. Plain steps: do the action, compare with "Expected", then write **Pass** or
**Fail** and a note (or bug id). Mobile steps are in `11-client-mobile.md`.

## Parts

| File | Steps | Covers |
|---|---|---|
| `10-client-web.md` (this page) | – | preparation, rules, result sheet |
| `10a-client-web-account.md` | UAT-CW-01..24 | sign-up (email, mobile code), sign-in, language, profile, account deletion |
| `10b-client-web-projects.md` | UAT-CW-30..52 | wizard, uploads, services, submit, cancel, "waiting for design" |
| `10c-client-web-delivery-chat.md` | UAT-CW-60..96 | questions, deliveries, revisions, accepting, hand-over, rating, chat, bell, dashboard, search |
| `10d-client-web-accessibility.md` | UAT-CW-100..125 | keyboard, 200% zoom, NVDA screen reader |

## 1. Before you start

1. Staging must be running. If http://localhost:5301 does not open, ask the team to start it:
   `pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly` (details: `docs/testing/uat/02-staging-checks.md` §4).
   Health check: http://localhost:5300/health/live shows `Healthy`/200.
2. Use **Chrome or Edge** (Chromium). Open **http://localhost:5301**.
3. Accounts (emails only; **passwords are only in `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`** on this server, never copy them anywhere):

| Account | Use it for |
|---|---|
| `uat-client-en@dsr.local` (English, no projects) | the main flow: create a project, services, chat |
| `uat-client-ar@dsr.local` (Arabic, 3 demo projects) | the Arabic run, the demo projects (UAT 1, 2, 3) |
| a **new** account `uat-new-<today>@dsr.local` (you create it in 10a) | sign-up and **account deletion** (never delete a uat- account) |

4. **A helper** (a team member) plays the admin (`uat-admin@dsr.local`) and the freelancer (`uat-designer@dsr.local`,
   `uat-implementer@dsr.local`) in a second browser window or a private window. Steps marked **[Helper]** are done by them.
   Ask the helper to say "done" before you continue.
5. **Codes** (no real email or SMS yet): open the folder `%LOCALAPPDATA%\Platform\dev-outbox` on the server. `email` holds
   email codes, `sms` holds mobile codes. Open the **newest** file with your address or number and read the `code`
   field (see `01-setup.md` §3). Codes expire in a few minutes: ask for the code, then open the file at once.
6. The date format and digits: numbers must show as **0-9** (Western digits) in Arabic too. Arabic pages run right to left.

## 2. Rules

- **Language column**: **EN** = do it in English. **AR** = do it in Arabic (page flows right to left, buttons mirror).
  **EN+AR** = do it twice. Switch language with the language button (top of the page or Account).
- Do each step in order inside a part. If a step fails, write a note and go on if you can.
- Mistakes are part of the test: some steps ask for wrong input on purpose.
- Test data names start with `UAT-`, so the team can find them later.
- Failures: write the step id, language, browser, what you did, what you saw, and a screenshot. Send them to the PM.
- Never put passwords in notes or screenshots.

## 3. Result sheet

| Part | Pass | Fail | Not run | Date | Browser |
|---|---|---|---|---|---|
| 10a account | | | | | |
| 10b projects | | | | | |
| 10c delivery, chat | | | | | |
| 10d accessibility | | | | | |

Sign-off for the whole round is done in the UAT sign-off document (M6), not here.
