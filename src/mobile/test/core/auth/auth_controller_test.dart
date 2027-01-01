import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:mocktail/mocktail.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../../support/test_support.dart';

const _unauthorized = ApiException(kind: ApiFailureKind.http, status: 401);

late SharedPreferences _prefs;

ProviderContainer _container(FakeTokenStorage storage, MockAuthApi api) {
  final container = ProviderContainer(
    overrides: [
      sharedPreferencesProvider.overrideWithValue(_prefs),
      tokenStorageProvider.overrideWithValue(storage),
      authApiProvider.overrideWithValue(api),
    ],
  );
  addTearDown(container.dispose);
  return container;
}

/// Reads the controller and waits until the session restore has finished.
Future<AuthState> _settled(ProviderContainer container) async {
  container.listen(authControllerProvider, (_, __) {});
  for (var i = 0; i < 20; i++) {
    await Future<void>.delayed(Duration.zero);
    final state = container.read(authControllerProvider);
    if (state is! AuthUnknown) return state;
  }
  return container.read(authControllerProvider);
}

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi api;

  setUp(() async {
    SharedPreferences.setMockInitialValues({});
    _prefs = await SharedPreferences.getInstance();
    storage = FakeTokenStorage();
    api = MockAuthApi();
  });

  group('restore session', () {
    test('no stored token -> signedOut, /me not called', () async {
      final container = _container(storage, api);
      expect(await _settled(container), isA<AuthSignedOut>());
      verifyNever(() => api.me());
    });

    test('stored token + /me as client -> signedIn', () async {
      storage.refresh = 'r';
      when(() => api.me()).thenAnswer((_) async => testMe());
      final state = await _settled(_container(storage, api));
      expect(state, isA<AuthSignedIn>());
      expect((state as AuthSignedIn).me.fullName, 'Test Client');
    });

    test('stored token + /me as admin -> wrongRole', () async {
      storage.refresh = 'r';
      when(() => api.me()).thenAnswer((_) async => testMe(roles: ['Admin']));
      expect(await _settled(_container(storage, api)), isA<AuthWrongRole>());
    });

    test('rejected session (401) -> signedOut and storage cleared', () async {
      storage
        ..access = 'a'
        ..refresh = 'r';
      when(() => api.me()).thenThrow(_unauthorized);
      expect(await _settled(_container(storage, api)), isA<AuthSignedOut>());
      expect(storage.refresh, isNull);
    });

    test('offline at start -> signedOut but tokens kept', () async {
      storage.refresh = 'r';
      when(() => api.me()).thenThrow(const ApiException(kind: ApiFailureKind.network));
      expect(await _settled(_container(storage, api)), isA<AuthSignedOut>());
      expect(storage.refresh, 'r');
    });
  });

  group('signIn', () {
    test('success -> tokens saved, signedIn', () async {
      when(() => api.login('c@example.com', 'pw')).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = _container(storage, api);
      await _settled(container);

      await container.read(authControllerProvider.notifier).signIn('c@example.com', 'pw');

      expect(container.read(authControllerProvider), isA<AuthSignedIn>());
      expect(storage.access, 'access-1');
      expect(storage.refresh, 'refresh-1');
    });

    test('401 -> throws, stays signedOut, nothing stored', () async {
      when(() => api.login('c@example.com', 'bad')).thenThrow(_unauthorized);
      final container = _container(storage, api);
      await _settled(container);

      await expectLater(
        container.read(authControllerProvider.notifier).signIn('c@example.com', 'bad'),
        throwsA(isA<ApiException>().having((e) => e.status, 'status', 401)),
      );

      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
      expect(storage.access, isNull);
    });

    test('non-client role -> wrongRole', () async {
      when(() => api.login('a@example.com', 'pw')).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenAnswer((_) async => testMe(roles: ['Admin']));
      final container = _container(storage, api);
      await _settled(container);

      await container.read(authControllerProvider.notifier).signIn('a@example.com', 'pw');

      expect(container.read(authControllerProvider), isA<AuthWrongRole>());
    });

    test('/me fails after login -> tokens cleared, error rethrown', () async {
      when(() => api.login('c@example.com', 'pw')).thenAnswer((_) async => testTokens);
      when(() => api.me()).thenThrow(const ApiException(kind: ApiFailureKind.timeout));
      final container = _container(storage, api);
      await _settled(container);

      await expectLater(
        container.read(authControllerProvider.notifier).signIn('c@example.com', 'pw'),
        throwsA(isA<ApiException>()),
      );
      expect(storage.refresh, isNull);
    });
  });

  group('signOut and session expiry', () {
    test('signOut calls logout with the refresh token and clears storage', () async {
      storage
        ..access = 'a'
        ..refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.logout('r1')).thenAnswer((_) async {});
      final container = _container(storage, api);
      await _settled(container);

      await container.read(authControllerProvider.notifier).signOut();

      verify(() => api.logout('r1')).called(1);
      expect(storage.refresh, isNull);
      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
    });

    test('signOut still signs out locally when logout fails (offline)', () async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.logout('r1')).thenThrow(const ApiException(kind: ApiFailureKind.network));
      final container = _container(storage, api);
      await _settled(container);

      await container.read(authControllerProvider.notifier).signOut();

      expect(storage.refresh, isNull);
      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
    });

    test('session-expired signal signs the user out', () async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = _container(storage, api);
      expect(await _settled(container), isA<AuthSignedIn>());

      container.read(sessionExpiredProvider.notifier).fire();

      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
    });

    test('refresh refused for an unverified email: signed out WITH the email of the signed-in user (p8 M7)', () async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      final container = _container(storage, api);
      expect(await _settled(container), isA<AuthSignedIn>());

      container.read(emailNotVerifiedProvider.notifier).fire();

      final state = container.read(authControllerProvider);
      expect(state, isA<AuthSignedOut>());
      expect((state as AuthSignedOut).unverifiedEmail, 'client@example.com');
    });

    test('cold start: the email comes from the remembered one; unknown email falls back to plain sign-out', () async {
      final container = _container(storage, api);
      expect(await _settled(container), isA<AuthSignedOut>());
      container.read(emailNotVerifiedProvider.notifier).fire();
      expect((container.read(authControllerProvider) as AuthSignedOut).unverifiedEmail, isNull);

      await _prefs.setString(lastSessionEmailKey, 'saved@example.com');
      container.read(emailNotVerifiedProvider.notifier).fire();
      expect((container.read(authControllerProvider) as AuthSignedOut).unverifiedEmail, 'saved@example.com');

      container.read(authControllerProvider.notifier).dismissUnverified();
      expect((container.read(authControllerProvider) as AuthSignedOut).unverifiedEmail, isNull);
    });

    test('signing in remembers the email; signing out forgets it', () async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.logout('r1')).thenAnswer((_) async {});
      final container = _container(storage, api);
      await _settled(container);
      await Future<void>.delayed(Duration.zero);
      expect(_prefs.getString(lastSessionEmailKey), 'client@example.com');

      await container.read(authControllerProvider.notifier).signOut();
      expect(_prefs.getString(lastSessionEmailKey), isNull);
    });
  });

  group('p14 Google account chooser: provider sign-out when leaving Masar (never disconnect)', () {
    late FakeExternalProvider google;

    ProviderContainer withGoogle() {
      google = FakeExternalProvider(Providers.google);
      final container = ProviderContainer(
        overrides: [
          sharedPreferencesProvider.overrideWithValue(_prefs),
          tokenStorageProvider.overrideWithValue(storage),
          authApiProvider.overrideWithValue(api),
          externalProvidersProvider.overrideWithValue({Providers.google: google}),
        ],
      );
      addTearDown(container.dispose);
      return container;
    }

    Future<ProviderContainer> signedIn() async {
      storage.refresh = 'r1';
      when(() => api.me()).thenAnswer((_) async => testMe());
      when(() => api.logout(any())).thenAnswer((_) async {});
      final container = withGoogle();
      expect(await _settled(container), isA<AuthSignedIn>());
      return container;
    }

    test('signOut calls the provider sign-out once', () async {
      final container = await signedIn();
      await container.read(authControllerProvider.notifier).signOut();
      expect(google.signOutCalls, 1);
      expect(google.disconnectCalls, 0);
    });

    test('account deletion (clearLocalSession) calls it once', () async {
      final container = await signedIn();
      await container.read(authControllerProvider.notifier).clearLocalSession();
      expect(google.signOutCalls, 1);
      expect(google.disconnectCalls, 0);
      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
    });

    test('session loss (expired / refused refresh) calls it once each', () async {
      final container = await signedIn();
      container.read(sessionExpiredProvider.notifier).fire();
      await Future<void>.delayed(Duration.zero);
      expect(google.signOutCalls, 1);

      container.read(emailNotVerifiedProvider.notifier).fire();
      await Future<void>.delayed(Duration.zero);
      expect(google.signOutCalls, 2);
      expect(google.disconnectCalls, 0);
    });

    test('a plugin error never breaks sign-out', () async {
      final container = await signedIn();
      google.throwOnSignOut = true;
      await container.read(authControllerProvider.notifier).signOut();
      expect(google.signOutCalls, 1);
      expect(storage.refresh, isNull);
      expect(container.read(authControllerProvider), isA<AuthSignedOut>());
    });
  });
}
