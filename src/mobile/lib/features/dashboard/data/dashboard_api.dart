import 'package:dio/dio.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';

/// `GET /dashboard/client` (p7 M2, `ClientDashboardDto`). Client role only (403 for others).
class DashboardApi {
  DashboardApi(this._dio);

  final Dio _dio;

  Future<ClientDashboard> client() => guardApi(() async {
        final response = await _dio.get<Map<String, dynamic>>('/api/v1/dashboard/client');
        return ClientDashboard.fromJson(response.data!);
      });
}
