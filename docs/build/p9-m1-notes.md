# p9 M1 – working notes (Backend)

## t1 Email (SMTP, provider-agnostic)

**Code:** `src/api/src/Platform.Modules.Notifications/Senders/SmtpEmailSender.cs` (options, sender, DI extension; shared by the
API and the Worker, which both reference the Notifications module). MailKit 4.18.2 (central version in
`Directory.Packages.props`; 4.14.1 was rejected by the build because of known advisories).

**Selection:** `Senders:Email:Provider` = `Dev` (default; API keeps `DevEmailSender`, Worker keeps `LoggingSenders`) | `Smtp`.

**Settings** (`Senders:Email:Smtp:*`, names only):

| Setting | Default | Notes |
|---|---|---|
| `Host` | – | required |
| `Port` | 587 | |
| `Security` | `StartTls` | `StartTls`, `SslOnConnect`, `None`; `None` refused in Production |
| `Username` | – | optional; if set, `Password` is required |
| `Password` | – | user-secrets or environment variable only (`Senders__Email__Smtp__Password`) |
| `FromAddress` | – | required, must be a valid address |
| `FromName` | `Masar` | |
| `TimeoutSeconds` | 30 | |

Startup fails (`InvalidOperationException`) when `Smtp` is selected and a setting is missing or wrong. The message names the
settings only, never values.

**Behaviour:** one connect/send/disconnect per message; text/plain UTF-8 (base64 body, Arabic subject encoded by MimeKit);
`Content-Language` header (on the text part, as MimeKit writes Content-* headers from the entity) from `Language`. SMTP errors
are thrown unchanged, so the callers' existing retry/outbox behaviour applies. Logs: template and recipient domain only.
`ProductionStartupGuard` untouched (t5).

**Test against a real SMTP account** (API project, user-secrets id `dsr-platform-api`):

```
dotnet user-secrets set "Senders:Email:Provider" "Smtp" --project src/api/src/Platform.Api
dotnet user-secrets set "Senders:Email:Smtp:Host" "<smtp host>" --project src/api/src/Platform.Api
dotnet user-secrets set "Senders:Email:Smtp:FromAddress" "<from address>" --project src/api/src/Platform.Api
dotnet user-secrets set "Senders:Email:Smtp:Username" "<user>" --project src/api/src/Platform.Api
dotnet user-secrets set "Senders:Email:Smtp:Password" "<password>" --project src/api/src/Platform.Api
```

Then start the API and trigger an email (sign up with a real address, or an admin invitation). Check the inbox for an Arabic
and an English message.

**Tests:** `tests/Platform.UnitTests/SmtpEmailSenderTests.cs`, with an in-process fake SMTP listener (127.0.0.1, random
port, no auth/TLS): Arabic subject/body round trip, From/To/Content-Language/charset, server rejection throws, unreachable
server throws, startup refuses missing Host / FromAddress / `None` in Production, defaults, provider selection.
Result: unit suite 182 passed, 0 failed (10 new); solution builds with 0 warnings, 0 errors (integration tests compile).
Not done: a live send to a real SMTP server (no account yet).

## t3 Storage (S3-compatible)

**Code:** `src/api/src/Platform.Modules.Files/Application/S3FileStorage.cs` (`S3StorageOptions`, `S3FileStorage`); switch in the existing factory in `FilesModule.cs`;
`StorageOptions.S3` binds `Storage:S3:*`. AWSSDK.S3 4.1.100.2 (restores without advisories). `FileService` and the endpoints are unchanged: downloads still stream through the API's signed links,
the scan flow is unchanged (it only uses the `IFileStorage` interface, no local paths).

**Settings** (names only): `Storage:Provider` = `Local` (default) | `S3`; `Storage:S3:ServiceUrl` (empty = AWS), `Region` (us-east-1), `Bucket` (required), `AccessKey` + `SecretKey`
(secrets; both empty = SDK default credential chain; one without the other is refused), `ForcePathStyle` (default true when `ServiceUrl` is set), `KeyPrefix`, `ServerSideEncryption` (`AES256` default | `None`).
S3 without a valid setup fails at first use of the storage (startup resolves it), naming the settings only.

