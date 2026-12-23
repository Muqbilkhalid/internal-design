import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/notifications/application/preferences_controller.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// Notification preferences (p7 M5, FR-60): email for chat messages and reminders can be turned off; the workflow
/// notifications are shown locked (the server rejects any other category with 400).
class NotificationPreferencesPage extends ConsumerWidget {
  const NotificationPreferencesPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final state = ref.watch(notificationPreferencesProvider);
    final controller = ref.read(notificationPreferencesProvider.notifier);

    Widget body;
    if (state.loading && state.items.isEmpty) {
      body = const Center(child: CircularProgressIndicator(key: Key('prefs-loading')));
    } else if (state.error != null && state.items.isEmpty) {
      body = ErrorRetryView(error: state.error!, onRetry: controller.load);
    } else {
      body = ListView(
        key: const Key('prefs-list'),
        padding: const EdgeInsets.all(AppTokens.space4),
        children: [
          Text(l10n.prefIntro),
          if (state.saveError != null)
            Padding(
              padding: const EdgeInsets.only(top: AppTokens.space3),
              child: Text(l10n.prefSaveFailed, key: const Key('prefs-save-error'), style: const TextStyle(color: AppTokens.error)),
            ),
          const SizedBox(height: AppTokens.space2),
          SwitchListTile(
            key: const Key('pref-chat'),
            title: Text(l10n.prefChat),
            subtitle: Text(l10n.prefChatHint),
            value: state.enabled(PreferenceCategories.chatMessages),
            onChanged: state.saving ? null : (v) => controller.setEnabled(PreferenceCategories.chatMessages, v),
          ),
          SwitchListTile(
            key: const Key('pref-reminders'),
            title: Text(l10n.prefReminders),
            subtitle: Text(l10n.prefRemindersHint),
            value: state.enabled(PreferenceCategories.reminders),
            onChanged: state.saving ? null : (v) => controller.setEnabled(PreferenceCategories.reminders, v),
          ),
          // Workflow notifications cannot be switched off: shown on and disabled.
          SwitchListTile(
            key: const Key('pref-workflow'),
            title: Text(l10n.prefWorkflow),
            subtitle: Text('${l10n.prefWorkflowHint} (${l10n.prefLocked})'),
            value: true,
            onChanged: null,
          ),
          const SizedBox(height: AppTokens.space4),
          Text(l10n.prefPushNote, style: const TextStyle(color: AppTokens.textSecondary)),
        ],
      );
    }
    return Scaffold(appBar: AppBar(title: Text(l10n.prefTitle)), body: body);
  }
}
