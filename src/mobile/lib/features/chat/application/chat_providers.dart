import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/realtime/realtime_client.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';
import 'package:masar_client/features/notifications/application/notifications_providers.dart';
import 'package:masar_client/features/projects/application/file_upload_service.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

// ---------------------------------------------------------------- unread chats (Messages tab badge)

final chatsUnreadProvider = NotifierProvider.autoDispose<ChatsUnreadController, MyChatsUnread>(
  ChatsUnreadController.new,
);

/// `GET /chats/unread`: the total on the Messages tab. Re-read on `unreadChanged`, after a reconnect, on a
/// foreground push and every poll tick (same as the bell).
class ChatsUnreadController extends AutoDisposeNotifier<MyChatsUnread> {
  @override
  MyChatsUnread build() {
    final realtime = ref.read(realtimeClientProvider);
    final subscriptions = <StreamSubscription<Object?>>[
      realtime.unreadChanged.listen((_) => refresh()),
      realtime.reconnected.listen((_) => refresh()),
      ref.read(pushServiceProvider).received.listen((_) => refresh()),
    ];
    final interval = ref.read(unreadPollIntervalProvider);
    final timer = interval == null ? null : Timer.periodic(interval, (_) => refresh());
    ref.onDispose(() {
      for (final s in subscriptions) {
        s.cancel();
      }
      timer?.cancel();
    });
    Future<void>.microtask(refresh);
    return const MyChatsUnread.empty();
  }

  Future<void> refresh() async {
    try {
      state = await ref.read(chatApiProvider).unread();
    } on ApiException {
      // Keep the last number.
    }
  }
}

// ---------------------------------------------------------------- one chat

class ChatState {
  const ChatState({
    this.items = const [],
    this.nextBefore,
    this.canWrite = true,
    this.loading = true,
    this.loadingMore = false,
    this.sending = false,
    this.uploading = false,
    this.live = false,
    this.pending = const [],
    this.uploadProblems = const [],
    this.error,
    this.sendError,
    this.attachLimitHit = false,
  });

  /// Newest first (the page order); the screen shows them bottom-up.
  final List<ChatMessage> items;
  final int? nextBefore;

  /// `ChatPageDto.canWrite`: false for a read-only chat; the composer is replaced by a notice.
  final bool canWrite;
  final bool loading;
  final bool loadingMore;
  final bool sending;
  final bool uploading;

  /// This device joined the project group (live updates on).
  final bool live;

  /// Uploaded and not sent yet (at most [ChatLimits.maxAttachments]).
  final List<FileInfo> pending;
  final List<UploadOutcome> uploadProblems;
  final ApiException? error;
  final ApiException? sendError;
  final bool attachLimitHit;

  bool get hasMore => nextBefore != null;

  ChatState copyWith({
    List<ChatMessage>? items,
    int? nextBefore,
    bool clearNextBefore = false,
    bool? canWrite,
    bool? loading,
    bool? loadingMore,
    bool? sending,
    bool? uploading,
    bool? live,
    List<FileInfo>? pending,
    List<UploadOutcome>? uploadProblems,
    ApiException? error,
    bool clearError = false,
    ApiException? sendError,
    bool clearSendError = false,
    bool? attachLimitHit,
  }) =>
      ChatState(
        items: items ?? this.items,
        nextBefore: clearNextBefore ? null : (nextBefore ?? this.nextBefore),
        canWrite: canWrite ?? this.canWrite,
        loading: loading ?? this.loading,
        loadingMore: loadingMore ?? this.loadingMore,
        sending: sending ?? this.sending,
        uploading: uploading ?? this.uploading,
        live: live ?? this.live,
        pending: pending ?? this.pending,
        uploadProblems: uploadProblems ?? this.uploadProblems,
        error: clearError ? null : (error ?? this.error),
        sendError: clearSendError ? null : (sendError ?? this.sendError),
        attachLimitHit: attachLimitHit ?? this.attachLimitHit,
      );
}

/// Why a message could not be sent before calling the API.
enum ChatInputProblem { empty, tooLong }

/// Merges messages by id, newest first (by `seq`). Used for pages, live events and the sent message, so a message
/// that arrives twice (REST answer + hub event) shows once.
List<ChatMessage> mergeMessages(List<ChatMessage> current, Iterable<ChatMessage> incoming) {
  final byId = {for (final m in current) m.id: m};
  for (final m in incoming) {
    byId[m.id] = m; // the newest copy wins (a hidden message replaces the visible one)
  }
  return byId.values.toList()..sort((a, b) => b.seq.compareTo(a.seq));
}

final chatControllerProvider =
    NotifierProvider.autoDispose.family<ChatController, ChatState, String>(ChatController.new);

/// Chat of one project (p7 M5): REST for history and sending, the hub for live messages.
///
/// Live rules (same as the web fix in p7 M4): join the project group when the screen opens and leave when it
/// closes; re-fetch the newest page after a reconnect (the hub does not replay events); events are accepted only while
/// this chat is the open one; since the p7 M7 backend the payload also has `projectId`, checked too.
class ChatController extends AutoDisposeFamilyNotifier<ChatState, String> {
  late final String _projectId;
  bool _disposed = false;

