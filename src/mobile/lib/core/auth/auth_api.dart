import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_models.dart';

/// Code used when a sign-in answers with a second-factor challenge (freelancer / admin accounts): this app is for
/// clients only, so the screen shows the "use the web app" message.
const String kMfaNotSupportedCode = 'mfa_not_supported';

/// Auth endpoints (hand-written typed client, matches docs/api/openapi.json 2026-12-19).
/// [plain] has no auth interceptor (sign-in, refresh, logout); [authed] adds the Bearer token.
/// Mobile sends `clientType: "mobile"`, so the refresh token comes back in the body.
class AuthApi {
  AuthApi({required Dio plain, required Dio authed})
      : _plain = plain,
        _authed = authed;

  final Dio _plain;
  final Dio _authed;

  static const String _clientType = 'mobile';

  Future<AuthTokens> login(String email, String password) => guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/login/email',
          data: {'email': email, 'password': password, 'clientType': _clientType},
        );
        return parseTokens(response.data!);
      });

  /// `POST /auth/register/email` (p8 M7): creates the account and sends the email code. **No tokens**: the user
  /// must confirm the email first ([verifyEmailForSession]). Returns the email the code was sent to.
  Future<String> register({
    required String email,
    required String password,
    required ConsentInput consent,
  }) =>
      guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/register/email',
          data: {
            'fullName': consent.fullName.trim(),
            'email': email.trim(),
            'password': password,
            'preferredLanguage': languageToApi(consent.languageCode),
            'clientType': _clientType,
            'acceptTerms': consent.acceptTerms,
            'acceptPrivacy': consent.acceptPrivacy,
            'termsVersion': ConsentInput.termsVersion,
            'privacyVersion': ConsentInput.privacyVersion,
            'marketingOptIn': consent.marketingOptIn,
          },
        );
        return (response.data?['email'] as String?) ?? email.trim();
      });

  /// `POST /auth/verify-email` with the 6-digit code, for a signed-in user (no tokens come back).
  Future<void> verifyEmail({required String email, required String code}) =>
      guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/verify-email',
          data: {'token': null, 'email': email.trim(), 'code': code.trim()},
        );
      });

  /// Same call with `clientType: mobile` (p8 M7): the right code answers with the token pair, so the user is signed in
  /// at once after sign-up or after a 403 `email_not_verified`.
  Future<AuthTokens> verifyEmailForSession({required String email, required String code}) =>
      guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/verify-email',
          data: {'email': email.trim(), 'code': code.trim(), 'clientType': _clientType},
        );
        return parseTokens(response.data!);
      });

  /// `POST /auth/verify-email/change-email` (202): a new code goes to [newEmail]. Needs the password; 429 within
  /// 60 s of the last code, 409 `email_already_registered` / `email_already_verified`.
  Future<void> changeSignUpEmail({
    required String email,
    required String password,
    required String newEmail,
  }) =>
      guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/verify-email/change-email',
          data: {'email': email.trim(), 'password': password, 'newEmail': newEmail.trim()},
        );
      });

  /// Always 202 (no account enumeration).
  Future<void> resendVerification(String email) => guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/verify-email/resend',
          data: {'email': email.trim()},
        );
      });

  Future<OtpRequested> requestOtp({required String mobile, required String languageCode}) =>
      guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/otp/request',
          data: {'mobile': mobile, 'language': languageToApi(languageCode)},
        );
        return OtpRequested.fromJson(response.data);
      });

  /// Without [consent] the API signs an existing number in and answers 400 `validation_failed` for a new one.
  Future<AuthTokens> verifyOtp({
    required String mobile,
    required String code,
    ConsentInput? consent,
  }) =>
      guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/otp/verify',
          data: {
            'mobile': mobile,
            'code': code.trim(),
            'clientType': _clientType,
            ...(consent?.toJson() ?? ConsentInput.emptyJson()),
          },
        );
        return parseTokens(response.data!);
      });

  /// `POST /auth/external/google|apple`. [provider] is `google` or `apple`.
  Future<AuthTokens> signInExternal({
    required String provider,
    required String idToken,
    required String nonce,
    ConsentInput? consent,
  }) =>
      guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/external/$provider',
          data: {
            'idToken': idToken,
            'nonce': nonce,
            'clientType': _clientType,
            ...(consent?.toJson() ?? ConsentInput.emptyJson()),
          },
        );
        return parseTokens(response.data!);
      });

  /// `POST /auth/password/forgot`: always 202.
  Future<void> forgotPassword(String email) => guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/password/forgot',
          data: {'email': email.trim()},
        );
      });

  /// `POST /auth/password/reset` with the token from the email (204). Ends every session of the account.
  Future<void> resetPassword({required String token, required String newPassword}) =>
      guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/password/reset',
          data: {'token': token.trim(), 'newPassword': newPassword},
        );
      });

  Future<AuthTokens> refresh(String refreshToken) => guardApi(() async {
        final response = await _plain.post<Map<String, dynamic>>(
          '/api/v1/auth/refresh',
          data: {'refreshToken': refreshToken},
        );
        return AuthTokens.fromJson(response.data!);
      });

  /// Revokes the refresh-token family. The API always succeeds (idempotent).
  Future<void> logout(String refreshToken) => guardApi(() async {
        await _plain.post<dynamic>(
          '/api/v1/auth/logout',
          data: {'refreshToken': refreshToken},
        );
      });

  Future<Me> me() => guardApi(() async {
        final response = await _authed.get<Map<String, dynamic>>('/api/v1/me');
        return Me.fromJson(response.data!);
      });
}

/// Reads tokens from a sign-in body. A body with `mfaRequired` (an admin account) is not a session for this app.
AuthTokens parseTokens(Map<String, dynamic> json) {
  if (json['mfaRequired'] == true || json['accessToken'] == null) {
    throw const ApiException(
      kind: ApiFailureKind.http,
      status: 403,
      code: kMfaNotSupportedCode,
    );
  }
  return AuthTokens.fromJson(json);
}
