import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/account/account_api.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/features/account/presentation/account_page.dart';
import 'package:masar_client/features/account/presentation/delete_account_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/test_support.dart';

void _tallScreen(WidgetTester tester) {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = const Size(800, 2600);
  addTearDown(tester.view.resetPhysicalSize);
  addTearDown(tester.view.resetDevicePixelRatio);
}

Finder _passwordField(String key) => find.descendant(
      of: find.byKey(Key(key)),
      matching: find.byType(TextFormField),
    );

ApiException _http(int status, String code) =>
    ApiException(kind: ApiFailureKind.http, status: status, code: code);

LoginMethods _methods({
  bool password = true,
  String? mobile,
  List<String> linked = const [],
}) =>
    LoginMethods(
      hasPassword: password,
      mobile: mobile,
      logins: [
        for (final p in linked)
          LinkedLogin(
            provider: p,
            email: '$p@example.com',
            emailVerified: true,
            linkedAt: DateTime.utc(2026, 12, 20),
          ),
      ],
    );

Me _me({String language = 'AR', String name = 'Test Client'}) => Me(
      id: '11111111-1111-1111-1111-111111111111',
      fullName: name,
      email: 'client@example.com',
      emailConfirmed: true,
      preferredLanguage: language,
      status: 'ACTIVE',
      roles: const ['Client'],
    );

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;
  late MockAccountApi account;

  setUpAll(() {
    registerFallbackValue(const PasswordProof('x'));
  });

  setUp(() {
    storage = FakeTokenStorage(refresh: 'r1');
    api = MockAuthApi();
    account = MockAccountApi();
    when(() => api.me()).thenAnswer((_) async => testMe());
  });

  group('AccountPage', () {
    testWidgets('shows the profile and the sign-in methods', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods())
          .thenAnswer((_) async => _methods(mobile: '+966512345678', linked: ['google']));
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      expect(
        tester.widget<TextFormField>(find.byKey(const Key('account-name'))).controller?.text,
        'Test Client',
      );
      expect(find.text('client@example.com'), findsOneWidget);
      expect(find.text('+966512345678'), findsOneWidget);
      expect(find.text('google@example.com'), findsOneWidget);
      expect(find.byKey(const Key('unlink-google')), findsOneWidget);
      // Apple is not configured in tests: "not set up", and the link button is disabled.
      expect(find.text('Not set up in this build yet.'), findsOneWidget);
      expect(tester.widget<TextButton>(find.byKey(const Key('link-apple'))).onPressed, isNull);
    });

    testWidgets('saving the name sends PATCH /me with the current language', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.updateProfile(
            fullName: any(named: 'fullName'),
            languageCode: any(named: 'languageCode'),
          )).thenAnswer((_) async => _me(name: 'New Name'));
      final container = await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
      );

      await tester.enterText(find.byKey(const Key('account-name')), 'New Name');
      await tester.tap(find.widgetWithText(FilledButton, 'Save'));
      await tester.pumpAndSettle();

      verify(() => account.updateProfile(fullName: 'New Name', languageCode: 'ar')).called(1);
      expect(find.text('Saved.'), findsOneWidget);
      expect((container.read(authControllerProvider) as AuthSignedIn).me.fullName, 'New Name');
    });

    testWidgets('a too-short name is rejected', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      await tester.enterText(find.byKey(const Key('account-name')), 'A');
      await tester.tap(find.widgetWithText(FilledButton, 'Save'));
      await tester.pumpAndSettle();

      expect(find.text('Enter your full name.'), findsOneWidget);
      verifyNever(() => account.updateProfile(
            fullName: any(named: 'fullName'),
            languageCode: any(named: 'languageCode'),
          ));
    });

    testWidgets('switching language flips the screen and saves EN to the account', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.updateProfile(
            fullName: any(named: 'fullName'),
            languageCode: any(named: 'languageCode'),
          )).thenAnswer((_) async => _me(language: 'EN'));
      final container = await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
        locale: const Locale('ar'),
      );
      expect(currentDirection(tester), TextDirection.rtl);

      await tester.tap(find.text('English'));
      await tester.pumpAndSettle();

      verify(() => account.updateProfile(fullName: 'Test Client', languageCode: 'en')).called(1);
      expect(currentDirection(tester), TextDirection.ltr);
      expect((container.read(authControllerProvider) as AuthSignedIn).me.languageCode, 'en');
    });

    testWidgets('a failed language save keeps the device language and says so', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.updateProfile(
            fullName: any(named: 'fullName'),
            languageCode: any(named: 'languageCode'),
          )).thenThrow(const ApiException(kind: ApiFailureKind.network));
      await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
        locale: const Locale('ar'),
      );

      await tester.tap(find.text('English'));
      // Not pumpAndSettle: it would run past the snackbar's 4 s and dismiss it.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));

      expect(currentDirection(tester), TextDirection.ltr);
      expect(
        find.text("The language changed on this device, but couldn't be saved to your account."),
        findsOneWidget,
      );
    });

    testWidgets('a failed logins load shows retry', (tester) async {
      _tallScreen(tester);
      var calls = 0;
      when(() => account.loginMethods()).thenAnswer((_) async {
        calls++;
        if (calls == 1) throw const ApiException(kind: ApiFailureKind.network);
        return _methods();
      });
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      expect(find.text("Couldn't load your sign-in methods."), findsOneWidget);
      await tester.tap(find.byKey(const Key('logins-retry')));
      await tester.pumpAndSettle();
      expect(find.text("Couldn't load your sign-in methods."), findsNothing);
      expect(find.text('Password'), findsOneWidget);
    });

    testWidgets('unlinking asks to confirm, then re-authenticates, then calls DELETE with the token',
        (tester) async {
      _tallScreen(tester);
      var loads = 0;
      when(() => account.loginMethods()).thenAnswer((_) async {
        loads++;
        return loads == 1 ? _methods(linked: ['google']) : _methods();
      });
      when(() => account.reauth(any())).thenAnswer((_) async => 'rt-1');
      when(() => account.unlinkLogin(provider: 'google', reauthToken: 'rt-1'))
          .thenAnswer((_) async {});
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      await tester.tap(find.byKey(const Key('unlink-google')));
      await tester.pumpAndSettle();
      expect(find.text('Unlink this account?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('unlink-confirm')));
      await tester.pumpAndSettle();

      expect(find.text("Confirm it's you"), findsOneWidget);
      await tester.enterText(_passwordField('reauth-password'), 'my-password');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      final proof = verify(() => account.reauth(captureAny())).captured.single as PasswordProof;
      expect(proof.password, 'my-password');
      verify(() => account.unlinkLogin(provider: 'google', reauthToken: 'rt-1')).called(1);
      expect(find.text('Account unlinked.'), findsOneWidget);
      expect(find.byKey(const Key('unlink-google')), findsNothing, reason: 'list reloaded');
    });

    testWidgets('a wrong password in the re-auth sheet does not unlink or sign out', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods(linked: ['google']));
      when(() => account.reauth(any())).thenThrow(_http(401, 'invalid_credentials'));
      final container = await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
      );

      await tester.tap(find.byKey(const Key('unlink-google')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('unlink-confirm')));
      await tester.pumpAndSettle();
      await tester.enterText(_passwordField('reauth-password'), 'wrong');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      expect(
        find.text("We couldn't confirm your identity. Check your details and try again."),
        findsOneWidget,
      );
      verifyNever(() => account.unlinkLogin(
            provider: any(named: 'provider'),
            reauthToken: any(named: 'reauthToken'),
          ));
      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
    });

    testWidgets('unlinking the last method shows the server rule (422 last_sign_in_method)',
        (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods(linked: ['google']));
      when(() => account.reauth(any())).thenAnswer((_) async => 'rt-1');
      when(() => account.unlinkLogin(provider: 'google', reauthToken: 'rt-1'))
          .thenThrow(_http(422, 'last_sign_in_method'));
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      await tester.tap(find.byKey(const Key('unlink-google')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('unlink-confirm')));
      await tester.pumpAndSettle();
      await tester.enterText(_passwordField('reauth-password'), 'pw');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      expect(find.text("You can't remove your last sign-in method."), findsOneWidget);
      expect(find.byKey(const Key('unlink-google')), findsOneWidget, reason: 'still linked');
    });

    testWidgets('the re-auth sheet says so when no confirmation method exists', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods())
          .thenAnswer((_) async => _methods(password: false, linked: ['google']));
      await pumpPage(tester, const AccountPage(), storage: storage, api: api, account: account);

      await tester.tap(find.byKey(const Key('unlink-google')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('unlink-confirm')));
      await tester.pumpAndSettle();

      // No password, no confirmed mobile, and Google is not configured in this test.
      expect(
        find.text('No confirmation method is available. Add a confirmed mobile number or a password.'),
        findsOneWidget,
      );
    });

    testWidgets('linking Google sends the provider token; 409 shows the already-linked message',
        (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.linkLogin(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            reauthToken: any(named: 'reauthToken'),
          )).thenThrow(_http(409, 'provider_already_linked'));
      final google = FakeExternalProvider(
        Providers.google,
        credential: const ExternalCredential(provider: 'google', idToken: 'jwt', nonce: 'n1'),
      );
      await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
        providers: {Providers.google: google},
      );

      await tester.tap(find.byKey(const Key('link-google')));
      await tester.pumpAndSettle();

      expect(
        find.text('This account is already linked to another user, or you already have a linked account from this provider.'),
        findsOneWidget,
      );
    });

    testWidgets('linking Google succeeds and reloads the list', (tester) async {
      _tallScreen(tester);
      var loads = 0;
      when(() => account.loginMethods()).thenAnswer((_) async {
        loads++;
        return loads == 1 ? _methods() : _methods(linked: ['google']);
      });
      when(() => account.linkLogin(
            provider: 'google',
            idToken: 'jwt',
            nonce: 'n1',
            reauthToken: any(named: 'reauthToken'),
          )).thenAnswer((_) async => _methods(linked: ['google']));
      final google = FakeExternalProvider(
        Providers.google,
        credential: const ExternalCredential(provider: 'google', idToken: 'jwt', nonce: 'n1'),
      );
      await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
        providers: {Providers.google: google},
      );

      await tester.tap(find.byKey(const Key('link-google')));
      await tester.pumpAndSettle();

      expect(find.text('Account linked.'), findsOneWidget);
      expect(find.byKey(const Key('unlink-google')), findsOneWidget);
    });

    testWidgets('the delete entry opens the delete screen', (tester) async {
      _tallScreen(tester);
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      final container = await pumpPage(
        tester,
        const AccountPage(),
        storage: storage,
        api: api,
        account: account,
      );

      await tester.tap(find.byKey(const Key('account-delete')));
      await tester.pumpAndSettle();
      expect(find.text('route:/account/delete'), findsOneWidget);
      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
    });
  });

  group('DeleteAccountPage', () {
    Future<ProviderContainerHandle> open(WidgetTester tester) async {
      _tallScreen(tester);
      final container = await pumpPage(
        tester,
        const DeleteAccountPage(),
        storage: storage,
        api: api,
        account: account,
      );
      return ProviderContainerHandle(container);
    }

    testWidgets('the button stays disabled until the confirmation is ticked', (tester) async {
      await open(tester);
      expect(
        tester.widget<FilledButton>(find.byType(FilledButton)).onPressed,
        isNull,
      );
      await tester.tap(find.byKey(const Key('delete-confirm')));
      await tester.pump();
      expect(
        tester.widget<FilledButton>(find.byType(FilledButton)).onPressed,
        isNotNull,
      );
    });

    testWidgets('password re-auth, then DELETE /me with the token, then local sign-out',
        (tester) async {
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.reauth(any())).thenAnswer((_) async => 'rt-9');
      when(() => account.deleteAccount(reauthToken: 'rt-9')).thenAnswer((_) async {});
      final handle = await open(tester);

      await tester.tap(find.byKey(const Key('delete-confirm')));
      await tester.pump();
      await tester.tap(find.byType(FilledButton));
      // The Delete button shows a spinner while the re-auth sheet is open, so pumpAndSettle would never finish.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.enterText(_passwordField('reauth-password'), 'my-password');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      verify(() => account.deleteAccount(reauthToken: 'rt-9')).called(1);
      expect(handle.container.read(authControllerProvider), isA<AuthSignedOut>());
      expect(storage.refresh, isNull);
      expect(storage.clearCount, greaterThan(0));
      verifyNever(() => api.logout(any()));
    });

    testWidgets('OTP re-auth for an account without a password', (tester) async {
      when(() => account.loginMethods())
          .thenAnswer((_) async => _methods(password: false, mobile: '+966512345678'));
      when(() => account.requestReauthOtp()).thenAnswer((_) async =>
          const OtpRequested(expiresInSeconds: 300, resendAfterSeconds: 60, codeLength: 4));
      when(() => account.reauth(any())).thenAnswer((_) async => 'rt-2');
      when(() => account.deleteAccount(reauthToken: 'rt-2')).thenAnswer((_) async {});
      final handle = await open(tester);

      await tester.tap(find.byKey(const Key('delete-confirm')));
      await tester.pump();
      await tester.tap(find.byType(FilledButton));
      // The Delete button shows a spinner while the re-auth sheet is open, so pumpAndSettle would never finish.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pump(const Duration(milliseconds: 500));

      await tester.tap(find.byKey(const Key('reauth-send-code')));
      // Still no pumpAndSettle: the Delete button behind the sheet keeps its spinner.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      verify(() => account.requestReauthOtp()).called(1);
      expect(find.text('We sent the code to your mobile.'), findsOneWidget);

      // codeLength 4 from the API: the field holds 4 digits, not 6.
      await tester.enterText(find.byKey(const Key('reauth-code')), '1234567');
      expect(tester.widget<TextFormField>(find.byKey(const Key('reauth-code'))).controller!.text,
          '1234');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      final proof = verify(() => account.reauth(captureAny())).captured.single as OtpProof;
      expect(proof.code, '1234');
      expect(handle.container.read(authControllerProvider), isA<AuthSignedOut>());
    });

    testWidgets('409 account_has_active_services shows the blocked state and keeps the session',
        (tester) async {
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      when(() => account.reauth(any())).thenAnswer((_) async => 'rt-3');
      when(() => account.deleteAccount(reauthToken: 'rt-3'))
          .thenThrow(_http(409, 'account_has_active_services'));
      final handle = await open(tester);
      // The page never reads the auth state before the end: start the session restore now.
      handle.container.listen(authControllerProvider, (_, __) {});
      await tester.pump();
      await tester.pump();

      await tester.tap(find.byKey(const Key('delete-confirm')));
      await tester.pump();
      await tester.tap(find.byType(FilledButton));
      // The Delete button shows a spinner while the re-auth sheet is open, so pumpAndSettle would never finish.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pump(const Duration(milliseconds: 500));
      await tester.enterText(_passwordField('reauth-password'), 'pw');
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('delete-blocked')), findsOneWidget);
      expect(find.textContaining('services in progress'), findsOneWidget);
      expect(handle.container.read(authControllerProvider), isA<AuthSignedIn>());
      expect(storage.refresh, 'r1');
    });

    testWidgets('closing the re-auth sheet deletes nothing', (tester) async {
      when(() => account.loginMethods()).thenAnswer((_) async => _methods());
      await open(tester);

      await tester.tap(find.byKey(const Key('delete-confirm')));
      await tester.pump();
      await tester.tap(find.byType(FilledButton));
      // The Delete button shows a spinner while the re-auth sheet is open, so pumpAndSettle would never finish.
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 500));
      await tester.pump(const Duration(milliseconds: 500));
      // Tap outside the sheet to dismiss it.
      await tester.tapAt(const Offset(10, 10));
      await tester.pumpAndSettle();

      verifyNever(() => account.deleteAccount(reauthToken: any(named: 'reauthToken')));
    });
  });
}

/// Small holder so helper functions can return the container next to nothing else.
class ProviderContainerHandle {
  ProviderContainerHandle(this.container);
  final ProviderContainer container;
}
