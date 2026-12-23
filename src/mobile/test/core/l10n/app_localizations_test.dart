import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';

void main() {
  test('Arabic and English maps have the same keys', () {
    expect(
      AppLocalizations.arStrings.keys.toSet(),
      AppLocalizations.enStrings.keys.toSet(),
    );
  });

  test('no value is empty and the 2 variant-A strings and the B2 error strings exist in both languages', () {
    for (final key in [
      'onboardingCreateAccount',
      'onboardingSignIn',
      ...projectErrorKeys.values,
    ]) {
      expect(AppLocalizations.arStrings[key], isNotEmpty, reason: 'ar $key');
      expect(AppLocalizations.enStrings[key], isNotEmpty, reason: 'en $key');
    }
  });

  test('every key a typed getter reads exists in both maps (catches a typo in a getter)', () {
    // Flutter runs tests from the package root.
    final files = [
      'lib/core/l10n/account_strings.dart',
      'lib/core/l10n/onboarding_strings.dart',
      'lib/core/l10n/projects_strings.dart',
      'lib/core/l10n/projects_screen_strings.dart',
      'lib/core/l10n/delivery_strings.dart',
      'lib/core/l10n/b4_strings.dart',
    ];
    final used = RegExp(r"text\('(\w+)'\)|text\(const \[([^\]]+)\]");
    final quoted = RegExp(r"'(\w+)'");
    for (final path in files) {
      final source = File(path).readAsStringSync();
      for (final m in used.allMatches(source)) {
        final keys = m.group(1) != null ? [m.group(1)!] : quoted.allMatches(m.group(2)!).map((q) => q.group(1)!).toList();
        for (final key in keys) {
          expect(AppLocalizations.enStrings.containsKey(key), isTrue, reason: '$path: en is missing $key');
          expect(AppLocalizations.arStrings.containsKey(key), isTrue, reason: '$path: ar is missing $key');
        }
      }
    }
  });

  test('the screen strings keep their placeholders in both languages', () {
    for (final key in ['pjServicesCount', 'pjSqm', 'pjRevisions', 'pjLinkedTo', 'pjCancelLinked', 'wzStepOf', 'wzTooLarge', 'wzTypeNotAllowed', 'wzUploadFailed', 'wzFErrTooLong']) {
      final placeholders = RegExp(r'\{(\w+)\}');
      final en = placeholders.allMatches(AppLocalizations.enStrings[key]!).map((m) => m.group(1)).toSet();
      final ar = placeholders.allMatches(AppLocalizations.arStrings[key]!).map((m) => m.group(1)).toSet();
      expect(ar, en, reason: key);
      expect(en, isNotEmpty, reason: key);
    }
  });

  test('B3 delivery strings (p6 M4): same keys, none empty, placeholders kept in both languages', () {
    expect(deliveryStringsAr.keys.toSet(), deliveryStringsEn.keys.toSet());
    for (final key in deliveryStringsEn.keys) {
      expect(AppLocalizations.arStrings[key], isNotEmpty, reason: 'ar $key');
      expect(AppLocalizations.enStrings[key], isNotEmpty, reason: 'en $key');
    }
    final placeholders = RegExp(r'\{(\w+)\}');
    for (final key in ['dlRound', 'dlRevisionsLeft', 'dlStars', 'dlBatchSummary']) {
      final en = placeholders.allMatches(deliveryStringsEn[key]!).map((m) => m.group(1)).toSet();
      final ar = placeholders.allMatches(deliveryStringsAr[key]!).map((m) => m.group(1)).toSet();
      expect(ar, en, reason: key);
      expect(en, isNotEmpty, reason: key);
    }
  });

  test('the typed delivery getters fill their placeholders', () {
    final en = AppLocalizations(const Locale('en'));
    expect(en.dlRevisionsLeft(2, 3), 'Revisions left: 2 of 3');
    expect(en.dlRound(2), 'Round 2');
    expect(en.dlBatchSummary(3, 1), '3 done, 1 failed.');
    expect(en.dlStars(4), '4 of 5 stars');
    expect(AppLocalizations(const Locale('ar')).dlRevisionsLeft(0, 3), 'التعديلات المتبقية: 0 من 3');
    // A round status the app does not know is shown as sent, never a missing key.
    expect(en.dlRoundStatus('DELIVERED'), 'Waiting for your review');
    expect(en.dlRoundStatus('NEW_STATE'), 'NEW_STATE');
  });

  test('numbers use Western digits in Arabic', () {
    final l10n = AppLocalizations(const Locale('ar'));
    expect(l10n.formatNumber(12500), '12,500');
  });

  test('tab labels follow the locale', () {
    expect(AppLocalizations(const Locale('ar')).tabHome, 'الرئيسية');
    expect(AppLocalizations(const Locale('en')).tabHome, 'Home');
  });
}
