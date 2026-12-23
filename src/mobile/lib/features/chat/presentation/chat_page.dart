import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/format.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/chat/application/chat_providers.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/chat/presentation/chat_error_text.dart';
import 'package:masar_client/features/delivery/application/delivery_providers.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// Chat of one project (p7 M5): newest message at the bottom, live through the hub, text and up to 10 attachments.
/// A read-only chat (`canWrite` false: reassigned freelancer rules; a client normally always can write, also after
/// the project ended) shows a notice instead of the composer.
class ChatPage extends ConsumerStatefulWidget {
  const ChatPage({required this.projectId, super.key});

  final String projectId;

  @override
  ConsumerState<ChatPage> createState() => _ChatPageState();
}

class _ChatPageState extends ConsumerState<ChatPage> {
  final _input = TextEditingController();

  @override
  void dispose() {
    _input.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final controller = ref.read(chatControllerProvider(widget.projectId).notifier);
    final text = _input.text;
    final problem = controller.validate(text);
    if (problem != null) {
      final l10n = AppLocalizations.of(context);
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(problem == ChatInputProblem.tooLong ? l10n.chatTooLong : l10n.chatNothingToSend),
      ));
      return;
    }
    final sent = await controller.send(text);
    if (sent) _input.clear();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final state = ref.watch(chatControllerProvider(widget.projectId));
    final controller = ref.read(chatControllerProvider(widget.projectId).notifier);
    final projectTitle = ref.watch(projectDetailProvider(widget.projectId)).valueOrNull?.title;
    final auth = ref.watch(authControllerProvider);
    final myId = auth is AuthSignedIn ? auth.me.id : null;

    Widget body;
    if (state.loading && state.items.isEmpty) {
      body = const Center(child: CircularProgressIndicator(key: Key('chat-loading')));
    } else if (state.error != null && state.items.isEmpty) {
      body = ErrorRetryView(error: state.error!, onRetry: controller.refresh);
    } else if (state.items.isEmpty) {
      body = Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTokens.space8),
          child: Text(l10n.chatEmpty, key: const Key('chat-empty'), textAlign: TextAlign.center),
        ),
      );
    } else {
      body = ListView.builder(
        key: const Key('chat-list'),
        reverse: true, // newest first from the API = bottom-up on screen
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppTokens.space3),
        itemCount: state.items.length + 1,
        itemBuilder: (context, i) {
          if (i == state.items.length) {
            if (state.loadingMore) {
              return const Center(child: Padding(padding: EdgeInsets.all(AppTokens.space3), child: CircularProgressIndicator()));
            }
            return state.hasMore
                ? Center(child: TextButton(key: const Key('chat-older'), onPressed: controller.loadMore, child: Text(l10n.chatLoadOlder)))
                : const SizedBox(height: AppTokens.space2);
          }
          return MessageBubble(message: state.items[i], mine: state.items[i].isMine(myId));
        },
      );
    }

    return Scaffold(
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(l10n.tabMessages),
            if (projectTitle != null)
              Text(projectTitle, key: const Key('chat-project-title'), style: Theme.of(context).textTheme.labelMedium),
          ],
        ),
        actions: [
          Padding(
            padding: const EdgeInsetsDirectional.only(end: AppTokens.space4),
            child: Center(
              child: Text(
                state.live ? l10n.chatLive : l10n.chatNotLive,
                key: Key(state.live ? 'chat-live' : 'chat-not-live'),
                style: Theme.of(context).textTheme.labelSmall?.copyWith(
                      color: state.live ? AppTokens.success : AppTokens.textTertiary,
                    ),
              ),
            ),
          ),
        ],
      ),
      body: SafeArea(
        child: Column(
          children: [
            Expanded(
              child: RefreshIndicator(
                onRefresh: controller.refresh,
                child: body is ListView
                    ? body
                    : LayoutBuilder(
                        builder: (context, constraints) => SingleChildScrollView(
                          physics: const AlwaysScrollableScrollPhysics(),
                          child: SizedBox(height: constraints.maxHeight, child: body),
                        ),
                      ),
              ),
            ),
            if (!state.canWrite)
              Container(
                key: const Key('chat-readonly'),
                width: double.infinity,
                padding: const EdgeInsets.all(AppTokens.space4),
                color: AppTokens.textTertiary.withValues(alpha: 0.1),
                child: Text(l10n.chatReadOnly, textAlign: TextAlign.center),
              )
            else
              _Composer(
                state: state,
                input: _input,
                onSend: _send,
                onAttach: controller.attach,
                onRemove: controller.removePending,
              ),
          ],
        ),
      ),
    );
  }
}

/// One message. Mine at the end side, the others at the start (flips in RTL). A hidden message shows a notice only.
class MessageBubble extends ConsumerWidget {
  const MessageBubble({required this.message, required this.mine, super.key});

  final ChatMessage message;
  final bool mine;

  String _sender(AppLocalizations l10n) {
    if (mine) return l10n.chatYou;
    switch (message.senderRole) {
      case ChatRoles.admin:
        return l10n.chatRoleAdmin;
      case ChatRoles.client:
        return message.senderName ?? l10n.chatRoleClient;
      default:
        // Null while the freelancer only holds an offer (BR-28) and for other freelancers (BR-27).
        return message.senderName ?? l10n.chatRoleFreelancer;
    }
  }

