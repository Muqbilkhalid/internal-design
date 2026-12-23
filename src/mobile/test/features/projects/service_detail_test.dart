import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/service_detail_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    when(() => projects.serviceHistory(any())).thenAnswer((_) async => const <TimelineEvent>[]);
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject());
  });

  Future<void> open(WidgetTester tester, {Locale locale = const Locale('en')}) => pumpPage(
        tester,
        const ServiceDetailPage(projectId: 'p1', serviceId: 's1'),
        storage: storage,
        api: auth,
        projects: projects,
        locale: locale,
      );

  void stubService(ServiceSummary service) => when(() => projects.getService('s1')).thenAnswer((_) async => service);

  void stubCancel([Object? error]) {
    Future<ServiceSummary> call() => projects.cancelService(
          any(),
          reason: any(named: 'reason'),
          version: any(named: 'version'),
          cancelLinkedImplementations: any(named: 'cancelLinkedImplementations'),
          idempotencyKey: any(named: 'idempotencyKey'),
        );
    if (error != null) {
      when(call).thenThrow(error);
    } else {
      when(call).thenAnswer((_) async => testService(status: 'CANCELLED', allowedActions: const []));
    }
  }

  group('freelancer visibility (BR-28)', () {
    testWidgets('PENDING_ACCEPTANCE: no name, an explanation instead', (tester) async {
      stubService(testService(status: 'PENDING_ACCEPTANCE'));
      await open(tester);

      expect(find.byKey(const Key('freelancer-name')), findsNothing);
      expect(find.byKey(const Key('freelancer-waiting')), findsOneWidget);
    });

    testWidgets('even a name in the payload is not shown while the offer is pending', (tester) async {
      when(() => projects.getService('s1')).thenAnswer(
        (_) async => ServiceSummary.fromJson(serviceJson(
          status: 'PENDING_ACCEPTANCE',
          freelancer: {'id': 'f1', 'displayName': 'Offered Person'},
        )),
      );
      await open(tester);

      expect(find.textContaining('Offered Person'), findsNothing);
    });

    testWidgets('after acceptance the name from the DTO is shown', (tester) async {
      stubService(testService(status: 'IN_PROGRESS', freelancer: {'id': 'f1', 'displayName': 'Layla'}, allowedActions: const []));
      await open(tester);

      expect(find.byKey(const Key('freelancer-name')), findsOneWidget);
      expect(find.text('Layla'), findsOneWidget);
    });

    testWidgets('not assigned yet', (tester) async {
      stubService(testService(status: 'SUBMITTED'));
      await open(tester);

      expect(find.byKey(const Key('freelancer-none')), findsOneWidget);
    });
  });

  group('details', () {
    testWidgets('shows status, revisions and the linked design name', (tester) async {
      stubService(testService(
        id: 's1',
        status: 'WAITING_FOR_DESIGN',
        catalogId: 'c-impl',
        catalogType: 'Implementation',
        name: 'Fit-out',
        linkedDesignServiceId: 's0',
      ));
      when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [
            serviceJson(id: 's0', name: 'Interior design'),
            serviceJson(id: 's1', status: 'WAITING_FOR_DESIGN', linkedDesignServiceId: 's0'),
          ]));
      await open(tester);

      expect(find.text('Waiting for design'), findsOneWidget);
      expect(find.byKey(const Key('revisions')), findsOneWidget);
      expect(find.text('Revisions used: 1 of 3'), findsOneWidget);
      expect(find.text('Linked to design: Interior design'), findsOneWidget);
    });

    testWidgets('hand-over offers carry a badge', (tester) async {
      stubService(testService(status: 'PENDING_ACCEPTANCE', handover: true));
      await open(tester);

      expect(find.byKey(const Key('handover-badge')), findsOneWidget);
    });
  });

  group('cancel', () {
    testWidgets('no Cancel button when the server does not allow it, with an explanation', (tester) async {
      stubService(testService(status: 'IN_PROGRESS', allowedActions: const []));
      await open(tester);

      expect(find.byKey(const Key('service-cancel')), findsNothing);
      expect(find.byKey(const Key('cancel-unavailable')), findsOneWidget);
    });

    testWidgets('a finished service shows neither Cancel nor the explanation', (tester) async {
      stubService(testService(status: 'COMPLETED', allowedActions: const []));
      await open(tester);

      expect(find.byKey(const Key('service-cancel')), findsNothing);
      expect(find.byKey(const Key('cancel-unavailable')), findsNothing);
    });

    testWidgets('the reason is required: nothing is sent without it', (tester) async {
      stubService(testService());
      stubCancel();
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();

      expect(find.text('Please write a reason.'), findsOneWidget);
      verifyNever(() => projects.cancelService(
            any(),
            reason: any(named: 'reason'),
            version: any(named: 'version'),
            cancelLinkedImplementations: any(named: 'cancelLinkedImplementations'),
            idempotencyKey: any(named: 'idempotencyKey'),
          ));
    });

    testWidgets('confirm sends the reason and version, no linked action, and says it is cancelled', (tester) async {
      stubService(testService());
      stubCancel();
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('cancel-linked-warning')), findsNothing);
      await tester.enterText(find.byKey(const Key('cancel-reason')), 'Changed my plans');
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();

      verify(() => projects.cancelService(
            's1',
            reason: 'Changed my plans',
            version: 'v1',
            cancelLinkedImplementations: false,
            idempotencyKey: any(named: 'idempotencyKey'),
          )).called(1);
      expect(find.text('Service cancelled'), findsOneWidget);
    });

    testWidgets('a design with a waiting implementation warns and sends linkedAction cancel (never unlink)', (tester) async {
      stubService(testService());
      when(() => projects.getProject('p1')).thenAnswer((_) async => testProject(services: [
            serviceJson(id: 's1'),
            serviceJson(
              id: 's2',
              status: 'WAITING_FOR_DESIGN',
              catalogId: 'c-impl',
              catalogType: 'Implementation',
              linkedDesignServiceId: 's1',
              allowedActions: const ['cancel'],
            ),
          ]));
      stubCancel();
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('cancel-linked-warning')), findsOneWidget);
      expect(find.text('1 implementation service(s) waiting for this design will be cancelled too.'), findsOneWidget);
      expect(find.text('Cancel all'), findsOneWidget);
      await tester.enterText(find.byKey(const Key('cancel-reason')), 'No longer needed');
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();

      verify(() => projects.cancelService(
            's1',
            reason: 'No longer needed',
            version: 'v1',
            cancelLinkedImplementations: true,
            idempotencyKey: any(named: 'idempotencyKey'),
          )).called(1);
    });

    testWidgets('409 after work started: clear message, sheet closed and the screen refreshed', (tester) async {
      stubService(testService());
      stubCancel(const ApiException(kind: ApiFailureKind.http, status: 409, code: 'cancel_not_allowed_after_work_started'));
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('cancel-reason')), 'Too late?');
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();

      expect(
        find.text('A service cannot be cancelled once work has started. Please contact the platform team.'),
        findsOneWidget,
      );
      expect(find.byKey(const Key('cancel-reason')), findsNothing);
      // Opened once, reloaded once after the 409.
      verify(() => projects.getService('s1')).called(greaterThanOrEqualTo(2));
    });

    testWidgets('400 asking for linkedAction shows the warning and the next confirm sends it', (tester) async {
      stubService(testService());
      var calls = 0;
      when(() => projects.cancelService(
            any(),
            reason: any(named: 'reason'),
            version: any(named: 'version'),
            cancelLinkedImplementations: any(named: 'cancelLinkedImplementations'),
            idempotencyKey: any(named: 'idempotencyKey'),
          )).thenAnswer((invocation) async {
        calls++;
        if (calls == 1) {
          throw const ApiException(
            kind: ApiFailureKind.http,
            status: 400,
            code: 'validation_failed',
            fieldErrors: {'LinkedAction': ['required']},
          );
        }
        return testService(status: 'CANCELLED', allowedActions: const []);
      });
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('cancel-reason')), 'Stop');
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('cancel-linked-warning')), findsOneWidget);

      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();
      verify(() => projects.cancelService(
            's1',
            reason: 'Stop',
            version: 'v1',
            cancelLinkedImplementations: true,
            idempotencyKey: any(named: 'idempotencyKey'),
          )).called(1);
    });

    testWidgets('a connectivity failure keeps the sheet open with the network message', (tester) async {
      stubService(testService());
      stubCancel(const ApiException(kind: ApiFailureKind.network));
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('cancel-reason')), 'x');
      await tester.tap(find.byKey(const Key('cancel-confirm')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('cancel-reason')), findsOneWidget);
      expect(find.byKey(const Key('error-banner')), findsOneWidget);
    });

    testWidgets('Keep it closes the sheet without a call', (tester) async {
      stubService(testService());
      await open(tester);

      await tester.tap(find.byKey(const Key('service-cancel')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('cancel-keep')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('cancel-reason')), findsNothing);
    });
  });

  testWidgets('Arabic service page is RTL', (tester) async {
    stubService(testService(status: 'PENDING_ACCEPTANCE'));
    await open(tester, locale: const Locale('ar'));

    expect(currentDirection(tester), TextDirection.rtl);
    expect(find.text('بانتظار قبول المستقل. يظهر اسمه بعد القبول.'), findsOneWidget);
  });
}
