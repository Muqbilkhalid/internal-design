import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:masar_client/core/api/api_providers.dart';
import 'package:masar_client/features/dashboard/data/dashboard_models.dart';

/// `GET /dashboard/client` for the Home tab. Refreshed by pull to refresh and when the tab is opened again.
final clientDashboardProvider = FutureProvider.autoDispose<ClientDashboard>(
  (ref) => ref.read(dashboardApiProvider).client(),
);
