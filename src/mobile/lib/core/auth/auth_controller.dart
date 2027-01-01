import 'dart:async';
import 'dart:ui' show Locale;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/features/notifications/application/pending_link.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';

sealed class AuthState {
  const AuthState();
}

/// Session restore in progress (splash).
final class AuthUnknown extends AuthState {
  const AuthUnknown();
}

final class AuthSignedOut extends AuthState {
  const AuthSignedOut({this.unverifiedEmail});

  /// p8 M7: set when a token refresh was refused with 403 `email_not_verified`: the router opens the code screen
  /// for this email. Null = plain sign-out.
  final String? unverifiedEmail;
}

/// Last signed-in client email (not a secret), kept so a refresh refused for an unverified email knows whom to ask.
const String lastSessionEmailKey = 'last_session_email';

final class AuthSignedIn extends AuthState {
  const AuthSignedIn(this.me);
  final Me me;
}

/// Signed in, but the account has no Client role (freelancer / admin): the app is for clients only.
final class AuthWrongRole extends AuthState {
  const AuthWrongRole(this.me);
  final Me me;
}

final authControllerProvider = NotifierProvider<AuthController, AuthState>(
  AuthController.new,
);

class AuthController extends Notifier<AuthState> {
  @override
  AuthState build() {
    ref.listen<int>(sessionExpiredProvider, (_, __) {
      unawaited(_signOutExternal());
      state = const AuthSignedOut();
    });
    ref.listen<int>(emailNotVerifiedProvider, (_, __) {
      unawaited(_signOutExternal());
      final current = state;
      final email = current is AuthSignedIn
          ? current.me.email
          : ref.read(sharedPreferencesProvider).getString(lastSessionEmailKey);
      // Unknown email: the plain sign-out (the sign-in page then meets the 403 itself).
      state = AuthSignedOut(unverifiedEmail: (email ?? '').isEmpty ? null : email);
    });
    Future<void>.microtask(_restore);
    return const AuthUnknown();
  }

  /// Stored tokens -> `/me` (the interceptor refreshes an expired access token).
  Future<void> _restore() async {
    final storage = ref.read(tokenStorageProvider);
    if (await storage.readRefreshToken() == null) {
      state = const AuthSignedOut();
      return;
    }
    try {
      final me = await ref.read(authApiProvider).me();
      state = _gate(me);
      // A language the account does not know yet (failed save, picked before sign-in): retry now.
      await _pushPendingLanguage(me);
    } on ApiException catch (e) {
      // Offline at start: keep the tokens and show sign-in; a rejected session is already cleared.
      if (e.status == 401) await storage.clear();
      // The interceptor may already have moved to "signed out, verify this email" (403 email_not_verified).
      if (state is! AuthSignedOut) state = const AuthSignedOut();
    }
  }

  /// Signs in with email and password. Throws [ApiException]; the screen shows the localized message.
  Future<void> signIn(String email, String password) async =>
      startSession(await ref.read(authApiProvider).login(email, password));

  /// Stores the tokens of any sign-in (email, register, OTP, Google, Apple), loads `/me` and opens the session.
  /// The server language replaces the device language (the server is the truth, FR-11). If `/me` fails the
  /// tokens are removed again and the error is rethrown.
  Future<void> startSession(AuthTokens tokens) async {
    final storage = ref.read(tokenStorageProvider);
    await storage.save(tokens);
    try {
      final me = await ref.read(authApiProvider).me();
      state = _gate(me);
      // The language picked last wins (P3M7-1): a pending device choice is saved to the account;
      // without one, the server language replaces the device language.
      if (!await _pushPendingLanguage(me)) await _applyServerLanguage(me);
    } on ApiException {
      await storage.clear();
      rethrow;
    }
  }

  /// Reloads the profile (after the email is verified, for example).
  Future<void> refreshMe() async {
    final me = await ref.read(authApiProvider).me();
    state = _gate(me);
  }

  /// Puts a profile returned by `PATCH /me` into the state without another request.
  void updateMe(Me me) => state = _gate(me);

  /// Local sign-out without calling the server: after account deletion the session is already gone.
  Future<void> clearLocalSession() async {
    final prefs = ref.read(sharedPreferencesProvider);
    await ref.read(tokenStorageProvider).clear();
    await ref.read(pendingLinkStoreProvider).forgetUser(); // the account is gone: nothing to open for it
    unawaited(prefs.remove(lastSessionEmailKey));
    await _signOutExternal();
    state = const AuthSignedOut();
  }

  /// p14 (CR-6): every way out of the session also signs out of the identity providers' device cache (never
  /// disconnect), so the next Google sign-in shows the account chooser. Never throws, never blocks.
  Future<void> _signOutExternal() async {
    try {
      final providers = ref.read(externalProvidersProvider);
      for (final p in providers.values) {
        try {
          await p.signOutExternal();
        } catch (_) {}
      }
    } catch (_) {}
  }

  /// Leaves the forced code screen (the user chose "back to sign in").
  void dismissUnverified() => state = const AuthSignedOut();

  /// Saves a pending device language with `PATCH /me {preferredLanguage}`. Returns true when a pending language
  /// existed (so the device language stays, even if the save failed: it is retried on the next start).
  /// Never throws and never blocks sign-in.
  Future<bool> _pushPendingLanguage(Me me) async {
    if (!me.isClient) return false;
    final prefs = ref.read(sharedPreferencesProvider);
    final pending = prefs.getString(pendingLanguageKey);
    if (pending == null) return false;
    if (pending == me.languageCode) {
      await prefs.remove(pendingLanguageKey);
      return true;
    }
    try {
      final updated = await ref
          .read(accountApiProvider)
          .updateProfile(fullName: me.fullName, languageCode: pending);
      await prefs.remove(pendingLanguageKey);
      state = _gate(updated);
    } on ApiException {
      // Keep the key: retried at the next start.
    }
    return true;
  }

  Future<void> _applyServerLanguage(Me me) async {
    if (!me.isClient) return;
    final locale = ref.read(localeControllerProvider);
    if (me.languageCode != locale.languageCode) {
      await ref
          .read(localeControllerProvider.notifier)
          .setLocale(Locale(me.languageCode));
    }
  }

  /// Revokes the refresh token on the server (best effort), clears storage and goes to sign-in.
  Future<void> signOut() async {
    final prefs = ref.read(sharedPreferencesProvider); // read before any await (the container may be gone later)
    // p7 M5 (decision 2026-12-22): delete the push token while the session is still valid. A no-op when push is off.
    try {
      await ref.read(pushServiceProvider).unregister();
    } catch (_) {
      // Push must never block a sign-out.
    }
    final storage = ref.read(tokenStorageProvider);
    final refreshToken = await storage.readRefreshToken();
    if (refreshToken != null) {
      try {
        await ref.read(authApiProvider).logout(refreshToken);
      } on ApiException {
        // Offline: still sign out locally.
      }
    }
    await storage.clear();
    unawaited(prefs.remove(lastSessionEmailKey));
    await _signOutExternal();
    state = const AuthSignedOut();
  }

  AuthState _gate(Me me) {
    if (me.isClient) {
      final email = me.email;
      if (email != null && email.isNotEmpty) {
        unawaited(ref.read(sharedPreferencesProvider).setString(lastSessionEmailKey, email));
      }
      // p7 M7: remember who is signed in, so a push tap made later while signed out can be tied to this account.
      unawaited(ref.read(pendingLinkStoreProvider).rememberUser(me.id));
      return AuthSignedIn(me);
    }
    return AuthWrongRole(me);
  }
}
