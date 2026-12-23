import 'dart:ui' show Locale;

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';

final languageSyncProvider = Provider<LanguageSync>(LanguageSync.new);

/// Changes the app language on the device and, when signed in, in the account (`PATCH /me`, FR-11).
/// The device changes first (the UI flips at once); a failed server save leaves the device language as chosen and
/// reports `false` so the screen can say so. The API stores `AR` / `EN`; `languageToApi` normalizes.
class LanguageSync {
  LanguageSync(this._ref);

  final Ref _ref;

  /// Returns true when there was nothing to save (signed out) or the server saved it.
  Future<bool> change(String languageCode) async {
    await _ref.read(localeControllerProvider.notifier).setLocale(Locale(languageCode));
    final prefs = _ref.read(sharedPreferencesProvider);
    final auth = _ref.read(authControllerProvider);
    if (auth is! AuthSignedIn) {
      // Signed out (onboarding, sign-in screen): remember it; AuthController pushes it after sign-in.
      await prefs.setString(pendingLanguageKey, languageCode);
      return true;
    }
    if (auth.me.languageCode == languageCode) {
      await prefs.remove(pendingLanguageKey);
      return true;
    }
    try {
      final me = await _ref.read(accountApiProvider).updateProfile(
            fullName: auth.me.fullName,
            languageCode: languageCode,
          );
      _ref.read(authControllerProvider.notifier).updateMe(me);
      await prefs.remove(pendingLanguageKey);
      return true;
    } on ApiException {
      // Not saved: retried on the next start (AuthController).
      await prefs.setString(pendingLanguageKey, languageCode);
      return false;
    }
  }

  /// Switches to the other language (the shell's quick switch).
  Future<bool> toggle() => change(
        _ref.read(localeControllerProvider).languageCode == 'ar' ? 'en' : 'ar',
      );
}
