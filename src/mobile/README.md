# Masar client app (Flutter, clients only)

Flutter app for **clients** (Android 8+ / API 26, iOS 15+). Arabic (default, RTL) and English, light theme, Western
digits. State: Riverpod. Navigation: go_router. HTTP: dio. Tokens: flutter_secure_storage.
Release 1 (p2 M4) has: email sign-in, session restore, role gate, and the 5-tab shell with a Home tab.
The other four tabs show "Coming soon".

> **Status:** the code was written **without a Flutter SDK** (client decision 2026-12-19), so it has never been
> compiled or run. Follow sections 1–6 once, then the checklist in section 8. Report any analyzer or test error to the
> Tech Lead. Details: `docs/build/m4-verification.md`.

## 1. Prerequisites

| Tool | Version | Notes |
|---|---|---|
| Flutter (stable) | 3.32 or newer (Dart 3.8+), per `pubspec.yaml` | `flutter doctor` must be green for the platform you use |
| Android Studio | current | Android SDK platform 35, an emulator image (API 34/35, Google APIs) |
| Xcode + iOS Simulator | current, **macOS only** | CocoaPods installed (`sudo gem install cocoapods` or Homebrew) |
| .NET SDK | 10 | to run the API and `Platform.DbTool` (repo root commands below) |
| PostgreSQL 17 | running, database `dsr_dev` | as set up in Phase 2 M2 |

Commands below are run from `src/mobile` unless they say "repo root" (the `internal design` folder).

## 2. First-time project setup (only when `android/` and `ios/` are missing)

