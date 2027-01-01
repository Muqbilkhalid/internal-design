import 'dart:convert';
import 'dart:io';

import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';
import 'support/e2e_env.dart';

/// p11 m3 t7 (C-2 / C-3 / lock screens): the 4-digit phone code field, 3 wrong tries then "request a new code" on the
/// phone sign-in page and in the re-auth sheet, and the `account_locked` message on password sign-in (EN + AR).
/// STAGING with the DEV SMS sender only (the phone code is read from the test-support outbox).
///
/// CR-3: 3 fully failed codes in a row lock an account for 24 h. The uat client gets at most ONE failed code between
/// two successful phone sign-ins (a success resets the counter), so it can never lock. The locked-account test uses a
/// throw-away `qa-p11m3-mob-lock*` client.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  const phone = E2eEnv.clientPhone;

  TextField fieldOf(WidgetTester t, String key) =>
      t.widget<TextField>(find.descendant(of: byKey(key), matching: find.byType(TextField)));

  /// The code input (the invisible field under the boxes) is enabled.
  final codeFieldEnabled = find.byWidgetPredicate(
      (w) => w is TextField && w.enabled == true && (w.autofillHints?.contains(AutofillHints.oneTimeCode) ?? false));

  /// A 4-digit code that is not [real].
  String wrongOf(String real) => real == '0000' ? '1111' : '0000';

  bool hasFocusOn(String key) {
    final ctx = FocusManager.instance.primaryFocus?.context;
    if (ctx == null) return false;
    var found = false;
    ctx.visitAncestorElements((e) {
      if (e.widget.key == Key(key)) {
        found = true;
        return false;
      }
      return true;
    });
    return found;
  }

  Future<String> requestPhoneCode(WidgetTester t) async {
    final previous = await currentCode(phone, 'otp');
    await tapOn(t, byKey('link-mobile'));
    await pumpUntil(t, byKey('otp-mobile'));
    await enterInto(t, byKey('otp-mobile'), phone);
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, byKey('otp-code'));
    return newCode(phone, 'otp', previous);
  }

  /// Right code on the phone page: signs in and resets the failed-code counter.
  Future<void> phoneSignInSuccess(WidgetTester t) async {
    await launchApp(t);
    final code = await requestPhoneCode(t);
    await enterInto(t, byKey('otp-code'), code); // auto-submits on the last digit
    await expectHome(t);
  }

  testWidgets('C-2/C-3 phone: 4-digit field, 3 wrong codes disable the field, focus moves to Resend, Resend unlocks', (t) async {
    // The API sends no new code within 60 s of the previous one for this number (auth suite just ran).
    await Future<void>.delayed(const Duration(seconds: 65));
    await launchApp(t);
    final code = await requestPhoneCode(t);
    expect(code.length, 4, reason: 'staging sends 4-digit codes');
    expect(byKey('code-box-3'), findsOneWidget, reason: 'the boxes follow codeLength (4)');
    expect(byKey('code-box-4'), findsNothing);
    final wrong = wrongOf(code);
    for (var i = 1; i <= 3; i++) {
      // CR-6: the 4th digit submits by itself; a refused code empties the boxes again (L-1 cannot happen).
      await enterInto(t, byKey('otp-code'), wrong);
      await pumpUntil(t, find.text(i < 3 ? en.errorInvalidCode : en.errorOtpAttemptsExceeded));
    }
    // After the 3rd wrong code: field and Verify disabled, Resend enabled and focused.
    expect(fieldOf(t, 'otp-code').enabled, isFalse);
    expect(t.widget<SubmitButton>(find.byType(SubmitButton)).onPressed, isNull);
    // PM decision (p11 m3): the API keeps its 60 s resend gap after a lockout, so Resend shows a countdown and stays
    // disabled until the server would accept it (the 3 wrong tries normally take less than 60 s).
    final resendReady = find.byWidgetPredicate((w) => w is TextButton && w.key == const Key('otp-resend') && w.onPressed != null);
    final countdownText = find.textContaining(en.resendIn(99).split('99').first);
    if (resendReady.evaluate().isEmpty) {
      expect(countdownText, findsOneWidget, reason: 'Resend shows the countdown while the server would refuse');
    }
    await pumpUntil(t, resendReady, timeout: const Duration(seconds: 75));
    await t.pump(const Duration(milliseconds: 500));
    expect(hasFocusOn('otp-resend'), isTrue, reason: 'focus moved to Resend when it became enabled');
    // Resend unlocks: a new code signs in.
    final previous = await currentCode(phone, 'otp');
    await tapOn(t, byKey('otp-resend'));
    final fresh = await newCode(phone, 'otp', previous);
    // The answer has been processed once the new 60 s countdown shows (L-1: nothing clears the field after this).
    await pumpUntil(t, countdownText);
    await pumpUntil(t, codeFieldEnabled);
    expect(find.text(en.errorOtpAttemptsExceeded), findsNothing);
    // L-1: after Resend the boxes are empty (nothing looks filled) and the fresh code signs in by itself.
    expect(t.widget<TextFormField>(byKey('otp-code')).controller!.text, isEmpty);
    await enterInto(t, byKey('otp-code'), fresh);
    await expectHome(t);
    await signOutViaUi(t, en);
  }, skip: phone.isEmpty);

  testWidgets('C-3 re-auth sheet: 4-digit code, 3 wrong codes disable the field and Confirm, Send code re-enabled and focused', (t) async {
    // p14 t5: the re-auth code goes to the signed-in account's own number, so this test signs in with its own fresh
    // phone account (E2E_CLIENT_PHONE_2, pre-registered); that also keeps it away from the 5 codes/day cap of [phone].
    final phone2 = E2eEnv.clientPhone2.isEmpty ? phone : E2eEnv.clientPhone2;
    await Future<void>.delayed(const Duration(seconds: 65)); // resend cooldown of the previous test's code
    await launchApp(t);
    if (E2eEnv.clientPhone2.isEmpty) {
      await signInWithEmail(t, E2eEnv.clientEmail, E2eEnv.clientPassword);
    } else {
      final before = await currentCode(phone2, 'otp');
      await tapOn(t, byKey('link-mobile'));
      await pumpUntil(t, byKey('otp-mobile'));
      await enterInto(t, byKey('otp-mobile'), phone2);
      await tapOn(t, find.byType(SubmitButton));
      await pumpUntil(t, byKey('otp-code'));
      await enterInto(t, byKey('otp-code'), await newCode(phone2, 'otp', before));
    }
    await expectHome(t);
    // The API sends no new code within 60 s of the sign-in code for this number.
    if (E2eEnv.clientPhone2.isNotEmpty) await Future<void>.delayed(const Duration(seconds: 65));
    await openTab(t, en.tabAccount);
    await tapOn(t, byKey('account-delete'));
    await pumpUntil(t, byKey('delete-confirm'));
    await tapOn(t, byKey('delete-confirm'));
    await tapOn(t, find.widgetWithText(SubmitButton, en.deleteSubmit));
    await pumpUntil(t, find.byWidgetPredicate((w) => w.key == const Key('reauth-send-code') || w.key == const Key('reauth-mode')));
    // Accounts with a password choose between password and code; phone-only accounts see the code form directly.
    if (find.byKey(const Key('reauth-mode')).evaluate().isNotEmpty) {
      await tapOn(t, find.descendant(of: byKey('reauth-mode'), matching: find.text(en.reauthCodeTab)));
    }
    final previous = await currentCode(phone2, 'otp');
    await tapOn(t, byKey('reauth-send-code'));
    final code = await newCode(phone2, 'otp', previous);
    expect(code.length, 4);
    await pumpUntil(t, codeFieldEnabled);
    final wrong = wrongOf(code);
    for (var i = 1; i <= 3; i++) {
      await enterInto(t, byKey('reauth-code'), wrong); // the 4th digit confirms by itself
      try {
        await pumpUntil(t, find.text(i < 3 ? en.errorReauthInvalid : en.errorOtpAttemptsExceeded));
      } catch (_) {
        // Diagnostic: what is on screen instead.
        final texts = t.widgetList<Text>(find.byType(Text)).map((w) => w.data ?? w.textSpan?.toPlainText() ?? '').where((s) => s.isNotEmpty).join(' | ');
        // ignore: avoid_print
        print('DIAG try $i screen texts: $texts');
        rethrow;
      }
    }
    expect(fieldOf(t, 'reauth-code').enabled, isFalse);
    expect(t.widget<SubmitButton>(find.widgetWithText(SubmitButton, en.reauthConfirm)).onPressed, isNull);
    // PM decision: Send code shows the 60 s countdown (disabled) until the server would accept a new code.
    final sendReady = find.byWidgetPredicate((w) => w is OutlinedButton && w.key == const Key('reauth-send-code') && w.onPressed != null);
    final countdownText = find.textContaining(en.resendIn(99).split('99').first);
    if (sendReady.evaluate().isEmpty) {
      expect(countdownText, findsOneWidget, reason: 'countdown shown while the server would refuse');
    }
    await pumpUntil(t, sendReady, timeout: const Duration(seconds: 75));
    await t.pump(const Duration(milliseconds: 500));
    expect(hasFocusOn('reauth-send-code'), isTrue, reason: 'focus moved to Send code when it became enabled');
    // Send code again: the field opens. The sheet is then closed WITHOUT confirming (the account is never deleted).
    await tapOn(t, byKey('reauth-send-code'));
    await pumpUntil(t, countdownText);
    await pumpUntil(t, codeFieldEnabled);
    expect(find.text(en.errorOtpAttemptsExceeded), findsNothing);
  }, skip: phone.isEmpty);

  // A success resets the failed-code counter of the uat client (CR-3): never leave the re-auth test's failed code behind.
  testWidgets('reset: a right phone code signs in again (clears the failed-code counter)', (t) async {
    await Future<void>.delayed(const Duration(seconds: 62)); // 60 s resend cooldown of the previous code
    await phoneSignInSuccess(t);
  }, skip: phone.isEmpty);

  for (final lang in ['en', 'ar']) {
    testWidgets('p11 account_locked message on password sign-in ($lang): text, until, support email as a link', (t) async {
      final l10n = lang == 'en' ? en : ar;
      final email = await createQaClient('lock$lang', verified: false);
      await lockByEmailCodes(email);
      await launchApp(t, language: lang);
      await signInWithEmail(t, email, qaPassword);
      await pumpUntil(t, find.textContaining(l10n.accountLockedMessage), timeout: const Duration(seconds: 40));
      final shown = find.textContaining(l10n.accountLockedMessage, findRichText: true);
      expect(shown, findsWidgets);
      expect(find.textContaining(l10n.accountLockedUntil('@@').split('@@').first.trim(), findRichText: true), findsWidgets);
      expect(find.textContaining(l10n.accountLockedContact, findRichText: true), findsWidgets);
      expect(find.textContaining(ErrorMessage.emailPattern, findRichText: true), findsWidgets, reason: 'support email shown');
      // The email is a tappable mailto span.
      final hasLink = t.widgetList<RichText>(find.byType(RichText)).any((w) {
        var tap = false;
        w.text.visitChildren((s) {
          if (s is TextSpan && s.recognizer is TapGestureRecognizer) tap = true;
          return true;
        });
        return tap;
      });
      expect(hasLink, isTrue, reason: 'mailto link');
      // Still on the sign-in screen (no session).
      expect(find.byType(NavigationBar), findsNothing);
      final dir = Directionality.of(t.element(find.byType(TextFormField).first));
      expect(dir, lang == 'ar' ? TextDirection.rtl : TextDirection.ltr);
    });
  }
}

