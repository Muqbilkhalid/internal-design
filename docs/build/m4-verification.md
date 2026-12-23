# M4 – Flutter client app shell: verification

Phase 2 (B0), milestone M4. Tasks: T1 skeleton and shell, T2 sign-in and Home, T3 tests and run guide.

**Status: code written, NOT compiled, analyzed, tested or run.** There is no Flutter SDK, emulator or simulator on
this server, and the client decided on 2026-12-19 that M4 is code only and that the client runs and tests it.
`flutter pub get`, `flutter analyze`, `flutter test` and `flutter run` have never been executed. M4 can only be
closed after the client's checklist (§5) passes.

## 1. What was written (all under `src/mobile`)

| Folder | Files |
|---|---|
| root | `pubspec.yaml`, `analysis_options.yaml`, `README.md` (run guide) |
| `env/` | `dev.android.example.json` (`http://10.0.2.2:5189`), `dev.ios.example.json` (`http://localhost:5189`) |
| `lib/` | `main.dart`, `app.dart` |
| `lib/core/config` | `app_config.dart` (`API_BASE_URL` via `--dart-define-from-file`) |
| `lib/core/theme` | `app_tokens.dart`, `app_theme.dart` (from `docs/design/tokens.json`, light only) |
| `lib/core/l10n` | `app_localizations.dart` (hand-written AR/EN, Western digits), `locale_controller.dart` (Riverpod, persisted in shared_preferences) |
| `lib/core/router` | `app_routes.dart`, `app_router.dart` (go_router, `StatefulShellRoute` with 5 branches, auth redirect) |
| `lib/core/api` | `api_exception.dart` (Problem Details to `ApiException`), `auth_interceptor.dart` (Accept-Language, Bearer, single-flight refresh, one retry), `api_providers.dart` (dio clients, session-expired signal) |
| `lib/core/auth` | `auth_models.dart` (`AuthTokens`, `Me`), `token_storage.dart` (interface + secure storage), `auth_api.dart`, `auth_controller.dart` (unknown / signedOut / signedIn / wrongRole) |
| `lib/features/auth/presentation` | `sign_in_page.dart`, `splash_page.dart`, `wrong_role_page.dart`, `auth_error_text.dart` |
| `lib/features/home/presentation` | `home_page.dart` (greeting, empty state, sign-out) |
| `lib/features/shell/presentation` | `shell_scaffold.dart` (5-tab bottom navigation), `coming_soon_page.dart`, `language_switch_button.dart` |
| `test/` | `app_widget_test.dart`, `core/l10n/app_localizations_test.dart`, `core/auth/auth_logic_test.dart`, `core/auth/auth_controller_test.dart`, `core/api/api_exception_test.dart`, `core/api/auth_interceptor_test.dart`, `support/test_support.dart` |

No code generation anywhere (no freezed, json_serializable, riverpod_generator, gen-l10n).
`android/` and `ios/` are not in git; the README (§2) tells the client how to generate them with
`flutter create --platforms=android,ios --org sa.masar .`.

### API contract used
`POST /api/v1/auth/login/email` (`clientType: "mobile"`), `POST /api/v1/auth/refresh`, `POST /api/v1/auth/logout`
(body `{refreshToken}`), `GET /api/v1/me`. Client role string: `Client` (compared case-insensitively). 401 on bad
credentials; Problem Details fields `code`, `traceId`, `errors` as in `docs/build/m3-verification.md` §6.

## 2. What could not be run here, and why

| Step | Why not |
|---|---|
| `flutter pub get`, `flutter analyze`, `flutter test` | No Flutter/Dart SDK on this server; client decision 2026-12-19 |
| Android emulator / iOS simulator run | No emulators; iOS needs macOS and Xcode |
| Live sign-in against the API | Needs a running app; the API side was already verified in M3 (`docs/build/m3-verification.md` §5) |
| `flutter create` (android/, ios/) | Same: left to the client |

## 3. Known risks

1. **Unverified compile.** The code has been read carefully but never built. Expect a few analyzer or type errors
   on the first run (strict casts/inference are on). They should be small; the Tech Lead sends them back to the mobile developer.
2. **Version pins not checked against pub.dev.** `go_router ^14.8.1`, `flutter_riverpod ^2.6.1`, `dio ^5.8.0`,
   `flutter_secure_storage ^9.2.4`, `shared_preferences ^2.5.3`, `intl ^0.20.2`, `flutter_lints ^5.0.0`,
   `mocktail ^1.0.4`, Dart `>=3.8.0`, Flutter `>=3.32.0`. `intl` must match what `flutter_localizations` pins: if
   `pub get` complains, follow its suggestion. Newer majors exist for some packages; upgrading is a planned task.
3. **`pubspec.lock` not generated.** The client creates it with `flutter pub get` and commits it.
4. **Fonts not bundled.** IBM Plex Sans (Arabic) is only a fallback name in the theme. Until the font files are added,
   the platform font is used (looks different from the design). A separate small task once the client confirms the font license.
5. **Platform setup is manual.** Android cleartext (debug only), INTERNET permission, `minSdk 26`, iOS ATS local
   networking and iOS 15 are described in the README §2; forgetting them gives "connection error" in the app.
6. **Widget tests depend on exact UI text** (Arabic drafts, not yet approved by the client). When labels change, update the tests.
7. **Arabic wording is a draft** until the client approves the label table (decision 2026-12-18).
8. **Language switch is local.** It does not yet update the user's `preferredLanguage` on the server.
9. **Offline at start** shows sign-in while keeping the stored tokens; the user can sign in again, and nothing else is lost.
10. Application id `sa.masar.masar_client` is an assumption (org `sa.masar`); change the org before the first store build.

## 4. Test coverage (written, not run)

| Area | Tests |
|---|---|
| Unit | Problem Details parsing (code, traceId, field errors, JSON string, bad body, network/timeout), `AuthTokens`/`Me` `fromJson`, role gate, redirect by auth state, AR/EN key parity, Western digits |
| `AuthController` | restore (no token, client, admin, 401, offline), sign-in success / 401 / wrong role / `/me` failure, sign-out (online and offline), session-expired signal |
| `AuthInterceptor` | Bearer header, two concurrent 401s cause one refresh, refresh rejected signs out once, refresh offline keeps the session, retry only once |
| Widget | Arabic default and RTL, switch to English gives LTR and back, saved locale restored, sign-in validation, 401 and network messages, successful sign-in reaches Home, 5 tabs and greeting (AR and EN), coming-soon tab, sign-out, wrong-role screen |

## 5. Client checklist

Run the setup and the manual checklist in `src/mobile/README.md`:
- **Setup:** §1–§6 (SDK, `flutter create`, dev http settings, env files, `flutter pub get`, API on :5189, test passwords).
- **Analyze and test:** `flutter analyze` and `flutter test` must pass (§4).
- **Manual checklist:** §8, on Android and iOS: sign-in, Home in AR and EN with RTL/LTR, Western digits, bad-password and offline messages, wrong role with `admin@dsr.local`, sign-out, session restore.

Results (to fill in by the client):

| Check | Android | iOS | Notes |
|---|---|---|---|
| `flutter analyze` / `flutter test` | | | |
| Sign-in to Home (AR) | | | |
| Home in EN (LTR) | | | |
| Wrong role | | | |
| Sign-out and session restore | | | |

**M4 done when** every row passes: a test client signs in and sees the Home tab in both languages on an Android
emulator and an iOS simulator.
