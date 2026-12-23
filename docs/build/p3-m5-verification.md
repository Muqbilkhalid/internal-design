# P3 M5 – Mobile: client account screens (t1, code only)

Date 2026-12-20. **Nothing was compiled or run**: there is no Flutter/Dart SDK on this server. `flutter analyze` and
`flutter test` have **not** been run; expect small compile or test fixes on the first run (see §6).

## 1. What was written (all under `src/mobile/`)

**Screens (AR + EN, RTL, `*Directional` widgets)**
- `lib/features/auth/presentation/`: `sign_in_page` (email + links), `sign_up_page`, `verify_email_page` (6-digit code, resend 60 s, "Later"), `otp_sign_in_page` (number → SMS code, "I'm new here" for a new number), `forgot_password_page` (email → token + new password), `external_sign_in_buttons` (Google/Apple + new-account sheet), `auth_widgets`, `auth_error_text`.
- `lib/features/account/presentation/`: `account_page` (profile, language, sign-in methods, link/unlink, sign-out), `delete_account_page`, `reauth_sheet` (password / SMS code / provider).
- `lib/features/account/application/language_sync.dart`: language change on device + `PATCH /me`; the shell language button uses it.
- Home shows a reminder card while the email is unverified; router redirects (`core/router/`) cover the new public routes and send an unverified new account to verify-email.

**Client and core**
- `core/auth/auth_api.dart` (login, register, verify-email + resend, OTP request/verify, external google/apple, forgot/reset, refresh, logout, me), `core/account/account_api.dart` (PATCH /me, logins, reauth, reauth/otp, link, unlink, DELETE /me with `X-Reauth-Token`).
- **Hand-written typed client (not generated)**: no SDK / build_runner here. Shapes copied from `docs/api/openapi.json` (2026-12-19) and the web `authService.ts`/`accountService.ts`. Refresh token stays in the body (`clientType: "mobile"`), secure storage and the existing interceptor are unchanged.
- `core/auth/external_providers.dart` (Google via `google_sign_in ^6.3.0`, Apple via `sign_in_with_apple ^6.1.4`, `crypto` for the nonce hash; behind an interface), `core/config/app_config.dart` (3 dart-defines), `core/validation/validators.dart`, `core/l10n/account_strings.dart` (≈150 AR/EN strings merged into the main maps), Problem Details `code` → message in `auth_error_text.dart` (`apiErrorText`).
- Language normalization: API `AR`/`EN` ⇄ app `ar`/`en` (`languageFromApi/ToApi`); after sign-in the server language replaces the device language (clients only).

**Tests (`test/`)**: `core/validation/validators_test`, `core/api/api_clients_test` (fake Dio adapter: bodies, paths, headers, errors), `core/auth/external_providers_test`, `core/auth/auth_logic_test` (new redirect cases), `features/auth/error_text_test`, `features/auth/auth_pages_test` (sign-in, sign-up, verify, OTP, forgot, Arabic RTL), `features/account/account_pages_test` (profile, language, link/unlink, re-auth, delete). Existing `auth_controller_test`, `test_support` updated (SharedPreferences override, account API mock, `pumpPage`).

**Other**: `pubspec.yaml` (3 packages), `README.md` §8b (IDs, iOS URL scheme/Info.plist, Android SHA-1, Apple capability, checklist), `assets/fonts/README.md`.

## 2. Fonts: not bundled (open)
Flutter mobile needs TTF/OTF; `src/web` has only woff/woff2 (`node_modules/@fontsource`), and this run cannot copy or convert binary files. The `fonts:` block is in `pubspec.yaml` **commented out** (a missing asset breaks the build); steps in `assets/fonts/README.md`. The app uses the platform font until then.

