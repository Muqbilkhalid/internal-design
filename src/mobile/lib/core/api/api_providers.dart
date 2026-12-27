import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/account/account_api.dart';
import 'package:masar_client/core/api/auth_interceptor.dart';
import 'package:masar_client/core/auth/auth_api.dart';
import 'package:masar_client/core/auth/external_providers.dart';
import 'package:masar_client/core/auth/token_storage.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/features/chat/data/chat_api.dart';
import 'package:masar_client/features/dashboard/data/dashboard_api.dart';
import 'package:masar_client/features/delivery/data/delivery_api.dart';
import 'package:masar_client/features/notifications/data/notifications_api.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';

/// Fired by the auth interceptor when the refresh token is rejected. AuthController listens and signs out
/// (a signal instead of a direct call, so core/api does not import core/auth/auth_controller).
class SessionExpiredSignal extends Notifier<int> {
  @override
  int build() => 0;

  void fire() => state++;
}

final sessionExpiredProvider = NotifierProvider<SessionExpiredSignal, int>(
  SessionExpiredSignal.new,
);

/// p8 M7: a token refresh was refused with 403 `email_not_verified`; the tokens are already cleared.
final emailNotVerifiedProvider = NotifierProvider<SessionExpiredSignal, int>(
  SessionExpiredSignal.new,
);

final tokenStorageProvider = Provider<TokenStorage>((ref) => SecureTokenStorage());

Dio _newDio(Ref ref) {
  final dio = Dio(
    BaseOptions(
      baseUrl: AppConfig.apiBaseUrl,
      connectTimeout: const Duration(seconds: 15),
      sendTimeout: const Duration(seconds: 20),
      receiveTimeout: const Duration(seconds: 30),
      headers: <String, dynamic>{'Accept': 'application/json'},
    ),
  );
  dio.interceptors.add(
    AcceptLanguageInterceptor(
      () => ref.read(localeControllerProvider).languageCode,
    ),
  );
  return dio;
}

/// Dio without the auth interceptor: login, refresh, logout.
final plainDioProvider = Provider<Dio>(_newDio);

/// Dio with Bearer token, single-flight refresh on 401 and one retry.
final Provider<Dio> apiDioProvider = Provider<Dio>((ref) {
  final dio = _newDio(ref);
  dio.interceptors.add(
    AuthInterceptor(
      dio: dio,
      storage: ref.read(tokenStorageProvider),
      refresh: (token) => ref.read(authApiProvider).refresh(token),
      onSessionExpired: () async {
        await ref.read(tokenStorageProvider).clear();
        ref.read(sessionExpiredProvider.notifier).fire();
      },
      onEmailNotVerified: () async {
        await ref.read(tokenStorageProvider).clear();
        ref.read(emailNotVerifiedProvider.notifier).fire();
      },
    ),
  );
  return dio;
});

final accountApiProvider = Provider<AccountApi>(
  (ref) => AccountApi(ref.read(apiDioProvider)),
);

/// B2 projects / services / files client (p5 M4).
final projectsApiProvider = Provider<ProjectsApi>(
  (ref) => ProjectsApi(ref.read(apiDioProvider)),
);

/// B3 delivery, hand-over and rating client (p6 M4).
final deliveryApiProvider = Provider<DeliveryApi>(
  (ref) => DeliveryApi(ref.read(apiDioProvider)),
);

/// B4 (p7 M5): chat, notifications / devices / preferences, and the client dashboard.
final chatApiProvider = Provider<ChatApi>((ref) => ChatApi(ref.read(apiDioProvider)));

final notificationsApiProvider = Provider<NotificationsApi>(
  (ref) => NotificationsApi(ref.read(apiDioProvider)),
);

final dashboardApiProvider = Provider<DashboardApi>((ref) => DashboardApi(ref.read(apiDioProvider)));

/// Google and Apple behind the interface; tests override this with fakes.
final externalProvidersProvider = Provider<Map<String, ExternalIdentityProvider>>(
  (ref) => {
    Providers.google: GoogleIdentityProvider(),
    Providers.apple: AppleIdentityProvider(),
  },
);

final Provider<AuthApi> authApiProvider = Provider<AuthApi>(
  (ref) => AuthApi(
    plain: ref.read(plainDioProvider),
    authed: ref.read(apiDioProvider),
  ),
);