/// Locks an UNVERIFIED sign-up: 3 fully failed email codes (3 wrong tries each), a new code between them
/// (same approach as `src/web/e2e/p11/sms-settings-locks.spec.ts`).
Future<void> lockByEmailCodes(String email) async {
  final client = HttpClient();
  Future<(int, Map<String, dynamic>)> post(String path, Map<String, Object?> body) async {
    final req = await client.postUrl(Uri.parse('${E2eEnv.apiBaseUrl}$path'));
    req.headers.contentType = ContentType.json;
    req.write(jsonEncode(body));
    final res = await req.close();
    final text = await res.transform(utf8.decoder).join();
    Map<String, dynamic> json = {};
    try {
      json = (jsonDecode(text) as Map).cast<String, dynamic>();
    } catch (_) {}
    return (res.statusCode, json);
  }

  try {
    for (var round = 0; round < 3; round++) {
      if (round > 0) {
        final prev = await currentCode(email, 'email');
        var sent = false;
        for (var i = 0; i < 8 && !sent; i++) {
          await post('/api/v1/auth/verify-email/resend', {'email': email});
          for (var w = 0; w < 6 && !sent; w++) {
            await Future<void>.delayed(const Duration(milliseconds: 2500));
            final c = await currentCode(email, 'email');
            sent = c != null && c != prev;
          }
          if (!sent) await Future<void>.delayed(const Duration(seconds: 12));
        }
        if (!sent) throw StateError('resend never produced a new code');
      }
      for (var tryNo = 1; tryNo <= 3; tryNo++) {
        for (var k = 0; k < 6; k++) {
          final (status, json) = await post('/api/v1/auth/verify-email', {'email': email, 'code': '000000', 'clientType': 'mobile'});
          if (status == 429) {
            await Future<void>.delayed(const Duration(seconds: 15));
            continue;
          }
          final expected = tryNo < 3 ? 422 : 400;
          if (status != expected) throw StateError('round ${round + 1} try $tryNo: status $status ${json['code']}');
          break;
        }
      }
    }
  } finally {
    client.close(force: true);
  }
}
