import 'dart:convert';
import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/app.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'e2e_env.dart';

/// English / Arabic string tables of the app, so the tests assert on the app's own texts.
final AppLocalizations en = AppLocalizations(AppLocalizations.english);
final AppLocalizations ar = AppLocalizations(AppLocalizations.arabic);

/// Text scale the harness applies around the app (`--dart-define=E2E_TEXT_SCALE=1.5` = the "large text" device
/// setup). The app still clamps it itself (MOB-SZ-02).
const String _textScaleText = String.fromEnvironment('E2E_TEXT_SCALE', defaultValue: '1.0');

/// `--dart-define=E2E_ORIENTATION=landscape` = the "ipad-landscape" device setup.
const String _orientation = String.fromEnvironment('E2E_ORIENTATION', defaultValue: 'portrait');

/// Prefix of every account these suites create. Go-live cleanup removes `qa-p8m6-*`.
const String qaPrefix = 'qa-p11m3-mob';

/// Password of the throw-away accounts (not a secret: the accounts only exist on staging and are deleted by the tests
/// or by the go-live cleanup).
const String qaPassword = 'Qa-p8m6-Test-1234';

String newQaEmail(String tag) =>
    '$qaPrefix-$tag-${DateTime.now().millisecondsSinceEpoch.toRadixString(36)}@dsr.local';

/// Starts the app the way a user would meet it.
/// [language] `ar`/`en` stored as the device choice, or null = fresh install; [onboardingDone] false shows the slides.
Future<void> launchApp(
  WidgetTester t, {
  String? language = 'en',
  bool onboardingDone = true,
  bool clearSession = true,
  List<Override> overrides = const [],
}) async {
  final missing = E2eEnv.missing;
  if (missing != null) fail('Missing --dart-define $missing');
  if (clearSession) await const FlutterSecureStorage().deleteAll();
  // UAT-12: the SignalR client throws an unhandled "Failed to select transport" when a start races a stop.
  final previousOnError = FlutterError.onError;
  FlutterError.onError = (details) {
    if ('${details.exception}'.contains('Failed to select transport')) return;
    previousOnError?.call(details);
  };
  addTearDown(() => FlutterError.onError = previousOnError);
  // Unmount the app at the end of every test so the SignalR connection does not start/stop after the test is over.
  addTearDown(() async {
    await t.pumpWidget(const SizedBox.shrink());
    await t.pump(const Duration(milliseconds: 500));
  });
  final prefs = await SharedPreferences.getInstance();
  await prefs.clear();
  if (language != null) await prefs.setString('app_locale', language);
  if (onboardingDone) await prefs.setBool('onboarding_done', true);
  await pumpApp(t, prefs, overrides: overrides);
}

/// Pumps a new app instance over the SAME device storage ("swipe the app away and reopen").
Future<void> relaunchApp(WidgetTester t, {List<Override> overrides = const []}) async {
  await t.pumpWidget(const SizedBox.shrink());
  await t.pump(const Duration(milliseconds: 300));
  final prefs = await SharedPreferences.getInstance();
  await prefs.reload();
  await pumpApp(t, prefs, overrides: overrides);
}

Future<void> pumpApp(WidgetTester t, SharedPreferences prefs, {List<Override> overrides = const []}) async {
  final scale = double.tryParse(_textScaleText) ?? 1.0;
  if (_orientation == 'landscape') {
    // "ipad-landscape" setup: the window is turned (width and height swapped) so the iPad layout is met sideways.
    final size = t.view.physicalSize;
    if (size.height > size.width) {
      t.view.physicalSize = Size(size.height, size.width);
      addTearDown(t.view.resetPhysicalSize);
    }
  }
  await t.pumpWidget(ProviderScope(
    overrides: [sharedPreferencesProvider.overrideWithValue(prefs), ...overrides],
    child: Builder(
      builder: (context) => MediaQuery(
        data: MediaQuery.of(context).copyWith(textScaler: TextScaler.linear(scale)),
        child: const MasarApp(),
      ),
    ),
  ));
}

