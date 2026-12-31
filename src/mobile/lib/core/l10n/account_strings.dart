import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/validation/validators.dart';

/// Strings of the P3 M5 account screens. The maps are merged into the main maps (app_localizations.dart), so the
/// parity test covers them. Arabic labels are drafts until the client approves the label table.
extension AccountStrings on AppLocalizations {
  // Common
  String get actionContinue => text('actionContinue');
  String get actionCancel => text('actionCancel');
  String get actionSave => text('actionSave');
  String get actionBack => text('actionBack');
  String get actionDelete => text('actionDelete');
  String get actionResend => text('actionResend');
  String get actionSkip => text('actionSkip');
  String get orDivider => text('orDivider');
  String get fullNameLabel => text('fullNameLabel');
  String get confirmPasswordLabel => text('confirmPasswordLabel');
  String get newPasswordLabel => text('newPasswordLabel');
  String get mobileLabel => text('mobileLabel');
  String get mobileHint => text('mobileHint');
  String get codeLabel => text('codeLabel');
  String get errorOtpAttemptsExceeded => text('errorOtpAttemptsExceeded');
  String get accountLockedMessage => text('accountLockedMessage');
  String accountLockedUntil(String when) =>
      text('accountLockedUntil').replaceFirst('{when}', when);
  String get accountLockedContact => text('accountLockedContact');
  String get passwordHint => text('passwordHint');
  String get savedMessage => text('savedMessage');
  String resendIn(int seconds) =>
      text('resendIn').replaceFirst('{seconds}', '$seconds');

  // Field errors
  String fieldError(FieldError e) => switch (e) {
        FieldError.required => text('fieldRequired'),
        FieldError.emailInvalid => emailInvalid,
        FieldError.passwordShort => text('passwordShort'),
        FieldError.passwordWeak => text('passwordWeak'),
        FieldError.passwordMismatch => text('passwordMismatch'),
        FieldError.mobileInvalid => text('mobileInvalid'),
        FieldError.codeInvalid => text('codeInvalid'),
        FieldError.otpCodeInvalid => text('otpCodeInvalid'),
        FieldError.nameShort => text('nameShort'),
      };

  // Sign in extras
  String get forgotPasswordLink => text('forgotPasswordLink');
  String get signInWithMobile => text('signInWithMobile');
  String get createAccountLink => text('createAccountLink');
  String get haveAccountLink => text('haveAccountLink');
  String get continueWithGoogle => text('continueWithGoogle');
  String get continueWithApple => text('continueWithApple');
  String get providerNotConfigured => text('providerNotConfigured');
  String get providerFailed => text('providerFailed');
  String get providerNoToken => text('providerNoToken');
  String get providerNewAccountTitle => text('providerNewAccountTitle');
  String get providerNewAccountBody => text('providerNewAccountBody');

  // Sign up
  String get signUpTitle => text('signUpTitle');
  String get signUpSubtitle => text('signUpSubtitle');
  String get signUpSubmit => text('signUpSubmit');
  String get acceptTermsLabel => text('acceptTermsLabel');
  String get acceptPrivacyLabel => text('acceptPrivacyLabel');
  String get marketingOptInLabel => text('marketingOptInLabel');
  String get consentRequired => text('consentRequired');

  // Verify email
  String get verifyEmailTitle => text('verifyEmailTitle');
  String verifyEmailBody(String email) =>
      text('verifyEmailBody').replaceFirst('{email}', email);
  String get verifyEmailSubmit => text('verifyEmailSubmit');
  String get verifyEmailResent => text('verifyEmailResent');
  String get verifyEmailDone => text('verifyEmailDone');
  // p8 M7: mandatory verification before the first sign-in
  String get verifyEmailNotVerifiedNote => text('verifyEmailNotVerifiedNote');
  String get changeEmailLink => text('changeEmailLink');
  String get changeEmailLabel => text('changeEmailLabel');
  String get changeEmailSubmit => text('changeEmailSubmit');
  String changeEmailDone(String email) => text('changeEmailDone').replaceFirst('{email}', email);
  String get errorExternalNotAllowed => text('errorExternalNotAllowed');
  String get errorEmailAlreadyVerified => text('errorEmailAlreadyVerified');

