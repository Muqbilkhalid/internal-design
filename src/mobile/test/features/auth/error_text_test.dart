import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/account_strings.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/features/auth/presentation/auth_error_text.dart';

ApiException _http(int status, [String? code, String? traceId]) =>
    ApiException(kind: ApiFailureKind.http, status: status, code: code, traceId: traceId);

void main() {
  final en = AppLocalizations(const Locale('en'));
  final ar = AppLocalizations(const Locale('ar'));

  group('Problem Details code -> message', () {
    final cases = <String, String Function(AppLocalizations)>{
      'identity_in_use': (l) => l.errorIdentityInUse,
      'email_already_registered': (l) => l.errorEmailInUse,
      'invalid_or_expired_code': (l) => l.errorInvalidCode,
      'invalid_or_expired_token': (l) => l.errorInvalidToken,
      'validation_failed': (l) => l.errorValidation,
      'account_deactivated': (l) => l.errorAccountDeactivated,
      'mfa_not_supported': (l) => l.errorMfaNotSupported,
      'reauth_required': (l) => l.errorReauthRequired,
      'provider_already_linked': (l) => l.errorProviderAlreadyLinked,
      'last_sign_in_method': (l) => l.errorLastSignInMethod,
      'account_has_active_services': (l) => l.errorActiveServices,
      'no_confirmed_mobile': (l) => l.errorNoConfirmedMobile,
      'rate_limited': (l) => l.errorTooManyAttempts,
      'otp_attempts_exceeded': (l) => l.errorOtpAttemptsExceeded,
      'update_required': (l) => l.errorUpdateRequired,
      'forbidden': (l) => l.errorForbidden,
    };

    cases.forEach((code, expected) {
      test(code, () {
        expect(apiErrorText(en, _http(400, code)), expected(en));
        expect(apiErrorText(ar, _http(400, code)), expected(ar));
        expect(expected(en), isNot(expected(ar)), reason: 'both languages are translated');
        expect(expected(en), isNot(code), reason: 'the key exists in the map');
      });
    });
  });

  group('fallbacks', () {
    test('connectivity beats everything', () {
      const e = ApiException(kind: ApiFailureKind.timeout);
      expect(apiErrorText(en, e), en.errorNetwork);
    });

    test('401 uses the screen message, sign-in says bad credentials', () {
      expect(apiErrorText(en, _http(401), unauthorizedMessage: 'x'), 'x');
      expect(authErrorText(en, _http(401)), en.errorInvalidCredentials);
    });

    test('429 / 426 without a code', () {
      expect(apiErrorText(en, _http(429)), en.errorTooManyAttempts);
      expect(apiErrorText(en, _http(426)), en.errorUpdateRequired);
    });

    test('unknown code: generic message with the trace id', () {
      final text = apiErrorText(en, _http(500, 'something_new', 'trace-9'));
      expect(text, contains(en.errorUnexpected(null)));
      expect(text, contains('trace-9'));
    });

    test('a known code wins over the status', () {
      expect(apiErrorText(en, _http(401, 'account_deactivated')), en.errorAccountDeactivated);
    });
  });
}
