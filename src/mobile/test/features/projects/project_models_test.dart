import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

Map<String, dynamic> _service({
  String status = 'IN_PROGRESS',
  Object? freelancer = const {'id': 'f1', 'displayName': 'Layla'},
}) =>
    {
      'id': 's1',
      'reference': 'SRV-0001',
      'projectId': 'p1',
      'projectReference': 'PRJ-0001',
      'projectTitle': 'Villa',
      'cityId': null,
      'catalogService': {'id': 'c1', 'code': 'D-01', 'nameAr': 'تصميم', 'nameEn': 'Design', 'type': 'DESIGN'},
      'status': status,
      'isHandoverOffer': false,
      'linkedDesignServiceId': null,
      'currentFreelancer': freelancer,
      'submittedAt': '2026-12-21T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
      'needsMyAction': false,
      'allowedActions': ['cancel'],
      'note': null,
      'revisionsUsed': '1', // numbers may arrive as strings
      'revisionsAllowed': 3,
      'version': 'v1',
    };

Map<String, dynamic> _project() => {
      'id': 'p1',
      'reference': 'PRJ-0001',
      'title': 'Villa',
      'status': 'ACTIVE',
      'propertyTypeId': null,
      'cityId': 'city1',
      'cityNameAr': 'الرياض',
      'cityNameEn': 'Riyadh',
      'district': null,
      'addressText': null,
      'locationLat': '24.7136',
      'locationLng': 46.6753,
      'totalAreaM2': 250,
      'floors': '2',
      'requirements': null,
      'styleNotes': null,
      'productNotes': null,
      'budgetFromSar': 100000,
      'budgetToSar': '150000.5',
      'expectedCompletionDate': '2027-03-01',
      'spaces': [
        {'id': 'sp1', 'spaceTypeId': 'st1', 'count': 2, 'areaM2': '30.5', 'notes': null},
      ],
      'styleIds': ['y1', 'y2'],
      'services': [_service()],
      'references': [
        {
          'id': 'r1',
          'purpose': 'PROJECT_REFERENCE',
          'serviceId': null,
          'kind': 'LINK',
          'fileId': null,
          'fileName': null,
          'url': 'https://example.com/a',
          'title': 'Inspiration',
          'note': null,
        },
        {
          'id': 'r2',
          'purpose': 'CLIENT_DESIGN',
          'serviceId': 's1',
          'kind': 'FILE',
          'fileId': 'f9',
          'fileName': 'plan.pdf',
          'url': null,
          'title': null,
          'note': null,
        },
      ],
      'canEdit': true,
      'submittedAt': null,
      'createdAt': '2026-12-20T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
      'version': 'pv1',
    };

