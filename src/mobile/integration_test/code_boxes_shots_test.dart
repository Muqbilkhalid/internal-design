import 'dart:convert';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';
import 'support/e2e_env.dart';

/// p14 t5: screenshots of the code boxes (4 boxes on the phone page, 6 on the email page), English and Arabic.
/// The PNG is printed as base64 lines `SHOT <name> <i>/<n> <data>`; `scripts/mac/..` is not needed: the run log is parsed
/// on the server. Uses E2E_CLIENT_PHONE (EN) and E2E_CLIENT_PHONE_2 (AR): pre-registered fake phones, dev SMS only.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  Future<void> shot(WidgetTester t, String name) async {
    await t.pump(const Duration(milliseconds: 400));
    RenderRepaintBoundary? best;
    var bestArea = 0.0;
    for (final e in find.byType(RepaintBoundary).evaluate()) {
      final ro = e.renderObject;
      if (ro is RenderRepaintBoundary && ro.hasSize && ro.size.width * ro.size.height > bestArea) {
        best = ro;
        bestArea = ro.size.width * ro.size.height;
      }
    }
    final boundary = best!;
    final bytes = await t.runAsync(() async {
      final image = await boundary.toImage(pixelRatio: 1.5);
      final data = await image.toByteData(format: ui.ImageByteFormat.png);
      return data!.buffer.asUint8List();
    });
    final b64 = base64Encode(bytes!);
    const chunk = 900;
    final n = (b64.length / chunk).ceil();
    for (var i = 0; i < n; i++) {
      // ignore: avoid_print
      print('SHOT $name ${i + 1}/$n ${b64.substring(i * chunk, i + 1 == n ? b64.length : (i + 1) * chunk)}');
    }
  }

  for (final lang in ['en', 'ar']) {
    final phone = lang == 'en' ? E2eEnv.clientPhone : E2eEnv.clientPhone2;

    testWidgets('shots $lang: phone page, 4 boxes, 2 digits typed', (t) async {
      await launchApp(t, language: lang);
      await tapOn(t, byKey('link-mobile'));
      await pumpUntil(t, byKey('otp-mobile'));
      await enterInto(t, byKey('otp-mobile'), phone);
      await tapOn(t, find.byType(SubmitButton));
      await pumpUntil(t, byKey('otp-code'));
      expect(byKey('code-box-3'), findsOneWidget);
      await enterInto(t, byKey('otp-code'), '12');
      await shot(t, 'phone-4boxes-$lang');
    }, skip: phone.isEmpty);

    testWidgets('shots $lang: email verify page, 6 boxes, 3 digits typed', (t) async {
      await launchApp(t, language: lang);
      final email = await createQaClient('shot$lang', verified: false);
      await signInWithEmail(t, email, qaPassword);
      await pumpUntil(t, byKey('verify-code'));
      expect(byKey('code-box-5'), findsOneWidget);
      await enterInto(t, byKey('verify-code'), '123');
      await shot(t, 'email-6boxes-$lang');
    });
  }
}