**Behaviour:** key rules as Local (empty, leading `/`, `..`, `//`, backslash refused; prefix added). `OpenReadAsync`: 404/NoSuchKey -> `FileNotFoundException`, the returned stream disposes the S3 response.
`SaveAsync`: conditional put (`If-None-Match: *`), so no overwrite and no check-then-write race; an existing key throws `IOException` like `FileMode.CreateNew`. A forward-only stream is spooled
to a temp file first (S3 needs the length); uploads are size-limited by `Uploads:MaxBytes`. `DeleteAsync` is idempotent. SDK checksums are `WHEN_REQUIRED` for third-party providers.

**Tests:** `tests/Platform.UnitTests/S3FileStorageTests.cs`: key mapping/prefix, refused keys, 404 -> not found / exists false, other errors not swallowed, conditional+SSE put, temp-file path, 412 -> `IOException`,
response disposal, DI refusal and resolution (fake `IAmazonS3` through `DispatchProxy`). Unit suite: **223 passed, 0 failed**. Solution builds, 0 warnings, 0 errors.

**Local S3 integration test: PASSED (TL, 2026-12-25), 1/1.** `S3FileStorageIntegrationTests` (skipped unless `DSR_S3_TEST_URL`, `DSR_S3_TEST_ACCESS`, `DSR_S3_TEST_SECRET`, `DSR_S3_TEST_BUCKET` are set) does
save -> exists -> read (Arabic key, 300 KB binary) -> no overwrite (`If-None-Match: *`) -> forward-only save -> delete -> exists false -> 404.
MinIO could not be used: dl.min.io answers **410 Gone** (the open-source MinIO server is archived and its binaries are no longer served). The test ran instead against
**versitygw v1.12.0** (Apache-2.0, S3 gateway, POSIX backend with `--sidecar` metadata because Windows has no xattrs), downloaded to `%LOCALAPPDATA%\dsr\tools\versitygw` (outside the repo).
Run: `pwsh -NoProfile -File scripts/test-s3-local.ps1` (random keys in env vars only, listens on 127.0.0.1:9100, always stops the gateway). The test uses `ServerSideEncryption=None`
(a local gateway has no KMS). `scripts/test-s3-minio.ps1` is obsolete: **delete it by hand** (the run had no permission to delete it). A real provider's bucket must still be checked once (SSE, `If-None-Match` on PUT).

**Left for a real bucket:** private bucket (no public access, no CORS needed because the API streams); versioning on (and a lifecycle rule for noncurrent versions and incomplete multipart uploads);
an IAM policy limited to Get/Put/Delete on `bucket/<prefix>/*` plus List on the bucket with that prefix; SSE-S3 (or KMS) in the Saudi region, confirm the provider supports `If-None-Match` on PUT and SSE;
`Storage:S3:*` secrets in the secret store; migration of existing local files (separate task: copy `Uploads` disk files to the same keys, then switch the provider).

## t9 Review fixes (R-1..R-3 of `p9-m1-verification.md` §5)

