import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/layout/app_frame.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/dashboard/application/dashboard_providers.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';
import 'package:masar_client/features/shell/presentation/language_switch_button.dart';

/// Home tab (CM-02): greeting, the client dashboard (p7 M5: counts, waiting for you, drafts, to rate, unread
/// messages) and, for a client with nothing yet, the first-project empty state.
class HomePage extends ConsumerWidget {
  const HomePage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final auth = ref.watch(authControllerProvider);
    final name = auth is AuthSignedIn ? auth.me.fullName : '';
    final dashboard = ref.watch(clientDashboardProvider);
    final language = ref.watch(localeControllerProvider).languageCode;

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.tabHome),
        actions: [
          const LanguageSwitchButton(),
          IconButton(
            tooltip: l10n.signOut,
            icon: const Icon(Icons.logout),
            onPressed: () => ref.read(authControllerProvider.notifier).signOut(),
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () async {
          ref.invalidate(clientDashboardProvider);
          try {
            await ref.read(clientDashboardProvider.future);
          } on Object {
            // The error card shows the failure.
          }
        },
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsetsDirectional.all(AppTokens.space4),
          children: [
            Text(l10n.greeting(name), style: theme.textTheme.headlineSmall),
            if (auth is AuthSignedIn && auth.me.needsEmailVerification) ...[
              const SizedBox(height: AppTokens.space4),
              Card(
                child: ListTile(
                  key: const Key('home-verify-email'),
                  leading: const Icon(Icons.mark_email_unread_outlined),
                  title: Text(l10n.verifyEmailTitle),
                  trailing: const Icon(Icons.chevron_right),
                  onTap: () => context.push(AppRoutes.verifyEmail),
                ),
              ),
            ],
            const SizedBox(height: AppTokens.space4),
            ...dashboard.when(
              loading: () => const [
                Center(child: Padding(padding: EdgeInsets.all(AppTokens.space6), child: CircularProgressIndicator(key: Key('dashboard-loading')))),
              ],
              error: (e, _) => [
                Card(
                  child: ListTile(
                    key: const Key('dashboard-error'),
                    leading: const Icon(Icons.error_outline, color: AppTokens.error),
                    title: Text(l10n.dashLoadFailed),
                    subtitle: e is ApiException && e.isConnectivity ? Text(l10n.errorNetwork) : null,
                    trailing: TextButton(
                      key: const Key('dashboard-retry'),
                      onPressed: () => ref.invalidate(clientDashboardProvider),
                      child: Text(l10n.pjRetry),
                    ),
                  ),
                ),
                ..._emptyState(context),
              ],
              data: (d) => d.isEmpty ? _emptyState(context) : _content(context, d, language),
            ),
          ],
        ),
      ),
    );
  }

  List<Widget> _emptyState(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    return [
      const SizedBox(height: AppTokens.space10),
      const Icon(Icons.folder_open_outlined, size: 48, color: AppTokens.textTertiary),
      const SizedBox(height: AppTokens.space4),
      Text(l10n.homeEmptyTitle, textAlign: TextAlign.center, style: theme.textTheme.titleLarge),
      const SizedBox(height: AppTokens.space2),
      Text(
        l10n.homeEmptyBody,
        textAlign: TextAlign.center,
        style: theme.textTheme.bodyMedium?.copyWith(color: AppTokens.textSecondary),
      ),
    ];
  }

  List<Widget> _content(BuildContext context, ClientDashboard d, String language) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    Widget section(String title, Key key, List<Widget> rows) => Column(
          key: key,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const SizedBox(height: AppTokens.space5),
            Text(title, style: theme.textTheme.titleMedium),
            const SizedBox(height: AppTokens.space2),
            ...rows,
          ],
        );
    Widget serviceRow(ServiceSummary s) => Card(
          margin: const EdgeInsets.only(bottom: AppTokens.space2),
          child: ListTile(
            key: Key('dash-service-${s.id}'),
            title: Text(s.catalogService.name(language)),
            subtitle: Text(s.projectTitle),
            trailing: StatusChip(status: s.status),
            onTap: () => context.push(AppRoutes.serviceDetail(s.projectId, s.id)),
          ),
        );
    return [
      Wrap(
        spacing: AppTokens.space3,
        runSpacing: AppTokens.space3,
        children: [
          _Tile(key: const Key('tile-active'), label: l10n.dashActiveProjects, value: d.counts.activeProjects, onTap: () => context.go(AppRoutes.projects)),
          _Tile(key: const Key('tile-progress'), label: l10n.dashInProgress, value: d.counts.servicesInProgress),
          _Tile(key: const Key('tile-completed'), label: l10n.dashCompleted, value: d.counts.completedServices),
          _Tile(key: const Key('tile-unread'), label: l10n.dashUnreadMessages, value: d.unreadMessages, highlight: d.unreadMessages > 0, onTap: () => context.go(AppRoutes.messages)),
        ],
      ),
      if (d.needsMyAction.isNotEmpty) section(l10n.dashNeedsAction, const Key('dash-needs-action'), [for (final s in d.needsMyAction) serviceRow(s)]),
      if (d.drafts.isNotEmpty)
        section(l10n.dashDrafts, const Key('dash-drafts'), [
          for (final p in d.drafts)
            Card(
              margin: const EdgeInsets.only(bottom: AppTokens.space2),
              child: ListTile(
                key: Key('dash-draft-${p.projectId}'),
                leading: const Icon(Icons.edit_outlined, color: AppTokens.actionAccent),
                title: Text(p.title),
                subtitle: Text(l10n.dashDraftSteps(p.completedSteps)),
                onTap: () => context.push(AppRoutes.projectEdit(p.projectId)),
              ),
            ),
        ]),
      if (d.toRate.isNotEmpty) section(l10n.dashToRate, const Key('dash-to-rate'), [for (final s in d.toRate) serviceRow(s)]),
    ];
  }
}

class _Tile extends StatelessWidget {
  const _Tile({required this.label, required this.value, this.onTap, this.highlight = false, super.key});

  final String label;
  final int value;
  final VoidCallback? onTap;
  final bool highlight;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final theme = Theme.of(context);
    // Two tiles per row inside the content column (the app is at most appMaxContentWidth wide, see AppFrame).
    final contentWidth = math.min(MediaQuery.sizeOf(context).width, appMaxContentWidth);
    final width = (contentWidth - AppTokens.space4 * 2 - AppTokens.space3) / 2;
    return SizedBox(
      width: width,
      child: Card(
        margin: EdgeInsets.zero,
        child: InkWell(
          borderRadius: BorderRadius.circular(AppTokens.radiusMd),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.all(AppTokens.space4),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  l10n.formatNumber(value),
                  style: theme.textTheme.headlineMedium?.copyWith(color: highlight ? AppTokens.actionAccent : null),
                ),
                const SizedBox(height: AppTokens.space1),
                Text(label, style: const TextStyle(color: AppTokens.textSecondary)),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
