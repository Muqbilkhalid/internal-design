import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/auth/presentation/otp_sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/verify_email_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/test_support.dart';

// p11 M2 t4 (code only, written without running Flutter): account_locked + otp_attempts_exceeded on the client app.

const _supportEmail = 'support@masar-tech.io';

ApiException _locked({DateTime? until, String? email = _supportEmail}) => ApiException(
      kind: ApiFailureKind.http,
      status: 403,
      code: 'account_locked',
      lockedUntil: until,
      supportEmail: email,
    );

void _tallScreen(WidgetTester tester) {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = const Size(800, 2600);
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
}

Finder _field(String key) {
  final byKey = find.byKey(Key(key));
  return find.descendant(of: byKey, matching: find.byType(TextFormField)).evaluate().isEmpty
      ? byKey
      : find.descendant(of: byKey, matching: find.byType(TextFormField));
}

void main() {
  final en = AppLocalizations(const Locale('en'));
  final ar = AppLocalizations(const Locale('ar'));

  group('ApiException parsing of the account_locked body', () {
    test('lockedUntil (ISO UTC) becomes a local DateTime, supportEmail is kept', () {
      final until = ApiException.parseLockedUntil('2026-12-31T10:30:00Z');
      expect(until, DateTime.utc(2026, 12, 31, 10, 30).toLocal());
      expect(until!.isUtc, isFalse);
      expect(ApiException.parseSupportEmail(' support@masar-tech.io '), _supportEmail);
    });

    test('nulls, blanks and wrong types give null', () {
      expect(ApiException.parseLockedUntil(null), isNull);
      expect(ApiException.parseLockedUntil(''), isNull);
      expect(ApiException.parseLockedUntil('not a date'), isNull);
      expect(ApiException.parseLockedUntil(5), isNull);
      expect(ApiException.parseSupportEmail(null), isNull);
      expect(ApiException.parseSupportEmail('   '), isNull);
      expect(ApiException.parseSupportEmail(3), isNull);
    });

    test('isAccountLocked follows the code', () {
      expect(_locked().isAccountLocked, isTrue);
      expect(const ApiException(kind: ApiFailureKind.http, status: 403, code: 'forbidden').isAccountLocked, isFalse);
    });
  });

  group('accountLockedText', () {
    test('full: message + until (Western digits, local) + support email, in both languages', () {
      final until = DateTime(2026, 12, 31, 9, 5);
      for (final l10n in [en, ar]) {
        final text = apiErrorText(l10n, _locked(until: until));
        expect(text, contains(l10n.accountLockedMessage));
        expect(text, contains('2026-12-31 09:05'));
        expect(text, contains(_supportEmail));
      }
      expect(en.accountLockedMessage, isNot(ar.accountLockedMessage));
      expect(ar.accountLockedMessage, 'حسابك مقفل، يرجى التواصل مع الدعم.');
    });

    test('no until and no email: only the message', () {
      expect(apiErrorText(en, _locked(email: null)), en.accountLockedMessage);
      expect(apiErrorText(ar, _locked(email: null)), ar.accountLockedMessage);
    });

    test('wins over the 401 sign-in message (code first)', () {
      expect(authErrorText(en, _locked()), contains(en.accountLockedMessage));
    });

    test('formatLockedUntil pads and uses 24 h time', () {
      expect(formatLockedUntil(DateTime(2027, 1, 2, 3, 4)), '2027-01-02 03:04');
    });
  });

  group('ErrorMessage mailto link', () {
    Future<void> pump(WidgetTester tester, String message) => tester.pumpWidget(
          MaterialApp(home: Scaffold(body: ErrorMessage(message))),
        );

    testWidgets('the support email is its own tappable (mailto) span', (tester) async {
      await pump(tester, apiErrorText(en, _locked()));
      expect(find.textContaining(_supportEmail), findsOneWidget);
      final rich = tester.widget<RichText>(
        find.descendant(of: find.byType(ErrorMessage), matching: find.byType(RichText)).first,
      );
      final spans = <TextSpan>[];
      rich.text.visitChildren((s) {
        if (s is TextSpan) spans.add(s);
        return true;
      });
      final linked = spans.where((s) => s.recognizer is TapGestureRecognizer).toList();
      expect(linked, hasLength(1));
      expect(linked.single.text, _supportEmail);
    });

    testWidgets('a message without an email stays plain text', (tester) async {
      await pump(tester, 'Something went wrong.');
      expect(find.text('Something went wrong.'), findsOneWidget);
    });
  });

  group('every client sign-in path shows the locked message', () {
    late FakeTokenStorage storage;
    late MockAuthApi api;

    setUp(() {
      storage = FakeTokenStorage();
      api = MockAuthApi();
    });

    testWidgets('email / password sign-in (403, not the 401 bad-credentials text)', (tester) async {
      _tallScreen(tester);
      when(() => api.login('a@example.com', 'pw-123456')).thenThrow(_locked(until: DateTime(2026, 12, 31, 9, 5)));
      await pumpPage(tester, const SignInPage(), storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'a@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'pw-123456');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.textContaining(en.accountLockedMessage), findsOneWidget);
      expect(find.textContaining('2026-12-31 09:05'), findsOneWidget);
      expect(find.textContaining(_supportEmail), findsOneWidget);
    });

    for (final provider in [Providers.google, Providers.apple]) {
      testWidgets('$provider sign-in', (tester) async {
        _tallScreen(tester);
        final fake = FakeExternalProvider(
          provider,
          credential: ExternalCredential(provider: provider, idToken: 'jwt', nonce: 'n1'),
        );
        when(() => api.signInExternal(
              provider: provider,
              idToken: 'jwt',
              nonce: 'n1',
              consent: any(named: 'consent'),
            )).thenThrow(_locked());
        await pumpPage(tester, const SignInPage(), storage: storage, api: api, providers: {provider: fake});

        await tester.tap(find.byKey(Key('external-$provider')));
        await tester.pumpAndSettle();

        expect(find.textContaining(en.accountLockedMessage), findsOneWidget);
        expect(find.textContaining(_supportEmail), findsOneWidget);
      });
    }

    testWidgets('phone code verify (the request step stays silent)', (tester) async {
      _tallScreen(tester);
      when(() => api.requestOtp(mobile: any(named: 'mobile'), languageCode: any(named: 'languageCode')))
          .thenAnswer((_) async => const OtpRequested(expiresInSeconds: 300, resendAfterSeconds: 0));
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenThrow(_locked());
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);

      await tester.enterText(_field('otp-mobile'), '0512345678');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(find.textContaining(en.accountLockedMessage), findsNothing);

      await tester.enterText(_field('otp-code'), '123456');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.textContaining(en.accountLockedMessage), findsOneWidget);
      expect(find.textContaining(_supportEmail), findsOneWidget);
    });

    testWidgets('email verification', (tester) async {
      _tallScreen(tester);
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.verifyEmail(email: any(named: 'email'), code: any(named: 'code'))).thenThrow(_locked());
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);

      await tester.enterText(_field('verify-code'), '123456');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.textContaining(en.accountLockedMessage), findsOneWidget);
      expect(find.textContaining(_supportEmail), findsOneWidget);
    });
  });

  group('otp_attempts_exceeded on email verification', () {
    testWidgets('message shown, field cleared, Resend enabled at once', (tester) async {
      _tallScreen(tester);
      final storage = FakeTokenStorage()..refresh = 'r1';
      final api = MockAuthApi();
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.verifyEmail(email: any(named: 'email'), code: any(named: 'code'))).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 400, code: 'otp_attempts_exceeded'),
      );
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);
      // The first code was just sent: Resend is on its 60 s countdown.
      expect(tester.widget<TextButton>(find.byKey(const Key('verify-resend'))).onPressed, isNull);

      await tester.enterText(_field('verify-code'), '000000');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text(en.errorOtpAttemptsExceeded), findsOneWidget);
      expect(tester.widget<TextFormField>(_field('verify-code')).controller!.text, isEmpty);
      expect(tester.widget<TextButton>(find.byKey(const Key('verify-resend'))).onPressed, isNotNull);
    });
  });
}
