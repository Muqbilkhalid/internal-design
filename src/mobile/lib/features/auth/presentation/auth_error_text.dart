import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';

/// Problem Details `code` -> localized message. One place, so every screen shows the same wording.
/// Unknown codes fall through to the HTTP status, then to the generic message with the trace id.
String apiErrorText(
  AppLocalizations l10n,
  ApiException e, {
  String? unauthorizedMessage,
}) {
  if (e.isConnectivity) return l10n.errorNetwork;
  switch (e.code) {
    case 'email_already_registered': // sign-up: the only answer for an existing email (409)
      return l10n.errorEmailInUse;
    case 'identity_in_use': // 422, social-login linking only (no longer returned by sign-up)
    case 'mobile_already_registered':
      return l10n.errorIdentityInUse;
    case 'invalid_or_expired_code':
      return l10n.errorInvalidCode;
    case 'otp_attempts_exceeded': // 400, 3rd wrong phone code and later tries: ask for a new code
      return l10n.errorOtpAttemptsExceeded;
    case 'invalid_or_expired_token':
      return l10n.errorInvalidToken;
    case 'validation_failed':
      return l10n.errorValidation;
    case 'account_deactivated':
      return l10n.errorAccountDeactivated;
    case 'account_locked': // 403 (p11): message + until + support email, on every sign-in path
      return accountLockedText(l10n, e);
    case kMfaNotSupportedCodeValue:
      return l10n.errorMfaNotSupported;
    case 'reauth_required':
      return l10n.errorReauthRequired;
    case 'provider_already_linked':
      return l10n.errorProviderAlreadyLinked;
    case 'last_sign_in_method':
      return l10n.errorLastSignInMethod;
    case 'account_has_active_services':
      return l10n.errorActiveServices;
    case 'no_confirmed_mobile':
      return l10n.errorNoConfirmedMobile;
    case 'external_sign_in_not_allowed': // 403, admin accounts (p8 M7)
      return l10n.errorExternalNotAllowed;
    case 'email_already_verified': // 409, change email on a verified account
      return l10n.errorEmailAlreadyVerified;
    case 'rate_limited':
      return l10n.errorTooManyAttempts;
    case 'update_required':
      return l10n.errorUpdateRequired;
    case 'forbidden':
      return l10n.errorForbidden;
  }
  if (e.status == 401 && unauthorizedMessage != null) return unauthorizedMessage;
  if (e.status == 429) return l10n.errorTooManyAttempts;
  if (e.status == 426) return l10n.errorUpdateRequired;
  return l10n.errorUnexpected(e.traceId);
}

/// `yyyy-MM-dd HH:mm` in local time with Western digits (no locale digits, no Hijri).
String formatLockedUntil(DateTime when) {
  final t = when.toLocal();
  String two(int n) => n.toString().padLeft(2, '0');
  return '${t.year.toString().padLeft(4, '0')}-${two(t.month)}-${two(t.day)} ${two(t.hour)}:${two(t.minute)}';
}

/// The locked-account message: "Your account is locked…", "Locked until `when`." (only when known) and
/// "Support: `email`" (only when set). The email is turned into a mailto link by [ErrorMessage].
String accountLockedText(AppLocalizations l10n, ApiException e) {
  final parts = <String>[l10n.accountLockedMessage];
  final until = e.lockedUntil;
  if (until != null) parts.add(l10n.accountLockedUntil(formatLockedUntil(until)));
  final email = e.supportEmail;
  if (email != null && email.isNotEmpty) parts.add('${l10n.accountLockedContact} $email');
  return parts.join(' ');
}

/// Same value as `kMfaNotSupportedCode` in auth_api.dart (kept literal so a `case` label stays a constant here).
const String kMfaNotSupportedCodeValue = 'mfa_not_supported';

/// Sign-in message: a 401 means bad credentials (m3-verification §6).
String authErrorText(AppLocalizations l10n, ApiException e) =>
    apiErrorText(l10n, e, unauthorizedMessage: l10n.errorInvalidCredentials);
