import 'dart:math';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/projects/data/project_models.dart';
import 'package:masar_client/features/projects/data/project_query.dart';

/// New `Idempotency-Key` value (random 128 bit, hex). Create one per user action and reuse it for a retry of the
/// same action only (a double tap or a lost answer must not create two services); create a new one for the next action.
String newIdempotencyKey([Random? random]) {
  final r = random ?? Random.secure();
  final bytes = List<int>.generate(16, (_) => r.nextInt(256));
  return bytes.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
}

/// Typed client of the B2 endpoints a client uses (contract §11.5.8). Paths and bodies follow
/// `docs/api/openapi.json`. Every call throws [ApiException].
class ProjectsApi {
  ProjectsApi(this._dio);

  final Dio _dio;

  static const String idempotencyHeader = 'Idempotency-Key';

  Options? _idem(String? key) => key == null ? null : Options(headers: {idempotencyHeader: key});

  // ------------------------------------------------------------ lookups and catalog (public, cached by screens)

  /// `GET /catalog/services`: the 16 active catalog services.
  Future<List<CatalogService>> catalogServices() => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/catalog/services');
        return (response.data ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(CatalogService.fromJson)
            .toList(growable: false);
      });

  /// `GET /lookups/{type}` with a [LookupTypes] value.
  Future<List<Lookup>> lookups(String type) => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/lookups/$type');
        return (response.data ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(Lookup.fromJson)
            .toList(growable: false);
      });

  // ------------------------------------------------------------ projects

  /// `GET /projects?status&q&page&pageSize` (the client sees their own projects, drafts included).
  Future<PagedResult<ProjectSummary>> listProjects({
    String? status,
    String? query,
    int page = 1,
    int pageSize = 20,
  }) =>
      guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>(
          '/api/v1/projects',
          queryParameters: {
            if (status != null) 'status': status,
            if (query != null && query.trim().isNotEmpty) 'q': query.trim(),
            'page': page,
            'pageSize': pageSize,
          },
        );
        return PagedResult.fromJson(response.data!, ProjectSummary.fromJson);
      });

  /// `GET /projects` with the p7 M2 filters (`Past`, `HasUnread`, `Q`, `Sort`, `Status`, paging). Rows carry
  /// `unreadMessages`, `lastMessageAt` and `lastMessagePreview`.
  Future<PagedResult<ProjectSummary>> searchProjects(
    ProjectQuery query, {
    int page = 1,
    int pageSize = 20,
  }) =>
      guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>(
          '/api/v1/projects',
          queryParameters: {...query.toQueryParameters(), 'Page': page, 'PageSize': pageSize},
        );
        return PagedResult.fromJson(response.data!, ProjectSummary.fromJson);
      });

  /// `GET /projects/{id}` (404 for someone else's project).
  Future<ProjectDetail> getProject(String id) => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/projects/$id');
        return ProjectDetail.fromJson(response.data!);
      });

  /// `POST /projects` (201): creates a DRAFT; only the title is required.
  Future<ProjectDetail> createProject(ProjectInput input) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>('/api/v1/projects', data: input.toJson());
        return ProjectDetail.fromJson(response.data!);
      });

  /// `PUT /projects/{id}`: full replace of the editable fields (409 `project_edit_locked`, 422 `project_closed`).
  Future<ProjectDetail> updateProject(String id, ProjectInput input) => guardApi(() async {
        final response = await _dio.put<Map<String, dynamic>>('/api/v1/projects/$id', data: input.toJson());
        return ProjectDetail.fromJson(response.data!);
      });

  /// `DELETE /projects/{id}` (204): drafts only (409 `project_not_draft`).
  Future<void> deleteProject(String id) => guardApi(() async {
        await _dio.delete<dynamic>('/api/v1/projects/$id');
      });

  /// `POST /projects/{id}/submit` (200): T-01/T-02 for every DRAFT service.
  Future<ProjectDetail> submitProject(String id, {String? idempotencyKey}) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/projects/$id/submit',
          options: _idem(idempotencyKey),
        );
        return ProjectDetail.fromJson(response.data!);
      });

  // ------------------------------------------------------------ services of a project

  /// `POST /projects/{id}/services` (201). On a DRAFT project the service waits for submit; on an ACTIVE project
  /// it is submitted at once (FR-27): show the confirmation dialog BEFORE calling.
  Future<ServiceSummary> addService(String projectId, AddServiceInput input, {String? idempotencyKey}) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/services',
          data: input.toJson(),
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `PUT /projects/{id}/services/{serviceId}`: note and design link of a DRAFT service.
  Future<ServiceSummary> updateService(
    String projectId,
    String serviceId, {
    String? note,
    String? linkedDesignServiceId,
  }) =>
      guardApi(() async {
        final response = await _dio.put<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/services/$serviceId',
          data: {'note': note, 'linkedDesignServiceId': linkedDesignServiceId},
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `DELETE /projects/{id}/services/{serviceId}` (204): removes a DRAFT service (409 `service_not_draft`).
  Future<void> removeService(String projectId, String serviceId) => guardApi(() async {
        await _dio.delete<dynamic>('/api/v1/projects/$projectId/services/$serviceId');
      });

  // ------------------------------------------------------------ references and the client's own design

  /// `POST /projects/{id}/references` (201): a file (uploaded first) or an https link.
  Future<ProjectReference> addReference(String projectId, ReferenceInput input) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/projects/$projectId/references',
          data: input.toJson(),
        );
        return ProjectReference.fromJson(response.data!);
      });

  /// `DELETE /projects/{id}/references/{referenceId}` (204).
  Future<void> removeReference(String projectId, String referenceId) => guardApi(() async {
        await _dio.delete<dynamic>('/api/v1/projects/$projectId/references/$referenceId');
      });

  // ------------------------------------------------------------ files

  /// `POST /files` (multipart `file` + `purpose`, 201). [purpose] is a [FilePurposes] value. The server scans the
  /// file before answering: 422 `file_type_not_allowed` / `file_too_large` / `file_infected`, 503 `scanner_unavailable`.
  Future<FileInfo> uploadFileBytes(
    Uint8List bytes, {
    required String fileName,
    required String purpose,
    String? contentType,
    void Function(int sent, int total)? onProgress,
  }) =>
      _upload(
        MultipartFile.fromBytes(
          bytes,
          filename: fileName,
          contentType: contentType == null ? null : DioMediaType.parse(contentType),
        ),
        purpose,
        onProgress,
      );

  /// Same as [uploadFileBytes], streaming from a file path (picked photos and documents).
  Future<FileInfo> uploadFilePath(
    String path, {
    required String fileName,
    required String purpose,
    String? contentType,
    void Function(int sent, int total)? onProgress,
  }) async =>
      _upload(
        await MultipartFile.fromFile(
          path,
          filename: fileName,
          contentType: contentType == null ? null : DioMediaType.parse(contentType),
        ),
        purpose,
        onProgress,
      );

  Future<FileInfo> _upload(MultipartFile file, String purpose, void Function(int, int)? onProgress) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/files',
          data: FormData.fromMap({'file': file, 'purpose': purpose}),
          onSendProgress: onProgress,
        );
        return FileInfo.fromJson(response.data!);
      });

  /// `GET /files/{id}`.
  Future<FileInfo> getFile(String id) => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/files/$id');
        return FileInfo.fromJson(response.data!);
      });

  /// `GET /files/{id}/url`: short-lived signed download URL.
  Future<DownloadLink> fileDownloadLink(String id) => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/files/$id/url');
        return DownloadLink.fromJson(response.data!);
      });

  // ------------------------------------------------------------ services (tracking)

  /// `GET /services?Status&ProjectId&Page&PageSize` (query names are PascalCase in the contract).
  Future<PagedResult<ServiceSummary>> listServices({
    List<String>? statuses,
    String? projectId,
    int page = 1,
    int pageSize = 20,
  }) =>
      guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>(
          '/api/v1/services',
          queryParameters: {
            if (statuses != null && statuses.isNotEmpty) 'Status': statuses,
            if (projectId != null) 'ProjectId': projectId,
            'Page': page,
            'PageSize': pageSize,
          },
        );
        return PagedResult.fromJson(response.data!, ServiceSummary.fromJson);
      });

  /// `GET /services/{id}`.
  Future<ServiceSummary> getService(String id) => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/services/$id');
        return ServiceSummary.fromJson(response.data!);
      });

  /// `GET /services/{id}/history`: status timeline of one service (client view, no assignment rows).
  Future<List<TimelineEvent>> serviceHistory(String id) => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/services/$id/history');
        return TimelineEvent.parseList(response.data);
      });

  /// `GET /projects/{id}/history`: status timeline of all the project's services.
  Future<List<TimelineEvent>> projectHistory(String id) => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/projects/$id/history');
        return TimelineEvent.parseList(response.data);
      });

  /// `POST /services/{id}/actions/cancel` (200): T-19, only before work starts (409
  /// `cancel_not_allowed_after_work_started`). The reason is required (400 `validation_failed`).
  ///
  /// A client only ever sends `linkedAction: "cancel"` (cancel the waiting implementations too). `unlink` is
  /// admin-only (T-22), so it is not available here. The flag is sent only when [cancelLinkedImplementations]
  /// is true; the server asks for it (400) when a design has waiting implementations.
  Future<ServiceSummary> cancelService(
    String id, {
    required String reason,
    String? version,
    bool cancelLinkedImplementations = false,
    String? idempotencyKey,
  }) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$id/actions/cancel',
          data: {
            'version': version,
            'reason': reason.trim(),
            if (cancelLinkedImplementations) 'linkedAction': 'cancel',
          },
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });
}
