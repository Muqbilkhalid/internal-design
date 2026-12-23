import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

/// Typed client of the notification, device-token and preference endpoints (p7 M1 section 2.2,
/// `docs/api/openapi.json`). Every call throws [ApiException].
class NotificationsApi {
  NotificationsApi(this._dio);

  final Dio _dio;

  /// `GET /notifications?page&pageSize&unreadOnly`: newest first.
  Future<PagedResult<AppNotification>> list({int page = 1, int pageSize = 20, bool unreadOnly = false}) =>
      guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>(
          '/api/v1/notifications',
          queryParameters: {'page': page, 'pageSize': pageSize, if (unreadOnly) 'unreadOnly': true},
        );
        return PagedResult.fromJson(response.data!, AppNotification.fromJson);
      });

  /// `GET /notifications/unread-count`.
  Future<int> unreadCount() => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/notifications/unread-count');
        return jsonInt(response.data!['unread']) ?? 0;
      });

  /// `POST /notifications/{id}/read` (404 for someone else's id).
  Future<MarkedRead> markRead(String id) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>('/api/v1/notifications/$id/read');
        return MarkedRead.fromJson(response.data!);
      });

  /// `POST /notifications/read-all`.
  Future<MarkedRead> markAllRead() => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>('/api/v1/notifications/read-all');
        return MarkedRead.fromJson(response.data!);
      });

  /// `POST /me/devices` `{token, platform: android|ios, appVersion}`: upsert (a token moves to the last client).
  Future<void> registerDevice({required String token, required String platform, required String appVersion}) =>
      guardApi(() async {
        await _dio.post<dynamic>(
          '/api/v1/me/devices',
          data: {'token': token, 'platform': platform, 'appVersion': appVersion},
        );
      });

  /// `DELETE /me/devices/{token}` (204 always; deletes only the caller's token). Call it BEFORE the sign-out clears
  /// the session (decision 2026-12-22).
  Future<void> deleteDevice(String token) => guardApi(() async {
        await _dio.delete<dynamic>('/api/v1/me/devices/${Uri.encodeComponent(token)}');
      });

  /// `GET /me/notification-preferences`.
  Future<List<NotificationPreference>> preferences() => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/me/notification-preferences');
        return _parsePrefs(response.data!);
      });

  /// `PUT /me/notification-preferences` `{items:[{category, channel, enabled}]}`: only `CHAT_MESSAGES` and
  /// `REMINDERS` (400 `validation_failed` for others).
  Future<List<NotificationPreference>> updatePreferences(List<NotificationPreference> items) => guardApi(() async {
        final response = await _dio.put<Map<String, dynamic>>(
          '/api/v1/me/notification-preferences',
          data: {'items': [for (final i in items) i.toJson()]},
        );
        return _parsePrefs(response.data!);
      });

  List<NotificationPreference> _parsePrefs(Map<String, dynamic> json) {
    final raw = json['items'];
    if (raw is! List) return const [];
    return raw.whereType<Map<String, dynamic>>().map(NotificationPreference.fromJson).toList(growable: false);
  }
}
