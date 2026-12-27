import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';
import 'package:masar_client/features/projects/presentation/projects_list_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

List<GoRoute> _stubRoutes() => [
      for (final path in ['/projects/new', '/projects/:id/edit', '/projects/:id'])
        GoRoute(path: path, builder: (context, state) => Scaffold(body: Text('route:${state.uri.path}'))),
    ];

Map<String, dynamic> _summaryJson(String id) => {
      'id': id,
      'reference': 'PRJ-$id',
      'title': 'Villa Riyadh',
      'status': 'ACTIVE',
      'cityId': 'city1',
      'cityNameAr': 'الرياض',
      'cityNameEn': 'Riyadh',
      'serviceCount': 2,
      'submittedAt': null,
      'createdAt': '2026-12-20T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
    };

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
  });

  void stubList(List<ProjectSummary> items, {int total = -1}) =>
      when(() => projects.searchProjects(any(), page: any(named: 'page'), pageSize: any(named: 'pageSize')))
          .thenAnswer((_) async => pageOf(items, total: total));

  Future<void> open(WidgetTester tester, {Locale locale = const Locale('en')}) => pumpPage(
        tester,
        const ProjectsListPage(),
        storage: storage,
        api: auth,
        projects: projects,
        locale: locale,
        extraRoutes: _stubRoutes(),
      );

  testWidgets('lists projects with status chips and marks drafts', (tester) async {
    stubList([
      testSummary(id: 'p1', title: 'Villa Riyadh'),
      testSummary(id: 'p2', title: 'Office', status: 'DRAFT'),
    ]);
    await open(tester);

    expect(find.text('Villa Riyadh'), findsOneWidget);
    expect(find.text('Office'), findsOneWidget);
    expect(find.text('Active'), findsWidgets);
    expect(find.byKey(const Key('draft-hint-p2')), findsOneWidget);
    expect(find.byKey(const Key('draft-hint-p1')), findsNothing);
    expect(find.textContaining('Riyadh'), findsWidgets);
  });

  testWidgets('empty state invites to create the first project', (tester) async {
    stubList(const []);
    await open(tester);

    expect(find.byKey(const Key('projects-empty')), findsOneWidget);
    expect(find.text('No projects yet'), findsOneWidget);
  });

  testWidgets('a failed load shows the message and Retry reloads', (tester) async {
    var calls = 0;
    when(() => projects.searchProjects(any(), page: any(named: 'page'), pageSize: any(named: 'pageSize')))
        .thenAnswer((_) async {
      calls++;
      if (calls == 1) throw const ApiException(kind: ApiFailureKind.network);
      return pageOf([testSummary()]);
    });
    await open(tester);
    expect(find.byKey(const Key('error-retry')), findsOneWidget);

    await tester.tap(find.byKey(const Key('error-retry')));
    await tester.pumpAndSettle();

    expect(find.text('Villa Riyadh'), findsOneWidget);
  });

  testWidgets('a status chip filters with the API status', (tester) async {
    stubList([testSummary()]);
    await open(tester);

    await tester.tap(find.byKey(const Key('filter-DRAFT')));
    await tester.pumpAndSettle();

    verify(() => projects.searchProjects(
          any(that: isA<ProjectQuery>().having((q) => q.status, 'status', 'DRAFT')),
          page: any(named: 'page'),
          pageSize: any(named: 'pageSize'),
        )).called(1);
  });

  testWidgets('Past and Unread chips and the search box send their filters', (tester) async {
    stubList([testSummary()]);
    await open(tester);

    await tester.tap(find.byKey(const Key('filter-past')));
    await tester.pumpAndSettle();
    verify(() => projects.searchProjects(
          any(that: isA<ProjectQuery>().having((q) => q.past, 'past', true)),
          page: any(named: 'page'),
          pageSize: any(named: 'pageSize'),
        )).called(1);

    await tester.ensureVisible(find.byKey(const Key('filter-unread'))); // the chip row scrolls sideways
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('filter-unread')));
    await tester.pumpAndSettle();
    verify(() => projects.searchProjects(
          any(that: isA<ProjectQuery>().having((q) => q.hasUnread, 'hasUnread', true)),
          page: any(named: 'page'),
          pageSize: any(named: 'pageSize'),
        )).called(1);

    await tester.enterText(find.byKey(const Key('projects-search')), ' villa ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    verify(() => projects.searchProjects(
          any(that: isA<ProjectQuery>().having((q) => q.text, 'text', 'villa')),
          page: any(named: 'page'),
          pageSize: any(named: 'pageSize'),
        )).called(1);
  });

  testWidgets('a project with unread messages shows the badge and the last message', (tester) async {
    stubList([
      ProjectSummary.fromJson({
        ..._summaryJson('p9'),
        'unreadMessages': 3,
        'lastMessageAt': '2026-12-22T10:00:00Z',
        'lastMessagePreview': 'See the new plan',
      }),
    ]);
    await open(tester);

    expect(find.byKey(const Key('unread-p9')), findsOneWidget);
    expect(find.text('See the new plan'), findsOneWidget);
  });

  testWidgets('a draft opens the wizard route, another project opens its page', (tester) async {
    stubList([testSummary(id: 'p1'), testSummary(id: 'p2', status: 'DRAFT')]);
    await open(tester);

    await tester.tap(find.byKey(const Key('project-p2')));
    await tester.pumpAndSettle();
    expect(find.text('route:/projects/p2/edit'), findsOneWidget);
  });

  testWidgets('an active project opens the project page', (tester) async {
    stubList([testSummary(id: 'p1')]);
    await open(tester);

    await tester.tap(find.byKey(const Key('project-p1')));
    await tester.pumpAndSettle();
    expect(find.text('route:/projects/p1'), findsOneWidget);
  });

  testWidgets('New project opens the wizard', (tester) async {
    stubList(const []);
    await open(tester);

    await tester.tap(find.byKey(const Key('projects-new')));
    await tester.pumpAndSettle();
    expect(find.text('route:/projects/new'), findsOneWidget);
  });

  testWidgets('shows Load more when the server has more pages', (tester) async {
    stubList([testSummary()], total: 25);
    await open(tester);

    expect(find.byKey(const Key('projects-more')), findsOneWidget);
  });

  testWidgets('Arabic: RTL, Arabic status words and city', (tester) async {
    stubList([testSummary(id: 'p2', status: 'DRAFT')]);
    await open(tester, locale: const Locale('ar'));

    expect(currentDirection(tester), TextDirection.rtl);
    expect(find.text('مسودة'), findsWidgets); // the filter chip and the row's chip
    expect(find.byKey(const Key('draft-hint-p2')), findsOneWidget);
    expect(find.textContaining('الرياض'), findsOneWidget);
    expect(find.text('مشروع جديد'), findsOneWidget);
  });
}
