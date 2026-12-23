import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/delivery/presentation/delivery_section.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/cancel_service_sheet.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// CM-07 Service page: status, the freelancer (only after acceptance), revisions, linked design, the service
/// timeline and Cancel while the server allows it (`allowedActions` has `cancel`, i.e. before work starts).
class ServiceDetailPage extends ConsumerWidget {
  const ServiceDetailPage({super.key, required this.projectId, required this.serviceId});

  final String projectId;
  final String serviceId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final service = ref.watch(serviceDetailProvider(serviceId));
    return Scaffold(
      appBar: AppBar(title: Text(service.valueOrNull?.catalogService.name(language) ?? '')),
      body: service.when(
        loading: () => const Center(child: CircularProgressIndicator(key: Key('detail-loading'))),
        error: (e, _) => e is ApiException
            ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(serviceDetailProvider(serviceId)))
            : const SizedBox.shrink(),
        data: (s) => RefreshIndicator(
          onRefresh: () async {
            invalidateProjectData(ref, projectId: projectId, serviceId: serviceId);
            await ref.read(serviceDetailProvider(serviceId).future);
          },
          child: _Body(service: s, projectId: projectId),
        ),
      ),
    );
  }
}

class _Body extends ConsumerWidget {
  const _Body({required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final project = ref.watch(projectDetailProvider(projectId)).valueOrNull;
    final history = ref.watch(serviceHistoryProvider(service.id));

    Future<void> cancel() async {
      final result = await showCancelServiceSheet(
        context,
        service: service,
        waitingImplementations: waitingImplementationsOf(service, project),
      );
      if (!context.mounted || result == null) return;
      if (result == true) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.pjCancelled)));
      } else if (result is ApiException) {
        // 409 (work already started, status changed), 403 or 404: say why, then show the current state.
        showApiErrorSnack(context, result);
      }
      invalidateProjectData(ref, projectId: projectId, serviceId: service.id);
    }

    final linkedDesign = service.linkedDesignServiceId == null
        ? null
        : project?.services.where((s) => s.id == service.linkedDesignServiceId).firstOrNull;
    final ownDesigns = project?.ownDesignsOf(service.id) ?? const <ProjectReference>[];
    final freelancerName = service.currentFreelancer?.displayName;

    return ListView(
      key: const Key('service-detail'),
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(AppTokens.space4),
      children: [
        Row(
          children: [
            Expanded(
              child: Text('${service.reference} · ${service.projectTitle}', style: const TextStyle(color: AppTokens.textSecondary)),
            ),
            StatusChip(status: service.status),
          ],
        ),
        if (service.isHandoverOffer)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space2),
            child: Chip(label: Text(l10n.pjHandover), key: const Key('handover-badge')),
          ),
        SectionTitle(l10n.pjFreelancer),
        // The name is shown only when the DTO has it, which is after acceptance (BR-28). Before that the screen
        // explains why there is none.
        if (freelancerName != null)
          Text(freelancerName, key: const Key('freelancer-name'), style: Theme.of(context).textTheme.bodyLarge)
        else if (service.status == ServiceStatuses.pendingAcceptance)
          Text(l10n.pjFreelancerWaiting, key: const Key('freelancer-waiting'), style: const TextStyle(color: AppTokens.textSecondary))
        else if (!service.isFinal)
          Text(l10n.pjFreelancerNone, key: const Key('freelancer-none'), style: const TextStyle(color: AppTokens.textSecondary)),
        const SizedBox(height: AppTokens.space3),
        Text(l10n.pjRevisions(service.revisionsUsed, service.revisionsAllowed), key: const Key('revisions')),
        if (service.note != null && service.note!.trim().isNotEmpty) ...[
          SectionTitle(l10n.pjNote),
          Text(service.note!),
        ],
        if (service.linkedDesignServiceId != null) ...[
          const SizedBox(height: AppTokens.space3),
          Text(
            l10n.pjLinkedTo(linkedDesign?.catalogService.name(language) ?? l10n.pjLinkedDesign),
            key: const Key('linked-design'),
          ),
        ],
        if (ownDesigns.isNotEmpty) ...[
          SectionTitle(l10n.pjOwnDesign),
          for (final f in ownDesigns)
            ListTile(
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.insert_drive_file_outlined),
              title: Text(f.fileName ?? f.title ?? '', overflow: TextOverflow.ellipsis),
            ),
        ],
        // B3 (p6 M4): question, deliveries, review, hand-over entry and rating.
        DeliverySection(service: service, projectId: projectId),
        SectionTitle(l10n.pjSectionTimeline),
        history.when(
          loading: () => const LinearProgressIndicator(),
          error: (e, _) => e is ApiException
              ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(serviceHistoryProvider(service.id)))
              : const SizedBox.shrink(),
          data: (events) => TimelineView(events: events),
        ),
        const SizedBox(height: AppTokens.space6),
        if (service.canCancel)
          OutlinedButton(
            key: const Key('service-cancel'),
            style: OutlinedButton.styleFrom(foregroundColor: AppTokens.error),
            onPressed: cancel,
            child: Text(l10n.pjCancelService),
          )
        else if (!service.isFinal && !service.isDraft)
          Text(l10n.pjCancelUnavailable, key: const Key('cancel-unavailable'), style: const TextStyle(color: AppTokens.textSecondary)),
      ],
    );
  }
}
