import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';
import 'support/e2e_env.dart';

/// TEMPORARY diagnostic for L-1 (typed code gone after Resend). Delete after the diagnosis.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();
  const phone = E2eEnv.clientPhone;

  String txt(WidgetTester t) => t.widget<TextFormField>(byKey('otp-code')).controller!.text;
  String focus() => '${FocusManager.instance.primaryFocus?.debugLabel}/${FocusManager.instance.primaryFocus?.context?.widget.runtimeType}';

  testWidgets('L-1 diag', (t) async {
    final log = <String>[];
    await Future<void>.delayed(const Duration(seconds: 65));
    await launchApp(t);
    var previous = await currentCode(phone, 'otp');
    await tapOn(t, byKey('link-mobile'));
    await pumpUntil(t, byKey('otp-mobile'));
    await enterInto(t, byKey('otp-mobile'), phone);
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, byKey('otp-code'));
    final code = await newCode(phone, 'otp', previous);
    final wrong = code == '0000' ? '1111' : '0000';
    for (var i = 1; i <= 3; i++) {
      await enterInto(t, byKey('otp-code'), wrong);
      await tapOn(t, find.byType(SubmitButton));
      await t.pump(const Duration(seconds: 2));
    }
    log.add('after lockout: text="${txt(t)}" enabled=${t.widget<TextField>(find.descendant(of: byKey('otp-code'), matching: find.byType(TextField))).enabled}');
    final ready = find.byWidgetPredicate((w) => w is TextButton && w.key == const Key('otp-resend') && w.onPressed != null);
    await pumpUntil(t, ready, timeout: const Duration(seconds: 75));
    previous = await currentCode(phone, 'otp');
    await tapOn(t, byKey('otp-resend'));
    final fresh = await newCode(phone, 'otp', previous);
    await pumpUntil(t, find.textContaining('Resend in'));
    await pumpUntil(t, find.byWidgetPredicate((w) => w is TextField && w.enabled == true && w.maxLength == 4));
    log.add('before type: text="${txt(t)}" focus=${focus()} fresh=$fresh');
    await enterInto(t, byKey('otp-code'), fresh);
    for (var i = 0; i < 8; i++) {
      log.add('t+${i * 250}ms: text="${txt(t)}" focus=${focus()}');
      await t.pump(const Duration(milliseconds: 250));
    }
    // Try once more.
    await t.enterText(find.descendant(of: byKey('otp-code'), matching: find.byType(EditableText)), fresh);
    await t.pump(const Duration(milliseconds: 300));
    log.add('second enterText: text="${txt(t)}" focus=${focus()}');
    expect(log.join(' | '), 'x');
  }, skip: phone.isEmpty);
}
