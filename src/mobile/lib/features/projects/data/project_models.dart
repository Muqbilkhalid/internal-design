/// Typed models of the B2 project / service / file contract (`docs/api/openapi.json`, contract §11.5.8).
///
/// Parsing is tolerant: the API serializer may send numbers as JSON numbers or as strings (see the OpenAPI
/// `type: [number, string]` patterns), so [jsonNum] / [jsonInt] accept both.
///
/// Privacy rule (BR-28): the offered freelancer is hidden from the client until they accept. The API already
/// sends `currentFreelancer: null` while a service is PENDING_ACCEPTANCE; [ServiceSummary.fromJson] also drops it
/// in that status, and [TimelineEvent] does not model assignment rows or any freelancer field at all.
library;

double? jsonNum(Object? v) {
  if (v == null) return null;
  if (v is num) return v.toDouble();
  return double.tryParse(v.toString());
}

int? jsonInt(Object? v) {
  if (v == null) return null;
  if (v is num) return v.toInt();
  return int.tryParse(v.toString());
}

/// Case-insensitive compare of API codes. Verified in `src/api` (p5 M4 T2): statuses, purposes, reference kinds and
/// the timeline `kind` are upper-case (`STATUS`/`ASSIGNMENT`), but catalog `type` and `designRequirement` are
/// Pascal-case (`Design`, `Implementation`, `None`, `Required`, `Optional`).
bool sameCode(String? a, String b) => a != null && a.toUpperCase() == b.toUpperCase();

DateTime? _date(Object? v) => v == null ? null : DateTime.tryParse(v.toString());

DateTime _dateOr(Object? v) => _date(v) ?? DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);

List<T> _list<T>(Object? raw, T Function(Map<String, dynamic>) parse) => raw is List
    ? raw.whereType<Map<String, dynamic>>().map(parse).toList(growable: false)
    : const [];

// ---------------------------------------------------------------- enumerations (string values of the API)

/// `ProjectDetailDto.status` / `ProjectSummaryDto.status`.
abstract final class ProjectStatuses {
  static const String draft = 'DRAFT';
  static const String active = 'ACTIVE';
  static const String completed = 'COMPLETED';
  static const String cancelled = 'CANCELLED';
}

/// `ServiceSummaryDto.status` (SRS §4.1).
abstract final class ServiceStatuses {
  static const String draft = 'DRAFT';
  static const String submitted = 'SUBMITTED';
  static const String waitingForDesign = 'WAITING_FOR_DESIGN';
  static const String pendingAcceptance = 'PENDING_ACCEPTANCE';
  static const String pendingClientApproval = 'PENDING_CLIENT_APPROVAL';
  static const String inProgress = 'IN_PROGRESS';
  static const String awaitingClient = 'AWAITING_CLIENT';
  static const String delivered = 'DELIVERED';
  static const String revision = 'REVISION';
  static const String onHold = 'ON_HOLD';
  static const String completed = 'COMPLETED';
  static const String cancelled = 'CANCELLED';

  static const Set<String> all = {
    draft,
    submitted,
    waitingForDesign,
    pendingAcceptance,
    pendingClientApproval,
    inProgress,
    awaitingClient,
    delivered,
    revision,
    onHold,
    completed,
    cancelled,
  };

  static bool isFinal(String status) => status == completed || status == cancelled;
}

/// `ServiceSummaryDto.allowedActions` entries a client can see (the server computes the list per viewer).
abstract final class ServiceActions {
  static const String cancel = 'cancel';

  // B3 (p6 M4). The names are the ones `ServiceSummaryDto.allowedActions` carries.
  static const String reply = 'reply';
  static const String acceptDelivery = 'accept-delivery';
  static const String requestRevision = 'request-revision';
  static const String approveHandover = 'approve-handover';
  static const String declineHandover = 'decline-handover';
  static const String rate = 'rate';
}

/// `ReferenceDto.purpose` and the `purpose` field of `POST /files`.
abstract final class FilePurposes {
  static const String projectReference = 'PROJECT_REFERENCE';
  static const String clientDesign = 'CLIENT_DESIGN';
}

/// `ReferenceDto.kind`.
abstract final class ReferenceKinds {
  static const String file = 'FILE';
  static const String link = 'LINK';
}

