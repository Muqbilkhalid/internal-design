import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/delivery/data/delivery_models.dart';
import 'package:masar_client/features/projects/data/project_models.dart';

/// Typed client of the B3 endpoints a client uses (p6 M4): answer a question, read deliveries, accept or ask for
/// changes, approve or decline a hand-over (one or a batch) and rate. Paths and bodies follow
/// `docs/api/openapi.json`. Every call throws [ApiException].
///
/// Freelancer-only B3 endpoints (`ask`, `deliverables`, `deliver`, `accept`/`decline`) are not in the client app.
class DeliveryApi {
  DeliveryApi(this._dio);

  final Dio _dio;

  static const String idempotencyHeader = 'Idempotency-Key';

  Options? _idem(String? key) => key == null ? null : Options(headers: {idempotencyHeader: key});

  /// `GET /services/{id}/info-requests`: the freelancer's questions and the client's answers.
  Future<List<InfoRequest>> infoRequests(String serviceId) => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/services/$serviceId/info-requests');
        return InfoRequest.parseList(response.data);
      });

  /// `POST /services/{id}/actions/reply` (T-12, AWAITING_CLIENT -> back to work). `ReplyRequest`: `text` 1-5000
  /// characters and `version`. 200 `ServiceSummaryDto`; 409 `service_not_awaiting_client`, `status_changed`.
  Future<ServiceSummary> reply(String serviceId, {required String text, String? version, String? idempotencyKey}) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/actions/reply',
          data: {'text': text.trim(), 'version': version},
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `GET /services/{id}/deliveries`: the rounds with their deliverables. Drafts are dropped, newest round first.
  Future<List<DeliveryRound>> deliveries(String serviceId) => guardApi(() async {
        final response = await _dio.get<List<dynamic>>('/api/v1/services/$serviceId/deliveries');
        return DeliveryRound.parseList(response.data);
      });

  /// `POST /services/{id}/actions/accept-delivery` (T-16). `ServiceActionRequest` with `version` only. 200
  /// `ServiceSummaryDto`; 409 `service_not_delivered`, `status_changed`.
  Future<ServiceSummary> acceptDelivery(String serviceId, {String? version, String? idempotencyKey}) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/actions/accept-delivery',
          data: {'version': version},
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `POST /services/{id}/actions/request-revision` (T-14). `ServiceActionRequest`: `reason` 10-1000 characters
  /// and `version`. 409 `revision_limit_reached`, `service_not_delivered`, `status_changed`.
  Future<ServiceSummary> requestRevision(
    String serviceId, {
    required String reason,
    String? version,
    String? idempotencyKey,
  }) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/actions/request-revision',
          data: {'version': version, 'reason': reason.trim()},
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `POST /services/{id}/actions/approve-handover` (T-09): the client's second acceptance.
  Future<ServiceSummary> approveHandover(String serviceId, {String? version, String? idempotencyKey}) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/actions/approve-handover',
          data: {'version': version},
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `POST /services/{id}/actions/decline-handover` (T-10). `reason` 10-1000 characters (required).
  Future<ServiceSummary> declineHandover(
    String serviceId, {
    required String reason,
    String? version,
    String? idempotencyKey,
  }) =>
      guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/actions/decline-handover',
          data: {'version': version, 'reason': reason.trim()},
          options: _idem(idempotencyKey),
        );
        return ServiceSummary.fromJson(response.data!);
      });

  /// `POST /client/handovers/approve` (max 50 ids): approves several services at once. The answer has one item per
  /// service; a failed item does not stop the others.
  Future<BatchApproveResult> approveHandovers(List<String> serviceIds) => guardApi(() async {
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/client/handovers/approve',
          data: {'serviceIds': serviceIds},
        );
        return BatchApproveResult.fromJson(response.data!);
      });

  /// `POST /services/{id}/rating` (201, `RatingReceiptDto`). `RateRequest`: `stars` 1-5 and an optional `comment`
  /// (max 2000). Once only: 409 `already_rated`; 409 `service_not_completed`.
  Future<RatingReceipt> rate(String serviceId, {required int stars, String? comment}) => guardApi(() async {
        final text = comment?.trim() ?? '';
        final response = await _dio.post<Map<String, dynamic>>(
          '/api/v1/services/$serviceId/rating',
          data: {'stars': stars, 'comment': text.isEmpty ? null : text},
        );
        return RatingReceipt.fromJson(response.data!);
      });
}
