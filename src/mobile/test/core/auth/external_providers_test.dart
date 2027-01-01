import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/auth/external_providers.dart';

void main() {
  test('sha256Hex matches the known vector for "abc"', () {
    expect(
      sha256Hex('abc'),
      'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad',
    );
  });

  test('nonce is URL-safe, unpadded, long enough and different each time', () {
    final a = generateNonce();
    final b = generateNonce();
    expect(a, isNot(b));
    expect(a.length, greaterThanOrEqualTo(43)); // 32 bytes in base64url without padding
    expect(a, matches(RegExp(r'^[A-Za-z0-9_-]+$')));
  });

  test('nonce is deterministic for a seeded generator (injectable for tests)', () {
    expect(generateNonce(Random(1)), generateNonce(Random(1)));
  });

  test('providers are "not configured" when the dart-define IDs are empty', () {
    expect(GoogleIdentityProvider(serverClientId: '').isConfigured, isFalse);
    expect(GoogleIdentityProvider(serverClientId: 'web-client-id').isConfigured, isTrue);
    expect(AppleIdentityProvider(clientId: '').isConfigured, isFalse);
    expect(AppleIdentityProvider(clientId: 'sa.masar.client').isConfigured, isTrue);
  });

  test('authenticate on an unconfigured provider throws notConfigured, not a plugin error', () {
    expect(
      GoogleIdentityProvider(serverClientId: '').authenticate(),
      throwsA(isA<ExternalSignInException>()
          .having((e) => e.failure, 'failure', ExternalFailure.notConfigured)),
    );
    expect(
      AppleIdentityProvider(clientId: '').authenticate(),
      throwsA(isA<ExternalSignInException>()
          .having((e) => e.failure, 'failure', ExternalFailure.notConfigured)),
    );
  });

  test('signOutExternal is a silent no-op when not configured (no plugin call, no throw)', () async {
    await GoogleIdentityProvider(serverClientId: '').signOutExternal();
    await AppleIdentityProvider(clientId: 'x').signOutExternal();
  });

  test('Apple is offered on iOS only (default test platform is Android)', () {
    expect(AppleIdentityProvider(clientId: 'x').isSupportedOnPlatform, isFalse);
    expect(GoogleIdentityProvider(serverClientId: 'x').isSupportedOnPlatform, isTrue);
  });
}
