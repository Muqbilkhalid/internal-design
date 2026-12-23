import 'package:flutter/material.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// Server limits for a revision request and a declined hand-over (`ServiceActionRequest.reason`, 10-1000).
const int reasonMin = 10;
const int reasonMax = 1000;

/// `true` when [text] is an allowed reason (trimmed length 10-1000).
bool reasonValid(String text) {
  final n = text.trim().length;
  return n >= reasonMin && n <= reasonMax;
}

/// Opens [ReasonSheet]. Returns `true` when the action succeeded, an [ApiException] when the server refused in a way
/// the page must react to (409, 403, 404: show the message and refresh), or null when the client closed the sheet.
Future<Object?> showReasonSheet(
  BuildContext context, {
  required String title,
  required String label,
  required String confirmLabel,
  required Future<void> Function(String reason, String idempotencyKey) submit,
  bool danger = false,
}) =>
    showModalBottomSheet<Object?>(
      context: context,
      isScrollControlled: true,
      builder: (context) => Padding(
        padding: EdgeInsets.only(bottom: MediaQuery.of(context).viewInsets.bottom),
        child: ReasonSheet(title: title, label: label, confirmLabel: confirmLabel, submit: submit, danger: danger),
      ),
    );

/// A required reason (10-1000 characters) and a confirm button that runs [submit]. A retry after a lost answer keeps
/// the same `Idempotency-Key`; anything else gets a new one.
class ReasonSheet extends StatefulWidget {
  const ReasonSheet({
    super.key,
    required this.title,
    required this.label,
    required this.confirmLabel,
    required this.submit,
    this.danger = false,
  });

  final String title;
  final String label;
  final String confirmLabel;
  final bool danger;
  final Future<void> Function(String reason, String idempotencyKey) submit;

  @override
  State<ReasonSheet> createState() => _ReasonSheetState();
}

class _ReasonSheetState extends State<ReasonSheet> {
  final _reason = TextEditingController();
  bool _busy = false;
  bool _invalid = false;
  ApiException? _error;
  String _key = newIdempotencyKey();

  @override
  void dispose() {
    _reason.dispose();
    super.dispose();
  }

  Future<void> _confirm() async {
    if (_busy) return;
    if (!reasonValid(_reason.text)) {
      setState(() => _invalid = true);
      return;
    }
    setState(() {
      _busy = true;
      _invalid = false;
      _error = null;
    });
    try {
      await widget.submit(_reason.text.trim(), _key);
      if (mounted) Navigator.of(context).pop(true);
    } on ApiException catch (e) {
      if (!mounted) return;
      if (!e.isConnectivity) _key = newIdempotencyKey();
      if (e.status == 409 || e.status == 403 || e.status == 404) {
        Navigator.of(context).pop(e);
        return;
      }
      setState(() {
        _busy = false;
        _error = e;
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
            Text(widget.title, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: AppTokens.space4),
            TextField(
              key: const Key('reason-field'),
              controller: _reason,
              enabled: !_busy,
              maxLines: 4,
              maxLength: reasonMax,
              decoration: InputDecoration(
                labelText: widget.label,
                errorText: _invalid ? l10n.dlReasonInvalid : null,
              ),
            ),
            if (_error != null) ErrorBanner(message: projectErrorText(l10n, _error!)),
            const SizedBox(height: AppTokens.space2),
            SubmitButton(
              key: const Key('reason-confirm'),
              label: widget.confirmLabel,
              danger: widget.danger,
              loading: _busy,
              onPressed: _busy ? null : _confirm,
            ),
            TextButton(
              key: const Key('reason-close'),
              onPressed: _busy ? null : () => Navigator.of(context).pop(),
              child: Text(l10n.dlClose),
            ),
          ],
        ),
      ),
    );
  }
}
