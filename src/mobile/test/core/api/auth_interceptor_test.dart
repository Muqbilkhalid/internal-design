import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/auth_interceptor.dart';
import 'package:masar_client/core/auth/auth_models.dart';

import '../../support/test_support.dart';

/// Answers 200 for `Bearer new-access`, 401 for anything else. No network.
class _FakeAdapter implements HttpClientAdapter {
  int requests = 0;
  bool challenge = false; // 401 carries WWW-Authenticate (the token itself was refused)

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests++;
    final ok = options.headers['Authorization'] == 'Bearer new-access';
    return ResponseBody.fromString(
      jsonEncode(ok ? {'ok': true} : {'title': 'Unauthorized'}),
      ok ? 200 : 401,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
        if (!ok && challenge) 'www-authenticate': ['Bearer error="invalid_token"'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  late FakeTokenStorage storage;
  late _FakeAdapter adapter;
  late Dio dio;
  late int refreshCalls;
  late int expiredCalls;

  Dio build(Future<AuthTokens> Function(String) refresh) {
    final d = Dio(BaseOptions(baseUrl: 'http://test.local'));
    d.httpClientAdapter = adapter;
    d.interceptors.add(
      AuthInterceptor(
        dio: d,
        storage: storage,
        refresh: (token) {
          refreshCalls++;
          return refresh(token);
        },
        onSessionExpired: () async {
          expiredCalls++;
          await storage.clear();
        },
      ),
    );
    return d;
  }

  setUp(() {
    storage = FakeTokenStorage(access: 'old-access', refresh: 'refresh-1');
    adapter = _FakeAdapter();
    refreshCalls = 0;
    expiredCalls = 0;
  });

  test('adds the Bearer token', () async {
    storage.access = 'new-access';
    dio = build((_) async => throw StateError('no refresh expected'));
    final response = await dio.get<dynamic>('/ping');
    expect(response.statusCode, 200);
    expect(refreshCalls, 0);
  });

  test('L-2: a 401 WITHOUT WWW-Authenticate on /me/reauth (wrong proof) is not refreshed or retried', () async {
    dio = build((_) async => throw StateError('no refresh expected'));
    final error = await dio
        .post<dynamic>('/api/v1/me/reauth', data: {'code': '0000'})
        .then<Object?>((r) => r, onError: (Object e) => e);
    expect(error, isA<DioException>());
    expect((error as DioException).response?.statusCode, 401);
    expect(adapter.requests, 1, reason: 'sent once: a wrong code is counted once');
    expect(refreshCalls, 0);
    expect(expiredCalls, 0);
    expect(storage.refresh, 'refresh-1');
  });

  test('L-2: a 401 WITH WWW-Authenticate on /me/reauth (token refused) is refreshed and retried once', () async {
    adapter.challenge = true;
    dio = build((_) async => const AuthTokens(
          accessToken: 'new-access',
          refreshToken: 'refresh-2',
          expiresIn: 900,
          tokenType: 'Bearer',
        ));
    final r = await dio.post<dynamic>('/api/v1/me/reauth', data: {'code': '0000'});
    expect(r.statusCode, 200);
    expect(refreshCalls, 1);
    expect(adapter.requests, 2);
  });

  test('two concurrent 401s trigger ONE refresh and both requests succeed', () async {
    dio = build((token) async {
      expect(token, 'refresh-1');
      await Future<void>.delayed(const Duration(milliseconds: 50));
      return const AuthTokens(
        accessToken: 'new-access',
        refreshToken: 'refresh-2',
        expiresIn: 900,
        tokenType: 'Bearer',
      );
    });

    final results = await Future.wait([
      dio.get<dynamic>('/a'),
      dio.get<dynamic>('/b'),
    ]);

    expect(results.map((r) => r.statusCode), [200, 200]);
    expect(refreshCalls, 1);
    expect(storage.access, 'new-access');
    expect(storage.refresh, 'refresh-2');
    expect(expiredCalls, 0);
  });

  test('refresh rejected (401) -> request fails and session is expired once', () async {
    dio = build((_) async => throw const ApiException(kind: ApiFailureKind.http, status: 401));

    final results = await Future.wait([
      dio.get<dynamic>('/a').then<Object?>((r) => r, onError: (Object e) => e),
      dio.get<dynamic>('/b').then<Object?>((r) => r, onError: (Object e) => e),
    ]);

    expect(results.every((r) => r is DioException), isTrue);
    expect(refreshCalls, 1);
    expect(expiredCalls, 1);
    expect(storage.refresh, isNull);
  });

  test('refresh refused with 403 email_not_verified -> the not-verified callback, not the plain expiry (p8 M7)', () async {
    var notVerifiedCalls = 0;
    final d = Dio(BaseOptions(baseUrl: 'http://test.local'));
    d.httpClientAdapter = adapter;
    d.interceptors.add(
      AuthInterceptor(
        dio: d,
        storage: storage,
        refresh: (_) async =>
            throw const ApiException(kind: ApiFailureKind.http, status: 403, code: 'email_not_verified'),
        onSessionExpired: () async => expiredCalls++,
        onEmailNotVerified: () async {
          notVerifiedCalls++;
          await storage.clear();
        },
      ),
    );

    await expectLater(d.get<dynamic>('/a'), throwsA(isA<DioException>()));

    expect(notVerifiedCalls, 1);
    expect(expiredCalls, 0);
    expect(storage.refresh, isNull);
  });

  test('refresh fails offline -> request fails but the session is kept', () async {
    dio = build((_) async => throw const ApiException(kind: ApiFailureKind.network));

    await expectLater(dio.get<dynamic>('/a'), throwsA(isA<DioException>()));

    expect(expiredCalls, 0);
    expect(storage.refresh, 'refresh-1');
  });

  test('a request is retried only once', () async {
    // The refreshed token is still rejected by the server -> no endless loop.
    dio = build((_) async => const AuthTokens(
          accessToken: 'still-bad',
          refreshToken: 'refresh-2',
          expiresIn: 900,
          tokenType: 'Bearer',
        ));

    await expectLater(dio.get<dynamic>('/a'), throwsA(isA<DioException>()));

    expect(refreshCalls, 1);
    expect(adapter.requests, 2); // original + one retry
  });
}
