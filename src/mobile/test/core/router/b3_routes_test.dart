import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/router/app_router.dart';
import 'package:masar_client/core/router/app_routes.dart';

void main() {
  test('the hand-over route is a child of the project (so the tab bar stays)', () {
    expect(AppRoutes.projectHandover('p1'), '/projects/p1/handover');
    expect(AppRoutes.projectHandover('p1'), startsWith(AppRoutes.projectDetail('p1')));
  });

  test('a signed-out user is sent to sign-in from the hand-over route', () {
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.projectHandover('p1')), AppRoutes.signIn);
  });
}
