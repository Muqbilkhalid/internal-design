import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/auth/auth_models.dart';
import 'package:masar_client/core/router/app_router.dart';
import 'package:masar_client/core/router/app_routes.dart';

Me _me(List<String> roles) => Me.fromJson({
      'id': '1',
      'fullName': 'Test Client',
      'email': 'c@example.com',
      'emailConfirmed': true,
      'preferredLanguage': 'ar',
      'status': 'ACTIVE',
      'roles': roles,
    });

void main() {
  test('only the Client role passes the gate', () {
    expect(_me(['Client']).isClient, isTrue);
    expect(_me(['Freelancer']).isClient, isFalse);
    expect(_me(['Admin']).isClient, isFalse);
  });

  test('redirect by auth state', () {
    expect(
      redirectForAuth(const AuthUnknown(), AppRoutes.home),
      AppRoutes.splash,
    );
    expect(
      redirectForAuth(const AuthSignedOut(), AppRoutes.home),
      AppRoutes.signIn,
    );
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.signIn), isNull);
    expect(
      redirectForAuth(AuthWrongRole(_me(['Admin'])), AppRoutes.home),
      AppRoutes.wrongRole,
    );
    expect(
      redirectForAuth(AuthSignedIn(_me(['Client'])), AppRoutes.signIn),
      AppRoutes.home,
    );
    expect(
      redirectForAuth(AuthSignedIn(_me(['Client'])), AppRoutes.projects),
      isNull,
    );
  });

  test('signed-out users may open the public account screens', () {
    for (final path in AppRoutes.publicRoutes) {
      expect(redirectForAuth(const AuthSignedOut(), path), isNull, reason: path);
    }
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.account), AppRoutes.signIn);
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.deleteAccount), AppRoutes.signIn);
    // p8 M7: the verify-email screen is opened before a session exists (after sign-up / a 403 email_not_verified).
    expect(AppRoutes.publicRoutes, contains(AppRoutes.verifyEmail));
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.verifyEmail), isNull);
  });

  test('signed out with an unverified email (refresh refused): everything goes to the code screen (p8 M7)', () {
    const state = AuthSignedOut(unverifiedEmail: 'n@example.com');
    expect(redirectForAuth(state, AppRoutes.home), AppRoutes.verifyEmail);
    expect(redirectForAuth(state, AppRoutes.signIn), AppRoutes.verifyEmail);
    expect(redirectForAuth(state, AppRoutes.verifyEmail), isNull);
    // Without an email: the current behaviour (sign-in).
    expect(redirectForAuth(const AuthSignedOut(), AppRoutes.home), AppRoutes.signIn);
  });

  test('signed-in users leave the auth screens; an unverified email goes to verification', () {
    final verified = AuthSignedIn(_me(['Client']));
    for (final path in [AppRoutes.signIn, AppRoutes.signUp, AppRoutes.signInMobile, AppRoutes.forgotPassword]) {
      expect(redirectForAuth(verified, path), AppRoutes.home, reason: path);
    }
    final unverified = AuthSignedIn(
      Me.fromJson({
        'id': '1',
        'fullName': 'New',
        'email': 'n@example.com',
        'emailConfirmed': false,
        'emailVerified': false,
        'preferredLanguage': 'AR',
        'status': 'ACTIVE',
        'roles': ['Client'],
      }),
    );
    expect(redirectForAuth(unverified, AppRoutes.signUp), AppRoutes.verifyEmail);
    expect(redirectForAuth(unverified, AppRoutes.verifyEmail), isNull);
    expect(redirectForAuth(unverified, AppRoutes.home), isNull, reason: '"Later" must not bounce back');
    expect(redirectForAuth(verified, AppRoutes.deleteAccount), isNull);
  });
}
