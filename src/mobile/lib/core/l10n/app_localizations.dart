import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/intl.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/b4_strings.dart';
import 'package:masar_client/core/l10n/delivery_strings.dart';
import 'package:masar_client/core/l10n/onboarding_strings.dart';
import 'package:masar_client/core/l10n/projects_screen_strings.dart';
import 'package:masar_client/core/l10n/projects_strings.dart';

/// Hand-written localization (no gen-l10n). Add a key to BOTH maps; a unit test checks they match.
/// Arabic labels are drafts until the client approves the label table (decision 2026-12-18).
class AppLocalizations {
  AppLocalizations(this.locale);

  final Locale locale;

  static const Locale arabic = Locale('ar');
  static const Locale english = Locale('en');
  static const List<Locale> supportedLocales = [arabic, english];

  static const LocalizationsDelegate<AppLocalizations> delegate =
      _AppLocalizationsDelegate();

  static const List<LocalizationsDelegate<dynamic>> localizationsDelegates = [
    delegate,
    GlobalMaterialLocalizations.delegate,
    GlobalWidgetsLocalizations.delegate,
    GlobalCupertinoLocalizations.delegate,
  ];

  static AppLocalizations of(BuildContext context) {
    final value = Localizations.of<AppLocalizations>(
      context,
      AppLocalizations,
    );
    assert(value != null, 'AppLocalizations missing from the widget tree');
    return value!;
  }

  @visibleForTesting
  static Map<String, String> get arStrings => _arAll;

  @visibleForTesting
  static Map<String, String> get enStrings => _enAll;

  String _t(String key) => text(key);

  /// Looks a key up in the current language (English, then the key itself, as fallback). Used by the typed
  /// getters in `account_strings.dart`; do not call it with a literal from a screen.
  String text(String key) {
    final map = locale.languageCode == 'ar' ? _arAll : _enAll;
    return map[key] ?? _enAll[key] ?? key;
  }

  /// Western digits (0-9) in both languages (decision 2026-12-18).
  String formatNumber(num value) => NumberFormat('#,##0.##', 'en').format(value);

  String get appName => _t('appName');
  String get tabHome => _t('tabHome');
  String get tabProjects => _t('tabProjects');
  String get tabMessages => _t('tabMessages');
  String get tabNotifications => _t('tabNotifications');
  String get tabAccount => _t('tabAccount');
  String get comingSoonTitle => _t('comingSoonTitle');
  String get comingSoonBody => _t('comingSoonBody');
  String get languageSwitchLabel => _t('languageSwitchLabel');
  String get languageSwitchTooltip => _t('languageSwitchTooltip');

  // Splash
  String get loading => _t('loading');

  // Sign-in
  String get signInTitle => _t('signInTitle');
  String get signInSubtitle => _t('signInSubtitle');
  String get emailLabel => _t('emailLabel');
  String get passwordLabel => _t('passwordLabel');
  String get signInSubmit => _t('signInSubmit');
  String get showPassword => _t('showPassword');
  String get hidePassword => _t('hidePassword');
  String get emailRequired => _t('emailRequired');
  String get emailInvalid => _t('emailInvalid');
  String get passwordRequired => _t('passwordRequired');
  String get errorInvalidCredentials => _t('errorInvalidCredentials');
  String get errorNetwork => _t('errorNetwork');
  String get errorTooManyAttempts => _t('errorTooManyAttempts');

  /// Generic failure; [reference] is the API trace id (not personal data) so support can find the request.
  String errorUnexpected(String? reference) => reference == null
      ? _t('errorUnexpected')
      : '${_t('errorUnexpected')} (${_t('referenceLabel')}: $reference)';

  // Wrong role
  String get wrongRoleTitle => _t('wrongRoleTitle');
  String get wrongRoleBody => _t('wrongRoleBody');
  String get signOut => _t('signOut');

  // Home
  String greeting(String name) =>
      name.trim().isEmpty ? _t('greetingNoName') : _t('greeting').replaceFirst('{name}', name.trim());
  String get homeEmptyTitle => _t('homeEmptyTitle');
  String get homeEmptyBody => _t('homeEmptyBody');
}

final Map<String, String> _arAll = {..._ar, ...accountStringsAr, ...onboardingStringsAr, ...projectsStringsAr, ...projectScreenStringsAr, ...deliveryStringsAr, ...b4StringsAr};
final Map<String, String> _enAll = {..._en, ...accountStringsEn, ...onboardingStringsEn, ...projectsStringsEn, ...projectScreenStringsEn, ...deliveryStringsEn, ...b4StringsEn};

