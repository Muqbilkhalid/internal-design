import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_models.dart';

/// What the user proves before a sensitive action (`POST /me/reauth`, contract G9 / §11.5.5).
sealed class ReauthProof {
  const ReauthProof();
}

final class PasswordProof extends ReauthProof {
  const PasswordProof(this.password);
  final String password;
}

/// Code sent by SMS with [AccountApi.requestReauthOtp].
final class OtpProof extends ReauthProof {
  const OtpProof(this.code);
  final String code;
}

final class ProviderProof extends ReauthProof {
  const ProviderProof({required this.provider, required this.idToken, required this.nonce});
  final String provider;
  final String idToken;
  final String nonce;
}

/// Profile and account endpoints that need a signed-in user (hand-written typed client).
class AccountApi {
  AccountApi(this._dio);

  final Dio _dio;

  static const String reauthHeader = 'X-Reauth-Token';

  /// `PATCH /me`: language goes as `AR`/`EN` (what the API stores; web does the same). Returns the new profile.
  Future<Me> updateProfile({required String fullName, required String languageCode}) =>
      guardApi(() async {
        final response = await _dio.patch<Map<String, dynamic>>(
          '/api/v1/me',
          data: {
            'fullName': fullName.trim(),
            'preferredLanguage': languageToApi(languageCode),
          },
        );
        return Me.fromJson(response.data!);
      });

  Future<LoginMethods> loginMethods() => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/me/logins');
        return LoginMethods.fromJson(response.data!);
      });

  /// Returns a short-lived token (5 min) that sensitive calls send as `X-Reauth-Token`.
  Future<String> reauth(ReauthProof proof) => guardApi(() async {
        final body = <String, dynamic>{
          'password': null,
          'otpCode': null,
          'provider': null,
          'idToken': null,
          'nonce': null,
        };
        switch (proof) {
          case PasswordProof(:final password):
            body['password'] = password;
          case OtpProof(:final code):
            body['otpCode'] = code.trim();
          case ProviderProof(:final provider, :final idToken, :final nonce):
            body['provider'] = provider;
            body['idToken'] = idToken;
            body['nonce'] = nonce;
        }
        final response =
            await _dio.post<Map<String, dynamic>>('/api/v1/me/reauth', data: body);
        return response.data!['reauthToken'] as String;
      });

  /// For accounts without a password: SMS code to the confirmed mobile (422 `no_confirmed_mobile` if none).
  Future<OtpRequested> requestReauthOtp() => guardApi(() async {
        final response = await _dio.post<dynamic>('/api/v1/me/reauth/otp');
        final data = response.data;
        return OtpRequested.fromJson(data is Map<String, dynamic> ? data : null);
      });

  /// `POST /me/logins/{provider}`: one login per provider (409 `provider_already_linked`).
  Future<LoginMethods> linkLogin({
    required String provider,
    required String idToken,
    required String nonce,
    String? reauthToken,
  }) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/me/logins/$provider',
          data: {'idToken': idToken, 'nonce': nonce},
          options: _reauthOptions(reauthToken),
        );
        return LoginMethods.fromJson(response.data!);
      });

  /// `DELETE /me/logins/{provider}`: needs the re-auth token; 422 `last_sign_in_method` for the last method.
  Future<void> unlinkLogin({required String provider, required String reauthToken}) =>
      guardApi(() async {
        await _dio.delete<dynamic>(
          '/api/v1/me/logins/$provider',
          options: _reauthOptions(reauthToken),
        );
      });

  /// `DELETE /me` (204): needs the re-auth token (403 `reauth_required`), 409 `account_has_active_services`.
  Future<void> deleteAccount({required String reauthToken}) => guardApi(() async {
        await _dio.delete<dynamic>('/api/v1/me', options: _reauthOptions(reauthToken));
      });

  Options? _reauthOptions(String? token) =>
      token == null ? null : Options(headers: {reauthHeader: token});
}
