import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/format.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/router/deep_link.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/notifications/application/notifications_providers.dart';
import 'package:masar_client/features/notifications/data/notifications_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// Notifications tab (p7 M5): newest first, All / Unread, mark one (by opening it) or all as read, a tap opens the
/// linked service, chat or project. The unread number on the tab comes from `unreadNotificationsProvider`.
class NotificationsPage extends ConsumerWidget {
  const NotificationsPage({super.key});

  Future<void> _open(BuildContext context, WidgetRef ref, AppNotification n) async {
    final controller = ref.read(notificationsListProvider.notifier);
    await controller.markRead(n);
    final target = notificationTarget(
      eventCode: n.eventCode,
      projectId: n.link.projectId,
      serviceId: n.link.serviceId,
    );
    if (target != null && context.mounted) await context.push(routeForDeepLink(target));
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final state = ref.watch(notificationsListProvider);
    final controller = ref.read(notificationsListProvider.notifier);
    final unread = ref.watch(unreadNotificationsProvider);

    Widget body;
    if (state.loading && state.items.isEmpty) {
      body = const Center(child: CircularProgressIndicator(key: Key('notifications-loading')));
    } else if (state.error != null && state.items.isEmpty) {
      body = ErrorRetryView(error: state.error!, onRetry: controller.refresh);
    } else if (state.items.isEmpty) {
      body = Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTokens.space8),
          child: Text(state.unreadOnly ? l10n.ntfEmptyUnread : l10n.ntfEmpty,
              key: const Key('notifications-empty'), textAlign: TextAlign.center),
        ),
      );
    } else {
      body = ListView.separated(
        key: const Key('notifications-list'),
        physics: const AlwaysScrollableScrollPhysics(),
        itemCount: state.items.length + 1,
        separatorBuilder: (_, __) => const Divider(height: 1),
        itemBuilder: (context, i) {
          if (i == state.items.length) {
            if (state.loadingMore) {
              return const Center(child: Padding(padding: EdgeInsets.all(AppTokens.space3), child: CircularProgressIndicator()));
            }
            return state.hasMore
                ? Center(child: TextButton(key: const Key('notifications-more'), onPressed: controller.loadMore, child: Text(l10n.pjLoadMore)))
                : const SizedBox.shrink();
          }
          final n = state.items[i];
          return ListTile(
            key: Key('notification-${n.id}'),
            leading: n.isRead
                ? const Icon(Icons.notifications_none, color: AppTokens.textTertiary)
                : const Icon(Icons.notifications_active, color: AppTokens.actionAccent, key: Key('unread-dot')),
            title: Text(n.title, style: TextStyle(fontWeight: n.isRead ? FontWeight.w400 : FontWeight.w700)),
            subtitle: Text(n.body, maxLines: 2, overflow: TextOverflow.ellipsis),
            trailing: Text(formatDateTimeShort(n.createdAt), style: Theme.of(context).textTheme.labelSmall),
            onTap: () => _open(context, ref, n),
          );
        },
      );
    }

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.tabNotifications),
        actions: [
          TextButton(
            key: const Key('ntf-mark-all'),
            onPressed: unread == 0
                ? null
                : () async {
                    final messenger = ScaffoldMessenger.of(context);
                    final ok = await controller.markAllRead();
                    if (!ok) messenger.showSnackBar(SnackBar(content: Text(l10n.ntfMarkAllFailed)));
                  },
            child: Text(l10n.ntfMarkAll),
          ),
          IconButton(
            key: const Key('ntf-prefs'),
            tooltip: l10n.ntfPreferences,
            icon: const Icon(Icons.tune),
            onPressed: () => context.push(AppRoutes.notificationPreferences),
          ),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: AppTokens.space4, vertical: AppTokens.space2),
            child: Row(
              children: [
                ChoiceChip(
                  key: const Key('ntf-filter-all'),
                  label: Text(l10n.ntfAll),
                  selected: !state.unreadOnly,
                  onSelected: (_) => controller.setUnreadOnly(false),
                ),
                const SizedBox(width: AppTokens.space2),
                ChoiceChip(
                  key: const Key('ntf-filter-unread'),
                  label: Text(l10n.ntfUnread),
                  selected: state.unreadOnly,
                  onSelected: (_) => controller.setUnreadOnly(true),
                ),
              ],
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () async {
                await controller.refresh();
                await ref.read(unreadNotificationsProvider.notifier).refresh();
              },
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
        ],
      ),
    );
  }
}
