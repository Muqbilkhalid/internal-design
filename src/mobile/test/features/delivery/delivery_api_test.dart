import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/delivery/data/delivery_api.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

import '../../support/project_fixtures.dart';

/// Records the requests and answers with a fixed status and JSON body.
class _Adapter implements HttpClientAdapter {
  _Adapter(this.status, [this.body]);

  final int status;
  final Object? body;
  final List<RequestOptions> requests = [];

  RequestOptions get last => requests.last;

  @override
  Future<ResponseBody> fetch(RequestOptions options, Stream<Uint8List>? requestStream, Future<void>? cancelFuture) async {
    requests.add(options);
    return ResponseBody.fromString(
      status == 204 || body == null ? '' : jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

DeliveryApi _api(_Adapter adapter) {
  final dio = Dio(BaseOptions(baseUrl: 'http://api.test'));
  dio.httpClientAdapter = adapter;
  return DeliveryApi(dio);
}

Map<String, dynamic> _round({int no = 1, String status = 'DELIVERED', Object? roundNo, List<Map<String, dynamic>>? items}) => {
      'id': 'r$no',
      'roundNo': roundNo ?? no,
      'status': status,
      'freelancerId': 'f1',
      'note': 'Please review',
      'deliveredAt': '2026-12-22T08:00:00Z',
      'reviewedAt': null,
      'revisionComment': null,
      'revisionNo': null,
      'deliverables': items ??
          [
            {'id': 'd1', 'kind': 'FILE', 'fileId': 'file1', 'fileName': 'plan.pdf', 'url': null, 'title': 'Plan', 'note': null, 'sortOrder': 0},
            {'id': 'd2', 'kind': 'LINK', 'fileId': null, 'fileName': null, 'url': 'https://example.com/v', 'title': 'Video', 'note': 'walk-through', 'sortOrder': '1'},
          ],
    };

void main() {
  group('DTO parsing', () {
    test('delivery rounds: drafts are dropped, newest first, ints may be strings, deliverables parsed', () {
      final rounds = DeliveryRound.parseList([_round(no: 1, status: 'REVISION_REQUESTED'), _round(no: 3, status: 'DRAFT'), _round(no: 2, roundNo: '2')]);

      expect(rounds.map((r) => r.roundNo), [2, 1]);
      expect(rounds.first.deliverables, hasLength(2));
      expect(rounds.first.deliverables[0].isLink, isFalse);
      expect(rounds.first.deliverables[0].label, 'Plan');
      expect(rounds.first.deliverables[1].isLink, isTrue);
      expect(rounds.first.deliverables[1].sortOrder, 1);
      expect(rounds.first.deliveredAt, DateTime.utc(2026, 12, 22, 8));
    });

    test('info requests: open and answered', () {
      final list = InfoRequest.parseList([
        {'id': 'q1', 'question': 'Which floor?', 'askedAt': '2026-12-22T08:00:00Z', 'status': 'OPEN', 'answer': null, 'answeredAt': null},
        {'id': 'q2', 'question': 'Colour?', 'askedAt': '2026-12-21T08:00:00Z', 'status': 'ANSWERED', 'answer': 'White', 'answeredAt': '2026-12-21T09:00:00Z'},
      ]);

      expect(list[0].isOpen, isTrue);
      expect(list[1].isOpen, isFalse);
      expect(list[1].answer, 'White');
    });

    test('batch result: one item per service, counts', () {
      final r = BatchApproveResult.fromJson({
        'items': [
          {'serviceId': 's1', 'approved': true, 'status': 'IN_PROGRESS', 'errorCode': null},
          {'serviceId': 's2', 'approved': false, 'status': null, 'errorCode': 'approval_not_pending'},
        ],
        'approved': '1',
        'failed': 1,
      });

      expect(r.approved, 1);
      expect(r.failed, 1);
      expect(r.items[1].errorCode, 'approval_not_pending');
    });

    test('rating receipt', () {
      final r = RatingReceipt.fromJson({'serviceId': 's1', 'stars': 5, 'createdAt': '2026-12-22T08:00:00Z'});
      expect(r.stars, 5);
    });

    test('service flags: rated, allowed actions, revisions left, limit state', () {
      final open = testService(status: 'DELIVERED', allowedActions: const ['accept-delivery', 'request-revision'], revisionsUsed: 1);
      expect(open.canReview, isTrue);
      expect(open.revisionsLeft, 2);
      expect(open.revisionLimitReached, isFalse);

      final limit = testService(status: 'DELIVERED', allowedActions: const ['accept-delivery'], revisionsUsed: 3);
      expect(limit.revisionsLeft, 0);
      expect(limit.revisionLimitReached, isTrue);

      expect(testService(status: 'COMPLETED', allowedActions: const ['rate']).canRate, isTrue);
      // `rated` hides the action even if the list still had `rate`.
      expect(testService(status: 'COMPLETED', allowedActions: const ['rate'], rated: true).canRate, isFalse);
      expect(testService(status: 'COMPLETED', allowedActions: const [], rated: true).rated, isTrue);
      // Old payloads without `rated` read as false.
      expect(ServiceSummary.fromJson({...serviceJson()}..remove('rated')).rated, isFalse);
    });
  });

  group('requests match openapi.json', () {
    test('GET /services/{id}/info-requests', () async {
      final a = _Adapter(200, [
        {'id': 'q1', 'question': 'Q?', 'askedAt': '2026-12-22T08:00:00Z', 'status': 'OPEN', 'answer': null, 'answeredAt': null},
      ]);
      final list = await _api(a).infoRequests('s1');

      expect(a.last.method, 'GET');
      expect(a.last.path, '/api/v1/services/s1/info-requests');
      expect(list.single.question, 'Q?');
    });

    test('POST actions/reply: ReplyRequest {text, version} + Idempotency-Key', () async {
      final a = _Adapter(200, serviceJson(status: 'IN_PROGRESS'));
      await _api(a).reply('s1', text: '  Second floor ', version: 'v1', idempotencyKey: 'k1');

      expect(a.last.method, 'POST');
      expect(a.last.path, '/api/v1/services/s1/actions/reply');
      expect(a.last.data, {'text': 'Second floor', 'version': 'v1'});
      expect(a.last.headers['Idempotency-Key'], 'k1');
    });

    test('GET /services/{id}/deliveries', () async {
      final a = _Adapter(200, [_round()]);
      final rounds = await _api(a).deliveries('s1');

      expect(a.last.path, '/api/v1/services/s1/deliveries');
      expect(rounds.single.deliverables, hasLength(2));
    });

    test('POST actions/accept-delivery: ServiceActionRequest {version}', () async {
      final a = _Adapter(200, serviceJson(status: 'COMPLETED'));
      final s = await _api(a).acceptDelivery('s1', version: 'v1', idempotencyKey: 'k');

      expect(a.last.path, '/api/v1/services/s1/actions/accept-delivery');
      expect(a.last.data, {'version': 'v1'});
      expect(s.status, 'COMPLETED');
    });

    test('POST actions/request-revision: {version, reason}', () async {
      final a = _Adapter(200, serviceJson(status: 'REVISION'));
      await _api(a).requestRevision('s1', reason: ' Make the sofa darker ', version: 'v1', idempotencyKey: 'k');

      expect(a.last.path, '/api/v1/services/s1/actions/request-revision');
      expect(a.last.data, {'version': 'v1', 'reason': 'Make the sofa darker'});
    });

    test('POST actions/approve-handover and decline-handover', () async {
      final a = _Adapter(200, serviceJson(status: 'IN_PROGRESS'));
      await _api(a).approveHandover('s1', version: 'v1');
      expect(a.last.path, '/api/v1/services/s1/actions/approve-handover');
      expect(a.last.data, {'version': 'v1'});

      await _api(a).declineHandover('s1', reason: 'I prefer another builder', version: 'v2');
      expect(a.last.path, '/api/v1/services/s1/actions/decline-handover');
      expect(a.last.data, {'version': 'v2', 'reason': 'I prefer another builder'});
    });

    test('POST /client/handovers/approve: BatchApproveRequest {serviceIds}', () async {
      final a = _Adapter(200, {
        'items': [
          {'serviceId': 's1', 'approved': true, 'status': 'IN_PROGRESS', 'errorCode': null},
        ],
        'approved': 1,
        'failed': 0,
      });
      final r = await _api(a).approveHandovers(['s1', 's2']);

      expect(a.last.method, 'POST');
      expect(a.last.path, '/api/v1/client/handovers/approve');
      expect(a.last.data, {'serviceIds': ['s1', 's2']});
      expect(r.approved, 1);
    });

    test('POST /services/{id}/rating: RateRequest {stars, comment}, empty comment is null', () async {
      final a = _Adapter(201, {'serviceId': 's1', 'stars': 4, 'createdAt': '2026-12-22T08:00:00Z'});
      final r = await _api(a).rate('s1', stars: 4, comment: '  ');

      expect(a.last.path, '/api/v1/services/s1/rating');
      expect(a.last.data, {'stars': 4, 'comment': null});
      expect(r.stars, 4);

      await _api(a).rate('s1', stars: 5, comment: ' Great work ');
      expect(a.last.data, {'stars': 5, 'comment': 'Great work'});
    });

    test('errors become ApiException with the Problem Details code', () async {
      final a = _Adapter(409, {'type': 'x', 'title': 'Conflict', 'status': 409, 'code': 'already_rated'});

      await expectLater(
        _api(a).rate('s1', stars: 5),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'already_rated').having((e) => e.status, 'status', 409)),
      );
    });
  });
}
