import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/realtime/realtime_client.dart';

/// UAT-12: stopping the live connection while it is still starting must not leave an unhandled async error.
void main() {
  test('start with no token: fails cleanly, no uncaught error', () async {
    final uncaught = <Object>[];
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(url: 'http://127.0.0.1:1/hubs/realtime', accessToken: () async => null);
      unawaited(client.start().then<void>((_) {}, onError: (Object _) {})); // never completes without a token
      await client.stop();
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }, (e, s) => uncaught.add(e));
    expect(uncaught, isEmpty);
  });

  test('UAT-12: sign-out (provider dispose) during a pending start completes it without any error', () async {
    final uncaught = <Object>[];
    Object? startError;
    var startDone = false;
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(url: 'http://127.0.0.1:1/hubs/realtime', accessToken: () async => null);
      // Like liveConnectionProvider: start in the background, then stop on dispose.
      unawaited(client.start().then<void>((_) => startDone = true, onError: (Object e) => startError = e));
      await Future<void>.delayed(const Duration(milliseconds: 100));
      await client.stop();
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }, (e, s) => uncaught.add(e));
    expect(startError, isNull);
    expect(startDone, isTrue);
    expect(uncaught, isEmpty);
  });

  test('start failing with an auth error: no uncaught error and no retry after sign-out', () async {
    final uncaught = <Object>[];
    var asked = 0;
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(
        url: 'http://127.0.0.1:1/hubs/realtime',
        accessToken: () async {
          asked++;
          throw StateError('401');
        },
      );
      unawaited(client.start().then<void>((_) {}, onError: (Object _) {}));
      await client.stop();
      final after = asked;
      await Future<void>.delayed(const Duration(seconds: 1));
      expect(asked, after);
    }, (e, s) => uncaught.add(e));
    expect(uncaught, isEmpty);
  });

  test('stop() right after start() raises no uncaught error', () async {
    final uncaught = <Object>[];
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(
        url: 'http://127.0.0.1:1/hubs/realtime', // nothing listens here
        accessToken: () async => 'token',
      );
      final started = client.start().then<Object?>((_) => null, onError: (Object e) => e);
      final stopped = client.stop();
      await Future.wait<Object?>([started, stopped]);
      await Future<void>.delayed(const Duration(seconds: 1));
    }, (e, s) => uncaught.add(e));
    expect(uncaught, isEmpty);
  });

  test('UAT-12: without a valid session the hub is never contacted and start() returns quietly', () async {
    final uncaught = <Object>[];
    var tokenAsked = false;
    Object? failure;
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(
        url: 'http://127.0.0.1:1/hubs/realtime',
        accessToken: () async {
          tokenAsked = true;
          return 'stale';
        },
        ensureSession: () async => false,
      );
      try {
        await client.start();
      } catch (e) {
        failure = e;
      }
      await client.stop();
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }, (e, s) => uncaught.add(e));
    expect(failure, isNull);
    expect(tokenAsked, isFalse);
    expect(uncaught, isEmpty);
  });

  test('UAT-12: sign-out while the session check is still running leaves no error and no hub call', () async {
    final uncaught = <Object>[];
    var tokenAsked = false;
    final check = Completer<bool>();
    await runZonedGuarded(() async {
      final client = SignalRRealtimeClient(
        url: 'http://127.0.0.1:1/hubs/realtime',
        accessToken: () async {
          tokenAsked = true;
          return 'token';
        },
        ensureSession: () => check.future,
      );
      final started = client.start();
      final stopped = client.stop(); // sign-out before the check answers
      check.complete(false); // the late "401": the refresh is refused
      await Future.wait<void>([started, stopped]);
      await Future<void>.delayed(const Duration(milliseconds: 500));
    }, (e, s) => uncaught.add(e));
    expect(tokenAsked, isFalse);
    expect(uncaught, isEmpty);
  });
}
