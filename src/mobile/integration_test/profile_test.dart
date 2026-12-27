import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';

import 'support/e2e_app.dart';

/// Part 1 / profile: name + language (AR/EN), sign-out, account deletion. Every test uses its own fresh
/// `qa-p8m6-mob-*` account created through the API (never a uat- account).
void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('B1-MOB-18: name and language are saved; Arabic mirrors the app; the choice survives a restart', (t) async {
    await launchApp(t, language: 'en');
    final email = await createQaClient('profile');
    await signInWithEmail(t, email, qaPassword);
    await expectHome(t);
    await openTab(t, en.tabAccount);
    // Name.
    await enterInto(t, byKey('account-name'), 'QA Profile Edited');
    await tapOn(t, find.widgetWithText(SubmitButton, en.actionSave));
    await pumpUntil(t, find.text(en.savedMessage));
    // Language to Arabic: texts and direction flip at once.
    await tapOn(t, find.descendant(of: byKey('account-language'), matching: find.text(en.languageArabic)));
    await pumpUntil(t, find.text(ar.accountTitle));
    expect(Directionality.of(t.element(byKey('account-language'))), TextDirection.rtl);
    expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(ar.tabHome)), findsOneWidget);
    // Let the language sync to the server finish before the app is torn down.
    await t.pump(const Duration(seconds: 3));
    // Restart: still Arabic and still signed in.
    await relaunchApp(t);
    await expectHome(t);
    expect(find.descendant(of: find.byType(NavigationBar), matching: find.text(ar.tabProjects)), findsOneWidget);
    // Back to English, then sign out: the sign-in screen is English too (language is a device choice there).
    await openTab(t, ar.tabAccount);
    await tapOn(t, find.descendant(of: byKey('account-language'), matching: find.text(ar.languageEnglish)));
    await pumpUntil(t, find.text(en.accountTitle));
    await signOutViaUi(t, en);
    await pumpUntil(t, find.text(en.signInSubmit));
  });

  testWidgets('B1-MOB-09: sign-out from the Account tab returns to sign-in and the session is gone', (t) async {
    await launchApp(t);
    final email = await createQaClient('signout');
    await signInWithEmail(t, email, qaPassword);
    await expectHome(t);
    await signOutViaUi(t, en);
    await relaunchApp(t);
    await pumpUntil(t, find.byType(TextFormField));
    expect(find.byType(NavigationBar), findsNothing);
  });

  testWidgets('B1-MOB-20a: delete account, wrong password is refused', (t) => deleteFlow(t, wrongFirst: true));
  testWidgets('B1-MOB-20b: delete account, right password closes it and the old login fails', (t) => deleteFlow(t, wrongFirst: false));
}

Future<void> deleteFlow(WidgetTester t, {required bool wrongFirst}) async {
  {
    await launchApp(t);
    final email = await createQaClient('delete');
    await signInWithEmail(t, email, qaPassword);
    await expectHome(t);
    await openTab(t, en.tabAccount);
    await tapOn(t, byKey('account-delete'));
    await pumpUntil(t, byKey('delete-confirm'));
    // The submit button is disabled until the box is ticked.
    final submit = find.widgetWithText(SubmitButton, en.deleteSubmit);
    expect(t.widget<SubmitButton>(submit).onPressed, isNull);
    await tapOn(t, byKey('delete-confirm'));
    await tapOn(t, submit);
    // Re-authentication sheet: wrong password first.
    await pumpUntil(t, byKey('reauth-password'));
    if (byKey('reauth-mode').evaluate().isNotEmpty) {
      await tapOn(t, find.descendant(of: byKey('reauth-mode'), matching: find.text(en.reauthPasswordTab)));
    }
    if (wrongFirst) {
      await enterInto(t, byKey('reauth-password'), 'Wrong-password-1');
      await tapOn(t, find.widgetWithText(SubmitButton, en.reauthConfirm));
      await pumpUntil(t, find.text(en.errorReauthInvalid));
      return; // the account stays; the right-password path is the next test
    }
    // Right password: account closed, back to sign-in.
    await enterInto(t, byKey('reauth-password'), qaPassword);
    await tapOn(t, find.widgetWithText(SubmitButton, en.reauthConfirm));
    await pumpUntil(t, byKey('link-sign-up'), timeout: const Duration(seconds: 40));
    expect(find.byType(NavigationBar), findsNothing);
    // Signing in again fails.
    await signInWithEmail(t, email, qaPassword);
    await pumpUntil(t, find.text(en.errorInvalidCredentials));
  }
}