/// `FileDto.scanStatus`.
abstract final class ScanStatuses {
  static const String pendingScan = 'PENDING_SCAN';
  static const String clean = 'CLEAN';
  static const String infected = 'INFECTED';
}

/// `CatalogServiceRefDto.type` / `PublicCatalogServiceDto.type`: the API sends `Design` / `Implementation`
/// (Pascal-case). Compare with [sameCode], never with `==`.
abstract final class CatalogTypes {
  static const String design = 'DESIGN';
  static const String implementation = 'IMPLEMENTATION';
}

/// `GET /lookups/{type}` path values (same as the web app).
abstract final class LookupTypes {
  static const String propertyTypes = 'property-types';
  static const String cities = 'cities';
  static const String spaceTypes = 'space-types';
  static const String styles = 'styles';
}

// ---------------------------------------------------------------- shared

/// `PagedResultOf*`: `{items, page, pageSize, total}`.
class PagedResult<T> {
  const PagedResult({
    required this.items,
    required this.page,
    required this.pageSize,
    required this.total,
  });

  factory PagedResult.fromJson(
    Map<String, dynamic> json,
    T Function(Map<String, dynamic>) parse,
  ) =>
      PagedResult(
        items: _list(json['items'], parse),
        page: jsonInt(json['page']) ?? 1,
        pageSize: jsonInt(json['pageSize']) ?? 0,
        total: jsonInt(json['total']) ?? 0,
      );

  final List<T> items;
  final int page;
  final int pageSize;
  final int total;

  bool get hasMore => page * pageSize < total;
}

/// `PublicLookupDto` (property types, cities, space types, styles).
class Lookup {
  const Lookup({
    required this.id,
    required this.code,
    required this.nameAr,
    required this.nameEn,
    required this.displayOrder,
  });

  factory Lookup.fromJson(Map<String, dynamic> json) => Lookup(
        id: json['id'] as String,
        code: json['code'] as String,
        nameAr: json['nameAr'] as String,
        nameEn: json['nameEn'] as String,
        displayOrder: jsonInt(json['displayOrder']) ?? 0,
      );

  final String id;
  final String code;
  final String nameAr;
  final String nameEn;
  final int displayOrder;

  String name(String languageCode) => languageCode == 'ar' ? nameAr : nameEn;
}

/// `PublicCatalogServiceDto` (the services a client can pick, `GET /catalog/services`).
class CatalogService {
  const CatalogService({
    required this.id,
    required this.code,
    required this.nameAr,
    required this.nameEn,
    required this.descriptionAr,
    required this.descriptionEn,
    required this.type,
    required this.designRequirement,
    required this.displayOrder,
  });

  factory CatalogService.fromJson(Map<String, dynamic> json) => CatalogService(
        id: json['id'] as String,
        code: json['code'] as String,
        nameAr: json['nameAr'] as String,
        nameEn: json['nameEn'] as String,
        descriptionAr: json['descriptionAr'] as String?,
        descriptionEn: json['descriptionEn'] as String?,
        type: json['type'] as String,
        designRequirement: json['designRequirement'] as String,
        displayOrder: jsonInt(json['displayOrder']) ?? 0,
      );

  final String id;
  final String code;
  final String nameAr;
  final String nameEn;
  final String? descriptionAr;
  final String? descriptionEn;

  /// [CatalogTypes].
  final String type;

  /// `NONE`, `OPTIONAL` or `REQUIRED` (an implementation that needs a design first).
  final String designRequirement;
  final int displayOrder;

  bool get isDesign => sameCode(type, CatalogTypes.design);
  bool get isImplementation => sameCode(type, CatalogTypes.implementation);

  /// An implementation that needs a design first (`Required`), or may use one (`Optional`).
  bool get requiresDesign => sameCode(designRequirement, 'REQUIRED');
  bool get designOptional => sameCode(designRequirement, 'OPTIONAL');

  String name(String languageCode) => languageCode == 'ar' ? nameAr : nameEn;
  String? description(String languageCode) => languageCode == 'ar' ? descriptionAr : descriptionEn;
}