void main() {
  group('ProjectDetail', () {
    test('parses numbers sent as numbers or strings, nested lists and dates', () {
      final p = ProjectDetail.fromJson(_project());
      expect(p.locationLat, 24.7136);
      expect(p.floors, 2);
      expect(p.budgetToSar, 150000.5);
      expect(p.totalAreaM2, 250);
      expect(p.expectedCompletionDate, DateTime.parse('2027-03-01'));
      expect(p.spaces.single.areaM2, 30.5);
      expect(p.styleIds, ['y1', 'y2']);
      expect(p.services.single.revisionsUsed, 1);
      expect(p.canEdit, isTrue);
      expect(p.isActive, isTrue);
      expect(p.cityName('ar'), 'الرياض');
      expect(p.cityName('en'), 'Riyadh');
    });

    test('references: link vs file, and the client design of one service', () {
      final p = ProjectDetail.fromJson(_project());
      expect(p.references.first.isLink, isTrue);
      expect(p.references.last.isLink, isFalse);
      expect(p.ownDesignsOf('s1').single.fileName, 'plan.pdf');
      expect(p.ownDesignsOf('other'), isEmpty);
    });
  });

  group('ProjectSummary and paging', () {
    test('PagedResult parses items and knows when there is more', () {
      final page = PagedResult.fromJson(
        {
          'items': [
            {
              'id': 'p1',
              'reference': 'PRJ-1',
              'title': 'Villa',
              'status': 'DRAFT',
              'cityId': null,
              'cityNameAr': null,
              'cityNameEn': null,
              'serviceCount': '2',
              'submittedAt': null,
              'createdAt': '2026-12-20T08:00:00Z',
              'updatedAt': '2026-12-20T08:00:00Z',
            },
          ],
          'page': 1,
          'pageSize': 1,
          'total': '3',
        },
        ProjectSummary.fromJson,
      );
      expect(page.items.single.serviceCount, 2);
      expect(page.items.single.isDraft, isTrue);
      expect(page.total, 3);
      expect(page.hasMore, isTrue);
    });
  });

  group('ServiceSummary', () {
    test('keeps an accepted freelancer', () {
      final s = ServiceSummary.fromJson(_service());
      expect(s.currentFreelancer?.displayName, 'Layla');
      expect(s.canCancel, isTrue);
      expect(s.revisionsAllowed, 3);
    });

    test('BR-28: an offered freelancer is never modelled while the offer is pending', () {
      final s = ServiceSummary.fromJson(_service(status: 'PENDING_ACCEPTANCE'));
      expect(s.currentFreelancer, isNull);
    });

    test('a null freelancer stays null', () {
      expect(ServiceSummary.fromJson(_service(status: 'SUBMITTED', freelancer: null)).currentFreelancer, isNull);
    });

    test('final statuses', () {
      expect(ServiceStatuses.isFinal('COMPLETED'), isTrue);
      expect(ServiceStatuses.isFinal('CANCELLED'), isTrue);
      expect(ServiceStatuses.isFinal('IN_PROGRESS'), isFalse);
      expect(ServiceStatuses.all, hasLength(12));
    });
  });

  group('TimelineEvent', () {
    Map<String, dynamic> event(String kind, {String? freelancerName}) => {
          'id': 'e-$kind',
          'kind': kind,
          'occurredAt': '2026-12-21T10:00:00Z',
          'serviceId': 's1',
          'serviceReference': 'SRV-0001',
          'transitionCode': 'T-01',
          'eventType': null,
          'fromStatus': null,
          'toStatus': 'SUBMITTED',
          'actorType': 'USER',
          'actorRole': 'CLIENT',
          'actorName': 'Sara',
          'reason': null,
          'freelancerId': freelancerName == null ? null : 'f1',
          'freelancerName': freelancerName,
          'assignmentType': null,
          'triggerEvent': null,
        };

    test('status rows are kept (first row has no fromStatus), assignment rows are dropped', () {
      final events = TimelineEvent.parseList([event('status'), event('assignment', freelancerName: 'Layla')]);
      expect(events, hasLength(1));
      expect(events.single.fromStatus, isNull);
      expect(events.single.toStatus, 'SUBMITTED');
      expect(events.single.transitionCode, 'T-01');
    });

    test('anything that is not a list gives an empty timeline', () {
      expect(TimelineEvent.parseList(null), isEmpty);
    });
  });

  group('requests', () {
    test('ProjectInput.toJson matches ProjectRequest field names and date format', () {
      final json = ProjectInput(
        title: '  Villa ',
        cityId: 'c1',
        totalAreaM2: 120.5,
        floors: 2,
        expectedCompletionDate: DateTime(2027, 3, 1),
        spaces: const [SpaceInput(spaceTypeId: 'st1', count: 2, areaM2: 20)],
        styleIds: const ['y1'],
      ).toJson();
      expect(json['title'], 'Villa');
      expect(json['cityId'], 'c1');
      expect(json['expectedCompletionDate'], '2027-03-01');
      expect(json['spaces'], [
        {'spaceTypeId': 'st1', 'count': 2, 'areaM2': 20.0, 'notes': null},
      ]);
      expect(json['styleIds'], ['y1']);
      expect(json.keys.toSet(), {
        'title', 'propertyTypeId', 'cityId', 'district', 'addressText', 'locationLat', 'locationLng',
        'totalAreaM2', 'floors', 'requirements', 'styleNotes', 'productNotes', 'budgetFromSar', 'budgetToSar',
        'expectedCompletionDate', 'spaces', 'styleIds', //
      });
    });

    test('AddServiceInput.toJson matches AddServiceRequest', () {
      expect(
        const AddServiceInput(catalogServiceId: 'c1', note: 'n', attachedDesignFileIds: ['f1']).toJson(),
        {
          'catalogServiceId': 'c1',
          'note': 'n',
          'linkedDesignServiceId': null,
          'attachedDesignFileIds': ['f1'],
        },
      );
    });

    test('ReferenceInput.toJson matches AddReferenceRequest', () {
      expect(const ReferenceInput(url: 'https://x.test', title: 't').toJson(), {
        'fileId': null,
        'url': 'https://x.test',
        'title': 't',
        'note': null,
        'serviceId': null,
      });
    });
  });

  group('API casing (verified in src/api, p5 M4 T2)', () {
    test('catalog type and designRequirement arrive Pascal-case and are compared case-insensitively', () {
      final impl = CatalogService.fromJson({
        'id': 'c1',
        'code': 'I-02',
        'nameAr': 'أ',
        'nameEn': 'A',
        'descriptionAr': null,
        'descriptionEn': null,
        'type': 'Implementation',
        'designRequirement': 'Optional',
        'displayOrder': 3,
      });
      expect(impl.isImplementation, isTrue);
      expect(impl.isDesign, isFalse);
      expect(impl.designOptional, isTrue);
      expect(impl.requiresDesign, isFalse);
      final design = CatalogService.fromJson({
        'id': 'c2',
        'code': 'D-01',
        'nameAr': 'أ',
        'nameEn': 'A',
        'descriptionAr': null,
        'descriptionEn': null,
        'type': 'Design',
        'designRequirement': 'None',
        'displayOrder': 1,
      });
      expect(design.isDesign, isTrue);
      // Upper-case also matches, so older fixtures and a future change of casing keep working.
      expect(CatalogServiceRef.fromJson(_service()['catalogService'] as Map<String, dynamic>).isDesign, isTrue);
    });

    test('the timeline kind is upper-case STATUS / ASSIGNMENT', () {
      Map<String, dynamic> row(String kind) => {
            'id': kind,
            'kind': kind,
            'occurredAt': '2026-12-21T10:00:00Z',
            'serviceId': 's1',
            'serviceReference': 'SRV-1',
            'transitionCode': null,
            'fromStatus': null,
            'toStatus': 'SUBMITTED',
            'actorType': 'USER',
            'actorRole': null,
            'actorName': null,
            'reason': null,
          };
      expect(TimelineEvent.parseList([row('STATUS'), row('ASSIGNMENT')]).map((e) => e.id), ['STATUS']);
    });
  });

  group('catalog and files', () {
    test('CatalogService picks the language and knows design / implementation', () {
      final c = CatalogService.fromJson({
        'id': 'c1',
        'code': 'I-01',
        'nameAr': 'تنفيذ',
        'nameEn': 'Implementation',
        'descriptionAr': null,
        'descriptionEn': 'Build it',
        'type': 'IMPLEMENTATION',
        'designRequirement': 'REQUIRED',
        'displayOrder': '4',
      });
      expect(c.isImplementation, isTrue);
      expect(c.requiresDesign, isTrue);
      expect(c.name('ar'), 'تنفيذ');
      expect(c.description('en'), 'Build it');
      expect(c.description('ar'), isNull);
      expect(c.displayOrder, 4);
    });

    test('FileInfo parses sizeBytes and the scan status', () {
      final f = FileInfo.fromJson({
        'id': 'f1',
        'name': 'a.png',
        'contentType': 'image/png',
        'sizeBytes': '2048',
        'purpose': 'PROJECT_REFERENCE',
        'scanStatus': 'CLEAN',
        'createdAt': '2026-12-21T10:00:00Z',
      });
      expect(f.sizeBytes, 2048);
      expect(f.isClean, isTrue);
    });

    test('formatDateOnly pads', () => expect(formatDateOnly(DateTime(2027, 1, 5)), '2027-01-05'));
  });
}
