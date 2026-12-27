# B5 mobile checks on the client's Mac (p8 M6 t16)

Date: 2026-12-24. Run by the Tech Lead over SSH from this server (`ssh -o BatchMode=yes ci-agent@100.125.255.16`,
Tailscale), with code fixes by the mobile-developer. Rules followed:
- no `sudo`
- no secrets on the Mac
- no Firebase files, and push stays off (`PUSH_ENABLED=false`)
- nothing left running

## 1. The Mac's environment

| Item | Found |
|---|---|
| OS / CPU | macOS 26.3.1 (25D2128), arm64 (Apple silicon) |
| Flutter / Dart | 3.38.4 / 3.10.3 at `~/development/flutter`. Doctor warns of an "unknown channel / upstream" (not an official git clone); it blocks nothing |
| Xcode | 26.2 (17C52), CocoaPods 1.16.2 ✓ |
| iOS simulator runtimes | iOS 18.1, 18.2 and 26.2; 15 iPhone simulators (used: iPhone 17 Pro, iOS 26.2) ✓ |
| Android | Only `adb` (Homebrew platform-tools). **No Android SDK, cmdline-tools, emulator or JDK**, so Android can't be built ✗ |
| Free disk | Was 6.1 GB. After the client cleaned up, **28 GB** at the start of the run and 25 GB after the iOS build (`~/masar/mobile/build` = 635 MB, plus Pods and DerivedData) |

## 2. What was done

1. **Copy:** only `src\mobile` (`lib`, `test`, `ios`, `android`, `env/*.example.json`, `pubspec.yaml`, `README.md`,
   `.gitignore`) was copied by `scp` to `~/masar/mobile`. No `build/` or `.dart_tool/`, and no git push.
   - On the Mac, `env/staging.ios.json` was copied from the example. It holds only the staging URL and
     `PUSH_ENABLED=false`.