  // Mobile OTP
  String get otpTitle => text('otpTitle');
  String get otpSubtitle => text('otpSubtitle');
  String get otpSend => text('otpSend');
  String otpSentTo(String mobile) =>
      text('otpSentTo').replaceFirst('{mobile}', mobile);
  String get otpVerify => text('otpVerify');
  String get otpNewHere => text('otpNewHere');
  String get otpNewHereHint => text('otpNewHereHint');
  String get otpChangeNumber => text('otpChangeNumber');

  // Forgot / reset password
  String get forgotTitle => text('forgotTitle');
  String get forgotSubtitle => text('forgotSubtitle');
  String get forgotSend => text('forgotSend');
  String get resetTitle => text('resetTitle');
  String get resetSubtitle => text('resetSubtitle');
  String get resetTokenLabel => text('resetTokenLabel');
  String get resetSubmit => text('resetSubmit');
  String get resetDone => text('resetDone');

  // Account
  String get accountTitle => text('accountTitle');
  String get profileSection => text('profileSection');
  String get languageSection => text('languageSection');
  String get languageArabic => text('languageArabic');
  String get languageEnglish => text('languageEnglish');
  String get languageSyncFailed => text('languageSyncFailed');
  String get loginsSection => text('loginsSection');
  String get loginsLoadFailed => text('loginsLoadFailed');
  String get retry => text('retry');
  String get linkAction => text('linkAction');
  String get unlinkAction => text('unlinkAction');
  String get linkedLabel => text('linkedLabel');
  String get notLinkedLabel => text('notLinkedLabel');
  String get passwordMethod => text('passwordMethod');
  String get mobileMethod => text('mobileMethod');
  String get providerLinked => text('providerLinked');
  String get providerUnlinked => text('providerUnlinked');
  String get unlinkConfirmTitle => text('unlinkConfirmTitle');
  String get unlinkConfirmBody => text('unlinkConfirmBody');
  String get deleteAccountLink => text('deleteAccountLink');
  String providerName(String provider) =>
      provider == 'apple' ? text('providerApple') : text('providerGoogle');

  // Re-auth
  String get reauthTitle => text('reauthTitle');
  String get reauthBody => text('reauthBody');
  String get reauthPasswordTab => text('reauthPasswordTab');
  String get reauthCodeTab => text('reauthCodeTab');
  String get reauthSendCode => text('reauthSendCode');
  String get reauthCodeSent => text('reauthCodeSent');
  String get reauthConfirm => text('reauthConfirm');
  String get reauthNoMethod => text('reauthNoMethod');

  // Delete account
  String get deleteTitle => text('deleteTitle');
  String get deleteWarningTitle => text('deleteWarningTitle');
  String get deleteWarningBody => text('deleteWarningBody');
  String get deleteKeptNote => text('deleteKeptNote');
  String get deleteConfirmCheck => text('deleteConfirmCheck');
  String get deleteSubmit => text('deleteSubmit');
  String get deleteBlockedTitle => text('deleteBlockedTitle');

  // API error codes (Problem Details `code`)
  String get errorEmailInUse => text('errorEmailInUse');
  String get errorIdentityInUse => text('errorIdentityInUse');
  String get errorInvalidCode => text('errorInvalidCode');
  String get errorInvalidToken => text('errorInvalidToken');
  String get errorValidation => text('errorValidation');
  String get errorAccountDeactivated => text('errorAccountDeactivated');
  String get errorMfaNotSupported => text('errorMfaNotSupported');
  String get errorReauthRequired => text('errorReauthRequired');
  String get errorReauthInvalid => text('errorReauthInvalid');
  String get errorProviderAlreadyLinked => text('errorProviderAlreadyLinked');
  String get errorLastSignInMethod => text('errorLastSignInMethod');
  String get errorActiveServices => text('errorActiveServices');
  String get errorNoConfirmedMobile => text('errorNoConfirmedMobile');
  String get errorForbidden => text('errorForbidden');
  String get errorUpdateRequired => text('errorUpdateRequired');
}

