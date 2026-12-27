import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_sign_in/google_sign_in.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/account_strings.dart';

import 'support/e2e_app.dart';

/// p8 M6 t29: the Google button hands off to Google without a configuration error (DEVELOPER_ERROR / code 10 /
/// missing URL scheme). It never signs in (no Google account on the emulator/simulator): "add account" or the
/// sign-in sheet counts as success. Run with `scripts/mobile-e2e.ps1 -Suite google` (Firebase files are copied at build time).
class _Lifecycle with WidgetsBindingObserver {
  final states = <AppLifecycleState>[];
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) => states.add(state);
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('t29: Google button hands off to Google with no config error', (t) async {
    expect(AppConfig.googleServerClientId, isNotEmpty, reason: 'GOOGLE_SERVER_CLIENT_ID not passed (run with -Firebase)');
    await launchApp(t);
    final button = byKey('external-google');
    await pumpUntil(t, button);
    final obs = _Lifecycle();
    WidgetsBinding.instance.addObserver(obs);
    addTearDown(() => WidgetsBinding.instance.removeObserver(obs));

    await tapOn(t, button);
    // Wait up to 20 s for the app leaving the foreground (Google took over) or the error text.
    final failedText = find.text(en.providerFailed);
    final end = DateTime.now().add(const Duration(seconds: 20));
    while (DateTime.now().isBefore(end) && obs.states.isEmpty && failedText.evaluate().isEmpty) {
      await t.pump(const Duration(milliseconds: 250));
    }
    for (var i = 0; i < 8; i++) {
      await t.pump(const Duration(milliseconds: 250));
    }
    // UAT-17: on iOS 27 with UIScene, Google's in-app Safari sheet (SafariViewService) no longer makes the app
    // inactive, so there is no lifecycle event. The sheet opening is confirmed in the device log; here a sign-in that
    // is still pending (the button's spinner) with no error text after the wait means Google took over.
    final pending = find
        .descendant(of: button, matching: find.byType(CircularProgressIndicator))
        .evaluate()
        .isNotEmpty;
    final handedOff = obs.states.isNotEmpty || (Platform.isIOS && pending);
    final failed = failedText.evaluate().isNotEmpty;
    // ignore: avoid_print
    print('T29 platform=${Platform.operatingSystem} handedOff=$handedOff pending=$pending '
        'lifecycle=${obs.states.map((s) => s.name).toList()} errorShown=$failed');

    if (failed) {
      // The UI hides the cause: ask the plugin again to learn the exact error text.
      try {
        await GoogleSignIn(
          scopes: const ['email'],
          serverClientId: AppConfig.googleServerClientId,
          clientId: AppConfig.googleIosClientId.isEmpty ? null : AppConfig.googleIosClientId,
        ).signIn().timeout(const Duration(seconds: 10));
      } catch (e) {
        // ignore: avoid_print
        print('T29 error: ${e.toString().split('\n').first}');
      }
    }
    expect(failed, isFalse, reason: 'Google sign-in showed the error text (config problem)');
    expect(handedOff, isTrue, reason: 'The app never handed off to Google (no picker / sheet appeared)');
  });
}
