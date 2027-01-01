# p14 m1 t4 – Google account chooser after sign-out (mobile, CR-6 §2 item 4)

**Result:** leaving Masar also signs out of the Google plugin (`signOut()`, never `disconnect()`), so the next Google
sign-in shows the account chooser. The account link on the server is untouched.

## Design
- `ExternalIdentityProvider.signOutExternal()` (new, in `lib/core/auth/external_providers.dart`). Google: skipped when
  not configured (no client id, tests), plugin errors are caught and logged with `debugPrint`. Apple: no-op.
- `AuthController._signOutExternal()` (`lib/core/auth/auth_controller.dart`) loops over `externalProvidersProvider`,
  swallows every error, and is called from all ways out:
  `signOut()`, `clearLocalSession()` (account deletion), `sessionExpiredProvider` (refused refresh / forced sign-out)
  and `emailNotVerifiedProvider`.
- The sign-in code keeps its own `signOut()` before `signIn()` as a second guard.

## Tests (flutter test 457/0, was 452; `flutter analyze lib test integration_test` clean, on the Mac)
- `test/core/auth/auth_controller_test.dart` group "p14 Google account chooser": sign-out, account deletion and
  session loss (both signals) each call the provider sign-out once and never disconnect; a plugin error does not
  break sign-out.
- `test/core/auth/external_providers_test.dart`: unconfigured Google / Apple `signOutExternal` is a silent no-op.
- `FakeExternalProvider` (`test/support/test_support.dart`) counts `signOutCalls`, can throw.

## Open
- Real chooser check on Pixel_Test and iPhone 17 Pro = t5 (devices).
- Session loss via the interceptor runs `signOutExternal` fire-and-forget (does not delay the redirect).
