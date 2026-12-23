# B1 "Accounts & catalog": demo script for the client

Environment: **local staging** on the server: web http://localhost:5301 (API :5300). The language switch is at the top
(Arabic RTL is the default). The demo takes about 20 minutes.

## Before you start (team)
1. Check that staging is running. Open http://localhost:5300/health/ready; it should show `Healthy`.
   If it doesn't: `pwsh scripts/deploy-api.ps1 -Environment staging -StartOnly` and
   `pwsh scripts/deploy-web.ps1 -Environment staging -StartOnly`, with output sent to a file (see `scripts/README.md`).
2. Set a fresh admin password the way `scripts/smoke.ps1` does (DbTool `set-password`, see
   `docs/testing/playwright-howto.md`), and give it to the client in person. Never write it down.
3. Codes: there is no real SMS or email provider yet. Every SMS code and email (verification link, sign-in
   code, invitation, password reset) is written as a file to the **dev outbox**:
   `%LOCALAPPDATA%\Platform\dev-outbox` (paste it into Explorer's address bar). Sort by date: the newest file is the
   message just sent. Open it in Notepad or a browser and copy the code or the link. Codes expire after 5 minutes.
4. Use demo accounts named `demo-<name>@dsr.local` and mobile numbers starting `+9665000000xx`.

## 1. Client sign-up and sign-in (about 6 min)
1. Open http://localhost:5301 and choose **Create account**. Enter a name, email, password, mobile and accept the terms. Submit.
2. Open the newest outbox file (email verification) and open its link. The email is now confirmed.
3. Sign out. Sign in again with the email and password.
4. Sign out. Choose **Sign in with mobile**, enter the mobile, then copy the SMS code from the outbox. You are signed in.
5. Try **Create account** again with the same email. You get one neutral "email already registered" message.
   It's the same for any account type, so it doesn't reveal staff accounts (decision P3M6-15).
6. **Forgot password**: enter the email, open the reset link from the outbox and set a new password.

## 2. Client account (about 4 min)
1. Open **My account**: name, language, mobile, and linked logins. Google and Apple show "not configured" until the
   client's Firebase/Apple projects exist.
2. Change the language to English. The layout switches to left-to-right. The language picked last wins and is saved
   to the account (decision P3M7-1): sign out, sign in again, and it stays English.
3. **Download my data** (PDPL): a JSON file with the profile, consents and security events.
4. *(Optional, at the end)* **Delete account**. It asks for the password again, then the account is closed and
   the personal data is anonymized. Sign-in no longer works.

## 3. Admin (about 8 min)
1. Sign out and sign in as `admin@dsr.local` with the password from step 2 of "Before you start". The admin needs a
   second step: copy the email code from the outbox. **Resend** becomes available after 60 seconds.
2. **Catalog**: the 16 services (D-xx design, I-xx implementation), with the new **draft AR/EN descriptions** for the
   client to approve (`docs/content/catalog-descriptions-draft.md`). Edit one description, then stop and re-start a service.
3. **Lookups**: cities and styles. Add a city, then deactivate it.
4. **Freelancers → Add**: try to save without a city or service. The form asks for at least one of each
   (decision P3M6-7). Fill it in (work role Designer and/or Implementer), then save. An invitation email lands in the outbox.
5. Open the invitation link in a private window and set the freelancer's password. The freelancer signs in to their
   (empty for now) workspace.
6. Back as admin: deactivate the freelancer, and show that they can no longer sign in. Reactivate them.
7. **Clients**: the list with the demo client (search by email). **Admins**: invite a second admin. Your own row has
   no Deactivate button, and the API refuses it as well (409 `cannot_deactivate_self`).
8. **Audit**: every change above is listed with who, when and what.

## 4. Interactive API docs (Scalar, about 3 min)
Available on dev and local staging only (off in production via `ApiDocs:Enabled`):
- staging: http://localhost:5300/scalar/v1 (dev: http://localhost:5189/scalar/v1); raw document `/openapi/v1.json`.
1. Open the page: every endpoint with its request and response models; public ones (sign-in, lookups) can be tried at once.
2. To try admin calls: **POST /api/v1/auth/login/email** with the admin email and password → copy `mfaToken`; copy the
   newest email code from the dev outbox (see "Before you start" step 3); **POST /api/v1/auth/mfa/verify** with both →
   copy `accessToken`. Paste it in the **Bearer** auth box (top of the page). Now try **GET /api/v1/admin/clients**.
   Steps in detail: `docs/operations/environments.md` §9. The token is short-lived; repeat when calls return 401.

## 5. What is not in B1
Projects, services, assignment, chat and ratings come in B2–B5. On mobile, the Flutter client app covers the same
sign-up, sign-in and account screens, plus the first-launch onboarding **CM-01** (3 slides + language, skip; mobile
only, the web has none by design). The client builds and runs it on their Mac (`src/mobile/README.md` §8 and §8b).
