import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:shared_preferences/shared_preferences.dart';

const String _localeKey = 'app_locale';

/// Language code picked on the device that the account does not know yet (picked before sign-in, or the
/// `PATCH /me` failed). The last picked language wins (P3M7-1): it is pushed after sign-in / next start and
/// then removed. Not a secret: shared preferences.
const String pendingLanguageKey = 'pending_language_sync';

/// Overridden in main() with the loaded instance (and with a fake in tests).
final sharedPreferencesProvider = Provider<SharedPreferences>(
  (ref) => throw UnimplementedError('Override sharedPreferencesProvider'),
);

/// Current app locale. Arabic by default; the choice is persisted.
final localeControllerProvider = NotifierProvider<LocaleController, Locale>(
  LocaleController.new,
);

class LocaleController extends Notifier<Locale> {
  @override
  Locale build() {
    final saved = ref.read(sharedPreferencesProvider).getString(_localeKey);
    return saved == 'en' ? AppLocalizations.english : AppLocalizations.arabic;
  }

  Future<void> setLocale(Locale locale) async {
    state = locale;
    await ref
        .read(sharedPreferencesProvider)
        .setString(_localeKey, locale.languageCode);
  }

  Future<void> toggle() => setLocale(
        state.languageCode == 'ar'
            ? AppLocalizations.english
            : AppLocalizations.arabic,
      );
}