/// `CatalogServiceRefDto`.
class CatalogServiceRef {
  const CatalogServiceRef({
    required this.id,
    required this.code,
    required this.nameAr,
    required this.nameEn,
    required this.type,
  });

  factory CatalogServiceRef.fromJson(Map<String, dynamic> json) => CatalogServiceRef(
        id: json['id'] as String,
        code: json['code'] as String,
        nameAr: json['nameAr'] as String,
        nameEn: json['nameEn'] as String,
        type: json['type'] as String,
      );

  final String id;
  final String code;
  final String nameAr;
  final String nameEn;
  final String type;

  bool get isDesign => sameCode(type, CatalogTypes.design);
  bool get isImplementation => sameCode(type, CatalogTypes.implementation);
  String name(String languageCode) => languageCode == 'ar' ? nameAr : nameEn;
}

/// `FreelancerRefDto`: only an id and a display name. Never present while the offer is pending (BR-28).
class FreelancerRef {
  const FreelancerRef({required this.id, required this.displayName});

  factory FreelancerRef.fromJson(Map<String, dynamic> json) =>
      FreelancerRef(id: json['id'] as String, displayName: json['displayName'] as String?);

  final String id;
  final String? displayName;
}

// ---------------------------------------------------------------- files and references

/// `FileDto` (`POST /files` answer and `GET /files/{id}`).
class FileInfo {
  const FileInfo({
    required this.id,
    required this.name,
    required this.contentType,
    required this.sizeBytes,
    required this.purpose,
    required this.scanStatus,
    required this.createdAt,
  });

  factory FileInfo.fromJson(Map<String, dynamic> json) => FileInfo(
        id: json['id'] as String,
        name: json['name'] as String,
        contentType: json['contentType'] as String,
        sizeBytes: jsonInt(json['sizeBytes']) ?? 0,
        purpose: json['purpose'] as String,
        scanStatus: json['scanStatus'] as String,
        createdAt: _dateOr(json['createdAt']),
      );

  final String id;
  final String name;
  final String contentType;
  final int sizeBytes;
  final String purpose;
  final String scanStatus;
  final DateTime createdAt;

  /// Only a clean file can be attached (422 `file_not_ready` otherwise).
  bool get isClean => scanStatus == ScanStatuses.clean;
}

/// `DownloadLinkDto` (`GET /files/{id}/url`): a short-lived signed URL.
class DownloadLink {
  const DownloadLink({required this.url, required this.expiresAt});

  factory DownloadLink.fromJson(Map<String, dynamic> json) =>
      DownloadLink(url: json['url'] as String, expiresAt: _dateOr(json['expiresAt']));

  final String url;
  final DateTime expiresAt;
}

/// `ReferenceDto`: a project reference or the client's own design (a file or an https link).
class ProjectReference {
  const ProjectReference({
    required this.id,
    required this.purpose,
    required this.serviceId,
    required this.kind,
    required this.fileId,
    required this.fileName,
    required this.url,
    required this.title,
    required this.note,
  });

  factory ProjectReference.fromJson(Map<String, dynamic> json) => ProjectReference(
        id: json['id'] as String,
        purpose: json['purpose'] as String,
        serviceId: json['serviceId'] as String?,
        kind: json['kind'] as String,
        fileId: json['fileId'] as String?,
        fileName: json['fileName'] as String?,
        url: json['url'] as String?,
        title: json['title'] as String?,
        note: json['note'] as String?,
      );

  final String id;
  final String purpose;

  /// Set for `CLIENT_DESIGN` references of one implementation service.
  final String? serviceId;
  final String kind;
  final String? fileId;
  final String? fileName;
  final String? url;
  final String? title;
  final String? note;

  bool get isLink => kind == ReferenceKinds.link || url != null;
  bool get isClientDesign => purpose == FilePurposes.clientDesign;
}

/// Body of `POST /projects/{id}/references` (`AddReferenceRequest`): a file id (uploaded with `POST /files`) or an
/// https link; `serviceId` + purpose CLIENT_DESIGN attaches the client's own design to an implementation service.
class ReferenceInput {
  const ReferenceInput({this.fileId, this.url, this.title, this.note, this.serviceId})
      : assert((fileId == null) != (url == null), 'exactly one of fileId / url');

