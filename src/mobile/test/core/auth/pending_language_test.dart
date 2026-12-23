import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/features/account/application/language_sync.dart';
import 'package:mocktail/mocktail.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../support/test_support.dart';

/// p5 M4: the language picked last (onboarding or sign-in screen) wins and is saved with `PATCH /me`.
void main() {
  late SharedPreferences prefs;
  late FakeTokenStorage storage;
  late MockAuthApi api;
  late MockAccountApi account;

  Future<ProviderContainer> start(Map<String, Object> initial) async {
    SharedPreferences.setMockInitialValues(initial);
    prefs = await SharedPreferences.getInstance();
    storage = FakeTokenStorage();
    api = MockAuthApi();
    account = MockAccountApi();
    final container = ProviderContainer(
      overrides: [
        sharedPreferencesProvider.overrideWithValue(prefs),
        tokenStorageProvider.overrideWithValue(storage),
        authApiProvider.overrideWithValue(api),
        accountApiProvider.overrideWithValue(account),
      ],
    );
    addTearDown(container.dispose);
    return container;
  }

  Future<void> settle(ProviderContainer container) async {
    container.listen(authControllerProvider, (_, __) {});
    for (var i = 0; i < 20; i++) {
      await Future<void>.delayed(Duration.zero);
      if (container.read(authControllerProvider) is! AuthUnknown) return;
    }
  }

  /// Stubs `PATCH /me`: a [Me] answers, an [ApiException] is thrown.
  void stubPatch(Object result) {
    Future<Me> call() => account.updateProfile(
          fullName: any(named: 'fullName'),
          languageCode: any(named: 'languageCode'),
        );
    if (result is ApiException) {
      when(call).thenThrow(result);
    } else {
      when(call).thenAnswer((_) async => result as Me);
    }
  }

  test('changing the language while signed out keeps it as pending and does not call the API', () async {
    final container = await start({});
    await settle(container);

    final ok = await container.read(languageSyncProvider).change('en');

    expect(ok, isTrue);
    expect(prefs.getString(pendingLanguageKey), 'en');
    expect(prefs.getString('app_locale'), 'en');
    verifyNever(() => account.updateProfile(
          fullName: any(named: 'fullName'),
          languageCode: any(named: 'languageCode'),
        ));
  });

  test('after sign-in the pending language wins: PATCH /me is sent and the device language stays', () async {
    final container = await start({'app_locale': 'en', pendingLanguageKey: 'en'});
    await settle(container);
    when(() => api.me()).thenAnswer((_) async => testMe()); // account language is ar
    stubPatch(testMe(preferredLanguage: 'EN'));

    await container.read(authControllerProvider.notifier).startSession(testTokens);

    verify(() => account.updateProfile(fullName: 'Test Client', languageCode: 'en')).called(1);
    expect(prefs.getString(pendingLanguageKey), isNull);
    expect(container.read(localeControllerProvider).languageCode, 'en');
    expect(container.read(authControllerProvider), isA<AuthSignedIn>());
  });

  test('a failed PATCH does not block sign-in; the pending language is kept for the next start', () async {
    final container = await start({'app_locale': 'en', pendingLanguageKey: 'en'});
    await settle(container);
    when(() => api.me()).thenAnswer((_) async => testMe());
    stubPatch(const ApiException(kind: ApiFailureKind.network));

    await container.read(authControllerProvider.notifier).startSession(testTokens);

    expect(container.read(authControllerProvider), isA<AuthSignedIn>());
    expect(prefs.getString(pendingLanguageKey), 'en');
    expect(container.read(localeControllerProvider).languageCode, 'en');
  });

  test('next start with a stored session retries the pending save', () async {
    SharedPreferences.setMockInitialValues({'app_locale': 'en', pendingLanguageKey: 'en'});
    prefs = await SharedPreferences.getInstance();
    storage = FakeTokenStorage(refresh: 'r1');
    api = MockAuthApi();
    account = MockAccountApi();
    when(() => api.me()).thenAnswer((_) async => testMe());
    stubPatch(testMe(preferredLanguage: 'EN'));
    final container = ProviderContainer(overrides: [
      sharedPreferencesProvider.overrideWithValue(prefs),
      tokenStorageProvider.overrideWithValue(storage),
      authApiProvider.overrideWithValue(api),
      accountApiProvider.overrideWithValue(account),
    ]);
    addTearDown(container.dispose);

    await settle(container);
    await Future<void>.delayed(Duration.zero);

    verify(() => account.updateProfile(fullName: 'Test Client', languageCode: 'en')).called(1);
    expect(prefs.getString(pendingLanguageKey), isNull);
  });

  test('without a pending language the server language still replaces the device language', () async {
    final container = await start({'app_locale': 'en'});
    await settle(container);
    when(() => api.me()).thenAnswer((_) async => testMe()); // ar

    await container.read(authControllerProvider.notifier).startSession(testTokens);

    expect(container.read(localeControllerProvider).languageCode, 'ar');
    verifyNever(() => account.updateProfile(
          fullName: any(named: 'fullName'),
          languageCode: any(named: 'languageCode'),
        ));
  });
}