const Map<String, String> accountStringsAr = {
  'actionContinue': 'متابعة',
  'actionCancel': 'إلغاء',
  'actionSave': 'حفظ',
  'actionBack': 'رجوع',
  'actionDelete': 'حذف',
  'actionResend': 'إعادة الإرسال',
  'actionSkip': 'لاحقًا',
  'orDivider': 'أو',
  'fullNameLabel': 'الاسم الكامل',
  'confirmPasswordLabel': 'تأكيد كلمة المرور',
  'newPasswordLabel': 'كلمة المرور الجديدة',
  'mobileLabel': 'رقم الجوال',
  'mobileHint': '05xxxxxxxx',
  'codeLabel': 'رمز التحقق',
  'passwordHint': '8 أحرف على الأقل، وتشمل حرفًا ورقمًا.',
  'savedMessage': 'تم الحفظ.',
  'resendIn': 'إعادة الإرسال بعد {seconds} ثانية',
  'fieldRequired': 'هذا الحقل مطلوب.',
  'passwordShort': 'كلمة المرور يجب ألا تقل عن 8 أحرف.',
  'passwordWeak': 'أضف حرفًا ورقمًا على الأقل.',
  'passwordMismatch': 'كلمتا المرور غير متطابقتين.',
  'mobileInvalid': 'أدخل رقم جوال سعودي صحيحًا.',
  'codeInvalid': 'أدخل الرمز المكوّن من 6 أرقام.',
  'otpCodeInvalid': 'أدخل الرمز المرسل في الرسالة النصية.',
  'errorOtpAttemptsExceeded': 'محاولات خاطئة كثيرة – اطلب رمزًا جديدًا.',
  'accountLockedMessage': 'حسابك مقفل، يرجى التواصل مع الدعم.',
  'accountLockedUntil': 'مقفل حتى {when}.',
  'accountLockedContact': 'الدعم:',
  'nameShort': 'أدخل اسمك الكامل.',
  'forgotPasswordLink': 'نسيت كلمة المرور؟',
  'signInWithMobile': 'الدخول برقم الجوال',
  'createAccountLink': 'إنشاء حساب جديد',
  'haveAccountLink': 'لديك حساب؟ سجّل الدخول',
  'continueWithGoogle': 'المتابعة باستخدام Google',
  'continueWithApple': 'المتابعة باستخدام Apple',
  'providerNotConfigured': 'غير مفعّل بعد في هذه النسخة.',
  'providerFailed': 'تعذّر إكمال تسجيل الدخول. حاول مرة أخرى.',
  'providerNoToken': 'لم يرسل المزوّد بيانات الدخول. حاول مرة أخرى.',
  'providerNewAccountTitle': 'إنشاء حسابك',
  'providerNewAccountBody': 'لا يوجد حساب بهذه البيانات. أكمل بياناتك ووافق على الشروط لإنشاء حساب.',
  'signUpTitle': 'إنشاء حساب',
  'signUpSubtitle': 'أنشئ حسابًا لطلب خدمات التصميم والتنفيذ.',
  'signUpSubmit': 'إنشاء الحساب',
  'acceptTermsLabel': 'أوافق على الشروط والأحكام',
  'acceptPrivacyLabel': 'أوافق على سياسة الخصوصية',
  'marketingOptInLabel': 'أرغب في تلقي العروض والأخبار (اختياري)',
  'consentRequired': 'يجب الموافقة على الشروط وسياسة الخصوصية للمتابعة.',
  'verifyEmailTitle': 'تأكيد البريد الإلكتروني',
  'verifyEmailBody': 'أرسلنا رمزًا من 6 أرقام إلى {email}. أدخله لتأكيد بريدك.',
  'verifyEmailSubmit': 'تأكيد',
  'verifyEmailResent': 'أرسلنا رمزًا جديدًا إن كان البريد مسجّلًا.',
  'verifyEmailDone': 'تم تأكيد بريدك الإلكتروني.',
  'verifyEmailNotVerifiedNote': 'لم يتم تأكيد بريدك الإلكتروني بعد. أدخل الرمز الذي أرسلناه إليك.',
  'changeEmailLink': 'بريد خاطئ؟ غيّره',
  'changeEmailLabel': 'البريد الإلكتروني الجديد',
  'changeEmailSubmit': 'إرسال الرمز إلى البريد الجديد',
  'changeEmailDone': 'أرسلنا رمزًا جديدًا إلى {email}.',
  'errorExternalNotAllowed': 'لا يمكن لهذا الحساب الدخول عبر Google أو Apple. استخدم البريد الإلكتروني وكلمة المرور.',
  'errorEmailAlreadyVerified': 'هذا البريد مؤكَّد بالفعل. سجّل الدخول.',
  'otpTitle': 'الدخول برقم الجوال',
  'otpSubtitle': 'سنرسل رمز تحقق برسالة نصية.',
  'otpSend': 'إرسال الرمز',
  'otpSentTo': 'أرسلنا الرمز إلى {mobile}.',
  'otpVerify': 'تحقق',
  'otpNewHere': 'أنا جديد هنا',
  'otpNewHereHint': 'فعّل هذا الخيار إن لم يكن لديك حساب، وسننشئ حسابًا برقمك.',
  'otpChangeNumber': 'تغيير الرقم',
  'forgotTitle': 'نسيت كلمة المرور',
  'forgotSubtitle': 'أدخل بريدك الإلكتروني وسنرسل لك رمز إعادة التعيين.',
  'forgotSend': 'إرسال الرمز',
  'resetTitle': 'كلمة مرور جديدة',
  'resetSubtitle': 'إن كان البريد مسجّلًا فقد أرسلنا إليه رمز إعادة التعيين. الصقه هنا واختر كلمة مرور جديدة.',
  'resetTokenLabel': 'الرمز من البريد',
  'resetSubmit': 'تغيير كلمة المرور',
  'resetDone': 'تم تغيير كلمة المرور. سجّل الدخول بها.',
  'accountTitle': 'الحساب',
  'profileSection': 'الملف الشخصي',
  'languageSection': 'اللغة',
  'languageArabic': 'العربية',
  'languageEnglish': 'English',
  'languageSyncFailed': 'تم تغيير اللغة على الجهاز، لكن تعذّر حفظها في حسابك.',
  'loginsSection': 'طرق تسجيل الدخول',
  'loginsLoadFailed': 'تعذّر تحميل طرق تسجيل الدخول.',
  'retry': 'إعادة المحاولة',
  'linkAction': 'ربط',
  'unlinkAction': 'إلغاء الربط',
  'linkedLabel': 'مرتبط',
  'notLinkedLabel': 'غير مرتبط',
  'passwordMethod': 'كلمة المرور',
  'mobileMethod': 'رقم الجوال',
  'providerLinked': 'تم ربط الحساب.',
  'providerUnlinked': 'تم إلغاء الربط.',
  'unlinkConfirmTitle': 'إلغاء ربط الحساب؟',
  'unlinkConfirmBody': 'لن تتمكن من الدخول بهذه الطريقة بعد الآن.',
  'deleteAccountLink': 'حذف الحساب',
  'providerApple': 'Apple',
  'providerGoogle': 'Google',
  'reauthTitle': 'تأكيد هويتك',
  'reauthBody': 'لحماية حسابك، أكّد هويتك قبل المتابعة.',
  'reauthPasswordTab': 'كلمة المرور',
  'reauthCodeTab': 'رمز الجوال',
  'reauthSendCode': 'إرسال رمز إلى جوالي',
  'reauthCodeSent': 'أرسلنا الرمز إلى جوالك.',
  'reauthConfirm': 'تأكيد',
  'reauthNoMethod': 'لا توجد طريقة تأكيد متاحة. أضف رقم جوال مؤكدًا أو كلمة مرور.',
  'deleteTitle': 'حذف الحساب',
  'deleteWarningTitle': 'هذا الإجراء لا يمكن التراجع عنه',
  'deleteWarningBody': 'سيُغلق حسابك وتُحذف بياناتك الشخصية، ولن تتمكن من الدخول مجددًا.',
  'deleteKeptNote': 'تبقى مشاريعك وسجلّها والتقييمات المرتبطة بها دون بياناتك الشخصية، وفق سياسة الخصوصية.',
  'deleteConfirmCheck': 'أفهم أن حذف الحساب نهائي',
  'deleteSubmit': 'حذف حسابي نهائيًا',
  'deleteBlockedTitle': 'لا يمكن حذف الحساب الآن',
  'errorEmailInUse': 'هذا البريد الإلكتروني مستخدم بالفعل. جرّب تسجيل الدخول.',
  'errorIdentityInUse': 'لا يمكن استخدام هذه البيانات. جرّب تسجيل الدخول أو بيانات أخرى.',
  'errorInvalidCode': 'الرمز غير صحيح أو انتهت صلاحيته.',
  'errorInvalidToken': 'الرمز غير صحيح أو انتهت صلاحيته. اطلب رمزًا جديدًا.',
  'errorValidation': 'تحقق من البيانات المدخلة وحاول مرة أخرى.',
  'errorAccountDeactivated': 'هذا الحساب موقوف. تواصل مع الدعم.',
  'errorMfaNotSupported': 'هذا الحساب غير مخصص للعملاء. يرجى استخدام تطبيق الويب.',
  'errorReauthRequired': 'يلزم تأكيد هويتك أولًا.',
  'errorReauthInvalid': 'تعذّر تأكيد هويتك. تحقق من البيانات وحاول مرة أخرى.',
  'errorProviderAlreadyLinked': 'هذا الحساب مرتبط بالفعل بمستخدم آخر، أو لديك حساب مرتبط من هذا المزوّد.',
  'errorLastSignInMethod': 'لا يمكن إلغاء آخر طريقة لتسجيل الدخول.',
  'errorActiveServices': 'لديك خدمات قيد التنفيذ. أكملها أو تواصل مع الدعم قبل حذف الحساب.',
  'errorNoConfirmedMobile': 'لا يوجد رقم جوال مؤكد في حسابك.',
  'errorForbidden': 'غير مسموح لك بهذا الإجراء.',
  'errorUpdateRequired': 'يلزم تحديث التطبيق للمتابعة.',
};

