import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/add_service_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

/// Root page with a button that pushes the add-service page, so `context.pop()` has somewhere to go back to.
class _Host extends StatelessWidget {
  const _Host();

  @override
  Widget build(BuildContext context) => Scaffold(
        body: Center(
          child: ElevatedButton(
            key: const Key('host-open'),
            onPressed: () => context.push('/add'),
            child: const Text('open'),
          ),
        ),
      );
}

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [serviceJson(id: 's1')]));
  });

  Future<void> open(WidgetTester tester) async {
    await pumpPage(
      tester,
      const _Host(),
      storage: storage,
      api: auth,
      projects: projects,
      extraRoutes: [GoRoute(path: '/add', builder: (_, __) => const AddServicePage(projectId: 'p1'))],
    );
    await tester.tap(find.byKey(const Key('host-open')));
    await tester.pumpAndSettle();
  }

  void stubAdd() => when(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')))
      .thenAnswer((i) async => ServiceSummary.fromJson(serviceJson(id: 'new', status: 'SUBMITTED')));

  testWidgets('a service already in the project is disabled', (tester) async {
    await open(tester);

    expect(find.text('Already in this project'), findsOneWidget);
    final tile = tester.widget<CheckboxListTile>(find.byKey(const Key('service-D-01')));
    expect(tile.onChanged, isNull);
    expect(tester.widget<CheckboxListTile>(find.byKey(const Key('service-I-02'))).onChanged, isNotNull);
  });

  testWidgets('Send asks for confirmation (FR-27), then adds the service at once with an idempotency key', (tester) async {
    stubAdd();
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-02')));
    await tester.tap(find.byKey(const Key('service-I-02')));
    await tester.pumpAndSettle();
    await tester.enterText(find.byKey(const Key('note-I-02')), 'Sofa and tables');
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();

    expect(find.text('Send these services now?'), findsOneWidget);
    verifyNever(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')));

    await tester.tap(find.byKey(const Key('add-confirm')));
    await tester.pumpAndSettle();

    final captured = verify(() => projects.addService('p1', captureAny(), idempotencyKey: captureAny(named: 'idempotencyKey')))
        .captured;
    final input = captured[0] as AddServiceInput;
    expect(input.catalogServiceId, 'c-impl2');
    expect(input.note, 'Sofa and tables');
    expect(input.linkedDesignServiceId, isNull);
    expect(captured[1], isNotEmpty);
    // The page closed and the client is told.
    expect(find.byKey(const Key('host-open')), findsOneWidget);
    expect(find.text('Services sent'), findsOneWidget);
  });

  testWidgets('declining the confirmation sends nothing', (tester) async {
    stubAdd();
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-02')));
    await tester.tap(find.byKey(const Key('service-I-02')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Keep it'));
    await tester.pumpAndSettle();

    verifyNever(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')));
  });

  testWidgets('an implementation that needs a design is not sent without one', (tester) async {
    stubAdd();
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-01')));
    await tester.tap(find.byKey(const Key('service-I-01')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('problem-I-01')), findsOneWidget);
    expect(find.text('Send these services now?'), findsNothing);
    verifyNever(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')));
  });

  testWidgets('an implementation can link to a design that is already in the project', (tester) async {
    stubAdd();
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-01')));
    await tester.tap(find.byKey(const Key('service-I-01')));
    await tester.pumpAndSettle();
    await tester.tap(find.descendant(of: find.byKey(const Key('source-I-01')), matching: find.text('Link to a design service in this project')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('link-I-01')));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Interior design').last);
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('add-confirm')));
    await tester.pumpAndSettle();

    final input = verify(() => projects.addService('p1', captureAny(), idempotencyKey: any(named: 'idempotencyKey')))
        .captured
        .single as AddServiceInput;
    expect(input.catalogServiceId, 'c-impl');
    expect(input.linkedDesignServiceId, 's1');
  });

  testWidgets('a refusal (422 service_already_requested) is shown and the service stays in the list', (tester) async {
    when(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')))
        .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 422, code: 'service_already_requested'));
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-02')));
    await tester.tap(find.byKey(const Key('service-I-02')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('add-confirm')));
    await tester.pumpAndSettle();

    expect(find.text('This service is already requested in the project.'), findsOneWidget);
    expect(find.byKey(const Key('add-send')), findsOneWidget);
  });

  testWidgets('a network failure shows the connection message', (tester) async {
    when(() => projects.addService(any(), any(), idempotencyKey: any(named: 'idempotencyKey')))
        .thenThrow(const ApiException(kind: ApiFailureKind.network));
    await open(tester);

    await tester.ensureVisible(find.byKey(const Key('service-I-02')));
    await tester.tap(find.byKey(const Key('service-I-02')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('add-send')));
    await tester.tap(find.byKey(const Key('add-send')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('add-confirm')));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('error-banner')), findsOneWidget);
  });

  testWidgets('a closed or draft project takes no new services here', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(status: 'COMPLETED'));
    await open(tester);

    expect(find.byKey(const Key('add-closed')), findsOneWidget);
    expect(find.byKey(const Key('add-send')), findsNothing);
  });

  testWidgets('when every service is already requested there is nothing to add', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [
          serviceJson(id: 's1'),
          serviceJson(id: 's2', catalogId: 'c-impl', catalogType: 'Implementation'),
          serviceJson(id: 's3', catalogId: 'c-impl2', catalogType: 'Implementation'),
        ]));
    await open(tester);

    expect(find.byKey(const Key('add-nothing')), findsOneWidget);
  });

  testWidgets('a cancelled service can be requested again', (tester) async {
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [
          serviceJson(id: 's1', status: 'CANCELLED', allowedActions: const []),
        ]));
    await open(tester);

    expect(tester.widget<CheckboxListTile>(find.byKey(const Key('service-D-01'))).onChanged, isNotNull);
  });
}
