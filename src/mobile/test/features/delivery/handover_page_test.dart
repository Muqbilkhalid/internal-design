import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/delivery/presentation/handover_page.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

ServiceSummary _pending(String id, {List<String> actions = const ['approve-handover', 'decline-handover']}) =>
    testService(id: id, status: 'PENDING_CLIENT_APPROVAL', catalogType: 'Implementation', name: 'Fit-out $id', handover: true, allowedActions: actions);

void main() {
  late MockProjectsApi projects;
  late MockDeliveryApi delivery;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    projects = defaultProjectsApi();
    delivery = defaultDeliveryApi();
  });

  void stubPending(List<ServiceSummary> items) {
    when(() => projects.listServices(
          statuses: any(named: 'statuses'),
          projectId: any(named: 'projectId'),
          page: any(named: 'page'),
          pageSize: any(named: 'pageSize'),
        )).thenAnswer((_) async => PagedResult(items: items, page: 1, pageSize: 50, total: items.length));
  }

  Future<void> open(WidgetTester tester, {Locale locale = const Locale('en')}) => pumpPage(
        tester,
        const HandoverPage(projectId: 'p1'),
        storage: FakeTokenStorage(),
        api: MockAuthApi(),
        projects: projects,
        delivery: delivery,
        locale: locale,
      );

  Future<void> choose(WidgetTester tester, String key) async {
    await tester.ensureVisible(find.byKey(Key(key)));
    await tester.tap(find.byKey(Key(key)));
    await tester.pumpAndSettle();
  }

  /// The list builds its children lazily, so the submit button may not exist until it is scrolled near.
  Future<void> scrollToSubmit(WidgetTester tester) => tester.scrollUntilVisible(
        find.byKey(const Key('handover-submit')),
        200,
        // The list's own Scrollable is the first one (text fields inside the cards have their own).
        scrollable: find.descendant(of: find.byKey(const Key('handover-list')), matching: find.byType(Scrollable)).first,
      );

  group('logic', () {
    test('decisionsReady needs a choice on every card and a valid reason on each decline', () {
      expect(decisionsReady(const [], const {}, const {}), isFalse);
      expect(decisionsReady(['a'], const {}, const {}), isFalse);
      expect(decisionsReady(['a'], {'a': HandoverChoice.approve}, const {}), isTrue);
      expect(decisionsReady(['a'], {'a': HandoverChoice.decline}, {'a': 'short'}), isFalse);
      expect(decisionsReady(['a'], {'a': HandoverChoice.decline}, {'a': 'I prefer another company'}), isTrue);
      expect(decisionsReady(['a', 'b'], {'a': HandoverChoice.approve}, const {}), isFalse);
    });

    test('batch error codes map to a message key, unknown ones to the generic one', () {
      expect(batchErrorKey('approval_not_pending'), 'errApprovalNotPending');
      expect(batchErrorKey('something_new'), 'errCannotDoThis');
      expect(batchErrorKey(null), 'errCannotDoThis');
    });
  });

  group('page', () {
    testWidgets('queries only PENDING_CLIENT_APPROVAL of the project and lists cards without a rating', (tester) async {
      stubPending([_pending('s1'), _pending('s2')]);
      await open(tester);

      verify(() => projects.listServices(
            statuses: const ['PENDING_CLIENT_APPROVAL'],
            projectId: 'p1',
            page: any(named: 'page'),
            pageSize: any(named: 'pageSize'),
          )).called(1);
      expect(find.byKey(const Key('handover-s1')), findsOneWidget);
      expect(find.byKey(const Key('handover-s2')), findsOneWidget);
      expect(find.byIcon(Icons.star), findsNothing);
      expect(find.byIcon(Icons.star_border), findsNothing);
      expect(find.textContaining('Rate'), findsNothing);
    });

    testWidgets('a service the API does not allow to approve is not listed', (tester) async {
      stubPending([_pending('s1'), _pending('s2', actions: const [])]);
      await open(tester);

      expect(find.byKey(const Key('handover-s1')), findsOneWidget);
      expect(find.byKey(const Key('handover-s2')), findsNothing);
    });

    testWidgets('empty state', (tester) async {
      stubPending(const []);
      await open(tester);

      expect(find.byKey(const Key('handover-none')), findsOneWidget);
    });

    testWidgets('one approval uses approve-handover with the version', (tester) async {
      stubPending([_pending('s1')]);
      when(() => delivery.approveHandover('s1', version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(id: 's1', status: 'IN_PROGRESS', allowedActions: const []));
      await open(tester);

      await choose(tester, 'choice-approve-s1');
      await tester.ensureVisible(find.byKey(const Key('handover-submit')));
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();

      verify(() => delivery.approveHandover('s1', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
      verifyNever(() => delivery.approveHandovers(any()));
      expect(find.byKey(const Key('handover-summary')), findsOneWidget);
    });

    testWidgets('several approvals use one batch call; a failed item is reported on its card', (tester) async {
      stubPending([_pending('s1'), _pending('s2')]);
      when(() => delivery.approveHandovers(any())).thenAnswer((_) async => const BatchApproveResult(
            items: [
              BatchApproveItem(serviceId: 's1', approved: true, status: 'IN_PROGRESS', errorCode: null),
              BatchApproveItem(serviceId: 's2', approved: false, status: null, errorCode: 'approval_not_pending'),
            ],
            approved: 1,
            failed: 1,
          ));
      await open(tester);

      await choose(tester, 'approve-all');
      await tester.ensureVisible(find.byKey(const Key('handover-submit')));
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();

      verify(() => delivery.approveHandovers(['s1', 's2'])).called(1);
      expect(find.text('1 done, 1 failed.'), findsOneWidget);
      expect(find.byKey(const Key('result-s1')), findsOneWidget);
      expect(find.byKey(const Key('result-s2')), findsOneWidget);
      expect(find.byKey(const Key('failure-s2')), findsOneWidget);
    });

    testWidgets('a mixed choice: one batch-less approval and one decline with its reason', (tester) async {
      stubPending([_pending('s1'), _pending('s2')]);
      when(() => delivery.approveHandover('s1', version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(id: 's1', status: 'IN_PROGRESS', allowedActions: const []));
      when(() => delivery.declineHandover('s2', reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(id: 's2', status: 'SUBMITTED', allowedActions: const []));
      await open(tester);

      await choose(tester, 'choice-approve-s1');
      await choose(tester, 'choice-decline-s2');
      await tester.enterText(find.byKey(const Key('reason-s2')), 'I prefer another company');
      await scrollToSubmit(tester);
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();

      verify(() => delivery.approveHandover('s1', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
      verify(() => delivery.declineHandover('s2', reason: 'I prefer another company', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
      expect(find.text('2 done, 0 failed.'), findsOneWidget);
    });

    testWidgets('nothing is sent until every card has a choice and each decline has a valid reason', (tester) async {
      stubPending([_pending('s1'), _pending('s2')]);
      await open(tester);

      await choose(tester, 'choice-approve-s1');
      await scrollToSubmit(tester);
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('handover-invalid')), findsOneWidget);

      await choose(tester, 'choice-decline-s2');
      await tester.enterText(find.byKey(const Key('reason-s2')), 'short');
      await scrollToSubmit(tester);
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();

      expect(find.text('Write between 10 and 1000 characters.'), findsOneWidget);
      verifyNever(() => delivery.approveHandover(any(), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));
      verifyNever(() => delivery.declineHandover(any(), reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));
    });

    testWidgets('a whole-batch network error is shown on every card and nothing is lost', (tester) async {
      stubPending([_pending('s1'), _pending('s2')]);
      when(() => delivery.approveHandovers(any())).thenThrow(const ApiException(kind: ApiFailureKind.network));
      await open(tester);

      await choose(tester, 'approve-all');
      await tester.ensureVisible(find.byKey(const Key('handover-submit')));
      await tester.tap(find.byKey(const Key('handover-submit')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('failure-s1')), findsOneWidget);
      expect(find.byKey(const Key('failure-s2')), findsOneWidget);
      expect(find.byKey(const Key('handover-s1')), findsOneWidget);
    });

    testWidgets('Arabic: RTL and texts', (tester) async {
      stubPending([_pending('s1')]);
      await open(tester, locale: const Locale('ar'));

      expect(currentDirection(tester), TextDirection.rtl);
      expect(find.text('الموافقة على الاستكمال'), findsOneWidget);
      expect(find.text('موافقة'), findsWidgets);
    });
  });
}
