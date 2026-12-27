import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/features/chat/data/chat_models.dart';
import 'package:signalr_netcore/iretry_policy.dart';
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

/// The live connection was not started because there is no valid session (or the check failed).
class RealtimeUnavailable implements Exception {
  const RealtimeUnavailable();
  @override
  String toString() => 'RealtimeUnavailable';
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
  SignalRRealtimeClient({required this.url, required this.accessToken, this.ensureSession});

  /// Returns true when the signed-in session is valid right now (e.g. an authed call worked, refreshing the token if
  /// needed). When it returns false or throws, [start] returns quietly without touching the hub (no error: UAT-12).
  final Future<bool> Function()? ensureSession;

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

  /// Set by [stop], cleared by [start]: no reconnect after sign-out (UAT-12).
  bool _stopped = false;
  final List<Completer<void>> _aborts = [];

  /// The last token request found no token: the session is gone, so no reconnect retry until the next [start].
  bool _noToken = false;

  /// Token for the library, for every (re)connect. No token: the attempt is aborted quietly (an exception that
  /// reaches only the start/reconnect future) instead of contacting the hub with an empty token (a late 401).
  Future<String> _token() async {
    final String? token;
    try {
      token = _stopped ? null : await accessToken();
    } catch (_) {
      _noToken = true;
      return Completer<String>().future; // never answers: the start is abandoned by stop(), nothing is thrown
    }
    if (token == null || token.isEmpty || _stopped) {
      _noToken = true;
      // Neither an empty token (late 401) nor an exception (the library leaks it as an uncaught async error after the
      // test/app is gone, UAT-12): the attempt just never completes and [stop] gives up on it.
      return Completer<String>().future;
    }
    _noToken = false;
    return token;
  }

  HubConnection _build() {
    final connection = HubConnectionBuilder()
        .withUrl(url, options: HttpConnectionOptions(accessTokenFactory: _token))
        .withAutomaticReconnect(reconnectPolicy: _QuietRetryPolicy(() => _stopped || _noToken))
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
    _stopped = false;
    _noToken = false;
    if (_connection?.state == HubConnectionState.Connected) return Future<void>.value();
    if (_starting != null) return _starting!;
    // `ignore()` marks the futures as handled so a failed start (no session, 401) can never surface as an uncaught
    // error; every caller still gets the failure through the future it receives.
    final gated = _startGated()..ignore();
    final started = gated.whenComplete(() => _starting = null)..ignore();
    return _starting = started;
  }

  /// UAT-12: the hub is only contacted once the session is confirmed (a token refresh worked); otherwise the
  /// negotiate answered 401 late, after the screen or test was gone. Every failure ends in the returned future.
  Future<void> _startGated() async {
    final check = ensureSession;
    if (check != null) {
      bool ok;
      try {
        ok = await check();
      } catch (_) {
        ok = false;
      }
      // No valid session (signed out, refresh refused): not an error, just nothing to connect. Returning quietly
      // instead of throwing is what removes the late UAT-12 report (the throw surfaced through stop()'s wait).
      if (!ok || _stopped) {
        _noToken = true;
        return;
      }
    }
    if (_stopped) return; // signed out while the session check ran
    final HubConnection connection = _connection ??= _zone.run<HubConnection>(() => _build());
    await _guardedStart(connection);
  }

  /// UAT-12: `signalr_netcore` leaves late errors ("Failed to select transport before stop() was called", a 401 after
  /// sign-out) as unhandled async errors outside the futures we await. The connection is built and driven inside
  /// this zone, which swallows them: the real outcome reaches callers through the start/invoke futures.
  late final Zone _zone = Zone.current.fork(
    specification: ZoneSpecification(
      handleUncaughtError: (self, parent, zone, Object error, StackTrace stack) {},
    ),
  );

  Future<void> _guardedStart(HubConnection connection) {
    final done = Completer<void>();
    // stop() (sign-out) ends a start that waits for a token that will never come.
    _aborts.add(done);
    _zone.run(() {
      connection.start()!.then((_) {
        if (!done.isCompleted) done.complete();
      }, onError: (Object e, StackTrace s) {
        if (!done.isCompleted) done.completeError(e, s);
      });
    });
    done.future.ignore();
    return done.future;
  }

  @override
  Future<void> stop() async {
    _stopped = true;
    for (final pending in _aborts) {
      // Sign-out ends a start that is still waiting: that is not an error (UAT-12), so it completes normally.
      if (!pending.isCompleted) pending.complete();
    }
    _aborts.clear();
    _joined.clear();
    final starting = _starting;
    if (starting != null) {
      // Let a start in flight finish (or fail) first: stopping in the middle of it is what raised UAT-12.
      // (Not `Future.timeout`: its result future reported the failure as uncaught in the UAT-12 runs.)
      await Future.any<void>([
        starting.then<void>((_) {}, onError: (Object _) {}),
        Future<void>.delayed(const Duration(seconds: 3)),
      ]);
    }
    final connection = _connection;
    _connection = null;
    _starting = null;
    // A connection that never came up (state Disconnected) has nothing to stop, and `signalr_netcore` never returns
    // from `stop()` on it: sign-out would wait forever. A live one gets a few seconds to close.
    if (connection != null && connection.state != HubConnectionState.Disconnected) {
      try {
        await _zone.run(() => connection.stop()).timeout(const Duration(seconds: 5));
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

/// Reconnect policy that gives up (null) once the connection is stopped or the session has no token, so a late
/// reconnect never reaches the hub with a stale or empty token (UAT-12).
class _QuietRetryPolicy implements IRetryPolicy {
  _QuietRetryPolicy(this._giveUp);
  final bool Function() _giveUp;
  static const _delays = [0, 2000, 10000, 30000];

  @override
  int? nextRetryDelayInMilliseconds(RetryContext retryContext) {
    if (_giveUp()) return null;
    final i = retryContext.previousRetryCount;
    return i < _delays.length ? _delays[i] : null;
  }
}

/// The app's single live connection. Replace in tests with a fake. Started by the shell once signed in
/// (`liveConnectionProvider`), stopped on sign-out.
final realtimeClientProvider = Provider<RealtimeClient>((ref) {
  var disposed = false;
  final client = SignalRRealtimeClient(
    url: '${AppConfig.apiBaseUrl}/hubs/realtime',
    ensureSession: () async {
      if (disposed) return false;
      try {
        await ref.read(notificationsApiProvider).unreadCount(); // refreshes an expired token through the interceptor
        if (disposed) return false;
        return await ref.read(tokenStorageProvider).readAccessToken() != null;
      } on ApiException {
        return false;
      } catch (_) {
        return false; // disposed while waiting (StateError) or any failure: no session, no hub (UAT-12)
      }
    },
    accessToken: () async {
      // The library can ask for a token after the app (or a test) is gone: reading a disposed container throws
      // from inside its start loop (UAT-12), so answer "no token" instead.
      if (disposed) return null;
      // The access token lives 15 minutes. One cheap authed call lets the interceptor refresh an expired token
      // before the hub reads it (the web 401 race, P7M4 t5).
      try {
        try {
          await ref.read(notificationsApiProvider).unreadCount();
        } on ApiException {
          // Offline or signed out: the token below decides.
        }
        if (disposed) return null;
        final token = await ref.read(tokenStorageProvider).readAccessToken();
        if (disposed || token == null || token.isEmpty) return null; // signed out: the client aborts quietly
        return token;
      } catch (_) {
        return null; // disposed while waiting (StateError): abort quietly
      }
    },
  );
  ref.onDispose(() {
    disposed = true;
    client.stop();
  });
  return client;
});
