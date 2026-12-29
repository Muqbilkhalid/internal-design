import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/account/account_api.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_api.dart';
import 'package:masar_client/core/auth/auth_models.dart';

/// Records the requests and answers with a fixed status and JSON body.
class _Adapter implements HttpClientAdapter {
  _Adapter(this.status, [this.body = const <String, dynamic>{}]);

  final int status;
  Object body;
  final List<RequestOptions> requests = [];

  RequestOptions get last => requests.last;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return ResponseBody.fromString(
      status == 204 ? '' : jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

Dio _dio(_Adapter adapter) {
  final dio = Dio(BaseOptions(baseUrl: 'http://api.test'));
  dio.httpClientAdapter = adapter;
  return dio;
}

const _tokens = {
  'accessToken': 'a1',
  'refreshToken': 'r1',
  'expiresIn': 900,
  'tokenType': 'Bearer',
};

const _consent = ConsentInput(
  fullName: ' Sara Client ',
  languageCode: 'en',
  acceptTerms: true,
  acceptPrivacy: true,
  marketingOptIn: true,
);

void main() {
  group('AuthApi', () {
    test('login posts clientType mobile and parses tokens', () async {
      final adapter = _Adapter(200, _tokens);
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      final tokens = await api.login('a@b.co', 'pw');
      expect(adapter.last.path, '/api/v1/auth/login/email');
      expect(adapter.last.data, {'email': 'a@b.co', 'password': 'pw', 'clientType': 'mobile'});
      expect(tokens.refreshToken, 'r1');
    });

    test('an MFA challenge is not a session (clients only)', () async {
      final adapter = _Adapter(200, {'mfaRequired': true, 'mfaToken': 't', 'channel': 'email'});
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      await expectLater(
        api.login('admin@b.co', 'pw'),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', kMfaNotSupportedCode)),
      );
    });

    test('register sends the consent keys with AR/EN language and trimmed name; no tokens come back (p8 M7)', () async {
      final adapter = _Adapter(201, {'verificationRequired': true, 'email': 'a@b.co'});
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      final sentTo = await api.register(email: ' a@b.co ', password: 'abcd1234', consent: _consent);
      expect(sentTo, 'a@b.co');
      final data = adapter.last.data as Map<String, dynamic>;
      expect(adapter.last.path, '/api/v1/auth/register/email');
      expect(data['fullName'], 'Sara Client');
      expect(data['email'], 'a@b.co');
      expect(data['preferredLanguage'], 'EN');
      expect(data['clientType'], 'mobile');
      expect(data['acceptTerms'], true);
      expect(data['acceptPrivacy'], true);
      expect(data['marketingOptIn'], true);
      expect(data['termsVersion'], '1.0');
      expect(data['privacyVersion'], '1.0');
    });

    test('verify email sends email + code and a null token', () async {
      final adapter = _Adapter(200, {'emailVerified': true});
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      await api.verifyEmail(email: 'a@b.co', code: ' 123456 ');
      expect(adapter.last.path, '/api/v1/auth/verify-email');
      expect(adapter.last.data, {'token': null, 'email': 'a@b.co', 'code': '123456'});
    });

    test('verify email with a session request sends clientType mobile and parses the token pair (p8 M7)', () async {
      final adapter = _Adapter(200, _tokens);
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      final tokens = await api.verifyEmailForSession(email: ' a@b.co ', code: ' 123456 ');
      expect(adapter.last.path, '/api/v1/auth/verify-email');
      expect(adapter.last.data, {'email': 'a@b.co', 'code': '123456', 'clientType': 'mobile'});
      expect(tokens.refreshToken, 'r1');
    });

    test('change email sends the old email, the password and the new email (p8 M7)', () async {
      final adapter = _Adapter(202);
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      await api.changeSignUpEmail(email: 'a@b.co', password: 'pw', newEmail: ' c@d.co ');
      expect(adapter.last.path, '/api/v1/auth/verify-email/change-email');
      expect(adapter.last.data, {'email': 'a@b.co', 'password': 'pw', 'newEmail': 'c@d.co'});
    });

    test('OTP request / verify (existing user has empty consent keys)', () async {
      final adapter = _Adapter(202, {'expiresInSeconds': 300, 'resendAfterSeconds': '60'});
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      final result = await api.requestOtp(mobile: '+966512345678', languageCode: 'ar');
      expect(adapter.last.data, {'mobile': '+966512345678', 'language': 'AR'});
      expect(result.expiresInSeconds, 300);
      expect(result.resendAfterSeconds, 60, reason: 'int32 may arrive as a string');
      expect(result.codeLength, isNull, reason: 'an older API sends no codeLength');
      expect(OtpRequested.fromJson({'codeLength': '4'}).codeLength, 4);
      expect(OtpRequested.fromJson({'codeLength': 6}).codeLength, 6);

      adapter.body = _tokens;
      await api.verifyOtp(mobile: '+966512345678', code: '123456');
      final data = adapter.last.data as Map<String, dynamic>;
      expect(adapter.last.path, '/api/v1/auth/otp/verify');
      expect(data['acceptTerms'], false);
      expect(data['fullName'], isNull);
      expect(data['clientType'], 'mobile');
    });

    test('external sign-in goes to the provider route with the nonce', () async {
      final adapter = _Adapter(200, _tokens);
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      await api.signInExternal(provider: 'apple', idToken: 'jwt', nonce: 'n1', consent: _consent);
      final data = adapter.last.data as Map<String, dynamic>;
      expect(adapter.last.path, '/api/v1/auth/external/apple');
      expect(data['idToken'], 'jwt');
      expect(data['nonce'], 'n1');
      expect(data['acceptTerms'], true);
    });

    test('forgot / reset password', () async {
      final adapter = _Adapter(204);
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      await api.forgotPassword(' a@b.co ');
      expect(adapter.last.path, '/api/v1/auth/password/forgot');
      expect(adapter.last.data, {'email': 'a@b.co'});
      await api.resetPassword(token: ' tok ', newPassword: 'abcd1234');
      expect(adapter.last.path, '/api/v1/auth/password/reset');
      expect(adapter.last.data, {'token': 'tok', 'newPassword': 'abcd1234'});
    });

    test('Problem Details code and trace id become an ApiException', () async {
      final adapter = _Adapter(400, {
        'code': 'invalid_or_expired_code',
        'title': 'Bad code',
        'traceId': 'trace-1',
        'errors': {
          'code': ['invalid'],
        },
      });
      final api = AuthApi(plain: _dio(adapter), authed: _dio(adapter));
      try {
        await api.verifyEmail(email: 'a@b.co', code: '000000');
        fail('expected ApiException');
      } on ApiException catch (e) {
        expect(e.status, 400);
        expect(e.code, 'invalid_or_expired_code');
        expect(e.traceId, 'trace-1');
        expect(e.fieldErrors['code'], ['invalid']);
      }
    });
  });

  group('AccountApi', () {
    test('updateProfile sends AR/EN and parses the profile', () async {
      final adapter = _Adapter(200, {
        'id': 'u1',
        'fullName': 'Sara',
        'email': 'a@b.co',
        'emailConfirmed': true,
        'emailVerified': true,
        'preferredLanguage': 'EN',
        'status': 'ACTIVE',
        'roles': ['Client'],
      });
      final api = AccountApi(_dio(adapter));
      final me = await api.updateProfile(fullName: ' Sara ', languageCode: 'en');
      expect(adapter.last.method, 'PATCH');
      expect(adapter.last.path, '/api/v1/me');
      expect(adapter.last.data, {'fullName': 'Sara', 'preferredLanguage': 'EN'});
      expect(me.languageCode, 'en', reason: 'EN from the API normalizes to en');
    });

    test('loginMethods parses providers', () async {
      final adapter = _Adapter(200, {
        'password': true,
        'mobile': '+966512345678',
        'logins': [
          {'provider': 'Google', 'email': 'g@x.co', 'emailVerified': true, 'linkedAt': '2026-12-20T10:00:00Z'},
        ],
      });
      final methods = await AccountApi(_dio(adapter)).loginMethods();
      expect(methods.hasPassword, isTrue);
      expect(methods.canReauthWithOtp, isTrue);
      expect(methods.login('google')?.email, 'g@x.co');
      expect(methods.login('apple'), isNull);
    });

    test('reauth body carries exactly one proof', () async {
      final adapter = _Adapter(200, {'reauthToken': 'rt', 'expiresInSeconds': 300});
      final api = AccountApi(_dio(adapter));
      expect(await api.reauth(const PasswordProof('pw')), 'rt');
      expect((adapter.last.data as Map)['password'], 'pw');
      expect((adapter.last.data as Map)['otpCode'], isNull);

      await api.reauth(const OtpProof(' 123456 '));
      expect((adapter.last.data as Map)['otpCode'], '123456');
      expect((adapter.last.data as Map)['password'], isNull);

      await api.reauth(const ProviderProof(provider: 'google', idToken: 'jwt', nonce: 'n'));
      final data = adapter.last.data as Map;
      expect(data['provider'], 'google');
      expect(data['idToken'], 'jwt');
      expect(data['nonce'], 'n');
      expect(data['password'], isNull);
    });

    test('unlink and delete send the X-Reauth-Token header', () async {
      final adapter = _Adapter(204);
      final api = AccountApi(_dio(adapter));
      await api.unlinkLogin(provider: 'google', reauthToken: 'rt');
      expect(adapter.last.method, 'DELETE');
      expect(adapter.last.path, '/api/v1/me/logins/google');
      expect(adapter.last.headers['X-Reauth-Token'], 'rt');

      await api.deleteAccount(reauthToken: 'rt2');
      expect(adapter.last.path, '/api/v1/me');
      expect(adapter.last.headers['X-Reauth-Token'], 'rt2');
    });

    test('link maps 409 provider_already_linked', () async {
      final adapter = _Adapter(409, {'code': 'provider_already_linked'});
      final api = AccountApi(_dio(adapter));
      await expectLater(
        api.linkLogin(provider: 'google', idToken: 'jwt', nonce: 'n'),
        throwsA(isA<ApiException>()
            .having((e) => e.status, 'status', 409)
            .having((e) => e.code, 'code', 'provider_already_linked')),
      );
      expect(adapter.last.path, '/api/v1/me/logins/google');
    });
  });

  group('models', () {
    test('language normalization both ways', () {
      expect(languageFromApi('EN'), 'en');
      expect(languageFromApi('en'), 'en');
      expect(languageFromApi('AR'), 'ar');
      expect(languageFromApi(null), 'ar');
      expect(languageFromApi('fr'), 'ar');
      expect(languageToApi('en'), 'EN');
      expect(languageToApi('ar'), 'AR');
    });

    test('Me needs email verification only when an unverified email exists', () {
      Me me({String? email, bool verified = false}) => Me.fromJson({
            'id': '1',
            'fullName': 'A',
            'email': email,
            'emailConfirmed': verified,
            'emailVerified': verified,
            'preferredLanguage': 'AR',
            'status': 'ACTIVE',
            'roles': ['Client'],
          });
      expect(me(email: 'a@b.co').needsEmailVerification, isTrue);
      expect(me(email: 'a@b.co', verified: true).needsEmailVerification, isFalse);
      expect(me().needsEmailVerification, isFalse, reason: 'mobile-only account');
    });
  });
}
