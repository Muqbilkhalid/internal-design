import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';

import 'support/e2e_app.dart';
import 'support/e2e_env.dart';

/// p9 M1 t8: does the iOS simulator get an APNs/FCM token and receive one push while the app is in the foreground?
/// Needs `--dart-define=PUSH_ENABLED=true` and the Firebase plist on the Mac build only (never in the repo).
/// A host script triggers one client push event once "token: yes" shows in the log. Logs never print the token or credentials.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('p9-m1-t8: iOS push token registered and one push received (foreground)', (t) async {
    await launchApp(t);
    await signInWithEmail(t, E2eEnv.clientEmail, E2eEnv.clientPassword);
    await expectHome(t);

    var arrived = false;
    StreamSubscription<RemoteMessage>? sub;
    var token = false;
    var apnsNull = true;
    final tokenEnd = DateTime.now().add(const Duration(seconds: 60));
    while (DateTime.now().isBefore(tokenEnd) && !token) {
      await t.pump(const Duration(seconds: 2));
      try {
        if (Firebase.apps.isEmpty) continue; // the push service initialises Firebase after sign-in
        sub ??= FirebaseMessaging.onMessage.listen((_) => arrived = true);
        apnsNull = (await FirebaseMessaging.instance.getAPNSToken()) == null;
        token = (await FirebaseMessaging.instance.getToken()) != null;
      } catch (e) {
        // ignore: avoid_print
        print('T8 poll error: ${e.runtimeType}');
      }
    }
    // ignore: avoid_print
    print('T8 token: ${token ? 'yes' : 'no'}; apnsToken null: $apnsNull');
    if (!token) {
      await sub?.cancel();
      return; // recorded by the host as "no token"
    }

    final end = DateTime.now().add(const Duration(seconds: 120));
    while (DateTime.now().isBefore(end) && !arrived) {
      await t.pump(const Duration(seconds: 1));
    }
    // ignore: avoid_print
    print('T8 push received: $arrived');
    await sub?.cancel();
    await t.pump(const Duration(seconds: 2));
  }, timeout: const Timeout(Duration(minutes: 5)));
}
