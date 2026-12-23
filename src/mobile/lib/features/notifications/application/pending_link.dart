import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// How long a push tap made while signed out waits for a sign-in (p7 M7).
const Duration pendingLinkMaxAge = Duration(hours: 24);

const _kKind = 'pending_link_kind';
const _kProject = 'pending_link_project';
const _kService = 'pending_link_service';
const _kUser = 'pending_link_user';
const _kAt = 'pending_link_at';

/// Last account that was signed in on this device (id only). A push carries no user, so the tap is tied to this one.
const lastUserIdKey = 'last_signed_in_user_id';

/// A push tap received while signed out: kept as ids only (no titles, no text) in the local preferences.
/// [take] returns it only for the same account that was signed in when the tap happened, and within 24 hours;
/// otherwise it is dropped. It is read once.
class PendingLinkStore {
  PendingLinkStore(this._prefs);

  final SharedPreferences _prefs;

  String? get lastUserId => _prefs.getString(lastUserIdKey);

  Future<void> rememberUser(String userId) => _prefs.setString(lastUserIdKey, userId);

  Future<void> forgetUser() async {
    await _prefs.remove(lastUserIdKey);
    await clear();
  }

  Future<void> save(DeepLink link, {required DateTime now}) async {
    final user = lastUserId;
    if (user == null) return; // never signed in here: nobody to open it for
    await _prefs.setString(_kKind, link.kind.name);
    await _prefs.setString(_kProject, link.projectId);
    if (link.serviceId == null) {
      await _prefs.remove(_kService);
    } else {
      await _prefs.setString(_kService, link.serviceId!);
    }
    await _prefs.setString(_kUser, user);
    await _prefs.setInt(_kAt, now.millisecondsSinceEpoch);
  }

  /// The pending link for [userId], or null. Always clears the stored value.
  Future<DeepLink?> take(String userId, {required DateTime now}) async {
    final kind = _prefs.getString(_kKind);
    final project = _prefs.getString(_kProject);
    final owner = _prefs.getString(_kUser);
    final at = _prefs.getInt(_kAt);
    final service = _prefs.getString(_kService);
    await clear();
    if (kind == null || project == null || owner == null || at == null) return null;
    if (owner != userId) return null;
    final age = now.difference(DateTime.fromMillisecondsSinceEpoch(at));
    if (age.isNegative || age > pendingLinkMaxAge) return null;
    final k = DeepLinkKind.values.where((e) => e.name == kind).firstOrNull;
    if (k == null) return null;
    if (k == DeepLinkKind.service && service == null) return null;
    return DeepLink(k, projectId: project, serviceId: service);
  }

  Future<void> clear() async {
    for (final key in const [_kKind, _kProject, _kService, _kUser, _kAt]) {
      await _prefs.remove(key);
    }
  }
}

final pendingLinkStoreProvider = Provider<PendingLinkStore>(
  (ref) => PendingLinkStore(ref.read(sharedPreferencesProvider)),
);

/// App-level listener (read once in `MasarApp`): starts the tap capture of the push service and stores every tap that
/// arrives while the client is not signed in (also while the session is still being restored at a cold start).
/// A signed-in tap is handled by the shell.
final pendingLinkCaptureProvider = Provider<void>((ref) {
  final push = ref.read(pushServiceProvider);
  final sub = push.taps.listen((link) {
    if (ref.read(authControllerProvider) is AuthSignedIn) return;
    unawaited(ref.read(pendingLinkStoreProvider).save(link, now: DateTime.now()));
  });
  ref.onDispose(sub.cancel);
  unawaited(push.listenForTaps());
});
