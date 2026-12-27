import 'dart:convert';
import 'dart:math';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/projects_api.dart';

/// Records the requests and answers with a fixed status and JSON body.
class _Adapter implements HttpClientAdapter {
  _Adapter(this.status, [this.body]);

  final int status;
  final Object? body;
  final List<RequestOptions> requests = [];

  RequestOptions get last => requests.last;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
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

ProjectsApi _api(_Adapter adapter) {
  final dio = Dio(BaseOptions(baseUrl: 'http://api.test'));
  dio.httpClientAdapter = adapter;
  return ProjectsApi(dio);
}

const _service = {
  'id': 's1',
  'reference': 'SRV-1',
  'projectId': 'p1',
  'projectReference': 'PRJ-1',
  'projectTitle': 'Villa',
  'cityId': null,
  'catalogService': {'id': 'c1', 'code': 'D-01', 'nameAr': 'أ', 'nameEn': 'A', 'type': 'DESIGN'},
  'status': 'CANCELLED',
  'isHandoverOffer': false,
  'linkedDesignServiceId': null,
  'currentFreelancer': null,
  'submittedAt': null,
  'updatedAt': '2026-12-21T09:00:00Z',
  'needsMyAction': false,
  'allowedActions': <String>[],
  'note': null,
  'revisionsUsed': 0,
  'revisionsAllowed': 3,
  'version': 'v2',
};

Map<String, dynamic> _projectJson() => {
      'id': 'p1',
      'reference': 'PRJ-1',
      'title': 'Villa',
      'status': 'DRAFT',
      'propertyTypeId': null,
      'cityId': null,
      'cityNameAr': null,
      'cityNameEn': null,
      'district': null,
      'addressText': null,
      'locationLat': null,
      'locationLng': null,
      'totalAreaM2': null,
      'floors': null,
      'requirements': null,
      'styleNotes': null,
      'productNotes': null,
      'budgetFromSar': null,
      'budgetToSar': null,
      'expectedCompletionDate': null,
      'spaces': <dynamic>[],
      'styleIds': <dynamic>[],
      'services': <dynamic>[],
      'references': <dynamic>[],
      'canEdit': true,
      'submittedAt': null,
      'createdAt': '2026-12-21T08:00:00Z',
      'updatedAt': '2026-12-21T08:00:00Z',
      'version': 'pv1',
    };

const _fileJson = {
  'id': 'f1',
  'name': 'a.png',
  'contentType': 'image/png',
  'sizeBytes': 10,
  'purpose': 'PROJECT_REFERENCE',
  'scanStatus': 'CLEAN',
  'createdAt': '2026-12-21T10:00:00Z',
};

void main() {
  group('projects', () {
    test('listProjects: GET /api/v1/projects with status, q, page, pageSize', () async {
      final adapter = _Adapter(200, {'items': <dynamic>[], 'page': 2, 'pageSize': 10, 'total': 0});
      final page = await _api(adapter).listProjects(status: 'DRAFT', query: ' villa ', page: 2, pageSize: 10);
      expect(adapter.last.method, 'GET');
      expect(adapter.last.path, '/api/v1/projects');
      expect(adapter.last.queryParameters, {'status': 'DRAFT', 'q': 'villa', 'page': 2, 'pageSize': 10});
      expect(page.page, 2);
    });

    test('listProjects leaves out empty filters', () async {
      final adapter = _Adapter(200, {'items': <dynamic>[], 'page': 1, 'pageSize': 20, 'total': 0});
      await _api(adapter).listProjects(query: '  ');
      expect(adapter.last.queryParameters, {'page': 1, 'pageSize': 20});
    });

    test('createProject: POST /api/v1/projects with the ProjectRequest body', () async {
      final adapter = _Adapter(201, _projectJson());
      final p = await _api(adapter).createProject(const ProjectInput(title: 'Villa'));
      expect(adapter.last.method, 'POST');
      expect(adapter.last.path, '/api/v1/projects');
      expect((adapter.last.data as Map)['title'], 'Villa');
      expect(p.isDraft, isTrue);
    });

    test('updateProject: PUT, getProject: GET, deleteProject: DELETE on /projects/{id}', () async {
      final adapter = _Adapter(200, _projectJson());
      final api = _api(adapter);
      await api.updateProject('p1', const ProjectInput(title: 'V'));
      expect([adapter.last.method, adapter.last.path], ['PUT', '/api/v1/projects/p1']);
      await api.getProject('p1');
      expect([adapter.last.method, adapter.last.path], ['GET', '/api/v1/projects/p1']);
      final deleteAdapter = _Adapter(204);
      await _api(deleteAdapter).deleteProject('p1');
      expect([deleteAdapter.last.method, deleteAdapter.last.path], ['DELETE', '/api/v1/projects/p1']);
    });

    test('submitProject: POST /submit with the Idempotency-Key header', () async {
      final adapter = _Adapter(200, _projectJson());
      await _api(adapter).submitProject('p1', idempotencyKey: 'k1');
      expect([adapter.last.method, adapter.last.path], ['POST', '/api/v1/projects/p1/submit']);
      expect(adapter.last.headers['Idempotency-Key'], 'k1');
    });
  });

  group('services of a project', () {
    test('addService: POST /projects/{id}/services (201) with the key', () async {
      final adapter = _Adapter(201, {..._service, 'status': 'SUBMITTED'});
      final s = await _api(adapter).addService(
        'p1',
        const AddServiceInput(catalogServiceId: 'c1', linkedDesignServiceId: 's0'),
        idempotencyKey: 'k2',
      );
      expect([adapter.last.method, adapter.last.path], ['POST', '/api/v1/projects/p1/services']);
      expect((adapter.last.data as Map)['catalogServiceId'], 'c1');
      expect((adapter.last.data as Map)['linkedDesignServiceId'], 's0');
      expect(adapter.last.headers['Idempotency-Key'], 'k2');
      expect(s.status, 'SUBMITTED');
    });

    test('updateService: PUT, removeService: DELETE on /projects/{id}/services/{sid}', () async {
      final adapter = _Adapter(200, _service);
      await _api(adapter).updateService('p1', 's1', note: 'x');
      expect([adapter.last.method, adapter.last.path], ['PUT', '/api/v1/projects/p1/services/s1']);
      expect(adapter.last.data, {'note': 'x', 'linkedDesignServiceId': null});
      final del = _Adapter(204);
      await _api(del).removeService('p1', 's1');
      expect([del.last.method, del.last.path], ['DELETE', '/api/v1/projects/p1/services/s1']);
    });
  });

  group('references and files', () {
    test('addReference: POST /projects/{id}/references; removeReference: DELETE', () async {
      final adapter = _Adapter(201, {
        'id': 'r1',
        'purpose': 'PROJECT_REFERENCE',
        'serviceId': null,
        'kind': 'LINK',
        'fileId': null,
        'fileName': null,
        'url': 'https://x.test',
        'title': null,
        'note': null,
      });
      final r = await _api(adapter).addReference('p1', const ReferenceInput(url: 'https://x.test'));
      expect([adapter.last.method, adapter.last.path], ['POST', '/api/v1/projects/p1/references']);
      expect((adapter.last.data as Map)['url'], 'https://x.test');
      expect(r.isLink, isTrue);
      final del = _Adapter(204);
      await _api(del).removeReference('p1', 'r1');
      expect([del.last.method, del.last.path], ['DELETE', '/api/v1/projects/p1/references/r1']);
    });

    test('uploadFileBytes: multipart POST /files with file + purpose', () async {
      final adapter = _Adapter(201, _fileJson);
      final f = await _api(adapter).uploadFileBytes(
        Uint8List.fromList([1, 2, 3]),
        fileName: 'a.png',
        purpose: FilePurposes.projectReference,
        contentType: 'image/png',
      );
      expect([adapter.last.method, adapter.last.path], ['POST', '/api/v1/files']);
      final form = adapter.last.data as FormData;
      expect([form.fields.single.key, form.fields.single.value], ['purpose', 'PROJECT_REFERENCE']);
      expect(form.files.single.key, 'file');
      expect(form.files.single.value.filename, 'a.png');
      expect(f.isClean, isTrue);
    });

    test('getFile and fileDownloadLink', () async {
      final adapter = _Adapter(200, _fileJson);
      await _api(adapter).getFile('f1');
      expect(adapter.last.path, '/api/v1/files/f1');
      final link = _Adapter(200, {'url': 'https://signed.test/x', 'expiresAt': '2026-12-21T10:05:00Z'});
      final l = await _api(link).fileDownloadLink('f1');
      expect(link.last.path, '/api/v1/files/f1/url');
      expect(l.url, 'https://signed.test/x');
    });

    test('a 422 file_infected answer becomes an ApiException with the code', () async {
      final adapter = _Adapter(422, {'code': 'file_infected', 'title': 'x'});
      expect(
        () => _api(adapter).uploadFileBytes(Uint8List(1), fileName: 'a.exe', purpose: FilePurposes.clientDesign),
        throwsA(isA<ApiException>().having((e) => e.code, 'code', 'file_infected')),
      );
    });
  });

  group('services, history and cancel', () {
    test('listServices uses the PascalCase query names, a list for Status', () async {
      final adapter = _Adapter(200, {'items': <dynamic>[], 'page': 1, 'pageSize': 20, 'total': 0});
      await _api(adapter).listServices(statuses: ['SUBMITTED', 'IN_PROGRESS'], projectId: 'p1');
      expect(adapter.last.path, '/api/v1/services');
      expect(adapter.last.queryParameters, {
        'Status': ['SUBMITTED', 'IN_PROGRESS'],
        'ProjectId': 'p1',
        'Page': 1,
        'PageSize': 20,
      });
    });

    test('getService: GET /services/{id}', () async {
      final adapter = _Adapter(200, _service);
      await _api(adapter).getService('s1');
      expect([adapter.last.method, adapter.last.path], ['GET', '/api/v1/services/s1']);
    });

    test('serviceHistory and projectHistory parse the array and drop assignment rows', () async {
      final events = [
        {
          'id': 'e1',
          'kind': 'status',
          'occurredAt': '2026-12-21T10:00:00Z',
          'serviceId': 's1',
          'serviceReference': 'SRV-1',
          'transitionCode': 'T-01',
          'eventType': null,
          'fromStatus': null,
          'toStatus': 'SUBMITTED',
          'actorType': 'USER',
          'actorRole': 'CLIENT',
          'actorName': 'Sara',
          'reason': null,
          'freelancerId': null,
          'freelancerName': null,
          'assignmentType': null,
          'triggerEvent': null,
        },
        {'id': 'e2', 'kind': 'assignment', 'occurredAt': '2026-12-21T11:00:00Z', 'serviceId': 's1', 'serviceReference': 'SRV-1', 'actorType': 'USER'},
      ];
      final adapter = _Adapter(200, events);
      final api = _api(adapter);
      final one = await api.serviceHistory('s1');
      expect(adapter.last.path, '/api/v1/services/s1/history');
      expect(one, hasLength(1));
      await api.projectHistory('p1');
      expect(adapter.last.path, '/api/v1/projects/p1/history');
    });

    test('cancelService sends reason + version, linkedAction cancel only when asked, never unlink', () async {
      final adapter = _Adapter(200, _service);
      final api = _api(adapter);
      final s = await api.cancelService('s1', reason: ' changed my mind ', version: 'v1', idempotencyKey: 'k3');
      expect([adapter.last.method, adapter.last.path], ['POST', '/api/v1/services/s1/actions/cancel']);
      expect(adapter.last.data, {'version': 'v1', 'reason': 'changed my mind'});
      expect(adapter.last.headers['Idempotency-Key'], 'k3');
      expect(s.status, 'CANCELLED');

      await api.cancelService('s1', reason: 'r', cancelLinkedImplementations: true);
      expect((adapter.last.data as Map)['linkedAction'], 'cancel');
      expect(adapter.requests.any((r) => (r.data as Map?)?['linkedAction'] == 'unlink'), isFalse);
    });

    test('a 409 answer carries the code', () async {
      final adapter = _Adapter(409, {'code': 'cancel_not_allowed_after_work_started'});
      expect(
        () => _api(adapter).cancelService('s1', reason: 'r'),
        throwsA(isA<ApiException>()
            .having((e) => e.status, 'status', 409)
            .having((e) => e.code, 'code', 'cancel_not_allowed_after_work_started')),
      );
    });
  });

  group('catalog and lookups', () {
    test('catalogServices: GET /catalog/services; lookups: GET /lookups/{type}', () async {
      final adapter = _Adapter(200, <dynamic>[]);
      final api = _api(adapter);
      expect(await api.catalogServices(), isEmpty);
      expect(adapter.last.path, '/api/v1/catalog/services');
      await api.lookups(LookupTypes.spaceTypes);
      expect(adapter.last.path, '/api/v1/lookups/space-types');
    });
  });

  test('newIdempotencyKey is 32 hex characters and differs between calls', () {
    final a = newIdempotencyKey(Random(1));
    final b = newIdempotencyKey(Random(2));
    expect(a, matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(a, isNot(b));
  });
}
