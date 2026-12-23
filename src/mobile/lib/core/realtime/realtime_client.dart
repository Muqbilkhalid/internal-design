import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:signalr_netcore/signalr_client.dart';

/// Hub event names of `/hubs/realtime` (p7 M1 section 1.2 and 2.1). Same names as the web app.
abstract final class HubEvents {
  static const String messageCreated = 'messageCreated';
  static const String messageHidden = 'messageHidden';
  static const String unreadChanged = 'unreadChanged';
  static const String unreadNotifications = 'unreadNotifications';
}

/// Hub methods the client may call. Sending a message is NOT a hub method (REST only).
abstract final class HubMethods {
  static const String joinProject = 'JoinProject';
  static const String leaveProject = 'LeaveProject';
}

/// The live connection behind a Dart interface (the only place that touches the SignalR plugin), so screens and
/// tests never depend on it.
///
/// Rules copied from the web client (`realtime.ts`, p7 M4 live fix):
/// - the access token is read again for every (re)connect, and refreshed first when expired (the web negotiated before
///   the token was restored and got 401);
/// - [join] starts the connection if needed and retries ONE failed start;
/// - after a reconnect every joined project is joined again and [reconnected] fires, so screens re-fetch what they
///   missed (the hub does not replay events).
abstract class RealtimeClient {
  /// `messageCreated` for a project this device joined. The payload has no `projectId` (P7M4R-1): keep one joined
  /// chat per screen and filter by the joined project.
  Stream<ChatMessage> get messageCreated;
  Stream<ChatMessage> get messageHidden;

  /// `unreadChanged {projectId, unread}`.
  Stream<ChatUnread> get unreadChanged;

  /// `unreadNotifications {unread}`.
  Stream<int> get unreadNotifications;

  /// The connection came back (automatic reconnect or a restart).
  Stream<void> get reconnected;

  /// Opens the connection if it is not open. Throws when the hub is unreachable.
  Future<void> start();
  Future<void> stop();

  /// `JoinProject`. Returns false when the hub refused or could not be reached (the chat then works without live
  /// updates and refreshes on pull / reconnect).
  Future<bool> join(String projectId);
  Future<void> leave(String projectId);
}

/// A client that never connects (flag-less default for tests and signed-out state).
class NoopRealtimeClient implements RealtimeClient {
  const NoopRealtimeClient();

  @override
  Stream<ChatMessage> get messageCreated => const Stream.empty();
  @override
  Stream<ChatMessage> get messageHidden => const Stream.empty();
  @override
  Stream<ChatUnread> get unreadChanged => const Stream.empty();
  @override
  Stream<int> get unreadNotifications => const Stream.empty();
  @override
  Stream<void> get reconnected => const Stream.empty();
  @override
  Future<void> start() async {}
  @override
  Future<void> stop() async {}
  @override
  Future<bool> join(String projectId) async => false;
  @override
  Future<void> leave(String projectId) async {}
}

Map<String, dynamic>? _payload(List<Object?>? args) {
  if (args == null || args.isEmpty) return null;
  final first = args.first;
  return first is Map ? Map<String, dynamic>.from(first) : null;
}

/// SignalR implementation (package `signalr_netcore`, WebSockets with the library's fallbacks).
class SignalRRealtimeClient implements RealtimeClient {
  SignalRRealtimeClient({required this.url, required this.accessToken});

  /// Full hub URL, e.g. `http://10.0.2.2:5189/hubs/realtime`.
  final String url;

  /// Returns a fresh access token (null when signed out). Called by the library for every (re)connect.
  final Future<String?> Function() accessToken;

  HubConnection? _connection;
  Future<void>? _starting;
  final Set<String> _joined = {};

  final _created = StreamController<ChatMessage>.broadcast();
  final _hidden = StreamController<ChatMessage>.broadcast();
  final _unread = StreamController<ChatUnread>.broadcast();
  final _notifications = StreamController<int>.broadcast();
  final _reconnected = StreamController<void>.broadcast();

