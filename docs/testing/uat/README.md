# UAT pack – contents (p8 M6)

User acceptance test of the first release, run by the client on local staging, in Arabic and English.

## How to start

1. Open PowerShell in the repo and start the staging web: `pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`
   (if the API is down too, see `01-setup.md` §1).
2. Check the API: http://localhost:5300/health/ready must answer `Healthy`.
3. Open http://localhost:5301 in Chrome or Edge.
4. Sign-in details: emails are in `01-setup.md` §2; **passwords only in `%LOCALAPPDATA%\dsr\uat\uat-accounts.md`** (never copy them).
5. Codes (admin sign-in code, email verification, mobile OTP, invitations): files in `%LOCALAPPDATA%\Platform\dev-outbox` (`email`, `sms`), newest file first (`01-setup.md` §3).
6. Work through a script step by step: write **Pass** or **Fail** and a note. Log every failure in `20-bug-log.md`.

## Suggested order

1. **Admin** (`13-admin.md`): it creates the data the others use (invitations, assignments).
2. **Freelancer** (`12-freelancer.md`).
3. **Client web** (`10-client-web.md` and parts a–d).
4. **Client mobile** (`11-client-mobile.md`) on the Mac, Android and iOS.
5. Log bugs (`20-bug-log.md`); the team fixes, then re-test; then fill and sign `uat-signoff.md`.

Several scripts need a **helper** (a team member or a second private window) to play the other role. Marked **[Helper]**, **[Admin]**, **[Client]**.

## Files

| File | What it is |
|---|---|
| [01-setup.md](01-setup.md) | URLs, `uat-*` accounts, dev outbox codes, demo projects, clean data, reset |
| [02-staging-checks.md](02-staging-checks.md) | security headers and k6 checks on staging (team) |
| [10-client-web.md](10-client-web.md) | client web: contents, preparation, rules, result sheet |
| [10a-client-web-account.md](10a-client-web-account.md) | UAT-CW-01..24: sign-up, sign-in, language, profile, account deletion |
| [10b-client-web-projects.md](10b-client-web-projects.md) | UAT-CW-30..52: wizard, uploads, services, submit, cancel |
| [10c-client-web-delivery-chat.md](10c-client-web-delivery-chat.md) | UAT-CW-60..96: deliveries, revisions, hand-over, rating, chat, bell, dashboard, search |
| [10d-client-web-accessibility.md](10d-client-web-accessibility.md) | UAT-CW-100..125: keyboard, 200% zoom, NVDA |
| [11-client-mobile.md](11-client-mobile.md) | UAT-CM-01..81: client mobile app, Android + iOS, VoiceOver/TalkBack |
| [12-freelancer.md](12-freelancer.md) | UAT-FW-01..60: freelancer web |
| [13-admin.md](13-admin.md) | UAT-AW-01..70: admin web |
| [30-dry-run.md](30-dry-run.md) | QA dry run before the client's round: results per script section, wording fixes, bugs found (UAT-01..03), what is left |
| [20-bug-log.md](20-bug-log.md) | bug log template and how to fill it |
| [uat-signoff.md](uat-signoff.md) | results summary, open bugs, go / no-go, signatures |

Related: `docs/testing/b5-mobile-checklist.md` (long technical mobile sheet), `docs/testing/b5-a11y.md`, `docs/testing/test-plan/03-entry-exit-severity.md` (S1–S4).
