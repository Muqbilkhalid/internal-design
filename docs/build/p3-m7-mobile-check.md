# P3 M7 t3 – Mobile check: mfa/send token and sign-up 409

Date 2026-12-20. Code only: `flutter analyze` and `flutter test` were **not run** (no Flutter SDK on this server).
Root: `src/mobile/`.

## 1. `POST /auth/mfa/send` returns a new token
- Searched `lib/` and `test/` for `mfa/send`, `mfa/verify`, `mfaToken`: **the client app never calls either endpoint**.
  The admin second factor is web only.
- `lib/core/auth/auth_api.dart:160-166`: a sign-in body with `mfaRequired` (an admin account) is rejected with
  `mfa_not_supported`; the `mfaToken` is not read or stored. Message: `errorMfaNotSupported`
  (`lib/core/l10n/account_strings.dart`). Test: `test/core/api/api_clients_test.dart:73`.
- `lib/core/auth/auth_models.dart:146`: the doc comment mentions "the mfa send call", but the model is used only for
  `/auth/otp/request` (`auth_api.dart:76`). No code change needed.
- Result: **nothing to fix.** The new-token rule is for the web app (admin 2FA); if the mobile app ever supports it,
  it must replace its stored token with each `/auth/mfa/send` response, including after a resend.

## 2. Sign-up 409 `email_already_registered`
- `lib/features/auth/presentation/auth_error_text.dart:14-19` mapped `identity_in_use` (422), `email_already_registered`
  and `mobile_already_registered` to one text, "These details can't be used…" (neutral wording of the old 422).
  Sign-up (`auth_api.dart` register) has no status-specific branch, so the 409 was handled only by that code map.
- **Changed:**
  - `auth_error_text.dart:14-18`: `email_already_registered` -> `errorEmailInUse`; `identity_in_use` and
    `mobile_already_registered` -> new `errorIdentityInUse` (kept for 422 on social-login linking; no sign-up path uses it).
  - `lib/core/l10n/account_strings.dart`: `errorEmailInUse` is now "This email is already registered. Try signing in." /
    «هذا البريد الإلكتروني مستخدم بالفعل. جرّب تسجيل الدخول.»; new getter and AR/EN text `errorIdentityInUse` (the old wording).
- **Tests:** `test/features/auth/auth_pages_test.dart:299-319` now throws 409 `email_already_registered` and expects the
  new text; `test/features/auth/error_text_test.dart:17` expects `identity_in_use` -> `errorIdentityInUse`.

## 3. Files
Changed: `lib/features/auth/presentation/auth_error_text.dart`, `lib/core/l10n/account_strings.dart`,
`test/features/auth/auth_pages_test.dart`, `test/features/auth/error_text_test.dart`.
Checked only: `lib/core/auth/auth_api.dart`, `lib/core/auth/auth_models.dart`, `test/core/api/api_clients_test.dart`.

## 4. Open
- Run `flutter analyze` and `flutter test` on the client's MacBook (`src/mobile/README.md` §8).
- The Arabic text is a team draft; the client approves the Arabic labels.
