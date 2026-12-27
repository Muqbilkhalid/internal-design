import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';

/// p8 M6: FULL Google sign-in on Android `Pixel_Test` (a real Google account signed in on the emulator by the client).
/// Google's account picker is driven by `scripts/mac/google-picker-tapper.py` (started by `mobile-e2e.ps1 -Suite
/// google_signin`). Staging verifies the Google ID token; a new account answers 400 and the app shows the
/// new-account sheet (terms + privacy), then Home. Nothing personal is printed (no email, no token).
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('Google sign-in end to end: account picked, staging accepts the token, Home shown', (t) async {
    if (!Platform.isAndroid) {
      // ignore: avoid_print
      print('GOOGLE_SIGNIN skipped: Android only');
      return;
    }
    expect(AppConfig.googleServerClientId, isNotEmpty, reason: 'GOOGLE_SERVER_CLIENT_ID not passed (run with -Firebase)');
    await launchApp(t);
    await tapOn(t, byKey('external-google'));

    // Wait (up to 120 s) for: Home, the new-account sheet, or the error text.
    var sheetShown = false;
    final end = DateTime.now().add(const Duration(seconds: 120));
    while (DateTime.now().isBefore(end)) {
      await t.pump(const Duration(milliseconds: 500));
      if (find.byType(NavigationBar).evaluate().isNotEmpty) break;
      if (byKey('verify-later').evaluate().isNotEmpty) break;
      if (find.text(en.providerFailed).evaluate().isNotEmpty) fail('Google sign-in showed the error text');
      if (!sheetShown && byKey('consent-terms').evaluate().isNotEmpty) {
        sheetShown = true;
        // New account on staging: fill the name if Google gave none, accept terms + privacy, continue.
        final name = find.descendant(of: find.byType(BottomSheet), matching: find.byType(TextFormField));
        if (name.evaluate().isNotEmpty) {
          final current = (t.widget<TextFormField>(name.first).controller?.text ?? '').trim();
          if (current.length < 2) await enterInto(t, name.first, 'QA Google Test');
        }
        await tapOn(t, byKey('consent-terms'));
        await tapOn(t, byKey('consent-privacy'));
        await tapOn(t, find.descendant(of: find.byType(BottomSheet), matching: find.byType(SubmitButton)));
      }
    }
    await expectHome(t);
    // ignore: avoid_print
    print('GOOGLE_SIGNIN home=true newAccountSheet=$sheetShown');
  });
}
