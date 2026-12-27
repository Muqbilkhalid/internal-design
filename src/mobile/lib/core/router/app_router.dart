import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:masar_client/core/auth/auth_controller.dart';
import 'package:masar_client/core/router/app_routes.dart';
import 'package:masar_client/features/account/presentation/account_page.dart';
import 'package:masar_client/features/account/presentation/delete_account_page.dart';
import 'package:masar_client/features/auth/presentation/forgot_password_page.dart';
import 'package:masar_client/features/auth/presentation/otp_sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/sign_in_page.dart';
import 'package:masar_client/features/auth/presentation/sign_up_page.dart';
import 'package:masar_client/features/auth/presentation/verify_email_page.dart';
import 'package:masar_client/features/auth/presentation/splash_page.dart';
import 'package:masar_client/features/auth/presentation/wrong_role_page.dart';
import 'package:masar_client/features/delivery/presentation/handover_page.dart';
import 'package:masar_client/features/home/presentation/home_page.dart';
import 'package:masar_client/features/onboarding/application/onboarding_controller.dart';
import 'package:masar_client/features/onboarding/presentation/onboarding_page.dart';
import 'package:masar_client/features/projects/presentation/add_service_page.dart';
import 'package:masar_client/features/projects/presentation/project_detail_page.dart';
import 'package:masar_client/features/projects/presentation/project_wizard_page.dart';
import 'package:masar_client/features/projects/presentation/projects_list_page.dart';
import 'package:masar_client/features/projects/presentation/service_detail_page.dart';
import 'package:masar_client/features/chat/presentation/chat_page.dart';
import 'package:masar_client/features/chat/presentation/messages_page.dart';
import 'package:masar_client/features/notifications/presentation/notifications_page.dart';
import 'package:masar_client/features/notifications/presentation/preferences_page.dart';
import 'package:masar_client/features/shell/presentation/shell_scaffold.dart';

/// Notifies go_router to re-run `redirect` when the auth state changes.
class _AuthRefresh extends ChangeNotifier {
  void notify() => notifyListeners();
}

/// Redirect by auth state: unknown -> splash, signedOut -> sign-in, wrongRole -> its screen,
/// signedIn -> home (leaving the auth screens).
///
/// CM-01: while [onboardingDone] is false, a signed-out user is sent to the onboarding screen; once it is true
/// the onboarding route is closed (back to sign-in). Signed-in users never see it.
String? redirectForAuth(AuthState auth, String location, {bool onboardingDone = true}) {
  switch (auth) {
    case AuthUnknown():
      return location == AppRoutes.splash ? null : AppRoutes.splash;
    case AuthSignedOut(:final unverifiedEmail):
      // p8 M7: the refresh was refused because the email is not verified -> the code screen.
      if (unverifiedEmail != null) {
        return location == AppRoutes.verifyEmail ? null : AppRoutes.verifyEmail;
      }
      if (!onboardingDone) {
        return location == AppRoutes.onboarding ? null : AppRoutes.onboarding;
      }
      if (location == AppRoutes.onboarding) return AppRoutes.signIn;
      return AppRoutes.publicRoutes.contains(location) ? null : AppRoutes.signIn;
    case AuthWrongRole():
      return location == AppRoutes.wrongRole ? null : AppRoutes.wrongRole;
    case AuthSignedIn(:final me):
      const authScreens = {
        AppRoutes.splash,
        AppRoutes.onboarding,
        AppRoutes.signIn,
        AppRoutes.signUp,
        AppRoutes.signInMobile,
        AppRoutes.forgotPassword,
        AppRoutes.wrongRole,
      };
      if (authScreens.contains(location)) {
        // A fresh email account must confirm its email first (the page has a "Later" button).
        return me.needsEmailVerification ? AppRoutes.verifyEmail : AppRoutes.home;
      }
      return null;
  }
}

final appRouterProvider = Provider<GoRouter>((ref) {
  final refresh = _AuthRefresh();
  ref.listen<AuthState>(authControllerProvider, (_, __) => refresh.notify());
  ref.listen<bool>(onboardingDoneProvider, (_, __) => refresh.notify());

  final router = GoRouter(
    initialLocation: AppRoutes.splash,
    refreshListenable: refresh,
    redirect: (context, state) => redirectForAuth(
      ref.read(authControllerProvider),
      state.uri.path,
      onboardingDone: ref.read(onboardingDoneProvider),
    ),
    routes: [
      GoRoute(
        path: AppRoutes.splash,
        builder: (context, state) => const SplashPage(),
      ),
      GoRoute(
        path: AppRoutes.onboarding,
        builder: (context, state) => const OnboardingPage(),
      ),
      GoRoute(
        path: AppRoutes.signIn,
        builder: (context, state) => const SignInPage(),
      ),
      GoRoute(
        path: AppRoutes.signUp,
        builder: (context, state) => const SignUpPage(),
      ),
      GoRoute(
        path: AppRoutes.signInMobile,
        builder: (context, state) => const OtpSignInPage(),
      ),
      GoRoute(
        path: AppRoutes.forgotPassword,
        builder: (context, state) => const ForgotPasswordPage(),
      ),
      GoRoute(
        path: AppRoutes.verifyEmail,
        builder: (context, state) => VerifyEmailPage(
          args: state.extra is VerifyEmailArgs ? state.extra as VerifyEmailArgs : null,
        ),
      ),
      GoRoute(
        path: AppRoutes.wrongRole,
        builder: (context, state) => const WrongRolePage(),
      ),
      GoRoute(
        path: AppRoutes.deleteAccount,
        builder: (context, state) => const DeleteAccountPage(),
      ),
      StatefulShellRoute.indexedStack(
        builder: (context, state, navigationShell) =>
            ShellScaffold(navigationShell: navigationShell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.home,
                builder: (context, state) => const HomePage(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.projects,
                builder: (context, state) => const ProjectsListPage(),
                routes: [
                  GoRoute(path: 'new', builder: (context, state) => const ProjectWizardPage()),
                  GoRoute(
                    path: ':id',
                    builder: (context, state) => ProjectDetailPage(projectId: state.pathParameters['id']!),
                    routes: [
                      GoRoute(
                        path: 'edit',
                        builder: (context, state) => ProjectWizardPage(draftId: state.pathParameters['id']),
                      ),
                      GoRoute(
                        path: 'add-service',
                        builder: (context, state) => AddServicePage(projectId: state.pathParameters['id']!),
                      ),
                      GoRoute(
                        path: 'chat',
                        builder: (context, state) => ChatPage(projectId: state.pathParameters['id']!),
                      ),
                      GoRoute(
                        path: 'handover',
                        builder: (context, state) => HandoverPage(projectId: state.pathParameters['id']!),
                      ),
                      GoRoute(
                        path: 'services/:serviceId',
                        builder: (context, state) => ServiceDetailPage(
                          projectId: state.pathParameters['id']!,
                          serviceId: state.pathParameters['serviceId']!,
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.messages,
                builder: (context, state) => const MessagesPage(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.notifications,
                builder: (context, state) => const NotificationsPage(),
                routes: [
                  GoRoute(
                    path: 'preferences',
                    builder: (context, state) => const NotificationPreferencesPage(),
                  ),
                ],
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.account,
                builder: (context, state) => const AccountPage(),
              ),
            ],
          ),
        ],
      ),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    refresh.dispose();
  });
  return router;
});
