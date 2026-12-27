import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/locale_controller.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/core/theme/app_tokens.dart';
import 'package:masar_client/features/projects/application/projects_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_widgets.dart';

/// CM-03 Projects list (tab 2): search, status chips, Past and Unread filters (p7 M5), pull to refresh, drafts and
/// unread chats marked, empty / error / loading states. A draft opens the wizard; any other project opens its page.
class ProjectsListPage extends ConsumerStatefulWidget {
  const ProjectsListPage({super.key});

  @override
  ConsumerState<ProjectsListPage> createState() => _ProjectsListPageState();
}

class _ProjectsListPageState extends ConsumerState<ProjectsListPage> {
  static const _statusFilters = <String?>[
    null,
    ProjectStatuses.draft,
    ProjectStatuses.active,
    ProjectStatuses.completed,
    ProjectStatuses.cancelled,
  ];

  final _search = TextEditingController();

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final state = ref.watch(projectsListProvider);
    final controller = ref.read(projectsListProvider.notifier);
    final language = ref.watch(localeControllerProvider).languageCode;
    final query = state.query;

    Widget body;
    if (state.loading && state.items.isEmpty) {
      body = const Center(child: CircularProgressIndicator(key: Key('projects-loading')));
    } else if (state.error != null && state.items.isEmpty) {
      body = ErrorRetryView(error: state.error!, onRetry: controller.refresh);
    } else if (state.items.isEmpty) {
      body = _Empty(filtered: query.isFiltered);
    } else {
      body = ListView.separated(
        key: const Key('projects-list'),
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppTokens.space4),
        itemCount: state.items.length + 1,
        separatorBuilder: (_, __) => const SizedBox(height: AppTokens.space3),
        itemBuilder: (context, i) {
          if (i == state.items.length) return _Footer(state: state, onMore: controller.loadMore);
          final project = state.items[i];
          return _ProjectCard(
            project: project,
            language: language,
            onTap: () async {
              await context.push(project.isDraft
                  ? AppRoutes.projectEdit(project.id)
                  : AppRoutes.projectDetail(project.id));
              unawaited(controller.refresh());
            },
          );
        },
      );
    }

    final allSelected = query.status == null && query.past == null;
    return Scaffold(
      appBar: AppBar(title: Text(l10n.tabProjects)),
      floatingActionButton: FloatingActionButton.extended(
        key: const Key('projects-new'),
        onPressed: () async {
          await context.push(AppRoutes.projectNew);
          unawaited(controller.refresh());
        },
        icon: const Icon(Icons.add),
        label: Text(l10n.pjNewProject),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(AppTokens.space4, AppTokens.space2, AppTokens.space4, 0),
            child: TextField(
              key: const Key('projects-search'),
              controller: _search,
              textInputAction: TextInputAction.search,
              onSubmitted: controller.setSearch,
              decoration: InputDecoration(
                hintText: l10n.pjsSearchHint,
                prefixIcon: const Icon(Icons.search),
                suffixIcon: (query.text ?? '').isEmpty
                    ? null
                    : IconButton(
                        key: const Key('projects-search-clear'),
                        tooltip: l10n.pjsSearchClear,
                        icon: const Icon(Icons.close),
                        onPressed: () {
                          _search.clear();
                          controller.setSearch('');
                        },
                      ),
              ),
            ),
          ),
          SizedBox(
            height: MediaQuery.textScalerOf(context).scale(40) + 16, // 56 at normal text; grows with it
            child: ListView(
              key: const Key('projects-filters'),
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: AppTokens.space4, vertical: AppTokens.space2),
              children: [
                for (final status in _statusFilters)
                  Padding(
                    padding: const EdgeInsetsDirectional.only(end: AppTokens.space2),
                    child: ChoiceChip(
                      key: Key('filter-${status ?? 'all'}'),
                      label: Text(status == null ? l10n.pjFilterAll : l10n.projectStatusText(status)),
                      selected: status == null ? allSelected : query.status == status,
                      onSelected: (_) => controller.setStatus(status),
                    ),
                  ),
                Padding(
                  padding: const EdgeInsetsDirectional.only(end: AppTokens.space2),
                  child: ChoiceChip(
                    key: const Key('filter-past'),
                    label: Text(l10n.pjsFilterPast),
                    selected: query.past == true,
                    onSelected: (on) => controller.setPast(on ? true : null),
                  ),
                ),
                FilterChip(
                  key: const Key('filter-unread'),
                  label: Text(l10n.pjsFilterUnread),
                  selected: query.hasUnread == true,
                  onSelected: controller.setUnreadOnly,
                ),
              ],
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: controller.refresh,
              // An empty or error body still scrolls, so pull to refresh works there too.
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

class _ProjectCard extends StatelessWidget {
  const _ProjectCard({required this.project, required this.language, required this.onTap});

  final ProjectSummary project;
  final String language;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final city = project.cityName(language);
    final preview = project.lastMessagePreview;
    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('project-${project.id}'),
        borderRadius: BorderRadius.circular(AppTokens.radiusMd),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(AppTokens.space4),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(project.title, style: Theme.of(context).textTheme.titleMedium, maxLines: 2, overflow: TextOverflow.ellipsis),
                  ),
                  const SizedBox(width: AppTokens.space2),
                  if (project.hasUnread) ...[
                    Semantics(
                      label: l10n.pjsUnreadLabel(project.unreadMessages),
                      child: Badge(
                        key: Key('unread-${project.id}'),
                        label: Text(l10n.formatNumber(project.unreadMessages)),
                        child: const Icon(Icons.chat_bubble_outline, size: 20),
                      ),
                    ),
                    const SizedBox(width: AppTokens.space3),
                  ],
                  StatusChip(status: project.status, project: true),
                ],
              ),
              const SizedBox(height: AppTokens.space2),
              Text(
                [project.reference, if (city != null) city, l10n.pjServicesCount(project.serviceCount)].join(' · '),
                style: const TextStyle(color: AppTokens.textSecondary),
              ),
              if (preview != null && preview.isNotEmpty) ...[
                const SizedBox(height: AppTokens.space1),
                Text(
                  preview,
                  key: Key('preview-${project.id}'),
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    color: project.hasUnread ? AppTokens.textPrimary : AppTokens.textSecondary,
                    fontWeight: project.hasUnread ? FontWeight.w600 : FontWeight.w400,
                  ),
                ),
              ],
              if (project.isDraft) ...[
                const SizedBox(height: AppTokens.space2),
                Row(
                  children: [
                    const Icon(Icons.edit_outlined, size: 16, color: AppTokens.actionAccent),
                    const SizedBox(width: AppTokens.space1),
                    Text(l10n.pjDraftHint, key: Key('draft-hint-${project.id}'), style: const TextStyle(color: AppTokens.actionAccent)),
                  ],
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _Footer extends StatelessWidget {
  const _Footer({required this.state, required this.onMore});

  final ProjectsListState state;
  final VoidCallback onMore;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    if (state.loadingMore) return const Center(child: Padding(padding: EdgeInsets.all(AppTokens.space3), child: CircularProgressIndicator()));
    if (state.hasMore) {
      return Center(child: TextButton(key: const Key('projects-more'), onPressed: onMore, child: Text(l10n.pjLoadMore)));
    }
    return const SizedBox(height: 72); // room for the floating button
  }
}

class _Empty extends StatelessWidget {
  const _Empty({required this.filtered});

  final bool filtered;

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(AppTokens.space8),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const Icon(Icons.folder_open_outlined, size: 56, color: AppTokens.textTertiary),
            const SizedBox(height: AppTokens.space4),
            Text(filtered ? l10n.pjEmptyFilter : l10n.pjEmptyTitle,
                key: const Key('projects-empty'), style: Theme.of(context).textTheme.titleMedium, textAlign: TextAlign.center),
            if (!filtered) ...[
              const SizedBox(height: AppTokens.space2),
              Text(l10n.pjEmptyBody, textAlign: TextAlign.center, style: const TextStyle(color: AppTokens.textSecondary)),
            ],
          ],
        ),
      ),
    );
  }
}
