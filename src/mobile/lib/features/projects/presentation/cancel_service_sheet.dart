import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// How many services wait for [service] (a design) in [project]: implementations linked to it that are still waiting.
/// Cancelling the design needs `linkedAction` for them (contract §11.5.8).
int waitingImplementationsOf(ServiceSummary service, ProjectDetail? project) {
  if (project == null || !service.catalogService.isDesign) return 0;
  return project.services
      .where((s) => s.linkedDesignServiceId == service.id && s.isWaitingForDesign)
      .length;
}

/// Opens the cancel dialog (T-19, only before work starts). Returns `true` when the service was cancelled, an
/// [ApiException] when the server refused in a way the page must react to (409, 403, 404: show the message and
/// refresh), or null when the client kept the service.
Future<Object?> showCancelServiceSheet(
  BuildContext context, {
  required ServiceSummary service,
  required int waitingImplementations,
}) =>
    showModalBottomSheet<Object?>(
      context: context,
      isScrollControlled: true,
      builder: (context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.of(context).viewInsets.bottom),
        child: CancelServiceSheet(service: service, waitingImplementations: waitingImplementations),
      ),
    );

/// Cancel dialog: a required reason, and, when a design has waiting implementations, an explicit warning that they are
/// cancelled too. The client only ever sends `linkedAction: cancel`: `unlink` (keep the implementation, drop the link)
/// is admin-only (T-22), so it is not offered here; the text points to the platform team for that case.
class CancelServiceSheet extends ConsumerStatefulWidget {
  const CancelServiceSheet({super.key, required this.service, required this.waitingImplementations});

  final ServiceSummary service;
  final int waitingImplementations;

  @override
  ConsumerState<CancelServiceSheet> createState() => _CancelServiceSheetState();
}

class _CancelServiceSheetState extends ConsumerState<CancelServiceSheet> {
  final _reason = TextEditingController();
  bool _busy = false;
  bool _reasonMissing = false;
  bool _askedForLinked = false;
  ApiException? _error;
  String _key = newIdempotencyKey();

  bool get _linked => widget.waitingImplementations > 0 || _askedForLinked;

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  Future<void> _confirm() async {
    if (_busy) return;
    if (_reason.text.trim().isEmpty) {
      setState(() => _reasonMissing = true);
      return;
    }
    setState(() {
      _busy = true;
      _reasonMissing = false;
      _error = null;
    });
    try {
      await ref.read(projectsApiProvider).cancelService(
            widget.service.id,
            reason: _reason.text,
            version: widget.service.version,
            cancelLinkedImplementations: _linked,
            idempotencyKey: _key,
          );
      if (mounted) Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (!mounted) return;
      if (!e.isConnectivity) _key = newIdempotencyKey(); // a retry after a connectivity failure keeps the key
      if (e.status == 409 || e.status == 403 || e.status == 404) {
        Navigator.of(context).pop(e);
        return;
      }
      setState(() {
        _busy = false;
        // The server asks for `linkedAction` when it knows about waiting implementations we did not see.
        if (e.status == 400 && projectFieldErrors(e).containsKey('linkedAction')) {
          _askedForLinked = true;
          _error = null;
        } else {
          _error = e;
        }
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space6),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.pjCancelTitle, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: AppTokens.space2),
            Text(widget.service.catalogService.name(Localizations.localeOf(context).languageCode)),
            const SizedBox(height: AppTokens.space4),
            if (_linked)
              Container(
                key: const Key('cancel-linked-warning'),
                padding: const EdgeInsets.all(AppTokens.space3),
                margin: const EdgeInsets.only(bottom: AppTokens.space4),
                decoration: BoxDecoration(
                  color: AppTokens.warning.withValues(alpha: 0.12),
                  borderRadius: BorderRadius.circular(AppTokens.radiusMd),
                ),
                child: Text(l10n.pjCancelLinked(widget.waitingImplementations < 1 ? 1 : widget.waitingImplementations)),
              ),
            TextField(
              key: const Key('cancel-reason'),
              controller: _reason,
              enabled: !_busy,
              maxLines: 3,
              maxLength: 1000,
              decoration: InputDecoration(
                labelText: l10n.pjCancelReason,
                errorText: _reasonMissing ? l10n.pjCancelReasonRequired : null,
              ),
            ),
            if (_error != null) ErrorBanner(message: projectErrorText(l10n, _error!)),
            const SizedBox(height: AppTokens.space2),
            SubmitButton(
              key: const Key('cancel-confirm'),
              label: _linked ? l10n.pjCancelAll : l10n.pjCancelConfirm,
              danger: true,
              loading: _busy,
              onPressed: _busy ? null : _confirm,
            ),
            TextButton(
              key: const Key('cancel-keep'),
              onPressed: _busy ? null : () => Navigator.of(context).pop(),
              child: Text(l10n.pjKeep),
            ),
          ],
        ),
      ),
    );
  }
}
