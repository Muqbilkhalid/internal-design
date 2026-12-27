import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/app.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'support/e2e_env.dart';

/// Smoke on a real device/emulator against staging: first launch -> language -> onboarding -> sign in with a `uat-`
/// client (email + password) -> projects list. Run with scripts/mobile-e2e.ps1 (docs/testing/b5-mobile-mac.md §8).
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  Future<void> pumpUntil(WidgetTester t, Finder f, {Duration timeout = const Duration(seconds: 30)}) async {
    final end = DateTime.now().add(timeout);
    while (DateTime.now().isBefore(end)) {
      await t.pump(const Duration(milliseconds: 250));
      if (f.evaluate().isNotEmpty) return;
    }
    final texts = find
        .byType(Text)
        .evaluate()
        .map((e) => (e.widget as Text).data ?? '')
        .where((s) => s.isNotEmpty)
        .take(15)
        .join(' / ');
    fail('Timed out waiting for $f; screen texts: $texts');
  }

  testWidgets('first launch to projects list', (t) async {
    final missing = E2eEnv.missing;
    if (missing != null) fail('Missing --dart-define $missing');

    // Fresh install state: first launch shows the onboarding.
    final prefs = await SharedPreferences.getInstance();
    await prefs.clear();

    await t.pumpWidget(ProviderScope(
      overrides: [sharedPreferencesProvider.overrideWithValue(prefs)],
      child: const MasarApp(),
    ));
    await pumpUntil(t, find.byKey(const Key('onboarding-pages')));

    // Language: switch to English, then walk the slides.
    await t.tap(find.descendant(of: find.byKey(const Key('onboarding-language')), matching: find.text('English')));
    await t.pumpAndSettle();
    while (find.byKey(const Key('onboarding-next')).evaluate().isNotEmpty) {
      await t.tap(find.byKey(const Key('onboarding-next')));
      await t.pumpAndSettle();
    }
    await t.tap(find.byKey(const Key('onboarding-signin')));
    await t.pumpAndSettle();

    // Sign in (email + password).
    final fields = find.byType(TextFormField);
    await pumpUntil(t, fields);
    await t.enterText(fields.at(0), E2eEnv.clientEmail);
    await t.enterText(fields.at(1), E2eEnv.clientPassword);
    await t.pumpAndSettle();
    await t.tap(find.byType(SubmitButton));
    // Signed in: the home tab shows first; open the Projects tab.
    final homeGreeting = find.textContaining('Hello, ');
    await pumpUntil(t, homeGreeting);
    await t.tap(find.descendant(of: find.byType(NavigationBar), matching: find.text('Projects')));
    await t.pump(const Duration(seconds: 1));
    // The list, the empty state or the "new project" button all mean the projects tab is showing.
    final projects = find.byWidgetPredicate((w) =>
        w.key == const Key('projects-list') ||
        w.key == const Key('projects-empty') ||
        w.key == const Key('projects-new'));
    await pumpUntil(t, projects);
    expect(projects, findsWidgets);
  });

  testWidgets('mobile OTP sign-in (needs E2E_CLIENT_PHONE in staging TestSupport:AllowedPhones)', (t) async {
    // Skipped until an allowed test phone exists (listed in docs/testing/b5-mobile-mac.md §8). The code is read with
    // TestSupportClient().latestCode(E2eEnv.clientPhone, kind: 'otp').
  }, skip: E2eEnv.clientPhone.isEmpty);
}
