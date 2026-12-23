import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:masar_client/core/api/api_exception.dart';
import 'package:masar_client/core/l10n/app_localizations.dart';
import 'package:masar_client/core/l10n/projects_strings.dart';
import 'package:masar_client/features/projects/data/project_error_text.dart';

ApiException _http(int status, [String? code, Map<String, List<String>> fields = const {}]) =>
    ApiException(kind: ApiFailureKind.http, status: status, code: code, fieldErrors: fields);

void main() {
  final en = AppLocalizations(const Locale('en'));
  final ar = AppLocalizations(const Locale('ar'));

  test('every code of contract §11.5.8 maps to a key that exists in both languages', () {
    const codes = [
      // 409
      'project_not_draft', 'project_edit_locked', 'service_not_draft', 'service_not_editable', 'service_final',
      'service_not_submitted', 'cancel_not_allowed_after_work_started', 'service_not_cancellable', 'status_changed',
      // 422
      'project_closed', 'design_link_invalid', 'service_already_requested', 'catalog_service_invalid',
      'idempotency_key_reused', 'file_type_not_allowed', 'file_too_large', 'file_infected', 'file_not_ready',
      // 503 and 400
      'scanner_unavailable', 'validation_failed',
    ];
    for (final code in codes) {
      final key = projectErrorKeys[code];
      expect(key, isNotNull, reason: code);
      expect(AppLocalizations.enStrings[key], isNotEmpty, reason: 'en $code');
      expect(AppLocalizations.arStrings[key], isNotEmpty, reason: 'ar $code');
    }
  });

  test('codes give their own message in both languages', () {
    expect(projectErrorText(en, _http(409, 'cancel_not_allowed_after_work_started')), en.errCancelAfterWork);
    expect(projectErrorText(ar, _http(409, 'cancel_not_allowed_after_work_started')), ar.errCancelAfterWork);
    expect(en.errCancelAfterWork, isNot(ar.errCancelAfterWork));
    expect(projectErrorText(en, _http(422, 'service_already_requested')), en.errServiceAlreadyRequested);
    expect(projectErrorText(en, _http(422, 'file_infected')), en.errFileInfected);
    expect(projectErrorText(en, _http(503, 'scanner_unavailable')), en.errScannerUnavailable);
    expect(projectErrorText(en, _http(400, 'validation_failed')), en.errCheckFields);
  });

  test('an unknown 409 / 404 / 403 gets a generic message, other statuses the shared text', () {
    expect(projectErrorText(en, _http(409, 'something_new')), en.errCannotDoThis);
    expect(projectErrorText(en, _http(404)), en.errNotFound);
    expect(projectErrorText(en, _http(403)), en.errCannotDoThis);
    expect(projectErrorText(en, _http(500)), isNotEmpty);
  });

  test('connectivity problems use the shared network message', () {
    expect(projectErrorText(en, const ApiException(kind: ApiFailureKind.network)), isNotEmpty);
    expect(projectErrorKey(const ApiException(kind: ApiFailureKind.timeout)), isNull);
  });

  test('projectFieldErrors: first message per field, lower-case first letter, only for validation_failed', () {
    final errors = projectFieldErrors(_http(400, 'validation_failed', {
      'Title': ['Title is required', 'x'],
      'spaces[0].areaM2': ['Too big'],
      'empty': [],
    }));
    expect(errors, {'title': 'Title is required', 'spaces[0].areaM2': 'Too big'});
    expect(projectFieldErrors(_http(409, 'status_changed', {'a': ['b']})), isEmpty);
  });
}