2. **Platform folders:** created with `flutter create --platforms=ios,android --org sa.masar
   --project-name masar_client` in a temp folder on the Mac. Only `ios/` and `android/` were copied back into `src/mobile`.
   The mobile-developer then configured them:
   - **Android:**
     - id **`sa.masar.client`** (`applicationId` + namespace, Kotlin package `sa.masar.client`)
     - `minSdk 26`
     - name `@string/app_name` (Masar / مسار)
     - `INTERNET`
   - **iOS:**
     - bundle id **`sa.masar.client`**, the same as Android (client decision 2026-12-24; Apple doesn't allow `_`).
       The first build used `sa.masar.masarClient`, which is now replaced
     - display name Masar / مسار via `en.lproj`/`ar.lproj InfoPlist.strings`
     - iOS 15.0 deployment target
     - a new `Podfile`
     - photo-library usage text (AR/EN)
   - Firebase is initialised only when `PUSH_ENABLED=true`, so the app builds and starts without
     `GoogleService-Info.plist` / `google-services.json`. **Finding:** no code fix is needed.
   - Not added yet, until the Apple/Google projects exist: the Google/Apple sign-in URL schemes and the Sign in with
     Apple entitlement (README §8b).
3. **Plain http, test build only** (client decision 2026-12-24):
   - **iOS:** Debug uses `ios/Runner/Info-Debug.plist`, which has an ATS exception for `100.123.153.8` (plus local
     networking). Profile/Release use `Info.plist`, with no ATS exception and no `NSAllowsArbitraryLoads`. Keep the two
     plists in step.
   - **Android:** `src/debug` has a `network_security_config` that allows cleartext only for `100.123.153.8`,
     `10.0.2.2` and `localhost`. `main` is https-only.
   - **Dart:** `AppConfig.assertSecureForBuild()` stops a **release** build whose `API_BASE_URL` isn't `https://`.
     There is a unit test for it.
4. **Staging listen address:**
   - `scripts/_env.ps1` (`ApiExtraHosts`, staging only) and `scripts/deploy-api.ps1`: the API now listens on
     `localhost:5300` and `100.123.153.8:5300`.
   - Redeployed with `-StartOnly`. No firewall change.
   - Documented in `docs/operations/environments.md` §3.

## 3. Results

| Run | `flutter analyze` | `flutter test` |
|---|---|---|
| 1: code as delivered (never compiled) | 88 issues, ~50 errors | 115 passed, 23 failed (compile errors) |
| 2: type fixes | 1 warning, 9 infos | 362 passed, 19 failed |
| 3: test/app fixes | **No issues** | 376 passed, 5 failed |
| **4: final (with platform folders)** | **No issues found** | **383 passed, 0 failed** ✓ |

| Check | Result |
|---|---|
| `curl http://100.123.153.8:5300/health/ready` from the Mac | `Healthy`, HTTP 200 ✓ |
| Smoke on staging (this server) after the redeploy | PASS 41 / FAIL 0 / SKIP 10 (`docs/testing/smoke/2026-12-24-staging.md`) ✓ |
| `flutter build ios --simulator --debug --dart-define-from-file=env/staging.ios.json` | ✓ `pod install` 72 s, Xcode build 82 s |
| Install and launch on iPhone 17 Pro (iOS 26.2) | ✓ The first onboarding slide appears in Arabic (RTL), with the language switch, Skip and Next. Screenshot: [b5-mobile-mac-onboarding-ar.png](b5-mobile-mac-onboarding-ar.png) |
| Sign-in reaching staging in the simulator | **Not done by the team.** Tapping through screens over SSH needs a UI driver (none is installed, and none was installed without the client). Network, ATS and the base URL are proven by the curl check, the Debug ATS exception and the build. The client does it first in the checklist (below) |

App bugs found by the tests and fixed:
- the last onboarding slide overflowed by 16 px
- two parallel 401s signed the user out twice
- an empty email showed the generic "required" message
- after a failed language save, the error text came out in the old language

Logs (outside the repo): `ClaudeLocalApi\projects\designer-service-requests\workspace\analyze1–3.txt`, `test1–3.txt`.

## 4. What the client can run now (`docs/testing/b5-mobile-checklist.md`)

On the Mac, in Terminal:

```
cd ~/masar/mobile
open -a Simulator
flutter run -d "iPhone 17 Pro" --dart-define-from-file=env/staging.ios.json
```

Staging must be up on this server. OTP and email codes are in `%LOCALAPPDATA%\Platform\dev-outbox` here, and the
`uat-*` accounts are in `docs/testing/uat/01-setup.md`.

| Checklist part | iOS simulator now? |
|---|---|
| §1 Build and start | ✓ (done once by the team, see above) |
| §2 Onboarding, language, sign-in: email + password, mobile + OTP, sign-up, forgot password, account, delete account | ✓ Run first: sign-in to staging |
| §2 Google / Apple sign-in | ✗ Needs the Firebase/Google and Apple projects (CR-1 / B6) |
| §3 Projects and services (uploads use the simulator's Photos/Files) | ✓ |
| §4 Delivery and hand-over | ✓ |
| §5 Chat, notifications, dashboard, search (B4-MOB-02..17, 21) | ✓ Live updates go over SignalR to the same base URL |
| §5 Push (B4-MOB-18..20) | ✗ Needs a Firebase project, and push on a real iPhone |
| Android column | ✗ Needs the Android install below |
| VoiceOver and zoom checks (UAT 11-client-mobile) | ✓ Simulator Accessibility Inspector; a real device is better for VoiceOver |

## 5. Still to install (client, optional)

| Option | Needed | Time | Disk |
|---|---|---|---|
| iOS Simulator | Nothing more | – | Uses about 3–4 GB per build cache |
| Android emulator | Android Studio (includes JDK 17) + SDK platform 35/36 + build-tools + arm64 system image; set `ANDROID_HOME`; `flutter doctor --android-licenses` | 30–60 min | ≈ 8–12 GB (25 GB are free now) |
| Real iPhone, or push tests | Apple Developer team signing in Xcode; a Firebase project + `GoogleService-Info.plist` (B6) | – | – |

## 6. Open points

- App id closed: `sa.masar.client` on both platforms (client, 2026-12-24).
- Commit `pubspec.lock` from the Mac run (`~/masar/mobile/pubspec.lock`). It isn't in the repo yet.
  `ios/Podfile.lock` is created on the Mac.
- `src/mobile/android/local.properties` and `android/masar_client_android.iml` were copied back from the Mac. Both are
  ignored by git (`local.properties` was already; `*.iml` was added to `src/mobile/.gitignore`). Delete them by hand.

## 6a. Screen sizes and resolutions (client question, 2026-12-24)

**Short answer:** yes. The app is not designed for one fixed screen size. Flutter measures in logical points, not
pixels, so the same layout renders sharply at 1x, 2x and 3x pixel densities. The layout stretches, wraps or scrolls
to fit the screen. Phones are locked to portrait. On iPad (all orientations) the content sits in a centred column of
at most 600 pt.

What the code in `src/mobile/lib` does:

| Topic | How it is done |
|---|---|
| Layout | Standard Flutter widgets that adapt to the available space: `Column`/`Row` with `Expanded`, `Wrap` for chips, and scrolling lists and forms (`ListView`, `SingleChildScrollView`). `LayoutBuilder` is used for the empty and error states (chat, messages, notifications, projects) and the onboarding slide. `MediaQuery.sizeOf` sets the width of the home tiles (2 per row) and limits chat bubbles to 80 % of the width. Sheets move up with the keyboard (`viewInsets`). There are no fixed breakpoints and no third-party "responsive" or screen-util package |
| Safe areas | `SafeArea` and `Scaffold` keep content clear of the notch, the Dynamic Island and the home bar |
| Text size | The app follows the phone's text-size setting (iOS Dynamic Type / Android font size), capped at **1.5×** (`MediaQuery.withClampedTextScaling` in `lib/core/layout/app_frame.dart`), so the largest accessibility sizes don't break layouts. Long screens scroll; buttons use a minimum height, not a fixed one |
| RTL | Arabic is right-to-left automatically through the locale, and paddings use `EdgeInsetsDirectional` so they flip with the language |
| Images | The onboarding art is SVG (`flutter_svg`), so it is sharp at any density and needs no 1x/2x/3x files. Icons are Material icons (vector font). There are no bitmap images in the app. The app icon is still Flutter's default (set before the store build) |
| Fonts | The IBM Plex font files are not bundled yet (see `assets/fonts/README.md`), so the system font is used |
| Tablets / iPad | iPad is enabled (`TARGETED_DEVICE_FAMILY = 1,2`). `AppFrame`, wired once in `MaterialApp.builder`, centres the whole app (bars, sheets and dialogs included) in a column of at most 600 pt. Phones (< 600 pt) are unchanged. The home tiles are sized from `min(width, 600)` |
| Orientation | Client decision 2026-12-24. iPhone: **portrait only** (`Info.plist` and `Info-Debug.plist` `UISupportedInterfaceOrientations`). iPad: all four (`~ipad`). Android: `screenOrientation="portrait"` on `MainActivity`. There is no Flutter-level lock |

**Device check on the Mac (2026-12-24, build `sa.masar.client`, analyze clean, `flutter test` 388/0):**

| Device | Before the fix | After the fix |
|---|---|---|
| iPhone SE (3rd gen, iOS 18.1), normal text | [b5-mobile-mac-se.png](b5-mobile-mac-se.png): OK | unchanged |
| iPhone SE, largest accessibility text | [before](b5-mobile-mac-se-large-before.png): the language toggle overflowed by 140 px, Skip was pushed off, the title covered the dots, the Next text was clipped | [after](b5-mobile-mac-se-large.png): everything fits, text is 1.5× |
| iPad Air 11" (M3, iOS 26.2), portrait | [before](b5-mobile-mac-ipad-before.png): the Next button and texts spanned the full width | [after](b5-mobile-mac-ipad.png): centred 600 pt column. The banner at the top is the simulator's own notification |
| iPad, landscape | not captured. Rotating the simulator needs a GUI key press (macOS Accessibility permission), which isn't available over SSH. The same 600 pt column applies | The client checks it by rotating the iPad simulator (⌘←) |

- **MOB-SZ-01 (S4), iPad full width:** confirmed, then **fixed** (`lib/core/layout/app_frame.dart`, `lib/app.dart`,
  `home_page.dart`).
- **MOB-SZ-02 (S3), large text:** confirmed on the onboarding screen, then **fixed** with the 1.5× cap and a flexible
  header and button heights (`onboarding_page.dart`). The same kind of fix was made in the wizard bottom bar, the
  projects filter row and the info rows.
- **Tests:** new `test/core/layout/screen_size_test.dart`. It checks:
  - AR/EN onboarding at 1.5× on 375×667 has no overflow
  - the scale is clamped
  - the 600 pt column at 1024 wide
  - no constraint at 375 wide
- **Still to check by hand:** screens after sign-in on iPad and at large text (the bottom navigation is 72 pt high
  and may be tight at 1.5×). Add these to the client's checklist run.

## 8. On-device e2e (p8 M6 t18) — smoke PASS on Pixel_Test and iPhone 17 Pro (2026-12-24)

**Result:** `scripts/mobile-e2e.ps1 -Devices android` PASS and `-Devices iphone` PASS (staging API 100.123.153.8:5300, `uat-client-en@dsr.local`);
`flutter test` (unit) 388/0 on the Mac. Reports: `docs/testing/runs/mobile-2026-12-24.md`. Emulator, simulators, Gradle/Kotlin daemons and adb stopped afterwards.
Fixes needed on the first runs: pressing "done" on the keyboard does not submit on a device, so the test taps `SubmitButton`; after sign-in the app opens
the Home tab, so the test taps Projects in the `NavigationBar` before looking for the list / empty state; a timeout now prints the visible texts.
The script now keeps the log without the progress-bar noise (last 60 lines in the report, full log in `%TEMP%\mobile-e2e-<device>.log`).
The notes below were written before the first run; the assumptions were confirmed.

- **Android cleartext:** already in place (`android/app/src/debug/res/xml/network_security_config.xml` + debug manifest, §2.3). Release is https-only.
- **Harness:** `src/mobile/integration_test/support/e2e_env.dart` (`E2eEnv` reads `API_BASE_URL`, `TEST_SUPPORT_KEY`, `E2E_CLIENT_EMAIL`,
  `E2E_CLIENT_PASSWORD`, optional `E2E_CLIENT_PHONE` from `--dart-define`; `TestSupportClient.latestCode` polls the t17 outbox endpoint).
- **Smoke:** `integration_test/smoke_test.dart`: first launch, English, 3 slides, sign in (email + password), projects list/empty state.
  The mobile-OTP test is a stub, skipped until a phone is in staging `TestSupport__AllowedPhones__0` and passed as `E2E_CLIENT_PHONE`.
- **Run (from this server):** `pwsh scripts/mobile-e2e.ps1 [-Devices android,iphone] [-Suite smoke]`. It copies `src/mobile`, passes the key and the
  uat password only on the ssh command line, boots `Pixel_Test` (`-no-window`) and `iPhone 17 Pro`, writes `docs/testing/runs/mobile-<date>.md`,
  copies `pubspec.lock` back, and always shuts the emulator and simulators down.
- **Assumptions to check on the first run:** the emulator binary is at `~/Library/Android/sdk/emulator` (`ANDROID_HOME`); the account row format in
  `uat-accounts.md` is `| email | password | ...`; the default `-ClientEmail uat-client1@dsr.local` exists; the sign-in fields are found by
  `TextFormField` order (no keys on them); `flutter pub get` needs `integration_test` (SDK package, no download).

## 9. Firebase test config + Google / Apple sign-in (p8 M6 t29, 2026-12-24)

**Script:** `scripts/mobile-e2e.ps1 -Firebase` (default on when `%LOCALAPPDATA%\dsr\firebase\google-services.json` exists; `-Firebase:$false` turns it off).
At build time it copies `google-services.json` to `android/app/` and `GoogleService-Info.plist` to `ios/Runner/` **on the Mac only**
(not in the repo tree; the root and `src/mobile` `.gitignore` already cover both names). It also passes `APPLE_CLIENT_ID=sa.masar.client` and,
when the Firebase files hold them, `GOOGLE_SERVER_CLIENT_ID` (web client) and `GOOGLE_IOS_CLIENT_ID`, and adds the reversed-client-id URL scheme to the
Mac copy of `Info.plist` (PlistBuddy). No committed app code changed. The service-account file is never used.

**Google: BLOCKED (config).** The Firebase files hold no Google OAuth client ids (no web client, no iOS `CLIENT_ID`/`REVERSED_CLIENT_ID`):
the Google provider is not enabled in Firebase Auth. Client: Firebase console > Authentication > Sign-in method > enable Google, add the Android
SHA-1 for `sa.masar.client`, re-download both files. Backend: `Identity:GoogleClientIds` is empty in `appsettings.json`; it must contain the
**web** client id (the token audience). Then re-run the script and check that the Google page opens and returns.

**Update 2026-12-25:** the client enabled Google in Firebase Auth. Web client id is set in `ExternalAuth:GoogleClientIds` (appsettings.Staging/Development.json; staging redeployed, healthy) and `mobile-e2e.ps1` passes it as `GOOGLE_SERVER_CLIENT_ID`. Still missing: the re-downloaded `google-services.json` has no Android `oauth_client` (type 1) and no web client (type 3), and the plist has no `CLIENT_ID`/`REVERSED_CLIENT_ID`. So the Android debug SHA-1 must be added in Firebase (Project settings > Android app `sa.masar.client` > Add fingerprint), then download both files again. The iOS URL scheme = `REVERSED_CLIENT_ID` from the new plist. Debug keystore fingerprints (public): SHA-1 `B3:C8:B3:D0:DC:AA:9A:3B:C4:22:49:DC:58:3A:A7:A3:08:6E:33:4E`, SHA-256 `B7:E6:DC:FE:E9:30:06:BD:55:7D:E3:73:BB:29:48:C7:6F:3D:C7:28:BA:7B:F7:19:5E:E7:11:0E:D9:2F:8E:1E`.

**Google button result (t29, 2026-12-25): PASS on both platforms.** New check `integration_test/google_button_test.dart`
(`scripts/mobile-e2e.ps1 -Devices android|iphone -Suite google_button`, Firebase files copied to the Mac at build time; none in `src/mobile`, checked).
It taps "Continue with Google" and passes when the app is handed off (lifecycle `inactive`) and the app's "sign-in failed" text never shows.
| Platform | Result | Detail |
|---|---|---|
| Android `Pixel_Test` | PASS | handed off to Google, no error (no DEVELOPER_ERROR / code 10) |
| iOS iPhone 17 Pro simulator | PASS | handed off to the Google sheet, no error (URL scheme ok) |
Not covered: the real sign-in (no Google account on the devices) and the token check at the API; do that once by hand on a phone with a Google account.
First run failed only because the new test lacked an import (fixed).

**Apple config (2026-12-25, server side, Mac not used):** `ExternalAuth:AppleClientIds` = `sa.masar.client` in appsettings.Staging/Development (staging redeployed, `/health/ready` 200). `ios/Runner/Runner.entitlements` with `com.apple.developer.applesignin` = Default, linked as `CODE_SIGN_ENTITLEMENTS` in the Runner Debug/Release/Profile configs. Backend check reviewed: issuer `https://appleid.apple.com`, keys from `https://appleid.apple.com/auth/keys` (cached, refetch on unknown `kid`), RS256 only, audience = `AppleClientIds`, expiry, nonce required (raw or SHA-256). OK for the native iOS flow (token `aud` = bundle id). A web/Android Apple flow would also need a Services ID in `AppleClientIds` (not in Phase 1 mobile scope).

**To check on the Mac later:** (1) the build still signs: the simulator build ignores most entitlements, but Xcode needs the team set (personal team) and the App ID `sa.masar.client` with the Sign in with Apple capability; a **personal (free) team cannot use Sign in with Apple** (Apple lists it as a paid-program capability), so with the current personal account a device build fails provisioning for this entitlement, and on the simulator the Apple sheet may open but the sign-in returns an error. **Client confirmed 2026-12-25: the Apple Developer Program is the PAID individual membership**, so Sign in with Apple is supported: enable the capability on the App ID in the developer portal and let Xcode refresh the profile. (2) The Apple button opens the system sheet on the simulator with an Apple ID signed in (Settings > Apple Account), no `AuthorizationError 1000` (= missing entitlement/capability). (3) One real sign-in → staging accepts the token (`aud` = `sa.masar.client`).

**Real sign-in (2026-12-27, `docs/testing/runs/mobile-2026-12-27.md`):**
- Apple button: the sheet opens on the iPhone 17 Pro simulator with no error 1000 (2026-12-26, `apple_button_test.dart`).
- **Google on `Pixel_Test`: PASS (real account, 2026-12-27 10:55).** The helper picks the account. Staging accepts
  the token (400 new account → sheet → 200) and Home is shown. This needed the **UAT-15 fix**: the app now sends an
  empty nonce for Google, because google_sign_in 6.x tokens carry none. Run it with
  `mobile-e2e.ps1 -Devices android -Suite google_signin`.
- **Apple on iPhone 17 Pro, iOS 27.3 (`ci-agent`, Apple ID signed in): NOT RUN yet.** The sheet needs a person
  (there are no UI-automation rights over ssh). Run `mobile-e2e.ps1 -Devices iphone -Suite apple_signin` while the
  client taps Continue on the simulator.
- `postgresql-17` service: Running, StartType Automatic (2026-12-27).
- **Apple, with the client at the Mac (2026-12-27 11:10–11:30): NOT PASSED.**
  - Run 1: the app launched and the Apple sheet was opened, but no token came back. Staging got no Apple call, and
    the test hung until its 12-minute timeout.
  - Run 2: failed at install, because the CoreSimulator service connection was interrupted.
  - No Apple login is linked on staging.
  - Next: a hand-assisted run, or one manual `flutter run` sign-in (see `runs/mobile-2026-12-27.md`).
- `flutter test` after UAT-15: 395 passed, 0 failed.
- **Apple on iPhone 17 Pro, iOS 27.3: PASS (2026-12-27 12:20, the client confirmed the sheet).** Staging answered 200
  (an existing account was matched, most likely the Google test client) and Home was shown.
  - This needed the **UAT-16 fix**: iOS 27 requires the UIScene lifecycle (scene manifest + `FlutterSceneDelegate`
    + implicit-engine plugin registration).
  - Xcode 27 replaced Simulator.app with **DeviceHub.app**. Open it before the run.
- Devices are protected: `mobile-e2e.ps1` refuses any erase, delete, wipe or recreate command.

**Apple (2026-12-24, superseded by the entries above): NOT TESTED.** `ios/Runner` has no entitlements file ("Sign in with Apple" capability missing) and the backend `Identity:AppleClientIds` is empty
(must hold `sa.masar.client`). Needs the capability in Xcode with the personal team, and an Apple ID signed in on the simulator.

**Smoke with the new script: NOT CONFIRMED.** The run did not finish within the time limit and the Mac then stopped answering ssh (port 22 timed out),
so section 8 is the last confirmed result and the Mac was not checked for leftover emulator/simulator processes. Re-run when the Mac is back.

## 7. Processes

All builds and tests ran in the foreground and finished. The app was terminated and the simulator shut down
(`simctl shutdown all`, Simulator app quit; 0 booted devices). The temp `flutter create` folder was deleted. On this
server, only the staging API was restarted, and it stays up.
