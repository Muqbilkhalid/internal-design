import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/delivery/application/delivery_providers.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/delivery/presentation/question_and_rating.dart';
import 'package:masar_client/features/delivery/presentation/reason_sheet.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// Statuses in which a service can already have questions or deliveries (work has started).
const Set<String> _workStatuses = {
  ServiceStatuses.inProgress,
  ServiceStatuses.awaitingClient,
  ServiceStatuses.delivered,
  ServiceStatuses.revision,
  ServiceStatuses.onHold,
  ServiceStatuses.completed,
};

/// The B3 part of the service page (CM-07): the freelancer's question, the delivery rounds with their deliverables,
/// the review actions with the revisions left, the hand-over approval entry and the rating. Every action shows only
/// when the server lists it in `allowedActions`; the app never derives one from the status.
class DeliverySection extends ConsumerWidget {
  const DeliverySection({super.key, required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final showWork = _workStatuses.contains(service.status);
    final isSite = service.catalogService.isImplementation;
    return Column(
      key: const Key('delivery-section'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        if (service.canReply) QuestionsCard(service: service, projectId: projectId),
        if (service.canApproveHandover)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space4),
            child: FilledButton(
              key: const Key('open-handover'),
              onPressed: () => context.push(AppRoutes.projectHandover(projectId)),
              child: Text(l10n.dlHandoverReview),
            ),
          ),
        if (showWork) ...[
          SectionTitle(isSite ? l10n.dlSiteHandoverTitle : l10n.dlDeliveriesTitle),
          _Rounds(service: service, projectId: projectId),
        ],
        if (service.canRate) RatingCard(service: service, projectId: projectId),
        if (service.rated)
          Padding(
            padding: const EdgeInsets.only(top: AppTokens.space4),
            child: Row(
              key: const Key('rated-note'),
              children: [
                const Icon(Icons.star, color: AppTokens.warning),
                const SizedBox(width: AppTokens.space2),
                Expanded(child: Text(l10n.dlRated)),
              ],
            ),
          ),
      ],
    );
  }
}

class _Rounds extends ConsumerWidget {
  const _Rounds({required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final rounds = ref.watch(deliveriesProvider(service.id));
    return rounds.when(
      loading: () => const LinearProgressIndicator(),
      error: (e, _) => e is ApiException
          ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(deliveriesProvider(service.id)))
          : const SizedBox.shrink(),
      data: (list) {
        if (list.isEmpty) {
          return Text(l10n.dlNoDeliveries, key: const Key('no-deliveries'), style: const TextStyle(color: AppTokens.textSecondary));
        }
        // The round under review is the newest DELIVERED one; review actions sit under it.
        final reviewId = service.canReview ? list.where((r) => r.status == RoundStatuses.delivered).firstOrNull?.id : null;
        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            for (final round in list) ...[
              RoundCard(round: round),
              if (round.id == reviewId) ReviewActions(service: service, projectId: projectId),
            ],
          ],
        );
      },
    );
  }
}

/// One delivery round: number, state, the freelancer's note, deliverables and the client's change request.
class RoundCard extends ConsumerWidget {
  const RoundCard({super.key, required this.round});

  final DeliveryRound round;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return Card(
      key: Key('round-${round.roundNo}'),
      margin: const EdgeInsets.only(bottom: AppTokens.space3),
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(child: Text(l10n.dlRound(round.roundNo), style: Theme.of(context).textTheme.titleSmall)),
                Text(l10n.dlRoundStatus(round.status), style: const TextStyle(color: AppTokens.textSecondary)),
              ],
            ),
            if (round.note != null && round.note!.trim().isNotEmpty) ...[
              const SizedBox(height: AppTokens.space2),
              Text('${l10n.dlRoundNote}: ${round.note}'),
            ],
            for (final item in round.deliverables) _DeliverableTile(item: item),
            if (round.revisionComment != null && round.revisionComment!.trim().isNotEmpty) ...[
              const SizedBox(height: AppTokens.space2),
              Text('${l10n.dlYourChangeRequest}: ${round.revisionComment}', key: Key('round-${round.roundNo}-comment')),
            ],
          ],
        ),
      ),
    );
  }
}

class _DeliverableTile extends ConsumerWidget {
  const _DeliverableTile({required this.item});

  final Deliverable item;

