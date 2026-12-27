import 'package:flutter/foundation.dart' show kReleaseMode;

/// Build-time configuration, set with `--dart-define-from-file=env/<env>.json`.
abstract final class AppConfig {
  /// API base URL without a trailing slash, e.g. `http://10.0.2.2:5189` (Android emulator).
  static const String apiBaseUrl = String.fromEnvironment(
    'API_BASE_URL',
    defaultValue: 'http://localhost:5189',
  );

  /// Google OAuth **Web** client ID (the audience the API accepts: `Identity:GoogleClientIds`). Passed to
  /// google_sign_in as `serverClientId` so the ID token is issued for the API. Empty = Google sign-in "not configured".
  static const String googleServerClientId =
      String.fromEnvironment('GOOGLE_SERVER_CLIENT_ID');

  /// Google OAuth **iOS** client ID (needed on iOS only; also set in Info.plist, see README). Optional on Android.
  static const String googleIosClientId =
      String.fromEnvironment('GOOGLE_IOS_CLIENT_ID');

  /// Apple: the app's bundle id (the audience of the native Apple ID token, `Identity:AppleClientIds`).
  /// Empty = Apple sign-in "not configured". Apple sign-in is offered on iOS only.
  static const String appleClientId = String.fromEnvironment('APPLE_CLIENT_ID');

  /// p7 M5: push notifications through Firebase. **Off by default**: no Firebase project exists yet and no
  /// `google-services.json` / `GoogleService-Info.plist` is committed. Turn on with `--dart-define=PUSH_ENABLED=true`
  /// only after the client's Firebase project is wired (README "Push notifications").
  static const bool pushEnabled = bool.fromEnvironment('PUSH_ENABLED');

  /// Release builds talk to the API over https only. Debug and profile builds may use plain http (the staging test
  /// build reaches the server over Tailscale). Called first thing in `main()`; throws a clear error otherwise.
  static void assertSecureForBuild({String url = apiBaseUrl, bool release = kReleaseMode}) {
    if (release && !url.toLowerCase().startsWith('https://')) {
      throw StateError(
        'API_BASE_URL must start with https:// in a release build (got "$url"). '
        'Plain http is only allowed in debug and profile builds. '
        'Fix the --dart-define-from-file file used for this build.',
      );
    }
  }

  /// Sent with the device token (`POST /me/devices` `appVersion`). Set `--dart-define=APP_VERSION=0.1.0+1` in builds.
  static const String appVersion = String.fromEnvironment('APP_VERSION', defaultValue: '0.1.0');
}
