import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';

/// p8 M6: FULL Sign in with Apple on the iPhone 17 Pro simulator (iOS 27.3, Apple ID signed in under `ci-agent`).
/// Apple's sheet is system UI: Flutter can't tap it, and ssh has no UI-automation rights on the Mac, so a PERSON taps
/// "Continue" (and enters the Apple ID password if asked) while this test waits up to 4 minutes. Staging verifies the
/// Apple ID token; a new account answers 400 and the app shows the new-account sheet (filled here), then Home.
/// Run: `scripts/mobile-e2e.ps1 -Devices iphone -Suite apple_signin`. Prints nothing personal.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('Apple sign-in end to end: sheet confirmed, staging accepts the token, Home shown', (t) async {
    if (!Platform.isIOS) {
      // ignore: avoid_print
      print('APPLE_SIGNIN skipped: iOS only');
      return;
    }
    expect(AppConfig.appleClientId, isNotEmpty, reason: 'APPLE_CLIENT_ID not passed');
    await launchApp(t);
    await tapOn(t, byKey('external-apple'));
    // ignore: avoid_print
    print('APPLE_SIGNIN waiting for a person to confirm the Apple sheet on the simulator');

    var sheetShown = false;
    final end = DateTime.now().add(const Duration(minutes: 4));
    while (DateTime.now().isBefore(end)) {
      await t.pump(const Duration(milliseconds: 500));
      if (find.byType(NavigationBar).evaluate().isNotEmpty) break;
      if (byKey('verify-later').evaluate().isNotEmpty) break;
      if (find.text(en.providerFailed).evaluate().isNotEmpty) fail('Apple sign-in showed the error text');
      if (!sheetShown && byKey('consent-terms').evaluate().isNotEmpty) {
        sheetShown = true;
        // Apple may share no name: fill one if empty, accept terms + privacy, continue.
        final name = find.descendant(of: find.byType(BottomSheet), matching: find.byType(TextFormField));
        if (name.evaluate().isNotEmpty) {
          final current = (t.widget<TextFormField>(name.first).controller?.text ?? '').trim();
          if (current.length < 2) await enterInto(t, name.first, 'QA Apple Test');
        }
        await tapOn(t, byKey('consent-terms'));
        await tapOn(t, byKey('consent-privacy'));
        await tapOn(t, find.descendant(of: find.byType(BottomSheet), matching: find.byType(SubmitButton)));
      }
    }
    await expectHome(t);
    // ignore: avoid_print
    print('APPLE_SIGNIN home=true newAccountSheet=$sheetShown');
  });
}