  final String? fileId;
  final String? url;
  final String? title;
  final String? note;
  final String? serviceId;

  Map<String, dynamic> toJson() => {
        'fileId': fileId,
        'url': url,
        'title': title,
        'note': note,
        'serviceId': serviceId,
      };
}

// ---------------------------------------------------------------- project

/// `SpaceDto`.
class Space {
  const Space({
    required this.id,
    required this.spaceTypeId,
    required this.count,
    required this.areaM2,
    required this.notes,
  });

  factory Space.fromJson(Map<String, dynamic> json) => Space(
        id: json['id'] as String,
        spaceTypeId: json['spaceTypeId'] as String,
        count: jsonInt(json['count']) ?? 1,
        areaM2: jsonNum(json['areaM2']),
        notes: json['notes'] as String?,
      );

  final String id;
  final String spaceTypeId;
  final int count;
  final double? areaM2;
  final String? notes;
}

/// `SpaceRequest`.
class SpaceInput {
  const SpaceInput({required this.spaceTypeId, this.count = 1, this.areaM2, this.notes});

  final String spaceTypeId;
  final int count;
  final double? areaM2;
  final String? notes;

  Map<String, dynamic> toJson() => {
        'spaceTypeId': spaceTypeId,
        'count': count,
        'areaM2': areaM2,
        'notes': notes,
      };
}

/// `ProjectRequest` (`POST /projects`, `PUT /projects/{id}`; only `title` is required for a draft).
class ProjectInput {
  const ProjectInput({
    required this.title,
    this.propertyTypeId,
    this.cityId,
    this.district,
    this.addressText,
    this.locationLat,
    this.locationLng,
    this.totalAreaM2,
    this.floors,
    this.requirements,
    this.styleNotes,
    this.productNotes,
    this.budgetFromSar,
    this.budgetToSar,
    this.expectedCompletionDate,
    this.spaces = const [],
    this.styleIds = const [],
  });

  final String title;
  final String? propertyTypeId;
  final String? cityId;
  final String? district;
  final String? addressText;
  final double? locationLat;
  final double? locationLng;
  final double? totalAreaM2;
  final int? floors;
  final String? requirements;
  final String? styleNotes;
  final String? productNotes;
  final double? budgetFromSar;
  final double? budgetToSar;

  /// Sent as `yyyy-MM-dd` (OpenAPI `format: date`).
  final DateTime? expectedCompletionDate;
  final List<SpaceInput> spaces;
  final List<String> styleIds;

  Map<String, dynamic> toJson() => {
        'title': title.trim(),
        'propertyTypeId': propertyTypeId,
        'cityId': cityId,
        'district': district,
        'addressText': addressText,
        'locationLat': locationLat,
        'locationLng': locationLng,
        'totalAreaM2': totalAreaM2,
        'floors': floors,
        'requirements': requirements,
        'styleNotes': styleNotes,
        'productNotes': productNotes,
        'budgetFromSar': budgetFromSar,
        'budgetToSar': budgetToSar,
        'expectedCompletionDate': expectedCompletionDate == null ? null : formatDateOnly(expectedCompletionDate!),
        'spaces': spaces.map((s) => s.toJson()).toList(),
        'styleIds': styleIds,
      };
}

String formatDateOnly(DateTime d) =>
    '${d.year.toString().padLeft(4, '0')}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

/// `ProjectSummaryDto` (list rows).
class ProjectSummary {
  const ProjectSummary({
    required this.id,
    required this.reference,
    required this.title,
    required this.status,
    required this.cityId,
    required this.cityNameAr,
    required this.cityNameEn,
    required this.serviceCount,
    required this.submittedAt,
    required this.createdAt,
    required this.updatedAt,
    this.unreadMessages = 0,
    this.lastMessageAt,
    this.lastMessagePreview,
  });

