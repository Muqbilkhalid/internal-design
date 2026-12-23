import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/auth/presentation/auth_widgets.dart';
import 'package:masar_client/features/delivery/application/delivery_providers.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

const int replyMax = 5000;
const int commentMax = 2000;

/// The freelancer's open question (AWAITING_CLIENT) and the answer form (`reply`). Earlier answered questions are
/// listed read-only.
class QuestionsCard extends ConsumerStatefulWidget {
  const QuestionsCard({super.key, required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  ConsumerState<QuestionsCard> createState() => _QuestionsCardState();
}

class _QuestionsCardState extends ConsumerState<QuestionsCard> {
  final _answer = TextEditingController();
  bool _busy = false;
  bool _invalid = false;
  ApiException? _error;
  String _key = newIdempotencyKey();

  @override
  void dispose() {
    _answer.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    if (_busy) return;
    final text = _answer.text.trim();
    if (text.isEmpty || text.length > replyMax) {
      setState(() => _invalid = true);
      return;
    }
    setState(() {
      _busy = true;
      _invalid = false;
      _error = null;
    });
    final l10n = AppLocalizations.of(context);
    try {
      await ref.read(deliveryApiProvider).reply(widget.service.id, text: text, version: widget.service.version, idempotencyKey: _key);
      if (!mounted) return;
      _answer.clear();
      _key = newIdempotencyKey();
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.dlAnswerSent)));
      invalidateDelivery(ref, projectId: widget.projectId, serviceId: widget.service.id);
    } on ApiException catch (e) {
      if (!mounted) return;
      if (!e.isConnectivity) _key = newIdempotencyKey();
      if (e.status == 409 || e.status == 403 || e.status == 404) {
        showApiErrorSnack(context, e);
        invalidateDelivery(ref, projectId: widget.projectId, serviceId: widget.service.id);
      } else {
        _error = e;
      }
    }
    if (mounted) setState(() => _busy = false);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final requests = ref.watch(infoRequestsProvider(widget.service.id));
    return Card(
      key: const Key('questions-card'),
      margin: const EdgeInsets.only(top: AppTokens.space4),
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.dlQuestionsTitle, style: Theme.of(context).textTheme.titleSmall),
            const SizedBox(height: AppTokens.space2),
            Text(l10n.dlQuestionWaiting, style: const TextStyle(color: AppTokens.textSecondary)),
            const SizedBox(height: AppTokens.space2),
            requests.when(
              loading: () => const LinearProgressIndicator(),
              error: (e, _) => e is ApiException
                  ? ErrorRetryView(error: e, onRetry: () => ref.invalidate(infoRequestsProvider(widget.service.id)))
                  : const SizedBox.shrink(),
              data: (list) => Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  for (final r in list.reversed)
                    Padding(
                      key: Key('question-${r.id}'),
                      padding: const EdgeInsets.only(bottom: AppTokens.space2),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(r.question, style: const TextStyle(fontWeight: FontWeight.w600)),
                          if (r.answer != null) Text('${l10n.dlYourAnswer}: ${r.answer}', style: const TextStyle(color: AppTokens.textSecondary)),
                        ],
                      ),
                    ),
                ],
              ),
            ),
            TextField(
              key: const Key('answer-field'),
              controller: _answer,
              enabled: !_busy,
              maxLines: 4,
              maxLength: replyMax,
              decoration: InputDecoration(labelText: l10n.dlAnswerLabel, errorText: _invalid ? l10n.dlAnswerInvalid : null),
            ),
            if (_error != null) ErrorBanner(message: projectErrorText(l10n, _error!)),
            SubmitButton(key: const Key('answer-send'), label: l10n.dlSendAnswer, loading: _busy, onPressed: _busy ? null : _send),
          ],
        ),
      ),
    );
  }
}

/// Rate once: 1-5 stars and an optional comment. Shown only while `rate` is allowed and `rated` is false; after a
/// success the service is reloaded, so the form is replaced by the "you rated" note.
class RatingCard extends ConsumerStatefulWidget {
  const RatingCard({super.key, required this.service, required this.projectId});

  final ServiceSummary service;
  final String projectId;

  @override
  ConsumerState<RatingCard> createState() => _RatingCardState();
}

class _RatingCardState extends ConsumerState<RatingCard> {
  final _comment = TextEditingController();
  int _stars = 0;
  bool _busy = false;
  bool _starsMissing = false;
  bool _commentTooLong = false;
  ApiException? _error;

  @override
  void dispose() {
    _comment.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_busy) return;
    final tooLong = _comment.text.trim().length > commentMax;
    if (_stars < 1 || tooLong) {
      setState(() {
        _starsMissing = _stars < 1;
        _commentTooLong = tooLong;
      });
      return;
    }
    setState(() {
      _busy = true;
      _starsMissing = false;
      _commentTooLong = false;
      _error = null;
    });
    final l10n = AppLocalizations.of(context);
    try {
      await ref.read(deliveryApiProvider).rate(widget.service.id, stars: _stars, comment: _comment.text);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(l10n.dlRatedThanks)));
      invalidateDelivery(ref, projectId: widget.projectId, serviceId: widget.service.id);
    } on ApiException catch (e) {
      if (!mounted) return;
      if (e.code == 'already_rated') {
        // Someone (another device) rated already: reload so the form disappears.
        showApiErrorSnack(context, e);
        invalidateDelivery(ref, projectId: widget.projectId, serviceId: widget.service.id);
      } else if (e.status == 409 || e.status == 403 || e.status == 404) {
        showApiErrorSnack(context, e);
        invalidateDelivery(ref, projectId: widget.projectId, serviceId: widget.service.id);
      } else {
        _error = e;
      }
    }
    if (mounted) setState(() => _busy = false);
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Card(
      key: const Key('rating-card'),
      margin: const EdgeInsets.only(top: AppTokens.space4),
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(l10n.dlRateTitle, style: Theme.of(context).textTheme.titleSmall),
            const SizedBox(height: AppTokens.space1),
            Text(l10n.dlRateIntro, style: const TextStyle(color: AppTokens.textSecondary)),
            const SizedBox(height: AppTokens.space2),
            Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                for (var i = 1; i <= 5; i++)
                  IconButton(
                    key: Key('star-$i'),
                    tooltip: l10n.dlStars(i),
                    onPressed: _busy ? null : () => setState(() => _stars = i),
                    icon: Icon(i <= _stars ? Icons.star : Icons.star_border, color: AppTokens.warning),
                  ),
              ],
            ),
            if (_starsMissing)
              Text(l10n.dlStarsRequired, key: const Key('stars-required'), style: const TextStyle(color: AppTokens.error)),
            TextField(
              key: const Key('rating-comment'),
              controller: _comment,
              enabled: !_busy,
              maxLines: 3,
              decoration: InputDecoration(labelText: l10n.dlComment, errorText: _commentTooLong ? l10n.dlCommentInvalid : null),
            ),
            if (_error != null) ErrorBanner(message: projectErrorText(l10n, _error!)),
            const SizedBox(height: AppTokens.space2),
            SubmitButton(key: const Key('rating-submit'), label: l10n.dlRateSubmit, loading: _busy, onPressed: _busy ? null : _submit),
          ],
        ),
      ),
    );
  }
}