The platform folders are not in git yet. Generate them (with `--org sa.masar` the generated id is `sa.masar.masar_client`, so change it to `sa.masar.client` afterwards;
the client may choose another org **before** the first store build, because the id can't change after publishing):

```powershell
flutter create --platforms=android,ios --org sa.masar .
```

`flutter create` overwrites or adds some files. Fix them right away:

```powershell
git checkout -- README.md .gitignore        # these two belong to the Tech Lead
Remove-Item test\widget_test.dart            # generated sample test, does not compile with this app
```

Check that `lib/main.dart` and `pubspec.yaml` are still ours (`git status`; `git checkout -- lib/main.dart pubspec.yaml`
if `flutter create` replaced them). Then set the minimum versions:

- **Android** `android/app/build.gradle` (or `.kts`): `minSdk = 26` (or `minSdkVersion 26`).
- **iOS** `ios/Podfile`: `platform :ios, '15.0'`.

> **Done (2026-12-24).** `android/` and `ios/` are in the repo (generated with
> `flutter create --platforms=ios,android --org sa.masar --project-name masar_client`, Flutter 3.38.4), so skip the
> commands above. Delete the machine-specific `android/local.properties` and `android/masar_client_android.iml` if they
> are present (they are not committed).
>
> - **Ids (client decision 2026-12-24): the same id on both platforms, `sa.masar.client`.** That is the Android
>   `applicationId` + namespace (Kotlin package `sa.masar.client`) and the iOS bundle id; the iOS tests use
>   `sa.masar.client.RunnerTests`. It has no `_`, because Apple doesn't allow it.
> - **Name:** "Masar" (English) / "مسار" (Arabic): iOS `ios/Runner/{en,ar}.lproj/InfoPlist.strings`
>   (`CFBundleDisplayName`), Android `@string/app_name` in `res/values` and `res/values-ar`.
> - **Minimums:** Android `minSdk = 26`; iOS 15.0 (Podfile, Xcode project, `AppFrameworkInfo.plist`).
> - **Permissions:** iOS `NSPhotoLibraryUsageDescription` (AR/EN) for the file picker; no camera is used. Android
>   needs only `INTERNET` (in `main`). The system file picker needs no storage permission.
> - **Sign in with Apple / Google URL schemes and the Apple entitlement are NOT added** (no Apple/Google project yet;
>   see §8b when they exist). Push is off: no `google-services.json`, no `GoogleService-Info.plist`, no Google
>   Services Gradle plugin.

### 2.1 Plain-http API URL: test builds only

The staging API for the Mac is `http://100.123.153.8:5300` (the server's Tailscale address). Plain http is allowed in
the **Debug** build only and only for that host (plus localhost / the emulator alias for the local dev API):

- **Android:** `android/app/src/debug/AndroidManifest.xml` + `android/app/src/debug/res/xml/network_security_config.xml`.
  `main` has no cleartext permission, so release builds are https-only.
- **iOS:** the Debug build configuration uses `ios/Runner/Info-Debug.plist` (a copy of `Info.plist` plus an ATS exception
  for `100.123.153.8` and `NSAllowsLocalNetworking`). Profile and Release use `Info.plist`, which has no ATS entry.
  When you change `Info.plist`, change `Info-Debug.plist` the same way.
- **Dart:** a release build stops at start-up with a clear error if `API_BASE_URL` is not `https://`
  (`AppConfig.assertSecureForBuild`).

Store builds use an `https://` URL and need nothing removed.

## 3. Configuration

The API base URL is a build-time value (`API_BASE_URL`). Only the `*.example.json` files are committed; real
`env/*.json` files are git-ignored.

```powershell
Copy-Item env\dev.android.example.json env\dev.android.json   # http://10.0.2.2:5189  (emulator -> host machine)
Copy-Item env\dev.ios.example.json     env\dev.ios.json       # http://localhost:5189 (iOS simulator)
```

A **physical phone** needs the computer's LAN address instead (for example `http://192.168.1.20:5189`, and the API
must listen on that address: `--urls http://0.0.0.0:5189`).

## 4. Install, analyze, test

```powershell
flutter pub get          # creates pubspec.lock: commit it
flutter analyze
flutter test
```

If `pub get` reports a version conflict, take the nearest compatible version and tell the Tech Lead. Expected: no analyzer
issues and all tests green (unit: API errors and models, auth controller, refresh interceptor; widget: sign-in
validation, RTL/LTR switch, 5 tabs, wrong role, sign-out).

## 5. Start the API and prepare a test client

From the repo root (`internal design`), in its own terminal (same as the M3 verification):

```powershell
dotnet build src/api/src/Platform.Api -c Release
dotnet src/api/src/Platform.Api/bin/Release/net10.0/Platform.Api.dll --urls http://localhost:5189 --environment Development --contentRoot src/api/src/Platform.Api
```

Check `http://localhost:5189/health/live` returns 200. The database connection strings come from user-secrets or
environment variables, as set in Phase 2 M2/M3 (never in a file in the repo).

Set known passwords for the two test accounts that already exist in `dsr_dev` (`DbTool` reads the Migrator connection
string from the same configuration; the password goes in an environment variable, never in a command line or a file):

```powershell
$env:DSR_NEW_PASSWORD = '<choose a test password>'
dotnet run --project src/api/tools/Platform.DbTool -- set-password --email m3-verify-client@dsr.local   # the client
dotnet run --project src/api/tools/Platform.DbTool -- set-password --email admin@dsr.local               # for the wrong-role test
Remove-Item Env:\DSR_NEW_PASSWORD
```

Each prints `Password updated.` (`No user with that email.` means the user doesn't exist in this database; re-run
`npm run verify:signin` in `src/web` to create the client, see `docs/build/m3-verification.md` §5).
`--generate` prints a random password once instead of using the variable.

## 6. Run the app

Start an Android emulator (Android Studio → Device Manager) or an iOS simulator (`open -a Simulator`), then:

```powershell
flutter devices
flutter run -d <android-emulator-id> --dart-define-from-file=env/dev.android.json
flutter run -d <ios-simulator-id>    --dart-define-from-file=env/dev.ios.json     # macOS only
```

**iOS simulator against staging (the Mac, over Tailscale).** Copy `env/staging.ios.example.json` to
`env/staging.ios.json` (git-ignored; it holds the staging URL `http://100.123.153.8:5300` and `PUSH_ENABLED=false`), then:

```bash
flutter run -d <sim> --dart-define-from-file=env/staging.ios.json
```

This must be a debug run (the plain-http exception exists only in Debug).

Press `r` for hot reload, `R` for hot restart, `q` to quit.

## 7. Build commands (test builds)

```powershell
flutter build apk --debug   --dart-define-from-file=env/dev.android.json
flutter build ios --simulator --debug --dart-define-from-file=env/dev.ios.json     # macOS only
```

Store builds, signing, versioning and uploads are a later release task (the client uploads with their own accounts).

## 8. Manual checklist (M4 "done when")

Use the client account from section 5 on **both** an Android emulator and an iOS simulator.

- [ ] **Start:** the first launch shows a short loading screen, then the sign-in screen in **Arabic, right-to-left**
      (labels start at the right, the back/close side is on the right).
- [ ] **Language:** the "English" button switches the sign-in screen to English, left-to-right; "العربية" switches back.
      The choice survives a full app restart.
- [ ] **Validation:** empty form → both field messages; `abc` as email → "valid email" message; nothing is sent.
- [ ] **Bad password:** a wrong password shows "The email or password is incorrect." / its Arabic text, and the fields
      stay filled.
- [ ] **Sign in:** the correct password goes to **Home**: greeting with the client's name and the empty state "No projects
      yet".
- [ ] **Home in both languages:** switch AR ↔ EN on Home: the greeting, empty state and the 5 tab names change
      (Home, Projects, Messages, Notifications, Account / الرئيسية، المشاريع، الرسائل، الإشعارات، الحساب), and the layout
      mirrors.
- [ ] **Western digits:** any number shown uses 0–9 in Arabic as well.
- [ ] **Tabs:** the 4 other tabs show "Coming soon"; going back to Home keeps the greeting.
- [ ] **Session restore:** fully close the app (swipe it away) and reopen it: it goes straight to Home, no sign-in.
- [ ] **Sign-out:** the logout icon on Home returns to sign-in; reopening the app stays on sign-in.
- [ ] **Wrong role:** sign in with `admin@dsr.local`: the screen "This app is for clients; please use the web app."
      (Arabic: "هذا التطبيق مخصص للعملاء…") appears with a sign-out button; no tabs. Sign-out returns to sign-in.
- [ ] **Offline:** stop the API, try to sign in: the "Can't reach the server…" message appears (no crash).

Record the result (device, OS version, pass/fail per line) in `docs/build/m4-verification.md` §5 or send it to the Tech Lead.

## 8b. Account screens (P3 M5): Google / Apple setup and checklist

### Build-time IDs (`--dart-define` or the `env/*.json` file)

| Name | Value | Empty means |
|---|---|---|
| `GOOGLE_SERVER_CLIENT_ID` | the Google OAuth **Web** client ID; must be in the API's `ExternalAuth:GoogleClientIds` | Google button disabled, "Not set up in this build yet." |
| `GOOGLE_IOS_CLIENT_ID` | the Google OAuth **iOS** client ID (iOS only) | not passed to the plugin |
| `APPLE_CLIENT_ID` | the app bundle id (`sa.masar.client`, confirmed 2026-12-23); must be in `ExternalAuth:AppleClientIds` | Apple button disabled; Apple is shown on iOS only |

Example `env/dev.ios.json`: add `"GOOGLE_SERVER_CLIENT_ID": "...apps.googleusercontent.com"`, `"GOOGLE_IOS_CLIENT_ID": "..."`, `"APPLE_CLIENT_ID": "sa.masar.client"`. Never commit real files (git-ignored).

### Google
1. Google Cloud console: one OAuth consent screen, three clients: Web (the server client ID), iOS (bundle id), Android (package name + **SHA-1** of the debug key: `keytool -list -v -keystore ~/.android/debug.keystore -alias androiddebugkey -storepass android`, and of the release key later).
2. iOS `ios/Runner/Info.plist`: add `GIDClientID` = the iOS client ID, and a `CFBundleURLTypes` entry whose URL scheme is the **reversed iOS client ID** (`com.googleusercontent.apps.<id>`).
3. Android needs no file with `serverClientId` set; the SHA-1 registration is what makes it work.
4. Put the Web client ID in the API's `ExternalAuth:GoogleClientIds` (user-secrets), or the API rejects the token.

### Apple (iOS only)
1. Apple Developer: App ID with the **Sign in with Apple** capability; in Xcode (Runner target, Signing & Capabilities) add "Sign in with Apple".
2. Put the bundle id in `ExternalAuth:AppleClientIds` of the API. The app sends the raw nonce, Apple embeds its SHA-256; the API accepts both.
3. Needs a real device or a simulator signed in to an Apple ID.

### Fonts
`assets/fonts/README.md`: TTF files must be added by hand (the web only has woff/woff2); until then the platform font is used.

### Checklist: CM-01 Onboarding (P3 M7; record the result per line, Android and iOS)
- [ ] **First launch** (fresh install, or uninstall and reinstall): the app opens **Onboarding** (3 slides, dots, "Skip", "Next"), in Arabic RTL by default. It is not shown on the next launches.
- [ ] **Slides (variant A, p5 M4):** "Next" (terracotta accent button) moves 1 → 2 → 3 (Arabic advances right-to-left); swiping works; the illustrations are the khatam SVGs; the dot indicator follows. On slide 3 **Skip disappears** and the screen shows **[Create account]** (accent button) and **[Sign in]** (text button).
- [ ] **Language:** tap "English" at the top: texts switch to English and the layout to left-to-right at once; "العربية" switches back. After finishing, the sign-in screen is in the chosen language, and it survives an app restart. **After signing in, `GET /api/v1/me` shows the language picked last (`AR`/`EN`)**; with the API stopped during sign-in the choice is kept and saved on the next start.
- [ ] **Skip / Create account / Sign in:** "Skip" on slide 1 or 2 opens **Sign-in**; **[Create account]** opens **Sign-up**; **[Sign in]** opens **Sign-in**; closing and reopening the app does not show Onboarding again.
- [ ] **Signed in:** with a saved session on a device that never saw Onboarding (e.g. updated app), the app goes straight to Home.
- [ ] **See it again:** uninstall and reinstall (or clear the app data); Onboarding appears once more.

### Checklist for the new screens (record the result per line)
Each line in **Arabic (RTL)** and **English**; API running with the dev SMS/email outbox (`%LOCALAPPDATA%\Platform\dev-outbox`).
- [ ] Sign-in screen shows email form, "Sign in with mobile", Google, Apple (iOS), "Forgot password?", "Create a new account". With empty IDs the provider buttons are disabled with the "not set up" note.
- [ ] Sign-up: empty submit shows field errors and the consent message; password mismatch; valid sign-up lands on **Verify email**.
- [ ] Verify email: code from the outbox → home; wrong code → message; "Resend" waits 60 s; "Later" → home with a reminder card that reopens the screen.
- [ ] Sign-in by email works; an admin/freelancer email shows the clients-only message.
- [ ] Mobile OTP: `05xxxxxxxx` is accepted; code from the SMS outbox signs in; a new number needs "I'm new here" + name + consent.
- [ ] Forgot password: request, paste the token from the email outbox, new password, then sign in with it; the old session ends; an expired token shows the message.
- [ ] Google and Apple (once IDs exist): existing account signs in; new account asks for name + consent; cancel does nothing.
- [ ] Account tab: name saves; language switch flips direction at once and the server value changes (`GET /api/v1/me` shows `AR`/`EN`); switching language on the sign-in screen changes the device and is saved to the account after sign-in (p5 M4).
- [ ] Linked logins: link Google/Apple; a second account of the same provider is refused ("already linked"); unlink asks for password or SMS code; unlinking the last method is refused.
- [ ] Delete account: needs the tick and a re-auth; a client with a service in progress sees "can't be deleted now"; success returns to sign-in and the tokens are gone; signing in again fails.
- [ ] Airplane mode on each screen: network message, no crash.

## 8c. B2 screens: projects, wizard, services (p5 M4)

Code only (never compiled on the build server). New plugin: `file_picker` (run `flutter pub get`; if pub reports a conflict take the latest compatible version). Android needs no extra permission for the system picker; iOS needs nothing in `Info.plist` for documents, but add `NSPhotoLibraryUsageDescription` if photos are picked from the gallery (the message text is for the client to approve).

| Screen | Route | Wireframe |
|---|---|---|
| Projects list (tab 2) | `/projects` | CM-03 |
| Project wizard (new / resume draft) | `/projects/new`, `/projects/:id/edit` | CM-04 |
| Project page | `/projects/:id` | CM-05 |
| Add services (ACTIVE project) | `/projects/:id/add-service` | CM-06 |
| Service page + cancel | `/projects/:id/services/:serviceId` | CM-07 |

Checklist (each line in Arabic RTL and English; API running with the dev data and the DevStub scanner):
- [ ] **List:** empty state with "New project"; pull to refresh; status chips filter; a draft is marked "Draft, tap to continue" and opens the wizard; other projects open their page.
- [ ] **Wizard:** 7 steps; Next saves the draft (check `GET /api/v1/projects`); an empty title is refused with a message under the field; "Save and exit" keeps the draft in the list; reopening the draft shows the saved values; airplane mode on Next shows the network message and Next works again after.
- [ ] **Uploads (step 5):** pick a PDF and a photo: both appear as references; an `.exe` and a file over 50 MB are refused with a message and never uploaded; an https link is added, an `http://` link is refused.
- [ ] **Services (step 6):** pick a design and an implementation; the implementation needs "Link to a design" or "own design" (attach a file) when the catalog entry requires a design; with neither, Submit points at the step.
- [ ] **Submit:** missing property type, city, area or requirements sends the client back to that step with the field marked; a complete project submits and opens its page with the services "Submitted" (implementation linked to a design: "Waiting for design").
- [ ] **Project page:** details, services with status, references, timeline ("Submitted" first; no assignment rows); a freelancer name appears only after the freelancer accepted; draft: Continue editing / Delete draft (asks first).
- [ ] **Service page:** status, revisions "n of 3", linked design; while the offer is pending: "Waiting for the freelancer to accept" and no name.
- [ ] **Cancel:** the button shows only while the server allows it; reason required; a design with a waiting implementation shows the warning and "Cancel all" (the client never chooses "unlink"); after an admin started the work the 409 message appears and the page refreshes.
- [ ] **Add service:** on an ACTIVE project pick a service, Send, confirm: it appears as "Submitted" at once; a service already in the project is disabled; a cancelled one can be requested again.
- [ ] Airplane mode on each screen: network message with Retry, no crash.

## 8d. B4: chat, notifications, push (p7 M5)

New packages (`flutter pub get`): `signalr_netcore` (live chat, hub `/hubs/realtime`), `firebase_core`, `firebase_messaging`.
The live connection uses `API_BASE_URL` (no extra setting). The Messages and Notifications tabs show unread numbers.

### Push notifications (OFF by default)
Push is controlled by the build flag `PUSH_ENABLED` (default false). With it off no Firebase code runs and the app builds
without any Firebase file. No `google-services.json`, `GoogleService-Info.plist` or key is in the repo.
To turn it on, after the client creates the Firebase project:
1. Android: add the app `sa.masar.client`, download `google-services.json` into `android/app/` (git-ignored by the Tech Lead's rules, never commit it) and add the `com.google.gms.google-services` Gradle plugin.
2. iOS: add the iOS app, put `GoogleService-Info.plist` into `ios/Runner/` through Xcode, enable the Push Notifications and Background Modes (remote notifications) capabilities, and upload the APNs key in the Firebase console.
3. Server: configure the FCM sender (Tech Lead / backend; dev senders only write files).
4. Run or build with `--dart-define=PUSH_ENABLED=true` (and `--dart-define=APP_VERSION=0.1.0+1`).
The app registers the token (`POST /me/devices`) after sign-in and deletes it (`DELETE /me/devices/{token}`) on sign-out.
A push carries ids only; a tap opens the service, chat (N-19) or project. Details: `docs/build/p7-m5-verification.md`.

## 9. Project layout

```
lib/
  main.dart, app.dart
  core/{config,theme,l10n,router,api,auth,account,validation}/   (api clients are hand-written Dio classes)
  features/{shell,home,auth,account,onboarding}/presentation/
  features/projects/{data,application,presentation}/   (B2: models + ProjectsApi, wizard + list controllers, screens)
test/            unit + widget tests (test/support = fakes)
env/             dev.*.example.json (committed), dev.*.json (ignored)
```

Rules: `docs/architecture/coding-standards.md` §4 (RTL-safe `*Directional` widgets, tokens from
`docs/design/tokens.json`, no personal data in logs, refresh token only in secure storage).
