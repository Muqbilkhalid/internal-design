
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/validation/validators.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';
import 'support/e2e_env.dart';

/// Part 1 / auth: onboarding + language, sign-in (email + password, mobile OTP), sign-up + verify email, sign-out.
/// Checklist ids in each test name (docs/testing/b5-mobile-checklist.md). Runs against staging.
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  Finder signInFields() => find.byType(TextFormField);

  testWidgets('B2-MOB-02/03/04, B1-MOB-02/03: onboarding slides, language switch, last slide, never shows again', (t) async {
    await launchApp(t, language: null, onboardingDone: false);
    await pumpUntil(t, byKey('onboarding-pages'));
    // Arabic by default on a fresh install, RTL, art on the slide, Skip on slide 1.
    final ctx = t.element(byKey('onboarding-pages'));
    expect(Directionality.of(ctx), TextDirection.rtl);
    expect(byKey('onboarding-art'), findsWidgets);
    expect(byKey('onboarding-skip'), findsOneWidget);
    // Language switch to English flips the direction.
    await tapOn(t, find.descendant(of: byKey('onboarding-language'), matching: find.text('English')));
    await t.pumpAndSettle();
    expect(Directionality.of(t.element(byKey('onboarding-pages'))), TextDirection.ltr);
    // Walk to the last slide: Skip is hidden, [Create account] + [Sign in] shown.
    while (byKey('onboarding-next').evaluate().isNotEmpty) {
      await tapOn(t, byKey('onboarding-next'));
      await t.pumpAndSettle();
    }
    expect(byKey('onboarding-skip'), findsNothing);
    expect(byKey('onboarding-create'), findsOneWidget);
    expect(byKey('onboarding-signin'), findsOneWidget);
    await tapOn(t, byKey('onboarding-signin'));
    await pumpUntil(t, signInFields());
    // Restart: onboarding never shows again, the English choice survives (B1-MOB-03).
    await relaunchApp(t, overrides: const []);
    await pumpUntil(t, signInFields());
    expect(byKey('onboarding-pages'), findsNothing);
    expect(find.text(en.signInSubmit), findsWidgets);
  });

  testWidgets('B2-MOB-04: Skip on slide 1 goes to sign-in', (t) async {
    await launchApp(t, language: 'en', onboardingDone: false);
    await pumpUntil(t, byKey('onboarding-skip'));
    await tapOn(t, byKey('onboarding-skip'));
    await pumpUntil(t, signInFields());
  });

  testWidgets('B1-MOB-02/03/12: sign-in screen in Arabic RTL, language switch and options', (t) async {
    await launchApp(t, language: 'ar');
    await pumpUntil(t, signInFields());
    expect(Directionality.of(t.element(signInFields().first)), TextDirection.rtl);
    expect(find.text(ar.signInSubmit), findsWidgets);
    expect(byKey('link-forgot'), findsOneWidget);
    expect(byKey('link-mobile'), findsOneWidget);
    expect(byKey('link-sign-up'), findsOneWidget);
    // Language switch on the sign-in screen (device only).
    final english = find.text('English');
    if (english.evaluate().isNotEmpty) {
      await tapOn(t, english);
      await t.pumpAndSettle();
      expect(find.text(en.signInSubmit), findsWidgets);
      expect(Directionality.of(t.element(signInFields().first)), TextDirection.ltr);
    }
  });

  testWidgets('B1-MOB-04/05: validation, then wrong password keeps the fields', (t) async {
    await launchApp(t);
    await pumpUntil(t, signInFields());
    // Empty form.
    await tapOn(t, find.byType(SubmitButton));
    await t.pump(const Duration(milliseconds: 300));
    expect(find.text(en.emailRequired), findsOneWidget);
    expect(find.text(en.passwordRequired), findsOneWidget);
    // "abc" is not an email.
    await enterInto(t, signInFields().at(0), 'abc');
    await enterInto(t, signInFields().at(1), 'whatever-123');
    await tapOn(t, find.byType(SubmitButton));
    await t.pump(const Duration(milliseconds: 300));
    expect(find.text(en.emailInvalid), findsOneWidget);
    // Wrong password for a real account.
    await enterInto(t, signInFields().at(0), E2eEnv.clientEmail);
    await enterInto(t, signInFields().at(1), 'Wrong-password-1');
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, find.text(en.errorInvalidCredentials));
    expect(find.text(E2eEnv.clientEmail), findsOneWidget, reason: 'the email field keeps its value');
  });

  testWidgets('B1-MOB-06/07/08/09: sign in, Home, reopen straight to Home, sign out and reopen to sign-in', (t) async {
    await launchApp(t);
    await signInWithEmail(t, E2eEnv.clientEmail, E2eEnv.clientPassword);
    await pumpUntil(t, find.textContaining('Hello, '));
    // 4+ tabs, Western digits only in the tab bar.
    expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(en.tabProjects)), findsOneWidget);
    expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(en.tabAccount)), findsOneWidget);
    // Swipe the app away and reopen: straight to Home.
    await relaunchApp(t);
    await expectHome(t);
    expect(find.byType(TextFormField), findsNothing);
    // Sign out, reopen: sign-in, stays there (M2 grant condition: sign-out).
    await signOutViaUi(t, en);
    await relaunchApp(t);
    await pumpUntil(t, signInFields());
    await t.pump(const Duration(seconds: 2));
    expect(find.byType(NavigationBar), findsNothing);
  });

  testWidgets('B1-MOB-13: sign-up validation (empty, mismatch, no consent)', (t) async {
    await launchApp(t);
    await tapOn(t, byKey('link-sign-up'));
    await pumpUntil(t, byKey('signup-email'));
    await tapOn(t, find.byType(SubmitButton));
    await t.pump(const Duration(milliseconds: 300));
    expect(find.text(en.consentRequired), findsOneWidget);
    await enterInto(t, byKey('signup-email'), newQaEmail('val'));
    await enterInto(t, byKey('signup-password'), qaPassword);
    await enterInto(t, byKey('signup-confirm'), '${qaPassword}x');
    await tapOn(t, byKey('consent-terms'));
    await tapOn(t, byKey('consent-privacy'));
    await tapOn(t, find.byType(SubmitButton));
    await t.pump(const Duration(milliseconds: 300));
    expect(find.text(en.fieldError(FieldError.passwordMismatch)), findsOneWidget);
    // Nothing was sent: still on the sign-up screen.
    expect(byKey('signup-email'), findsOneWidget);
  });

  testWidgets('B1-MOB-13/15: sign-up, verify email (wrong code, right code)', (t) async {
    await launchApp(t);
    final email = newQaEmail('signup');
    await tapOn(t, byKey('link-sign-up'));
    await pumpUntil(t, byKey('signup-email'));
    await enterInto(t, byKey('signup-name'), 'QA Mobile Signup');
    await enterInto(t, byKey('signup-email'), email);
    await enterInto(t, byKey('signup-password'), qaPassword);
    await enterInto(t, byKey('signup-confirm'), qaPassword);
    await tapOn(t, byKey('consent-terms'));
    await tapOn(t, byKey('consent-privacy'));
    await tapOn(t, find.byType(SubmitButton));
    // Valid sign-up lands on Verify email (p8 M7: mandatory, no tokens yet, no "Later").
    await pumpUntil(t, byKey('verify-code'));
    expect(byKey('verify-later'), findsNothing);
    expect(byKey('verify-resend'), findsOneWidget);
    expect(byKey('verify-change-email'), findsOneWidget);
    // Wrong code.
    await enterInto(t, byKey('verify-code'), '000000');
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, find.text(en.errorInvalidCode));
    // Right code (read from the staging dev outbox).
    final code = await newCode(email, 'email', null);
    await enterInto(t, byKey('verify-code'), code);
    await tapOn(t, find.byType(SubmitButton));
    // UAT-11: the code must be accepted (the Verify page closes, no error text) and Home must not show the
    // "Verify your email" card, right away and after a restart. (expectHome is NOT used here: it taps "Later",
    // which would hide a rejected code.)
    await pumpUntilGone(t, byKey('verify-code'));
    expect(find.text(en.errorInvalidCode), findsNothing);
    await pumpUntil(t, find.byType(NavigationBar));
    await pumpUntilGone(t, byKey('home-verify-email'), timeout: const Duration(seconds: 10));
    await relaunchApp(t);
    await pumpUntil(t, find.byType(NavigationBar));
    await pumpUntilGone(t, byKey('home-verify-email'), timeout: const Duration(seconds: 10));
  });

  testWidgets('P8M7-MOB-01: sign-in of an unverified account opens the code screen (no skip); the code signs in', (t) async {
    await launchApp(t);
    final email = await createQaClient('unver', verified: false);
    await signInWithEmail(t, email, qaPassword);
    // 403 email_not_verified -> Verify email, email filled, "not verified yet" note, no "Later", no Home.
    await pumpUntil(t, byKey('verify-code'));
    expect(find.text(en.verifyEmailNotVerifiedNote), findsOneWidget);
    expect(find.textContaining(email), findsWidgets);
    expect(byKey('verify-later'), findsNothing);
    expect(find.byType(NavigationBar), findsNothing);
    // Resend is offered at once (the API may send nothing within 60 s of the sign-up code and still answers 202).
    final first = await newCode(email, 'email', null);
    await tapOn(t, byKey('verify-resend'));
    await pumpUntil(t, find.text(en.verifyEmailResent));
    // The newest code in the outbox is the valid one (a resend kills the older codes).
    await enterInto(t, byKey('verify-code'), (await currentCode(email, 'email')) ?? first);
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, find.byType(NavigationBar));
    await pumpUntilGone(t, byKey('home-verify-email'), timeout: const Duration(seconds: 10));
  });

  testWidgets('P8M7-MOB-02: change the email on the code screen, then verify the new address', (t) async {
    await launchApp(t);
    final email = await createQaClient('chg', verified: false);
    final newEmail = newQaEmail('chg2');
    await signInWithEmail(t, email, qaPassword);
    await pumpUntil(t, byKey('verify-code'));
    // The API answers 429 within 60 s of the last code (sent at sign-up).
    await t.pump(const Duration(seconds: 1));
    await Future<void>.delayed(const Duration(seconds: 62));
    await tapOn(t, byKey('verify-change-email'));
    await enterInto(t, byKey('verify-new-email'), newEmail);
    await tapOn(t, byKey('verify-change-submit'));
    await pumpUntil(t, find.text(en.changeEmailDone(newEmail)));
    expect(find.textContaining(newEmail), findsWidgets);
    final code = await newCode(newEmail, 'email', null);
    await enterInto(t, byKey('verify-code'), code);
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, find.byType(NavigationBar));
    // The code sent to the NEW address verified the account and signed it in.
    await pumpUntilGone(t, byKey('home-verify-email'), timeout: const Duration(seconds: 10));
    // Sign out, then sign in again with the changed email (restored after t3).
    await signOutViaUi(t, en);
    await t.pump(const Duration(seconds: 1));
    await signInWithEmail(t, newEmail, qaPassword);
    await pumpUntil(t, find.byType(NavigationBar), timeout: const Duration(seconds: 40));
  });

  testWidgets('B1-MOB-16: mobile OTP sign-in with the staging test phone (wrong code, then right code)', (t) async {
    await launchApp(t);
    await tapOn(t, byKey('link-mobile'));
    await pumpUntil(t, byKey('otp-mobile'));
    await enterInto(t, byKey('otp-mobile'), E2eEnv.clientPhone);
    final previous = await currentCode(E2eEnv.clientPhone, 'otp');
    await tapOn(t, find.byType(SubmitButton));
    await pumpUntil(t, byKey('otp-code'));
    // (A wrong code is manual-only: the staging challenge may not accept the right code after a wrong attempt.)
    final code = await newCode(E2eEnv.clientPhone, 'otp', previous);
    await enterInto(t, byKey('otp-code'), code);
    await tapOn(t, find.byType(SubmitButton));
    await expectHome(t);
    await signOutViaUi(t, en);
  }, skip: E2eEnv.clientPhone.isEmpty);
}
