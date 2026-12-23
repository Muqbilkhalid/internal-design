import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/auth/token_storage.dart';

/// Sends `Accept-Language` from the current app locale.
class AcceptLanguageInterceptor extends Interceptor {
  AcceptLanguageInterceptor(this._languageCode);

  final String Function() _languageCode;

  @override
  void onRequest(RequestOptions options, RequestInterceptorHandler handler) {
    options.headers['Accept-Language'] = _languageCode();
    handler.next(options);
  }
}

/// Adds the Bearer token. On 401: one single-flight refresh (shared by all concurrent requests), then retry the
/// request once. If the refresh is rejected, [onSessionExpired] signs the user out.
class AuthInterceptor extends Interceptor {
  AuthInterceptor({
    required Dio dio,
    required TokenStorage storage,
    required Future<AuthTokens> Function(String refreshToken) refresh,
    required Future<void> Function() onSessionExpired,
  })  : _dio = dio,
        _storage = storage,
        _refresh = refresh,
        _onSessionExpired = onSessionExpired;

  static const _retriedKey = 'auth_retried';

  final Dio _dio;
  final TokenStorage _storage;
  final Future<AuthTokens> Function(String refreshToken) _refresh;
  final Future<void> Function() _onSessionExpired;
  Future<bool>? _refreshing;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    final token = await _storage.readAccessToken();
    if (token != null) {
      options.headers['Authorization'] = 'Bearer $token';
    }
    handler.next(options);
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final request = err.requestOptions;
    if (err.response?.statusCode != 401 || request.extra[_retriedKey] == true) {
      handler.next(err);
      return;
    }

    final current = await _storage.readAccessToken();
    final sent = request.headers['Authorization'];
    // Another request already refreshed the token: just retry with the new one.
    final alreadyRefreshed = current != null && sent != 'Bearer $current';
    final ok =
        alreadyRefreshed || await (_refreshing ??= _doRefresh().whenComplete(() => _refreshing = null));
    if (!ok) {
      handler.next(err);
      return;
    }

    final token = await _storage.readAccessToken();
    final retry = request.copyWith(
      headers: {...request.headers, 'Authorization': 'Bearer $token'},
      extra: {...request.extra, _retriedKey: true},
    );
    try {
      handler.resolve(await _dio.fetch<dynamic>(retry));
    } on DioException catch (e) {
      handler.next(e);
    }
  }

  Future<bool> _doRefresh() async {
    final refreshToken = await _storage.readRefreshToken();
    if (refreshToken == null) {
      await _onSessionExpired();
      return false;
    }
    try {
      await _storage.save(await _refresh(refreshToken));
      return true;
    } on ApiException catch (e) {
      // Offline or server trouble: keep the session, fail this request only.
      final rejected = e.status == 400 || e.status == 401 || e.status == 403;
      if (rejected) await _onSessionExpired();
      return false;
    }
  }
}