  @override
  ChatState build(String arg) {
    _projectId = arg;
    final realtime = ref.read(realtimeClientProvider);
    final subscriptions = <StreamSubscription<Object?>>[
      realtime.messageCreated.listen(_onCreated),
      realtime.messageHidden.listen(_onHidden),
      realtime.reconnected.listen((_) => refresh()),
    ];
    unawaited(realtime.join(_projectId).then((joined) {
      if (joined && !_disposed) state = state.copyWith(live: true);
    }));
    ref.onDispose(() {
      _disposed = true;
      for (final s in subscriptions) {
        s.cancel();
      }
      unawaited(realtime.leave(_projectId));
    });
    Future<void>.microtask(refresh);
    return const ChatState();
  }

  /// Loads the newest page (open, pull to refresh, after a reconnect). Messages that arrived live in the meantime
  /// are kept.
  Future<void> refresh() async {
    state = state.copyWith(loading: state.items.isEmpty, clearError: true);
    try {
      final page = await ref.read(chatApiProvider).messages(_projectId);
      if (_disposed) return;
      // Older pages the user already loaded stay, with their own cursor.
      final keepsOlder = page.items.isNotEmpty && state.items.any((m) => m.seq < page.items.last.seq);
      state = state.copyWith(
        items: mergeMessages(state.items, page.items),
        nextBefore: keepsOlder ? state.nextBefore : page.nextBefore,
        clearNextBefore: !keepsOlder && page.nextBefore == null,
        canWrite: page.canWrite,
        loading: false,
      );
      await _markReadLatest();
    } on ApiException catch (e) {
      state = state.copyWith(loading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    final cursor = state.nextBefore;
    if (cursor == null || state.loadingMore || state.loading) return;
    state = state.copyWith(loadingMore: true, clearError: true);
    try {
      final page = await ref.read(chatApiProvider).messages(_projectId, before: cursor);
      state = state.copyWith(
        items: mergeMessages(state.items, page.items),
        nextBefore: page.nextBefore,
        clearNextBefore: page.nextBefore == null,
        loadingMore: false,
      );
    } on ApiException catch (e) {
      state = state.copyWith(loadingMore: false, error: e);
    }
  }

  /// An event of another project's chat is ignored (an older server sends no `projectId`: then it is accepted).
  bool _isOtherProject(ChatMessage m) => m.projectId != null && m.projectId != _projectId;

  void _onCreated(ChatMessage message) {
    if (_isOtherProject(message)) return;
    if (state.items.any((m) => m.id == message.id)) return;
    state = state.copyWith(items: mergeMessages(state.items, [message]));
    unawaited(_markReadLatest(messageId: message.id));
  }

  void _onHidden(ChatMessage message) {
    if (_isOtherProject(message)) return;
    if (!state.items.any((m) => m.id == message.id)) return;
    state = state.copyWith(items: mergeMessages(state.items, [message]));
  }

  /// `POST /projects/{id}/messages/read` for the newest message (the marker only moves forward). Best effort.
  Future<void> _markReadLatest({String? messageId}) async {
    final latest = messageId ?? (state.items.isEmpty ? null : state.items.first.id);
    if (latest == null) return;
    try {
      await ref.read(chatApiProvider).markRead(_projectId, messageId: latest);
    } on ApiException {
      // The next open or live message marks again.
    }
  }

  /// Checks the text and the attachments before a send; null = fine.
  ChatInputProblem? validate(String text) {
    final trimmed = text.trim();
    if (trimmed.isEmpty && state.pending.isEmpty) return ChatInputProblem.empty;
    if (trimmed.length > ChatLimits.maxBodyLength) return ChatInputProblem.tooLong;
    return null;
  }

  /// Sends the text and the uploaded attachments. Returns true when the server stored the message.
  Future<bool> send(String text) async {
    if (state.sending || state.uploading || !state.canWrite) return false;
    if (validate(text) != null) return false;
    state = state.copyWith(sending: true, clearSendError: true);
    try {
      final message = await ref.read(chatApiProvider).send(
            _projectId,
            body: text,
            fileIds: [for (final f in state.pending) f.id],
          );
      state = state.copyWith(
        items: mergeMessages(state.items, [message]),
        pending: const [],
        uploadProblems: const [],
        attachLimitHit: false,
        sending: false,
      );
      return true;
    } on ApiException catch (e) {
      // 403 chat_read_only: the assignment ended while the screen was open.
      state = state.copyWith(sending: false, sendError: e, canWrite: e.code == 'chat_read_only' ? false : null);
      return false;
    }
  }

  /// Picks files and uploads them with purpose `CHAT_ATTACHMENT`; keeps at most 10 per message.
  Future<void> attach() async {
    if (state.uploading || state.sending || !state.canWrite) return;
    final room = ChatLimits.maxAttachments - state.pending.length;
    if (room <= 0) {
      state = state.copyWith(attachLimitHit: true);
      return;
    }
    state = state.copyWith(uploading: true, uploadProblems: const [], attachLimitHit: false, clearSendError: true);
    final outcomes = await ref.read(fileUploaderProvider).pickAndUpload(purpose: ChatPurposes.chatAttachment);
    final ok = [for (final o in outcomes) if (o.isOk) o.file!];
    state = state.copyWith(
      uploading: false,
      pending: [...state.pending, ...ok.take(room)],
      uploadProblems: [for (final o in outcomes) if (!o.isOk) o],
      attachLimitHit: ok.length > room,
    );
  }

  void removePending(String fileId) {
    state = state.copyWith(
      pending: [for (final f in state.pending) if (f.id != fileId) f],
      attachLimitHit: false,
    );
  }
}