  factory ProjectSummary.fromJson(Map<String, dynamic> json) => ProjectSummary(
        // p7 M2 (contract G2): chat fields of the list rows. Absent in older answers = no unread, no message.
        unreadMessages: jsonInt(json['unreadMessages']) ?? 0,
        lastMessageAt: _date(json['lastMessageAt']),
        lastMessagePreview: json['lastMessagePreview'] as String?,
        id: json['id'] as String,
        reference: json['reference'] as String,
        title: json['title'] as String,
        status: json['status'] as String,
        cityId: json['cityId'] as String?,
        cityNameAr: json['cityNameAr'] as String?,
        cityNameEn: json['cityNameEn'] as String?,
        serviceCount: jsonInt(json['serviceCount']) ?? 0,
        submittedAt: _date(json['submittedAt']),
        createdAt: _dateOr(json['createdAt']),
        updatedAt: _dateOr(json['updatedAt']),
      );

  final String id;
  final String reference;
  final String title;
  final String status;
  final String? cityId;
  final String? cityNameAr;
  final String? cityNameEn;
  final int serviceCount;
  final DateTime? submittedAt;
  final DateTime createdAt;
  final DateTime updatedAt;

  /// `unreadMessages` / `lastMessageAt` / `lastMessagePreview` (first 80 characters, "📎" for files only, empty when
  /// hidden, null without chat access).
  final int unreadMessages;
  final DateTime? lastMessageAt;
  final String? lastMessagePreview;

  bool get isDraft => status == ProjectStatuses.draft;
  bool get hasUnread => unreadMessages > 0;
  String? cityName(String languageCode) => languageCode == 'ar' ? cityNameAr : cityNameEn;
}

/// `ProjectDetailDto`.
class ProjectDetail {
  const ProjectDetail({
    required this.id,
    required this.reference,
    required this.title,
    required this.status,
    required this.propertyTypeId,
    required this.cityId,
    required this.cityNameAr,
    required this.cityNameEn,
    required this.district,
    required this.addressText,
    required this.locationLat,
    required this.locationLng,
    required this.totalAreaM2,
    required this.floors,
    required this.requirements,
    required this.styleNotes,
    required this.productNotes,
    required this.budgetFromSar,
    required this.budgetToSar,
    required this.expectedCompletionDate,
    required this.spaces,
    required this.styleIds,
    required this.services,
    required this.references,
    required this.canEdit,
    required this.submittedAt,
    required this.createdAt,
    required this.updatedAt,
    required this.version,
  });

  factory ProjectDetail.fromJson(Map<String, dynamic> json) => ProjectDetail(
        id: json['id'] as String,
        reference: json['reference'] as String,
        title: json['title'] as String,
        status: json['status'] as String,
        propertyTypeId: json['propertyTypeId'] as String?,
        cityId: json['cityId'] as String?,
        cityNameAr: json['cityNameAr'] as String?,
        cityNameEn: json['cityNameEn'] as String?,
        district: json['district'] as String?,
        addressText: json['addressText'] as String?,
        locationLat: jsonNum(json['locationLat']),
        locationLng: jsonNum(json['locationLng']),
        totalAreaM2: jsonNum(json['totalAreaM2']),
        floors: jsonInt(json['floors']),
        requirements: json['requirements'] as String?,
        styleNotes: json['styleNotes'] as String?,
        productNotes: json['productNotes'] as String?,
        budgetFromSar: jsonNum(json['budgetFromSar']),
        budgetToSar: jsonNum(json['budgetToSar']),
        expectedCompletionDate: _date(json['expectedCompletionDate']),
        spaces: _list(json['spaces'], Space.fromJson),
        styleIds: (json['styleIds'] as List?)?.map((e) => e.toString()).toList(growable: false) ?? const [],
        services: _list(json['services'], ServiceSummary.fromJson),
        references: _list(json['references'], ProjectReference.fromJson),
        canEdit: json['canEdit'] as bool? ?? false,
        submittedAt: _date(json['submittedAt']),
        createdAt: _dateOr(json['createdAt']),
        updatedAt: _dateOr(json['updatedAt']),
        version: json['version'] as String,
      );

  final String id;
  final String reference;
  final String title;
  final String status;
  final String? propertyTypeId;
  final String? cityId;
  final String? cityNameAr;
  final String? cityNameEn;
  final String? district;
  final String? addressText;
  final double? locationLat;
  final double? locationLng;
  final double? totalAreaM2;
  final int? floors;
  final String? requirements;
  final String? styleNotes;
  final String? productNotes;
  final double? budgetFromSar;
  final double? budgetToSar;
  final DateTime? expectedCompletionDate;
  final List<Space> spaces;
  final List<String> styleIds;
  final List<ServiceSummary> services;
  final List<ProjectReference> references;

