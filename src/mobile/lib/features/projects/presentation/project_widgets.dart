import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

/// Colour of a status chip (text and tint), shared by project and service statuses.
Color statusColor(String status) {
  switch (status) {
    case 'COMPLETED':
    case 'DELIVERED':
      return AppTokens.success;
    case 'CANCELLED':
      return AppTokens.error;
    case 'ON_HOLD':
    case 'AWAITING_CLIENT':
    case 'PENDING_CLIENT_APPROVAL':
    case 'PENDING_ACCEPTANCE':
      return AppTokens.warning;
    case 'DRAFT':
      return AppTokens.textSecondary;
    default:
      return AppTokens.info;
  }
}

/// A small coloured label for a status. [project] picks the project wording.
class StatusChip extends StatelessWidget {
  const StatusChip({super.key, required this.status, this.project = false});

  final String status;
  final bool project;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final color = statusColor(status);
    final label = project ? l10n.projectStatusText(status) : l10n.serviceStatusText(status);
    return Semantics(
      label: label,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: AppTokens.space3, vertical: AppTokens.space1),
        decoration: BoxDecoration(
          color: color.withValues(alpha: 0.12),
          borderRadius: BorderRadius.circular(AppTokens.radiusSm),
          border: Border.all(color: color.withValues(alpha: 0.4)),
        ),
        child: ExcludeSemantics(
          child: Text(
            label,
            style: Theme.of(context).textTheme.labelMedium?.copyWith(color: color, fontWeight: FontWeight.w600),
          ),
        ),
      ),
    );
  }
}

/// Error with a retry button (load failures). 403 / 404 / 409 / network all go through [projectErrorText].
class ErrorRetryView extends StatelessWidget {
  const ErrorRetryView({super.key, required this.error, required this.onRetry});

  final ApiException error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space6),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Icon(Icons.error_outline, size: AppTokens.iconLg, color: AppTokens.error),
            const SizedBox(height: AppTokens.space3),
            Text(projectErrorText(l10n, error), textAlign: TextAlign.center, key: const Key('error-text')),
            const SizedBox(height: AppTokens.space4),
            OutlinedButton(key: const Key('error-retry'), onPressed: onRetry, child: Text(l10n.pjRetry)),
          ],
        ),
      ),
    );
  }
}

/// A message banner inside a form (a failed save or submit).
class ErrorBanner extends StatelessWidget {
  const ErrorBanner({super.key, required this.message});

  final String message;

  @override
  Widget build(BuildContext context) => Container(
        key: const Key('error-banner'),
        width: double.infinity,
        margin: const EdgeInsets.only(bottom: AppTokens.space4),
        padding: const EdgeInsets.all(AppTokens.space3),
        decoration: BoxDecoration(
          color: AppTokens.error.withValues(alpha: 0.08),
          borderRadius: BorderRadius.circular(AppTokens.radiusMd),
          border: Border.all(color: AppTokens.error.withValues(alpha: 0.4)),
        ),
        child: Text(message, style: const TextStyle(color: AppTokens.error)),
      );
}

/// Shows [error] as a snackbar (actions that fail while the screen stays open).
void showApiErrorSnack(BuildContext context, ApiException error) {
  final l10n = AppLocalizations.of(context);
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(projectErrorText(l10n, error))));
}

class SectionTitle extends StatelessWidget {
  const SectionTitle(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.only(top: AppTokens.space6, bottom: AppTokens.space2),
        child: Text(text, style: Theme.of(context).textTheme.titleMedium?.copyWith(color: AppTokens.textPrimary)),
      );
}

/// Label and value on one row (details).
class InfoRow extends StatelessWidget {
  const InfoRow({super.key, required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => Padding(
        padding: const EdgeInsets.symmetric(vertical: AppTokens.space1),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            SizedBox(
              // 120 at normal text, grows with it, never more than 40% of the screen.
              width: math.min(
                MediaQuery.textScalerOf(context).scale(120),
                MediaQuery.sizeOf(context).width * 0.4,
              ),
              child: Text(label, style: const TextStyle(color: AppTokens.textSecondary)),
            ),
            Expanded(child: Text(value)),
          ],
        ),
      );
}

String formatDate(AppLocalizations l10n, DateTime date) {
  final local = date.toLocal();
  return '${local.year}-${local.month.toString().padLeft(2, '0')}-${local.day.toString().padLeft(2, '0')}';
}

String formatDateTime(AppLocalizations l10n, DateTime date) {
  final local = date.toLocal();
  final hh = local.hour.toString().padLeft(2, '0');
  final mm = local.minute.toString().padLeft(2, '0');
  return '${formatDate(l10n, date)} $hh:$mm';
}

/// Status timeline (CM-05/CM-07): status changes only. The first row (no `fromStatus`) reads "Submitted" and the
/// UI never shows DRAFT (contract §11.6 M-1). No freelancer is shown here: the timeline model has no such field.
class TimelineView extends StatelessWidget {
  const TimelineView({super.key, required this.events, this.showService = false});

  final List<TimelineEvent> events;

  /// Show the service reference on each row (project timeline).
  final bool showService;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    if (events.isEmpty) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: AppTokens.space3),
        child: Text(l10n.pjTimelineEmpty, key: const Key('timeline-empty'), style: const TextStyle(color: AppTokens.textSecondary)),
      );
    }
    final ordered = [...events]..sort((a, b) => b.occurredAt.compareTo(a.occurredAt));
    return Column(
      key: const Key('timeline'),
      children: [
        for (final e in ordered)
          ListTile(
            key: Key('timeline-${e.id}'),
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.circle, size: 12, color: AppTokens.actionPrimary),
            title: Text(_title(l10n, e)),
            subtitle: Text([
              formatDateTime(l10n, e.occurredAt),
              if (showService) e.serviceReference,
              e.actorRole == 'CLIENT' ? l10n.pjByYou : l10n.pjByPlatform,
              if (e.reason != null && e.reason!.trim().isNotEmpty) '${l10n.pjReason}: ${e.reason}',
            ].join(' · ')),
          ),
      ],
    );
  }

  String _title(AppLocalizations l10n, TimelineEvent e) {
    final to = e.toStatus;
    if (to == null) return e.transitionCode ?? '';
    // T-01/T-02 have no fromStatus: it reads "Submitted" whichever status the service entered.
    if (e.fromStatus == null && (to == ServiceStatuses.submitted || to == ServiceStatuses.waitingForDesign)) {
      return l10n.serviceStatusText(ServiceStatuses.submitted);
    }
    return l10n.serviceStatusText(to);
  }
}