**R-1 no duplicate push.** `Application/PushDelivery.cs` sends to each device on its own: a transient failure (429, 5xx, network, timeout) is retried for that device only, twice (1 s, then 3 s; a 429's
`Retry-After` wins, at most 10 s; the wait goes through `Task.Delay(wait, TimeProvider, ct)`, injectable in tests). Dead tokens are disabled as before. `NotificationDispatcher` throws (outbox retry) only when
**no device was reached**; if at least one got the push the dispatch counts as sent, and the devices that still failed are logged at warning level (token tail only). When nothing was delivered and the failures were
not transient (for example a 403) it also throws, so the row ends up Dead with `LastError` instead of looking sent. Collapse id: `PushMessage.CollapseId` (optional last parameter), set to the outbox id (`N` format);
`FcmPushSender` writes `android.collapse_key`, `android.notification.tag` (banner events) and `apns.headers.apns-collapse-id`, so a repeat replaces the earlier banner. `FcmPushSender` puts the 429's Retry-After into the exception.
**R-2 NoSuchBucket.** `S3FileStorage` throws `InvalidOperationException("... check the setting Storage:S3:Bucket")` (value not printed, error logged) for Open/Save/Delete/Exists. A HEAD answer has no error body, so on a 404 from `ExistsAsync`
it lists the bucket once (cached) to tell a missing key from a missing bucket; without list rights it keeps the plain "not found" answer.
**R-3 storage-copy reason.** The command also reads `scan_status`, `storage_deleted_at`, `delete_requested_at`, and prints each missing-locally key as `MISSING locally: <key> (scan INFECTED, storage deleted)`.
**Tests:** `tests/Platform.UnitTests/P9ReviewFixTests.cs` (15): 1 ok + 1 always 5xx, all transient, transient once then ok, Retry-After and cap, dead token, client error not retried, collapse id on retries,
FCM JSON collapse fields (banner and data-only, absent without an id), 429 Retry-After, NoSuchBucket for every operation, HEAD 404 check once, missing key still FileNotFound, reason in the log. No migration.
**Results:** build 0 warnings/0 errors (solution and DbTool); unit suite **257 passed, 0 failed**; integration suite **326 passed, 0 failed**. Staging not touched.

## t5 Guard (ProductionStartupGuard + config docs)

`Platform.Persistence/ProductionStartupGuard.cs`, Production only. New rules (names only in messages, `__` env form):
- Email provider must be `Smtp` (other names refused as "not supported"); needs `Senders:Email:Smtp:Host`, `FromAddress`; `Security` must not be `None`; `Password` required when `Username` is set.
- Push provider must be `Fcm`; needs `Senders:Push:Fcm:CredentialsJson`, or a `CredentialsPath` whose file exists; `ValidateOnly=true` refused.
- SMS: dev names refused as before, any other name accepted (`TODO(m2)` in the code for Msegat).
- Storage (API): `Local` or unset allowed; `S3` needs `Storage:S3:Bucket`, `AccessKey`/`SecretKey` both or neither, `ServiceUrl` absolute when set; any other name refused. Region is not checked (it defaults to us-east-1).
- Worker with `Notifications:DispatcherHost=Worker`: the same Email and Push checks.
Dev/staging are unaffected (the guard only checks Production). `ProductionStartupGuardTests` now has 10 more tests (accept and refuse per rule, no values in messages); the old tests' sample config uses Smtp/Fcm.
Docs updated: `docs/operations/production-readiness/01-config-secrets-checklist.md` (§3 rows, §5 providers, §6 guard, G-2, OI-3, OI-4) and `docs/operations/environments.md` (§6 storage/versitygw, guard table).
**Results:** build 0 warnings/0 errors; unit suite **242 passed, 0 failed**; integration suite **326 passed, 0 failed** (includes the t2 dispatcher change). Smoke not run (staging untouched by me).

