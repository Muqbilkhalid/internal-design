import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// CM-05 Project page: status, details, services (each opens CM-07), references and the project timeline.
/// A draft offers "Continue editing" and "Delete draft"; an ACTIVE project offers "Add a service".
class ProjectDetailPage extends ConsumerWidget {
  const ProjectDetailPage({super.key, required this.projectId});

  final String projectId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final project = ref.watch(projectDetailProvider(projectId));
    return Scaffold(
      appBar: AppBar(title: Text(project.valueOrNull?.title ?? l10n.tabProjects)),
      body: project.when(
        loading: () => const Center(child: CircularProgressIndicator(key: Key('detail-loading'))),
        error: (e, _) => e is ApiException
            ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(projectDetailProvider(projectId)))
            : const SizedBox.shrink(),
        data: (p) => RefreshIndicator(
          onRefresh: () async {
            invalidateProjectData(ref, projectId: projectId);
            await ref.read(projectDetailProvider(projectId).future);
          },
          child: _Body(project: p),
        ),
      ),
    );
  }
}

class _Body extends ConsumerWidget {
  const _Body({required this.project});

  final ProjectDetail project;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final history = project.isDraft ? null : ref.watch(projectHistoryProvider(project.id));

    Future<void> deleteDraft() async {
      final ok = await showDialog<bool>(
        context: context,
        builder: (context) => AlertDialog(
          content: Text(l10n.pjDeleteDraftConfirm),
          actions: [
            TextButton(onPressed: () => Navigator.of(context).pop(false), child: Text(l10n.pjKeep)),
            TextButton(
              key: const Key('delete-draft-confirm'),
              onPressed: () => Navigator.of(context).pop(true),
              child: Text(l10n.pjDeleteDraft, style: const TextStyle(color: AppTokens.error)),
            ),
          ],
        ),
      );
      if (ok != true || !context.mounted) return;
      try {
        await ref.read(projectsApiProvider).deleteProject(project.id);
        unawaited(ref.read(projectsListProvider.notifier).refresh());
        if (!context.mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.pjDeleted)));
        context.go(AppRoutes.projects);
      } on ApiException catch (e) {
        if (!context.mounted) return;
        showApiErrorSnack(context, e);
        if (e.status == 409) invalidateProjectData(ref, projectId: project.id);
      }
    }

    String? money(double? v) => v == null ? null : l10n.formatNumber(v);
    final budget = [money(project.budgetFromSar), money(project.budgetToSar)];

    return ListView(
      key: const Key('project-detail'),
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(AppTokens.space4),
      children: [
        Row(
          children: [
            Expanded(child: Text(project.reference, style: const TextStyle(color: AppTokens.textSecondary))),
            StatusChip(status: project.status, project: true),
          ],
        ),
        if (project.isDraft) ...[
          const SizedBox(height: AppTokens.space3),
          Row(
            children: [
              Expanded(
                child: FilledButton(
                  key: const Key('detail-edit-draft'),
                  onPressed: () => context.push(AppRoutes.projectEdit(project.id)),
                  child: Text(l10n.pjEditDraft),
                ),
              ),
              const SizedBox(width: AppTokens.space2),
              OutlinedButton(
                key: const Key('detail-delete-draft'),
                onPressed: deleteDraft,
                child: Text(l10n.pjDeleteDraft),
              ),
            ],
          ),
        ],
        SectionTitle(l10n.pjSectionDetails),
        InfoRow(label: l10n.pjCity, value: project.cityName(language) ?? l10n.pjNotSet),
        InfoRow(
          label: l10n.pjArea,
          value: project.totalAreaM2 == null ? l10n.pjNotSet : l10n.pjSqm(l10n.formatNumber(project.totalAreaM2!)),
        ),
        InfoRow(
          label: l10n.pjBudget,
          value: budget.every((b) => b == null) ? l10n.pjNotSet : '${budget[0] ?? '…'} – ${budget[1] ?? '…'}',
        ),
        InfoRow(
          label: l10n.pjExpected,
          value: project.expectedCompletionDate == null ? l10n.pjNotSet : formatDate(l10n, project.expectedCompletionDate!),
        ),
        SectionTitle(l10n.pjSectionServices),
        if (project.services.isEmpty)
          Text(l10n.pjNoServices, key: const Key('detail-no-services'), style: const TextStyle(color: AppTokens.textSecondary)),
        for (final service in project.services)
          Card(
            margin: const EdgeInsets.only(bottom: AppTokens.space2),
            child: ListTile(
              key: Key('service-${service.id}'),
              title: Text(service.catalogService.name(language)),
              subtitle: Text([
                service.reference,
                // The name comes only from the DTO: it is null until the freelancer accepts.
                if (service.currentFreelancer?.displayName case final name?) name,
              ].join(' · ')),
              trailing: StatusChip(status: service.status),
              onTap: () async {
                await context.push(AppRoutes.serviceDetail(project.id, service.id));
                invalidateProjectData(ref, projectId: project.id);
              },
            ),
          ),
        if (project.isActive)
          Align(
            alignment: AlignmentDirectional.centerStart,
            child: TextButton.icon(
              key: const Key('detail-add-service'),
              onPressed: () async {
                await context.push(AppRoutes.projectAddService(project.id));
                invalidateProjectData(ref, projectId: project.id);
              },
              icon: const Icon(Icons.add),
              label: Text(l10n.pjAddService),
            ),
          ),
        if (project.references.where((r) => !r.isClientDesign).isNotEmpty) ...[
          SectionTitle(l10n.pjSectionReferences),
          for (final r in project.references.where((r) => !r.isClientDesign))
            ListTile(
              key: Key('ref-${r.id}'),
              contentPadding: EdgeInsets.zero,
              leading: Icon(r.isLink ? Icons.link : Icons.insert_drive_file_outlined),
              title: Text(r.title ?? r.fileName ?? r.url ?? '', overflow: TextOverflow.ellipsis),
              subtitle: r.url == null ? null : Text(r.url!, textDirection: TextDirection.ltr, overflow: TextOverflow.ellipsis),
            ),
        ],
        if (history != null) ...[
          SectionTitle(l10n.pjSectionTimeline),
          history.when(
            loading: () => const LinearProgressIndicator(),
            error: (e, _) => e is ApiException
                ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(projectHistoryProvider(project.id)))
                : const SizedBox.shrink(),
            data: (events) => TimelineView(events: events, showService: true),
          ),
        ],
      ],
    );
  }
}
