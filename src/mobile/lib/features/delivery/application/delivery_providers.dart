import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:url_launcher/url_launcher.dart';

/// Opens a link or a signed file URL outside the app. Behind an interface so tests do not need the plugin.
abstract class LinkOpener {
  Future<bool> open(Uri uri);
}

class UrlLauncherOpener implements LinkOpener {
  const UrlLauncherOpener();

  @override
  Future<bool> open(Uri uri) => launchUrl(uri, mode: LaunchMode.externalApplication);
}

final linkOpenerProvider = Provider<LinkOpener>((ref) => const UrlLauncherOpener());

/// The delivery rounds of a service (drafts removed, newest first).
final deliveriesProvider = FutureProvider.autoDispose.family<List<DeliveryRound>, String>(
  (ref, serviceId) => ref.read(deliveryApiProvider).deliveries(serviceId),
);

/// The freelancer's questions of a service.
final infoRequestsProvider = FutureProvider.autoDispose.family<List<InfoRequest>, String>(
  (ref, serviceId) => ref.read(deliveryApiProvider).infoRequests(serviceId),
);

/// Services of [projectId] waiting for the client's second acceptance (`PENDING_CLIENT_APPROVAL`) that the API
/// allows to approve. Filtered with `allowedActions`, never from the status alone.
final pendingHandoversProvider = FutureProvider.autoDispose.family<List<ServiceSummary>, String>((ref, projectId) async {
  final page = await ref.read(projectsApiProvider).listServices(
        statuses: const [ServiceStatuses.pendingClientApproval],
        projectId: projectId,
        pageSize: 50,
      );
  return page.items.where((s) => s.canApproveHandover).toList(growable: false);
});

/// Refreshes a service after a B3 action (status, allowed actions, rounds, questions, project services, hand-overs).
void invalidateDelivery(WidgetRef ref, {required String projectId, required String serviceId}) {
  invalidateProjectData(ref, projectId: projectId, serviceId: serviceId);
  ref.invalidate(deliveriesProvider(serviceId));
  ref.invalidate(infoRequestsProvider(serviceId));
  ref.invalidate(pendingHandoversProvider(projectId));
}
