import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/delivery/application/delivery_providers.dart';
import 'package:masar_client/features/delivery/presentation/reason_sheet.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// The client's choice for one hand-over offer.
enum HandoverChoice { approve, decline }

/// Submit needs a choice on every card and a valid reason (10-1000) on each declined one.
bool decisionsReady(Iterable<String> ids, Map<String, HandoverChoice> choices, Map<String, String> reasons) {
  if (ids.isEmpty) return false;
  return ids.every((id) {
    final c = choices[id];
    if (c == null) return false;
    return c == HandoverChoice.approve || reasonValid(reasons[id] ?? '');
  });
}

/// The l10n key for a per-service batch failure (`BatchApproveItemDto.errorCode`).
String batchErrorKey(String? code) => projectErrorKeys[code] ?? 'errCannotDoThis';

/// Approve or decline the implementation hand-over offers of one project. A design finished by a freelancer who
/// also does implementation is offered to them first; the client's approval is the second acceptance (T-09 / T-10).
/// The cards show the service only: no rating, no freelancer name (BR-28 / BR-27).
///
/// One approval uses `approve-handover`, several use `POST /client/handovers/approve`; every decline is its own
/// `decline-handover` call with a reason. Each service gets its own result; one failure never stops the others.
class HandoverPage extends ConsumerStatefulWidget {
  const HandoverPage({super.key, required this.projectId});

  final String projectId;

  @override
  ConsumerState<HandoverPage> createState() => _HandoverPageState();
}

class _HandoverPageState extends ConsumerState<HandoverPage> {
  final Map<String, HandoverChoice> _choices = {};
  final Map<String, TextEditingController> _reasons = {};
  final Map<String, String> _names = {};

  /// Result line per service from the last submit: `ok:<text>` or `err:<text>`.
  final Map<String, String> _results = {};
  bool _busy = false;
  bool _showInvalid = false;
  String? _summary;

  @override
  void dispose() {
    for (final c in _reasons.values) {
      c.dispose();
    }
    super.dispose();
  }

  TextEditingController _reasonOf(String id) => _reasons.putIfAbsent(id, () => TextEditingController());

  Map<String, String> get _reasonTexts => {for (final e in _reasons.entries) e.key: e.value.text};

