import 'dart:convert';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:google_sign_in/google_sign_in.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:sign_in_with_apple/sign_in_with_apple.dart';

/// Provider ids exactly as the API route and `LinkedLogin.provider` use them.
abstract final class Providers {
  static const String google = 'google';
  static const String apple = 'apple';
  static const List<String> all = [google, apple];
}

/// What a provider gives back: an ID token for the API and the nonce that goes with it.
class ExternalCredential {
  const ExternalCredential({
    required this.provider,
    required this.idToken,
    required this.nonce,
    this.fullName,
  });

  final String provider;
  final String idToken;

  /// The raw nonce (the API accepts the raw value or its SHA-256 hex, as Apple embeds the hash).
  final String nonce;

  /// Name from Apple on the first authorization only (may be null).
  final String? fullName;
}

enum ExternalFailure { notConfigured, noToken, failed }

class ExternalSignInException implements Exception {
  const ExternalSignInException(this.failure);
  final ExternalFailure failure;

  @override
  String toString() => 'ExternalSignInException($failure)';
}

/// One identity provider behind an interface, so screens and tests don't touch the plugins.
abstract interface class ExternalIdentityProvider {
  String get id;

  /// False when the dart-define IDs are empty (or the platform can't do it): the UI shows "not configured".
  bool get isConfigured;

  /// Whether the button is shown at all on this platform (Apple: iOS only).
  bool get isSupportedOnPlatform;

  /// Opens the provider's sign-in. Returns null when the user cancels. Throws [ExternalSignInException].
  Future<ExternalCredential?> authenticate();

  /// p14 (CR-6): forget the provider's cached account on this device when the user leaves Masar, so the next
  /// sign-in shows the account chooser. Never disconnects (the server-side link stays). Never throws.
  Future<void> signOutExternal();
}

/// 32 random bytes as URL-safe base64 without padding.
String generateNonce([Random? random]) {
  final rng = random ?? Random.secure();
  final bytes = List<int>.generate(32, (_) => rng.nextInt(256));
  return base64UrlEncode(bytes).replaceAll('=', '');
}

/// SHA-256 as lower-case hex (what Apple expects in the `nonce` it embeds in the token).
String sha256Hex(String input) => sha256.convert(utf8.encode(input)).toString();

class GoogleIdentityProvider implements ExternalIdentityProvider {
  GoogleIdentityProvider({
    this.serverClientId = AppConfig.googleServerClientId,
    this.iosClientId = AppConfig.googleIosClientId,
  });

  final String serverClientId;
  final String iosClientId;

  @override
  String get id => Providers.google;

  @override
  bool get isConfigured => serverClientId.isNotEmpty;

  @override
  bool get isSupportedOnPlatform => true;

  GoogleSignIn _plugin() => GoogleSignIn(
        scopes: const ['email'],
        serverClientId: serverClientId,
        clientId: iosClientId.isEmpty ? null : iosClientId,
      );

  @override
  Future<void> signOutExternal() async {
    if (!isConfigured) return;
    try {
      await _plugin().signOut(); // NOT disconnect(): the account link on the server stays
    } catch (e) {
      debugPrint('Google signOut failed (ignored): $e');
    }
  }

  @override
  Future<ExternalCredential?> authenticate() async {
    if (!isConfigured) {
      throw const ExternalSignInException(ExternalFailure.notConfigured);
    }
    final google = _plugin();
    try {
      // Sign out first so the account chooser always shows (a client may own several Google accounts).
      await google.signOut();
      final account = await google.signIn();
      if (account == null) return null; // cancelled
      final auth = await account.authentication;
      final idToken = auth.idToken;
      if (idToken == null || idToken.isEmpty) {
        throw const ExternalSignInException(ExternalFailure.noToken);
      }
      // google_sign_in 6.x cannot set a nonce, so the Google token has no nonce claim. The API compares the nonce
      // whenever the request sends one (UAT-15: a random value here made every real Google sign-in fail with
      // "nonce mismatch"), so Google sends an EMPTY nonce = no comparison. Apple keeps its required nonce.
      return ExternalCredential(
        provider: id,
        idToken: idToken,
        nonce: '',
        fullName: account.displayName,
      );
    } on ExternalSignInException {
      rethrow;
    } catch (_) {
      throw const ExternalSignInException(ExternalFailure.failed);
    }
  }
}

class AppleIdentityProvider implements ExternalIdentityProvider {
  AppleIdentityProvider({this.clientId = AppConfig.appleClientId});

  final String clientId;

  @override
  String get id => Providers.apple;

  @override
  bool get isConfigured => clientId.isNotEmpty;

  @override
  bool get isSupportedOnPlatform => defaultTargetPlatform == TargetPlatform.iOS;

  @override
  Future<void> signOutExternal() async {} // Apple keeps no account cache in the app

  @override
  Future<ExternalCredential?> authenticate() async {
    if (!isConfigured) {
      throw const ExternalSignInException(ExternalFailure.notConfigured);
    }
    final rawNonce = generateNonce();
    try {
      final credential = await SignInWithApple.getAppleIDCredential(
        scopes: const [
          AppleIDAuthorizationScopes.email,
          AppleIDAuthorizationScopes.fullName,
        ],
        nonce: sha256Hex(rawNonce),
      );
      final idToken = credential.identityToken;
      if (idToken == null || idToken.isEmpty) {
        throw const ExternalSignInException(ExternalFailure.noToken);
      }
      final name = [credential.givenName, credential.familyName]
          .whereType<String>()
          .where((s) => s.trim().isNotEmpty)
          .join(' ');
      return ExternalCredential(
        provider: id,
        idToken: idToken,
        nonce: rawNonce,
        fullName: name.isEmpty ? null : name,
      );
    } on SignInWithAppleAuthorizationException catch (e) {
      if (e.code == AuthorizationErrorCode.canceled) return null;
      throw const ExternalSignInException(ExternalFailure.failed);
    } on ExternalSignInException {
      rethrow;
    } catch (_) {
      throw const ExternalSignInException(ExternalFailure.failed);
    }
  }
}