## 3. Assumptions
1. Password policy on the client: ≥ 8 chars with a letter and a digit (server decides).
2. Terms/privacy versions `1.0` (as the web). Mobile numbers are Saudi (+966 5xxxxxxxx) only.
3. Password reset on mobile: the user pastes the token from the email (API takes `token` only, no 6-digit code); no deep link yet.
4. Existing OTP user vs new: first attempt without consent; the user turns on "I'm new here" for a new number (avoids relying on a failed verify).
5. `google_sign_in` 6.x cannot send a nonce: a random value is sent; the API checks the nonce only if the token carries one (`ExternalTokenVerifier`). Apple sends the raw nonce, token holds its SHA-256 (API accepts both).
6. Account deletion: no logout call afterwards (session already closed); tokens cleared locally.
7. Apple button iOS only; Google on both.
8. App id `sa.masar.masar_client` still to confirm.

## 4. Commands the client must run (`src/mobile`)
```
flutter pub get
flutter analyze
flutter test
flutter run --dart-define-from-file=env/dev.android.json     # Android emulator
flutter run --dart-define-from-file=env/dev.ios.json         # iOS simulator (Mac)
```
Then the checklist in `src/mobile/README.md` §8b. Record results below in §5.

## 5. Client run results
_Not run yet._

## 6. Open points / likely first-run fixes
- Code was written without a compiler; plugin signatures (`google_sign_in` 6.x, `sign_in_with_apple` 6.x) and mocktail matchers in tests may need small corrections. Report analyze/test output to the Tech Lead.
- Fonts (§2). Google/Apple IDs do not exist yet (not-configured state is the default).
- Dev outbox values (codes, reset token) are read from `%LOCALAPPDATA%\Platform\dev-outbox` on the API host.
- Reauth by provider on the Account/Delete sheets only shows for linked, configured providers.
- No `.gitignore` change needed.

## Tech Lead review

_2026-12-20, read-only review of the code (t2). Not compiled: no Flutter SDK on the server._

**Checked**
- **Contract:** endpoints and bodies in `lib/core/auth/auth_api.dart` and `lib/core/account/account_api.dart`
  match `docs/api/openapi.json`. That covers `register/email`, `login/email`, `otp/request|verify`,
  `external/{google|apple}`, `verify-email` (+ resend), `password/forgot|reset`, `refresh`, `logout`, `GET/PATCH /me`,
  `/me/logins`, `/me/reauth` (+ `/otp`), `POST|DELETE /me/logins/{provider}` and `DELETE /me`. Mobile sends
  `clientType: "mobile"`, and `X-Reauth-Token` is used on unlink and delete as the contract says (§11.5.5).
  Language is sent as `AR`/`EN` and read back normalized.
- **Client choice:** hand-written typed Dio client, accepted, because build_runner can't run here. When the contract
  changes, update the client by hand. A test per endpoint is in `test/core/api/api_clients_test.dart`.
- **Security:**
  - Refresh token in the body and in secure storage only.
  - No IDs or secrets in code: Google and Apple IDs come from `String.fromEnvironment`, with a "not configured"
    state when empty.
  - Delete account asks for re-auth, then clears local storage.
  - Sign-in answers carrying `mfaRequired` (staff accounts) are refused.
  - Problem Details `code` values map to AR/EN messages with a generic fallback.
- **l10n/RTL:** AR and EN strings exist for every new screen, and the screens use directional widgets.

**Findings**

| # | Severity | Finding | Action |
|---|---|---|---|
| TL-M5-1 | Major (open) | IBM Plex fonts are not bundled. The web app has only woff/woff2 files and Flutter needs TTF/OTF. | Add the TTF files from IBM's `plex` release to `assets/fonts/` and uncomment `fonts:` in `pubspec.yaml` (§2). Do this on the client's Mac or in a later run. It does not block the screens. |
| TL-M5-2 | Minor | After an account is deleted, the device's Google sign-in session is not signed out. | Call `google.signOut()` in `clearLocalSession` in B2. |
| TL-M5-3 | Minor | Password reset on mobile needs the email token pasted in by hand (no deep link). | Accepted for B1. Add an app link or 6-digit reset code later as a change request. |
| TL-M5-4 | Risk | The code has never been compiled, so expect small fixes on the first `flutter analyze`/`test` run. | The client runs §4 and sends the output, and the Tech Lead plans a fix task. |

**Verdict:** accepted as code-only for B1 M5. It is complete against the scope, with TL-M5-1 open and the run
results (§5) still to come from the client.

