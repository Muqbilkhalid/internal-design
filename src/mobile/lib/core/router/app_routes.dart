/// Route paths. Keep in one place so deep links and redirects stay consistent.
abstract final class AppRoutes {
  static const String splash = '/splash';
  /// CM-01, first launch only (local flag `onboarding_done`).
  static const String onboarding = '/onboarding';
  static const String signIn = '/sign-in';
  static const String signUp = '/sign-up';
  static const String signInMobile = '/sign-in-mobile';
  static const String forgotPassword = '/forgot-password';

  /// Reached right after an email sign-up (query `email`), or from the home banner while signed in.
  static const String verifyEmail = '/verify-email';
  static const String wrongRole = '/wrong-role';
  static const String home = '/home';
  static const String projects = '/projects';

  // B2 (p5 M4): children of the projects tab, so the bottom bar stays. `new` is declared before `:id`.
  static const String projectNew = '/projects/new';
  static String projectDetail(String id) => '/projects/$id';
  static String projectEdit(String id) => '/projects/$id/edit';
  static String projectAddService(String id) => '/projects/$id/add-service';
  /// B3 (p6 M4): approve or decline the hand-over offers of a project, one by one or together.
  static String projectHandover(String id) => '/projects/$id/handover';
  static String serviceDetail(String projectId, String serviceId) => '/projects/$projectId/services/$serviceId';

  /// B4 (p7 M5): the chat of a project (opened from the Messages tab, a notification or a push).
  static String projectChat(String id) => '/projects/$id/chat';

  static const String messages = '/messages';
  static const String notifications = '/notifications';
  static const String notificationPreferences = '/notifications/preferences';
  static const String account = '/account';
  static const String deleteAccount = '/account/delete';

  /// Screens a signed-out user may open.
  static const Set<String> publicRoutes = {
    signIn,
    signUp,
    signInMobile,
    forgotPassword,
    verifyEmail, // p8 M7: after sign-up / a 403 email_not_verified the user has no session yet
  };
}
