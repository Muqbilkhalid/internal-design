/// Response of login, refresh, register and the other sign-in calls (`AuthTokens` in openapi.json).
class AuthTokens {
  const AuthTokens({
    required this.accessToken,
    required this.refreshToken,
    required this.expiresIn,
    required this.tokenType,
  });

  factory AuthTokens.fromJson(Map<String, dynamic> json) => AuthTokens(
        accessToken: json['accessToken'] as String,
        refreshToken: json['refreshToken'] as String,
        expiresIn: (json['expiresIn'] as num?)?.toInt() ?? 0,
        tokenType: (json['tokenType'] as String?) ?? 'Bearer',
      );

  final String accessToken;
  final String refreshToken;
  final int expiresIn;
  final String tokenType;
}

/// Response of `GET /api/v1/me` and `PATCH /api/v1/me` (`MeResponse`).
class Me {
  const Me({
    required this.id,
    required this.fullName,
    required this.email,
    required this.emailConfirmed,
    required this.preferredLanguage,
    required this.status,
    required this.roles,
    this.emailVerified = true,
  });

  factory Me.fromJson(Map<String, dynamic> json) {
    final confirmed = (json['emailConfirmed'] as bool?) ?? false;
    return Me(
      id: json['id'] as String,
      fullName: (json['fullName'] as String?) ?? '',
      email: json['email'] as String?,
      emailConfirmed: confirmed,
      emailVerified: (json['emailVerified'] as bool?) ?? confirmed,
      preferredLanguage: (json['preferredLanguage'] as String?) ?? 'ar',
      status: (json['status'] as String?) ?? '',
      roles: ((json['roles'] as List<dynamic>?) ?? const <dynamic>[])
          .map((r) => r.toString())
          .toList(),
    );
  }

  final String id;
  final String fullName;
  final String? email;
  final bool emailConfirmed;

  /// False while the email code of a new email account is still pending.
  final bool emailVerified;

  /// Stored upper-case by the API (`AR` / `EN`); use [languageCode] in the app.
  final String preferredLanguage;
  final String status;
  final List<String> roles;

  /// The API role string is `Client` (Platform.SharedKernel Roles.Client); compared case-insensitively.
  bool get isClient => roles.any((r) => r.toLowerCase() == 'client');

  /// Normalized to the app's `ar` / `en` (anything else falls back to Arabic, the default language).
  String get languageCode => languageFromApi(preferredLanguage);

  bool get needsEmailVerification =>
      (email ?? '').isNotEmpty && !emailVerified;

  Me copyWith({String? fullName, String? preferredLanguage, bool? emailVerified}) => Me(
        id: id,
        fullName: fullName ?? this.fullName,
        email: email,
        emailConfirmed: emailConfirmed,
        emailVerified: emailVerified ?? this.emailVerified,
        preferredLanguage: preferredLanguage ?? this.preferredLanguage,
        status: status,
        roles: roles,
      );
}

/// API -> app: `AR`/`EN` (any case) to `ar`/`en`.
String languageFromApi(String? value) =>
    (value ?? '').toLowerCase() == 'en' ? 'en' : 'ar';

/// App -> API: `ar`/`en` to `AR`/`EN` (the form the API stores and the web sends).
String languageToApi(String code) => code.toLowerCase() == 'en' ? 'EN' : 'AR';

/// One linked provider (`LinkedLogin`).
class LinkedLogin {
  const LinkedLogin({
    required this.provider,
    required this.email,
    required this.emailVerified,
    required this.linkedAt,
  });

  factory LinkedLogin.fromJson(Map<String, dynamic> json) => LinkedLogin(
        provider: (json['provider'] as String).toLowerCase(),
        email: json['email'] as String?,
        emailVerified: (json['emailVerified'] as bool?) ?? false,
        linkedAt: DateTime.tryParse((json['linkedAt'] as String?) ?? ''),
      );

  final String provider;
  final String? email;
  final bool emailVerified;
  final DateTime? linkedAt;
}

/// Sign-in methods of the account (`LoginMethodsResponse`).
class LoginMethods {
  const LoginMethods({
    required this.hasPassword,
    required this.mobile,
    required this.logins,
  });

  factory LoginMethods.fromJson(Map<String, dynamic> json) => LoginMethods(
        hasPassword: (json['password'] as bool?) ?? false,
        mobile: json['mobile'] as String?,
        logins: ((json['logins'] as List<dynamic>?) ?? const <dynamic>[])
            .map((e) => LinkedLogin.fromJson(e as Map<String, dynamic>))
            .toList(),
      );

  final bool hasPassword;
  final String? mobile;
  final List<LinkedLogin> logins;

  LinkedLogin? login(String provider) {
    for (final l in logins) {
      if (l.provider == provider) return l;
    }
    return null;
  }

  /// A confirmed mobile can receive the re-auth code (`POST /me/reauth/otp`).
  bool get canReauthWithOtp => (mobile ?? '').isNotEmpty;
}

/// Response of `POST /auth/otp/request` and the mfa send call.
class OtpRequested {
  const OtpRequested({
    required this.expiresInSeconds,
    required this.resendAfterSeconds,
    this.codeLength,
  });

  factory OtpRequested.fromJson(Map<String, dynamic>? json) => OtpRequested(
        expiresInSeconds: _asInt(json?['expiresInSeconds']),
        resendAfterSeconds: _asInt(json?['resendAfterSeconds']),
        codeLength: json?['codeLength'] == null ? null : _asInt(json?['codeLength']),
      );

  final int expiresInSeconds;
  final int resendAfterSeconds;

  /// Digits of the SMS code (4-8). Null from an older API: the screens accept 4-8 digits.
  final int? codeLength;
}

/// The API writes int32 as a number or as a string (openapi `integer | string`).
int _asInt(Object? v) => v is num ? v.toInt() : int.tryParse('$v') ?? 0;

/// Sign-up consent sent with register / OTP sign-up / first provider sign-in (contract §11.5.2).
/// Versions: assumption "1.0" until legal sets them (same as the web).
class ConsentInput {
  const ConsentInput({
    required this.fullName,
    required this.languageCode,
    required this.acceptTerms,
    required this.acceptPrivacy,
    this.marketingOptIn = false,
  });

  static const String termsVersion = '1.0';
  static const String privacyVersion = '1.0';

  final String fullName;
  final String languageCode;
  final bool acceptTerms;
  final bool acceptPrivacy;
  final bool marketingOptIn;

  Map<String, dynamic> toJson() => {
        'fullName': fullName.trim(),
        'preferredLanguage': languageToApi(languageCode),
        'acceptTerms': acceptTerms,
        'acceptPrivacy': acceptPrivacy,
        'termsVersion': termsVersion,
        'privacyVersion': privacyVersion,
        'marketingOptIn': marketingOptIn,
      };

  /// Existing-user sign-in: the API expects the keys, with no profile and no consent.
  static Map<String, dynamic> emptyJson() => {
        'fullName': null,
        'preferredLanguage': null,
        'acceptTerms': false,
        'acceptPrivacy': false,
        'termsVersion': termsVersion,
        'privacyVersion': privacyVersion,
        'marketingOptIn': false,
      };
}
