import 'dart:async';
import 'dart:io' show Platform;

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/core/config/app_config.dart';
import 'package:masar_client/features/notifications/data/notifications_api.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';

/// Push notifications behind a Dart interface (p7 M5). The push message carries ids only (event code, projectId,
/// serviceId): the app opens the screen and loads the data with its own session.
///
/// **Off by default** (`AppConfig.pushEnabled`, `--dart-define=PUSH_ENABLED=true`): without the client's Firebase
/// project there is no `google-services.json` / `GoogleService-Info.plist`, so nothing here runs.
abstract class PushService {
  /// False when push is not configured (flag off): every other method does nothing.
  bool get isEnabled;

  /// After sign-in: asks for permission, gets the device token, registers it with the API and keeps it registered
  /// when it changes. Never throws (push must not block the app).
  Future<void> init();

  /// BEFORE the session is cleared at sign-out: `DELETE /me/devices/{token}` and forget the token (decision
  /// 2026-12-22). Best effort: offline sign-out still signs out.
  Future<void> unregister();

  /// A tap on a push (app in background or closed), already mapped to a screen. The foreground case is not a tap.
  Stream<DeepLink> get taps;

  /// Starts listening for taps (also while signed out; no permission prompt, no token). Idempotent, never throws.
  /// Includes the push that opened the closed app. Unlike [init], it is not stopped by [unregister] (p7 M7).
  Future<void> listenForTaps();

  /// A push arrived while the app is open: refresh the counters (the system shows no banner on Android).
  Stream<void> get received;
}

class NoopPushService implements PushService {
  const NoopPushService();

  @override
  bool get isEnabled => false;
  @override
  Future<void> init() async {}
  @override
  Future<void> unregister() async {}
  @override
  Future<void> listenForTaps() async {}
  @override
  Stream<DeepLink> get taps => const Stream.empty();
  @override
  Stream<void> get received => const Stream.empty();
}

/// FCM implementation (APNs on iOS goes through FCM). Needs the platform setup in the README ("Push notifications").
class FirebasePushService implements PushService {
  FirebasePushService(this._api);

  final NotificationsApi _api;

  final _taps = StreamController<DeepLink>.broadcast();
  final _received = StreamController<void>.broadcast();
  final List<StreamSubscription<Object?>> _subscriptions = [];
  String? _token;
  bool _started = false;

  @override
  bool get isEnabled => true;
  @override
  Stream<DeepLink> get taps => _taps.stream;
  @override
  Stream<void> get received => _received.stream;

  @override
  Future<void> init() async {
    if (_started) return;
    _started = true;
    try {
      if (Firebase.apps.isEmpty) await Firebase.initializeApp(); // reads the native config files (not in the repo)
      final messaging = FirebaseMessaging.instance;
      final settings = await messaging.requestPermission();
      if (settings.authorizationStatus == AuthorizationStatus.denied) {
        _started = false;
        return;
      }
      _subscriptions
        ..add(messaging.onTokenRefresh.listen(_register))
        ..add(FirebaseMessaging.onMessage.listen((_) => _received.add(null)));
      final token = await messaging.getToken();
      if (token != null) await _register(token);
      await listenForTaps();
    } catch (_) {
      _started = false; // misconfigured Firebase or no network: retried at the next sign-in
    }
  }

  bool _listeningForTaps = false;

  @override
  Future<void> listenForTaps() async {
    if (_listeningForTaps) return;
    _listeningForTaps = true;
    try {
      if (Firebase.apps.isEmpty) await Firebase.initializeApp();
      final messaging = FirebaseMessaging.instance;
      _tapSubscription = FirebaseMessaging.onMessageOpenedApp.listen(_open);
      final initial = await messaging.getInitialMessage(); // the app was closed and a push opened it
      if (initial != null) _open(initial);
    } catch (_) {
      _listeningForTaps = false; // retried at the next sign-in (init calls this again)
    }
  }

  StreamSubscription<Object?>? _tapSubscription;

  Future<void> _register(String token) async {
    _token = token;
    try {
      await _api.registerDevice(
        token: token,
        platform: Platform.isIOS ? 'ios' : 'android',
        appVersion: AppConfig.appVersion,
      );
    } on ApiException {
      // Retried at the next start or token refresh.
    }
  }

  void _open(RemoteMessage message) {
    final data = message.data;
    final target = notificationTarget(
      eventCode: (data['eventCode'] ?? data['event']) as String?,
      projectId: data['projectId'] as String?,
      serviceId: data['serviceId'] as String?,
    );
    if (target != null) _taps.add(target);
  }

  @override
  Future<void> unregister() async {
    if (!_started && _token == null) return;
    for (final s in _subscriptions) {
      await s.cancel();
    }
    _subscriptions.clear();
    _started = false;
    try {
      final token = _token ?? await FirebaseMessaging.instance.getToken();
      if (token != null) await _api.deleteDevice(token);
      await FirebaseMessaging.instance.deleteToken(); // the next account gets a fresh token
    } catch (_) {
      // Offline: the server also drops a token that moves to another account or bounces.
    }
    _token = null;
  }
}

final pushServiceProvider = Provider<PushService>((ref) {
  if (!AppConfig.pushEnabled) return const NoopPushService();
  return FirebasePushService(ref.read(notificationsApiProvider));
});