const Map<String, String> _ar = {
  'appName': 'مسار',
  'tabHome': 'الرئيسية',
  'tabProjects': 'المشاريع',
  'tabMessages': 'الرسائل',
  'tabNotifications': 'الإشعارات',
  'tabAccount': 'الحساب',
  'comingSoonTitle': 'قريبًا',
  'comingSoonBody': 'هذا القسم قيد الإعداد وسيتوفر في إصدار قادم.',
  'languageSwitchLabel': 'English',
  'languageSwitchTooltip': 'تغيير اللغة إلى الإنجليزية',
  'loading': 'جارٍ التحميل',
  'signInTitle': 'تسجيل الدخول',
  'signInSubtitle': 'أدخل بريدك الإلكتروني وكلمة المرور للمتابعة.',
  'emailLabel': 'البريد الإلكتروني',
  'passwordLabel': 'كلمة المرور',
  'signInSubmit': 'تسجيل الدخول',
  'showPassword': 'إظهار كلمة المرور',
  'hidePassword': 'إخفاء كلمة المرور',
  'emailRequired': 'أدخل بريدك الإلكتروني.',
  'emailInvalid': 'أدخل بريدًا إلكترونيًا صحيحًا.',
  'passwordRequired': 'أدخل كلمة المرور.',
  'errorInvalidCredentials': 'البريد الإلكتروني أو كلمة المرور غير صحيحة.',
  'errorNetwork': 'تعذّر الاتصال بالخادم. تحقق من اتصالك بالإنترنت وحاول مرة أخرى.',
  'errorTooManyAttempts': 'محاولات كثيرة. انتظر قليلًا ثم حاول مرة أخرى.',
  'errorUnexpected': 'حدث خطأ غير متوقع. حاول مرة أخرى.',
  'referenceLabel': 'المرجع',
  'wrongRoleTitle': 'هذا التطبيق للعملاء',
  'wrongRoleBody': 'هذا التطبيق مخصص للعملاء. يرجى استخدام تطبيق الويب.',
  'signOut': 'تسجيل الخروج',
  'greeting': 'مرحبًا، {name}',
  'greetingNoName': 'مرحبًا بك',
  'homeEmptyTitle': 'لا توجد مشاريع بعد',
  'homeEmptyBody': 'صف عقارك وسنربطك بمختص مناسب.',
};

const Map<String, String> _en = {
  'appName': 'Masar',
  'tabHome': 'Home',
  'tabProjects': 'Projects',
  'tabMessages': 'Messages',
  'tabNotifications': 'Notifications',
  'tabAccount': 'Account',
  'comingSoonTitle': 'Coming soon',
  'comingSoonBody': 'This section is being built and will arrive in a later release.',
  'languageSwitchLabel': 'العربية',
  'languageSwitchTooltip': 'Switch language to Arabic',
  'loading': 'Loading',
  'signInTitle': 'Sign in',
  'signInSubtitle': 'Enter your email and password to continue.',
  'emailLabel': 'Email',
  'passwordLabel': 'Password',
  'signInSubmit': 'Sign in',
  'showPassword': 'Show password',
  'hidePassword': 'Hide password',
  'emailRequired': 'Enter your email.',
  'emailInvalid': 'Enter a valid email address.',
  'passwordRequired': 'Enter your password.',
  'errorInvalidCredentials': 'The email or password is incorrect.',
  'errorNetwork': "Can't reach the server. Check your internet connection and try again.",
  'errorTooManyAttempts': 'Too many attempts. Wait a moment and try again.',
  'errorUnexpected': 'Something went wrong. Please try again.',
  'referenceLabel': 'Reference',
  'wrongRoleTitle': 'This app is for clients',
  'wrongRoleBody': 'This app is for clients; please use the web app.',
  'signOut': 'Sign out',
  'greeting': 'Hello, {name}',
  'greetingNoName': 'Welcome',
  'homeEmptyTitle': 'No projects yet',
  'homeEmptyBody': "Describe your property and we'll match you with a professional.",
};

class _AppLocalizationsDelegate extends LocalizationsDelegate<AppLocalizations> {
  const _AppLocalizationsDelegate();

  @override
  bool isSupported(Locale locale) =>
      locale.languageCode == 'ar' || locale.languageCode == 'en';

  @override
  Future<AppLocalizations> load(Locale locale) =>
      SynchronousFuture<AppLocalizations>(AppLocalizations(locale));

  @override
  bool shouldReload(_AppLocalizationsDelegate old) => false;
}
