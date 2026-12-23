import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_models.dart';

DioException _http(int status, Object? data) {
  final options = RequestOptions(path: '/x');
  return DioException(
    requestOptions: options,
    type: DioExceptionType.badResponse,
    response: Response<Object?>(
      requestOptions: options,
      statusCode: status,
      data: data,
    ),
  );
}

void main() {
  group('ApiException.fromDio', () {
    test('parses Problem Details with code, traceId and field errors', () {
      final e = ApiException.fromDio(
        _http(422, {
          'title': 'Validation failed',
          'detail': 'See errors',
          'code': 'validation_failed',
          'traceId': 'abc123',
          'errors': {
            'email': ['required', 'invalid'],
          },
        }),
      );
      expect(e.kind, ApiFailureKind.http);
      expect(e.status, 422);
      expect(e.code, 'validation_failed');
      expect(e.title, 'Validation failed');
      expect(e.traceId, 'abc123');
      expect(e.fieldErrors['email'], ['required', 'invalid']);
    });

    test('parses a JSON string body', () {
      final e = ApiException.fromDio(_http(401, '{"code":"invalid_credentials"}'));
      expect(e.status, 401);
      expect(e.code, 'invalid_credentials');
      expect(e.isUnauthorized, isTrue);
    });

    test('survives an empty or non-JSON body', () {
      final e = ApiException.fromDio(_http(500, 'oops'));
      expect(e.status, 500);
      expect(e.code, isNull);
      expect(e.fieldErrors, isEmpty);
    });

    test('connection error and timeouts are connectivity failures', () {
      final options = RequestOptions(path: '/x');
      final network = ApiException.fromDio(
        DioException(requestOptions: options, type: DioExceptionType.connectionError),
      );
      final timeout = ApiException.fromDio(
        DioException(requestOptions: options, type: DioExceptionType.receiveTimeout),
      );
      expect(network.kind, ApiFailureKind.network);
      expect(timeout.kind, ApiFailureKind.timeout);
      expect(network.isConnectivity, isTrue);
      expect(timeout.isConnectivity, isTrue);
    });
  });

  group('models', () {
    test('AuthTokens.fromJson', () {
      final t = AuthTokens.fromJson({
        'accessToken': 'a',
        'expiresIn': 900,
        'refreshToken': 'r',
        'tokenType': 'Bearer',
      });
      expect(t.accessToken, 'a');
      expect(t.refreshToken, 'r');
      expect(t.expiresIn, 900);
      expect(t.tokenType, 'Bearer');
    });

    test('Me.fromJson reads all fields and tolerates missing optional ones', () {
      final me = Me.fromJson({
        'id': 'u1',
        'fullName': 'Sara',
        'email': 's@example.com',
        'emailConfirmed': true,
        'preferredLanguage': 'en',
        'status': 'ACTIVE',
        'roles': ['Client'],
      });
      expect(me.fullName, 'Sara');
      expect(me.preferredLanguage, 'en');
      expect(me.isClient, isTrue);

      final bare = Me.fromJson({'id': 'u2'});
      expect(bare.roles, isEmpty);
      expect(bare.isClient, isFalse);
      expect(bare.email, isNull);
    });
  });
}
