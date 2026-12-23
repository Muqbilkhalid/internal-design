import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';

/// App route of a [DeepLink] (notification tap or push tap). Built from ids only, never from a route string of a
/// payload (the web route hint in `NotificationLinkDto.route` is ignored).
String routeForDeepLink(DeepLink link) {
  switch (link.kind) {
    case DeepLinkKind.chat:
      return AppRoutes.projectChat(link.projectId);
    case DeepLinkKind.service:
      return AppRoutes.serviceDetail(link.projectId, link.serviceId!);
    case DeepLinkKind.project:
      return AppRoutes.projectDetail(link.projectId);
  }
}
