import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/features/auth/presentation/forgot_password_page.dart';
import 'package:masar_client/features/auth/presentation/otp_sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/sign_up_page.dart';
import 'package:masar_client/features/auth/presentation/verify_email_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/test_support.dart';

const _validation = ApiException(
  kind: ApiFailureKind.http,
  status: 400,
  code: 'validation_failed',
);

/// A phone-sized but tall window, so forms fit without scrolling.
void _tallScreen(WidgetTester tester) {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = const Size(800, 2600);
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
}

/// The text field inside a keyed widget (PasswordField keeps its key on the wrapper).
Finder _field(String key) {
  final byKey = find.byKey(Key(key));
  return find.descendant(of: byKey, matching: find.byType(TextFormField)).evaluate().isEmpty
      ? byKey
      : find.descendant(of: byKey, matching: find.byType(TextFormField));
}

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;

  setUpAll(() {
    registerFallbackValue(
      const ConsentInput(
        fullName: 'x',
        languageCode: 'en',
        acceptTerms: true,
        acceptPrivacy: true,
      ),
    );
  });

  setUp(() {
    storage = FakeTokenStorage();
    api = MockAuthApi();
  });

  group('SignInPage', () {
    testWidgets('invalid email is rejected before any request', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const SignInPage(), storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'nope');
      await tester.enterText(find.byType(TextFormField).last, 'pw');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('Enter a valid email address.'), findsOneWidget);
      verifyNever(() => api.login(any(), any()));
    });

    testWidgets('unconfigured Google / Apple show the "not set up" state and cannot be tapped',
        (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const SignInPage(), storage: storage, api: api);

      expect(find.byKey(const Key('external-google-not-configured')), findsOneWidget);
      expect(find.byKey(const Key('external-apple-not-configured')), findsOneWidget);
      final google = tester.widget<OutlinedButton>(find.byKey(const Key('external-google')));
      expect(google.onPressed, isNull);
    });

    testWidgets('Apple is hidden when the platform cannot do it', (tester) async {
      _tallScreen(tester);
      await pumpPage(
        tester,
        const SignInPage(),
        storage: storage,
        api: api,
        providers: {
          Providers.google: FakeExternalProvider(Providers.google, isConfigured: true),
          Providers.apple: FakeExternalProvider(
            Providers.apple,
            isConfigured: true,
            isSupportedOnPlatform: false,
          ),
        },
      );
      expect(find.byKey(const Key('external-google')), findsOneWidget);
      expect(find.byKey(const Key('external-apple')), findsNothing);
    });

    testWidgets('configured Google signs an existing account in', (tester) async {
      _tallScreen(tester);
      final google = FakeExternalProvider(
        Providers.google,
        credential: const ExternalCredential(provider: 'google', idToken: 'jwt', nonce: 'n1'),
      );
      when(() => api.signInExternal(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            consent: any(named: 'consent'),
          )).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = await pumpPage(
        tester,
        const SignInPage(),
        storage: storage,
        api: api,
        providers: {Providers.google: google},
      );

      await tester.tap(find.byKey(const Key('external-google')));
      await tester.pumpAndSettle();

      expect(google.calls, 1);
      expect(storage.refresh, 'refresh-1');
      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
    });

    testWidgets('a cancelled provider sign-in does nothing', (tester) async {
      _tallScreen(tester);
      final google = FakeExternalProvider(Providers.google); // credential null = cancelled
      await pumpPage(tester, const SignInPage(),
          storage: storage, api: api, providers: {Providers.google: google});

      await tester.tap(find.byKey(const Key('external-google')));
      await tester.pumpAndSettle();

      expect(google.calls, 1);
      verifyNever(() => api.signInExternal(
            provider: any(named: 'provider'),
            idToken: any(named: 'idToken'),
            nonce: any(named: 'nonce'),
            consent: any(named: 'consent'),
          ));
    });

    testWidgets('a new provider account asks for name and consent, then retries with them',
        (tester) async {
      _tallScreen(tester);
      final google = FakeExternalProvider(
        Providers.google,
        credential: const ExternalCredential(
          provider: 'google',
          idToken: 'jwt',
          nonce: 'n1',
          fullName: 'Sara Client',
        ),
      );
      when(() => api.signInExternal(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            consent: any(named: 'consent'),
          )).thenAnswer((invocation) async {
        if (invocation.namedArguments[#consent] == null) throw _validation;
        return testTokens;
      });
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpPage(tester, const SignInPage(),
          storage: storage, api: api, providers: {Providers.google: google});

      // The sign-in buttons show a spinner while the consent sheet is open, so pumpAndSettle would never finish.
      Future<void> pumpFrames() async {
        await tester.pump();
        await tester.pump(const Duration(milliseconds: 500));
        await tester.pump(const Duration(milliseconds: 500));
      }

      await tester.tap(find.byKey(const Key('external-google')));
      await pumpFrames();
      expect(find.text('Create your account'), findsOneWidget);

      // Name is pre-filled from the provider; consent is required first.
      await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
      await pumpFrames();
      expect(
        find.text('You must accept the terms and the privacy policy to continue.'),
        findsOneWidget,
      );

      await tester.tap(find.byKey(const Key('consent-terms')));
      await tester.tap(find.byKey(const Key('consent-privacy')));
      await tester.pump();
      await tester.tap(find.widgetWithText(FilledButton, 'Continue'));
      await tester.pumpAndSettle();

      final consent = verify(() => api.signInExternal(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            consent: captureAny(named: 'consent'),
          )).captured.last as ConsentInput?;
      expect(consent, isNotNull);
      expect(consent!.fullName, 'Sara Client');
      expect(consent.acceptTerms, isTrue);
      expect(consent.acceptPrivacy, isTrue);
      expect(storage.refresh, 'refresh-1');
    });

    testWidgets('403 email_not_verified opens the verify screen instead of an error (p8 M7)', (tester) async {
      _tallScreen(tester);
      when(() => api.login('new@example.com', 'pw-123456')).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 403, code: 'email_not_verified'),
      );
      await pumpPage(tester, const SignInPage(), storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'new@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'pw-123456');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('route:/verify-email'), findsOneWidget);
      expect(storage.refresh, isNull);
    });

    testWidgets('403 external_sign_in_not_allowed on Google shows the clear message (p8 M7)', (tester) async {
      _tallScreen(tester);
      final google = FakeExternalProvider(
        Providers.google,
        credential: const ExternalCredential(provider: 'google', idToken: 'jwt', nonce: 'n1', fullName: 'Admin'),
      );
      when(() => api.signInExternal(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            consent: any(named: 'consent'),
          )).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 403, code: 'external_sign_in_not_allowed'),
      );
      await pumpPage(tester, const SignInPage(),
          storage: storage, api: api, providers: {Providers.google: google});

      await tester.tap(find.byKey(const Key('external-google')));
      await tester.pumpAndSettle();

      expect(find.text("This account can't sign in with Google or Apple. Use your email and password."),
          findsOneWidget);
      expect(storage.refresh, isNull);
    });

    testWidgets('a client sign-in that needs 2FA shows the clients-only message', (tester) async {
      _tallScreen(tester);
      when(() => api.login('admin@example.com', 'pw')).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 403, code: 'mfa_not_supported'),
      );
      await pumpPage(tester, const SignInPage(), storage: storage, api: api);

      await tester.enterText(find.byType(TextFormField).first, 'admin@example.com');
      await tester.enterText(find.byType(TextFormField).last, 'pw');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('This account is not a client account. Please use the web app.'),
          findsOneWidget);
    });
  });

  group('SignUpPage', () {
    Future<void> fillValid(WidgetTester tester, {String confirm = 'abcd1234'}) async {
      await tester.enterText(_field('signup-name'), 'Sara Client');
      await tester.enterText(_field('signup-email'), 'sara@example.com');
      await tester.enterText(_field('signup-password'), 'abcd1234');
      await tester.enterText(_field('signup-confirm'), confirm);
    }

    testWidgets('empty form shows field errors and the consent message; nothing is sent',
        (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const SignUpPage(), storage: storage, api: api);

      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('This field is required.'), findsWidgets);
      expect(find.text('You must accept the terms and the privacy policy to continue.'),
          findsOneWidget);
      verifyNever(() => api.register(
            email: any(named: 'email'),
            password: any(named: 'password'),
            consent: any(named: 'consent'),
          ));
    });

    testWidgets('mismatching passwords are rejected', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const SignUpPage(), storage: storage, api: api);
      await fillValid(tester, confirm: 'abcd9999');
      await tester.tap(find.byKey(const Key('consent-terms')));
      await tester.tap(find.byKey(const Key('consent-privacy')));
      await tester.pump();

      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text("The passwords don't match."), findsOneWidget);
      verifyNever(() => api.register(
            email: any(named: 'email'),
            password: any(named: 'password'),
            consent: any(named: 'consent'),
          ));
    });

    testWidgets('valid sign-up registers with the consent and opens the verify screen, no session (p8 M7)',
        (tester) async {
      _tallScreen(tester);
      when(() => api.register(
            email: any(named: 'email'),
            password: any(named: 'password'),
            consent: any(named: 'consent'),
          )).thenAnswer((_) async => 'sara@example.com');
      final container = await pumpPage(tester, const SignUpPage(), storage: storage, api: api);
      await fillValid(tester);
      await tester.tap(find.byKey(const Key('consent-terms')));
      await tester.tap(find.byKey(const Key('consent-privacy')));
      await tester.pump();

      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      final consent = verify(() => api.register(
            email: 'sara@example.com',
            password: 'abcd1234',
            consent: captureAny(named: 'consent'),
          )).captured.single as ConsentInput;
      expect(consent.fullName, 'Sara Client');
      expect(consent.languageCode, 'en', reason: 'the device language travels with the sign-up');
      expect(consent.acceptTerms && consent.acceptPrivacy, isTrue);
      expect(consent.marketingOptIn, isFalse);
      expect(storage.refresh, isNull, reason: 'the API sends no tokens until the email is verified');
      expect(container.read(authControllerProvider), isNot(isA<AuthSignedIn>()));
      expect(find.text('route:/verify-email'), findsOneWidget);
    });

    testWidgets('409 email_already_registered shows the single "email already used" message',
        (tester) async {
      _tallScreen(tester);
      when(() => api.register(
            email: any(named: 'email'),
            password: any(named: 'password'),
            consent: any(named: 'consent'),
          )).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 409, code: 'email_already_registered'),
      );
      await pumpPage(tester, const SignUpPage(), storage: storage, api: api);
      await fillValid(tester);
      await tester.tap(find.byKey(const Key('consent-terms')));
      await tester.tap(find.byKey(const Key('consent-privacy')));
      await tester.pump();

      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('This email is already registered. Try signing in.'), findsOneWidget);
      expect(storage.refresh, isNull);
    });
  });

  group('VerifyEmailPage', () {
    setUp(() {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
    });

    testWidgets('shows the email and rejects a short code', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);

      expect(find.textContaining('client@example.com'), findsOneWidget);
      await tester.enterText(_field('verify-code'), '123');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('Enter the 6-digit code.'), findsOneWidget);
      verifyNever(() => api.verifyEmail(email: any(named: 'email'), code: any(named: 'code')));
    });

    testWidgets('a correct code verifies, reloads the profile and goes home', (tester) async {
      _tallScreen(tester);
      when(() => api.verifyEmail(email: 'client@example.com', code: '123456'))
          .thenAnswer((_) async {});
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);

      await tester.enterText(_field('verify-code'), '123456'); // CR-6: the last digit submits by itself
      await tester.pumpAndSettle();

      verify(() => api.verifyEmail(email: 'client@example.com', code: '123456')).called(1);
      verify(() => api.me()).called(greaterThanOrEqualTo(2)); // restore + reload
      expect(find.text('route:/home'), findsOneWidget);
    });

    testWidgets('a wrong code shows the localized message and stays', (tester) async {
      _tallScreen(tester);
      when(() => api.verifyEmail(email: any(named: 'email'), code: any(named: 'code'))).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 400, code: 'invalid_or_expired_code'),
      );
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);

      await tester.enterText(_field('verify-code'), '000000');
      await tester.pumpAndSettle();

      expect(find.text('The code is incorrect or has expired.'), findsOneWidget);
      expect(find.text('route:/home'), findsNothing);
    });

    testWidgets('UAT-11: after a wrong code the field is cleared and focused, so the next code is the one sent',
        (tester) async {
      _tallScreen(tester);
      var calls = 0;
      when(() => api.verifyEmail(email: any(named: 'email'), code: any(named: 'code'))).thenAnswer((i) async {
        calls++;
        if (i.namedArguments[#code] == '000000') {
          throw const ApiException(kind: ApiFailureKind.http, status: 400, code: 'invalid_or_expired_code');
        }
      });
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);

      await tester.enterText(_field('verify-code'), '000000');
      await tester.pumpAndSettle();
      expect(calls, 1);

      // The rejected code is gone and the keyboard is back on the field.
      final editable = tester.widget<EditableText>(find.descendant(of: _field('verify-code'), matching: find.byType(EditableText)));
      expect(editable.controller.text, isEmpty);
      expect(editable.focusNode.hasFocus, isTrue);

      await tester.enterText(_field('verify-code'), '654321');
      await tester.pumpAndSettle();
      verify(() => api.verifyEmail(email: 'client@example.com', code: '654321')).called(1);
      expect(find.text('route:/home'), findsOneWidget);
    });

    testWidgets('"Later" leaves the screen', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const VerifyEmailPage(), storage: storage, api: api);
      await tester.tap(find.byKey(const Key('verify-later')));
      await tester.pumpAndSettle();
      expect(find.text('route:/home'), findsOneWidget);
    });
  });

  group('VerifyEmailPage before a session (p8 M7)', () {
    const args = VerifyEmailArgs(email: 'sara@example.com', password: 'abcd1234');

    testWidgets('is mandatory: no "Later"; the right code signs the user in and goes home', (tester) async {
      _tallScreen(tester);
      when(() => api.verifyEmailForSession(email: 'sara@example.com', code: '123456'))
          .thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = await pumpPage(tester, const VerifyEmailPage(args: args), storage: storage, api: api);

      expect(find.textContaining('sara@example.com'), findsOneWidget);
      expect(find.byKey(const Key('verify-later')), findsNothing);
      await tester.enterText(_field('verify-code'), '123456');
      await tester.pumpAndSettle();

      verify(() => api.verifyEmailForSession(email: 'sara@example.com', code: '123456')).called(1);
      expect(storage.refresh, 'refresh-1');
      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
      expect(find.text('route:/home'), findsOneWidget);
    });

    testWidgets('a wrong code shows the message, clears the field and keeps the user out', (tester) async {
      _tallScreen(tester);
      when(() => api.verifyEmailForSession(email: any(named: 'email'), code: any(named: 'code'))).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 400, code: 'invalid_or_expired_code'),
      );
      await pumpPage(tester, const VerifyEmailPage(args: args), storage: storage, api: api);

      await tester.enterText(_field('verify-code'), '000000');
      await tester.pumpAndSettle();

      expect(find.text('The code is incorrect or has expired.'), findsOneWidget);
      expect(tester.widget<TextFormField>(_field('verify-code')).controller!.text, isEmpty);
      expect(storage.refresh, isNull);
      expect(find.text('route:/home'), findsNothing);
    });

    testWidgets('opened by a sign-in: shows the note and allows an immediate resend', (tester) async {
      _tallScreen(tester);
      when(() => api.resendVerification('sara@example.com')).thenAnswer((_) async {});
      await pumpPage(
        tester,
        const VerifyEmailPage(args: VerifyEmailArgs(email: 'sara@example.com', password: 'pw', fromSignIn: true)),
        storage: storage,
        api: api,
      );

      expect(find.text('Your email is not verified yet. Enter the code we sent you.'), findsOneWidget);
      await tester.tap(find.byKey(const Key('verify-resend')));
      await tester.pumpAndSettle();

      verify(() => api.resendVerification('sara@example.com')).called(1);
      expect(find.text('We sent a new code if the email is registered.'), findsOneWidget);
    });

    testWidgets('change email sends the password, then the code goes to the new address', (tester) async {
      _tallScreen(tester);
      when(() => api.changeSignUpEmail(email: 'sara@example.com', password: 'abcd1234', newEmail: 'sara@new.com'))
          .thenAnswer((_) async {});
      when(() => api.verifyEmailForSession(email: 'sara@new.com', code: '654321'))
          .thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpPage(tester, const VerifyEmailPage(args: args), storage: storage, api: api);

      await tester.tap(find.byKey(const Key('verify-change-email')));
      await tester.pumpAndSettle();
      await tester.enterText(_field('verify-new-email'), 'sara@new.com');
      await tester.tap(find.byKey(const Key('verify-change-submit')));
      await tester.pumpAndSettle();

      verify(() => api.changeSignUpEmail(email: 'sara@example.com', password: 'abcd1234', newEmail: 'sara@new.com'))
          .called(1);
      expect(find.text('We sent a new code to sara@new.com.'), findsOneWidget);
      expect(find.textContaining('sara@new.com'), findsWidgets);

      // The next code is verified for the NEW email.
      await tester.enterText(_field('verify-code'), '654321');
      await tester.pumpAndSettle();
      verify(() => api.verifyEmailForSession(email: 'sara@new.com', code: '654321')).called(1);
    });

    testWidgets('change email: 429 shows the wait message and keeps the old email', (tester) async {
      _tallScreen(tester);
      when(() => api.changeSignUpEmail(
            email: any(named: 'email'),
            password: any(named: 'password'),
            newEmail: any(named: 'newEmail'),
          )).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 429, code: 'rate_limited'),
      );
      await pumpPage(tester, const VerifyEmailPage(args: args), storage: storage, api: api);

      await tester.tap(find.byKey(const Key('verify-change-email')));
      await tester.pumpAndSettle();
      await tester.enterText(_field('verify-new-email'), 'sara@new.com');
      await tester.tap(find.byKey(const Key('verify-change-submit')));
      await tester.pumpAndSettle();

      expect(find.text('Too many attempts. Wait a moment and try again.'), findsOneWidget);
      expect(find.textContaining('sara@example.com'), findsOneWidget);
    });
  });

  group('OtpSignInPage', () {
    setUp(() {
      when(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          )).thenAnswer(
        (_) async => const OtpRequested(expiresInSeconds: 300, resendAfterSeconds: 0),
      );
    });

    Future<void> sendCode(WidgetTester tester) async {
      await tester.enterText(_field('otp-mobile'), '0512345678');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
    }

    void answerWithLength(int? length, {int resendAfter = 0}) {
      when(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          )).thenAnswer((_) async => OtpRequested(
            expiresInSeconds: 300,
            resendAfterSeconds: resendAfter,
            codeLength: length,
          ));
    }

    String codeText(WidgetTester tester) =>
        tester.widget<TextFormField>(_field('otp-code')).controller!.text;

    void answerWrongCode() {
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenThrow(const ApiException(kind: ApiFailureKind.http, status: 400, code: 'invalid_or_expired_code'));
    }

    testWidgets('codeLength 4: 4 boxes; a pasted longer text keeps 4 digits and submits once', (tester) async {
      _tallScreen(tester);
      answerWithLength(4);
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      expect(find.byKey(const Key('code-box-3')), findsOneWidget);
      expect(find.byKey(const Key('code-box-4')), findsNothing);

      await tester.enterText(_field('otp-code'), '123456');
      await tester.pumpAndSettle();
      verify(() => api.verifyOtp(
            mobile: '+966512345678',
            code: '1234',
            consent: any(named: 'consent'),
          )).called(1);
    });

    testWidgets('codeLength 4: a 3-digit code is not submitted and Verify shows the message', (tester) async {
      _tallScreen(tester);
      answerWithLength(4);
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);

      await tester.enterText(_field('otp-code'), '123');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(find.text('Enter the code from the text message.'), findsOneWidget);
      verifyNever(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          ));
    });

    testWidgets('codeLength 6: 6 boxes; a wrong code clears them and a 4-digit code is rejected', (tester) async {
      _tallScreen(tester);
      answerWithLength(6);
      answerWrongCode();
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      expect(find.byKey(const Key('code-box-5')), findsOneWidget);

      await tester.enterText(_field('otp-code'), '12345678');
      await tester.pumpAndSettle();
      expect(codeText(tester), isEmpty, reason: 'refused code is cleared');
      expect(find.text('The code is incorrect or has expired.'), findsOneWidget);
      final editable = tester.widget<EditableText>(find.descendant(of: _field('otp-code'), matching: find.byType(EditableText)));
      expect(editable.focusNode.hasFocus, isTrue, reason: 'focus back on the first box');

      await tester.enterText(_field('otp-code'), '1234');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(find.text('Enter the code from the text message.'), findsOneWidget);
    });

    testWidgets('no codeLength from the API: 6 boxes (default)', (tester) async {
      _tallScreen(tester);
      answerWithLength(null);
      answerWrongCode();
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      expect(find.byKey(const Key('code-box-5')), findsOneWidget);
      expect(find.byKey(const Key('code-box-6')), findsNothing);

      await tester.enterText(_field('otp-code'), '123');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(find.text('Enter the code from the text message.'), findsOneWidget);
    });

    testWidgets(
        'otp_attempts_exceeded: message, field and Verify disabled, focus on Resend, unlock after resend',
        (tester) async {
      _tallScreen(tester);
      answerWithLength(4, resendAfter: 60); // cooldown running: Resend must still work
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenThrow(const ApiException(
        kind: ApiFailureKind.http,
        status: 400,
        code: 'otp_attempts_exceeded',
      ));
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);

      await tester.enterText(_field('otp-code'), '1111');
      await tester.tap(find.byType(FilledButton));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 100));

      expect(find.text('Too many wrong attempts – request a new code.'), findsOneWidget);
      expect(codeText(tester), isEmpty);
      expect(tester.widget<TextFormField>(_field('otp-code')).enabled, isFalse);
      expect(tester.widget<FilledButton>(find.byType(FilledButton)).onPressed, isNull);
      // PM decision (p11 m3): the API keeps its 60 s gap after a lockout, so Resend is disabled with a countdown.
      var resend = tester.widget<TextButton>(find.byKey(const Key('otp-resend')));
      expect(resend.onPressed, isNull);
      expect(find.textContaining('Resend in '), findsOneWidget);

      await tester.pump(const Duration(seconds: 61));
      resend = tester.widget<TextButton>(find.byKey(const Key('otp-resend')));
      expect(resend.onPressed, isNotNull);
      expect(find.textContaining('Resend in '), findsNothing);
      expect(resend.focusNode!.hasFocus, isTrue, reason: 'focus moves to Resend once it is enabled');

      await tester.tap(find.byKey(const Key('otp-resend')));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 100));
      verify(() => api.requestOtp(mobile: '+966512345678', languageCode: 'en')).called(2);
      expect(tester.widget<TextFormField>(_field('otp-code')).enabled, isTrue);
      expect(tester.widget<FilledButton>(find.byType(FilledButton)).onPressed, isNotNull);
      expect(find.textContaining('Resend in '), findsOneWidget, reason: 'a new 60 s countdown started');
    });

    testWidgets('L-1: the old code is cleared when Resend is pressed; a code typed after the answer stays',
        (tester) async {
      _tallScreen(tester);
      answerWithLength(4, resendAfter: 1);
      // A network failure keeps the typed code, so it is still there when Resend is pressed.
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenThrow(const ApiException(kind: ApiFailureKind.network));
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      await tester.enterText(_field('otp-code'), '1111');
      await tester.pump(const Duration(milliseconds: 100));
      expect(codeText(tester), '1111');
      await tester.pump(const Duration(seconds: 2)); // countdown over

      final answer = Completer<OtpRequested>();
      when(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          )).thenAnswer((_) => answer.future);
      await tester.tap(find.byKey(const Key('otp-resend')));
      await tester.pump();
      expect(codeText(tester), isEmpty, reason: 'old code cleared at the press');

      answer.complete(const OtpRequested(expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 4));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 100));
      await tester.enterText(_field('otp-code'), '2222');
      await tester.pump(const Duration(seconds: 1));
      expect(codeText(tester), '2222', reason: 'nothing wipes the new code');
    });

    testWidgets('lockout then a 429 on Resend shows the rate-limit message and stays locked',
        (tester) async {
      _tallScreen(tester);
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenThrow(const ApiException(
        kind: ApiFailureKind.http,
        status: 400,
        code: 'otp_attempts_exceeded',
      ));
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      await tester.enterText(_field('otp-code'), '111111');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      when(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          )).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 429, code: 'rate_limited'),
      );
      await tester.tap(find.byKey(const Key('otp-resend')));
      await tester.pumpAndSettle();

      expect(find.text('Too many attempts. Wait a moment and try again.'), findsOneWidget);
      expect(tester.widget<TextFormField>(_field('otp-code')).enabled, isFalse);
    });

    testWidgets('an invalid number is rejected', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await tester.enterText(_field('otp-mobile'), '0412345678');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('Enter a valid Saudi mobile number.'), findsOneWidget);
      verifyNever(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          ));
    });

    testWidgets('number is normalized to +966 and the code step opens', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);

      verify(() => api.requestOtp(mobile: '+966512345678', languageCode: 'en')).called(1);
      expect(find.text('We sent the code to +966512345678.'), findsOneWidget);
      expect(find.byKey(const Key('otp-code')), findsOneWidget);
    });

    testWidgets('an existing number signs in without consent', (tester) async {
      _tallScreen(tester);
      when(() => api.verifyOtp(
            mobile: '+966512345678',
            code: '123456',
            consent: any(named: 'consent'),
          )).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);

      await tester.enterText(_field('otp-code'), '123456');
      await tester.pumpAndSettle();

      final consent = verify(() => api.verifyOtp(
            mobile: '+966512345678',
            code: '123456',
            consent: captureAny(named: 'consent'),
          )).captured.single;
      expect(consent, isNull);
      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
    });

    testWidgets('a new number: 400 points to "I\'m new here"; with it the consent is sent',
        (tester) async {
      _tallScreen(tester);
      when(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: any(named: 'consent'),
          )).thenAnswer((invocation) async {
        if (invocation.namedArguments[#consent] == null) throw _validation;
        return testTokens;
      });
      when(() => api.me()).thenAnswer((_) async => testMe());
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);

      await tester.enterText(_field('otp-code'), '123456');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      expect(
        find.text(
          "Turn this on if you don't have an account yet; we'll create one with your number.",
        ),
        findsWidgets,
      );

      await tester.tap(find.byKey(const Key('otp-new')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextFormField).at(1), 'Sara Client');
      await tester.tap(find.byKey(const Key('consent-terms')));
      await tester.tap(find.byKey(const Key('consent-privacy')));
      await tester.pump();
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      final consent = verify(() => api.verifyOtp(
            mobile: any(named: 'mobile'),
            code: any(named: 'code'),
            consent: captureAny(named: 'consent'),
          )).captured.last as ConsentInput?;
      expect(consent?.fullName, 'Sara Client');
      expect(consent?.acceptTerms, isTrue);
      expect(storage.refresh, 'refresh-1');
    });

    testWidgets('429 shows the too-many-attempts message', (tester) async {
      _tallScreen(tester);
      when(() => api.requestOtp(
            mobile: any(named: 'mobile'),
            languageCode: any(named: 'languageCode'),
          )).thenThrow(
        const ApiException(kind: ApiFailureKind.http, status: 429, code: 'rate_limited'),
      );
      await pumpPage(tester, const OtpSignInPage(), storage: storage, api: api);
      await sendCode(tester);
      expect(find.text('Too many attempts. Wait a moment and try again.'), findsOneWidget);
    });
  });

  group('ForgotPasswordPage', () {
    testWidgets('email step then reset step; success goes to sign-in', (tester) async {
      _tallScreen(tester);
      when(() => api.forgotPassword('sara@example.com')).thenAnswer((_) async {});
      when(() => api.resetPassword(token: 'tok-123', newPassword: 'abcd1234'))
          .thenAnswer((_) async {});
      await pumpPage(tester, const ForgotPasswordPage(), storage: storage, api: api);

      await tester.enterText(_field('forgot-email'), 'sara@example.com');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();
      verify(() => api.forgotPassword('sara@example.com')).called(1);
      expect(find.byKey(const Key('reset-token')), findsOneWidget);

      await tester.enterText(_field('reset-token'), 'tok-123');
      await tester.enterText(_field('reset-password'), 'abcd1234');
      await tester.enterText(_field('reset-confirm'), 'abcd1234');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      verify(() => api.resetPassword(token: 'tok-123', newPassword: 'abcd1234')).called(1);
      expect(find.text('route:/sign-in'), findsOneWidget);
    });

    testWidgets('an expired token shows the localized message', (tester) async {
      _tallScreen(tester);
      when(() => api.resetPassword(token: any(named: 'token'), newPassword: any(named: 'newPassword')))
          .thenThrow(const ApiException(
        kind: ApiFailureKind.http,
        status: 400,
        code: 'invalid_or_expired_token',
      ));
      await pumpPage(tester, const ForgotPasswordPage(), storage: storage, api: api);

      await tester.tap(find.byKey(const Key('forgot-have-code')));
      await tester.pumpAndSettle();
      await tester.enterText(_field('reset-token'), 'old');
      await tester.enterText(_field('reset-password'), 'abcd1234');
      await tester.enterText(_field('reset-confirm'), 'abcd1234');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('The code is incorrect or has expired. Request a new one.'), findsOneWidget);
      expect(find.text('route:/sign-in'), findsNothing);
    });

    testWidgets('a weak new password is rejected locally', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const ForgotPasswordPage(), storage: storage, api: api);
      await tester.tap(find.byKey(const Key('forgot-have-code')));
      await tester.pumpAndSettle();

      await tester.enterText(_field('reset-token'), 'tok');
      await tester.enterText(_field('reset-password'), 'short');
      await tester.enterText(_field('reset-confirm'), 'short');
      await tester.tap(find.byType(FilledButton));
      await tester.pumpAndSettle();

      expect(find.text('The password must be at least 8 characters.'), findsOneWidget);
      verifyNever(() => api.resetPassword(token: any(named: 'token'), newPassword: any(named: 'newPassword')));
    });
  });

  group('Arabic', () {
    testWidgets('sign-up is RTL with Arabic labels', (tester) async {
      _tallScreen(tester);
      await pumpPage(tester, const SignUpPage(), storage: storage, api: api, locale: const Locale('ar'));

      expect(find.text('إنشاء حساب'), findsWidgets);
      expect(find.text('الاسم الكامل'), findsOneWidget);
      expect(currentDirection(tester), TextDirection.rtl);
    });
  });
}
