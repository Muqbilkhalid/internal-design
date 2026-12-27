import 'dart:io';

import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:sign_in_with_apple/sign_in_with_apple.dart';

import 'support/e2e_app.dart';

/// p8 M6: the Apple button (iOS only) opens Apple's sign-in sheet without a configuration error (missing
/// entitlement = AuthorizationErrorCode.unknown / 1000). It never signs in: the sheet appearing (the app goes
/// inactive) counts as success. Run with `scripts/mobile-e2e.ps1 -Devices iphone -Suite apple_button`.
class _Lifecycle with WidgetsBindingObserver {
  final states = <AppLifecycleState>[];
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) => states.add(state);
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('Apple button opens the Apple sheet with no config error', (t) async {
    if (!Platform.isIOS) {
      // ignore: avoid_print
      print('APPLE skipped: not iOS');
      return;
    }
    expect(AppConfig.appleClientId, isNotEmpty, reason: 'APPLE_CLIENT_ID not passed');
    await launchApp(t);
    final button = byKey('external-apple');
    await pumpUntil(t, button);
    final obs = _Lifecycle();
    WidgetsBinding.instance.addObserver(obs);
    addTearDown(() => WidgetsBinding.instance.removeObserver(obs));

    await tapOn(t, button);
    final failedText = find.text(en.providerFailed);
    final end = DateTime.now().add(const Duration(seconds: 20));
    while (DateTime.now().isBefore(end) && obs.states.isEmpty && failedText.evaluate().isEmpty) {
      await t.pump(const Duration(milliseconds: 250));
    }
    for (var i = 0; i < 8; i++) {
      await t.pump(const Duration(milliseconds: 250));
    }
    final handedOff = obs.states.isNotEmpty;
    final failed = failedText.evaluate().isNotEmpty;
    // ignore: avoid_print
    print('APPLE handedOff=$handedOff lifecycle=${obs.states.map((s) => s.name).toList()} errorShown=$failed');

    if (failed) {
      // The UI hides the cause: ask the plugin again to learn the exact error code.
      try {
        await SignInWithApple.getAppleIDCredential(scopes: const [AppleIDAuthorizationScopes.email])
            .timeout(const Duration(seconds: 10));
      } catch (e) {
        // ignore: avoid_print
        print('APPLE error: ${e.toString().split('\n').first}');
      }
    }
    expect(failed, isFalse, reason: 'Apple sign-in showed the error text (config problem)');
    expect(handedOff, isTrue, reason: 'The Apple sheet never appeared');
  });
}
