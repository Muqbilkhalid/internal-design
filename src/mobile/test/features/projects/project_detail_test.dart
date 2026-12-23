import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/project_detail_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

List<TimelineEvent> _history() => TimelineEvent.parseList([
      {
        'id': 'e1',
        'kind': 'STATUS',
        'occurredAt': '2026-12-21T10:00:00Z',
        'serviceId': 's1',
        'serviceReference': 'SRV-s1',
        'transitionCode': 'T-01',
        'eventType': null,
        'fromStatus': null,
        'toStatus': 'SUBMITTED',
        'actorType': 'USER',
        'actorRole': 'CLIENT',
        'actorName': null,
        'reason': null,
        'freelancerId': null,
        'freelancerName': null,
        'assignmentType': null,
        'triggerEvent': null,
      },
      {
        'id': 'e2',
        'kind': 'ASSIGNMENT',
        'occurredAt': '2026-12-21T11:00:00Z',
        'serviceId': 's1',
        'serviceReference': 'SRV-s1',
        'transitionCode': null,
        'eventType': 'OFFERED',
        'fromStatus': null,
        'toStatus': null,
        'actorType': 'USER',
        'actorRole': 'ADMIN',
        'actorName': null,
        'reason': null,
        'freelancerId': 'f-secret',
        'freelancerName': 'Secret Offered Person',
        'assignmentType': 'OFFER',
        'triggerEvent': null,
      },
    ]);

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    when(() => projects.projectHistory(any())).thenAnswer((_) async => _history());
  });

  Future<void> open(WidgetTester tester, {Locale locale = const Locale('en')}) => pumpPage(
        tester,
        const ProjectDetailPage(projectId: 'p1'),
        storage: storage,
        api: auth,
        projects: projects,
        locale: locale,
        extraRoutes: [
          GoRoute(path: '/projects', builder: (_, __) => const Scaffold(body: Text('route:/projects'))),
          GoRoute(path: '/projects/:id/edit', builder: (_, s) => Scaffold(body: Text('route:${s.uri.path}'))),
          GoRoute(path: '/projects/:id/add-service', builder: (_, s) => Scaffold(body: Text('route:${s.uri.path}'))),
          GoRoute(path: '/projects/:id/services/:sid', builder: (_, s) => Scaffold(body: Text('route:${s.uri.path}'))),
        ],
      );

  testWidgets('services show a freelancer name only when the DTO has it after acceptance (BR-28)', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [
          serviceJson(id: 's1', status: 'SUBMITTED'),
          serviceJson(id: 's2', status: 'IN_PROGRESS', freelancer: {'id': 'f1', 'displayName': 'Layla'}),
          // Even if a stale or buggy answer carried the name, the model drops it while the offer is pending.
          serviceJson(id: 's3', status: 'PENDING_ACCEPTANCE', freelancer: {'id': 'f2', 'displayName': 'Offered Person'}),
        ]));
    await open(tester);

    expect(find.byKey(const Key('service-s1')), findsOneWidget);
    expect(find.textContaining('Layla'), findsOneWidget);
    expect(find.textContaining('Offered Person'), findsNothing);
    expect(find.text('Pending acceptance'), findsOneWidget);
  });

  testWidgets('project timeline shows status changes only and never an assignment row or freelancer', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [serviceJson()]));
    await open(tester);
    await tester.scrollUntilVisible(find.byKey(const Key('timeline')), 300, scrollable: find.byType(Scrollable).first);

    expect(find.byKey(const Key('timeline-e1')), findsOneWidget);
    expect(find.byKey(const Key('timeline-e2')), findsNothing);
    expect(find.textContaining('Secret Offered Person'), findsNothing);
    expect(find.text('Submitted'), findsWidgets);
  });

  testWidgets('an active project offers Add a service', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject());
    await open(tester);

    await tester.tap(find.byKey(const Key('detail-add-service')));
    await tester.pumpAndSettle();
    expect(find.text('route:/projects/p1/add-service'), findsOneWidget);
  });

  testWidgets('a draft offers Continue editing and Delete, no timeline and no Add a service', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT'));
    await open(tester);

    expect(find.byKey(const Key('detail-edit-draft')), findsOneWidget);
    expect(find.byKey(const Key('detail-delete-draft')), findsOneWidget);
    expect(find.byKey(const Key('detail-add-service')), findsNothing);
    expect(find.byKey(const Key('timeline')), findsNothing);
    verifyNever(() => projects.projectHistory(any()));
  });

  testWidgets('deleting a draft asks first, deletes and returns to the list', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT'));
    when(() => projects.deleteProject('p1')).thenAnswer((_) async {});
    await open(tester);

    await tester.tap(find.byKey(const Key('detail-delete-draft')));
    await tester.pumpAndSettle();
    expect(find.text('Delete this draft? This cannot be undone.'), findsOneWidget);
    await tester.tap(find.byKey(const Key('delete-draft-confirm')));
    await tester.pumpAndSettle();

    verify(() => projects.deleteProject('p1')).called(1);
    expect(find.text('route:/projects'), findsOneWidget);
  });

  testWidgets('deleting a project that was already submitted shows the 409 message', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'DRAFT'));
    when(() => projects.deleteProject('p1'))
        .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 409, code: 'project_not_draft'));
    await open(tester);

    await tester.tap(find.byKey(const Key('detail-delete-draft')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('delete-draft-confirm')));
    await tester.pumpAndSettle();

    expect(find.text('A project can only be deleted before it is submitted.'), findsOneWidget);
  });

  testWidgets('404 shows the not-found message with Retry', (tester) async {
    when(() => projects.getProject('p1'))
        .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 404));
    await open(tester);

    expect(find.text('We could not find this item.'), findsOneWidget);
    expect(find.byKey(const Key('error-retry')), findsOneWidget);
  });

  testWidgets('403 shows the not-allowed message', (tester) async {
    when(() => projects.getProject('p1'))
        .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 403, code: 'forbidden'));
    await open(tester);

    expect(find.byKey(const Key('error-text')), findsOneWidget);
    expect(find.text('We could not find this item.'), findsNothing);
  });

  testWidgets('Arabic project page is RTL with Arabic labels', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [serviceJson()]));
    await open(tester, locale: const Locale('ar'));

    expect(currentDirection(tester), TextDirection.rtl);
    expect(find.text('الخدمات'), findsOneWidget);
    expect(find.text('تصميم داخلي'), findsOneWidget);
  });
}