  Future<void> _open(BuildContext context, WidgetRef ref, ChatAttachment a) async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    var opened = false;
    try {
      final link = await ref.read(projectsApiProvider).fileDownloadLink(a.fileId);
      final uri = Uri.tryParse(link.url);
      opened = uri != null && await ref.read(linkOpenerProvider).open(uri);
    } on ApiException {
      opened = false;
    }
    if (!opened) messenger.showSnackBar(SnackBar(content: Text(l10n.chatOpenFailed)));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final color = mine ? AppTokens.actionAccent.withValues(alpha: 0.12) : theme.colorScheme.surfaceContainerHighest;
    return Align(
      alignment: mine ? AlignmentDirectional.centerEnd : AlignmentDirectional.centerStart,
      child: ConstrainedBox(
        constraints: BoxConstraints(maxWidth: MediaQuery.sizeOf(context).width * 0.8),
        child: Container(
          key: Key('message-${message.id}'),
          margin: const EdgeInsets.symmetric(vertical: AppTokens.space1),
          padding: const EdgeInsets.all(AppTokens.space3),
          decoration: BoxDecoration(color: color, borderRadius: BorderRadius.circular(AppTokens.radiusMd)),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(_sender(l10n), style: theme.textTheme.labelMedium?.copyWith(fontWeight: FontWeight.w600)),
              const SizedBox(height: AppTokens.space1),
              if (message.isHidden)
                Text(l10n.chatHidden,
                    key: Key('hidden-${message.id}'),
                    style: const TextStyle(fontStyle: FontStyle.italic, color: AppTokens.textSecondary))
              else ...[
                if ((message.body ?? '').isNotEmpty) Text(message.body!),
                for (final a in message.attachments)
                  Padding(
                    padding: const EdgeInsets.only(top: AppTokens.space2),
                    child: ActionChip(
                      key: Key('attachment-${a.fileId}'),
                      avatar: const Icon(Icons.attach_file, size: 18),
                      label: Text(a.name, overflow: TextOverflow.ellipsis),
                      onPressed: () => _open(context, ref, a),
                    ),
                  ),
              ],
              const SizedBox(height: AppTokens.space1),
              Text(
                formatDateTimeShort(message.createdAt),
                style: theme.textTheme.labelSmall?.copyWith(color: AppTokens.textTertiary),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _Composer extends StatelessWidget {
  const _Composer({
    required this.state,
    required this.input,
    required this.onSend,
    required this.onAttach,
    required this.onRemove,
  });

  final ChatState state;
  final TextEditingController input;
  final VoidCallback onSend;
  final VoidCallback onAttach;
  final void Function(String fileId) onRemove;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final busy = state.sending || state.uploading;
    return Material(
      elevation: 4,
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space2),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            if (state.sendError != null)
              Padding(
                padding: const EdgeInsets.all(AppTokens.space2),
                child: Text(chatSendErrorText(l10n, state.sendError!),
                    key: const Key('chat-send-error'), style: const TextStyle(color: AppTokens.error)),
              ),
            for (final problem in state.uploadProblems)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: AppTokens.space2),
                child: Text(chatUploadProblemText(l10n, problem), style: const TextStyle(color: AppTokens.error)),
              ),
            if (state.attachLimitHit)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: AppTokens.space2),
                child: Text(l10n.chatAttachLimit, key: const Key('chat-attach-limit'), style: const TextStyle(color: AppTokens.error)),
              ),
            if (state.pending.isNotEmpty) ...[
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: AppTokens.space2),
                child: Text(
                  l10n.chatAttachmentsCount(state.pending.length, ChatLimits.maxAttachments),
                  style: Theme.of(context).textTheme.labelSmall,
                ),
              ),
              Wrap(
                spacing: AppTokens.space2,
                children: [
                  for (final f in state.pending)
                    InputChip(
                      key: Key('pending-${f.id}'),
                      label: Text(f.name, overflow: TextOverflow.ellipsis),
                      deleteButtonTooltipMessage: l10n.chatRemoveAttachment,
                      onDeleted: () => onRemove(f.id),
                    ),
                ],
              ),
            ],
            if (state.uploading)
              Padding(
                padding: const EdgeInsets.all(AppTokens.space2),
                child: Row(children: [
                  const SizedBox(width: 16, height: 16, child: CircularProgressIndicator(strokeWidth: 2)),
                  const SizedBox(width: AppTokens.space2),
                  Text(l10n.chatUploading),
                ]),
              ),
            Row(
              crossAxisAlignment: CrossAxisAlignment.end,
              children: [
                IconButton(
                  key: const Key('chat-attach'),
                  tooltip: l10n.chatAttach,
                  icon: const Icon(Icons.attach_file),
                  onPressed: busy ? null : onAttach,
                ),
                Expanded(
                  child: TextField(
                    key: const Key('chat-input'),
                    controller: input,
                    minLines: 1,
                    maxLines: 5,
                    textInputAction: TextInputAction.newline,
                    decoration: InputDecoration(hintText: l10n.chatInputHint),
                  ),
                ),
                IconButton(
                  key: const Key('chat-send'),
                  tooltip: l10n.chatSend,
                  icon: const Icon(Icons.send),
                  onPressed: busy ? null : onSend,
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