const Map<String, String> accountStringsEn = {
  'actionContinue': 'Continue',
  'actionCancel': 'Cancel',
  'actionSave': 'Save',
  'actionBack': 'Back',
  'actionDelete': 'Delete',
  'actionResend': 'Resend',
  'actionSkip': 'Later',
  'orDivider': 'or',
  'fullNameLabel': 'Full name',
  'confirmPasswordLabel': 'Confirm password',
  'newPasswordLabel': 'New password',
  'mobileLabel': 'Mobile number',
  'mobileHint': '05xxxxxxxx',
  'codeLabel': 'Verification code',
  'passwordHint': 'At least 8 characters, with a letter and a digit.',
  'savedMessage': 'Saved.',
  'resendIn': 'Resend in {seconds} s',
  'fieldRequired': 'This field is required.',
  'passwordShort': 'The password must be at least 8 characters.',
  'passwordWeak': 'Add at least one letter and one digit.',
  'passwordMismatch': "The passwords don't match.",
  'mobileInvalid': 'Enter a valid Saudi mobile number.',
  'codeInvalid': 'Enter the 6-digit code.',
  'otpCodeInvalid': 'Enter the code from the text message.',
  'errorOtpAttemptsExceeded': 'Too many wrong attempts – request a new code.',
  'accountLockedMessage': 'Your account is locked, please contact support.',
  'accountLockedUntil': 'Locked until {when}.',
  'accountLockedContact': 'Support:',
  'nameShort': 'Enter your full name.',
  'forgotPasswordLink': 'Forgot password?',
  'signInWithMobile': 'Sign in with mobile number',
  'createAccountLink': 'Create a new account',
  'haveAccountLink': 'Have an account? Sign in',
  'continueWithGoogle': 'Continue with Google',
  'continueWithApple': 'Continue with Apple',
  'providerNotConfigured': 'Not set up in this build yet.',
  'providerFailed': "Couldn't complete sign-in. Please try again.",
  'providerNoToken': "The provider didn't return sign-in data. Please try again.",
  'providerNewAccountTitle': 'Create your account',
  'providerNewAccountBody': 'No account matches these details. Complete your details and accept the terms to create one.',
  'signUpTitle': 'Create account',
  'signUpSubtitle': 'Create an account to request design and fit-out services.',
  'signUpSubmit': 'Create account',
  'acceptTermsLabel': 'I accept the terms and conditions',
  'acceptPrivacyLabel': 'I accept the privacy policy',
  'marketingOptInLabel': 'Send me offers and news (optional)',
  'consentRequired': 'You must accept the terms and the privacy policy to continue.',
  'verifyEmailTitle': 'Verify your email',
  'verifyEmailBody': 'We sent a 6-digit code to {email}. Enter it to verify your email.',
  'verifyEmailSubmit': 'Verify',
  'verifyEmailResent': 'We sent a new code if the email is registered.',
  'verifyEmailDone': 'Your email is verified.',
  'verifyEmailNotVerifiedNote': 'Your email is not verified yet. Enter the code we sent you.',
  'changeEmailLink': 'Wrong email? Change it',
  'changeEmailLabel': 'New email',
  'changeEmailSubmit': 'Send the code to the new email',
  'changeEmailDone': 'We sent a new code to {email}.',
  'errorExternalNotAllowed': "This account can't sign in with Google or Apple. Use your email and password.",
  'errorEmailAlreadyVerified': 'This email is already verified. Please sign in.',
  'otpTitle': 'Sign in with mobile',
  'otpSubtitle': "We'll text you a verification code.",
  'otpSend': 'Send code',
  'otpSentTo': 'We sent the code to {mobile}.',
  'otpVerify': 'Verify',
  'otpNewHere': "I'm new here",
  'otpNewHereHint': "Turn this on if you don't have an account yet; we'll create one with your number.",
  'otpChangeNumber': 'Change number',
  'forgotTitle': 'Forgot password',
  'forgotSubtitle': "Enter your email and we'll send you a reset code.",
  'forgotSend': 'Send code',
  'resetTitle': 'New password',
  'resetSubtitle': 'If the email is registered we sent it a reset code. Paste it here and choose a new password.',
  'resetTokenLabel': 'Code from the email',
  'resetSubmit': 'Change password',
  'resetDone': 'Your password was changed. Sign in with it.',
  'accountTitle': 'Account',
  'profileSection': 'Profile',
  'languageSection': 'Language',
  'languageArabic': 'العربية',
  'languageEnglish': 'English',
  'languageSyncFailed': "The language changed on this device, but couldn't be saved to your account.",
  'loginsSection': 'Sign-in methods',
  'loginsLoadFailed': "Couldn't load your sign-in methods.",
  'retry': 'Retry',
  'linkAction': 'Link',
  'unlinkAction': 'Unlink',
  'linkedLabel': 'Linked',
  'notLinkedLabel': 'Not linked',
  'passwordMethod': 'Password',
  'mobileMethod': 'Mobile number',
  'providerLinked': 'Account linked.',
  'providerUnlinked': 'Account unlinked.',
  'unlinkConfirmTitle': 'Unlink this account?',
  'unlinkConfirmBody': "You won't be able to sign in with it any more.",
  'deleteAccountLink': 'Delete account',
  'providerApple': 'Apple',
  'providerGoogle': 'Google',
  'reauthTitle': 'Confirm it\'s you',
  'reauthBody': 'To protect your account, confirm your identity before continuing.',
  'reauthPasswordTab': 'Password',
  'reauthCodeTab': 'Mobile code',
  'reauthSendCode': 'Send a code to my mobile',
  'reauthCodeSent': 'We sent the code to your mobile.',
  'reauthConfirm': 'Confirm',
  'reauthNoMethod': 'No confirmation method is available. Add a confirmed mobile number or a password.',
  'deleteTitle': 'Delete account',
  'deleteWarningTitle': 'This cannot be undone',
  'deleteWarningBody': 'Your account will be closed and your personal data removed. You will not be able to sign in again.',
  'deleteKeptNote': 'Your projects, their history and ratings stay, without your personal data, as described in the privacy policy.',
  'deleteConfirmCheck': 'I understand deleting my account is permanent',
  'deleteSubmit': 'Delete my account permanently',
  'deleteBlockedTitle': "Your account can't be deleted now",
  'errorEmailInUse': 'This email is already registered. Try signing in.',
  'errorIdentityInUse': "These details can't be used. Try signing in, or use other details.",
  'errorInvalidCode': 'The code is incorrect or has expired.',
  'errorInvalidToken': 'The code is incorrect or has expired. Request a new one.',
  'errorValidation': 'Check the details you entered and try again.',
  'errorAccountDeactivated': 'This account is deactivated. Contact support.',
  'errorMfaNotSupported': 'This account is not a client account. Please use the web app.',
  'errorReauthRequired': 'Please confirm your identity first.',
  'errorReauthInvalid': "We couldn't confirm your identity. Check your details and try again.",
  'errorProviderAlreadyLinked': 'This account is already linked to another user, or you already have a linked account from this provider.',
  'errorLastSignInMethod': "You can't remove your last sign-in method.",
  'errorActiveServices': 'You have services in progress. Finish them or contact support before deleting your account.',
  'errorNoConfirmedMobile': 'Your account has no confirmed mobile number.',
  'errorForbidden': "You aren't allowed to do this.",
  'errorUpdateRequired': 'Please update the app to continue.',
};
