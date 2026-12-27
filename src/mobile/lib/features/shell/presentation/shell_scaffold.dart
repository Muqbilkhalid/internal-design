import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/features/notifications/application/pending_link.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/router/deep_link.dart';
import 'package:masar_client/features/chat/application/chat_providers.dart';
import 'package:masar_client/features/notifications/application/notifications_providers.dart';
import 'package:masar_client/features/notifications/application/push_service.dart';

/// Bottom navigation with the 5 client tabs (wireframes CM-02): Home, Projects, Messages, Notifications, Account.
/// Branch order must match the order in app_router.dart.
///
/// p7 M5: the Messages and Notifications tabs show the unread numbers; the shell also keeps the live connection
/// (and the push registration, when push is on) open while signed in, and opens the screen of a tapped push.
class ShellScaffold extends ConsumerStatefulWidget {
  const ShellScaffold({required this.navigationShell, super.key});

  final StatefulNavigationShell navigationShell;

  @override
  ConsumerState<ShellScaffold> createState() => _ShellScaffoldState();
}

class _ShellScaffoldState extends ConsumerState<ShellScaffold> {
  StreamSubscription<Object?>? _taps;

  @override
  void initState() {
    super.initState();
    // Subscribe before `init` runs (liveConnectionProvider is read in build): a push that opened the closed app is
    // delivered during init.
    _taps = ref.read(pushServiceProvider).taps.listen((link) {
      if (mounted) context.push(routeForDeepLink(link));
    });
    unawaited(_openPending());
  }

  /// A push tapped while signed out (p7 M7): opened once, only for the same account and within 24 hours. The screen
  /// loads with this session, so the server decides whether the target is still allowed (an error page otherwise).
  Future<void> _openPending() async {
    final auth = ref.read(authControllerProvider);
    if (auth is! AuthSignedIn) return;
    final link = await ref.read(pendingLinkStoreProvider).take(auth.me.id, now: DateTime.now());
    if (link != null && mounted) unawaited(context.push(routeForDeepLink(link)));
  }

  @override
  void dispose() {
    _taps?.cancel();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    ref.watch(liveConnectionProvider);
    final l10n = AppLocalizations.of(context);
    final unreadNotifications = ref.watch(unreadNotificationsProvider);
    final unreadChats = ref.watch(chatsUnreadProvider).totalUnread;
    final shell = widget.navigationShell;

    Widget badged(Widget icon, int count, String label, Key key) => count <= 0
        ? icon
        : Semantics(
            label: label,
            child: Badge(key: key, label: Text(l10n.formatNumber(count)), child: icon),
          );

    return Scaffold(
      body: shell,
      bottomNavigationBar: NavigationBar(
        selectedIndex: shell.currentIndex,
        onDestinationSelected: (index) => shell.goBranch(
          index,
          initialLocation: index == shell.currentIndex,
        ),
        destinations: [
          NavigationDestination(
            icon: const Icon(Icons.home_outlined),
            selectedIcon: const Icon(Icons.home),
            label: l10n.tabHome,
          ),
          NavigationDestination(
            icon: const Icon(Icons.folder_outlined),
            selectedIcon: const Icon(Icons.folder),
            label: l10n.tabProjects,
          ),
          NavigationDestination(
            icon: badged(const Icon(Icons.chat_bubble_outline), unreadChats, l10n.pjsUnreadLabel(unreadChats), const Key('badge-messages')),
            selectedIcon: badged(const Icon(Icons.chat_bubble), unreadChats, l10n.pjsUnreadLabel(unreadChats), const Key('badge-messages')),
            label: l10n.tabMessages,
          ),
          NavigationDestination(
            icon: badged(const Icon(Icons.notifications_none), unreadNotifications, l10n.ntfUnreadLabel(unreadNotifications), const Key('badge-notifications')),
            selectedIcon: badged(const Icon(Icons.notifications), unreadNotifications, l10n.ntfUnreadLabel(unreadNotifications), const Key('badge-notifications')),
            label: l10n.tabNotifications,
          ),
          NavigationDestination(
            icon: const Icon(Icons.person_outline),
            selectedIcon: const Icon(Icons.person),
            label: l10n.tabAccount,
          ),
        ],
      ),
    );
  }
}