String _screenTexts() => find
    .byType(Text)
    .evaluate()
    .map((e) => (e.widget as Text).data ?? '')
    .where((s) => s.isNotEmpty)
    .take(15)
    .join(' / ');

/// Pumps until [f] is on screen (the staging API can be slow); fails with the visible texts.
Future<void> pumpUntil(WidgetTester t, Finder f, {Duration timeout = const Duration(seconds: 30)}) async {
  final end = DateTime.now().add(timeout);
  while (DateTime.now().isBefore(end)) {
    await t.pump(const Duration(milliseconds: 250));
    try {
      if (f.evaluate().isNotEmpty) return;
    } on RangeError {
      // an indexed finder (.at(n)) while fewer widgets exist: not there yet
    }
  }
  fail('Timed out waiting for $f; screen texts: ${_screenTexts()}');
}

/// Pumps until [f] is gone.
Future<void> pumpUntilGone(WidgetTester t, Finder f, {Duration timeout = const Duration(seconds: 30)}) async {
  final end = DateTime.now().add(timeout);
  while (DateTime.now().isBefore(end)) {
    await t.pump(const Duration(milliseconds: 250));
    if (f.evaluate().isEmpty) return;
  }
  fail('Timed out waiting for $f to go away; screen texts: ${_screenTexts()}');
}

/// Scrolls [f] into view, taps it, lets the UI settle for a moment (not pumpAndSettle: spinners never settle).
/// Scrolls [f] to the middle of the screen. (`WidgetTester.ensureVisible` puts it at the very top edge, which is under
/// a pinned header on small phones and large text, so the tap missed.)
Future<void> _centre(WidgetTester t, Finder f) async {
  await Scrollable.ensureVisible(f.first.evaluate().first, alignment: 0.5, duration: Duration.zero);
  await t.pump(const Duration(milliseconds: 50));
}

Future<void> tapOn(WidgetTester t, Finder f) async {
  // Lazy lists (small phones) build only what is near the screen: scroll the page down until the target exists.
  for (var i = 0; i < 10 && f.evaluate().isEmpty; i++) {
    await t.pump(const Duration(milliseconds: 300));
    if (f.evaluate().isNotEmpty) break;
    // The page's vertical list: the tallest vertical Scrollable that is not inside a text field (a TextField owns a
    // Scrollable too, and `.first` used to pick it, so large-text screens never scrolled to their targets).
    final candidates = find
        .byType(Scrollable)
        .evaluate()
        .where((e) => (e.widget as Scrollable).axis == Axis.vertical && e.findAncestorWidgetOfExactType<EditableText>() == null)
        .toList();
    if (candidates.isEmpty) continue;
    candidates.sort((a, b) => (b.size?.height ?? 0).compareTo(a.size?.height ?? 0));
    await t.drag(find.byWidget(candidates.first.widget), const Offset(0, -300));
    await t.pump(const Duration(milliseconds: 200));
  }
  await pumpUntil(t, f);
  await _centre(t, f);
  await t.pump(const Duration(milliseconds: 100));
  await t.tap(f.first);
  await t.pump(const Duration(milliseconds: 400));
}

Future<void> enterInto(WidgetTester t, Finder f, String text) async {
  await pumpUntil(t, f);
  await _centre(t, f);
  await t.enterText(f.first, text);
  await t.pump(const Duration(milliseconds: 200));
}

Finder byKey(String key) => find.byKey(Key(key));

/// A widget whose key starts with [prefix].
Finder byKeyPrefix(String prefix) => find.byWidgetPredicate((w) {
      final k = w.key;
      return k is ValueKey<String> && k.value.startsWith(prefix);
    });

/// Taps a bottom tab by its label.
Future<void> openTab(WidgetTester t, String label) async {
  await tapOn(t, find.descendant(of: find.byType(NavigationBar), matching: find.text(label)));
  await t.pump(const Duration(seconds: 1));
}