  /// Server rule (draft, or ACTIVE where editing is allowed): the app only mirrors it.
  final bool canEdit;
  final DateTime? submittedAt;
  final DateTime createdAt;
  final DateTime updatedAt;
  final String version;

  bool get isDraft => status == ProjectStatuses.draft;
  bool get isActive => status == ProjectStatuses.active;
  bool get isClosed => status == ProjectStatuses.completed || status == ProjectStatuses.cancelled;
  String? cityName(String languageCode) => languageCode == 'ar' ? cityNameAr : cityNameEn;

  /// The client's own designs for [serviceId].
  List<ProjectReference> ownDesignsOf(String serviceId) =>
      references.where((r) => r.isClientDesign && r.serviceId == serviceId).toList(growable: false);
}

// ---------------------------------------------------------------- services

/// `ServiceSummaryDto`: one service of a project (list row and detail).
class ServiceSummary {
  const ServiceSummary({
    required this.id,
    required this.reference,
    required this.projectId,
    required this.projectReference,
    required this.projectTitle,
    required this.cityId,
    required this.catalogService,
    required this.status,
    required this.isHandoverOffer,
    required this.linkedDesignServiceId,
    required this.currentFreelancer,
    required this.submittedAt,
    required this.updatedAt,
    required this.needsMyAction,
    required this.allowedActions,
    required this.note,
    required this.revisionsUsed,
    required this.revisionsAllowed,
    required this.version,
    this.offerSentAt,
    this.rated = false,
  });

  factory ServiceSummary.fromJson(Map<String, dynamic> json) {
    final status = json['status'] as String;
    final freelancer = json['currentFreelancer'];
    return ServiceSummary(
      id: json['id'] as String,
      reference: json['reference'] as String,
      projectId: json['projectId'] as String,
      projectReference: json['projectReference'] as String,
      projectTitle: json['projectTitle'] as String,
      cityId: json['cityId'] as String?,
      catalogService: CatalogServiceRef.fromJson(json['catalogService'] as Map<String, dynamic>),
      status: status,
      isHandoverOffer: json['isHandoverOffer'] as bool? ?? false,
      linkedDesignServiceId: json['linkedDesignServiceId'] as String?,
      // BR-28: never keep an offered freelancer's identity while the offer is pending.
      currentFreelancer: status == ServiceStatuses.pendingAcceptance || freelancer is! Map<String, dynamic>
          ? null
          : FreelancerRef.fromJson(freelancer),
      submittedAt: _date(json['submittedAt']),
      updatedAt: _dateOr(json['updatedAt']),
      needsMyAction: json['needsMyAction'] as bool? ?? false,
      allowedActions: (json['allowedActions'] as List?)?.map((e) => e.toString()).toList(growable: false) ?? const [],
      note: json['note'] as String?,
      revisionsUsed: jsonInt(json['revisionsUsed']) ?? 0,
      revisionsAllowed: jsonInt(json['revisionsAllowed']) ?? 3,
      version: json['version'] as String,
      offerSentAt: _date(json['offerSentAt']),
      rated: json['rated'] as bool? ?? false,
    );
  }

  /// `ServiceSummaryDto.rated` (P6M1-1): true once the client rated this service; the API then drops `rate` from
  /// `allowedActions` too.
  final bool rated;

  final String id;
  final String reference;
  final String projectId;
  final String projectReference;
  final String projectTitle;
  final String? cityId;
  final CatalogServiceRef catalogService;
  final String status;
  final bool isHandoverOffer;
  final String? linkedDesignServiceId;

  /// Null until the freelancer accepts (BR-28).
  final FreelancerRef? currentFreelancer;
  final DateTime? submittedAt;
  final DateTime updatedAt;
  final bool needsMyAction;

  /// Computed by the server for the signed-in client; the app never derives it from the status.
  final List<String> allowedActions;
  final String? note;
  final int revisionsUsed;
  final int revisionsAllowed;

  /// Optimistic-concurrency token sent back on actions (`409 status_changed` when stale).
  final String version;
  final DateTime? offerSentAt;