  @override
  Stream<ChatMessage> get messageCreated => _created.stream;
  @override
  Stream<ChatMessage> get messageHidden => _hidden.stream;
  @override
  Stream<ChatUnread> get unreadChanged => _unread.stream;
  @override
  Stream<int> get unreadNotifications => _notifications.stream;
  @override
  Stream<void> get reconnected => _reconnected.stream;

  HubConnection _build() {
    final connection = HubConnectionBuilder()
        .withUrl(url, options: HttpConnectionOptions(accessTokenFactory: () async => (await accessToken()) ?? ''))
        .withAutomaticReconnect()
        .build();
    connection.on(HubEvents.messageCreated, (args) {
      final json = _payload(args);
      if (json != null) _created.add(ChatMessage.fromJson(json));
    });
    connection.on(HubEvents.messageHidden, (args) {
      final json = _payload(args);
      if (json != null) _hidden.add(ChatMessage.fromJson(json));
    });
    connection.on(HubEvents.unreadChanged, (args) {
      final json = _payload(args);
      if (json != null) _unread.add(ChatUnread.fromJson(json));
    });
    connection.on(HubEvents.unreadNotifications, (args) {
      final json = _payload(args);
      final unread = json?['unread'];
      if (unread is num) _notifications.add(unread.toInt());
    });
    connection.onreconnected(({connectionId}) async {
      for (final id in _joined.toList()) {
        await _invoke(connection, HubMethods.joinProject, id);
      }
      _reconnected.add(null);
    });
    return connection;
  }

  Future<bool> _invoke(HubConnection connection, String method, String projectId) async {
    try {
      await connection.invoke(method, args: [projectId]);
      return true;
    } catch (_) {
      // A refused join (`not_found`, `chat_read_only`) or a dropped connection: no live updates for that chat.
      return false;
    }
  }

  @override
  Future<void> start() {
    final connection = _connection ??= _build();
    if (connection.state == HubConnectionState.Connected) return Future<void>.value();
    return _starting ??= connection.start()!.whenComplete(() => _starting = null);
  }

  @override
  Future<void> stop() async {
    _joined.clear();
    final connection = _connection;
    _connection = null;
    _starting = null;
    if (connection != null) {
      try {
        await connection.stop();
      } catch (_) {
        // Already closed.
      }
    }
  }

  @override
  Future<bool> join(String projectId) async {
    _joined.add(projectId);
    // One retry: the first start can lose the race with a token refresh (web fix, p7 M4 t5).
    for (var attempt = 0; attempt < 2; attempt++) {
      try {
        await start();
        break;
      } catch (_) {
        if (attempt == 1) return false;
        _connection = null; // rebuild so the token factory runs again
      }
    }
    return _invoke(_connection!, HubMethods.joinProject, projectId);
  }

  @override
  Future<void> leave(String projectId) async {
    _joined.remove(projectId);
    final connection = _connection;
    if (connection != null && connection.state == HubConnectionState.Connected) {
      await _invoke(connection, HubMethods.leaveProject, projectId);
    }
  }
}

/// The app's single live connection. Replace in tests with a fake. Started by the shell once signed in
/// (`liveConnectionProvider`), stopped on sign-out.
final realtimeClientProvider = Provider<RealtimeClient>((ref) {
  final client = SignalRRealtimeClient(
    url: '${AppConfig.apiBaseUrl}/hubs/realtime',
    accessToken: () async {
      // The access token lives 15 minutes. One cheap authed call lets the interceptor refresh an expired token
      // before the hub reads it (the web 401 race, P7M4 t5).
      try {
        await ref.read(notificationsApiProvider).unreadCount();
      } on ApiException {
        // Offline or signed out: the token below decides.
      }
      return ref.read(tokenStorageProvider).readAccessToken();
    },
  );
  ref.onDispose(client.stop);
  return client;
});