  Future<void> _open(BuildContext context, WidgetRef ref) async {
    final l10n = AppLocalizations.of(context);
    try {
      Uri? uri;
      if (item.isLink) {
        uri = Uri.tryParse(item.url ?? '');
        if (uri == null || uri.scheme != 'https') uri = null; // links are https only (as on upload)
      } else if (item.fileId != null) {
        uri = Uri.tryParse((await ref.read(projectsApiProvider).fileDownloadLink(item.fileId!)).url);
      }
      final opened = uri != null && await ref.read(linkOpenerProvider).open(uri);
      if (!opened && context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.dlOpenFailed)));
      }
    } on ApiException catch (e) {
      if (context.mounted) showApiErrorSnack(context, e);
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    return ListTile(
      key: Key('deliverable-${item.id}'),
      contentPadding: EdgeInsets.zero,
      dense: true,
      leading: Icon(item.isLink ? Icons.link : Icons.insert_drive_file_outlined),
      title: Text(item.label, overflow: TextOverflow.ellipsis),
      subtitle: item.note == null || item.note!.trim().isEmpty ? null : Text(item.note!),
      trailing: TextButton(
        key: Key('open-${item.id}'),
        onPressed: () => _open(context, ref),
        child: Text(item.isLink ? l10n.dlLinkItem : l10n.dlOpenItem),
      ),
    );
  }
}

/// Accept the delivery or ask for changes, with the revisions left. When no revision is left only Accept shows, with
/// the explanation (the server also refuses with 409 `revision_limit_reached`).
class ReviewActions extends ConsumerStatefulWidget {
  const ReviewActions({super.key, required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  ConsumerState<ReviewActions> createState() => _ReviewActionsState();
}

class _ReviewActionsState extends ConsumerState<ReviewActions> {
  bool _busy = false;
  String _key = newIdempotencyKey();

  ServiceSummary get _s => widget.service;

  void _done(Object? result, String okText) {
    if (!mounted || result == null) return;
    if (result == true) {
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(okText)));
    } else if (result is ApiException) {
      showApiErrorSnack(context, result);
    }
    invalidateDelivery(ref, projectId: widget.projectId, serviceId: _s.id);
  }

  Future<void> _accept() async {
    final l10n = AppLocalizations.of(context);
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        key: const Key('accept-dialog'),
        title: Text(l10n.dlAcceptTitle),
        content: Text(l10n.dlAcceptBody),
        actions: [
          TextButton(key: const Key('accept-no'), onPressed: () => Navigator.of(context).pop(false), child: Text(l10n.dlClose)),
          FilledButton(key: const Key('accept-yes'), onPressed: () => Navigator.of(context).pop(true), child: Text(l10n.dlAcceptConfirm)),
        ],
      ),
    );
    if (ok != true || _busy || !mounted) return;
    setState(() => _busy = true);
    Object? result;
    try {
      await ref.read(deliveryApiProvider).acceptDelivery(_s.id, version: _s.version, idempotencyKey: _key);
      result = true;
      _key = newIdempotencyKey();
    } on ApiException catch (e) {
      if (!e.isConnectivity) _key = newIdempotencyKey();
      result = e;
    }
    if (mounted) setState(() => _busy = false);
    _done(result, l10n.dlAccepted);
  }

  Future<void> _revise() async {
    final l10n = AppLocalizations.of(context);
    final result = await showReasonSheet(
      context,
      title: l10n.dlRevisionTitle,
      label: l10n.dlRevisionReason,
      confirmLabel: l10n.dlRevisionSend,
      submit: (reason, key) async {
        await ref.read(deliveryApiProvider).requestRevision(_s.id, reason: reason, version: _s.version, idempotencyKey: key);
      },
    );
    _done(result, l10n.dlRevisionSent);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final isSite = _s.catalogService.isImplementation;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppTokens.space4),
      child: Column(
        key: const Key('review-actions'),
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(l10n.dlRevisionsLeft(_s.revisionsLeft, _s.revisionsAllowed), key: const Key('revisions-left')),
          if (_s.revisionLimitReached)
            Padding(
              padding: const EdgeInsets.only(top: AppTokens.space2),
              child: Text(l10n.dlRevisionLimit, key: const Key('revision-limit'), style: const TextStyle(color: AppTokens.textSecondary)),
            ),
          const SizedBox(height: AppTokens.space3),
          if (_s.canAcceptDelivery)
            FilledButton(
              key: const Key('accept-delivery'),
              onPressed: _busy ? null : _accept,
              child: Text(isSite ? l10n.dlAcceptSite : l10n.dlAcceptDelivery),
            ),
          if (_s.canRequestRevision) ...[
            const SizedBox(height: AppTokens.space2),
            OutlinedButton(
              key: const Key('request-revision'),
              onPressed: _busy ? null : _revise,
              child: Text(l10n.dlRequestRevision),
            ),
          ],
        ],
      ),
    );
  }
}
