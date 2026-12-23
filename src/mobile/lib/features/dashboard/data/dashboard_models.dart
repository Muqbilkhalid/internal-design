import 'package:masar_client/features/projects/data/project_models.dart';

List<T> _list<T>(Object? raw, T Function(Map<String, dynamic>) parse) => raw is List
    ? raw.whereType<Map<String, dynamic>>().map(parse).toList(growable: false)
    : const [];

/// `DraftProjectDto`: a draft the client can continue.
class DraftProject {
  const DraftProject({required this.projectId, required this.title, required this.updatedAt, required this.completedSteps});

  factory DraftProject.fromJson(Map<String, dynamic> json) => DraftProject(
        projectId: json['projectId'] as String,
        title: (json['title'] as String?) ?? '',
        updatedAt: DateTime.tryParse('${json['updatedAt']}') ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
        completedSteps: jsonInt(json['completedSteps']) ?? 0,
      );

  final String projectId;
  final String title;
  final DateTime updatedAt;
  final int completedSteps;
}

/// `ClientCountsDto`.
class ClientCounts {
  const ClientCounts({required this.activeProjects, required this.servicesInProgress, required this.completedServices});

  const ClientCounts.zero()
      : activeProjects = 0,
        servicesInProgress = 0,
        completedServices = 0;

  factory ClientCounts.fromJson(Map<String, dynamic>? json) => ClientCounts(
        activeProjects: jsonInt(json?['activeProjects']) ?? 0,
        servicesInProgress: jsonInt(json?['servicesInProgress']) ?? 0,
        completedServices: jsonInt(json?['completedServices']) ?? 0,
      );

  final int activeProjects;
  final int servicesInProgress;
  final int completedServices;
}

/// `ClientDashboardDto`.
class ClientDashboard {
  const ClientDashboard({
    required this.needsMyAction,
    required this.drafts,
    required this.toRate,
    required this.counts,
    required this.projectsByStatus,
    required this.servicesAwaitingClient,
    required this.unreadMessages,
  });

  const ClientDashboard.empty()
      : needsMyAction = const [],
        drafts = const [],
        toRate = const [],
        counts = const ClientCounts.zero(),
        projectsByStatus = const {},
        servicesAwaitingClient = 0,
        unreadMessages = 0;

  factory ClientDashboard.fromJson(Map<String, dynamic> json) {
    final byStatus = json['projectsByStatus'];
    return ClientDashboard(
      needsMyAction: _list(json['needsMyAction'], ServiceSummary.fromJson),
      drafts: _list(json['drafts'], DraftProject.fromJson),
      toRate: _list(json['toRate'], ServiceSummary.fromJson),
      counts: ClientCounts.fromJson(json['counts'] as Map<String, dynamic>?),
      projectsByStatus: byStatus is Map
          ? {for (final e in byStatus.entries) e.key.toString(): jsonInt(e.value) ?? 0}
          : const {},
      servicesAwaitingClient: jsonInt(json['servicesAwaitingClient']) ?? 0,
      unreadMessages: jsonInt(json['unreadMessages']) ?? 0,
    );
  }

  final List<ServiceSummary> needsMyAction;
  final List<DraftProject> drafts;
  final List<ServiceSummary> toRate;
  final ClientCounts counts;
  final Map<String, int> projectsByStatus;
  final int servicesAwaitingClient;
  final int unreadMessages;

  /// Nothing to show: the home tab keeps its first-project empty state.
  bool get isEmpty =>
      needsMyAction.isEmpty &&
      drafts.isEmpty &&
      toRate.isEmpty &&
      counts.activeProjects == 0 &&
      counts.servicesInProgress == 0 &&
      counts.completedServices == 0 &&
      unreadMessages == 0 &&
      projectsByStatus.values.every((v) => v == 0);
}