**TL, 2026-12-25 (staging):** `scripts/deploy-api.ps1` now starts staging with `Senders__Push__Provider=Fcm` and `Senders__Push__Fcm__CredentialsPath` = the
`*-firebase-adminsdk-*.json` file in `%LOCALAPPDATA%\dsr\firebase\` when it exists (`-DevPush` keeps the dev sender); email stays `Dev`, storage `Local` (disk).
Deployed: `/health/ready` 200; smoke **41 pass / 0 fail / 10 skip**; web typecheck + lint clean, vitest **275 passed / 0 failed** (one earlier run had 1 failure that did
not repeat in two re-runs: flaky, not linked to this change). Not yet seen: a real push on a device (needs the APNs key upload for iOS and the Mac/phone, t6/M3).

## t4 Storage copy (local disk -> S3)

**Run by the TL 2026-12-25** (`pwsh -NoProfile -File scripts/test-storage-copy.ps1`, dev database + dev uploads, local versitygw): dry run ok; real copy
`total 150 | already there 0 | copied 145 | missing locally 5 | failed 0` (size + SHA-256 verified); second dry run `already there 145 | would copy 0`. The 5 "missing locally"
are old dev rows without bytes on disk (to check in t6: failed-scan/deleted files). Gateway stopped (the script's end check needed a 2 s wait, added).

**Command:** `dotnet run --project src/api/tools/Platform.DbTool -- storage-copy [--dry-run] [--create-bucket]` (`StorageCopyCommand.cs`; logic in
`Platform.Modules.Files/Application/StorageCopier.cs`, behind `IFileStorage`). It reads `storage_key, size_bytes, sha256` of every `app.files` row (SELECT only, the app connection string of the
selected user-secrets store; `DSR_SECRETS_ID` picks another one, e.g. staging). For each key: already in the bucket -> skipped; not on the local disk -> counted "missing locally" (normal for files removed after a failed scan);
otherwise copied through `S3FileStorage`, then read back and checked (size, and SHA-256 when stored). A bad copy is removed from the bucket and counted failed. Local files are never deleted. Output: keys and counts only
(`total | already there | copied | missing locally | failed`); exit code 1 if any copy failed or the setup is wrong. `--dry-run` writes nothing and does not create the bucket; `--create-bucket` creates a missing bucket.

**Settings** (same names as the API; environment variables such as `Storage__S3__Bucket` win over user-secrets): `Storage:LocalRootPath` (default `%LOCALAPPDATA%\Platform\uploads\<ASPNETCORE_ENVIRONMENT or Development>`),
`Storage:S3:ServiceUrl | Region | Bucket | AccessKey | SecretKey | ForcePathStyle | KeyPrefix | ServerSideEncryption`.

**Tests:** `tests/Platform.UnitTests/StorageCopierTests.cs` (in-memory storages): copy/skip/missing counts, dry run, second run copies nothing, size mismatch, hash mismatch, size-only when no hash, one failure does not stop the rest.
Unit suite **232 passed, 0 failed**; solution and DbTool build with 0 warnings.
**Not run against a gateway:** `scripts/test-storage-copy.ps1` (versitygw on 127.0.0.1:9100, random keys in env vars, dev DB + dev uploads, dry run -> copy -> dry run, always stops the gateway) is written for the Tech Lead to run; my session could not start executables outside the project.

**Production procedure:**
1. Put the API in maintenance (no uploads while copying); keep `Storage__Provider=Local` until the copy is verified.
2. Set `Storage__S3__*` and the production connection string for the tool (secret store / environment), `Storage__LocalRootPath` = the production uploads volume.
3. `storage-copy --dry-run`, check the counts (missing locally should be explainable), then `storage-copy` (add `--create-bucket` only if the bucket does not exist yet).
4. Switch the API (and Worker) to `Storage__Provider=S3` with the same `Storage__S3__*` settings and restart; end maintenance.
5. Run `storage-copy` once more for any file uploaded in between (the local volume still has it), expect "failed 0".
6. Keep the local volume (read-only backup) until downloads and uploads are verified on S3 and a backup of the bucket exists; delete it only by hand afterwards.

## t2b Push keys (banner with localized text keys)

PM decision 2026-12-25: pushes show a banner with no personal data (this resolves the "visible alert" open point of t2).
`FcmPushSender` sends, for the 11 client events below, `android.notification.title_loc_key` / `body_loc_key` / `channel_id`
and `apns.payload.aps.alert.title-loc-key` / `loc-key` (+ `sound: default`), APNs `apns-push-type: alert`, `apns-priority: 10`, no `content-available`, no `*_loc_args`.
The `data` block stays (`eventCode`, `projectId`, `serviceId`) for tap routing. Other events keep the old data-only/background message.
Key = `push_<event code without dash, lower case>` + `_title` / `_body`. The app must define each key as an Android string resource (`strings.xml`, `values` and `values-ar`)
and as an iOS `Localizable.strings` entry (`en.lproj`, `ar.lproj`); the OS picks the device language. Texts are generic (no reference, name or amount); the Arabic is a draft for the client's approval.
A push has one key per event, so variants share a text (N-16 hold/resume, N-21 only has the client reminder).

| Event | Title key / body key | EN title | EN body | AR title | AR body |
|---|---|---|---|---|---|
| N-03 | `push_n03_title` / `push_n03_body` | Freelancer accepted | Your freelancer accepted the service. | تم قبول الخدمة | قبل المستقل خدمتك. |
| N-06 | `push_n06_title` / `push_n06_body` | Approval needed | Please approve the implementer for your service. | مطلوب موافقتك | يرجى الموافقة على المنفذ لخدمتك. |
| N-09 | `push_n09_title` / `push_n09_body` | Information requested | Your freelancer asked a question on your service. | طلب معلومات | طلب المستقل معلومات بخصوص خدمتك. |
| N-11 | `push_n11_title` / `push_n11_body` | Delivery ready for review | A delivery is ready for your review. | تسليم جاهز للمراجعة | يوجد تسليم جاهز لمراجعتك. |
| N-14 | `push_n14_title` / `push_n14_body` | Extra revisions granted | Extra revision rounds were added to your service. | جولات تعديل إضافية | تمت إضافة جولات تعديل لخدمتك. |
| N-15 | `push_n15_title` / `push_n15_body` | Service completed | Your service is completed. Please rate the freelancer. | اكتملت الخدمة | اكتملت خدمتك. يرجى تقييم المستقل. |
| N-16 | `push_n16_title` / `push_n16_body` | Service status changed | Your service was put on hold or resumed. | تغيّرت حالة الخدمة | تم تعليق خدمتك أو استئنافها. |
| N-17 | `push_n17_title` / `push_n17_body` | Service cancelled | Your service was cancelled. | تم إلغاء الخدمة | تم إلغاء خدمتك. |
| N-18 | `push_n18_title` / `push_n18_body` | Freelancer changed | The freelancer of your service changed. | تغيير المستقل | تغيّر المستقل المسؤول عن خدمتك. |
| N-19 | `push_n19_title` / `push_n19_body` | New message | You have a new message in your project. | رسالة جديدة | لديك رسالة جديدة في مشروعك. |
| N-21 | `push_n21_title` / `push_n21_body` | Action needed | Your service has waited for your action for 3 days. | إجراء مطلوب | خدمتك بانتظار إجرائك منذ 3 أيام. |

11 events, 22 keys. N-16 is one generic text because the push data does not carry the hold/resume variant (the in-app and email texts do).

**Android channel:** id `masar_default` (constant `FcmPushSender.AndroidChannelId`); the app defines no channel yet, so the mobile task must create it at start-up
(and may set it as `com.google.firebase.messaging.default_notification_channel_id` in the manifest). Name EN "Masar notifications", AR "إشعارات مسار"; importance High (heads-up banner, sound).
Channel texts are the user's to change in system settings, so keep the id stable.

## t2 Push (FCM HTTP v1)

**Code:** `src/api/src/Platform.Modules.Notifications/Senders/FcmPushSender.cs` (options, key parser, sender, DI extension, `PushTokenInvalidException`).
No Google package: the RS256 service-account JWT is signed with `System.Security.Cryptography.RSA` and exchanged at the key's `token_uri`;
the access token is cached until 5 minutes before expiry (one lock, thread safe).

**Selection:** `Senders:Push:Provider` = `Dev` (default; API `DevPushSender`, Worker `LoggingSenders`) | `Fcm`.

**Settings** (`Senders:Push:Fcm:*`, names only): `CredentialsPath` (key file outside the repo, e.g. in `%LOCALAPPDATA%\dsr\firebase\`),
`CredentialsJson` (same key as a secret value; wins over the path), `ProjectId` (optional, default `project_id` from the key), `TimeoutSeconds` (15),
`ValidateOnly` (false; FCM dry run, for checks only, never set in production). With `Fcm` selected and no usable key, startup fails and names the settings, never values.

**Message:** data-only (`eventCode` + the ids already in `PushMessage.Data`; no personal data, no `notification` block), `android.priority=high`,
`apns` headers `apns-push-type: background` and `apns.payload.aps.content-available=1`.
Deviation: `apns-priority` is **5**, not 10. Apple rejects priority 10 for background pushes.

**Errors:** 404 / `UNREGISTERED` (and 400 `INVALID_ARGUMENT` that is about the registration token) -> `PushTokenInvalidException`. There was no existing dead-token path,
so `NotificationDispatcher.SendOneAsync` now catches it per device and sets `user_devices.DisabledAt` (update only; the app role already updates this table, so no migration/GRANT).
The dispatch counts as sent if at least one device got the message, otherwise skipped. 429/5xx and other failures throw `HttpRequestException` (existing retry).
401: token cache cleared, one retry. Logs show the event code, platform and the last 6 characters of the token only.

**Live check** (opt-in, `DSR_FCM_LIVE=1`; run with `dotnet test tests/Platform.UnitTests -e DSR_FCM_LIVE=1 --filter FullyQualifiedName~Live_fcm`): loads the real key from
`%LOCALAPPDATA%\dsr\firebase\`, `validate_only`, fake token. Run once on 2026-12-25: **passed** (about 0.6 s, so the OAuth exchange and the FCM call happened; FCM answered about the token, not 401/403).
The test accepts a dead-token answer or a 400; it does not record which one.

**Tests:** `tests/Platform.UnitTests/FcmPushSenderTests.cs` (stub handler, throwaway RSA key): JWT claims, message shape, validate_only, token cache and 5-minute refresh, 401 retry once,
404/UNREGISTERED and token-INVALID_ARGUMENT -> dead token, payload INVALID_ARGUMENT not dead, 429/500/503 throw, failed OAuth throws, startup refusals.
Unit suite: **202 passed, 0 failed** (20 new in t2); solution builds with 0 warnings, 0 errors.

**What the app needs** (`src/mobile/lib/features/notifications/application/push_service.dart`): the app registers its FCM token (APNs through FCM on iOS),
listens to `onMessage` (foreground: refresh counters) and `onMessageOpenedApp` / the initial message (tap -> screen from `eventCode`, `projectId`, `serviceId`).
- **APNs key: yes, it must be uploaded** in the Firebase console for iOS delivery: Project settings -> Cloud Messaging -> Apple app configuration -> APNs Authentication Key (.p8), with Key ID + Team ID.
- **Open decision (visible alert):** a data-only message shows no banner when the app is in the background or killed; the app has no local-notification code, and a tap needs a visible notification.
  If the client wants banners, add a generic `notification` block (title/body by event code in the user's language, no personal data) in this sender, or local notifications in the app. Not done: the task said data-only.

## t8 Mobile push texts (resources only)

**Status: UNVERIFIED until the Mac is back** (nothing was compiled or run; the Mac was offline).

**Files changed** (all under `src/mobile/`):
- `android/app/src/main/res/values/strings.xml` and `values-ar/strings.xml`: kept `app_name`, added `masar_default_channel_name` and the 22 `push_nXX_title/body` keys (apostrophe escaping applied; none needed today).
- `android/app/src/main/kotlin/sa/masar/client/MainActivity.kt`: `onCreate` creates channel `masar_default` (IMPORTANCE_HIGH, name from resources), guarded for API >= 26. The app had no channel code in Dart.
- `android/app/src/main/AndroidManifest.xml`: meta-data `com.google.firebase.messaging.default_notification_channel_id` = `masar_default`.
- `ios/Runner/en.lproj/Localizable.strings` and `ar.lproj/Localizable.strings`: the same 22 keys.
- `ios/Runner.xcodeproj/project.pbxproj`: new ids E107 (build file), E108 (PBXVariantGroup `Localizable.strings`), E109 (en ref), E110 (ar ref); referenced in the Runner group and the Resources phase. `ar` was already in `knownRegions`.
- No Dart change. Tap routing is unchanged (it reads `eventCode`, `projectId`, `serviceId`, which the backend still sends in `data`).

**To check on the Mac:**
1. `flutter build apk --debug` and `flutter build ios --simulator --debug` compile; the project opens in Xcode.
2. Banner in AR and EN on Pixel_Test and the iPhone simulator, for example one push per language.
3. The channel "Masar notifications" / "إشعارات مسار" appears in Android settings.
4. A tap on the banner opens the right screen.

## t8 Mac verification (2026-12-26)

Replaces the "UNVERIFIED" status of the t8 section for Android; iOS stays partly open.

- **flutter analyze:** no issues. **flutter test:** 395 passed, 0 failed (Mac, after syncing the t8 resources).
- **Android debug build:** compiles (Kotlin `MainActivity`, `strings.xml`, manifest). Channel `masar_default` exists on Pixel_Test: name "Masar notifications", importance 4 (High).
- **Fix found by the device check (outside "resources only"):** the app never applied the `com.google.gms.google-services` Gradle plugin, so Firebase did not start on Android
  ("no default options were found"). Added in `android/settings.gradle.kts` (plugin 4.4.2, `apply false`) and `android/app/build.gradle.kts` (applied only if `app/google-services.json` exists, so builds without the file still work).
  The test build also needs `--dart-define=PUSH_ENABLED=true` (push is off by default).
- **Android push, real (staging, FCM):** signed in as `uat-client-en`, app in the background; a designer accepted a new service (N-03) through the API.
  - EN: banner "Freelancer accepted / Your freelancer accepted the service." from Masar, channel `masar_default`. Screenshot `docs/testing/runs/t8/android-push-en.png`.
  - AR: app locale set to ar-SA (`cmd locale set-app-locales`), second N-03 push: the banner shows "تم قبول الخدمة / قبل المستقل خدمتك." (the EN one stacked below it is the first push). Screenshot `docs/testing/runs/t8/android-push-ar-attempt.png`.
  - Tap routing not checked. Test data on staging: two projects titled `qa-p9m1-t8 push check *` (go-live cleanup `qa-p9m1-*`).
- **iOS simulator (iPhone 17 Pro):** `flutter build ios --simulator --debug` compiles and the app launches with the new `Localizable.strings` and project file (`docs/testing/runs/t8/ios-launch.png`).
  **Push not verified: needs a real iPhone, or a UI driver.** Reason: this run has no way to type into the simulator (no idb/AppleScript permission), so the app could not be signed in and no token was registered; the app opened on a leftover verify-email screen. Not an APNs/FCM failure. Next: run on a real iPhone (APNs key is uploaded), or sign in with an integration test that stays running.
- **Shut down:** emulator, simulators, Gradle daemons, adb server, no flutter processes left (`pgrep` empty); Firebase files removed from the Mac build folder. `pubspec.lock` unchanged.

## t8 iOS check (2026-12-26)

**Result: iOS push: simulator gave no APNs token / no delivery. Moved to p9 M3: real iPhone, by the client.**
- Test: `src/mobile/integration_test/push_ios_test.dart` (signs in `uat-client-en` with credentials from `--dart-define`, polls up to 60 s for the FCM token, then waits up to 120 s for `onMessage`). Run on iPhone 17 Pro simulator, `PUSH_ENABLED=true`, staging.
- Sign-in worked and the test ran, so the app and the new `Localizable.strings` run on iOS. Log: `token: no; apnsToken null: true` after 60 s. FCM gave no token because the simulator never got an APNs token, so no device was registered and no push was fired (not retried, per the time box).
- Reason seen: `getAPNSToken()` stayed null. The test cannot tell the exact cause (simulator without APNs registration, or an unsigned simulator build without the push entitlement). A real iPhone with Apple signing is needed. The banner texts (AR/EN) on iOS stay unchecked.
- Screenshot: `docs/testing/runs/t8/ios-push-check.png`. Test data: one more `qa-p9m1-t8 push check EN` project on staging (go-live cleanup `qa-p9m1-*`).
- Shut down: simulator, flutter, xcodebuild stopped (`pgrep` empty); Firebase plist removed from the Mac build folder; Mac `build/` was deleted for disk space (the next run rebuilds).
