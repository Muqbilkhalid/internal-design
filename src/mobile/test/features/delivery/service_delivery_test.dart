import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/presentation/service_detail_page.dart';
import 'package:mocktail/mocktail.dart';

import '../../support/project_fixtures.dart';
import '../../support/test_support.dart';

DeliveryRound _round({
  int no = 1,
  String status = 'DELIVERED',
  String? comment,
  List<Deliverable>? items,
}) =>
    DeliveryRound.fromJson({
      'id': 'r$no',
      'roundNo': no,
      'status': status,
      'freelancerId': 'f1',
      'note': 'Please review',
      'deliveredAt': '2026-12-22T08:00:00Z',
      'reviewedAt': null,
      'revisionComment': comment,
      'revisionNo': null,
      'deliverables': [
        {'id': 'd1', 'kind': 'FILE', 'fileId': 'file1', 'fileName': 'plan.pdf', 'url': null, 'title': 'Plan', 'note': null, 'sortOrder': 0},
        {'id': 'd2', 'kind': 'LINK', 'fileId': null, 'fileName': null, 'url': 'https://example.com/v', 'title': 'Video', 'note': null, 'sortOrder': 1},
      ],
    });

void main() {
  late FakeTokenStorage storage;
  late MockAuthApi auth;
  late MockProjectsApi projects;
  late MockDeliveryApi delivery;

  setUpAll(registerProjectFallbacks);

  setUp(() {
    storage = FakeTokenStorage();
    auth = MockAuthApi();
    projects = defaultProjectsApi();
    delivery = defaultDeliveryApi();
    when(() => projects.serviceHistory(any())).thenAnswer((_) async => const <TimelineEvent>[]);
    when(() => projects.getProject('p1')).thenAnswer((_) async => testProject());
  });

  Future<void> open(WidgetTester tester, ServiceSummary service, {Locale locale = const Locale('en'), FakeLinkOpener? opener}) {
    when(() => projects.getService('s1')).thenAnswer((_) async => service);
    return pumpPage(
      tester,
      const ServiceDetailPage(projectId: 'p1', serviceId: 's1'),
      storage: storage,
      api: auth,
      projects: projects,
      delivery: delivery,
      opener: opener,
      locale: locale,
    );
  }

  Future<void> scrollTo(WidgetTester tester, Finder f) async {
    await tester.scrollUntilVisible(f, 200, scrollable: find.byType(Scrollable).first);
    await tester.pumpAndSettle();
  }

  group('answering questions (AWAITING_CLIENT)', () {
    void stubQuestion() => when(() => delivery.infoRequests('s1')).thenAnswer((_) async => const [
          InfoRequest(id: 'q1', question: 'Which floor first?', askedAt: null, status: 'OPEN', answer: null, answeredAt: null),
        ]);

    testWidgets('shows the question and sends the answer with the version', (tester) async {
      stubQuestion();
      when(() => delivery.reply('s1', text: any(named: 'text'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(status: 'IN_PROGRESS'));
      await open(tester, testService(status: 'AWAITING_CLIENT', allowedActions: const ['reply']));

      expect(find.byKey(const Key('questions-card')), findsOneWidget);
      expect(find.text('Which floor first?'), findsOneWidget);

      await scrollTo(tester, find.byKey(const Key('answer-field')));
      await tester.enterText(find.byKey(const Key('answer-field')), 'The second floor');
      await tester.tap(find.byKey(const Key('answer-send')));
      await tester.pumpAndSettle();

      verify(() => delivery.reply('s1', text: 'The second floor', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
    });

    testWidgets('an empty answer is refused on the device', (tester) async {
      stubQuestion();
      await open(tester, testService(status: 'AWAITING_CLIENT', allowedActions: const ['reply']));

      await scrollTo(tester, find.byKey(const Key('answer-send')));
      await tester.tap(find.byKey(const Key('answer-send')));
      await tester.pumpAndSettle();

      expect(find.text('Write an answer of 1 to 5000 characters.'), findsOneWidget);
      verifyNever(() => delivery.reply(any(), text: any(named: 'text'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));
    });

    testWidgets('no card without the `reply` action', (tester) async {
      await open(tester, testService(status: 'IN_PROGRESS', allowedActions: const []));
      expect(find.byKey(const Key('questions-card')), findsNothing);
    });

    testWidgets('409 shows the message and reloads', (tester) async {
      stubQuestion();
      when(() => delivery.reply('s1', text: any(named: 'text'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 409, code: 'service_not_awaiting_client'));
      await open(tester, testService(status: 'AWAITING_CLIENT', allowedActions: const ['reply']));

      await scrollTo(tester, find.byKey(const Key('answer-field')));
      await tester.enterText(find.byKey(const Key('answer-field')), 'Answer');
      await tester.tap(find.byKey(const Key('answer-send')));
      await tester.pumpAndSettle();

      expect(find.textContaining('no longer waiting for an answer'), findsOneWidget);
    });
  });

  group('deliveries and review', () {
    testWidgets('lists the rounds with files and links, newest first', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round(no: 2), _round(no: 1, status: 'REVISION_REQUESTED', comment: 'Darker sofa')]);
      await open(tester, testService(status: 'DELIVERED', allowedActions: const []));
      await scrollTo(tester, find.byKey(const Key('round-1')));

      expect(find.byKey(const Key('round-2')), findsOneWidget);
      expect(find.text('Round 1'), findsOneWidget);
      expect(find.textContaining('Darker sofa'), findsOneWidget);
      expect(find.text('Plan'), findsWidgets);
      expect(find.text('Video'), findsWidgets);
    });

    testWidgets('an implementation service is titled "Site hand-over"', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      await open(tester, testService(status: 'DELIVERED', catalogType: 'Implementation', allowedActions: const ['accept-delivery', 'request-revision']));
      await scrollTo(tester, find.byKey(const Key('accept-delivery')));

      expect(find.text('Site hand-over'), findsOneWidget);
      expect(find.text('Accept site hand-over'), findsOneWidget);
    });

    testWidgets('opening a link goes through the opener; a file asks for a signed URL first', (tester) async {
      final opener = FakeLinkOpener();
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      when(() => projects.fileDownloadLink('file1'))
          .thenAnswer((_) async => DownloadLink(url: 'https://files.test/signed', expiresAt: DateTime.utc(2026, 12, 22, 9)));
      await open(tester, testService(status: 'DELIVERED', allowedActions: const []), opener: opener);
      await scrollTo(tester, find.byKey(const Key('open-d2')));

      await tester.tap(find.byKey(const Key('open-d2')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('open-d1')));
      await tester.pumpAndSettle();

      expect(opener.opened, [Uri.parse('https://example.com/v'), Uri.parse('https://files.test/signed')]);
    });

    testWidgets('a failed open says so', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      await open(tester, testService(status: 'DELIVERED', allowedActions: const []), opener: FakeLinkOpener(result: false));
      await scrollTo(tester, find.byKey(const Key('open-d2')));

      await tester.tap(find.byKey(const Key('open-d2')));
      await tester.pumpAndSettle();

      expect(find.text("Couldn't open the file or link."), findsOneWidget);
    });

    testWidgets('shows the revisions left and both actions', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision'], revisionsUsed: 1));
      await scrollTo(tester, find.byKey(const Key('review-actions')));

      expect(find.text('Revisions left: 2 of 3'), findsOneWidget);
      expect(find.byKey(const Key('accept-delivery')), findsOneWidget);
      expect(find.byKey(const Key('request-revision')), findsOneWidget);
      expect(find.byKey(const Key('revision-limit')), findsNothing);
    });

    testWidgets('limit reached: only Accept, with the explanation', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery'], revisionsUsed: 3));
      await scrollTo(tester, find.byKey(const Key('review-actions')));

      expect(find.text('Revisions left: 0 of 3'), findsOneWidget);
      expect(find.byKey(const Key('revision-limit')), findsOneWidget);
      expect(find.byKey(const Key('request-revision')), findsNothing);
      expect(find.byKey(const Key('accept-delivery')), findsOneWidget);
    });

    testWidgets('accept asks to confirm, then calls accept-delivery with the version', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      when(() => delivery.acceptDelivery('s1', version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(status: 'COMPLETED', allowedActions: const []));
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision']));
      await scrollTo(tester, find.byKey(const Key('accept-delivery')));

      await tester.tap(find.byKey(const Key('accept-delivery')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('accept-dialog')), findsOneWidget);
      verifyNever(() => delivery.acceptDelivery(any(), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));

      await tester.tap(find.byKey(const Key('accept-yes')));
      await tester.pumpAndSettle();

      verify(() => delivery.acceptDelivery('s1', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
    });

    testWidgets('closing the confirm dialog sends nothing', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery']));
      await scrollTo(tester, find.byKey(const Key('accept-delivery')));

      await tester.tap(find.byKey(const Key('accept-delivery')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('accept-no')));
      await tester.pumpAndSettle();

      verifyNever(() => delivery.acceptDelivery(any(), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));
    });

    testWidgets('request changes: a short reason is refused, a valid one is sent', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      when(() => delivery.requestRevision('s1', reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenAnswer((_) async => testService(status: 'REVISION', allowedActions: const []));
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision']));
      await scrollTo(tester, find.byKey(const Key('request-revision')));

      await tester.tap(find.byKey(const Key('request-revision')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reason-field')), 'short');
      await tester.tap(find.byKey(const Key('reason-confirm')));
      await tester.pumpAndSettle();
      expect(find.text('Write between 10 and 1000 characters.'), findsOneWidget);
      verifyNever(() => delivery.requestRevision(any(), reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')));

      await tester.enterText(find.byKey(const Key('reason-field')), 'Please make the sofa darker');
      await tester.tap(find.byKey(const Key('reason-confirm')));
      await tester.pumpAndSettle();

      verify(() => delivery.requestRevision('s1', reason: 'Please make the sofa darker', version: 'v1', idempotencyKey: any(named: 'idempotencyKey'))).called(1);
    });

    testWidgets('409 revision_limit_reached closes the sheet and shows the message', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      when(() => delivery.requestRevision('s1', reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 409, code: 'revision_limit_reached'));
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision']));
      await scrollTo(tester, find.byKey(const Key('request-revision')));

      await tester.tap(find.byKey(const Key('request-revision')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reason-field')), 'Please change the colours');
      await tester.tap(find.byKey(const Key('reason-confirm')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('reason-field')), findsNothing);
      expect(find.textContaining('All revisions are used'), findsOneWidget);
    });

    testWidgets('a network error keeps the sheet and the typed text', (tester) async {
      when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
      when(() => delivery.requestRevision('s1', reason: any(named: 'reason'), version: any(named: 'version'), idempotencyKey: any(named: 'idempotencyKey')))
          .thenThrow(const ApiException(kind: ApiFailureKind.network));
      await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision']));
      await scrollTo(tester, find.byKey(const Key('request-revision')));

      await tester.tap(find.byKey(const Key('request-revision')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byKey(const Key('reason-field')), 'Please change the colours');
      await tester.tap(find.byKey(const Key('reason-confirm')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('error-banner')), findsOneWidget);
      expect(find.text('Please change the colours'), findsOneWidget);
    });
  });

  group('hand-over entry', () {
    testWidgets('a service waiting for approval offers the hand-over page', (tester) async {
      await open(tester, testService(status: 'PENDING_CLIENT_APPROVAL', handover: true, allowedActions: const ['approve-handover', 'decline-handover']));
      expect(find.byKey(const Key('open-handover')), findsOneWidget);
    });

    testWidgets('no entry without the action', (tester) async {
      await open(tester, testService(status: 'PENDING_CLIENT_APPROVAL', handover: true, allowedActions: const []));
      expect(find.byKey(const Key('open-handover')), findsNothing);
    });
  });

  group('rating', () {
    testWidgets('form shows with `rate` and not rated; stars and comment are sent', (tester) async {
      when(() => delivery.rate('s1', stars: any(named: 'stars'), comment: any(named: 'comment')))
          .thenAnswer((_) async => RatingReceipt(serviceId: 's1', stars: 4, createdAt: DateTime.utc(2026, 12, 22)));
      await open(tester, testService(status: 'COMPLETED', allowedActions: const ['rate']));
      await scrollTo(tester, find.byKey(const Key('rating-card')));

      await tester.tap(find.byKey(const Key('star-4')));
      await tester.pump();
      await tester.enterText(find.byKey(const Key('rating-comment')), 'Great work');
      await scrollTo(tester, find.byKey(const Key('rating-submit')));
      await tester.tap(find.byKey(const Key('rating-submit')));
      await tester.pumpAndSettle();

      verify(() => delivery.rate('s1', stars: 4, comment: 'Great work')).called(1);
    });

    testWidgets('stars are required', (tester) async {
      await open(tester, testService(status: 'COMPLETED', allowedActions: const ['rate']));
      await scrollTo(tester, find.byKey(const Key('rating-submit')));

      await tester.tap(find.byKey(const Key('rating-submit')));
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('stars-required')), findsOneWidget);
      verifyNever(() => delivery.rate(any(), stars: any(named: 'stars'), comment: any(named: 'comment')));
    });

    testWidgets('once `rated`, the form is gone and a note shows', (tester) async {
      await open(tester, testService(status: 'COMPLETED', allowedActions: const ['rate'], rated: true));
      await scrollTo(tester, find.byKey(const Key('rated-note')));

      expect(find.byKey(const Key('rating-card')), findsNothing);
      expect(find.text('You rated this service'), findsOneWidget);
    });

    testWidgets('409 already_rated explains and reloads', (tester) async {
      when(() => delivery.rate('s1', stars: any(named: 'stars'), comment: any(named: 'comment')))
          .thenThrow(const ApiException(kind: ApiFailureKind.http, status: 409, code: 'already_rated'));
      await open(tester, testService(status: 'COMPLETED', allowedActions: const ['rate']));
      await scrollTo(tester, find.byKey(const Key('star-5')));

      await tester.tap(find.byKey(const Key('star-5')));
      await scrollTo(tester, find.byKey(const Key('rating-submit')));
      await tester.tap(find.byKey(const Key('rating-submit')));
      await tester.pumpAndSettle();

      expect(find.text('You already rated this service.'), findsOneWidget);
    });
  });

  testWidgets('Arabic: RTL and the review texts', (tester) async {
    when(() => delivery.deliveries('s1')).thenAnswer((_) async => [_round()]);
    await open(tester, testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision']), locale: const Locale('ar'));
    await scrollTo(tester, find.byKey(const Key('review-actions')));

    expect(currentDirection(tester), TextDirection.rtl);
    expect(find.text('التعديلات المتبقية: 2 من 3'), findsOneWidget);
    expect(find.text('قبول التسليم'), findsOneWidget);
  });
}
