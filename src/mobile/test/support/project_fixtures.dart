import 'package:masar_client/features/projects/data/project_models.dart';

/// JSON like the API sends it (openapi `ServiceSummaryDto`), so tests also exercise the parsing.
Map<String, dynamic> serviceJson({
  String id = 's1',
  String status = 'SUBMITTED',
  String catalogId = 'c-design',
  String catalogType = 'Design', // the API sends Pascal-case (verified in src/api)
  String name = 'Interior design',
  Map<String, dynamic>? freelancer,
  List<String> allowedActions = const ['cancel'],
  String? linkedDesignServiceId,
  bool handover = false,
  String projectId = 'p1',
  String? note,
  int revisionsUsed = 1,
  bool rated = false,
}) =>
    {
      'id': id,
      'reference': 'SRV-$id',
      'projectId': projectId,
      'projectReference': 'PRJ-1',
      'projectTitle': 'Villa Riyadh',
      'cityId': null,
      'catalogService': {'id': catalogId, 'code': 'D-01', 'nameAr': 'تصميم داخلي', 'nameEn': name, 'type': catalogType},
      'status': status,
      'isHandoverOffer': handover,
      'linkedDesignServiceId': linkedDesignServiceId,
      'currentFreelancer': freelancer,
      'submittedAt': '2026-12-21T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
      'needsMyAction': false,
      'allowedActions': allowedActions,
      'note': note,
      'revisionsUsed': revisionsUsed,
      'revisionsAllowed': 3,
      'version': 'v1',
      'rated': rated,
    };

ServiceSummary testService({
  String id = 's1',
  String status = 'SUBMITTED',
  String catalogId = 'c-design',
  String catalogType = 'Design',
  String name = 'Interior design',
  Map<String, dynamic>? freelancer,
  List<String> allowedActions = const ['cancel'],
  String? linkedDesignServiceId,
  bool handover = false,
  int revisionsUsed = 1,
  bool rated = false,
}) =>
    ServiceSummary.fromJson(serviceJson(
      revisionsUsed: revisionsUsed,
      rated: rated,
      id: id,
      status: status,
      catalogId: catalogId,
      catalogType: catalogType,
      name: name,
      freelancer: freelancer,
      allowedActions: allowedActions,
      linkedDesignServiceId: linkedDesignServiceId,
      handover: handover,
    ));

Map<String, dynamic> projectJson({
  String id = 'p1',
  String status = 'ACTIVE',
  String title = 'Villa Riyadh',
  List<Map<String, dynamic>> services = const [],
  List<Map<String, dynamic>> references = const [],
  bool canEdit = true,
}) =>
    {
      'id': id,
      'reference': 'PRJ-1',
      'title': title,
      'status': status,
      'propertyTypeId': 'pt1',
      'cityId': 'city1',
      'cityNameAr': 'الرياض',
      'cityNameEn': 'Riyadh',
      'district': 'Olaya',
      'addressText': null,
      'locationLat': null,
      'locationLng': null,
      'totalAreaM2': 250,
      'floors': 2,
      'requirements': 'Modern living room',
      'styleNotes': null,
      'productNotes': null,
      'budgetFromSar': 100000,
      'budgetToSar': 150000,
      'expectedCompletionDate': '2027-03-01',
      'spaces': [
        {'id': 'sp1', 'spaceTypeId': 'st1', 'count': 2, 'areaM2': 30, 'notes': null},
      ],
      'styleIds': ['y1'],
      'services': services,
      'references': references,
      'canEdit': canEdit,
      'submittedAt': status == 'DRAFT' ? null : '2026-12-21T08:00:00Z',
      'createdAt': '2026-12-20T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
      'version': 'pv1',
    };

ProjectDetail testProject({
  String id = 'p1',
  String status = 'ACTIVE',
  String title = 'Villa Riyadh',
  List<Map<String, dynamic>> services = const [],
  List<Map<String, dynamic>> references = const [],
}) =>
    ProjectDetail.fromJson(projectJson(id: id, status: status, title: title, services: services, references: references));

ProjectSummary testSummary({String id = 'p1', String title = 'Villa Riyadh', String status = 'ACTIVE', int services = 2}) =>
    ProjectSummary.fromJson({
      'id': id,
      'reference': 'PRJ-$id',
      'title': title,
      'status': status,
      'cityId': 'city1',
      'cityNameAr': 'الرياض',
      'cityNameEn': 'Riyadh',
      'serviceCount': services,
      'submittedAt': null,
      'createdAt': '2026-12-20T08:00:00Z',
      'updatedAt': '2026-12-21T09:00:00Z',
    });

PagedResult<ProjectSummary> pageOf(List<ProjectSummary> items, {int total = -1}) =>
    PagedResult(items: items, page: 1, pageSize: 20, total: total < 0 ? items.length : total);

CatalogService testCatalog({
  String id = 'c-design',
  String code = 'D-01',
  String type = 'Design',
  String requirement = 'None',
  String name = 'Interior design',
  int order = 1,
}) =>
    CatalogService.fromJson({
      'id': id,
      'code': code,
      'nameAr': 'خدمة $code',
      'nameEn': name,
      'descriptionAr': null,
      'descriptionEn': null,
      'type': type,
      'designRequirement': requirement,
      'displayOrder': order,
    });

List<CatalogService> testCatalogList() => [
      testCatalog(),
      testCatalog(id: 'c-impl', code: 'I-01', type: 'Implementation', requirement: 'Required', name: 'Fit-out', order: 2),
      testCatalog(id: 'c-impl2', code: 'I-02', type: 'Implementation', requirement: 'Optional', name: 'Furniture', order: 3),
    ];

Lookup testLookup(String id, String en, {String? ar}) => Lookup.fromJson({
      'id': id,
      'code': id,
      'nameAr': ar ?? en,
      'nameEn': en,
      'displayOrder': 1,
    });

FileInfo testFile({String id = 'f1', String name = 'plan.pdf', String purpose = 'PROJECT_REFERENCE'}) => FileInfo.fromJson({
      'id': id,
      'name': name,
      'contentType': 'application/pdf',
      'sizeBytes': 100,
      'purpose': purpose,
      'scanStatus': 'CLEAN',
      'createdAt': '2026-12-21T10:00:00Z',
    });

ProjectReference testReferenceLink({String id = 'r1', String url = 'https://example.com/a'}) => ProjectReference.fromJson({
      'id': id,
      'purpose': 'GENERAL',
      'serviceId': null,
      'kind': 'LINK',
      'fileId': null,
      'fileName': null,
      'url': url,
      'title': null,
      'note': null,
    });

ProjectReference testReferenceFile({String id = 'r2', String fileId = 'f1', String name = 'plan.pdf'}) =>
    ProjectReference.fromJson({
      'id': id,
      'purpose': 'GENERAL',
      'serviceId': null,
      'kind': 'FILE',
      'fileId': fileId,
      'fileName': name,
      'url': null,
      'title': name,
      'note': null,
    });