  bool get canCancel => allowedActions.contains(ServiceActions.cancel);
  bool get canReply => allowedActions.contains(ServiceActions.reply);
  bool get canAcceptDelivery => allowedActions.contains(ServiceActions.acceptDelivery);
  bool get canRequestRevision => allowedActions.contains(ServiceActions.requestRevision);
  bool get canReview => canAcceptDelivery || canRequestRevision;
  bool get canApproveHandover => allowedActions.contains(ServiceActions.approveHandover);
  bool get canDeclineHandover => allowedActions.contains(ServiceActions.declineHandover);

  /// The rating form shows only with `rate` and while `rated` is false.
  bool get canRate => allowedActions.contains(ServiceActions.rate) && !rated;

  /// Revisions still available; never below 0.
  int get revisionsLeft => revisionsAllowed > revisionsUsed ? revisionsAllowed - revisionsUsed : 0;

  /// The review is open but no revision can be asked for any more (the limit state).
  bool get revisionLimitReached => canAcceptDelivery && !canRequestRevision && revisionsLeft == 0;
  bool get isFinal => ServiceStatuses.isFinal(status);
  bool get isWaitingForDesign => status == ServiceStatuses.waitingForDesign;
  bool get isDraft => status == ServiceStatuses.draft;
}

/// Body of `POST /projects/{id}/services` (`AddServiceRequest`).
class AddServiceInput {
  const AddServiceInput({
    required this.catalogServiceId,
    this.note,
    this.linkedDesignServiceId,
    this.attachedDesignFileIds = const [],
  });

  final String catalogServiceId;
  final String? note;

  /// A non-cancelled design service of the same project (422 `design_link_invalid` otherwise).
  final String? linkedDesignServiceId;

  /// Files uploaded with purpose CLIENT_DESIGN.
  final List<String> attachedDesignFileIds;

  Map<String, dynamic> toJson() => {
        'catalogServiceId': catalogServiceId,
        'note': note,
        'linkedDesignServiceId': linkedDesignServiceId,
        'attachedDesignFileIds': attachedDesignFileIds,
      };
}

// ---------------------------------------------------------------- history / timeline

/// `TimelineEventDto` as the client sees it. Assignment rows (`kind == 'assignment'`) are skipped by
/// [TimelineEvent.parseList] and freelancer fields are not modelled (BR-28; the server hides them too).
class TimelineEvent {
  const TimelineEvent({
    required this.id,
    required this.occurredAt,
    required this.serviceId,
    required this.serviceReference,
    required this.transitionCode,
    required this.fromStatus,
    required this.toStatus,
    required this.actorType,
    required this.actorRole,
    required this.actorName,
    required this.reason,
  });

  factory TimelineEvent.fromJson(Map<String, dynamic> json) => TimelineEvent(
        id: json['id'] as String,
        occurredAt: _dateOr(json['occurredAt']),
        serviceId: json['serviceId'] as String,
        serviceReference: json['serviceReference'] as String,
        transitionCode: json['transitionCode'] as String?,
        fromStatus: json['fromStatus'] as String?,
        toStatus: json['toStatus'] as String?,
        actorType: json['actorType'] as String,
        actorRole: json['actorRole'] as String?,
        actorName: json['actorName'] as String?,
        reason: json['reason'] as String?,
      );

  /// A JSON array of `TimelineEventDto`, status rows only, as returned (oldest first or newest first: the screen sorts).
  static List<TimelineEvent> parseList(Object? raw) => raw is! List
      ? const []
      : raw
          .whereType<Map<String, dynamic>>()
          .where((e) => !sameCode(e['kind'] as String?, 'ASSIGNMENT'))
          .map(TimelineEvent.fromJson)
          .toList(growable: false);

  final String id;
  final DateTime occurredAt;
  final String serviceId;
  final String serviceReference;

  /// `T-01`... (null for rows that are not a transition).
  final String? transitionCode;

  /// Null on the first row: it means "from DRAFT" (contract §11.6 M-1); the UI shows "Submitted", never DRAFT.
  final String? fromStatus;
  final String? toStatus;
  final String actorType;
  final String? actorRole;
  final String? actorName;
  final String? reason;
}
