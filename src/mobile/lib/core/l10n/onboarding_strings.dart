import 'package:masar_client/core/l10n/app_localizations.dart';

/// Strings of CM-01 Onboarding (P3 M7). Merged into the main maps (app_localizations.dart), so the parity test
/// covers them. Arabic labels are drafts until the client approves the label table.
extension OnboardingStrings on AppLocalizations {
  String get onboardingNext => text('onboardingNext');
  String get onboardingStart => text('onboardingStart');
  String get onboardingSkip => text('onboardingSkip');
  String get onboardingCreateAccount => text('onboardingCreateAccount');
  String get onboardingSignIn => text('onboardingSignIn');
  String get onboardingSlide1Title => text('onboardingSlide1Title');
  String get onboardingSlide1Body => text('onboardingSlide1Body');
  String get onboardingSlide2Title => text('onboardingSlide2Title');
  String get onboardingSlide2Body => text('onboardingSlide2Body');
  String get onboardingSlide3Title => text('onboardingSlide3Title');
  String get onboardingSlide3Body => text('onboardingSlide3Body');
  String get onboardingLanguageLabel => text('onboardingLanguageLabel');
  String onboardingPageOf(int page, int total) => text('onboardingPageOf')
      .replaceFirst('{page}', '$page')
      .replaceFirst('{total}', '$total');
}

const Map<String, String> onboardingStringsAr = {
  'onboardingNext': 'التالي',
  'onboardingStart': 'ابدأ',
  'onboardingSkip': 'تخطّي',
  'onboardingCreateAccount': 'إنشاء حساب',
  'onboardingSignIn': 'تسجيل الدخول',
  'onboardingSlide1Title': 'صِف مشروعك',
  'onboardingSlide1Body': 'أضف العقار والمساحات والميزانية والأنماط التي تفضّلها، واطلب الخدمات التي تحتاجها.',
  'onboardingSlide2Title': 'نختار لك المختص المناسب',
  'onboardingSlide2Body': 'يعيّن فريقنا لكل خدمة مصممًا أو منفّذًا مستقلًا مناسبًا لمشروعك.',
  'onboardingSlide3Title': 'تابع التصميم حتى التسليم',
  'onboardingSlide3Body': 'استلم الأعمال وراجعها واعتمدها، وتابع كل مرحلة حتى اكتمال المشروع.',
  'onboardingLanguageLabel': 'اللغة',
  'onboardingPageOf': 'الصفحة {page} من {total}',
};

const Map<String, String> onboardingStringsEn = {
  'onboardingNext': 'Next',
  'onboardingStart': 'Start',
  'onboardingSkip': 'Skip',
  'onboardingCreateAccount': 'Create account',
  'onboardingSignIn': 'Sign in',
  'onboardingSlide1Title': 'Describe your project',
  'onboardingSlide1Body': 'Add the property, spaces, budget and the styles you like, then request the services you need.',
  'onboardingSlide2Title': 'We match you with a professional',
  'onboardingSlide2Body': 'Our team assigns a freelance designer or implementer who fits each service of your project.',
  'onboardingSlide3Title': 'Track design to hand-over',
  'onboardingSlide3Body': 'Receive the work, review it and approve it, and follow every stage until the project is complete.',
  'onboardingLanguageLabel': 'Language',
  'onboardingPageOf': 'Page {page} of {total}',
};
