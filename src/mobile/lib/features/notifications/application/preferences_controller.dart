import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';

class PreferencesState {
  const PreferencesState({this.items = const [], this.loading = true, this.saving = false, this.error, this.saveError});

  final List<NotificationPreference> items;
  final bool loading;
  final bool saving;

  /// Load failure (retry button).
  final ApiException? error;

  /// Last save failure (the switch was put back).
  final ApiException? saveError;

  /// The switch of one editable category (email channel); true when the server has no row (default on).
  bool enabled(String category) {
    for (final p in items) {
      if (p.category == category && p.channel == PreferenceChannels.email) return p.enabled;
    }
    return true;
  }

  PreferencesState copyWith({
    List<NotificationPreference>? items,
    bool? loading,
    bool? saving,
    ApiException? error,
    bool clearError = false,
    ApiException? saveError,
    bool clearSaveError = false,
  }) =>
      PreferencesState(
        items: items ?? this.items,
        loading: loading ?? this.loading,
        saving: saving ?? this.saving,
        error: clearError ? null : (error ?? this.error),
        saveError: clearSaveError ? null : (saveError ?? this.saveError),
      );
}

final notificationPreferencesProvider =
    NotifierProvider.autoDispose<PreferencesController, PreferencesState>(PreferencesController.new);

/// Email preferences (`GET` / `PUT /me/notification-preferences`). Only chat and reminders can be switched; the
/// workflow notifications are always on and shown locked by the screen.
class PreferencesController extends AutoDisposeNotifier<PreferencesState> {
  @override
  PreferencesState build() {
    Future<void>.microtask(load);
    return const PreferencesState();
  }

  Future<void> load() async {
    state = state.copyWith(loading: true, clearError: true);
    try {
      final items = await ref.read(notificationsApiProvider).preferences();
      state = state.copyWith(items: items, loading: false);
    } on ApiException catch (e) {
      state = state.copyWith(loading: false, error: e);
    }
  }

  /// Switches one email category. Sends only the changed category; on failure the old value is shown again.
  Future<void> setEnabled(String category, bool enabled) async {
    if (!PreferenceCategories.editable.contains(category) || state.saving) return;
    final before = state.items;
    final changed = NotificationPreference(category: category, channel: PreferenceChannels.email, enabled: enabled);
    final optimistic = [
      for (final p in before)
        if (!(p.category == category && p.channel == PreferenceChannels.email)) p,
      changed,
    ];
    state = state.copyWith(items: optimistic, saving: true, clearSaveError: true);
    try {
      final saved = await ref.read(notificationsApiProvider).updatePreferences([changed]);
      state = state.copyWith(items: saved.isEmpty ? optimistic : saved, saving: false);
    } on ApiException catch (e) {
      state = state.copyWith(items: before, saving: false, saveError: e);
    }
  }
}
