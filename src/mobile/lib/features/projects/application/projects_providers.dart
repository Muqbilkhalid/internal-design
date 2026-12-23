import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';

/// Lookup lists (property types, cities, space types, styles) by [LookupTypes] value.
final lookupProvider = FutureProvider.autoDispose.family<List<Lookup>, String>(
  (ref, type) => ref.read(projectsApiProvider).lookups(type),
);

/// The active catalog services a client can request.
final catalogProvider = FutureProvider.autoDispose<List<CatalogService>>(
  (ref) => ref.read(projectsApiProvider).catalogServices(),
);

final projectDetailProvider = FutureProvider.autoDispose.family<ProjectDetail, String>(
  (ref, id) => ref.read(projectsApiProvider).getProject(id),
);

final serviceDetailProvider = FutureProvider.autoDispose.family<ServiceSummary, String>(
  (ref, id) => ref.read(projectsApiProvider).getService(id),
);

final serviceHistoryProvider = FutureProvider.autoDispose.family<List<TimelineEvent>, String>(
  (ref, id) => ref.read(projectsApiProvider).serviceHistory(id),
);

final projectHistoryProvider = FutureProvider.autoDispose.family<List<TimelineEvent>, String>(
  (ref, id) => ref.read(projectsApiProvider).projectHistory(id),
);

/// Refreshes everything that shows [projectId] or [serviceId] after a change (cancel, add service, a 409).
void invalidateProjectData(WidgetRef ref, {String? projectId, String? serviceId}) {
  if (projectId != null) {
    ref.invalidate(projectDetailProvider(projectId));
    ref.invalidate(projectHistoryProvider(projectId));
  }
  if (serviceId != null) {
    ref.invalidate(serviceDetailProvider(serviceId));
    ref.invalidate(serviceHistoryProvider(serviceId));
  }
  ref.read(projectsListProvider.notifier).refresh();
}

// ---------------------------------------------------------------- projects list (CM-03)

class ProjectsListState {
  const ProjectsListState({
    this.items = const [],
    this.page = 0,
    this.total = 0,
    this.query = const ProjectQuery(),
    this.loading = true,
    this.loadingMore = false,
    this.error,
  });

  final List<ProjectSummary> items;
  final int page;
  final int total;

  /// Status, Past, HasUnread, search text and sort (p7 M5).
  final ProjectQuery query;
  final bool loading;
  final bool loadingMore;
  final ApiException? error;

  /// A [ProjectStatuses] value, or null for all.
  String? get status => query.status;

  bool get hasMore => items.length < total;

  ProjectsListState copyWith({
    List<ProjectSummary>? items,
    int? page,
    int? total,
    ProjectQuery? query,
    bool? loading,
    bool? loadingMore,
    ApiException? error,
    bool clearError = false,
  }) =>
      ProjectsListState(
        items: items ?? this.items,
        page: page ?? this.page,
        total: total ?? this.total,
        query: query ?? this.query,
        loading: loading ?? this.loading,
        loadingMore: loadingMore ?? this.loadingMore,
        error: clearError ? null : (error ?? this.error),
      );
}

const int projectsPageSize = 20;

final projectsListProvider = NotifierProvider<ProjectsListController, ProjectsListState>(
  ProjectsListController.new,
);

class ProjectsListController extends Notifier<ProjectsListState> {
  var _generation = 0;

  @override
  ProjectsListState build() {
    Future<void>.microtask(refresh);
    return const ProjectsListState();
  }

  /// Reloads the first page (pull to refresh, after the wizard or a cancel). Keeps the old rows while loading.
  Future<void> refresh() async {
    final generation = ++_generation;
    state = state.copyWith(loading: state.items.isEmpty, clearError: true);
    try {
      final page = await ref.read(projectsApiProvider).searchProjects(state.query, pageSize: projectsPageSize);
      if (generation != _generation) return;
      state = state.copyWith(items: page.items, page: page.page, total: page.total, loading: false);
    } on ApiException catch (e) {
      if (generation != _generation) return;
      state = state.copyWith(loading: false, error: e);
    }
  }

  Future<void> loadMore() async {
    if (state.loadingMore || state.loading || !state.hasMore) return;
    final generation = _generation;
    state = state.copyWith(loadingMore: true, clearError: true);
    try {
      final page = await ref
          .read(projectsApiProvider)
          .searchProjects(state.query, page: state.page + 1, pageSize: projectsPageSize);
      if (generation != _generation) return;
      state = state.copyWith(
        items: [...state.items, ...page.items],
        page: page.page,
        total: page.total,
        loadingMore: false,
      );
    } on ApiException catch (e) {
      if (generation != _generation) return;
      state = state.copyWith(loadingMore: false, error: e);
    }
  }

  /// Applies new filters and reloads from page 1 (the old rows are dropped).
  Future<void> setQuery(ProjectQuery query) {
    state = ProjectsListState(query: query, items: const [], loading: true);
    return refresh();
  }

  /// A status chip: clears `Past` (the two overlap), keeps search and unread.
  Future<void> setStatus(String? status) => setQuery(
        state.query.copyWith(status: status, clearStatus: status == null, clearPast: true),
      );

  /// The Past chip (`Past=true`); [past] null = back to all. Clears the status chip.
  Future<void> setPast(bool? past) => setQuery(
        state.query.copyWith(past: past, clearPast: past == null, clearStatus: true),
      );

  Future<void> setUnreadOnly(bool unreadOnly) => setQuery(
        state.query.copyWith(hasUnread: unreadOnly ? true : null, clearHasUnread: !unreadOnly),
      );

  /// Search text (submitted, not per key); empty text clears it.
  Future<void> setSearch(String text) {
    final trimmed = text.trim();
    return setQuery(state.query.copyWith(text: trimmed, clearText: trimmed.isEmpty));
  }
}
