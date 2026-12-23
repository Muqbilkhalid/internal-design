import 'package:masar_client/features/projects/data/project_models.dart';

/// B3 DTOs a client reads (p6 M4). Shapes follow `docs/api/openapi.json`; integers may arrive as number or string
/// (`jsonInt`).

DateTime? _dt(Object? v) => v == null ? null : DateTime.tryParse(v.toString());

/// `DeliverableDto.kind` values.
abstract final class DeliverableKinds {
  static const String file = 'FILE';
  static const String link = 'LINK';
}

/// `DeliveryRoundDto.status` values the client UI reacts to (the API sends upper-case).
abstract final class RoundStatuses {
  static const String draft = 'DRAFT';
  static const String delivered = 'DELIVERED';
  static const String revisionRequested = 'REVISION_REQUESTED';
  static const String accepted = 'ACCEPTED';
}

/// `InfoRequestDto.status` values.
abstract final class InfoRequestStatuses {
  static const String open = 'OPEN';
  static const String answered = 'ANSWERED';
}

/// `DeliverableDto`: a file (opened through `GET /files/{fileId}/url`) or an https link.
class Deliverable {
  const Deliverable({
    required this.id,
    required this.kind,
    required this.fileId,
    required this.fileName,
    required this.url,
    required this.title,
    required this.note,
    required this.sortOrder,
  });

  factory Deliverable.fromJson(Map<String, dynamic> json) => Deliverable(
        id: json['id'] as String,
        kind: json['kind'] as String? ?? DeliverableKinds.file,
        fileId: json['fileId'] as String?,
        fileName: json['fileName'] as String?,
        url: json['url'] as String?,
        title: json['title'] as String? ?? '',
        note: json['note'] as String?,
        sortOrder: jsonInt(json['sortOrder']) ?? 0,
      );

  final String id;
  final String kind;
  final String? fileId;
  final String? fileName;
  final String? url;
  final String title;
  final String? note;
  final int sortOrder;

  bool get isLink => kind.toUpperCase() == DeliverableKinds.link;
  String get label => title.isNotEmpty ? title : (fileName ?? url ?? '');
}

/// `DeliveryRoundDto`: one submission and, once reviewed, the client's answer. The freelancer's id is read by the
/// API only for the freelancer; the app does not model it (BR-28 / BR-27).
class DeliveryRound {
  const DeliveryRound({
    required this.id,
    required this.roundNo,
    required this.status,
    required this.note,
    required this.deliveredAt,
    required this.reviewedAt,
    required this.revisionComment,
    required this.revisionNo,
    required this.deliverables,
  });

  factory DeliveryRound.fromJson(Map<String, dynamic> json) => DeliveryRound(
        id: json['id'] as String,
        roundNo: jsonInt(json['roundNo']) ?? 0,
        status: (json['status'] as String? ?? '').toUpperCase(),
        note: json['note'] as String?,
        deliveredAt: _dt(json['deliveredAt']),
        reviewedAt: _dt(json['reviewedAt']),
        revisionComment: json['revisionComment'] as String?,
        revisionNo: jsonInt(json['revisionNo']),
        deliverables: (json['deliverables'] as List?)
                ?.whereType<Map<String, dynamic>>()
                .map(Deliverable.fromJson)
                .toList(growable: false) ??
            const [],
      );

  /// Newest round first; drafts (the freelancer's work in progress) are never shown to the client.
  static List<DeliveryRound> parseList(Object? data) {
    final rounds = (data as List?)
            ?.whereType<Map<String, dynamic>>()
            .map(DeliveryRound.fromJson)
            .where((r) => r.status != RoundStatuses.draft)
            .toList() ??
        <DeliveryRound>[];
    rounds.sort((a, b) => b.roundNo.compareTo(a.roundNo));
    return rounds;
  }

  final String id;
  final int roundNo;
  final String status;
  final String? note;
  final DateTime? deliveredAt;
  final DateTime? reviewedAt;
  final String? revisionComment;
  final int? revisionNo;
  final List<Deliverable> deliverables;
}

/// `InfoRequestDto`: a question from the freelancer and the client's answer.
class InfoRequest {
  const InfoRequest({
    required this.id,
    required this.question,
    required this.askedAt,
    required this.status,
    required this.answer,
    required this.answeredAt,
  });

  factory InfoRequest.fromJson(Map<String, dynamic> json) => InfoRequest(
        id: json['id'] as String,
        question: json['question'] as String? ?? '',
        askedAt: _dt(json['askedAt']),
        status: (json['status'] as String? ?? '').toUpperCase(),
        answer: json['answer'] as String?,
        answeredAt: _dt(json['answeredAt']),
      );

  static List<InfoRequest> parseList(Object? data) =>
      (data as List?)?.whereType<Map<String, dynamic>>().map(InfoRequest.fromJson).toList(growable: false) ??
      const [];

  final String id;
  final String question;
  final DateTime? askedAt;
  final String status;
  final String? answer;
  final DateTime? answeredAt;

  bool get isOpen => answer == null && status != InfoRequestStatuses.answered;
}

/// `BatchApproveItemDto`: the result for one service of a batch approval.
class BatchApproveItem {
  const BatchApproveItem({required this.serviceId, required this.approved, required this.status, required this.errorCode});

  factory BatchApproveItem.fromJson(Map<String, dynamic> json) => BatchApproveItem(
        serviceId: json['serviceId'] as String,
        approved: json['approved'] as bool? ?? false,
        status: json['status'] as String?,
        errorCode: json['errorCode'] as String?,
      );

  final String serviceId;
  final bool approved;
  final String? status;
  final String? errorCode;
}

/// `BatchApproveResultDto`: one result per service; one failure does not stop the others.
class BatchApproveResult {
  const BatchApproveResult({required this.items, required this.approved, required this.failed});

  factory BatchApproveResult.fromJson(Map<String, dynamic> json) {
    final items = (json['items'] as List?)
            ?.whereType<Map<String, dynamic>>()
            .map(BatchApproveItem.fromJson)
            .toList(growable: false) ??
        const <BatchApproveItem>[];
    return BatchApproveResult(
      items: items,
      approved: jsonInt(json['approved']) ?? items.where((i) => i.approved).length,
      failed: jsonInt(json['failed']) ?? items.where((i) => !i.approved).length,
    );
  }

  final List<BatchApproveItem> items;
  final int approved;
  final int failed;
}

/// `RatingReceiptDto` (201 of `POST /services/{id}/rating`). The comment is never echoed back; ratings are
/// visible to admins only.
class RatingReceipt {
  const RatingReceipt({required this.serviceId, required this.stars, required this.createdAt});

  factory RatingReceipt.fromJson(Map<String, dynamic> json) => RatingReceipt(
        serviceId: json['serviceId'] as String,
        stars: jsonInt(json['stars']) ?? 0,
        createdAt: _dt(json['createdAt']),
      );

  final String serviceId;
  final int stars;
  final DateTime? createdAt;
}