/// Signs in on the sign-in screen (email + password) and waits for Home.
Future<void> signInWithEmail(WidgetTester t, String email, String password, {AppLocalizations? l10n}) async {
  final fields = find.byType(TextFormField);
  await pumpUntil(t, fields);
  await enterInto(t, fields.at(0), email);
  await enterInto(t, fields.at(1), password);
  await tapOn(t, find.byType(SubmitButton));
}

/// Waits for the Home tab (greeting is shown for any signed-in client).
Future<void> expectHome(WidgetTester t, {AppLocalizations? l10n, bool skipVerify = true}) async {
  // An account with an unverified email lands on "Verify your email" first; "Later" goes on to Home.
  final end = DateTime.now().add(const Duration(seconds: 40));
  while (DateTime.now().isBefore(end)) {
    await t.pump(const Duration(milliseconds: 250));
    if (find.byType(NavigationBar).evaluate().isNotEmpty) return;
    if (skipVerify && byKey('verify-later').evaluate().isNotEmpty) {
      await t.tap(byKey('verify-later'));
      await t.pump(const Duration(milliseconds: 400));
    }
  }
  fail('Timed out waiting for Home; screen texts: ${_screenTexts()}');
}

/// The newest code for [to] that differs from [previous] (robust against clock differences between the Mac and the server).
Future<String?> currentCode(String to, String kind) async {
  try {
    return await TestSupportClient().latestCode(to, kind: kind, timeout: const Duration(seconds: 2));
  } catch (_) {
    return null;
  }
}

Future<String> newCode(String to, String kind, String? previous) async {
  final end = DateTime.now().add(const Duration(seconds: 30));
  while (DateTime.now().isBefore(end)) {
    final c = await currentCode(to, kind);
    if (c != null && c != previous) return c;
    await Future<void>.delayed(const Duration(seconds: 1));
  }
  throw StateError('No new $kind code for $to');
}

/// Signs out through the Account tab (the way a user does).
Future<void> signOutViaUi(WidgetTester t, AppLocalizations l10n) async {
  await openTab(t, l10n.tabAccount);
  await tapOn(t, byKey('account-sign-out'));
  await pumpUntil(t, find.byType(TextFormField));
}

/// Creates a throw-away `qa-p8m6-mob-*` client on staging through the public API (faster than the UI; the sign-up UI
/// has its own test). Returns the email. The password is [qaPassword].
///
/// p8 M7: sign-up sends a code and no tokens, so by default the helper also confirms the email through the staging
/// test-support outbox (`verified: true`); `verified: false` leaves the account unverified (sign-in answers 403
/// `email_not_verified`).
Future<String> createQaClient(String tag, {String language = 'EN', bool verified = true}) async {
  final email = newQaEmail(tag);
  final client = HttpClient();
  Future<String> post(String path, Map<String, Object?> body) async {
    final req = await client.postUrl(Uri.parse('${E2eEnv.apiBaseUrl}$path'));
    req.headers.contentType = ContentType.json;
    req.write(jsonEncode(body));
    final res = await req.close();
    final text = await res.transform(utf8.decoder).join();
    if (res.statusCode >= 300) {
      throw StateError('POST $path failed (${res.statusCode}): ${text.length > 200 ? text.substring(0, 200) : text}');
    }
    return text;
  }

  try {
    await post('/api/v1/auth/register/email', {
      'fullName': 'QA Mobile $tag',
      'email': email,
      'password': qaPassword,
      'preferredLanguage': language,
      'clientType': 'mobile',
      'acceptTerms': true,
      'acceptPrivacy': true,
      'termsVersion': ConsentInput.termsVersion,
      'privacyVersion': ConsentInput.privacyVersion,
      'marketingOptIn': false,
    });
    if (verified) {
      final code = await newCode(email, 'email', null);
      // No clientType: the answer is `{emailVerified: true}`, no tokens (the test then signs in through the UI).
      await post('/api/v1/auth/verify-email', {'email': email, 'code': code});
    }
  } finally {
    client.close(force: true);
  }
  return email;
}

