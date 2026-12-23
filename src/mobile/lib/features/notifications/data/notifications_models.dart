/// Typed models of the p7 notification contract (`docs/api/openapi.json`: `NotificationDto`, `NotificationLinkDto`,
/// `PagedResultOfNotificationDto`, `UnreadCountDto`, `MarkedReadDto`, `NotificationPreferencesDto`, `PreferenceDto`).
library;

int? _int(Object? v) {
  if (v == null) return null;
  if (v is num) return v.toInt();
  return int.tryParse(v.toString());
}

DateTime? _date(Object? v) => v == null ? null : DateTime.tryParse(v.toString());

/// `NotificationLinkDto`: what the notification points to. `route` is a web route hint; the app maps the ids instead
/// (see `notificationTarget`).
class NotificationLink {
  const NotificationLink({required this.entityType, this.projectId, this.serviceId, this.route});

  factory NotificationLink.fromJson(Map<String, dynamic>? json) => NotificationLink(
        entityType: (json?['entityType'] as String?) ?? '',
        projectId: json?['projectId'] as String?,
        serviceId: json?['serviceId'] as String?,
        route: json?['route'] as String?,
      );

  final String entityType;
  final String? projectId;
  final String? serviceId;
  final String? route;
}

/// `NotificationDto`. Title and body are already rendered in the user's language by the server.
class AppNotification {
  const AppNotification({
    required this.id,
    required this.eventCode,
    required this.title,
    required this.body,
    required this.createdAt,
    required this.readAt,
    required this.isRead,
    required this.link,
  });

  factory AppNotification.fromJson(Map<String, dynamic> json) => AppNotification(
        id: json['id'] as String,
        eventCode: (json['eventCode'] as String?) ?? '',
        title: (json['title'] as String?) ?? '',
        body: (json['body'] as String?) ?? '',
        createdAt: _date(json['createdAt']) ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
        readAt: _date(json['readAt']),
        isRead: json['isRead'] == true || json['readAt'] != null,
        link: NotificationLink.fromJson(json['link'] as Map<String, dynamic>?),
      );

  final String id;

  /// `N-01` ... `N-22` (SRS section 7).
  final String eventCode;
  final String title;
  final String body;
  final DateTime createdAt;
  final DateTime? readAt;
  final bool isRead;
  final NotificationLink link;

  AppNotification asRead() => AppNotification(
        id: id,
        eventCode: eventCode,
        title: title,
        body: body,
        createdAt: createdAt,
        readAt: readAt ?? DateTime.now().toUtc(),
        isRead: true,
        link: link,
      );
}

/// `MarkedReadDto`.
class MarkedRead {
  const MarkedRead({required this.marked, required this.unread});

  factory MarkedRead.fromJson(Map<String, dynamic> json) =>
      MarkedRead(marked: _int(json['marked']) ?? 0, unread: _int(json['unread']) ?? 0);

  final int marked;
  final int unread;
}

/// `PreferenceDto.category`: only these two can be switched (workflow notifications cannot, p7 M1 section 2.2).
abstract final class PreferenceCategories {
  static const String chatMessages = 'CHAT_MESSAGES';
  static const String reminders = 'REMINDERS';
  static const List<String> editable = [chatMessages, reminders];
}

/// `PreferenceDto.channel`: email only in Phase 1.
abstract final class PreferenceChannels {
  static const String email = 'EMAIL';
}

/// `PreferenceDto`.
class NotificationPreference {
  const NotificationPreference({required this.category, required this.channel, required this.enabled});

  factory NotificationPreference.fromJson(Map<String, dynamic> json) => NotificationPreference(
        category: (json['category'] as String?) ?? '',
        channel: (json['channel'] as String?) ?? PreferenceChannels.email,
        enabled: json['enabled'] != false,
      );

  final String category;
  final String channel;
  final bool enabled;

  NotificationPreference copyWith({bool? enabled}) =>
      NotificationPreference(category: category, channel: channel, enabled: enabled ?? this.enabled);

  Map<String, Object> toJson() => {'category': category, 'channel': channel, 'enabled': enabled};
}

/// Where a tapped notification or push opens. Push carries ids only (event code, projectId, serviceId).
enum DeepLinkKind { service, chat, project }

class DeepLink {
  const DeepLink(this.kind, {required this.projectId, this.serviceId});

  final DeepLinkKind kind;
  final String projectId;
  final String? serviceId;

  @override
  bool operator ==(Object other) =>
      other is DeepLink && other.kind == kind && other.projectId == projectId && other.serviceId == serviceId;

  @override
  int get hashCode => Object.hash(kind, projectId, serviceId);
}

/// N-19 is the chat message event; it opens the chat of the project.
const String chatEventCode = 'N-19';

/// Maps event code and ids to a screen: chat for N-19, the service when there is one, else the project; null when
/// there is no project id (nothing to open). Never trusts a route string from a payload.
DeepLink? notificationTarget({String? eventCode, String? projectId, String? serviceId}) {
  if (projectId == null || projectId.isEmpty) return null;
  if (eventCode == chatEventCode) return DeepLink(DeepLinkKind.chat, projectId: projectId);
  if (serviceId != null && serviceId.isNotEmpty) {
    return DeepLink(DeepLinkKind.service, projectId: projectId, serviceId: serviceId);
  }
  return DeepLink(DeepLinkKind.project, projectId: projectId);
}