  Future<void> _submit(List<ServiceSummary> pending) async {
    final l10n = AppLocalizations.of(context);
    final ids = pending.map((s) => s.id).toList();
    if (_busy) return;
    if (!decisionsReady(ids, _choices, _reasonTexts)) {
      setState(() => _showInvalid = true);
      return;
    }
    setState(() {
      _busy = true;
      _showInvalid = false;
      _results.clear();
      _summary = null;
      for (final s in pending) {
        _names[s.id] = '${s.reference} · ${s.catalogService.name(Localizations.localeOf(context).languageCode)}';
      }
    });
    final api = ref.read(deliveryApiProvider);
    final approve = pending.where((s) => _choices[s.id] == HandoverChoice.approve).toList();
    final decline = pending.where((s) => _choices[s.id] == HandoverChoice.decline).toList();
    var approved = 0;
    var failed = 0;
    final results = <String, String>{};

    String errText(ApiException e) => projectErrorText(l10n, e);

    if (approve.length == 1) {
      final s = approve.first;
      try {
        await api.approveHandover(s.id, version: s.version, idempotencyKey: newIdempotencyKey());
        results[s.id] = 'ok:${l10n.dlHandoverApproved}';
        approved++;
      } on ApiException catch (e) {
        results[s.id] = 'err:${errText(e)}';
        failed++;
      }
    } else if (approve.length > 1) {
      try {
        final batch = await api.approveHandovers(approve.map((s) => s.id).toList());
        for (final item in batch.items) {
          if (item.approved) {
            results[item.serviceId] = 'ok:${l10n.dlHandoverApproved}';
          } else {
            results[item.serviceId] = 'err:${l10n.text(batchErrorKey(item.errorCode))}';
          }
        }
        approved += batch.approved;
        failed += batch.failed;
      } on ApiException catch (e) {
        for (final s in approve) {
          results[s.id] = 'err:${errText(e)}';
        }
        failed += approve.length;
      }
    }
    for (final s in decline) {
      try {
        await api.declineHandover(s.id, reason: _reasons[s.id]!.text, version: s.version, idempotencyKey: newIdempotencyKey());
        results[s.id] = 'ok:${l10n.dlHandoverDeclined}';
        approved++; // `approved` counts every decision that went through (approve or decline); see dlBatchSummary
      } on ApiException catch (e) {
        results[s.id] = 'err:${errText(e)}';
        failed++;
      }
    }
    if (!mounted) return;
    setState(() {
      _busy = false;
      _results.addAll(results);
      _summary = l10n.dlBatchSummary(approved, failed);
      // Done services leave the list; failed ones stay and keep their choice so the client can retry or change it.
      results.forEach((id, r) {
        if (r.startsWith('ok:')) {
          _choices.remove(id); // the controller stays until dispose(): the card may still be on screen this frame
        }
      });
    });
    invalidateProjectData(ref, projectId: widget.projectId);
    ref.invalidate(pendingHandoversProvider(widget.projectId));
    for (final id in results.keys) {
      ref.invalidate(serviceDetailProvider(id));
      ref.invalidate(serviceHistoryProvider(id));
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final language = ref.watch(localeControllerProvider).languageCode;
    final pending = ref.watch(pendingHandoversProvider(widget.projectId));
    return Scaffold(
      appBar: AppBar(title: Text(l10n.dlHandoverTitle)),
      body: pending.when(
        loading: () => const Center(child: CircularProgressIndicator(key: Key('handover-loading'))),
        error: (e, _) => e is ApiException
            ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(pendingHandoversProvider(widget.projectId)))
            : const SizedBox.shrink(),
        data: (list) => ListView(
          key: const Key('handover-list'),
          padding: const EdgeInsets.all(AppTokens.space4),
          children: [
            if (_summary != null)
              Container(
                key: const Key('handover-summary'),
                margin: const EdgeInsets.only(bottom: AppTokens.space3),
                padding: const EdgeInsets.all(AppTokens.space3),
                decoration: BoxDecoration(
                  color: AppTokens.info.withValues(alpha: 0.1),
                  borderRadius: BorderRadius.circular(AppTokens.radiusMd),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(_summary!, style: const TextStyle(fontWeight: FontWeight.w600)),
                    for (final e in _results.entries)
                      Text(
                        '${_names[e.key] ?? e.key}: ${e.value.substring(e.value.indexOf(':') + 1)}',
                        key: Key('result-${e.key}'),
                        style: TextStyle(color: e.value.startsWith('ok:') ? AppTokens.success : AppTokens.error),
                      ),
                  ],
                ),
              ),
            if (list.isEmpty)
              Padding(
                padding: const EdgeInsets.only(top: AppTokens.space6),
                child: Text(l10n.dlHandoverNone, key: const Key('handover-none'), textAlign: TextAlign.center),
              )
            else ...[
              Text(l10n.dlHandoverIntro),
              const SizedBox(height: AppTokens.space2),
              Text(l10n.dlChooseEach, style: const TextStyle(color: AppTokens.textSecondary)),
              if (list.length > 1)
                Align(
                  alignment: AlignmentDirectional.centerStart,
                  child: TextButton(
                    key: const Key('approve-all'),
                    onPressed: _busy ? null : () => setState(() { for (final s in list) { _choices[s.id] = HandoverChoice.approve; } }),
                    child: Text(l10n.dlApproveAll),
                  ),
                ),
              for (final s in list) _card(context, s, language),
              const SizedBox(height: AppTokens.space4),
              SubmitButton(
                key: const Key('handover-submit'),
                label: l10n.dlSubmitChoices,
                loading: _busy,
                onPressed: _busy ? null : () => _submit(list),
              ),
              if (_showInvalid)
                Padding(
                  padding: const EdgeInsets.only(top: AppTokens.space2),
                  child: Text(l10n.dlChooseEach, key: const Key('handover-invalid'), style: const TextStyle(color: AppTokens.error)),
                ),
            ],
          ],
        ),
      ),
    );
  }

  Widget _card(BuildContext context, ServiceSummary s, String language) {
    final l10n = AppLocalizations.of(context);
    final choice = _choices[s.id];
    final failure = _results[s.id]?.startsWith('err:') == true ? _results[s.id]!.substring(4) : null;
    return Card(
      key: Key('handover-${s.id}'),
      margin: const EdgeInsets.only(top: AppTokens.space3),
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(s.catalogService.name(language), style: Theme.of(context).textTheme.titleSmall),
            Text('${s.reference} · ${s.projectTitle}', style: const TextStyle(color: AppTokens.textSecondary)),
            const SizedBox(height: AppTokens.space2),
            Wrap(
              spacing: AppTokens.space2,
              children: [
                ChoiceChip(
                  key: Key('choice-approve-${s.id}'),
                  label: Text(l10n.dlApprove),
                  selected: choice == HandoverChoice.approve,
                  onSelected: _busy ? null : (_) => setState(() => _choices[s.id] = HandoverChoice.approve),
                ),
                if (s.canDeclineHandover)
                  ChoiceChip(
                    key: Key('choice-decline-${s.id}'),
                    label: Text(l10n.dlDecline),
                    selected: choice == HandoverChoice.decline,
                    onSelected: _busy ? null : (_) => setState(() => _choices[s.id] = HandoverChoice.decline),
                  ),
              ],
            ),
            if (choice == HandoverChoice.decline)
              Padding(
                padding: const EdgeInsets.only(top: AppTokens.space2),
                child: TextField(
                  key: Key('reason-${s.id}'),
                  controller: _reasonOf(s.id),
                  enabled: !_busy,
                  maxLines: 3,
                  maxLength: reasonMax,
                  onChanged: (_) => setState(() {}),
                  decoration: InputDecoration(
                    labelText: l10n.dlDeclineReason,
                    errorText: _showInvalid && !reasonValid(_reasonOf(s.id).text) ? l10n.dlReasonInvalid : null,
                  ),
                ),
              ),
            if (failure != null)
              Padding(
                padding: const EdgeInsets.only(top: AppTokens.space2),
                child: Text(failure, key: Key('failure-${s.id}'), style: const TextStyle(color: AppTokens.error)),
              ),
          ],
        ),
      ),
    );
  }
}
