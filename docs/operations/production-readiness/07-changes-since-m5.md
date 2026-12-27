# 07 – Changes since p8 M5 (to apply on the first production deploy)

Written by the Tech Lead (p8 M7 t5, 2026-12-27). Setting **names only**. Each row says what changed, where it is
described, and what production needs. Parts 01–06 still hold; this part lists what came after them.

## 1. Server settings and behaviour

| # | Change | Production needs | Details |
|---|---|---|---|
| C-1 | **Email sender = SMTP** (MailKit, any provider), p9 M1 t1 | `Senders__Email__Provider=Smtp` + `Senders__Email__Smtp__*` (Host, Port, Security `StartTls`/`SslOnConnect`, Username, **Password = secret**, FromAddress, FromName `Masar`, TimeoutSeconds); SPF/DKIM/DMARC on the sending domain. The guard refuses `Security=None` and a missing Host/FromAddress | `01` §5–§6, `docs/build/p9-m1-verification.md` §7 |
| C-2 | **Push sender = FCM HTTP v1**, p9 M1 t2 (+ t9 per-device retry, collapse id) | `Senders__Push__Provider=Fcm`, `Senders__Push__Fcm__CredentialsJson` (**secret**, a separate production service-account key) or `__CredentialsPath`; never `__ValidateOnly`. The APNs key (.p8) is **already uploaded** in the Firebase project (client, 2026-12-26) | `p9-m1-verification.md` §5, §7 |
| C-3 | **S3-compatible storage adapter**, p9 M1 t3; **`storage-copy`** tool to move existing files, t4 | Only if a bucket is used: `Storage__Provider=S3` + `Storage__S3__*` (Bucket, Region, ServiceUrl, AccessKey/SecretKey = secrets or the instance role, ForcePathStyle, KeyPrefix, ServerSideEncryption). Without S3: `Local` and **one API instance** with a backed-up disk. Downloads keep the API's signed links (no presigned URLs) | `01` §5, §7 G-2; `p9-m1-notes.md` (storage-copy) |
| C-4 | Staging push switch `deploy-api.ps1 -DevPush` | **Staging only.** Staging runs `Fcm` when the key file exists; `-DevPush` returns it to the dev sender. Not used in production | `p9-m1-verification.md` §6 D-4 |
| C-5 | **Refresh-token reuse grace window** (UAT-14): reuse within N s of rotation gets a new pair instead of revoking the session | `Jwt__RefreshReuseGraceSeconds` (default **30**; 0 = off, strict reuse detection). Keep 30 unless the client decides otherwise. Audit reason `grace_window` | `docs/testing/uat/20-bug-log.md` UAT-14 |
| C-6 | **Email sign-up must be verified** before sign-in (client decision 2026-12-27): register returns no tokens, sign-in/refresh of an unverified sign-up → 403 `email_not_verified`, new `POST /auth/verify-email/change-email` | Nothing to set. Needs a **working email sender** (C-1): without it no new email client can ever sign in | `docs/build/p8-m7-verification.md` §2 |
| C-7 | **7-day purge of unverified sign-ups**: Worker job `UnverifiedAccountWorker` (every 6 h), audited `ACCOUNT_DELETED` / `unverified_expired` | `Auth__UnverifiedAccountDays` (default **7**; 0 = off). Runs in the **Worker**: the Worker must be deployed and running | same, §2.1 |
| C-8 | **Admins can't use Google/Apple** (403 `external_sign_in_not_allowed`); phone-only accounts are never auto-linked; `login-added` email when a method is linked | Nothing to set. The `login-added` AR/EN email text is part of the texts the client approves (blocker B-6) | same, §2.1 |
| C-9 | `ExternalAuth__GoogleClientIds__*` (web, Android, iOS client ids) and `ExternalAuth__AppleClientIds__0` = `sa.masar.client` | Set in production. The setting group is **`ExternalAuth`** (older docs said `Identity`; mobile README fixed 2026-12-27) | `docs/testing/b5-mobile-mac.md` §9 |

## 2. This server (local staging)

- The Windows service **`postgresql-17` must be Running with start type Automatic** (it was found stopped on
  2026-12-27; the client set it to Automatic). Staging, the smoke test and every mobile run depend on it.
- Production uses a managed PostgreSQL 17 (`04-database-go-live.md`); this note is for staging only.

## 3. Mobile app (release build)

| # | Item | What the release build needs |
|---|---|---|
| M-1 | **iOS 27 UIScene fix** (UAT-16: the app crashed at launch on iOS 27) | Already in `ios/Runner/AppDelegate.swift`, `Info.plist`, `Info-Debug.plist`. Build release with Xcode 27.x; test the release build once on a real iOS 27 device before upload |
| M-2 | **Push flag** | `--dart-define=PUSH_ENABLED=true` (default false: no Firebase code runs). With it the build needs `google-services.json` / `GoogleService-Info.plist` from the production Firebase app (git-ignored) |
| M-3 | **API URL** | `API_BASE_URL` must be `https://…` (a release build stops at start otherwise); no cleartext/ATS exceptions in release |
| M-4 | **Google sign-in** | Register the **release** (and Play App Signing) key **SHA-1/SHA-256** in Firebase/Google Cloud, re-download the config files, and pass `GOOGLE_SERVER_CLIENT_ID` / `GOOGLE_IOS_CLIENT_ID` |
| M-5 | **Apple sign-in** | `APPLE_CLIENT_ID=sa.masar.client`, Sign in with Apple capability in the release provisioning profile (paid individual account) |
| M-6 | **Version and signing** | `APP_VERSION`, Android upload keystore (kept by the client, never in the repo), iOS distribution certificate + profile. Store builds and uploads are done by the client (`src/mobile/README.md` "Store builds") |
| M-7 | Known later maintenance | `google_sign_in` 7.x upgrade (real UIScene support), not a blocker (UAT-17) |
