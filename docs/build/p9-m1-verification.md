# p9 M1 – Verification: S3 storage, email and push senders (B6 / CR-1)

- **Date:** 2026-12-25 · **Author:** Tech Lead · **Status:** NOT SUBMITTED. It waits for t8 (the app's push texts) and one real push on a device, both on the Mac (2026-12-26).
- **Details per task:** `docs/build/p9-m1-notes.md` (t1 Email, t2 Push, t2b Push keys, t3 Storage, t4 Storage copy, t5 Guard, t8 Mobile push texts).
- **No commits.** No secrets in the repo or docs: the keys live in user-secrets, environment variables or files outside the repo.

## 1. Tasks

| Task | Agent | Result |
|---|---|---|
| t1 SMTP email sender | backend | done: MailKit 4.18.2, `Senders:Email:Provider` = `Dev` \| `Smtp` in the API and the Worker |
| t2 FCM HTTP v1 push sender | backend | done: own RS256 JWT, so no Google package; dead tokens disable the device |
| t7 (t2b) push banner keys | backend | done: 11 client events, 22 keys, Android channel `masar_default` |
| t8 (t2c) app push texts AR/EN | mobile | **written, unverified (Mac).** Task reopened |
| t3 S3-compatible storage | backend + TL | done: `Storage:Provider` = `Local` \| `S3`; round trip on a local gateway |
| t4 local disk → S3 copy | backend + TL | done: `DbTool storage-copy`; real run on the dev data |
| t5 ProductionStartupGuard + config docs | backend + TL | done: staging redeployed with push=Fcm |
| t6 review + this document | TL | done (this file) |

## 2. Milestone acceptance criteria against the evidence

| Criterion (m1) | Evidence | State |
|---|---|---|
| S3-compatible adapter with signed URLs, scanning, migration from local disk | `S3FileStorage.cs`; downloads keep the API's own signed links (decision D-1); the scan flow is unchanged because `FileService` only uses `IFileStorage`. `StorageCopier.cs` + `storage-copy` | met (local gateway) |
| Email sender (SMTP or provider API) | `SmtpEmailSender.cs`; tests against an in-process fake SMTP server (Arabic subject and body, headers, errors) | met (fake only) |
| FCM push sender | `FcmPushSender.cs`; stub-HTTP unit tests; **live**: OAuth + FCM `validate_only` with the real service-account key; staging runs `Fcm` | met, device push pending |
| Config names + ProductionStartupGuard | `ProductionStartupGuard.cs` (+10 tests); `production-readiness/01-config-secrets-checklist.md`, `environments.md` §6 | met |
| Tests pass | see §3 | met |
| Live checks against the client's test accounts on staging | FCM: auth live and staging on Fcm, but **no device push yet**. Email: **no SMTP account**. S3: **no bucket**, local gateway only | **partly; see §4** |
| `docs/build/p9-m1-verification.md` | this file | met |

## 3. Test results (2026-12-25)

| Suite | Result | Kind |
|---|---|---|
| API build | 0 warnings, 0 errors (warnings are errors) | — |
| API unit tests | **257 passed / 0 failed** after t9 (242 before) | fakes: in-process SMTP server, stub HTTP for FCM, fake `IAmazonS3`, in-memory storages |
| API integration tests (native PostgreSQL) | **326 passed / 0 failed**, including the dispatcher change, and again after t9 | real DB |
| S3 integration (`scripts/test-s3-local.ps1`) | **1/1**: save, exists, read (Arabic key, 300 KB binary), no overwrite (`If-None-Match: *`), forward-only save, delete, 404 | **live, local versitygw v1.12.0** |
| Storage copy (`scripts/test-storage-copy.ps1`) | 150 rows: **145 copied, 5 missing locally, 0 failed** (size + SHA-256 checked); second dry run: 0 left | live, local gateway, dev data |
| FCM live check (`DSR_FCM_LIVE=1`) | OAuth exchange + `validate_only` send to a fake token: no 401/403 | **live, real Firebase project** |
| Staging deploy (`deploy-api.ps1`) | email=Dev, push=**Fcm**, storage=Local: `/health/ready` 200 | live |
| Smoke (staging) | **41 pass / 0 fail / 10 skip** | live |
| Web typecheck / lint / vitest | clean / clean / **275 passed / 0 failed**. One earlier run had 1 failure that didn't repeat in 2 re-runs (flaky, not this change) | — |
| Mobile (t8), Mac 2026-12-26 | `flutter analyze` 0 issues, `flutter test` **395/0**; Android + iOS simulator debug builds compile; channel "Masar notifications" (High) exists | — |
| **Real push, Android** (Pixel_Test, staging push=Fcm, t9 build) | app in the background → banner **EN** "Freelancer accepted / Your freelancer accepted the service."; app locale **AR** → "تم قبول الخدمة / قبل المستقل خدمتك." (`docs/testing/runs/t8/`) | **live, PASS** |
| Real push, iOS | build launches with the new `Localizable.strings`; no sign-in on the simulator in this run (it can't type into the simulator; the app opened on a leftover verify-email screen), so no token was registered. Not an APNs/FCM failure | **not verified**: needs a real iPhone or a sign-in integration test |

**The 5 "missing locally" rows:** their bytes are gone on purpose. `FileService.cs:141` deletes the bytes of an infected upload and keeps the row, so the hash stays traceable. Other refused uploads are deleted before they get a usable row. These 5 rows are most likely QA's EICAR uploads. I couldn't check them one by one: the admin DB role has no rights on schema `app`, and I didn't want to print the app's connection string. Finding R-3 makes the tool show the reason.

## 4. Pending: needs the Mac or the client

| # | What | Who | Blocks |
|---|---|---|---|
| — | **Status 2026-12-26:** P-1 done by the client. P-2 done (analyze/test/builds/Android banner AR+EN). Found in t8: Android never applied the `google-services` Gradle plugin, so Firebase didn't start. Fixed (`android/settings.gradle.kts`, `app/build.gradle.kts`; applied only when `google-services.json` exists). Push needs `--dart-define=PUSH_ENABLED=true` in test and release builds. Still open: P-3 on iOS (real iPhone) and checking that a tap on a banner opens the right screen | | |
| P-1 | Upload the APNs key (.p8, already in `%LOCALAPPDATA%\dsr\apple\`) in the Firebase console: Project settings → Cloud Messaging → Apple app configuration → APNs Authentication Key, with its **Key ID and Team ID**. Without it iOS pushes are not delivered | client | iOS push |
| P-2 | t8 on the Mac: `flutter analyze` / `flutter test`, `flutter build apk --debug`, `flutter build ios --simulator --debug`; AR + EN banners on Pixel_Test and the iPhone; the channel shows in Android settings; a tap opens the right screen | mobile + TL | m1 submit |
| P-3 | One real push from staging to a signed-in device (Android emulator with Google Play services; iOS needs a real iPhone for APNs, or a simulator with Xcode 14+ on Apple silicon) | mobile/QA | m1 submit |
| P-4 | SMTP account (any provider) → put the values in staging user-secrets → one live test email | client → QA | **moved to M3** (PM decision 2026-12-25); doesn't block m1 |
| P-5 | S3 test bucket, only if S3 stays in scope (cloud not chosen) → round trip + `If-None-Match` + SSE on the real provider | client → QA | **moved to M3** (PM decision 2026-12-25); doesn't block m1 |
| P-6 | The client approves the 22 Arabic/English push texts (drafts in notes §t2b) | client | none |
| P-7 | Delete by hand: `scripts/test-s3-minio.ps1` (obsolete), `workspace/gen-push.cjs` | client | none |

## 5. Code review (TL)

Checked: tech-stack fit, no secrets in code, config or logs, setting names only in errors, test coverage, failure semantics, the guard.

| ID | Sev. | Finding | Action |
|---|---|---|---|
| R-1 | Medium | `NotificationDispatcher`: when one of a user's devices gets a 5xx/429 after another device already received the push, the outbox row is retried and the first device gets the push **twice**. Dead tokens are handled correctly | **FIXED (t9):** per-device retry (2 more tries, 1 s / 3 s, `Retry-After` capped at 10 s; `PushDelivery.cs`). The row is retried only when no device was reached. Collapse id = outbox id (`android.collapse_key`, `notification.tag`, `apns-collapse-id`), so a repeat replaces the earlier banner |
| R-2 | Low | `S3FileStorage.IsNotFound` also maps `NoSuchBucket` to "file not found", so a wrong bucket name looks like missing files | **FIXED (t9):** a configuration error naming `Storage:S3:Bucket`, with an error log. For a HEAD 404 the adapter lists the bucket once (cached); without list rights it falls back to "not found" |
| R-3 | Low | `storage-copy` lists infected or removed uploads as "missing locally" | **FIXED (t9):** each missing key prints its reason (scan status, storage deleted, delete requested) |
| R-4 | Info | SMTP opens one connection per message. Fine at Phase 1 volumes | none |
| R-5 | Info | A banner push in the foreground shows no system banner (FCM/OS behaviour); the app's `onMessage` handles it, as before | none |
| OK | — | No secrets in the repo: the FCM tests use a throwaway RSA key; no key, token or password is logged (token tail of 6 characters only); `ValidateOnly` is refused in Production; `Security=None` is refused in Production; S3 keys are validated like local disk; S3 writes never overwrite | — |

## 6. Decisions (for the PM to record)

- **D-1:** S3 downloads keep using the API's own short-lived signed links: the API streams the object and the bucket stays private, with no CORS. S3 presigned URLs, which tech-stack.md mentions, are not used now. Why: one code path for Local and S3, the scan and authorization flow unchanged. Revisit if API bandwidth becomes a problem.
- **D-2:** Local S3 testing uses **versitygw** (Apache-2.0) instead of MinIO. MinIO's community binaries are no longer served (HTTP 410, project archived). The binary stays outside the repo in `%LOCALAPPDATA%\dsr\tools\versitygw`.
- **D-3:** Push banners use OS-localized keys (`title_loc_key`/`body_loc_key`, APNs `title-loc-key`/`loc-key`) with texts in the app. Pushes carry no text and no personal data (PM decision 2026-12-25). Other events stay silent data pushes, at APNs priority 5, as Apple requires.
- **D-4:** Staging runs push=**Fcm** whenever the service-account key file exists; `deploy-api.ps1 -DevPush` switches it back. Email stays Dev and storage stays Local until the client has an SMTP account or bucket.
- **D-5:** The FCM sender signs its own OAuth JWT (no Google client library); MailKit 4.18.2 and AWSSDK.S3 4.1.100.2 are pinned, and both restore without advisories.

## 7. Settings the client must provide (names only; values go into the secret store or user-secrets)

**Email (SMTP, any provider):** `Senders__Email__Provider` = `Smtp`, `Senders__Email__Smtp__Host`, `__Port` (587), `__Security` (`StartTls` | `SslOnConnect`; `None` is refused in Production), `__Username`, **`__Password` (secret)**, `__FromAddress`, `__FromName` (Masar), `__TimeoutSeconds`. Plus the sending domain's SPF/DKIM/DMARC records (`domain-ssl-email.md`).

**Push (FCM):** `Senders__Push__Provider` = `Fcm`, **`Senders__Push__Fcm__CredentialsJson` (secret, the service-account JSON)** or `Senders__Push__Fcm__CredentialsPath` (a file outside the app folder), optional `__ProjectId`, `__TimeoutSeconds`. Never set `__ValidateOnly`. Staging already uses the key in `%LOCALAPPDATA%\dsr\firebase\`. For production, create a separate service-account key in Firebase console → Project settings → Service accounts → Generate new private key, and put it in the cloud secret store. Also P-1 (the APNs key upload).

**Storage (only if S3 is used):** `Storage__Provider` = `S3`, `Storage__S3__ServiceUrl` (empty = AWS), `__Region`, `__Bucket`, **`__AccessKey` / `__SecretKey` (secret; both empty = the platform's instance role)**, `__ForcePathStyle`, `__KeyPrefix`, `__ServerSideEncryption` (`AES256`). The bucket must be private, with versioning, a lifecycle rule for old versions, a least-privilege policy (Get/Put/Delete/List on the prefix), a Saudi region, and conditional PUT (`If-None-Match`) supported. Without S3: `Storage__Provider` = `Local` and **one API instance** with a backed-up disk.

**SMS:** m2 (Msegat).

## 8. Next

1. ~~R-1..R-3~~ done in t9 (2026-12-25). Staging still runs the t5 build; redeploy it before P-3, so the real push uses the t9 code.
2. On the Mac: P-2 and P-3, after the client has done P-1.
3. Submit m1 with this file once P-2 and P-3 pass (t8 done). The live SMTP and S3 checks are in M3 (PM decision 2026-12-25).
4. **2026-12-26:** staging redeployed with the t9 build. Android push passed AR+EN. **Not submitted**: the iOS real push and the banner tap are unverified. The PM chooses one:
   - (a) a short task for an iOS simulator sign-in integration test that registers the token and waits for one push (~30 min; the simulator may still not get an APNs token)
   - (b) the client tries once on a real iPhone (TestFlight/dev build)
   - (c) accept with iOS push and tap moved to M3

   TL recommendation: (a) once, then (c) if the simulator gets no token.
   **Outcome (2026-12-26):** (a) was tried with `integration_test/push_ios_test.dart` on the iPhone 17 Pro simulator. It signed in, but `getAPNSToken()` stayed null for 60 s, so there was no FCM token and no device registration (no APNs token on the simulator, or the push entitlement is missing in the simulator build). **(c) applies (PM decision): iOS push + banner texts + tap-to-open move to p9 M3 (QA, real iPhone by the client).** Android push (AR+EN) passed. m1 submitted. Go-live cleanup: `qa-p9m1-*` staging projects. Mac free disk down to 12 GB.
