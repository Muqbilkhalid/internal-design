import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/format.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// The Messages tab lists the same projects as the Projects tab, but sorted by the last message
/// (`Sort=-lastMessageAt`, projects without messages last) with an unread-only filter. Its own instance of the list
/// controller, so the filters of the two tabs do not mix.
final messagesListProvider = NotifierProvider<MessagesListController, ProjectsListState>(
  MessagesListController.new,
);

class MessagesListController extends ProjectsListController {
  @override
  ProjectsListState build() {
    Future<void>.microtask(refresh);
    return const ProjectsListState(query: ProjectQuery(sort: ProjectQuery.sortLastMessage));
  }
}

class MessagesPage extends ConsumerWidget {
  const MessagesPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l10n = AppLocalizations.of(context);
    final state = ref.watch(messagesListProvider);
    final controller = ref.read(messagesListProvider.notifier);
    // A draft has no chat (only submitted projects do).
    final items = [for (final p in state.items) if (!p.isDraft) p];
    final unreadOnly = state.query.hasUnread == true;

    Widget body;
    if (state.loading && items.isEmpty) {
      body = const Center(child: CircularProgressIndicator(key: Key('messages-loading')));
    } else if (state.error != null && items.isEmpty) {
      body = ErrorRetryView(error: state.error!, onRetry: controller.refresh);
    } else if (items.isEmpty) {
      body = Center(
        child: Padding(
          padding: const EdgeInsets.all(AppTokens.space8),
          child: Text(unreadOnly ? l10n.msgEmptyUnread : l10n.msgEmpty,
              key: const Key('messages-empty'), textAlign: TextAlign.center),
        ),
      );
    } else {
      body = ListView.separated(
        key: const Key('messages-list'),
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppTokens.space4),
        itemCount: items.length + 1,
        separatorBuilder: (_, __) => const SizedBox(height: AppTokens.space2),
        itemBuilder: (context, i) {
          if (i == items.length) {
            return state.hasMore
                ? Center(child: TextButton(key: const Key('messages-more'), onPressed: controller.loadMore, child: Text(l10n.pjLoadMore)))
                : const SizedBox.shrink();
          }
          return _ChatRow(
            project: items[i],
            onTap: () async {
              await context.push(AppRoutes.projectChat(items[i].id));
              unawaited(controller.refresh());
            },
          );
        },
      );
    }

    return Scaffold(
      appBar: AppBar(title: Text(l10n.tabMessages)),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: AppTokens.space4, vertical: AppTokens.space2),
            child: Align(
              alignment: AlignmentDirectional.centerStart,
              child: FilterChip(
                key: const Key('messages-unread-only'),
                label: Text(l10n.msgUnreadOnly),
                selected: unreadOnly,
                onSelected: controller.setUnreadOnly,
              ),
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: controller.refresh,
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

class _ChatRow extends StatelessWidget {
  const _ChatRow({required this.project, required this.onTap});

  final ProjectSummary project;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final preview = project.lastMessagePreview;
    final last = project.lastMessageAt;
    return Card(
      margin: EdgeInsets.zero,
      child: ListTile(
        key: Key('chat-${project.id}'),
        onTap: onTap,
        title: Text(project.title, maxLines: 1, overflow: TextOverflow.ellipsis),
        subtitle: Text(
          (preview != null && preview.isNotEmpty) ? preview : l10n.msgNoMessagesYet,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: TextStyle(
            fontWeight: project.hasUnread ? FontWeight.w600 : FontWeight.w400,
            color: project.hasUnread ? AppTokens.textPrimary : AppTokens.textSecondary,
          ),
        ),
        trailing: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          crossAxisAlignment: CrossAxisAlignment.end,
          children: [
            if (last != null) Text(formatDateTimeShort(last), style: Theme.of(context).textTheme.labelSmall),
            if (project.hasUnread)
              Semantics(
                label: l10n.pjsUnreadLabel(project.unreadMessages),
                child: Badge(key: Key('chat-unread-${project.id}'), label: Text(l10n.formatNumber(project.unreadMessages))),
              ),
          ],
        ),
      ),
    );
  }
}
