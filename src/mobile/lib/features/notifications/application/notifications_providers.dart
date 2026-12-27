import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/realtime/realtime_client.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';

/// Poll interval of the unread counters (same 60 s safety net as the web bell). Null disables the timer (tests).
final unreadPollIntervalProvider = Provider<Duration?>((ref) => const Duration(seconds: 60));

/// Keeps the live connection and push registration in step with the session: open while signed in, closed after.
/// Watched by the shell. Push registration needs the session, so it runs only when signed in; the token is deleted
/// by [AuthController.signOut] BEFORE the session is cleared.
final liveConnectionProvider = Provider.autoDispose<void>((ref) {
  final auth = ref.watch(authControllerProvider);
  final realtime = ref.read(realtimeClientProvider);
  // The shell leaves the tree at sign-out: close the connection with it (the token is gone).
  ref.onDispose(() => unawaited(realtime.stop()));
  if (auth is AuthSignedIn) {
    unawaited(realtime.start().catchError((Object _) {}));
    unawaited(ref.read(pushServiceProvider).init());
  } else {
    unawaited(realtime.stop());
  }
});

// ---------------------------------------------------------------- unread counter (bell badge)

final unreadNotificationsProvider = NotifierProvider.autoDispose<UnreadNotificationsController, int>(
  UnreadNotificationsController.new,
);

/// The unread number on the bell: loaded once, set by the hub event `unreadNotifications`, re-read after a
/// reconnect, a foreground push and every poll tick.
class UnreadNotificationsController extends AutoDisposeNotifier<int> {
  @override
  int build() {
    final realtime = ref.read(realtimeClientProvider);
    final subscriptions = <StreamSubscription<Object?>>[
      realtime.unreadNotifications.listen((n) => state = n),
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
    return 0;
  }

  Future<void> refresh() async {
    try {
      state = await ref.read(notificationsApiProvider).unreadCount();
    } on ApiException {
      // Keep the last number; the next event or tick retries.
    }
  }

  /// A mark-read answer carries the new total.
  void set(int unread) => state = unread;
}

// ---------------------------------------------------------------- notifications list

class NotificationsState {
  const NotificationsState({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.unreadOnly = false,
    this.loading = true,
    this.loadingMore = false,
    this.error,
  });

  final List<AppNotification> items;
  final int page;
  final int total;
  final bool unreadOnly;
  final bool loading;
  final bool loadingMore;
  final ApiException? error;

  bool get hasMore => items.length < total;

  NotificationsState copyWith({
    List<AppNotification>? items,
    int? page,
    int? total,
    bool? unreadOnly,
    bool? loading,
    bool? loadingMore,
    ApiException? error,
    bool clearError = false,
  }) =>
      NotificationsState(
        items: items ?? this.items,
        page: page ?? this.page,
        total: total ?? this.total,
        unreadOnly: unreadOnly ?? this.unreadOnly,
        loading: loading ?? this.loading,
        loadingMore: loadingMore ?? this.loadingMore,
        error: clearError ? null : (error ?? this.error),
      );
}

const int notificationsPageSize = 20;

final notificationsListProvider = NotifierProvider.autoDispose<NotificationsController, NotificationsState>(
  NotificationsController.new,
);

class NotificationsController extends AutoDisposeNotifier<NotificationsState> {
  var _generation = 0;

  @override
  NotificationsState build() {
    Future<void>.microtask(refresh);
    return const NotificationsState();
  }

  Future<void> refresh() async {
    final generation = ++_generation;
    state = state.copyWith(loading: state.items.isEmpty, clearError: true);
    try {
      final page = await ref
          .read(notificationsApiProvider)
          .list(pageSize: notificationsPageSize, unreadOnly: state.unreadOnly);
      if (generation != _generation) return;
      state = state.copyWith(items: page.items, page: page.page, total: page.total, loading: false);
    } on ApiException catch (e) {
      if (generation != _generation) return;
      state = state.copyWith(loading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    if (state.loadingMore || state.loading || !state.hasMore) return;
    final generation = _generation;
    state = state.copyWith(loadingMore: true, clearError: true);
    try {
      final page = await ref
          .read(notificationsApiProvider)
          .list(page: state.page + 1, pageSize: notificationsPageSize, unreadOnly: state.unreadOnly);
      if (generation != _generation) return;
      state = state.copyWith(
        items: [...state.items, ...page.items],
        page: page.page,
        total: page.total,
        loadingMore: false,
      );
    } on ApiException catch (e) {
      if (generation != _generation) return;
      state = state.copyWith(loadingMore: false, error: e);
    }
  }

  Future<void> setUnreadOnly(bool unreadOnly) {
    state = NotificationsState(unreadOnly: unreadOnly);
    return refresh();
  }

  /// Marks one as read (best effort: a failure keeps it unread and the badge as it was).
  Future<void> markRead(AppNotification n) async {
    if (n.isRead) return;
    try {
      final result = await ref.read(notificationsApiProvider).markRead(n.id);
      ref.read(unreadNotificationsProvider.notifier).set(result.unread);
      // In the unread-only view a read item leaves the list; otherwise it stays, shown as read.
      state = state.copyWith(
        items: [
          for (final item in state.items)
            if (item.id != n.id)
              item
            else if (!state.unreadOnly)
              item.asRead(),
        ],
      );
    } on ApiException {
      // Keep it unread.
    }
  }

  /// `POST /notifications/read-all`. Returns false when it failed (the screen shows a message).
  Future<bool> markAllRead() async {
    try {
      final result = await ref.read(notificationsApiProvider).markAllRead();
      ref.read(unreadNotificationsProvider.notifier).set(result.unread);
      state = state.unreadOnly
          ? state.copyWith(items: const [], total: 0, page: 1)
          : state.copyWith(items: [for (final item in state.items) item.asRead()]);
      return true;
    } on ApiException {
      return false;
    }
  }
}
