import 'dart:convert';

import 'package:dio/dio.dart';

enum ApiFailureKind { network, timeout, http, unknown }

/// Typed API error. Built from an RFC 9457 Problem Details body (`code`, `traceId`, field `errors` are API
/// extensions, architecture §11). Never put personal data in `toString`/logs.
class ApiException implements Exception {
  const ApiException({
    required this.kind,
    this.status,
    this.code,
    this.title,
    this.detail,
    this.traceId,
    this.fieldErrors = const {},
  });

  factory ApiException.fromDio(DioException e) {
    final response = e.response;
    if (response == null) {
      final isTimeout = e.type == DioExceptionType.connectionTimeout ||
          e.type == DioExceptionType.sendTimeout ||
          e.type == DioExceptionType.receiveTimeout;
      final isNetwork = e.type == DioExceptionType.connectionError;
      return ApiException(
        kind: isTimeout
            ? ApiFailureKind.timeout
            : (isNetwork ? ApiFailureKind.network : ApiFailureKind.unknown),
      );
    }
    final body = _asMap(response.data);
    return ApiException(
      kind: ApiFailureKind.http,
      status: response.statusCode,
      code: body?['code'] as String?,
      title: body?['title'] as String?,
      detail: body?['detail'] as String?,
      traceId: body?['traceId'] as String?,
      fieldErrors: _parseErrors(body?['errors']),
    );
  }

  final ApiFailureKind kind;
  final int? status;
  final String? code;
  final String? title;
  final String? detail;
  final String? traceId;
  final Map<String, List<String>> fieldErrors;

  bool get isConnectivity =>
      kind == ApiFailureKind.network || kind == ApiFailureKind.timeout;
  bool get isUnauthorized => status == 401;

  static Map<String, dynamic>? _asMap(Object? data) {
    if (data is Map<String, dynamic>) return data;
    if (data is String && data.isNotEmpty) {
      try {
        final decoded = jsonDecode(data);
        if (decoded is Map<String, dynamic>) return decoded;
      } on FormatException {
        return null;
      }
    }
    return null;
  }

  static Map<String, List<String>> _parseErrors(Object? raw) {
    if (raw is! Map) return const {};
    final result = <String, List<String>>{};
    raw.forEach((key, value) {
      if (value is List) {
        result[key.toString()] = value.map((e) => e.toString()).toList();
      }
    });
    return result;
  }

  @override
  String toString() =>
      'ApiException(kind: $kind, status: $status, code: $code, traceId: $traceId)';
}

/// Runs an API call and converts [DioException] into [ApiException].
Future<T> guardApi<T>(Future<T> Function() call) async {
  try {
    return await call();
  } on DioException catch (e) {
    throw ApiException.fromDio(e);
  }
}
